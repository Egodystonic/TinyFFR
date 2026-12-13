// Created on 2026-07-14 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Environment.Input;
using Egodystonic.TinyFFR.Environment.Local;
using Egodystonic.TinyFFR.Resources;
using Egodystonic.TinyFFR.Resources.Memory;

namespace Egodystonic.TinyFFR.Rendering;

sealed class BindableRendererCompositorImplProvider : IRendererCompositorImplProvider, IBindableRendererGpuFrameSource {
	readonly record struct AddedRendererData(Renderer BindableRenderer, RenderCompositionType CompositionType, bool IsEnabled) {
		public int? FrameRateCap { get; init; } = null;
		public int FrameRateRatio { get; init; } = 1;
	}

	const string DefaultCompositorName = "Unnamed Bindable Renderer Compositor";
	static nuint _previousHandleId = 0;
	readonly IRendererBuilder _rendererBuilder;
	readonly ResourceHandle<RendererCompositor> _handle;
	readonly string _name;
	readonly ArrayPoolBackedVector<AddedRendererData> _addedRenderers = new();
	readonly bool _preferCpuRenderBuffer;
	RenderOutputBuffer _sharedBuffer;
	ExportableRenderSurface? _gpuSurface;
	IBindableRendererGpuFrameSink? _gpuSink;
	bool _hasDeferredGpuFrame;
	uint _gpuHandleTypesUnsupportedByBuilderMask;
	RendererCompositor _actualCompositor;
	XYPair<int> _sharedBufferSizePixels;
	XYPair<int> _cursorCoordinateSpaceSize = XYPair<int>.Zero;
	Action<XYPair<int>, ReadOnlySpan<TexelRgba32>>? _currentFrameHandler;
	MouseCursorStyle _requestedCursorStyle = MouseCursorStyle.Arrow;
	Action<MouseCursorStyle>? _cursorStyleHandler;
	Renderer? _cursorStyleRequester;
	bool _isDisposed = false;

	public RendererCompositor BindableCompositorInstance => new(_handle, this);

	public BindableRendererCompositorImplProvider(IRendererBuilder rendererBuilder, in BindableRendererCompositorCreationConfig config) {
		ArgumentNullException.ThrowIfNull(rendererBuilder);
		config.ThrowIfInvalid();

		_rendererBuilder = rendererBuilder;

		_handle = ++_previousHandleId;

		_name = config.Name.IsEmpty ? $"{DefaultCompositorName} {_handle.AsInteger:X}" : config.Name.ToString();
		_preferCpuRenderBuffer = config.PreferCpuRenderBuffer;

		CreateSharedBufferAndCompositor(config.DefaultBufferSize, null);
	}

	public static bool IsBindableCompositor(RendererCompositor c) => c.Implementation is BindableRendererCompositorImplProvider;

	static BindableRendererCompositorImplProvider GetBindableImplementationOrThrow(RendererCompositor c) {
		return c.Implementation as BindableRendererCompositorImplProvider ?? throw new InvalidOperationException($"Given {nameof(RendererCompositor)} ({c}) is not a bindable compositor.");
	}

	public static void StartOrContinueHandlingFrames(RendererCompositor c, XYPair<int> bufferSizePixels, XYPair<int> cursorCoordinateSpaceSize, Action<XYPair<int>, ReadOnlySpan<TexelRgba32>> handler) {
		var impl = GetBindableImplementationOrThrow(c);
		impl._cursorCoordinateSpaceSize = cursorCoordinateSpaceSize;

		// Recreating the shared buffer tears down and rebuilds every added renderer, so don't do it just because the control told us the same size again
		if (impl._gpuSurface == null && bufferSizePixels == impl._sharedBufferSizePixels) {
			impl._sharedBuffer.StartReadingFrames(handler, presentFramesTopToBottom: true);
			impl._currentFrameHandler = handler;
			impl.PropagateCursorCoordinateSpaceSizeToAddedRenderers();
			return;
		}

		impl.RecreateSharedBufferAndCompositor(bufferSizePixels, handler);
	}

	void PropagateCursorCoordinateSpaceSizeToAddedRenderers() {
		for (var i = 0; i < _addedRenderers.Count; ++i) {
			BindableRendererImplProvider.GetBindableImplementationOrThrow(_addedRenderers[i].BindableRenderer)
				.SetCursorCoordinateSpaceSizeFromCompositor(_sharedBufferSizePixels, _cursorCoordinateSpaceSize);
		}
	}

	public static bool TryStartOrContinueHandlingGpuFrames(RendererCompositor c, XYPair<int> bufferSizePixels, XYPair<int> cursorCoordinateSpaceSize, IBindableRendererGpuFrameSink sink) {
		ArgumentNullException.ThrowIfNull(sink);
		var impl = GetBindableImplementationOrThrow(c);
		var requiredHandleType = sink.RequiredImageHandleType;
		var requiredHandleTypeBit = 1U << (int) requiredHandleType;
		if (impl._preferCpuRenderBuffer || (impl._gpuHandleTypesUnsupportedByBuilderMask & requiredHandleTypeBit) != 0) return false;
		impl._cursorCoordinateSpaceSize = cursorCoordinateSpaceSize;

		if (impl._gpuSurface is { } surface && surface.Capabilities.ImageHandleType == requiredHandleType) {
			if (bufferSizePixels != impl._sharedBufferSizePixels) {
				surface.Dimensions = bufferSizePixels;
				impl._sharedBufferSizePixels = bufferSizePixels;
			}
			impl.PropagateCursorCoordinateSpaceSizeToAddedRenderers();
			if (!ReferenceEquals(impl._gpuSink, sink)) {
				impl._gpuSink?.OnSurfaceDetached(surface);
				impl._gpuSink = sink;
				sink.OnSurfaceAttached(surface, impl);
			}
			return true;
		}

		if (impl.TryCreateSharedSurface(bufferSizePixels, requiredHandleType) is not { } newSurface) {
			impl._gpuHandleTypesUnsupportedByBuilderMask |= requiredHandleTypeBit;
			Console.WriteLine($"GPU shared frames are unavailable: " +
				$"This platform/device cannot create exportable render surfaces with handle type {requiredHandleType} for compositor '{impl._name}'. " +
				$"Falling back to CPU-copied frames.");
			return false;
		}
		impl.DisposeSharedTargetAndCompositor();
		impl.CreateCompositorOnSharedSurface(newSurface, bufferSizePixels, sink);
		return true;
	}

	public static void SetCursorStyleHandler(RendererCompositor c, Action<MouseCursorStyle>? handler) {
		var impl = GetBindableImplementationOrThrow(c);
		impl._cursorStyleHandler = handler;
		handler?.Invoke(impl._requestedCursorStyle);
	}

	internal void OnAttachedRendererCursorStyleRequested(Renderer requester, MouseCursorStyle style) {
		for (var i = 0; i < _addedRenderers.Count; ++i) {
			if (_addedRenderers[i].BindableRenderer != requester) continue;
			if (!_addedRenderers[i].IsEnabled) return;
			_cursorStyleRequester = requester;
			ApplyRequestedCursorStyle(style);
			return;
		}
	}

	void ApplyRequestedCursorStyle(MouseCursorStyle style) {
		_requestedCursorStyle = style;
		_cursorStyleHandler?.Invoke(style);
	}

	public static void StopHandlingFrames(RendererCompositor c) {
		var impl = GetBindableImplementationOrThrow(c);
		if (impl._gpuSurface != null) {
			impl.RecreateSharedBufferAndCompositor(impl._sharedBufferSizePixels, null);
			return;
		}
		impl._sharedBuffer.StopReadingFrames(cancelQueuedFrames: true);
		impl._currentFrameHandler = null;
	}

	void RecreateSharedBufferAndCompositor(XYPair<int> size, Action<XYPair<int>, ReadOnlySpan<TexelRgba32>>? handler) {
		DisposeSharedTargetAndCompositor();
		CreateSharedBufferAndCompositor(size, handler);
	}

	void DisposeSharedTargetAndCompositor() {
		// We stop frame reading + wait for GPU to fast-dispose all internal back buffer resources to avoid catastrophic VRAM
		// runaway when the UI control is resized over a number of frames (e.g. user drags window corner)
		if (_gpuSurface == null) _sharedBuffer.StopReadingFrames(cancelQueuedFrames: true);
		_actualCompositor.WaitForGpu();
		_actualCompositor.Dispose();
		for (var i = 0; i < _addedRenderers.Count; ++i) {
			BindableRendererImplProvider.GetBindableImplementationOrThrow(_addedRenderers[i].BindableRenderer).DisposeActualRendererForCompositorRecreation();
		}
		DisposeSharedTarget();
	}

	void DisposeSharedTarget() {
		if (_gpuSurface is { } surface) {
			var sink = _gpuSink;
			_gpuSink = null;
			_gpuSurface = null;
			_hasDeferredGpuFrame = false;
			sink?.OnSurfaceDetached(surface);
			surface.Dispose();
			return;
		}
		_sharedBuffer.Dispose();
	}

	void CreateSharedBufferAndCompositor(XYPair<int> size, Action<XYPair<int>, ReadOnlySpan<TexelRgba32>>? handler) {
		_sharedBufferSizePixels = size;
		_sharedBuffer = _rendererBuilder.CreateRenderOutputBuffer(new RenderOutputBufferCreationConfig {
			OptimizeForTopToBottomReadback = true,
			Name = $"{_name} output buffer",
			TextureDimensions = size
		});
		if (handler != null) _sharedBuffer.StartReadingFrames(handler, presentFramesTopToBottom: true);
		_currentFrameHandler = handler;
		_actualCompositor = _rendererBuilder.CreateCompositor(_sharedBuffer, _name);
		RecreateAddedRenderersOnSharedTarget(_sharedBuffer);
	}

	ExportableRenderSurface? TryCreateSharedSurface(XYPair<int> size, ExportableRenderSurfaceImageHandleType imageHandleType) {
		return _rendererBuilder.TryCreateExportableRenderSurface(new ExportableRenderSurfaceCreationConfig {
			Name = $"{_name} exportable surface",
			Dimensions = size,
			RequiredImageHandleType = imageHandleType
		});
	}

	void CreateCompositorOnSharedSurface(ExportableRenderSurface surface, XYPair<int> size, IBindableRendererGpuFrameSink sink) {
		_sharedBufferSizePixels = size;
		_gpuSurface = surface;
		_currentFrameHandler = null;
		_actualCompositor = _rendererBuilder.CreateCompositor(surface, _name);
		RecreateAddedRenderersOnSharedTarget(surface);
		_gpuSink = sink;
		sink.OnSurfaceAttached(surface, this);
	}

	void RecreateAddedRenderersOnSharedTarget<TSharedTarget>(TSharedTarget sharedTarget) where TSharedTarget : IRenderTarget, IResource<TSharedTarget> {
		for (var i = 0; i < _addedRenderers.Count; ++i) {
			var entry = _addedRenderers[i];
			var actualRenderer = BindableRendererImplProvider.GetBindableImplementationOrThrow(entry.BindableRenderer).RecreateActualRendererOnSharedTarget(sharedTarget, _sharedBufferSizePixels, _cursorCoordinateSpaceSize);
			_actualCompositor.Add(actualRenderer, entry.CompositionType);
			if (!entry.IsEnabled) _actualCompositor.SetEnabledState(actualRenderer, false);
			if (entry.FrameRateCap != null) _actualCompositor.SetRendererFrameRateCap(actualRenderer, entry.FrameRateCap);
			if (entry.FrameRateRatio != 1) _actualCompositor.SetRendererFrameRateRatio(actualRenderer, entry.FrameRateRatio);
		}
	}

	public void Add(ResourceHandle<RendererCompositor> handle, Renderer renderer, RenderCompositionType compositionType) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		ThrowIfDisposed();

		if (renderer.Implementation is not BindableRendererImplProvider bindableImpl) {
			throw new ArgumentException(
				$"{renderer} is not a bindable renderer. Only renderers created via '{nameof(IntegrationRenderingExtensions.CreateBindableRenderer)}' can be added to a bindable {nameof(RendererCompositor)}.",
				nameof(renderer)
			);
		}
		for (var i = 0; i < _addedRenderers.Count; ++i) {
			if (_addedRenderers[i].BindableRenderer == renderer) {
				throw new ArgumentException($"{renderer} has already been added to {BindableCompositorInstance}.", nameof(renderer));
			}
		}

		var actualRenderer = _gpuSurface is { } surface
			? bindableImpl.AttachToCompositor(this, surface, _sharedBufferSizePixels, _cursorCoordinateSpaceSize)
			: bindableImpl.AttachToCompositor(this, _sharedBuffer, _sharedBufferSizePixels, _cursorCoordinateSpaceSize);
		_actualCompositor.Add(actualRenderer, compositionType);
		_addedRenderers.Add(new(renderer, compositionType, true));
	}

	public void SetEnabledState(ResourceHandle<RendererCompositor> handle, Renderer renderer, bool newEnabledState) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		ThrowIfDisposed();

		for (var i = 0; i < _addedRenderers.Count; ++i) {
			if (_addedRenderers[i].BindableRenderer != renderer) continue;
			_addedRenderers[i] = _addedRenderers[i] with { IsEnabled = newEnabledState };
			_actualCompositor.SetEnabledState(BindableRendererImplProvider.GetBindableImplementationOrThrow(renderer).ActualRenderer, newEnabledState);
			if (!newEnabledState && _cursorStyleRequester == renderer) {
				_cursorStyleRequester = null;
				ApplyRequestedCursorStyle(MouseCursorStyle.Arrow);
			}
			return;
		}

		throw new ArgumentException($"{renderer} has not been added to {BindableCompositorInstance}.", nameof(renderer));
	}

	int GetAddedRendererIndexOrThrow(Renderer renderer) {
		for (var i = 0; i < _addedRenderers.Count; ++i) {
			if (_addedRenderers[i].BindableRenderer == renderer) return i;
		}
		throw new ArgumentException($"{renderer} has not been added to {BindableCompositorInstance}.", nameof(renderer));
	}

	public void SetRendererFrameRateCap(ResourceHandle<RendererCompositor> handle, Renderer renderer, int? maxFramesPerSecond) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		ThrowIfDisposed();

		var index = GetAddedRendererIndexOrThrow(renderer);
		_actualCompositor.SetRendererFrameRateCap(BindableRendererImplProvider.GetBindableImplementationOrThrow(renderer).ActualRenderer, maxFramesPerSecond);
		_addedRenderers[index] = _addedRenderers[index] with { FrameRateCap = maxFramesPerSecond };
	}

	public int? GetRendererFrameRateCap(ResourceHandle<RendererCompositor> handle, Renderer renderer) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		ThrowIfDisposed();
		return _addedRenderers[GetAddedRendererIndexOrThrow(renderer)].FrameRateCap;
	}

	public void SetRendererFrameRateRatio(ResourceHandle<RendererCompositor> handle, Renderer renderer, int ratioDenominator) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		ThrowIfDisposed();

		var index = GetAddedRendererIndexOrThrow(renderer);
		_actualCompositor.SetRendererFrameRateRatio(BindableRendererImplProvider.GetBindableImplementationOrThrow(renderer).ActualRenderer, ratioDenominator);
		_addedRenderers[index] = _addedRenderers[index] with { FrameRateRatio = ratioDenominator };
	}

	public int GetRendererFrameRateRatio(ResourceHandle<RendererCompositor> handle, Renderer renderer) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		ThrowIfDisposed();
		return _addedRenderers[GetAddedRendererIndexOrThrow(renderer)].FrameRateRatio;
	}

	public unsafe IndirectEnumerable<RendererCompositor, Renderer> GetAddedRenderers(ResourceHandle<RendererCompositor> handle) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		ThrowIfDisposed();

		static int GetCount(RendererCompositor c) => ((BindableRendererCompositorImplProvider) c.Implementation)._addedRenderers.Count;
		static int GetVersion(RendererCompositor c) => ((BindableRendererCompositorImplProvider) c.Implementation)._addedRenderers.Version;
		static Renderer GetItem(RendererCompositor c, int index) => ((BindableRendererCompositorImplProvider) c.Implementation)._addedRenderers[index].BindableRenderer;

		return new IndirectEnumerable<RendererCompositor, Renderer>(
			BindableCompositorInstance,
			_addedRenderers.Version,
			&GetCount,
			&GetVersion,
			&GetItem
		);
	}

	public void RenderAll(ResourceHandle<RendererCompositor> handle) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		ThrowIfDisposed();
		if (_gpuSurface is { } surface && _gpuSink is { } sink) {
			if (!sink.CanAcceptFrame) {
				_hasDeferredGpuFrame = true;
				return;
			}
			_hasDeferredGpuFrame = false;
			_actualCompositor.RenderAll();
			sink.OnFrameRendered(surface);
			return;
		}
		_actualCompositor.RenderAll();
	}

	public int MaxFramesInFlight {
		get {
			var result = Int32.MaxValue;
			for (var i = 0; i < _addedRenderers.Count; ++i) {
				var bindableImpl = BindableRendererImplProvider.GetBindableImplementationOrThrow(_addedRenderers[i].BindableRenderer);
				if (bindableImpl.SynchronizesWithGpu && bindableImpl.MaxFramesInFlight < result) result = bindableImpl.MaxFramesInFlight;
			}
			return result == Int32.MaxValue ? BindableRendererImplProvider.MaxFramesInFlightWhenUnsynchronized : result;
		}
	}

	void IBindableRendererGpuFrameSource.RenderDeferredFrameIfPending() {
		if (_isDisposed || !_hasDeferredGpuFrame || _gpuSurface is not { } surface || _gpuSink is not { } sink || !sink.CanAcceptFrame) return;
		_hasDeferredGpuFrame = false;
		_actualCompositor.RenderAll();
		sink.OnFrameRendered(surface);
	}

	public void WaitForGpu(ResourceHandle<RendererCompositor> handle) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		ThrowIfDisposed();
		_actualCompositor.WaitForGpu();
	}

	public Window? GetWindow(ResourceHandle<RendererCompositor> handle) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		ThrowIfDisposed();
		return _actualCompositor.TargetWindow;
	}
	public RenderOutputBuffer? GetBuffer(ResourceHandle<RendererCompositor> handle) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		ThrowIfDisposed();
		return _actualCompositor.TargetBuffer;
	}

	public string GetNameAsNewStringObject(ResourceHandle<RendererCompositor> handle) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		return _name;
	}
	public int GetNameLength(ResourceHandle<RendererCompositor> handle) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		return _name.Length;
	}
	public void CopyName(ResourceHandle<RendererCompositor> handle, Span<char> destinationBuffer) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		_name.CopyTo(destinationBuffer);
	}

	public bool IsDisposed(ResourceHandle<RendererCompositor> handle) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		return _isDisposed;
	}
	public void Dispose(ResourceHandle<RendererCompositor> handle) => Dispose(handle, disposeContainedRenderers: false);
	public void Dispose(ResourceHandle<RendererCompositor> handle, bool disposeContainedRenderers) {
		ThrowIfHandleDoesNotBelongToThisInstance(handle);
		if (_isDisposed) return;
		try {
			_actualCompositor.Dispose();
			for (var i = _addedRenderers.Count - 1; i >= 0; --i) {
				var bindableImpl = BindableRendererImplProvider.GetBindableImplementationOrThrow(_addedRenderers[i].BindableRenderer);
				if (disposeContainedRenderers) bindableImpl.DisposeDueToOwningCompositorDisposal();
				else bindableImpl.DetachFromCompositor();
			}
			DisposeSharedTarget();
			_addedRenderers.Dispose();
			_cursorStyleHandler = null;
		}
		finally {
			_isDisposed = true;
		}
	}

	void ThrowIfDisposed() {
		if (_isDisposed) throw new ObjectDisposedException(nameof(RendererCompositor));
	}

	void ThrowIfHandleDoesNotBelongToThisInstance(ResourceHandle<RendererCompositor> handle) {
		if (handle != _handle) {
			throw new InvalidOperationException($"This {nameof(RendererCompositor)} was not constructed or deserialized correctly (implementation object does not match handle).");
		}
	}
}
