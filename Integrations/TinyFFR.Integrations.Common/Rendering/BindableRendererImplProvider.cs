// Created on 2025-08-21 by Ben Bowen
// (c) Egodystonic / TinyFFR 2025

using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Environment.Input;
using Egodystonic.TinyFFR.Environment.Local;
using Egodystonic.TinyFFR.Factory;
using Egodystonic.TinyFFR.Resources;
using Egodystonic.TinyFFR.Resources.Memory;
using Egodystonic.TinyFFR.World;
using Egodystonic.TinyFFR.Threading;

namespace Egodystonic.TinyFFR.Rendering;

sealed class BindableRendererImplProvider : IRendererImplProvider, IBindableRendererGpuFrameSource {
	enum ViewportOverrideKind { None, Fraction, Pixel }

	const string DefaultRendererName = "Unnamed Bindable Renderer";
	static nuint _previousHandleId = 0;
	readonly IRendererBuilder _rendererBuilder;
	readonly ResourceHandle<Renderer> _handle;
	readonly string _name;
	readonly ResourceGroup _sceneAndCamera;
	readonly bool _autoUpdateCameraAspectRatio;
	readonly bool _preferCpuRenderBuffer;
	readonly int _gpuSynchronizationFrameBufferCount;
	readonly int _maxFramesInFlight;
	byte[] _serializedConfig;
	Renderer _actualRenderer;
	RenderOutputBuffer _actualRendererTarget;
	ExportableRenderSurface? _gpuSurface;
	IBindableRendererGpuFrameSink? _gpuSink;
	bool _hasDeferredGpuFrame;
	uint _gpuHandleTypesUnsupportedByBuilderMask;
	XYPair<int> _bufferSizePixels;
	XYPair<int> _cursorCoordinateSpaceSize = XYPair<int>.Zero;
	bool? _frustumCullingEnabled;
	ViewportOverrideKind _viewportOverrideKind = ViewportOverrideKind.None;
	Orientation2D _viewportAnchor;
	XYPair<float> _viewportFractionalOffset;
	XYPair<float> _viewportFractionalDimensions;
	XYPair<int> _viewportPixelOffset;
	XYPair<int> _viewportPixelDimensions;
	Action<XYPair<int>, ReadOnlySpan<TexelRgba32>>? _currentFrameHandler;
	BindableRendererCompositorImplProvider? _attachedCompositor;
	MouseCursorStyle _requestedCursorStyle = MouseCursorStyle.Arrow;
	Action<MouseCursorStyle>? _cursorStyleHandler;
	bool _isDisposed = false;

	public Renderer BindableRendererInstance => new(_handle, this);
	internal Renderer ActualRenderer => _actualRenderer;

	XYPair<float> CursorCoordinateScaling {
		get {
			if (_cursorCoordinateSpaceSize.X <= 0 || _cursorCoordinateSpaceSize.Y <= 0) return new XYPair<float>(1f, 1f);
			return _bufferSizePixels.Cast<float>() / _cursorCoordinateSpaceSize.Cast<float>();
		}
	}

	public BindableRendererImplProvider(IRendererBuilder rendererBuilder, IResourceAllocator allocator, Scene scene, Camera camera, in BindableRendererCreationConfig config) {
		ArgumentNullException.ThrowIfNull(rendererBuilder);
		ArgumentNullException.ThrowIfNull(allocator);
		config.ThrowIfInvalid();

		_rendererBuilder = rendererBuilder;

		_handle = ++_previousHandleId;

		_name = config.Name.IsEmpty ? $"{DefaultRendererName} {_handle.AsInteger:X}" : config.Name.ToString();

		// Adding these to a group adds a dependency meaning users can't dispose the camera or group before this renderer is disposed
		_sceneAndCamera = allocator.CreateResourceGroup(disposeContainedResourcesWhenDisposed: false, name: config.Name, initialCapacity: 2);
		_sceneAndCamera.Add(scene);
		_sceneAndCamera.Add(camera);
		_sceneAndCamera.Seal();

		_autoUpdateCameraAspectRatio = config.AutoUpdateCameraAspectRatio;
		_preferCpuRenderBuffer = config.PreferCpuRenderBuffer;
		_gpuSynchronizationFrameBufferCount = config.GpuSynchronizationFrameBufferCount;
		_maxFramesInFlight = MapGpuSynchronizationFrameBufferCountToMaxFramesInFlight(_gpuSynchronizationFrameBufferCount);
		_serializedConfig = new byte[BindableRendererCreationConfig.GetHeapStorageFormattedLength(config)];
		BindableRendererCreationConfig.AllocateAndConvertToHeapStorage(_serializedConfig, config);

		CreateTargetBuffer(config.DefaultBufferSize, null);
	}

	public static bool IsBindableRenderer(Renderer r) => r.Implementation is BindableRendererImplProvider;

	internal const int MaxFramesInFlightWhenUnsynchronized = 2;
	const int MaxFramesInFlightCap = 3;

	internal static int MapGpuSynchronizationFrameBufferCountToMaxFramesInFlight(int gpuSynchronizationFrameBufferCount) {
		if (gpuSynchronizationFrameBufferCount < 0) return MaxFramesInFlightWhenUnsynchronized;
		return Int32.Clamp(gpuSynchronizationFrameBufferCount, 1, MaxFramesInFlightCap);
	}

	internal bool SynchronizesWithGpu => _gpuSynchronizationFrameBufferCount >= 0;
	public int MaxFramesInFlight => _maxFramesInFlight;

	internal static BindableRendererImplProvider GetBindableImplementationOrThrow(Renderer r) {
		return r.Implementation as BindableRendererImplProvider ?? throw new InvalidOperationException($"Given {nameof(Renderer)} ({r}) is not a bindable renderer.");
	}

	public static void StartOrContinueHandlingFrames(Renderer r, XYPair<int> bufferSizePixels, XYPair<int> cursorCoordinateSpaceSize, Action<XYPair<int>, ReadOnlySpan<TexelRgba32>> handler) {
		var impl = GetBindableImplementationOrThrow(r);
		impl.ThrowIfAttachedToCompositor();
		impl._cursorCoordinateSpaceSize = cursorCoordinateSpaceSize;

		if (impl._gpuSurface == null && bufferSizePixels == impl._bufferSizePixels) {
			impl._actualRendererTarget.StartReadingFrames(handler, presentFramesTopToBottom: true);
			impl._currentFrameHandler = handler;
			return;
		}

		impl.RecreateTargetBuffer(bufferSizePixels, handler);
	}

	public static bool TryStartOrContinueHandlingGpuFrames(Renderer r, XYPair<int> bufferSizePixels, XYPair<int> cursorCoordinateSpaceSize, IBindableRendererGpuFrameSink sink) {
		ArgumentNullException.ThrowIfNull(sink);
		var impl = GetBindableImplementationOrThrow(r);
		impl.ThrowIfAttachedToCompositor();
		var requiredHandleType = sink.RequiredImageHandleType;
		var requiredHandleTypeBit = 1U << (int) requiredHandleType;
		if (impl._preferCpuRenderBuffer || (impl._gpuHandleTypesUnsupportedByBuilderMask & requiredHandleTypeBit) != 0) return false;
		impl._cursorCoordinateSpaceSize = cursorCoordinateSpaceSize;

		if (impl._gpuSurface is { } surface && surface.Capabilities.ImageHandleType == requiredHandleType) {
			if (bufferSizePixels != impl._bufferSizePixels) {
				surface.Dimensions = bufferSizePixels;
				impl._bufferSizePixels = bufferSizePixels;
			}
			if (!ReferenceEquals(impl._gpuSink, sink)) {
				impl._gpuSink?.OnSurfaceDetached(surface);
				impl._gpuSink = sink;
				sink.OnSurfaceAttached(surface, impl);
			}
			return true;
		}

		if (impl.TryCreateGpuSurface(bufferSizePixels, requiredHandleType) is not { } newSurface) {
			impl._gpuHandleTypesUnsupportedByBuilderMask |= requiredHandleTypeBit;
			Console.WriteLine($"GPU shared frames are unavailable: " +
				$"This platform/device cannot create exportable render surfaces with handle type {requiredHandleType} for renderer '{impl._name}'. " +
				$"Falling back to CPU-copied frames.");
			return false;
		}
		impl.DisposeCurrentOutput();
		impl.AttachGpuSurface(newSurface, bufferSizePixels, sink);
		return true;
	}

	public static void SetCursorStyleHandler(Renderer r, Action<MouseCursorStyle>? handler) {
		var impl = GetBindableImplementationOrThrow(r);
		if (handler != null) impl.ThrowIfAttachedToCompositor();
		impl._cursorStyleHandler = handler;
		handler?.Invoke(impl._requestedCursorStyle);
	}

	public static void StopHandlingFrames(Renderer r) {
		var impl = GetBindableImplementationOrThrow(r);
		impl.ThrowIfAttachedToCompositor();
		if (impl._gpuSurface != null) {
			impl.RecreateTargetBuffer(impl._bufferSizePixels, null);
			return;
		}
		impl._actualRendererTarget.StopReadingFrames(cancelQueuedFrames: true);
		impl._currentFrameHandler = null;
	}

	void RecreateTargetBuffer(XYPair<int> size, Action<XYPair<int>, ReadOnlySpan<TexelRgba32>>? handler) {
		DisposeCurrentOutput();
		CreateTargetBuffer(size, handler);
	}

	void DisposeCurrentOutput() {
		// We stop frame reading + wait for GPU to fast-dispose all internal back buffer resources to avoid catastrophic VRAM
		// runaway when the UI control is resized over a number of frames (e.g. user drags window corner)
		if (_gpuSurface is { } surface) {
			_actualRenderer.WaitForGpu();
			_actualRenderer.Dispose();
			var sink = _gpuSink;
			_gpuSink = null;
			_gpuSurface = null;
			sink?.OnSurfaceDetached(surface);
			surface.Dispose();
			return;
		}
		_actualRendererTarget.StopReadingFrames(cancelQueuedFrames: true);
		_actualRenderer.WaitForGpu();
		_actualRenderer.Dispose();
		_actualRendererTarget.Dispose();
	}

	ExportableRenderSurface? TryCreateGpuSurface(XYPair<int> size, ExportableRenderSurfaceImageHandleType imageHandleType) {
		return _rendererBuilder.TryCreateExportableRenderSurface(new ExportableRenderSurfaceCreationConfig {
			Name = $"{_name} exportable surface",
			Dimensions = size,
			RequiredImageHandleType = imageHandleType
		});
	}

	void AttachGpuSurface(ExportableRenderSurface surface, XYPair<int> size, IBindableRendererGpuFrameSink sink) {
		_bufferSizePixels = size;
		_gpuSurface = surface;
		_currentFrameHandler = null;
		CreateActualRenderer(surface);
		_gpuSink = sink;
		sink.OnSurfaceAttached(surface, this);
	}

	void CreateTargetBuffer(XYPair<int> size, Action<XYPair<int>, ReadOnlySpan<TexelRgba32>>? handler) {
		_bufferSizePixels = size;
		_actualRendererTarget = _rendererBuilder.CreateRenderOutputBuffer(new RenderOutputBufferCreationConfig {
			OptimizeForTopToBottomReadback = true,
			Name = $"{_name} output buffer",
			TextureDimensions = size
		});
		if (handler != null) _actualRendererTarget.StartReadingFrames(handler, presentFramesTopToBottom: true);
		_currentFrameHandler = handler;
		CreateActualRenderer(_actualRendererTarget);
	}

	void CreateActualRenderer<TRenderTarget>(TRenderTarget target) where TRenderTarget : IRenderTarget, IResource<TRenderTarget> {
		var scene = _sceneAndCamera.GetNthResourceOfType<Scene>(0);
		var camera = _sceneAndCamera.GetNthResourceOfType<Camera>(0);
		_actualRenderer = _rendererBuilder.CreateRenderer(
			scene,
			camera,
			target,
			BindableRendererCreationConfig.ConvertFromAllocatedHeapStorage(_serializedConfig).BaseConfig with { Name = _name }
		);
		if (_frustumCullingEnabled is { } frustumCullingEnabled) _actualRenderer.SetFrustumCullingEnabled(frustumCullingEnabled);
		switch (_viewportOverrideKind) {
			case ViewportOverrideKind.Fraction:
				_actualRenderer.SetRenderSubAreaFraction(_viewportAnchor, _viewportFractionalOffset, _viewportFractionalDimensions);
				break;
			case ViewportOverrideKind.Pixel:
				_actualRenderer.SetRenderSubAreaPixels(_viewportAnchor, _viewportPixelOffset, _viewportPixelDimensions);
				break;
		}
		if (_autoUpdateCameraAspectRatio && target.ViewportDimensions.Ratio is { } ratio) camera.SetAspectRatio(ratio);
	}

	internal Renderer AttachToCompositor<TSharedTarget>(BindableRendererCompositorImplProvider compositor, TSharedTarget sharedTarget, XYPair<int> sharedBufferSizePixels, XYPair<int> cursorCoordinateSpaceSize) where TSharedTarget : IRenderTarget, IResource<TSharedTarget> {
		if (_isDisposed) throw new ObjectDisposedException(nameof(Renderer));
		if (_attachedCompositor != null) {
			throw new InvalidOperationException($"{BindableRendererInstance} has already been added to a bindable {nameof(RendererCompositor)}.");
		}
		if (_currentFrameHandler != null || _gpuSurface != null) {
			throw new InvalidOperationException($"{BindableRendererInstance} is currently supplying frames directly (e.g. to a scene view control). Unbind it before adding it to a {nameof(RendererCompositor)}.");
		}

		_actualRenderer.Dispose();
		_actualRendererTarget.Dispose();
		_attachedCompositor = compositor;
		_bufferSizePixels = sharedBufferSizePixels;
		_cursorCoordinateSpaceSize = cursorCoordinateSpaceSize;
		CreateActualRenderer(sharedTarget);
		return _actualRenderer;
	}

	internal void DisposeActualRendererForCompositorRecreation() => _actualRenderer.Dispose();

	internal Renderer RecreateActualRendererOnSharedTarget<TSharedTarget>(TSharedTarget sharedTarget, XYPair<int> sharedBufferSizePixels, XYPair<int> cursorCoordinateSpaceSize) where TSharedTarget : IRenderTarget, IResource<TSharedTarget> {
		_bufferSizePixels = sharedBufferSizePixels;
		_cursorCoordinateSpaceSize = cursorCoordinateSpaceSize;
		CreateActualRenderer(sharedTarget);
		return _actualRenderer;
	}

	internal void SetCursorCoordinateSpaceSizeFromCompositor(XYPair<int> sharedBufferSizePixels, XYPair<int> cursorCoordinateSpaceSize) {
		_bufferSizePixels = sharedBufferSizePixels;
		_cursorCoordinateSpaceSize = cursorCoordinateSpaceSize;
	}

	internal void DetachFromCompositor() {
		_actualRenderer.Dispose();
		_attachedCompositor = null;
		_cursorCoordinateSpaceSize = XYPair<int>.Zero;
		CreateTargetBuffer(BindableRendererCreationConfig.ConvertFromAllocatedHeapStorage(_serializedConfig).DefaultBufferSize, null);
	}

	internal void DisposeDueToOwningCompositorDisposal() {
		if (_isDisposed) return;
		try {
			_actualRenderer.Dispose();
			_sceneAndCamera.Dispose();
			BindableRendererCreationConfig.DisposeAllocatedHeapStorage(_serializedConfig);
		}
		finally {
			_isDisposed = true;
		}
	}

	void ThrowIfAttachedToCompositor() {
		if (_attachedCompositor != null) {
			throw new InvalidOperationException($"{BindableRendererInstance} has been added to a bindable {nameof(RendererCompositor)}; frame handling is controlled by that compositor.");
		}
	}

	public bool IsDisposed(ResourceHandle<Renderer> handle) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		return _isDisposed;
	}
	public void Dispose(ResourceHandle<Renderer> handle) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		if (_isDisposed) return;
		if (_attachedCompositor != null) {
			throw new InvalidOperationException(
				$"{BindableRendererInstance} has been added to a bindable {nameof(RendererCompositor)} and can not be disposed directly. " +
				$"Dispose the compositor instead (with 'disposeContainedRenderers' set to true to also dispose this renderer)."
			);
		}
		try {
			_actualRenderer.Dispose();
			if (_gpuSurface is { } surface) {
				var sink = _gpuSink;
				_gpuSink = null;
				_gpuSurface = null;
				sink?.OnSurfaceDetached(surface);
				surface.Dispose();
			}
			else {
				_actualRendererTarget.Dispose();
			}
			_sceneAndCamera.Dispose();
			BindableRendererCreationConfig.DisposeAllocatedHeapStorage(_serializedConfig);
			_cursorStyleHandler = null;
		}
		finally {
			_isDisposed = true;
		}
	}

	void ThrowIfHandleDoesNotBelongToThisInstance(ResourceHandle<Renderer> handle) {
		if (handle != _handle) {
			throw new InvalidOperationException($"This {nameof(Renderer)} was not constructed or deserialized correctly (implementation object does not match handle).");
		}
	}


	public string GetNameAsNewStringObject(ResourceHandle<Renderer> handle) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		return _name;
	}
	public int GetNameLength(ResourceHandle<Renderer> handle) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		return _name.Length;
	}
	public void CopyName(ResourceHandle<Renderer> handle, Span<char> destinationBuffer) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		_name.CopyTo(destinationBuffer);
	}
	public void Render(ResourceHandle<Renderer> handle) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		if (_gpuSurface is { } surface && _gpuSink is { } sink) {
			if (!sink.CanAcceptFrame) {
				_hasDeferredGpuFrame = true;
				return;
			}
			_hasDeferredGpuFrame = false;
			_actualRenderer.Render();
			sink.OnFrameRendered(surface);
			return;
		}
		_actualRenderer.Render();
	}

	void IBindableRendererGpuFrameSource.RenderDeferredFrameIfPending() {
		if (_isDisposed || !_hasDeferredGpuFrame || _gpuSurface is not { } surface || _gpuSink is not { } sink || !sink.CanAcceptFrame) return;
		_hasDeferredGpuFrame = false;
		_actualRenderer.Render();
		sink.OnFrameRendered(surface);
	}
	public void SetQualityConfig(ResourceHandle<Renderer> handle, RenderQualityConfig newConfig) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);

		var config = BindableRendererCreationConfig.ConvertFromAllocatedHeapStorage(_serializedConfig);
		config = config with { Quality = newConfig };
		BindableRendererCreationConfig.DisposeAllocatedHeapStorage(_serializedConfig);
		var newConfigSize = BindableRendererCreationConfig.GetHeapStorageFormattedLength(config);
		if (newConfigSize != _serializedConfig.Length) Array.Resize(ref _serializedConfig, newConfigSize);
		BindableRendererCreationConfig.AllocateAndConvertToHeapStorage(_serializedConfig, config);

		_actualRenderer.SetQuality(newConfig);
	}
	public void SetFrustumCullingEnabled(ResourceHandle<Renderer> handle, bool enabled) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		_frustumCullingEnabled = enabled;
		_actualRenderer.SetFrustumCullingEnabled(enabled);
	}

	public void SetTargetViewportDimensionsByFraction(ResourceHandle<Renderer> handle, Orientation2D anchor, XYPair<float> fractionalOffset, XYPair<float> fractionalDimensions) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		_viewportOverrideKind = ViewportOverrideKind.Fraction;
		_viewportAnchor = anchor;
		_viewportFractionalOffset = fractionalOffset;
		_viewportFractionalDimensions = fractionalDimensions;
		_actualRenderer.SetRenderSubAreaFraction(anchor, fractionalOffset, fractionalDimensions);
	}
	public XYPair<int> GetTargetViewportDimensionsByPixel(ResourceHandle<Renderer> handle) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		return _actualRenderer.GetRenderSubAreaPixelDimensions();
	}

	public XYPair<int> GetTargetViewportOffsetByPixel(ResourceHandle<Renderer> handle, DiagonalOrientation2D coordOrigin) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		return _actualRenderer.GetRenderSubAreaPixelOffset(coordOrigin);
	}

	public XYPair<int> GetTargetDimensionsByPixel(ResourceHandle<Renderer> handle) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		return _bufferSizePixels;
	}

	public XYPair<int> GetTargetLogicalDimensions(ResourceHandle<Renderer> handle) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		return _cursorCoordinateSpaceSize is { X: > 0, Y: > 0 } ? _cursorCoordinateSpaceSize : _bufferSizePixels;
	}

	public bool GetRendersVerticallyFlipped(ResourceHandle<Renderer> handle) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		return _actualRenderer.RendersVerticallyFlipped;
	}

	public void SetTargetCursorStyle(ResourceHandle<Renderer> handle, MouseCursorStyle style) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		_requestedCursorStyle = style;
		if (_attachedCompositor != null) _attachedCompositor.OnAttachedRendererCursorStyleRequested(BindableRendererInstance, style);
		else _cursorStyleHandler?.Invoke(style);
	}

	public void MarkSubAreaAsHandledDownstream(ResourceHandle<Renderer> handle, bool isHandledDownstream) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		_actualRenderer.MarkSubAreaAsHandledDownstream(isHandledDownstream);
	}

	public void SetTargetViewportDimensionsByPixel(ResourceHandle<Renderer> handle, Orientation2D anchor, XYPair<int> fractionalLocation, XYPair<int> pixelDimensions) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		_viewportOverrideKind = ViewportOverrideKind.Pixel;
		_viewportAnchor = anchor;
		_viewportPixelOffset = fractionalLocation;
		_viewportPixelDimensions = pixelDimensions;
		_actualRenderer.SetRenderSubAreaPixels(anchor, fractionalLocation, pixelDimensions);
	}
	public void WaitForGpu(ResourceHandle<Renderer> handle) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		_actualRenderer.WaitForGpu();
	}

	public void CaptureScreenshot(ResourceHandle<Renderer> handle, ReadOnlySpan<char> bitmapFilePath, BitmapSaveConfig? saveConfig, XYPair<int>? captureResolution) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		_actualRenderer.CaptureScreenshot(bitmapFilePath, saveConfig, captureResolution);
	}
	public void CaptureScreenshot(ResourceHandle<Renderer> handle, Action<XYPair<int>, ReadOnlySpan<TexelRgba32>> handler, XYPair<int>? captureResolution, bool lowestAddressesRepresentFrameTop) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		_actualRenderer.CaptureScreenshot(handler, captureResolution, lowestAddressesRepresentFrameTop);
	}
	public unsafe void CaptureScreenshot(ResourceHandle<Renderer> handle, delegate*<XYPair<int>, ReadOnlySpan<TexelRgba32>, void> handler, XYPair<int>? captureResolution, bool lowestAddressesRepresentFrameTop) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		_actualRenderer.CaptureScreenshot(handler, captureResolution, lowestAddressesRepresentFrameTop);
	}
	public TinyFfrAsyncOperation CaptureScreenshotAsync(ResourceHandle<Renderer> handle, ReadOnlySpan<char> bitmapFilePath, BitmapSaveConfig? saveConfig, XYPair<int>? captureResolution) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		return _actualRenderer.CaptureScreenshotAsync(bitmapFilePath, saveConfig, captureResolution);
	}
	public TinyFfrAsyncOperation CaptureScreenshotAsync(ResourceHandle<Renderer> handle, Action<XYPair<int>, ReadOnlySpan<TexelRgba32>> handler, XYPair<int>? captureResolution, bool lowestAddressesRepresentFrameTop) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		return _actualRenderer.CaptureScreenshotAsync(handler, captureResolution, lowestAddressesRepresentFrameTop);
	}
	public unsafe TinyFfrAsyncOperation CaptureScreenshotAsync(ResourceHandle<Renderer> handle, delegate*<XYPair<int>, ReadOnlySpan<TexelRgba32>, void> handler, XYPair<int>? captureResolution, bool lowestAddressesRepresentFrameTop) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		return _actualRenderer.CaptureScreenshotAsync(handler, captureResolution, lowestAddressesRepresentFrameTop);
	}

	public Ray CreateRayFromRenderSurface(ResourceHandle<Renderer> handle, XYPair<int> pixelCoord, DiagonalOrientation2D coordOrigin, bool disableDpiScalingAdjustment) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		if (!disableDpiScalingAdjustment) pixelCoord = pixelCoord.ScaledByReal(CursorCoordinateScaling);
		// The inner renderer targets a buffer, whose viewport dimensions are its texture dimensions by definition, so it can not
		// make this adjustment itself; we pass 'true' downstream for disableDpiScalingAdjustment regardless to indicate the coordinate has already been converted.
		return _actualRenderer.CreateRayFromRenderSurface(pixelCoord, coordOrigin, true);
	}

	public PixelPickResult? PickModelInstanceFromRenderSurface(ResourceHandle<Renderer> handle, XYPair<int> pixelCoord, bool includeTransparentObjects, DiagonalOrientation2D coordOrigin, bool disableDpiScalingAdjustment) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		if (!disableDpiScalingAdjustment) pixelCoord = pixelCoord.ScaledByReal(CursorCoordinateScaling);
		return _actualRenderer.PickModelInstanceFromRenderSurface(pixelCoord, includeTransparentObjects, coordOrigin, true);
	}

	public TinyFfrAsyncOperation<PixelPickResult?> PickModelInstanceFromRenderSurfaceAsync(ResourceHandle<Renderer> handle, XYPair<int> pixelCoord, bool includeTransparentObjects, DiagonalOrientation2D coordOrigin, bool disableDpiScalingAdjustment) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		if (!disableDpiScalingAdjustment) pixelCoord = pixelCoord.ScaledByReal(CursorCoordinateScaling);
		return _actualRenderer.PickModelInstanceFromRenderSurfaceAsync(pixelCoord, includeTransparentObjects, coordOrigin, true);
	}

	public Ray CreateRayFromViewportSurface(ResourceHandle<Renderer> handle, XYPair<int> pixelCoord, DiagonalOrientation2D coordOrigin, bool disableDpiScalingAdjustment) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		if (!disableDpiScalingAdjustment) pixelCoord = pixelCoord.ScaledByReal(CursorCoordinateScaling);
		// The inner renderer targets a buffer, whose viewport dimensions are its texture dimensions by definition, so it can not
		// make this adjustment itself; we pass 'true' downstream for disableDpiScalingAdjustment regardless to indicate the coordinate has already been converted.
		return _actualRenderer.CreateRayFromRenderSubAreaSurface(pixelCoord, coordOrigin, true);
	}

	public PixelPickResult? PickModelInstanceFromViewportSurface(ResourceHandle<Renderer> handle, XYPair<int> pixelCoord, bool includeTransparentObjects, DiagonalOrientation2D coordOrigin, bool disableDpiScalingAdjustment) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		if (!disableDpiScalingAdjustment) pixelCoord = pixelCoord.ScaledByReal(CursorCoordinateScaling);
		return _actualRenderer.PickModelInstanceFromRenderSubAreaSurface(pixelCoord, includeTransparentObjects, coordOrigin, true);
	}

	public TinyFfrAsyncOperation<PixelPickResult?> PickModelInstanceFromViewportSurfaceAsync(ResourceHandle<Renderer> handle, XYPair<int> pixelCoord, bool includeTransparentObjects, DiagonalOrientation2D coordOrigin, bool disableDpiScalingAdjustment) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		if (!disableDpiScalingAdjustment) pixelCoord = pixelCoord.ScaledByReal(CursorCoordinateScaling);
		return _actualRenderer.PickModelInstanceFromRenderSubAreaSurfaceAsync(pixelCoord, includeTransparentObjects, coordOrigin, true);
	}

	XYPair<float> ConvertProjectedCoordToCursorSpace(XYPair<float> projectedCoord, bool disableDpiScalingAdjustment, bool asFraction) {
		if (asFraction || disableDpiScalingAdjustment) return projectedCoord;
		var scaling = CursorCoordinateScaling;
		return new XYPair<float>(projectedCoord.X / scaling.X, projectedCoord.Y / scaling.Y);
	}

	public XYPair<float>? ProjectOnToRenderSurface(ResourceHandle<Renderer> handle, Location location, DiagonalOrientation2D coordOrigin, bool disableDpiScalingAdjustment, bool asFraction) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		if (_actualRenderer.Implementation.ProjectOnToRenderSurface(_actualRenderer.Handle, location, coordOrigin, true, asFraction) is not { } result) return null;
		return ConvertProjectedCoordToCursorSpace(result, disableDpiScalingAdjustment, asFraction);
	}

	public XYPair<float> ProjectOnToRenderSurfaceClamped(ResourceHandle<Renderer> handle, Location location, DiagonalOrientation2D coordOrigin, bool disableDpiScalingAdjustment, bool asFraction, out bool wasClamped) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		var result = _actualRenderer.Implementation.ProjectOnToRenderSurfaceClamped(_actualRenderer.Handle, location, coordOrigin, true, asFraction, out wasClamped);
		return ConvertProjectedCoordToCursorSpace(result, disableDpiScalingAdjustment, asFraction);
	}

	public XYPair<float>? ProjectOnToViewportSurface(ResourceHandle<Renderer> handle, Location location, DiagonalOrientation2D coordOrigin, bool disableDpiScalingAdjustment, bool asFraction) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		if (_actualRenderer.Implementation.ProjectOnToViewportSurface(_actualRenderer.Handle, location, coordOrigin, true, asFraction) is not { } result) return null;
		return ConvertProjectedCoordToCursorSpace(result, disableDpiScalingAdjustment, asFraction);
	}

	public XYPair<float> ProjectOnToViewportSurfaceClamped(ResourceHandle<Renderer> handle, Location location, DiagonalOrientation2D coordOrigin, bool disableDpiScalingAdjustment, bool asFraction, out bool wasClamped) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		var result = _actualRenderer.Implementation.ProjectOnToViewportSurfaceClamped(_actualRenderer.Handle, location, coordOrigin, true, asFraction, out wasClamped);
		return ConvertProjectedCoordToCursorSpace(result, disableDpiScalingAdjustment, asFraction);
	}

	public Scene GetScene(ResourceHandle<Renderer> handle) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		return _actualRenderer.TargetScene;
	}
	public Camera GetCamera(ResourceHandle<Renderer> handle) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		return _actualRenderer.TargetCamera;
	}
	public Window? GetWindow(ResourceHandle<Renderer> handle) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		return _actualRenderer.TargetWindow;
	}
	public RenderOutputBuffer? GetBuffer(ResourceHandle<Renderer> handle) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		return _actualRenderer.TargetBuffer;
	}
}
