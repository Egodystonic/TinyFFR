using System;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Resources;
using Egodystonic.TinyFFR.Resources.Memory;
using Egodystonic.TinyFFR.Threading;
using Egodystonic.TinyFFR.World;

namespace Egodystonic.TinyFFR.Rendering.Local;

sealed unsafe partial class LocalRendererBuilder {
	readonly record struct PendingAsyncPick(ulong PickId, TinyFfrAsyncOperation<PixelPickResult?> Operation, RenderOutputBuffer Buffer, Renderer PickRenderer, ResourceHandle<Scene> SceneHandle);
	readonly record struct PendingAsyncScreenshot(TinyFfrAsyncOperation<bool> Operation, RenderOutputBuffer Buffer, Renderer CaptureRenderer);
	readonly record struct QueuedAsyncScreenshotFile(ManagedStringPool Pool, ManagedStringPool.RentedStringHandle FilePath, BitmapSaveConfig? SaveConfig);

	static readonly ArrayPoolBackedVector<QueuedAsyncScreenshotFile> _queuedAsyncScreenshotFiles = new();
	readonly ArrayPoolBackedVector<PendingAsyncPick> _pendingAsyncPicks = new();
	readonly ArrayPoolBackedVector<PendingAsyncScreenshot> _pendingAsyncScreenshots = new();
	Action? _pendingAsyncCaptureFlushContinuation;
	bool _pendingAsyncCaptureFlushIsScheduled;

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

	public TinyFfrAsyncOperation CaptureScreenshotAsync(ResourceHandle<Renderer> handle, ReadOnlySpan<char> bitmapFilePath, BitmapSaveConfig? saveConfig, XYPair<int>? captureResolution) {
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

	public TinyFfrAsyncOperation CaptureScreenshotAsync(ResourceHandle<Renderer> handle, delegate*<XYPair<int>, ReadOnlySpan<TexelRgba32>, void> handler, XYPair<int>? captureResolution, bool lowestAddressesRepresentFrameTop) {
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
}
