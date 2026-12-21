// Created on 2024-11-05 by Ben Bowen
// (c) Egodystonic / TinyFFR 2024

using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Environment.Input;
using Egodystonic.TinyFFR.Environment.Local;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.Interop;
using Egodystonic.TinyFFR.Resources;
using Egodystonic.TinyFFR.Resources.Memory;
using Egodystonic.TinyFFR.Threading;
using Egodystonic.TinyFFR.World;

namespace Egodystonic.TinyFFR.Rendering.Local;

sealed partial class LocalRendererBuilder : IRendererBuilder, IRendererImplProvider, IResourceDirectory<Renderer>, IResourceDirectory<RenderOutputBuffer>, IResourceDirectory<ExportableRenderSurface>, IResourceDirectory<ImportableRenderSurface>, IResourceDirectory<RendererCompositor>, IDisposable, ILocalResourceImplProvider {
	enum RenderOrdering { Standalone, First, Middle, Last }

	[StructLayout(LayoutKind.Explicit)]
	readonly struct RenderTargetUnion : IRenderTarget, IEquatable<RenderTargetUnion> {
		const int UnionRenderTargetOffset = 8;
		[FieldOffset(0)]
		public readonly IntPtr TypeHandle;
		[FieldOffset(UnionRenderTargetOffset)]
		public readonly Window AsWindow;
		[FieldOffset(UnionRenderTargetOffset)]
		public readonly RenderOutputBuffer AsBuffer;
		[FieldOffset(UnionRenderTargetOffset)]
		public readonly ExportableRenderSurface AsExportableSurface;

		public bool IsWindow => TypeHandle == ResourceHandle<Window>.TypeHandle;
		public bool IsBuffer => TypeHandle == ResourceHandle<RenderOutputBuffer>.TypeHandle;
		public bool IsExportableSurface => TypeHandle == ResourceHandle<ExportableRenderSurface>.TypeHandle;
		public bool UsesSwapChain => IsWindow || IsExportableSurface;
		public ResourceHandle RawHandle {
			get {
				if (TypeHandle == ResourceHandle<Window>.TypeHandle) return AsWindow.Handle;
				if (TypeHandle == ResourceHandle<RenderOutputBuffer>.TypeHandle) return AsBuffer.Handle;
				if (TypeHandle == ResourceHandle<ExportableRenderSurface>.TypeHandle) return AsExportableSurface.Handle;
				throw new InvalidOperationException($"Unknown render target type ({TypeHandle}).");
			}
		}

		public XYPair<int> ViewportOffset {
			get {
				static XYPair<int> GetViewportOffset<T>(in T target) where T : IRenderTarget => target.ViewportOffset;
				if (IsWindow) return GetViewportOffset(AsWindow);
				if (IsBuffer) return GetViewportOffset(AsBuffer);
				if (IsExportableSurface) return GetViewportOffset(AsExportableSurface);
				throw new InvalidOperationException();
			}
		}
		public XYPair<int> ViewportDimensions {
			get {
				static XYPair<int> GetViewportDimensions<T>(in T target) where T : IRenderTarget => target.ViewportDimensions;
				if (IsWindow) return GetViewportDimensions(AsWindow);
				if (IsBuffer) return GetViewportDimensions(AsBuffer);
				if (IsExportableSurface) return GetViewportDimensions(AsExportableSurface);
				throw new InvalidOperationException();
			}
		}

		public XYPair<int> LogicalDimensions {
			get {
				static XYPair<int> GetLogicalDimensions<T>(in T target) where T : IRenderTarget => target.LogicalDimensions;
				if (IsWindow) return GetLogicalDimensions(AsWindow);
				if (IsBuffer) return GetLogicalDimensions(AsBuffer);
				if (IsExportableSurface) return GetLogicalDimensions(AsExportableSurface);
				throw new InvalidOperationException();
			}
		}

		public RenderTargetUnion(Window window) {
			TypeHandle = ResourceHandle<Window>.TypeHandle;
			AsWindow = window;
		}
		public RenderTargetUnion(RenderOutputBuffer buffer) {
			TypeHandle = ResourceHandle<RenderOutputBuffer>.TypeHandle;
			AsBuffer = buffer;
		}
		public RenderTargetUnion(ExportableRenderSurface surface) {
			TypeHandle = ResourceHandle<ExportableRenderSurface>.TypeHandle;
			AsExportableSurface = surface;
		}

		public bool Equals(RenderTargetUnion other) => TypeHandle == other.TypeHandle && RawHandle == other.RawHandle;
		public override bool Equals(object? obj) => obj is RenderTargetUnion other && Equals(other);
		public override int GetHashCode() => HashCode.Combine(TypeHandle, RawHandle);
		public static bool operator ==(RenderTargetUnion left, RenderTargetUnion right) => left.Equals(right);
		public static bool operator !=(RenderTargetUnion left, RenderTargetUnion right) => !left.Equals(right);

		public override string ToString() {
			if (IsWindow) return AsWindow.ToString();
			if (IsExportableSurface) return AsExportableSurface.ToString();
			return AsBuffer.ToString();
		}
	}
	
	[StructLayout(LayoutKind.Explicit)]
	readonly struct DesiredViewportDimensionsUnion {
		[FieldOffset(0)]
		public readonly XYPair<int> OffsetPixels;
		[FieldOffset(8)]
		public readonly XYPair<int> SizePixels;
		[FieldOffset(0)]
		public readonly XYPair<float> OffsetFraction;
		[FieldOffset(8)]
		public readonly XYPair<float> SizeFraction;
		[FieldOffset(16)]
		public readonly bool SpecifiedAsPixel;
		[FieldOffset(20)]
		public readonly bool IsFullScreen;
		[FieldOffset(24)]
		public readonly Orientation2D Anchor;

		public DesiredViewportDimensionsUnion(Orientation2D anchor, XYPair<float> offsetFraction, XYPair<float> sizeFraction) {
			Anchor = anchor;
			OffsetFraction = offsetFraction;
			SizeFraction = sizeFraction;
			SpecifiedAsPixel = false;
			IsFullScreen = offsetFraction == XYPair<float>.Zero && sizeFraction == XYPair<float>.One;
		}
		public DesiredViewportDimensionsUnion(Orientation2D anchor, XYPair<int> offsetPixels, XYPair<int> sizePixels) {
			Anchor = anchor;
			OffsetPixels = offsetPixels;
			SizePixels = sizePixels;
			SpecifiedAsPixel = true;
			IsFullScreen = false;
		}
		
		public (XYPair<int> BottomLeft, XYPair<int> Size) ExtractViewportPixelBounds(XYPair<int> renderTargetSize) {
			if (IsFullScreen) return (XYPair<int>.Zero, renderTargetSize);
			if (renderTargetSize.X <= 1 || renderTargetSize.Y <= 1) return (XYPair<int>.Zero, XYPair<int>.One);
			XYPair<int> offsetPx, sizePx;
			
			if (SpecifiedAsPixel) {
				offsetPx = OffsetPixels;
				sizePx = SizePixels;
			}
			else {
				var rtSizeFloat = renderTargetSize.Cast<float>();
				offsetPx = (rtSizeFloat * OffsetFraction).CastWithRoundingIfNecessary<float, int>();
				sizePx = (rtSizeFloat * SizeFraction).CastWithRoundingIfNecessary<float, int>();
			}
			
			var bottomLeftPx = MathUtils.FindAnchoredAreaIn2DCoordinateSystem(
				renderTargetSize,
				DiagonalOrientation2D.DownLeft,
				Anchor,
				offsetPx,
				sizePx
			);

			bottomLeftPx = bottomLeftPx.Clamp(XYPair<int>.Zero, renderTargetSize - XYPair<int>.One);
			sizePx = sizePx.Clamp(XYPair<int>.One, renderTargetSize - bottomLeftPx);
			
			return (bottomLeftPx, sizePx);
		}
	}
	
	readonly record struct TargetSpecificData(UIntPtr RendererPtr, UIntPtr? SwapChainPtr, bool SwapchainShouldBeRenewed, XYPair<int> LastObservedRenderTargetSize) {
		public long LastSkippedFramePacingTimestamp { get; init; }
	}
	readonly record struct ViewportData(UIntPtr Handle, XYPair<int> LastCheckedRenderTargetSize, XYPair<int> LastSetViewportBottomLeft, XYPair<int> LastSetViewportSize, DesiredViewportDimensionsUnion DesiredDimensions, bool SubAreaIsHandledDownstream = false);
	readonly record struct RendererData(Scene Scene, Camera Camera, RenderTargetUnion RenderTarget, ViewportData Viewport, bool AutoUpdateCameraAspectRatio, int GpuSynchronizationFrameBufferCount, RenderQualityConfig Quality, (bool Translucent, bool ClearDepth)? LastPushedCompositingMode, RenderCompositionType CompositionType = RenderCompositionType.Standard) {
		public bool EmitFences => GpuSynchronizationFrameBufferCount >= 0;
	}
	readonly unsafe struct OutputBufferCallbackData {
		public static OutputBufferCallbackData None => new(false, null, null);

		public bool InvertRows { get; }
		public delegate*<XYPair<int>, ReadOnlySpan<TexelRgba32>, void> OutputChangeHandler { get; }
		public Action<XYPair<int>, ReadOnlySpan<TexelRgba32>>? OutputChangeHandlerManaged { get; }

		public bool AnySet => OutputChangeHandler != null || OutputChangeHandlerManaged != null;

		public OutputBufferCallbackData(
			bool invertRows,
			delegate*<XYPair<int>, ReadOnlySpan<TexelRgba32>, void> outputChangeHandler,
			Action<XYPair<int>, ReadOnlySpan<TexelRgba32>>? outputChangeHandlerManaged
		) {
			InvertRows = invertRows;
			OutputChangeHandler = outputChangeHandler;
			OutputChangeHandlerManaged = outputChangeHandlerManaged;
		}
	}
	readonly unsafe struct RowFlipContext {
		public readonly TexelRgba32* Texels;
		public readonly XYPair<int> Dimensions;

		public RowFlipContext(TexelRgba32* texels, XYPair<int> dimensions) {
			Texels = texels;
			Dimensions = dimensions;
		}
	}
	readonly record struct OutputBufferData(ResourceHandle<RenderOutputBuffer> Handle, XYPair<int> TextureDimensions, UIntPtr TextureHandle, UIntPtr RenderTargetHandle, OutputBufferCallbackData RenderCompletionHandlers, bool HandleOnlyNextChange, bool StoresRowsTopToBottom);

	const string DefaultRendererName = "Unnamed Renderer";
	const string DefaultRenderOutputBufferName = "Unnamed Render Output Buffer";
	const string SnapshotBufferName = "Snapshot Buffer";
	const string SnapshotRendererName = "Snapshot Renderer";
	static readonly RenderQualityConfig PickRenderQualityConfig = new(BuiltInQualityConfiguration.DebugAndDiagnostic);
	const int ScreenshotWarmUpFrameCount = 1;
	const int ScreenshotTemporalAntiAliasingWarmUpFrameCount = 32;
	const int MaxRowFlipWorkerThreads = 8;

	static readonly Lock _loadedTargetDataMutationLock = new();
	static readonly ArrayPoolBackedVector<LocalRendererBuilder> _buildersWithPotentialLoadedTargets = new();
	static readonly ArrayPoolBackedMap<nuint, (LocalRendererBuilder Builder, ResourceHandle<RenderOutputBuffer> BufferHandle, OutputBufferCallbackData Callbacks)> _pendingRenderTargetReadbacks = new();
	readonly ArrayPoolBackedMap<RenderTargetUnion, TargetSpecificData> _loadedTargets = new();
	readonly ArrayPoolBackedMap<ResourceHandle<RenderOutputBuffer>, OutputBufferData> _loadedBuffers = new();
	readonly ArrayPoolBackedMap<ResourceHandle<Renderer>, RendererData> _loadedRenderers = new();
	readonly LocalFactoryGlobalObjectGroup _globals;
	readonly RendererBuilderConfig _config;
	readonly bool _renderTargetsAreVerticallyFlipped;
	readonly LocalRenderOutputBufferImplProvider _renderOutputBufferImplProvider;
	readonly LocalRenderOutputBufferTextureImplProvider _textureImplProvider;
	readonly UIntPtr _reclamationRendererHandle;
	readonly UIntPtr _reclamationSwapChainHandle;
	nuint _previousHandleId = 0U;
	ulong _previousPickId = 0UL;
	bool _isDisposed = false;
	static BitmapSaveConfig? _nextScreenshotCaptureConfig = null;
	static ManagedStringPool.RentedStringHandle? _nextScreenshotCaptureFilePath = null;

	internal ResourceHandle<RenderOutputBuffer>? TryGetBufferOwningTexture(ResourceHandle<Texture> textureHandle) {
		foreach (var kvp in _loadedBuffers) {
			if (kvp.Value.TextureHandle == textureHandle) return kvp.Key;
		}
		return null;
	}
	internal XYPair<int> GetBufferTextureDimensions(ResourceHandle<RenderOutputBuffer> bufferHandle) => _loadedBuffers[bufferHandle].TextureDimensions.Cast<int>();

	public LocalRendererBuilder(LocalFactoryGlobalObjectGroup globals, LocalSceneBuilder sceneBuilder, RendererBuilderConfig config) {
		ArgumentNullException.ThrowIfNull(globals);
		ArgumentNullException.ThrowIfNull(sceneBuilder);

		_globals = globals;
		_sceneBuilder = sceneBuilder;
		_config = config;
		_renderOutputBufferImplProvider = new(this);
		_exportableRenderSurfaceImplProvider = new(this);
		_importableRenderSurfaceImplProvider = new(this);
		_importableRenderSurfaceTextureImplProvider = new(this);
		_rendererCompositorImplProvider = new(this);
		_textureImplProvider = new(this);
		AllocateRenderer(out _reclamationRendererHandle).ThrowIfFailure();
		AllocateReclamationSwapChain(out _reclamationSwapChainHandle).ThrowIfFailure();
		GetRenderTargetsAreVerticallyFlipped(out var renderTargetsAreVerticallyFlipped).ThrowIfFailure();
		_renderTargetsAreVerticallyFlipped = renderTargetsAreVerticallyFlipped;
		lock (_loadedTargetDataMutationLock) {
			_buildersWithPotentialLoadedTargets.Add(this);
		}
	}
	
	RenderTargetUnion AllocateOrRetrieveRenderTargetUnion<TRenderTarget>(TRenderTarget renderTarget) where TRenderTarget : IRenderTarget, IResource<TRenderTarget> {
		ResourceUtils.ThrowIfNotLocal(renderTarget);
		static RenderTargetUnion SetUpWindowRenderer(LocalRendererBuilder @this, Window window) {
			var result = new RenderTargetUnion(window);

			if (@this._loadedTargets.ContainsKey(result)) return result;
			
			AllocateSwapChain(
				window.Handle,
				out var swapChainHandle
			).ThrowIfFailure();
			AllocateRenderer(
				out var rendererHandle
			).ThrowIfFailure();

			@this._loadedTargets.Add(result, new(rendererHandle, swapChainHandle, false, result.ViewportDimensions));
			return result;
		}
		static RenderTargetUnion SetUpBufferRenderer(LocalRendererBuilder @this, RenderOutputBuffer buffer) {
			var result = new RenderTargetUnion(buffer);

			if (@this._loadedTargets.ContainsKey(result)) return result;

			AllocateRenderer(
				out var rendererHandle
			).ThrowIfFailure();
			@this._loadedTargets.Add(result, new(rendererHandle, null, false, result.ViewportDimensions));
			return result;
		}
		static RenderTargetUnion SetUpExportableSurfaceRenderer(LocalRendererBuilder @this, ExportableRenderSurface surface) {
			var result = new RenderTargetUnion(surface);

			if (@this._loadedTargets.ContainsKey(result)) return result;

			AllocateExportableSwapChain(
				@this._loadedExportableSurfaces[surface.Handle].DescriptorHandle,
				out var swapChainHandle
			).ThrowIfFailure();
			AllocateRenderer(
				out var rendererHandle
			).ThrowIfFailure();

			@this._loadedTargets.Add(result, new(rendererHandle, swapChainHandle, false, result.ViewportDimensions));
			return result;
		}

		lock (_loadedTargetDataMutationLock) {
			return renderTarget switch {
				Window w => SetUpWindowRenderer(this, w),
				RenderOutputBuffer b => SetUpBufferRenderer(this, b),
				ExportableRenderSurface e => SetUpExportableSurfaceRenderer(this, e),
				_ => throw new InvalidOperationException($"{this} does not support render targets of type {typeof(TRenderTarget).Name}.")
			};	
		}
	}

	public Renderer CreateRenderer<TRenderTarget>(Scene scene, Camera camera, TRenderTarget renderTarget, in RendererCreationConfig config) where TRenderTarget : IRenderTarget, IResource<TRenderTarget> {
		ThrowIfThisIsDisposed();
		config.ThrowIfInvalid();
		ResourceUtils.ThrowIfNotLocal(scene);
		ResourceUtils.ThrowIfNotLocal(camera);
		var qualityConfig = config.Quality ?? RenderQualityConfig.SceneDefault;

		var rtu = AllocateOrRetrieveRenderTargetUnion(renderTarget);
		
		AllocateViewDescriptor(
			scene.Handle,
			camera.Handle,
			rtu.IsBuffer ? _loadedBuffers[rtu.AsBuffer.Handle].RenderTargetHandle : UIntPtr.Zero,
			out var viewDescriptorHandle
		).ThrowIfFailure();
		var viewportData = new ViewportData(viewDescriptorHandle, XYPair<int>.Zero, XYPair<int>.Zero, XYPair<int>.Zero, new DesiredViewportDimensionsUnion(Orientation2D.None, XYPair<float>.Zero, XYPair<float>.One));

		_previousHandleId++;
		var handle = new ResourceHandle<Renderer>(_previousHandleId);
		var gpuSynchronizationFrameBufferCount = _globals.InBrowserEnvironment ? RendererCreationConfig.MinGpuSynchronizationFrameBufferCount : config.GpuSynchronizationFrameBufferCount;
		_loadedRenderers.Add(handle, new(scene, camera, rtu, viewportData, config.AutoUpdateCameraAspectRatio, gpuSynchronizationFrameBufferCount, qualityConfig, null));

		_globals.StoreResourceNameOrDefaultIfEmpty(handle.Ident, config.Name, DefaultRendererName);

		var result = HandleToInstance(handle);
		_globals.DependencyTracker.RegisterDependency(result, scene);
		_globals.DependencyTracker.RegisterDependency(result, camera);
		_globals.DependencyTracker.RegisterDependency(result, renderTarget);

		if (gpuSynchronizationFrameBufferCount >= 0) {
			LocalFrameSynchronizationManager.RegisterRenderer(handle, gpuSynchronizationFrameBufferCount);
		}

		SetQualityConfig(handle, qualityConfig);

		return result;
	}

	public Renderer CreateRenderer<TRenderTarget>(CanvasScene scene, TRenderTarget renderTarget, in RendererCreationConfig config) where TRenderTarget : IRenderTarget, IResource<TRenderTarget> {
		var actualConfig = config;
		if (actualConfig.Quality == null) actualConfig = actualConfig with { Quality = RenderQualityConfig.CanvasSceneDefault };
		return CreateRenderer(scene.UnderlyingScene, scene.Camera, renderTarget, in actualConfig);
	}

	public RenderOutputBuffer CreateRenderOutputBuffer(in RenderOutputBufferCreationConfig config) {
		ThrowIfThisIsDisposed();
		config.ThrowIfInvalid();

		AllocateRenderTarget(
			config.TextureDimensions.X,
			config.TextureDimensions.Y,
			config.IncludeDepthBuffer,
			out var textureHandle,
			out var renderTargetHandle
		).ThrowIfFailure();

		_previousHandleId++;
		var handle = new ResourceHandle<RenderOutputBuffer>(_previousHandleId);
		var bufferData = new OutputBufferData(handle, config.TextureDimensions, textureHandle, renderTargetHandle, OutputBufferCallbackData.None, false, config.OptimizeForTopToBottomReadback);
		_loadedBuffers.Add(handle, bufferData);

		_globals.StoreResourceNameOrDefaultIfEmpty(handle.Ident, config.Name, DefaultRenderOutputBufferName);
		var result = HandleToInstance(handle);
		_globals.DependencyTracker.RegisterOwnership(result, HandleToInstance(new ResourceHandle<Texture>(textureHandle)));
		return result;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Render(ResourceHandle<Renderer> handle) {
		if (_pendingAsyncPicks.Count > 0 || _pendingAsyncScreenshots.Count > 0) PollPendingAsyncCaptures();
		RenderInternal(handle, RenderOrdering.Standalone, RenderCompositionType.Standard, handle);
	}

	bool RefreshViewportDimensionsIfRenderTargetSizeChanged(ResourceHandle<Renderer> handle, ref RendererData rendererData, ref ViewportData viewportData) {
		var curTargetSize = rendererData.RenderTarget.ViewportDimensions;
		if (viewportData.LastCheckedRenderTargetSize == curTargetSize) return false;

		var viewportBounds = viewportData.DesiredDimensions.ExtractViewportPixelBounds(curTargetSize);
		viewportData = viewportData with {
			LastCheckedRenderTargetSize = curTargetSize,
			LastSetViewportBottomLeft = viewportBounds.BottomLeft,
			LastSetViewportSize = viewportBounds.Size
		};
		rendererData = rendererData with { Viewport = viewportData };
		// Sub-area being handled downstream is required because of a quirk in filament's handling of viewports;
		// currently really only required by the ImGui integration but may in theory be required by other things 
		// in future.
		// This flag, if true, *reports* the requested sub area as set by the user but actually passes a full target
		// size/offset to filament.
		var filamentBottomLeft = viewportData.SubAreaIsHandledDownstream ? XYPair<int>.Zero : viewportBounds.BottomLeft;
		var filamentSize = viewportData.SubAreaIsHandledDownstream ? curTargetSize : viewportBounds.Size;
		SetViewDescriptorSize(
			viewportData.Handle,
			filamentBottomLeft.X,
			filamentBottomLeft.Y,
			(uint) filamentSize.X,
			(uint) filamentSize.Y
		).ThrowIfFailure();
		_loadedRenderers[handle] = rendererData;
		if (rendererData.AutoUpdateCameraAspectRatio) {
			rendererData.Camera.SetAspectRatio(viewportBounds.Size.Ratio ?? CameraCreationConfig.DefaultAspectRatio);
		}

		return true;
	}

	unsafe void RenderInternal(ResourceHandle<Renderer> handle, RenderOrdering ordering, RenderCompositionType compositionType, ResourceHandle<Renderer> fenceEmittingHandle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();

		// Maintainer's note:
		// Attempting to render a window that's minimized or has 0 width or 0 height causes a crash on some
		// OSs (Windows for sure). It's attributable to a failure to correctly handle the swapchain recreation failure on
		// filament's behalf, but there's also a benefit of not wasting the user's CPU/GPU on rendering to a minimized
		// or 0-sized window anyway.
		var initialRenderTarget = _loadedRenderers[handle].RenderTarget;
		if (initialRenderTarget.IsWindow) {
			var curWindowSize = initialRenderTarget.ViewportDimensions;
			if (curWindowSize.X <= 0 || curWindowSize.Y <= 0 || initialRenderTarget.AsWindow.IsMinimized) {
				if (_config.EnableMinimizedWindowFramePacing && !_globals.InBrowserEnvironment && ordering is RenderOrdering.Standalone or RenderOrdering.First) {
					PaceSkippedWindowFrame(initialRenderTarget);
				}
				return;
			}
		}

		SetUpSceneForRender(handle);
		
		var rendererData = _loadedRenderers[handle];
		var viewportData = rendererData.Viewport;
		TargetSpecificData targetData;
		lock (_loadedTargetDataMutationLock) {
			targetData = _loadedTargets[rendererData.RenderTarget];
		}

		RefreshViewportDimensionsIfRenderTargetSizeChanged(handle, ref rendererData, ref viewportData);

		// The swap chain must be renewed at most once per composed frame and never between a 'first'
		// renderer's beginFrame and a 'last' renderer's endFrame; only the frame-opening renderer does it.
		// Middle/last children re-read the (possibly renewed) swap chain that the first child stored.
		if (ordering is RenderOrdering.Standalone or RenderOrdering.First) {
			var curRealTargetSize = rendererData.RenderTarget.ViewportDimensions;
			var targetHasNonZeroArea = curRealTargetSize is { X: > 0, Y: > 0 };
			var hasRenderTargetActuallyResized = targetHasNonZeroArea && targetData.LastObservedRenderTargetSize != curRealTargetSize;
			var shouldRenewSwapChainIfIsWindowAndAlreadyExists = targetHasNonZeroArea && (targetData.SwapchainShouldBeRenewed || hasRenderTargetActuallyResized);

			if (shouldRenewSwapChainIfIsWindowAndAlreadyExists && rendererData.RenderTarget.UsesSwapChain && targetData.SwapChainPtr.HasValue) {
				DisposeSwapChain(targetData.SwapChainPtr.Value).ThrowIfFailure();
				// These next three lines ensure we don't hold on to the VRAM represented by this swap chain
				// while allocating the next. If it's a 4K double back buffer that's a lot of memory.
				if (_loadedRenderers[fenceEmittingHandle].EmitFences) LocalFrameSynchronizationManager.FlushAllPendingFences(fenceEmittingHandle);
				LocalFrameSynchronizationManager.FlushAllPendingCallbacksHeadless();
				CollectGpuGarbageAndForceDisposalQueueDrain();
				UIntPtr newSwapChainHandle;
				if (rendererData.RenderTarget.IsWindow) {
					AllocateSwapChain(
						rendererData.RenderTarget.AsWindow.Handle,
						out newSwapChainHandle
					).ThrowIfFailure();
				}
				else {
					AllocateExportableSwapChain(
						_loadedExportableSurfaces[rendererData.RenderTarget.AsExportableSurface.Handle].DescriptorHandle,
						out newSwapChainHandle
					).ThrowIfFailure();
				}
				targetData = targetData with { SwapChainPtr = newSwapChainHandle, SwapchainShouldBeRenewed = false, LastObservedRenderTargetSize = curRealTargetSize };
				lock (_loadedTargetDataMutationLock) {
					_loadedTargets[rendererData.RenderTarget] = targetData;
				}
			}
			else if (hasRenderTargetActuallyResized) {
				// No swap chain to renew (e.g. a buffer target, or a window without one yet) — still record the new size.
				targetData = targetData with { LastObservedRenderTargetSize = curRealTargetSize };
				lock (_loadedTargetDataMutationLock) {
					_loadedTargets[rendererData.RenderTarget] = targetData;
				}
			}
		}
		else {
			lock (_loadedTargetDataMutationLock) {
				targetData = _loadedTargets[rendererData.RenderTarget];
			}
		}

		var usesSwapChain = rendererData.RenderTarget.UsesSwapChain;
		(bool Translucent, bool ClearDepth) desiredCompositing = compositionType switch {
			RenderCompositionType.RetainPreviousScenes => (true, true),
			_ => (false, false)
		};
		if (rendererData.LastPushedCompositingMode != desiredCompositing) {
			SetViewCompositingMode(rendererData.Viewport.Handle, desiredCompositing.Translucent, desiredCompositing.ClearDepth).ThrowIfFailure();
			rendererData = rendererData with { LastPushedCompositingMode = desiredCompositing };
			_loadedRenderers[handle] = rendererData;
		}

		if (usesSwapChain) {
			RenderScene(
				targetData.RendererPtr,
				rendererData.Viewport.Handle,
				targetData.SwapChainPtr!.Value,
				ordering is RenderOrdering.Standalone or RenderOrdering.First,
				ordering is RenderOrdering.Standalone or RenderOrdering.Last
			).ThrowIfFailure();
		}
		else if (rendererData.RenderTarget.IsBuffer) {
			var performReadback = ordering is RenderOrdering.Standalone or RenderOrdering.Last;
			var clearAndDiscard = ordering is RenderOrdering.Standalone or RenderOrdering.First;
			var bufferData = _loadedBuffers[rendererData.RenderTarget.AsBuffer.Handle];
			if (!performReadback || !bufferData.RenderCompletionHandlers.AnySet) {
				RenderScene(
					targetData.RendererPtr,
					rendererData.Viewport.Handle,
					bufferData.RenderTargetHandle,
					clearAndDiscard,
					null,
					0U,
					0U,
					0U,
					0U,
					false,
					IsRenderVerticallyFlipped(bufferData)
				).ThrowIfFailure();
			}
			else {
				var requiredSize = bufferData.TextureDimensions.Area * TexelRgba32.TexelSizeBytes;
				var buffer = _globals.CreateGpuHoldingBuffer(requiredSize, &HandleRenderTargetReadback);
				_pendingRenderTargetReadbacks.Add(
					buffer.BufferIdentity,
					(this, bufferData.Handle, bufferData.RenderCompletionHandlers)
				);
				if (bufferData.HandleOnlyNextChange) {
					_loadedBuffers[bufferData.Handle] = _loadedBuffers[bufferData.Handle] with {
						RenderCompletionHandlers = OutputBufferCallbackData.None,
						HandleOnlyNextChange = false
					};
				}
				RenderScene(
					targetData.RendererPtr,
					rendererData.Viewport.Handle,
					bufferData.RenderTargetHandle,
					clearAndDiscard,
					(byte*) buffer.DataPtr,
					(uint) buffer.DataLengthBytes,
					(uint) bufferData.TextureDimensions.X,
					(uint) bufferData.TextureDimensions.Y,
					buffer.BufferIdentity,
					bufferData.HandleOnlyNextChange,
					IsRenderVerticallyFlipped(bufferData)
				).ThrowIfFailure();
			}

			// Required because filament doesn't GC at all if we're only rendering to an output buffer (e.g. UI frameworks or headless modes)
			// Technically this is wasted effort if we're also rendering to a window each frame so maybe in future we could check to see if there's been a
			// window/swapchain render since the previous time this was invoked and only then collect
			if (ordering is RenderOrdering.Standalone or RenderOrdering.Last) {
				CollectGpuGarbageAndForceDisposalQueueDrain(targetData.RendererPtr, _reclamationSwapChainHandle).ThrowIfFailure();
			}
		}

		
		if (ordering is RenderOrdering.Standalone or RenderOrdering.Last) {
			FixedByteSlabPool.NudgeLiveInstanceTimers();
			if (_loadedRenderers[fenceEmittingHandle].EmitFences) {
				LocalFrameSynchronizationManager.StallForGpuBacklogIfNecessary(fenceEmittingHandle, targetData.RendererPtr);
				LocalFrameSynchronizationManager.EmitFenceAndCycleBuffer(fenceEmittingHandle);
			}
			else if (_globals.InBrowserEnvironment) {
				LocalFrameSynchronizationManager.FlushAllPendingCallbacksHeadless();
			}
		}
	}

	void PaceSkippedWindowFrame(RenderTargetUnion windowTarget) {
		const int FallbackRefreshRateHz = 60;
		var refreshRateHz = windowTarget.AsWindow.Display.CurrentRefreshRateHz;
		if (refreshRateHz <= 0) refreshRateHz = FallbackRefreshRateHz;
		var intervalTicks = Stopwatch.Frequency / refreshRateHz;

		TargetSpecificData targetData;
		lock (_loadedTargetDataMutationLock) {
			targetData = _loadedTargets[windowTarget];
		}

		var nowTimestamp = Stopwatch.GetTimestamp();
		var deadlineTimestamp = targetData.LastSkippedFramePacingTimestamp + intervalTicks;
		long newPacedTimestamp;
		if (targetData.LastSkippedFramePacingTimestamp == 0L || nowTimestamp >= deadlineTimestamp) {
			newPacedTimestamp = nowTimestamp;
		}
		else {
			Thread.Sleep(Stopwatch.GetElapsedTime(nowTimestamp, deadlineTimestamp));
			newPacedTimestamp = deadlineTimestamp;
		}

		lock (_loadedTargetDataMutationLock) {
			_loadedTargets[windowTarget] = _loadedTargets[windowTarget] with { LastSkippedFramePacingTimestamp = newPacedTimestamp };
		}
	}

	public void WaitForGpu(ResourceHandle<Renderer> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		if (_globals.InBrowserEnvironment) return;

		var rendererData = _loadedRenderers[handle];
		if (rendererData.EmitFences) {
			LocalFrameSynchronizationManager.FlushAllPendingFences(handle);
		}

		LocalFrameSynchronizationManager.FlushAllPendingCallbacks(handle);
		CollectGpuGarbageAndForceDisposalQueueDrain();
	}
	
	// This method works by triggering filament's internal VRAM GC
	// Filament only executes the GC at the end of a frame targeting a swap chain, so the reclamation swap
	// chain (created at init time) is a 1x1 headless SC used to trigger it
	// The way this works is necessary (critically so) for some things that call it, so changes to this implementation must be done with a lot of thought
	void CollectGpuGarbageAndForceDisposalQueueDrain() => CollectGpuGarbageAndForceDisposalQueueDrain(_reclamationRendererHandle, _reclamationSwapChainHandle).ThrowIfFailure();

	static unsafe void HandleRenderTargetReadback(nuint bufferIdentity, Span<byte> data) {
		if (!_pendingRenderTargetReadbacks.Remove(bufferIdentity, out var tuple)) return; // Can happen if user has cancelled pending readbacks
		if (tuple.Builder.IsDisposed(tuple.BufferHandle)) return; // Can happen if user has disposed target output buffer

		var dimensions = tuple.Builder._loadedBuffers[tuple.BufferHandle].TextureDimensions;
		var requiredLength = dimensions.Area * TexelRgba32.TexelSizeBytes;
		if (data.Length < requiredLength) {
			throw new InvalidOperationException($"Received render target readback for output buffer with dimensions {dimensions} " +
												$"(requiring buffer size {requiredLength}), " +
												$"but buffer size was {data.Length}.");
		}

		var texelData = MemoryMarshal.Cast<byte, TexelRgba32>(data[..requiredLength]);

		if (tuple.Callbacks.InvertRows != tuple.Builder.IsRenderVerticallyFlipped(tuple.Builder._loadedBuffers[tuple.BufferHandle])) { // Data arrives top-row-first unless the backend renders buffers upside-down (see render_scene_standalone), in which case it's already bottom-row-first
			fixed (TexelRgba32* texelsPtr = texelData) {
				ParallelizationProvider.Execute(
					tuple.Builder._globals.ThreadPoolWorkScheduler,
					dimensions.Y / 2,
					&FlipRowPairs,
					new RowFlipContext(texelsPtr, dimensions),
					ParallelizationProvider.GetMinimumRowsPerBand(dimensions.X),
					MaxRowFlipWorkerThreads
				);
			}
		}

		if (tuple.Callbacks.OutputChangeHandler != null) tuple.Callbacks.OutputChangeHandler(dimensions, texelData);
		else tuple.Callbacks.OutputChangeHandlerManaged?.Invoke(dimensions, texelData);
	}

	static unsafe void FlipRowPairs(int firstRowIndex, int rowCount, RowFlipContext context) {
		var width = context.Dimensions.X;
		Span<TexelRgba32> stackSwapSpace = stackalloc TexelRgba32[width];
		for (var rowIndex = firstRowIndex; rowIndex < firstRowIndex + rowCount; ++rowIndex) {
			var lowerRow = new Span<TexelRgba32>(context.Texels + (nint) rowIndex * width, width);
			var upperRow = new Span<TexelRgba32>(context.Texels + (nint) (context.Dimensions.Y - (rowIndex + 1)) * width, width);
			lowerRow.CopyTo(stackSwapSpace);
			upperRow.CopyTo(lowerRow);
			stackSwapSpace.CopyTo(upperRow);
		}
	}

	public void SetQualityConfig(ResourceHandle<Renderer> handle, RenderQualityConfig newConfig) {
		ThrowIfThisOrHandleIsDisposed(handle);
		newConfig.ThrowIfInvalid();
		_loadedRenderers[handle] = _loadedRenderers[handle] with { Quality = newConfig };
		PushQualityConfigToView(handle, _loadedRenderers[handle].CompositionType);
	}

	internal void SetCompositionTypeAndRefreshQualityConfig(ResourceHandle<Renderer> handle, RenderCompositionType compositionType) {
		if (_loadedRenderers[handle].CompositionType == compositionType) return;
		_loadedRenderers[handle] = _loadedRenderers[handle] with { CompositionType = compositionType };
		PushQualityConfigToView(handle, compositionType);
	}

	void PushQualityConfigToView(ResourceHandle<Renderer> handle, RenderCompositionType compositionType) {
		var rendererData = _loadedRenderers[handle];
		var effectiveConfig = rendererData.Quality.WithCompositingConstraintsApplied(compositionType);
		var nativeConfig = new ViewQualityConfigurationInterop {
			ShadowFidelityLevel = (int) effectiveConfig.ShadowQuality,
			ScreenSpaceEffectsLevel = (int) effectiveConfig.ScreenSpaceEffectsQuality,
			AntiAliasingMode = (int) effectiveConfig.AntiAliasingMode,
			AmbientOcclusionQuality = (int) effectiveConfig.AmbientOcclusionQuality,
			AmbientOcclusionStrength = effectiveConfig.AmbientOcclusionStrength,
			PostProcessingEnabled = effectiveConfig.PostProcessingEnabled,
			InternalResolutionScalar = effectiveConfig.InternalResolutionScalar,
			HdrColorPrecision = (int) effectiveConfig.HdrColorPrecision,
			ShadowsEnabled = effectiveConfig.ShadowsEnabled,
			BloomQuality = (int) effectiveConfig.BloomQuality,
			BloomStrength = effectiveConfig.BloomStrength,
			DepthOfFieldQuality = (int) effectiveConfig.DepthOfFieldQuality,
			DepthOfFieldStrength = effectiveConfig.DepthOfFieldStrength,
			Dithering = effectiveConfig.DitheringEnabled,
			GuardBand = effectiveConfig.ScreenSpaceEffectsQuality == Quality.VeryHigh,
			VsmMsaaSamples = (byte) (effectiveConfig.ShadowQuality == Quality.VeryHigh ? 4 : 1)
		};
		SetViewQualityConfiguration(rendererData.Viewport.Handle, in nativeConfig).ThrowIfFailure();
	}

	public void SetFrustumCullingEnabled(ResourceHandle<Renderer> handle, bool enabled) {
		ThrowIfThisOrHandleIsDisposed(handle);
		SetViewFrustumCullingEnabled(_loadedRenderers[handle].Viewport.Handle, enabled).ThrowIfFailure();
	}

	public void SetTargetViewportDimensionsByFraction(ResourceHandle<Renderer> handle, Orientation2D anchor, XYPair<float> fractionalOffset, XYPair<float> fractionalDimensions) {
		ThrowIfThisOrHandleIsDisposed(handle);
		_loadedRenderers[handle] = _loadedRenderers[handle] with { 
			Viewport = _loadedRenderers[handle].Viewport with {
				LastCheckedRenderTargetSize = XYPair<int>.Zero,
				DesiredDimensions = new DesiredViewportDimensionsUnion(
					anchor,
					fractionalOffset, 
					fractionalDimensions
				)
			}
		};
	}
	public void SetTargetViewportDimensionsByPixel(ResourceHandle<Renderer> handle, Orientation2D anchor, XYPair<int> fractionalLocation, XYPair<int> pixelDimensions) {
		ThrowIfThisOrHandleIsDisposed(handle);
		_loadedRenderers[handle] = _loadedRenderers[handle] with {
			Viewport = _loadedRenderers[handle].Viewport with {
				LastCheckedRenderTargetSize = XYPair<int>.Zero,
				DesiredDimensions = new DesiredViewportDimensionsUnion(
					anchor,
					fractionalLocation,
					pixelDimensions
				)
			}
		};
	}

	(XYPair<int> BottomLeft, XYPair<int> Size, XYPair<int> TargetSize) ResolveViewportPixelBounds(ResourceHandle<Renderer> handle) {
		var rendererData = _loadedRenderers[handle];
		var viewport = rendererData.Viewport;
		var curTargetSize = rendererData.RenderTarget.ViewportDimensions;
		if (viewport.LastCheckedRenderTargetSize == curTargetSize) {
			return (viewport.LastSetViewportBottomLeft, viewport.LastSetViewportSize, curTargetSize);
		}
		var bounds = viewport.DesiredDimensions.ExtractViewportPixelBounds(curTargetSize);
		return (bounds.BottomLeft, bounds.Size, curTargetSize);
	}

	internal bool RenderTargetsAreVerticallyFlipped => _renderTargetsAreVerticallyFlipped;

	public bool GetRendersVerticallyFlipped(ResourceHandle<Renderer> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		var renderTarget = _loadedRenderers[handle].RenderTarget;
		return renderTarget.IsBuffer && IsRenderVerticallyFlipped(_loadedBuffers[renderTarget.AsBuffer.GetHandleWithoutDisposeCheck()]);
	}

	internal bool GetBufferStoresRowsTopToBottom(ResourceHandle<RenderOutputBuffer> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _loadedBuffers[handle].StoresRowsTopToBottom;
	}

	bool IsRenderVerticallyFlipped(in OutputBufferData bufferData) => _renderTargetsAreVerticallyFlipped != bufferData.StoresRowsTopToBottom;

	public void MarkSubAreaAsHandledDownstream(ResourceHandle<Renderer> handle, bool isHandledDownstream) {
		ThrowIfThisOrHandleIsDisposed(handle);
		var rendererData = _loadedRenderers[handle];
		if (rendererData.Viewport.SubAreaIsHandledDownstream == isHandledDownstream) return;
		_loadedRenderers[handle] = rendererData with {
			Viewport = rendererData.Viewport with {
				LastCheckedRenderTargetSize = XYPair<int>.Zero,
				SubAreaIsHandledDownstream = isHandledDownstream
			}
		};
	}

	public XYPair<int> GetTargetViewportDimensionsByPixel(ResourceHandle<Renderer> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return ResolveViewportPixelBounds(handle).Size;
	}

	public XYPair<int> GetTargetViewportOffsetByPixel(ResourceHandle<Renderer> handle, DiagonalOrientation2D coordOrigin) {
		ThrowIfThisOrHandleIsDisposed(handle);
		var bounds = ResolveViewportPixelBounds(handle);
		var distanceFromLeft = bounds.BottomLeft.X;
		var distanceFromBottom = bounds.BottomLeft.Y;
		var distanceFromRight = bounds.TargetSize.X - (bounds.BottomLeft.X + bounds.Size.X);
		var distanceFromTop = bounds.TargetSize.Y - (bounds.BottomLeft.Y + bounds.Size.Y);
		return coordOrigin switch {
			DiagonalOrientation2D.UpLeft => new(distanceFromLeft, distanceFromTop),
			DiagonalOrientation2D.UpRight => new(distanceFromRight, distanceFromTop),
			DiagonalOrientation2D.DownLeft => new(distanceFromLeft, distanceFromBottom),
			DiagonalOrientation2D.DownRight => new(distanceFromRight, distanceFromBottom),
			_ => throw new ArgumentOutOfRangeException(nameof(coordOrigin), coordOrigin, $"Coordinate origin must be one of {DiagonalOrientation2D.DownLeft}, {DiagonalOrientation2D.DownRight}, {DiagonalOrientation2D.UpLeft} or {DiagonalOrientation2D.UpRight}.")
		};
	}

	public XYPair<int> GetTargetDimensionsByPixel(ResourceHandle<Renderer> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _loadedRenderers[handle].RenderTarget.ViewportDimensions;
	}

	public XYPair<int> GetTargetLogicalDimensions(ResourceHandle<Renderer> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _loadedRenderers[handle].RenderTarget.LogicalDimensions;
	}

	public void SetTargetCursorStyle(ResourceHandle<Renderer> handle, MouseCursorStyle style) {
		ThrowIfThisOrHandleIsDisposed(handle);
		var renderTarget = _loadedRenderers[handle].RenderTarget;
		if (renderTarget.IsWindow) renderTarget.AsWindow.CursorStyle = style;
	}

	public Texture CreateDynamicTexture(ResourceHandle<RenderOutputBuffer> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return HandleToInstance(new ResourceHandle<Texture>(_loadedBuffers[handle].TextureHandle));
	}

	public XYPair<int> GetTextureDimensions(ResourceHandle<RenderOutputBuffer> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _loadedBuffers[handle].TextureDimensions;
	}
	public unsafe void SetOutputChangeHandler(ResourceHandle<RenderOutputBuffer> handle, Action<XYPair<int>, ReadOnlySpan<TexelRgba32>> handler, bool lowestAddressesRepresentFrameTop, bool handleOnlyNextChange) {
		ArgumentNullException.ThrowIfNull(handler);
		ThrowIfThisOrHandleIsDisposed(handle);
		_loadedBuffers[handle] = _loadedBuffers[handle] with {
			RenderCompletionHandlers = new(!lowestAddressesRepresentFrameTop, null, handler),
			HandleOnlyNextChange = handleOnlyNextChange
		};
	}
	public unsafe void SetOutputChangeHandler(ResourceHandle<RenderOutputBuffer> handle, delegate*<XYPair<int>, ReadOnlySpan<TexelRgba32>, void> handler, bool lowestAddressesRepresentFrameTop, bool handleOnlyNextChange) {
		ThrowIfThisOrHandleIsDisposed(handle);
		_loadedBuffers[handle] = _loadedBuffers[handle] with {
			RenderCompletionHandlers = new(!lowestAddressesRepresentFrameTop, handler, null),
			HandleOnlyNextChange = handleOnlyNextChange
		};
	}
	public unsafe void ClearOutputChangeHandlers(ResourceHandle<RenderOutputBuffer> handle, bool cancelQueuedFrames) {
		ThrowIfThisOrHandleIsDisposed(handle);
		_loadedBuffers[handle] = _loadedBuffers[handle] with { RenderCompletionHandlers = OutputBufferCallbackData.None };
		if (!cancelQueuedFrames) return;

		using var currentlyQueuedFrameIdentities = _globals.HeapPool.Borrow<nuint>(_pendingRenderTargetReadbacks.Count);
		var i = -1;
		foreach (var key in _pendingRenderTargetReadbacks.Keys) {
			currentlyQueuedFrameIdentities.Span[++i] = key;
		}

		for (; i >= 0; --i) {
			var bufferId = currentlyQueuedFrameIdentities.Span[i];
			var tuple = _pendingRenderTargetReadbacks[bufferId];
			if (tuple.Builder == this && tuple.BufferHandle == handle) _pendingRenderTargetReadbacks.Remove(bufferId);
		}
	}

	public unsafe void CaptureScreenshot(ResourceHandle<Renderer> handle, ReadOnlySpan<char> bitmapFilePath, BitmapSaveConfig? saveConfig, XYPair<int>? captureResolution) {
		ThrowIfThisOrHandleIsDisposed(handle);

		ThrowIfBrowserMode("Synchronous screenshot capture", "CaptureScreenshotAsync");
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

		ThrowIfBrowserMode("Synchronous screenshot capture", "CaptureScreenshotAsync");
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

		ThrowIfBrowserMode("Synchronous screenshot capture", "CaptureScreenshotAsync");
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
	// Maintainer's note: This is required to fill various temporally-sensitive buffers (such as SSR and TAA) before taking the final screenshot
	static void RenderScreenshotWarmUpFrames(Renderer renderer, in RenderQualityConfig quality) {
		var frameCount = quality.AntiAliasingMode is AntiAliasingMode.TaaBalanced or AntiAliasingMode.TaaReducedGhosting or AntiAliasingMode.TaaReducedFlickering or AntiAliasingMode.TaaIncreasedSharpening
			? ScreenshotTemporalAntiAliasingWarmUpFrameCount
			: ScreenshotWarmUpFrameCount;
		for (var i = 0; i < frameCount; ++i) renderer.Render();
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
	
	void HandleSwapchainRenewalHintNotice() {
		Debug.Assert(_loadedTargetDataMutationLock.IsHeldByCurrentThread);
		foreach (var kvp in _loadedTargets) {
			_loadedTargets[kvp.Key] = kvp.Value with { SwapchainShouldBeRenewed = true };
		}
	}

	public Ray CreateRayFromRenderSurface(ResourceHandle<Renderer> handle, XYPair<int> pixelCoord, DiagonalOrientation2D coordOrigin, bool disableDpiScalingAdjustment) {
		ThrowIfThisOrHandleIsDisposed(handle);
		RefreshViewportBeforeSurfaceQuery(handle);
		return CreateRayFromViewportSurface(handle, ConvertRenderSurfaceCoordToViewportCoord(handle, pixelCoord, coordOrigin, disableDpiScalingAdjustment), DiagonalOrientation2D.UpLeft, true);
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

	XYPair<int> GetViewportPixelSize(ResourceHandle<Renderer> handle) {
		var rendererData = _loadedRenderers[handle];
		var viewport = rendererData.Viewport;
		var curTargetSize = rendererData.RenderTarget.ViewportDimensions;
		return viewport.LastCheckedRenderTargetSize == curTargetSize
			? viewport.LastSetViewportSize
			: viewport.DesiredDimensions.ExtractViewportPixelBounds(curTargetSize).Size;
	}

	public PixelPickResult? PickModelInstanceFromRenderSurface(ResourceHandle<Renderer> handle, XYPair<int> pixelCoord, bool includeTransparentObjects, DiagonalOrientation2D coordOrigin, bool disableDpiScalingAdjustment) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return PickModelInstanceAtPhysicalViewportCoord(handle, ConvertRenderSurfaceCoordToViewportCoord(handle, pixelCoord, coordOrigin, disableDpiScalingAdjustment), includeTransparentObjects);
	}

	public PixelPickResult? PickModelInstanceFromViewportSurface(ResourceHandle<Renderer> handle, XYPair<int> pixelCoord, bool includeTransparentObjects, DiagonalOrientation2D coordOrigin, bool disableDpiScalingAdjustment) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return PickModelInstanceAtPhysicalViewportCoord(handle, ConvertViewportSurfaceCoordToPhysicalViewportCoord(handle, pixelCoord, coordOrigin, disableDpiScalingAdjustment), includeTransparentObjects);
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

	void ThrowIfBrowserMode(string operationDescription, string alternativeMemberName) {
		if (!_globals.InBrowserEnvironment) return;
		throw new NotSupportedException(
			$"{operationDescription} is not supported in browser mode, because it waits for the GPU and the browser's single thread can not wait. " +
			$"Use {alternativeMemberName} instead."
		);
	}

	PixelPickResult? PickModelInstanceAtPhysicalViewportCoord(ResourceHandle<Renderer> handle, XYPair<int> viewportCoord, bool includeTransparentObjects) {
		ThrowIfBrowserMode("Synchronous model-instance picking", "PickModelInstanceFromRenderSurfaceAsync");
		var viewportSize = GetViewportPixelSize(handle);
		if (viewportCoord.X < 0 || viewportCoord.Y < 0 || viewportCoord.X >= viewportSize.X || viewportCoord.Y >= viewportSize.Y) return default;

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
			LocalFrameSynchronizationManager.FlushAllPendingCallbacks(pickRendererHandle);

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

	void RefreshViewportBeforeSurfaceQuery(ResourceHandle<Renderer> handle) {
		var rendererData = _loadedRenderers[handle];
		var curTargetSize = rendererData.RenderTarget.ViewportDimensions;
		if (curTargetSize.X <= 0 || curTargetSize.Y <= 0) return;
		var viewportData = rendererData.Viewport;
		RefreshViewportDimensionsIfRenderTargetSizeChanged(handle, ref rendererData, ref viewportData);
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

	public Scene GetScene(ResourceHandle<Renderer> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _loadedRenderers[handle].Scene;
	}
	public Camera GetCamera(ResourceHandle<Renderer> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _loadedRenderers[handle].Camera;
	}
	public Window? GetWindow(ResourceHandle<Renderer> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _loadedRenderers[handle].RenderTarget.IsWindow 
			? _loadedRenderers[handle].RenderTarget.AsWindow
			: null;
	}
	public RenderOutputBuffer? GetBuffer(ResourceHandle<Renderer> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _loadedRenderers[handle].RenderTarget.IsBuffer 
			? _loadedRenderers[handle].RenderTarget.AsBuffer
			: null;
	}

	public string GetNameAsNewStringObject(ResourceHandle<Renderer> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return new String(_globals.GetResourceName(handle.Ident, DefaultRendererName));
	}
	public int GetNameLength(ResourceHandle<Renderer> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _globals.GetResourceName(handle.Ident, DefaultRendererName).Length;
	}
	public void CopyName(ResourceHandle<Renderer> handle, Span<char> destinationBuffer) {
		ThrowIfThisOrHandleIsDisposed(handle);
		_globals.CopyResourceName(handle.Ident, DefaultRendererName, destinationBuffer);
	}
	public string GetNameAsNewStringObject(ResourceHandle<RenderOutputBuffer> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return new String(_globals.GetResourceName(handle.Ident, DefaultRenderOutputBufferName));
	}
	public int GetNameLength(ResourceHandle<RenderOutputBuffer> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _globals.GetResourceName(handle.Ident, DefaultRenderOutputBufferName).Length;
	}
	public void CopyName(ResourceHandle<RenderOutputBuffer> handle, Span<char> destinationBuffer) {
		ThrowIfThisOrHandleIsDisposed(handle);
		_globals.CopyResourceName(handle.Ident, DefaultRenderOutputBufferName, destinationBuffer);
	}

	void SetUpSceneForRender(ResourceHandle<Renderer> handle) {
		var rendererData = _loadedRenderers[handle];
		var scene = rendererData.Scene;
		var camera = rendererData.Camera;
		var quality = rendererData.Quality.ShadowQuality;
		var viewport = rendererData.Viewport;
		var localSceneImpl = (LocalSceneBuilder) scene.Implementation;
		var sceneHandle = scene.GetHandleWithoutDisposeCheck();

		localSceneImpl.PrepareCameraSensitiveObjectsForRender(sceneHandle, camera);
		var canvasBounds = viewport.DesiredDimensions.ExtractViewportPixelBounds(rendererData.RenderTarget.ViewportDimensions);
		localSceneImpl.PrepareCanvasObjectsForRender(
			sceneHandle,
			canvasBounds.Size,
			canvasBounds.BottomLeft,
			rendererData.RenderTarget.ViewportDimensions,
			rendererData.RenderTarget.IsWindow ? rendererData.RenderTarget.AsWindow.LogicalSize : rendererData.RenderTarget.ViewportDimensions
		);
		SetViewDepthOfFieldEnabled(viewport.Handle, camera.FocusDistance != null).ThrowIfFailure(); 

		var cameraNear = camera.NearPlaneDistance;
		var cameraFar = camera.FarPlaneDistance;
		switch (quality) {
			case Quality.VeryLow:
				localSceneImpl.SetLightShadowFidelity(
					sceneHandle,
					quality,
					pointLightFidelity:			new(64, 1),
					spotLightFidelity:			new(64, 1),
					directionalLightMapSize:	512,
					directionalCascadeCount:	1,
					cameraNear,
					cameraFar
				);
				break;
			case Quality.Low:
				localSceneImpl.SetLightShadowFidelity(
					sceneHandle,
					quality,
					pointLightFidelity:			new(256, 1),
					spotLightFidelity:			new(256, 1),
					directionalLightMapSize:	1024,
					directionalCascadeCount:	2,
					cameraNear,
					cameraFar
				);
				break;
			default:
				localSceneImpl.SetLightShadowFidelity(
					sceneHandle,
					quality,
					pointLightFidelity:			new(512, 1),
					spotLightFidelity:			new(512, 1),
					directionalLightMapSize:	2048,
					directionalCascadeCount:	3,
					cameraNear,
					cameraFar
				);
				break;
			case Quality.High:
				localSceneImpl.SetLightShadowFidelity(
					sceneHandle,
					quality,
					pointLightFidelity:			new(1024, 2),
					spotLightFidelity:			new(1024, 2),
					directionalLightMapSize:	2048,
					directionalCascadeCount:	4,
					cameraNear,
					cameraFar
				);
				break;
			case Quality.VeryHigh:
				localSceneImpl.SetLightShadowFidelity(
					sceneHandle,
					quality,
					pointLightFidelity:			new(2048, 4),
					spotLightFidelity:			new(2048, 4),
					directionalLightMapSize:	4096,
					directionalCascadeCount:	4,
					cameraNear,
					cameraFar
				);
				break;
		}

		localSceneImpl.SetUpFogForRender(sceneHandle, camera, _loadedRenderers[handle].Viewport.Handle);
	}

	#region Native Methods
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "allocate_swap_chain")]
	static extern InteropResult AllocateSwapChain(
		UIntPtr windowHandle,
		out UIntPtr swapChainHandle
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "allocate_renderer")]
	static extern InteropResult AllocateRenderer(
		out UIntPtr rendererHandle
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "allocate_reclamation_swap_chain")]
	static extern InteropResult AllocateReclamationSwapChain(
		out UIntPtr swapChainHandle
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "get_render_targets_are_vertically_flipped")]
	static extern InteropResult GetRenderTargetsAreVerticallyFlipped(
		out InteropBool outResult
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "collect_gpu_garbage")]
	static extern InteropResult CollectGpuGarbageAndForceDisposalQueueDrain(
		UIntPtr rendererHandle,
		UIntPtr swapChainHandle
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "allocate_view_descriptor")]
	static extern InteropResult AllocateViewDescriptor(
		UIntPtr sceneHandle,
		UIntPtr cameraHandle,
		UIntPtr optionalRenderTargetHandle,
		out UIntPtr outViewDescriptorHandle
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "dispose_view_descriptor")]
	static extern InteropResult DisposeViewDescriptor(
		UIntPtr viewDescriptorHandle
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "dispose_renderer")]
	static extern InteropResult DisposeRenderer(
		UIntPtr rendererHandle
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "dispose_swap_chain")]
	static extern InteropResult DisposeSwapChain(
		UIntPtr swapChainHandle
	);

	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "set_view_descriptor_size")]
	static extern InteropResult SetViewDescriptorSize(
		UIntPtr viewDescriptorHandle,
		int x,
		int y,
		uint width,
		uint height
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "set_view_quality_configuration")]
	static extern InteropResult SetViewQualityConfiguration(UIntPtr viewDescriptorHandle, in ViewQualityConfigurationInterop config);

	[StructLayout(LayoutKind.Sequential, Pack = 1)]
	struct ViewQualityConfigurationInterop {
		public int ShadowFidelityLevel;
		public int ScreenSpaceEffectsLevel;
		public int AntiAliasingMode;
		public int AmbientOcclusionQuality;
		public float AmbientOcclusionStrength;
		public InteropBool PostProcessingEnabled;
		public float InternalResolutionScalar;
		public int HdrColorPrecision;
		public InteropBool ShadowsEnabled;
		public int BloomQuality;
		public float BloomStrength;
		public int DepthOfFieldQuality;
		public float DepthOfFieldStrength;
		public InteropBool Dithering;
		public InteropBool GuardBand;
		public byte VsmMsaaSamples;
	}
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "set_view_frustum_culling_enabled")]
	static extern InteropResult SetViewFrustumCullingEnabled(
		UIntPtr viewDescriptorHandle,
		InteropBool enabled
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "set_view_depth_of_field_enabled")]
	static extern InteropResult SetViewDepthOfFieldEnabled(
		UIntPtr viewDescriptorHandle,
		InteropBool enabled
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "set_view_compositing_mode")]
	static extern InteropResult SetViewCompositingMode(
		UIntPtr viewDescriptorHandle,
		InteropBool blendTranslucent,
		InteropBool clearDepth
	);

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

	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "render_scene")]
	static extern InteropResult RenderScene(
		UIntPtr rendererHandle,
		UIntPtr viewDescriptorHandle,
		UIntPtr swapChainHandle,
		InteropBool invokeBeginFrame,
		InteropBool invokeEndFrame
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "render_scene_standalone")]
	static extern unsafe InteropResult RenderScene(
		UIntPtr rendererHandle,
		UIntPtr viewDescriptorHandle,
		UIntPtr renderTargetHandle,
		InteropBool clearAndDiscard,
		byte* optionalReadbackBufferPtr,
		uint readbackBufferLengthBytes,
		uint readbackBufferWidth,
		uint readbackBufferHeight,
		nuint readbackBufferIdentity,
		InteropBool waitForReadbackCompletion,
		InteropBool flipVertically
	);

	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "allocate_render_target")]
	static extern InteropResult AllocateRenderTarget(
		int width,
		int height,
		InteropBool includeDepthBuffer,
		out UIntPtr textureHandle,
		out UIntPtr renderTargetHandle
	);

	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "dispose_render_target")]
	static extern InteropResult DisposeRenderTarget(
		UIntPtr renderTargetHandle
	);

	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "dispose_render_target_buffer")]
	static extern InteropResult DisposeRenderTargetBuffer(
		UIntPtr textureHandle
	);
	
	[UnmanagedCallersOnly]
	public static void RenewSwapchains() {
		lock (_loadedTargetDataMutationLock) {
			foreach (var builder in _buildersWithPotentialLoadedTargets) {
				builder.HandleSwapchainRenewalHintNotice();
			}
		}
	}
	#endregion

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	Renderer HandleToInstance(ResourceHandle<Renderer> h) => new(h, this);
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	RenderOutputBuffer HandleToInstance(ResourceHandle<RenderOutputBuffer> h) => new(h, _renderOutputBufferImplProvider);
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	Texture HandleToInstance(ResourceHandle<Texture> h) => new(h, _textureImplProvider);

	public override string ToString() => _isDisposed ? "TinyFFR Local Renderer Builder [Disposed]" : "TinyFFR Local Renderer Builder";

	#region Resource Directory
	public unsafe IndirectEnumerable<object, Renderer> AllActiveInstances {
		get {
			static LocalRendererBuilder CastSelf(object self) => self as LocalRendererBuilder ?? throw new InvalidOperationException($"Enumeration invoked on {self?.GetType().Name}.");
			static int GetCount(object self) => CastSelf(self)._loadedRenderers.Count;
			static int GetVersion(object self) => CastSelf(self)._loadedRenderers.Version;
			static Renderer GetItem(object self, int index) => CastSelf(self).HandleToInstance(CastSelf(self)._loadedRenderers.GetPairAtIndex(index).Key);

			ThrowIfThisIsDisposed();
			return new(
				this,
				GetVersion(this),
				&GetCount,
				&GetVersion,
				&GetItem
			);
		}
	}
	public bool ResourceNameMatchIsMatching(Renderer resource, ReadOnlySpan<char> name, bool allowPartialMatch, StringComparison comparisonType) {
		var handle = resource.GetHandleWithoutDisposeCheck();
		ThrowIfThisOrHandleIsDisposed(handle);
		return allowPartialMatch
			? _globals.GetResourceName(handle.Ident, DefaultRendererName).Contains(name, comparisonType)
			: _globals.GetResourceName(handle.Ident, DefaultRendererName).Equals(name, comparisonType);
	}
	unsafe IndirectEnumerable<object, RenderOutputBuffer> IResourceDirectory<RenderOutputBuffer>.AllActiveInstances {
		get {
			static LocalRendererBuilder CastSelf(object self) => self as LocalRendererBuilder ?? throw new InvalidOperationException($"Enumeration invoked on {self?.GetType().Name}.");
			static int GetCount(object self) => CastSelf(self)._loadedBuffers.Count;
			static int GetVersion(object self) => CastSelf(self)._loadedBuffers.Version;
			static RenderOutputBuffer GetItem(object self, int index) => CastSelf(self).HandleToInstance(CastSelf(self)._loadedBuffers.GetPairAtIndex(index).Key);

			ThrowIfThisIsDisposed();
			return new(
				this,
				GetVersion(this),
				&GetCount,
				&GetVersion,
				&GetItem
			);
		}
	}
	bool IResourceDirectory<RenderOutputBuffer>.ResourceNameMatchIsMatching(RenderOutputBuffer resource, ReadOnlySpan<char> name, bool allowPartialMatch, StringComparison comparisonType) {
		var handle = resource.GetHandleWithoutDisposeCheck();
		ThrowIfThisOrHandleIsDisposed(handle);
		return allowPartialMatch
			? _globals.GetResourceName(handle.Ident, DefaultRenderOutputBufferName).Contains(name, comparisonType)
			: _globals.GetResourceName(handle.Ident, DefaultRenderOutputBufferName).Equals(name, comparisonType);
	}
	#endregion

	#region Disposal
	bool RenderTargetUnionIsInUse(RenderTargetUnion rtu) {
		foreach (var rendererData in _loadedRenderers.Values) {
			if (rendererData.RenderTarget == rtu) return true;
		}
		foreach (var compositorData in _loadedCompositors.Values) {
			if (compositorData.RenderTarget == rtu) return true;
		}
		
		return false;
	}
	
	public bool IsDisposed(ResourceHandle<Renderer> handle) => _isDisposed || !_loadedRenderers.ContainsKey(handle);
	public void Dispose(ResourceHandle<Renderer> handle) {
		if (IsDisposed(handle)) return;
		_globals.DependencyTracker.ThrowForPrematureDisposalIfTargetHasDependents(HandleToInstance(handle));

		var data = _loadedRenderers[handle];
		if (data.EmitFences) LocalFrameSynchronizationManager.DeregisterRenderer(handle);

		_globals.DependencyTracker.DeregisterDependency(HandleToInstance(handle), data.Camera);
		_globals.DependencyTracker.DeregisterDependency(HandleToInstance(handle), data.Scene);
		if (data.RenderTarget.IsWindow) _globals.DependencyTracker.DeregisterDependency(HandleToInstance(handle), data.RenderTarget.AsWindow);
		if (data.RenderTarget.IsBuffer) _globals.DependencyTracker.DeregisterDependency(HandleToInstance(handle), data.RenderTarget.AsBuffer);
		if (data.RenderTarget.IsExportableSurface) _globals.DependencyTracker.DeregisterDependency(HandleToInstance(handle), data.RenderTarget.AsExportableSurface);
		_globals.DisposeResourceNameIfExists(handle.Ident);

		DisposeViewDescriptor(
			data.Viewport.Handle
		).ThrowIfFailure();

		_loadedRenderers.Remove(handle);
		// We force a GPU GC if we're releasing a render target to make sure we don't hold on to an old swapchain.
		// If we did hold on to it and it's e.g. 4K double buffered we'd risk hitting the VRAM limit if the user
		// is invoking an RTU recreation many times over a few frames (sounds unlikely but imagine e.g window resize
		// via click + drag).
		if (ReleaseRenderTargetUnionIfUnused(data.RenderTarget)) CollectGpuGarbageAndForceDisposalQueueDrain();
	}

	bool ReleaseRenderTargetUnionIfUnused(RenderTargetUnion rtu) {
		if (RenderTargetUnionIsInUse(rtu)) return false;

		TargetSpecificData swapChainData;
		lock (_loadedTargetDataMutationLock) {
			if (!_loadedTargets.Remove(rtu, out swapChainData)) return false;
		}
		DisposeRenderer(
			swapChainData.RendererPtr
		).ThrowIfFailure();
		if (swapChainData.SwapChainPtr == null) return true;
		DisposeSwapChain(
			swapChainData.SwapChainPtr.Value
		).ThrowIfFailure();
		return true;
	}

	public bool IsDisposed(ResourceHandle<RenderOutputBuffer> handle) => _isDisposed || !_loadedBuffers.ContainsKey(handle);
	public unsafe void Dispose(ResourceHandle<RenderOutputBuffer> handle) {
		if (IsDisposed(handle)) return;

		var data = _loadedBuffers[handle];
		_globals.DependencyTracker.ThrowForPrematureDisposalIfTargetHasDependents(HandleToInstance(handle));
		_globals.DependencyTracker.DeregisterDependency(HandleToInstance(new ResourceHandle<Texture>(data.TextureHandle)), HandleToInstance(handle));
		LocalFrameSynchronizationManager.QueueResourceDisposal(data.TextureHandle, &DisposeRenderTargetBuffer);
		LocalFrameSynchronizationManager.QueueResourceDisposal(data.RenderTargetHandle, &DisposeRenderTarget);
		_globals.DisposeResourceNameIfExists(handle.Ident);

		_loadedBuffers.Remove(handle);
	}

	public void Dispose() {
		if (_isDisposed) return;
		try {
			FaultAndDisposePendingAsyncCaptures();
			lock (_loadedTargetDataMutationLock) {
				_buildersWithPotentialLoadedTargets.Remove(this);
			}
			while (_loadedCompositors.Count > 0) {
				Dispose(_loadedCompositors.GetPairAtIndex(0).Key);
			}
			while (_loadedRenderers.Count > 0) {
				Dispose(_loadedRenderers.GetPairAtIndex(0).Key);
			}
			while (_loadedBuffers.Count > 0) {
				Dispose(_loadedBuffers.GetPairAtIndex(0).Key);
			}
			while (_loadedExportableSurfaces.Count > 0) {
				Dispose(_loadedExportableSurfaces.GetPairAtIndex(0).Key);
			}
			CollectGpuGarbageAndForceDisposalQueueDrain();
			while (_loadedImportableSurfaces.Count > 0) {
				Dispose(_loadedImportableSurfaces.GetPairAtIndex(0).Key);
			}

			DisposeRenderer(_reclamationRendererHandle).ThrowIfFailure();
			DisposeSwapChain(_reclamationSwapChainHandle).ThrowIfFailure();

			_loadedCompositors.Dispose();
			_loadedRenderers.Dispose();
			lock (_loadedTargetDataMutationLock) {
				_loadedTargets.Dispose();
			}
			_loadedBuffers.Dispose();
			_loadedExportableSurfaces.Dispose();
			_loadedImportableSurfaces.Dispose();
			_compositedRendererVectorPool.Dispose();
		}
		finally {
			_isDisposed = true;
		}
	}

	void ThrowIfThisOrHandleIsDisposed(ResourceHandle<Renderer> handle) => ObjectDisposedException.ThrowIf(IsDisposed(handle), typeof(Renderer));
	void ThrowIfThisOrHandleIsDisposed(ResourceHandle<RenderOutputBuffer> handle) => ObjectDisposedException.ThrowIf(IsDisposed(handle), typeof(RenderOutputBuffer));
	void ThrowIfThisIsDisposed() => ObjectDisposedException.ThrowIf(_isDisposed, this);
	#endregion
}
