using System;
using System.IO;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.Interop;
using Egodystonic.TinyFFR.Resources;
using Egodystonic.TinyFFR.Resources.Memory;
using Egodystonic.TinyFFR.Threading;
using Egodystonic.TinyFFR.World;

namespace Egodystonic.TinyFFR.Rendering.Local;

sealed partial class LocalRendererBuilder {
	readonly record struct PendingAsyncScreenshot(TinyFfrAsyncOperation<bool> Operation, RenderOutputBuffer Buffer, Renderer CaptureRenderer);
	readonly record struct QueuedAsyncScreenshotFile(ManagedStringPool Pool, ManagedStringPool.RentedStringHandle FilePath, BitmapSaveConfig? SaveConfig);
	readonly record struct PendingAsyncPick(ulong PickId, TinyFfrAsyncOperation<PixelPickResult?> Operation, RenderOutputBuffer Buffer, Renderer PickRenderer, ResourceHandle<Scene> SceneHandle);

	const string SnapshotBufferName = "Snapshot Buffer";
	const string SnapshotRendererName = "Snapshot Renderer";
	const int ScreenshotWarmUpFrameCount = 1;
	const int ScreenshotTemporalAntiAliasingWarmUpFrameCount = 32;

	static readonly ArrayPoolBackedVector<QueuedAsyncScreenshotFile> _queuedAsyncScreenshotFiles = new();
	static BitmapSaveConfig? _nextScreenshotCaptureConfig = null;
	static ManagedStringPool.RentedStringHandle? _nextScreenshotCaptureFilePath = null;
	static readonly RenderQualityConfig PickRenderQualityConfig = new(BuiltInQualityConfiguration.DebugAndDiagnostic);
	readonly ArrayPoolBackedVector<PendingAsyncScreenshot> _pendingAsyncScreenshots = new();
	readonly ArrayPoolBackedVector<PendingAsyncPick> _pendingAsyncPicks = new();
	ulong _previousPickId = 0UL;
	Action? _pendingAsyncCaptureFlushContinuation;
	bool _pendingAsyncCaptureFlushIsScheduled;

	#region Screenshots
	public unsafe void CaptureScreenshot(ResourceHandle<Renderer> handle, ReadOnlySpan<char> bitmapFilePath, BitmapSaveConfig? saveConfig, XYPair<int>? captureResolution) {
		ThrowIfThisOrHandleIsDisposed(handle);

		ThrowIfPrimaryThreadCanNotBeStalled("Synchronous screenshot capture", nameof(CaptureScreenshotAsync));
		var (buffer, renderer) = SetUpScreenshotCapture(handle, captureResolution);

		try {
			RenderScreenshotWarmUpFrames(renderer, _loadedRenderers[handle].Quality);

			// This check is an optimisation where we can stop a double-flip:
			//	Readback hands the handler whichever row order it asks for (lowest-address-is-top when "lowestAddressesRepresentFrameTop" is TRUE),
			//	inverting the rows first if the backend's native order differs (see HandleRenderTargetReadback).
			//
			//	On the other hand, bitmap format actually expects the lowest address to be the top, so usually when we pass data to ImageUtils internally
			//	it flips the data, as it assumes we're passing it a texture in the TinyFFR convention (e.g. lowest-address-is-bottom).
			//	
			//	So by doing this we can avoid a double-swap and just pass straight through from the frame capture to the BMP.
			var lowestAddressesRepresentFrameTop = false;
			if (saveConfig is not { FlipVertical: true }) {
				saveConfig = (saveConfig ?? new BitmapSaveConfig()) with { FlipVertical = true };
				lowestAddressesRepresentFrameTop = true;
			}

			_nextScreenshotCaptureConfig = saveConfig;
			_nextScreenshotCaptureFilePath = _globals.StringPool.RentAndCopy(bitmapFilePath);

			buffer.ReadNextFrame(&SaveScreenshotToBitmap, presentFrameTopToBottom: lowestAddressesRepresentFrameTop);
			renderer.RenderAndWaitForGpu();
		}
		finally {
			if (_nextScreenshotCaptureFilePath != null) _globals.StringPool.Return(_nextScreenshotCaptureFilePath.Value);
			_nextScreenshotCaptureFilePath = null;
			renderer.Dispose();
			buffer.Dispose();
		}
	}

	public void CaptureScreenshot(ResourceHandle<Renderer> handle, Action<XYPair<int>, ReadOnlySpan<TexelRgba32>> handler, XYPair<int>? captureResolution, bool lowestAddressesRepresentFrameTop) {
		ArgumentNullException.ThrowIfNull(handler);
		ThrowIfThisOrHandleIsDisposed(handle);

		ThrowIfPrimaryThreadCanNotBeStalled("Synchronous screenshot capture", nameof(CaptureScreenshotAsync));
		var (buffer, renderer) = SetUpScreenshotCapture(handle, captureResolution);
		
		try {
			RenderScreenshotWarmUpFrames(renderer, _loadedRenderers[handle].Quality);
			buffer.ReadNextFrame(handler, presentFrameTopToBottom: lowestAddressesRepresentFrameTop);
			renderer.RenderAndWaitForGpu();
		}
		finally {
			renderer.Dispose();
			buffer.Dispose();
		}
	}

	public unsafe void CaptureScreenshot(ResourceHandle<Renderer> handle, delegate*<XYPair<int>, ReadOnlySpan<TexelRgba32>, void> handler, XYPair<int>? captureResolution, bool lowestAddressesRepresentFrameTop) {
		ThrowIfThisOrHandleIsDisposed(handle);

		ThrowIfPrimaryThreadCanNotBeStalled("Synchronous screenshot capture", nameof(CaptureScreenshotAsync));
		var (buffer, renderer) = SetUpScreenshotCapture(handle, captureResolution);

		try {
			RenderScreenshotWarmUpFrames(renderer, _loadedRenderers[handle].Quality);
			buffer.ReadNextFrame(handler, presentFrameTopToBottom: lowestAddressesRepresentFrameTop);
			renderer.RenderAndWaitForGpu();
		}
		finally {
			renderer.Dispose();
			buffer.Dispose();
		}
	}

	public unsafe TinyFfrAsyncOperation CaptureScreenshotAsync(ResourceHandle<Renderer> handle, ReadOnlySpan<char> bitmapFilePath, BitmapSaveConfig? saveConfig, XYPair<int>? captureResolution) {
		ThrowIfThisOrHandleIsDisposed(handle);

		var lowestAddressesRepresentFrameTop = false;
		if (saveConfig is not { FlipVertical: true }) {
			saveConfig = (saveConfig ?? new BitmapSaveConfig()) with { FlipVertical = true };
			lowestAddressesRepresentFrameTop = true;
		}

		var (buffer, captureRenderer) = SetUpScreenshotCapture(handle, captureResolution);
		var filePath = _globals.StringPool.RentAndCopy(bitmapFilePath);
		_queuedAsyncScreenshotFiles.Add(new(_globals.StringPool, filePath, saveConfig));
		try {
			RenderScreenshotWarmUpFrames(captureRenderer, _loadedRenderers[handle].Quality);
			buffer.ReadNextFrame(&SaveQueuedAsyncScreenshotToBitmap, presentFrameTopToBottom: lowestAddressesRepresentFrameTop);
			return CompleteAsyncScreenshotSubmission(buffer, captureRenderer);
		}
		catch {
			_queuedAsyncScreenshotFiles.RemoveAt(_queuedAsyncScreenshotFiles.Count - 1);
			_globals.StringPool.Return(filePath);
			captureRenderer.Dispose();
			buffer.Dispose();
			throw;
		}
	}

	public TinyFfrAsyncOperation CaptureScreenshotAsync(ResourceHandle<Renderer> handle, Action<XYPair<int>, ReadOnlySpan<TexelRgba32>> handler, XYPair<int>? captureResolution, bool lowestAddressesRepresentFrameTop) {
		ArgumentNullException.ThrowIfNull(handler);
		ThrowIfThisOrHandleIsDisposed(handle);

		var (buffer, captureRenderer) = SetUpScreenshotCapture(handle, captureResolution);
		try {
			RenderScreenshotWarmUpFrames(captureRenderer, _loadedRenderers[handle].Quality);
			buffer.ReadNextFrame(handler, presentFrameTopToBottom: lowestAddressesRepresentFrameTop);
			return CompleteAsyncScreenshotSubmission(buffer, captureRenderer);
		}
		catch {
			captureRenderer.Dispose();
			buffer.Dispose();
			throw;
		}
	}

	public unsafe TinyFfrAsyncOperation CaptureScreenshotAsync(ResourceHandle<Renderer> handle, delegate*<XYPair<int>, ReadOnlySpan<TexelRgba32>, void> handler, XYPair<int>? captureResolution, bool lowestAddressesRepresentFrameTop) {
		ThrowIfThisOrHandleIsDisposed(handle);

		var (buffer, captureRenderer) = SetUpScreenshotCapture(handle, captureResolution);
		try {
			RenderScreenshotWarmUpFrames(captureRenderer, _loadedRenderers[handle].Quality);
			buffer.ReadNextFrame(handler, presentFrameTopToBottom: lowestAddressesRepresentFrameTop);
			return CompleteAsyncScreenshotSubmission(buffer, captureRenderer);
		}
		catch {
			captureRenderer.Dispose();
			buffer.Dispose();
			throw;
		}
	}

	TinyFfrAsyncOperation CompleteAsyncScreenshotSubmission(RenderOutputBuffer buffer, Renderer captureRenderer) {
		Render(captureRenderer.Handle);
		var operation = new TinyFfrAsyncOperation<bool>(_globals.PrimaryThreadDispatcher);
		_pendingAsyncScreenshots.Add(new(operation, buffer, captureRenderer));
		ScheduleAsyncCaptureFlushIfNecessary();
		return operation;
	}

	(RenderOutputBuffer Buffer, Renderer Renderer) SetUpScreenshotCapture(ResourceHandle<Renderer> handle, XYPair<int>? captureResolution, RenderQualityConfig? qualityOverride = null, bool colorOutputIsDiscarded = false) {
		RefreshViewportBeforeSurfaceQuery(handle);
		var data = _loadedRenderers[handle];
		var buffer = CreateRenderOutputBuffer(new() {
			Name = SnapshotBufferName,
			TextureDimensions = captureResolution ?? data.Viewport.LastSetViewportSize,
			IncludeDepthBuffer = !colorOutputIsDiscarded
		});
		var renderer = CreateRenderer(data.Scene, data.Camera, buffer, new() {
			AutoUpdateCameraAspectRatio = false,
			GpuSynchronizationFrameBufferCount = 0,
			Name = SnapshotRendererName,
			Quality = qualityOverride ?? data.Quality
		});
		return (buffer, renderer);
	}

	// Maintainer's note: This is required to fill various temporally-sensitive buffers (such as SSR and TAA) before taking the final screenshot
	static void RenderScreenshotWarmUpFrames(Renderer renderer, in RenderQualityConfig quality) {
		var frameCount = quality.AntiAliasingMode is AntiAliasingMode.TaaBalanced or AntiAliasingMode.TaaReducedGhosting or AntiAliasingMode.TaaReducedFlickering or AntiAliasingMode.TaaIncreasedSharpening
			? ScreenshotTemporalAntiAliasingWarmUpFrameCount
			: ScreenshotWarmUpFrameCount;
		for (var i = 0; i < frameCount; ++i) renderer.Render();
	}

	static void SaveScreenshotToBitmap(XYPair<int> dimensions, ReadOnlySpan<TexelRgba32> texels) {
		try {
			if (_nextScreenshotCaptureFilePath == null) throw new InvalidOperationException("Out-of-order operation detected.");
			if (_nextScreenshotCaptureConfig == null) ImageUtils.SaveBitmap(_nextScreenshotCaptureFilePath.Value.AsSpan, dimensions, texels, new(IncludeAlphaChannel: false, FlipVertical: false, FlipHorizontal: false));
			else ImageUtils.SaveBitmap(_nextScreenshotCaptureFilePath.Value.AsSpan, dimensions, texels, _nextScreenshotCaptureConfig.Value);
		}
		catch (Exception e) {
			throw new IOException($"Could not save {dimensions.X} x {dimensions.Y} bitmap to {_nextScreenshotCaptureFilePath?.AsNewStringObject ?? "<null>"}.", e);
		}
	}

	static void SaveQueuedAsyncScreenshotToBitmap(XYPair<int> dimensions, ReadOnlySpan<TexelRgba32> texels) {
		if (_queuedAsyncScreenshotFiles.Count == 0) throw new InvalidOperationException("Out-of-order operation detected.");
		var queued = _queuedAsyncScreenshotFiles[0];
		_queuedAsyncScreenshotFiles.RemoveAt(0);
		try {
			if (queued.SaveConfig == null) ImageUtils.SaveBitmap(queued.FilePath.AsSpan, dimensions, texels, new(IncludeAlphaChannel: false, FlipVertical: false, FlipHorizontal: false));
			else ImageUtils.SaveBitmap(queued.FilePath.AsSpan, dimensions, texels, queued.SaveConfig.Value);
		}
		catch (Exception e) {
			throw new System.IO.IOException($"Could not save {dimensions.X} x {dimensions.Y} bitmap to {queued.FilePath.AsNewStringObject}.", e);
		}
		finally {
			queued.Pool.Return(queued.FilePath);
		}
	}
	#endregion

	#region Picking
	public PixelPickResult? PickModelInstanceFromRenderSurface(ResourceHandle<Renderer> handle, XYPair<int> pixelCoord, bool includeTransparentObjects, DiagonalOrientation2D coordOrigin, bool disableDpiScalingAdjustment) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return PickModelInstanceAtPhysicalViewportCoord(handle, ConvertRenderSurfaceCoordToViewportCoord(handle, pixelCoord, coordOrigin, disableDpiScalingAdjustment), includeTransparentObjects);
	}

	public PixelPickResult? PickModelInstanceFromViewportSurface(ResourceHandle<Renderer> handle, XYPair<int> pixelCoord, bool includeTransparentObjects, DiagonalOrientation2D coordOrigin, bool disableDpiScalingAdjustment) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return PickModelInstanceAtPhysicalViewportCoord(handle, ConvertViewportSurfaceCoordToPhysicalViewportCoord(handle, pixelCoord, coordOrigin, disableDpiScalingAdjustment), includeTransparentObjects);
	}

	PixelPickResult? PickModelInstanceAtPhysicalViewportCoord(ResourceHandle<Renderer> handle, XYPair<int> viewportCoord, bool includeTransparentObjects) {
		ThrowIfPrimaryThreadCanNotBeStalled("Synchronous model-instance picking", nameof(PickModelInstanceFromRenderSurfaceAsync));
		var viewportSize = GetViewportPixelSize(handle);
		if (viewportCoord.X < 0 || viewportCoord.Y < 0 || viewportCoord.X >= viewportSize.X || viewportCoord.Y >= viewportSize.Y) return null;

		var rendererData = _loadedRenderers[handle];
		var (buffer, pickRenderer) = SetUpScreenshotCapture(handle, viewportSize, PickRenderQualityConfig, colorOutputIsDiscarded: true);
		try {
			var pickRendererHandle = pickRenderer.Handle;
			var pickRendererData = _loadedRenderers[pickRendererHandle];
			var pickViewportData = pickRendererData.Viewport;
			RefreshViewportDimensionsIfRenderTargetSizeChanged(pickRendererHandle, ref pickRendererData, ref pickViewportData);

			var pickId = ++_previousPickId;
			var pickRenderIsFlipped = IsRenderVerticallyFlipped(_loadedBuffers[buffer.GetHandleWithoutDisposeCheck()]);
			SubmitViewPick(
				pickViewportData.Handle,
				(uint) viewportCoord.X,
				(uint) (pickRenderIsFlipped ? viewportCoord.Y : viewportSize.Y - 1 - viewportCoord.Y),
				pickId,
				includeTransparentObjects,
				pickRenderIsFlipped
			).ThrowIfFailure();

			Render(pickRendererHandle);
			LocalFrameSynchronizationManager.FlushAllPendingCallbacks(_globals.PrimaryThreadStallingSupported, pickRendererHandle);

			TryGetPickResult(pickId, out var pickedInstanceHandle, out _, out var worldPosition, out var found).ThrowIfFailure();
			if (!found) return null;
			var matchingModelInstance = _sceneBuilder.TryResolvePickedModelInstance(rendererData.Scene.GetHandleWithoutDisposeCheck(), pickedInstanceHandle);
			if (matchingModelInstance is not { } mi) return null;

			return new PixelPickResult(mi, Location.FromVector3(worldPosition));
		}
		finally {
			pickRenderer.Dispose();
			buffer.Dispose();
		}
	}

	public TinyFfrAsyncOperation<PixelPickResult?> PickModelInstanceFromRenderSurfaceAsync(ResourceHandle<Renderer> handle, XYPair<int> pixelCoord, bool includeTransparentObjects, DiagonalOrientation2D coordOrigin, bool disableDpiScalingAdjustment) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return SubmitAsyncPickAtPhysicalViewportCoord(handle, ConvertRenderSurfaceCoordToViewportCoord(handle, pixelCoord, coordOrigin, disableDpiScalingAdjustment), includeTransparentObjects);
	}

	public TinyFfrAsyncOperation<PixelPickResult?> PickModelInstanceFromViewportSurfaceAsync(ResourceHandle<Renderer> handle, XYPair<int> pixelCoord, bool includeTransparentObjects, DiagonalOrientation2D coordOrigin, bool disableDpiScalingAdjustment) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return SubmitAsyncPickAtPhysicalViewportCoord(handle, ConvertViewportSurfaceCoordToPhysicalViewportCoord(handle, pixelCoord, coordOrigin, disableDpiScalingAdjustment), includeTransparentObjects);
	}

	TinyFfrAsyncOperation<PixelPickResult?> SubmitAsyncPickAtPhysicalViewportCoord(ResourceHandle<Renderer> handle, XYPair<int> viewportCoord, bool includeTransparentObjects) {
		var operation = new TinyFfrAsyncOperation<PixelPickResult?>(_globals.PrimaryThreadDispatcher);
		var viewportSize = GetViewportPixelSize(handle);
		if (viewportCoord.X < 0 || viewportCoord.Y < 0 || viewportCoord.X >= viewportSize.X || viewportCoord.Y >= viewportSize.Y) {
			operation.SetResult(null);
			return operation;
		}

		var rendererData = _loadedRenderers[handle];
		var (buffer, pickRenderer) = SetUpScreenshotCapture(handle, viewportSize, PickRenderQualityConfig, colorOutputIsDiscarded: true);
		try {
			var pickRendererHandle = pickRenderer.Handle;
			var pickRendererData = _loadedRenderers[pickRendererHandle];
			var pickViewportData = pickRendererData.Viewport;
			RefreshViewportDimensionsIfRenderTargetSizeChanged(pickRendererHandle, ref pickRendererData, ref pickViewportData);

			var pickId = ++_previousPickId;
			var pickRenderIsFlipped = IsRenderVerticallyFlipped(_loadedBuffers[buffer.GetHandleWithoutDisposeCheck()]);
			SubmitViewPick(
				pickViewportData.Handle,
				(uint) viewportCoord.X,
				(uint) (pickRenderIsFlipped ? viewportCoord.Y : viewportSize.Y - 1 - viewportCoord.Y),
				pickId,
				includeTransparentObjects,
				pickRenderIsFlipped
			).ThrowIfFailure();

			Render(pickRendererHandle);
			_pendingAsyncPicks.Add(new(pickId, operation, buffer, pickRenderer, rendererData.Scene.GetHandleWithoutDisposeCheck()));
		}
		catch {
			pickRenderer.Dispose();
			buffer.Dispose();
			throw;
		}

		ScheduleAsyncCaptureFlushIfNecessary();
		return operation;
	}

	XYPair<int> ConvertViewportSurfaceCoordToPhysicalViewportCoord(ResourceHandle<Renderer> handle, XYPair<int> pixelCoord, DiagonalOrientation2D coordOrigin, bool disableDpiScalingAdjustment) {
		var rendererData = _loadedRenderers[handle];
		var viewportSize = GetViewportPixelSize(handle);
		var applyDpiScaling = rendererData.RenderTarget.IsWindow && !disableDpiScalingAdjustment;
		var curTargetSize = rendererData.RenderTarget.ViewportDimensions.Cast<float>();

		if (applyDpiScaling) {
			viewportSize = viewportSize.ScaledByReal(rendererData.RenderTarget.AsWindow.LogicalSize.Cast<float>() / curTargetSize);
		}

		pixelCoord = MathUtils.FindAnchoredPointIn2DCoordinateSystem(viewportSize, DiagonalOrientation2D.UpLeft, coordOrigin.AsGeneralOrientation(), pixelCoord);

		if (applyDpiScaling) {
			pixelCoord = pixelCoord.ScaledByReal(curTargetSize / rendererData.RenderTarget.AsWindow.LogicalSize.Cast<float>());
		}

		return pixelCoord;
	}

	XYPair<int> GetViewportPixelSize(ResourceHandle<Renderer> handle) {
		var rendererData = _loadedRenderers[handle];
		var viewport = rendererData.Viewport;
		var curTargetSize = rendererData.RenderTarget.ViewportDimensions;
		return viewport.LastCheckedRenderTargetSize == curTargetSize
			? viewport.LastSetViewportSize
			: viewport.DesiredDimensions.ExtractViewportPixelBounds(curTargetSize).Size;
	}
	#endregion

	#region Rays & Projection
	public Ray CreateRayFromRenderSurface(ResourceHandle<Renderer> handle, XYPair<int> pixelCoord, DiagonalOrientation2D coordOrigin, bool disableDpiScalingAdjustment) {
		ThrowIfThisOrHandleIsDisposed(handle);
		RefreshViewportBeforeSurfaceQuery(handle);
		return CreateRayFromViewportSurface(handle, ConvertRenderSurfaceCoordToViewportCoord(handle, pixelCoord, coordOrigin, disableDpiScalingAdjustment), DiagonalOrientation2D.UpLeft, true);
	}

	public Ray CreateRayFromViewportSurface(ResourceHandle<Renderer> handle, XYPair<int> pixelCoord, DiagonalOrientation2D coordOrigin, bool disableDpiScalingAdjustment) {
		ThrowIfThisOrHandleIsDisposed(handle);
		RefreshViewportBeforeSurfaceQuery(handle);

		var rendererData = _loadedRenderers[handle];
		var viewport = rendererData.Viewport;
		var curTargetSize = rendererData.RenderTarget.ViewportDimensions;
	
		var viewportSize = viewport.LastCheckedRenderTargetSize == curTargetSize
			? viewport.LastSetViewportSize
			: viewport.DesiredDimensions.ExtractViewportPixelBounds(curTargetSize).Size;
		
		if (rendererData.RenderTarget.IsWindow && !disableDpiScalingAdjustment) {
			viewportSize = viewportSize.ScaledByReal(rendererData.RenderTarget.AsWindow.LogicalSize.Cast<float>() / curTargetSize.Cast<float>());
		}

		pixelCoord = MathUtils.FindAnchoredPointIn2DCoordinateSystem(viewportSize, DiagonalOrientation2D.UpLeft, coordOrigin.AsGeneralOrientation(), pixelCoord);

		var normalizedCoord = new XYPair<float>(
			((Real) pixelCoord.X).RemapRange(new Pair<Real, Real>(0f, viewportSize.X), new Pair<Real, Real>(-1f, 1f)),
			((Real) pixelCoord.Y).RemapRange(new Pair<Real, Real>(0f, viewportSize.Y), new Pair<Real, Real>(-1f, 1f))
		);
		normalizedCoord = normalizedCoord with { Y = -normalizedCoord.Y };

		return rendererData.Camera.CreateRayFromNearPlane(normalizedCoord);
	}

	XYPair<int> ConvertRenderSurfaceCoordToViewportCoord(ResourceHandle<Renderer> handle, XYPair<int> pixelCoord, DiagonalOrientation2D coordOrigin, bool disableDpiScalingAdjustment) {
		var rendererData = _loadedRenderers[handle];
		var viewport = rendererData.Viewport;
		var curTargetSize = rendererData.RenderTarget.ViewportDimensions;

		if (rendererData.RenderTarget.IsWindow && !disableDpiScalingAdjustment) {
			pixelCoord = pixelCoord.ScaledByReal(curTargetSize.Cast<float>() / rendererData.RenderTarget.AsWindow.LogicalSize.Cast<float>());
		}

		pixelCoord = MathUtils.FindAnchoredPointIn2DCoordinateSystem(curTargetSize, DiagonalOrientation2D.UpLeft, coordOrigin.AsGeneralOrientation(), pixelCoord);

		XYPair<int> viewportTopLeft;
		if (viewport.LastCheckedRenderTargetSize == curTargetSize) {
			viewportTopLeft = new XYPair<int>(viewport.LastSetViewportBottomLeft.X, viewport.LastSetViewportBottomLeft.Y + viewport.LastSetViewportSize.Y);
		}
		else {
			var vpBounds = viewport.DesiredDimensions.ExtractViewportPixelBounds(curTargetSize);
			viewportTopLeft = new XYPair<int>(vpBounds.BottomLeft.X, vpBounds.BottomLeft.Y + vpBounds.Size.Y);
		}

		return new XYPair<int>(
			pixelCoord.X - viewportTopLeft.X,
			pixelCoord.Y - (curTargetSize.Y - viewportTopLeft.Y)
		);
	}

	public XYPair<float>? ProjectOnToRenderSurface(ResourceHandle<Renderer> handle, Location location, DiagonalOrientation2D coordOrigin, bool disableDpiScalingAdjustment, bool asFraction) {
		ThrowIfThisOrHandleIsDisposed(handle);
		RefreshViewportBeforeSurfaceQuery(handle);
		if (_loadedRenderers[handle].Camera.ProjectOnToNearPlane(location) is not { } nearPlaneCoord) return null;
		return ConvertNearPlaneCoordToSurfaceCoord(handle, nearPlaneCoord, false, coordOrigin, disableDpiScalingAdjustment, asFraction);
	}

	public XYPair<float> ProjectOnToRenderSurfaceClamped(ResourceHandle<Renderer> handle, Location location, DiagonalOrientation2D coordOrigin, bool disableDpiScalingAdjustment, bool asFraction, out bool wasClamped) {
		ThrowIfThisOrHandleIsDisposed(handle);
		RefreshViewportBeforeSurfaceQuery(handle);
		var nearPlaneCoord = _loadedRenderers[handle].Camera.ProjectOnToNearPlaneClamped(location, out wasClamped);
		return ConvertNearPlaneCoordToSurfaceCoord(handle, nearPlaneCoord, false, coordOrigin, disableDpiScalingAdjustment, asFraction);
	}

	public XYPair<float>? ProjectOnToViewportSurface(ResourceHandle<Renderer> handle, Location location, DiagonalOrientation2D coordOrigin, bool disableDpiScalingAdjustment, bool asFraction) {
		ThrowIfThisOrHandleIsDisposed(handle);
		RefreshViewportBeforeSurfaceQuery(handle);
		if (_loadedRenderers[handle].Camera.ProjectOnToNearPlane(location) is not { } nearPlaneCoord) return null;
		return ConvertNearPlaneCoordToSurfaceCoord(handle, nearPlaneCoord, true, coordOrigin, disableDpiScalingAdjustment, asFraction);
	}

	public XYPair<float> ProjectOnToViewportSurfaceClamped(ResourceHandle<Renderer> handle, Location location, DiagonalOrientation2D coordOrigin, bool disableDpiScalingAdjustment, bool asFraction, out bool wasClamped) {
		ThrowIfThisOrHandleIsDisposed(handle);
		RefreshViewportBeforeSurfaceQuery(handle);
		var nearPlaneCoord = _loadedRenderers[handle].Camera.ProjectOnToNearPlaneClamped(location, out wasClamped);
		return ConvertNearPlaneCoordToSurfaceCoord(handle, nearPlaneCoord, true, coordOrigin, disableDpiScalingAdjustment, asFraction);
	}

	XYPair<float> ConvertNearPlaneCoordToSurfaceCoord(ResourceHandle<Renderer> handle, XYPair<float> nearPlaneCoord, bool relativeToViewport, DiagonalOrientation2D coordOrigin, bool disableDpiScalingAdjustment, bool asFraction) {
		var rendererData = _loadedRenderers[handle];
		var viewportBounds = ResolveViewportPixelBounds(handle);
		var viewportSize = viewportBounds.Size.Cast<float>();
		var viewportBottomLeft = relativeToViewport ? XYPair<float>.Zero : viewportBounds.BottomLeft.Cast<float>();
		var surfaceSize = relativeToViewport ? viewportSize : viewportBounds.TargetSize.Cast<float>();

		if (asFraction) {
			var fractionScalar = new XYPair<float>(
				surfaceSize.X > 0f ? 1f / surfaceSize.X : 0f,
				surfaceSize.Y > 0f ? 1f / surfaceSize.Y : 0f
			);
			viewportSize = viewportSize.ScaledBy(fractionScalar);
			viewportBottomLeft = viewportBottomLeft.ScaledBy(fractionScalar);
			surfaceSize = new XYPair<float>(1f, 1f);
		}
		else if (rendererData.RenderTarget.IsWindow && !disableDpiScalingAdjustment) {
			var dpiScalar = rendererData.RenderTarget.AsWindow.LogicalSize.Cast<float>() / viewportBounds.TargetSize.Cast<float>();
			if (Single.IsFinite(dpiScalar.X) && Single.IsFinite(dpiScalar.Y)) {
				viewportSize = viewportSize.ScaledBy(dpiScalar);
				viewportBottomLeft = viewportBottomLeft.ScaledBy(dpiScalar);
				surfaceSize = surfaceSize.ScaledBy(dpiScalar);
			}
		}

		var downLeftOriginCoord = new XYPair<float>(
			viewportBottomLeft.X + (nearPlaneCoord.X + 1f) * 0.5f * viewportSize.X,
			viewportBottomLeft.Y + (nearPlaneCoord.Y + 1f) * 0.5f * viewportSize.Y
		);
		var result = ConvertDownLeftOriginCoordToRequestedOrigin(downLeftOriginCoord, surfaceSize, coordOrigin);
		if (asFraction) return result;

		var viewportCornerA = ConvertDownLeftOriginCoordToRequestedOrigin(viewportBottomLeft, surfaceSize, coordOrigin);
		var viewportCornerB = ConvertDownLeftOriginCoordToRequestedOrigin(viewportBottomLeft + viewportSize, surfaceSize, coordOrigin);
		var minimum = new XYPair<float>(MathF.Min(viewportCornerA.X, viewportCornerB.X), MathF.Min(viewportCornerA.Y, viewportCornerB.Y));
		var maximum = new XYPair<float>(MathF.Max(viewportCornerA.X, viewportCornerB.X), MathF.Max(viewportCornerA.Y, viewportCornerB.Y));
		return new XYPair<float>(
			Math.Clamp(result.X, minimum.X, MathF.Max(minimum.X, maximum.X - 1f)),
			Math.Clamp(result.Y, minimum.Y, MathF.Max(minimum.Y, maximum.Y - 1f))
		);
	}

	static XYPair<float> ConvertDownLeftOriginCoordToRequestedOrigin(XYPair<float> downLeftOriginCoord, XYPair<float> surfaceSize, DiagonalOrientation2D coordOrigin) {
		return new XYPair<float>(
			coordOrigin.GetHorizontalComponent() switch {
				HorizontalOrientation2D.Right => surfaceSize.X - downLeftOriginCoord.X,
				HorizontalOrientation2D.Left => downLeftOriginCoord.X,
				_ => downLeftOriginCoord.X - surfaceSize.X * 0.5f
			},
			coordOrigin.GetVerticalComponent() switch {
				VerticalOrientation2D.Up => surfaceSize.Y - downLeftOriginCoord.Y,
				VerticalOrientation2D.Down => downLeftOriginCoord.Y,
				_ => downLeftOriginCoord.Y - surfaceSize.Y * 0.5f
			}
		);
	}

	void RefreshViewportBeforeSurfaceQuery(ResourceHandle<Renderer> handle) {
		var rendererData = _loadedRenderers[handle];
		var curTargetSize = rendererData.RenderTarget.ViewportDimensions;
		if (curTargetSize.X <= 0 || curTargetSize.Y <= 0) return;
		var viewportData = rendererData.Viewport;
		RefreshViewportDimensionsIfRenderTargetSizeChanged(handle, ref rendererData, ref viewportData);
	}
	#endregion

	#region Async Captures
	void ScheduleAsyncCaptureFlushIfNecessary() {
		if (_pendingAsyncCaptureFlushIsScheduled) return;
		_pendingAsyncCaptureFlushContinuation ??= FlushAndPollPendingAsyncCaptures;
		_pendingAsyncCaptureFlushIsScheduled = _globals.PrimaryThreadDispatcher.SchedulePrimaryThreadContinuation(_pendingAsyncCaptureFlushContinuation);
	}

	void FlushAndPollPendingAsyncCaptures() {
		_pendingAsyncCaptureFlushIsScheduled = false;
		if (_isDisposed || (_pendingAsyncPicks.Count == 0 && _pendingAsyncScreenshots.Count == 0)) return;
		LocalFrameSynchronizationManager.FlushAllPendingCallbacksHeadless(_globals.PrimaryThreadStallingSupported);
		PollPendingAsyncCaptures();
	}

	void PollPendingAsyncCaptures() {
		for (var i = _pendingAsyncPicks.Count - 1; i >= 0; --i) {
			var pending = _pendingAsyncPicks[i];
			TryGetPickResult(pending.PickId, out var pickedInstanceHandle, out _, out var worldPosition, out var found).ThrowIfFailure();
			if (!found) continue;

			_pendingAsyncPicks.RemoveAt(i);
			PixelPickResult? result = null;
			try {
				if (_sceneBuilder.TryResolvePickedModelInstance(pending.SceneHandle, pickedInstanceHandle) is { } modelInstance) {
					result = new PixelPickResult(modelInstance, Location.FromVector3(worldPosition));
				}
			}
			finally {
				pending.PickRenderer.Dispose();
				pending.Buffer.Dispose();
			}
			pending.Operation.SetResult(result);
		}

		for (var i = _pendingAsyncScreenshots.Count - 1; i >= 0; --i) {
			var pending = _pendingAsyncScreenshots[i];
			if (HasPendingReadback(pending.Buffer.GetHandleWithoutDisposeCheck())) continue;

			_pendingAsyncScreenshots.RemoveAt(i);
			pending.CaptureRenderer.Dispose();
			pending.Buffer.Dispose();
			pending.Operation.SetResult(true);
		}
	}

	bool HasPendingReadback(ResourceHandle<RenderOutputBuffer> bufferHandle) {
		foreach (var pendingReadback in _pendingRenderTargetReadbacks.Values) {
			if (pendingReadback.Builder == this && pendingReadback.BufferHandle == bufferHandle) return true;
		}
		return false;
	}

	void FaultAndDisposePendingAsyncCaptures() {
		var disposedException = new ObjectDisposedException(nameof(IRendererBuilder), "The renderer builder was disposed before the operation completed.");
		for (var i = _pendingAsyncPicks.Count - 1; i >= 0; --i) {
			var pending = _pendingAsyncPicks[i];
			pending.Operation.SetException(disposedException);
		}
		_pendingAsyncPicks.Clear();
		for (var i = _pendingAsyncScreenshots.Count - 1; i >= 0; --i) {
			var pending = _pendingAsyncScreenshots[i];
			pending.Operation.SetException(disposedException);
		}
		_pendingAsyncScreenshots.Clear();
		while (_queuedAsyncScreenshotFiles.Count > 0) {
			var queued = _queuedAsyncScreenshotFiles[0];
			_queuedAsyncScreenshotFiles.RemoveAt(0);
			if (queued.Pool == _globals.StringPool) queued.Pool.Return(queued.FilePath);
		}
		_pendingAsyncPicks.Dispose();
		_pendingAsyncScreenshots.Dispose();
	}

	void ThrowIfPrimaryThreadCanNotBeStalled(string operationDescription, string alternativeMemberName) {
		if (_globals.PrimaryThreadStallingSupported) return;
		throw new NotSupportedException(
			$"{operationDescription} is not supported in the current environment because it blocks the primary thread. " +
			$"Use {alternativeMemberName} instead."
		);
	}
	#endregion

	#region Native Methods
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "submit_view_pick")]
	static extern InteropResult SubmitViewPick(
		UIntPtr viewDescriptorHandle,
		uint x,
		uint y,
		ulong pickId,
		InteropBool includeTransparentObjects,
		InteropBool renderedVerticallyFlipped
	);

	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "try_get_pick_result")]
	static extern InteropResult TryGetPickResult(
		ulong pickId,
		out UIntPtr outModelInstanceHandle,
		out float outDepth,
		out Vector3 outWorldPosition,
		out InteropBool outFound
	);
	#endregion
}
