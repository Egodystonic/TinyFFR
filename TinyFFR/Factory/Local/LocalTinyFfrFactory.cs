// Created on 2024-01-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2024

using System;
using System.Threading;
using Egodystonic.TinyFFR.Assets;
using Egodystonic.TinyFFR.Assets.Baking;
using Egodystonic.TinyFFR.Assets.Local;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Assets.Materials.Local;
using Egodystonic.TinyFFR.Assets.Meshes;
using Egodystonic.TinyFFR.Assets.Meshes.Local;
using Egodystonic.TinyFFR.Assets.Text;
using Egodystonic.TinyFFR.Environment;
using Egodystonic.TinyFFR.Environment.Local;
using Egodystonic.TinyFFR.Interop;
using Egodystonic.TinyFFR.Rendering;
using Egodystonic.TinyFFR.Rendering.Local;
using Egodystonic.TinyFFR.Resources;
using Egodystonic.TinyFFR.Resources.Local;
using Egodystonic.TinyFFR.Resources.Memory;
using Egodystonic.TinyFFR.Threading;
using Egodystonic.TinyFFR.World;

namespace Egodystonic.TinyFFR.Factory.Local;

/// <summary>
/// The default, host-system-backed, local-hardware-utilising implementation of <see cref="ILocalTinyFfrFactory"/>. This is TinyFFR's primary entry point for desktop applications.
/// </summary>
public sealed class LocalTinyFfrFactory : ILocalTinyFfrFactory, ILocalGpuHoldingBufferAllocator {
	static LocalTinyFfrFactory? _instance = null;

	readonly ResourceDependencyTracker _dependencyTracker = new();
	readonly ManagedStringPool _stringPool = new();
	readonly HeapPool _heapPool = new();
	readonly ArrayPoolBackedMap<ResourceIdent, ManagedStringPool.RentedStringHandle> _resourceNameMap = new();
	readonly LocalResourceGroupImplProvider _resourceGroupProvider;
#pragma warning disable CA2213 // We don't dispose this pool here because it needs to be disposed only when the native lib is done with the memory. This might be after disposal of this factory.
	readonly FixedByteSlabPool _gpuHoldingBufferPool;
#pragma warning restore CA2213
	readonly long _gpuHoldingBufferFlushThresholdBytes;
	readonly long _gpuHoldingBufferStallThresholdBytes;

	readonly LocalFactoryGlobalObjectGroup _globals;
	readonly CooperativeThreadPool _threadPool;
	readonly LocalDisplayDiscoverer _displayDiscoverer;
	readonly LocalWindowBuilder _windowBuilder;
	readonly LocalApplicationLoopBuilder _applicationLoopBuilder;
	readonly LocalAssetLoader _assetLoader;
	readonly LocalAssetBakery _assetBakery;
	readonly LocalCameraBuilder _cameraBuilder;
	readonly LocalLightBuilder _lightBuilder;
	readonly LocalObjectBuilder _objectBuilder;
	readonly LocalSceneBuilder _sceneBuilder;
	readonly LocalRendererBuilder _rendererBuilder;
	readonly LocalResourceAllocator _resourceAllocator;
	readonly ResourceDirectory _resourceDirectory;

	/// <inheritdoc/>
	public IDisplayDiscoverer DisplayDiscoverer => IsDisposed ? throw new ObjectDisposedException(nameof(ILocalTinyFfrFactory)) : _displayDiscoverer;
	/// <inheritdoc/>
	public IWindowBuilder WindowBuilder => IsDisposed ? throw new ObjectDisposedException(nameof(ILocalTinyFfrFactory)) : _windowBuilder;
	/// <inheritdoc/>
	public ILocalApplicationLoopBuilder ApplicationLoopBuilder => IsDisposed ? throw new ObjectDisposedException(nameof(ILocalTinyFfrFactory)) : _applicationLoopBuilder;
	/// <inheritdoc/>
	public ILocalAssetLoader AssetLoader => IsDisposed ? throw new ObjectDisposedException(nameof(ILocalTinyFfrFactory)) : _assetLoader;
	/// <inheritdoc/>
	public IAssetBakery AssetBakery => IsDisposed ? throw new ObjectDisposedException(nameof(ILocalTinyFfrFactory)) : _assetBakery;
	/// <inheritdoc/>
	public IMeshBuilder MeshBuilder => AssetLoader.MeshBuilder;
	/// <inheritdoc/>
	public IMaterialBuilder MaterialBuilder => AssetLoader.MaterialBuilder;
	/// <inheritdoc/>
	public ITextureBuilder TextureBuilder => AssetLoader.TextureBuilder;
	/// <inheritdoc/>
	public ICameraBuilder CameraBuilder => IsDisposed ? throw new ObjectDisposedException(nameof(ILocalTinyFfrFactory)) : _cameraBuilder;
	/// <inheritdoc/>
	public ILightBuilder LightBuilder => IsDisposed ? throw new ObjectDisposedException(nameof(ILocalTinyFfrFactory)) : _lightBuilder;
	/// <inheritdoc/>
	public IObjectBuilder ObjectBuilder => IsDisposed ? throw new ObjectDisposedException(nameof(ILocalTinyFfrFactory)) : _objectBuilder;
	/// <inheritdoc/>
	public ISceneBuilder SceneBuilder => IsDisposed ? throw new ObjectDisposedException(nameof(ILocalTinyFfrFactory)) : _sceneBuilder;
	/// <inheritdoc/>
	public IRendererBuilder RendererBuilder => IsDisposed ? throw new ObjectDisposedException(nameof(ILocalTinyFfrFactory)) : _rendererBuilder;
	/// <inheritdoc/>
	public IResourceAllocator ResourceAllocator => IsDisposed ? throw new ObjectDisposedException(nameof(ILocalTinyFfrFactory)) : _resourceAllocator;
	FixedByteSlabPool ILocalGpuHoldingBufferAllocator.GpuHoldingBufferPool => _gpuHoldingBufferPool;
	long ILocalGpuHoldingBufferAllocator.GpuHoldingBufferFlushThresholdBytes => _gpuHoldingBufferFlushThresholdBytes;
	long ILocalGpuHoldingBufferAllocator.GpuHoldingBufferStallThresholdBytes => _gpuHoldingBufferStallThresholdBytes;
	bool ILocalGpuHoldingBufferAllocator.PermitStallingOnUpload => _globals.PrimaryThreadStallingSupported;
	IApplicationLoopBuilder ITinyFfrFactory.ApplicationLoopBuilder => ApplicationLoopBuilder;
	/// <inheritdoc/>
	public IResourceDirectory ResourceDirectory => IsDisposed ? throw new ObjectDisposedException(nameof(ILocalTinyFfrFactory)) : _resourceDirectory;

	ResourceDirectory ConstructResourceDirectory() {
		return new ResourceDirectory(new ArrayPoolBackedMap<Type, object> {
			[typeof(Display)] = DisplayDiscoverer,
			[typeof(Window)] = WindowBuilder,
			[typeof(ApplicationLoop)] = ApplicationLoopBuilder,
			[typeof(Model)] = AssetLoader,
			[typeof(Mesh)] = MeshBuilder,
			[typeof(Material)] = MaterialBuilder,
			[typeof(Texture)] = TextureBuilder,
			[typeof(Camera)] = CameraBuilder,
			[typeof(Light)] = LightBuilder,
			[typeof(PointLight)] = LightBuilder,
			[typeof(SpotLight)] = LightBuilder,
			[typeof(DirectionalLight)] = LightBuilder,
			[typeof(ModelInstance)] = ObjectBuilder,
			[typeof(Scene)] = SceneBuilder,
			[typeof(Renderer)] = RendererBuilder,
			[typeof(RenderOutputBuffer)] = RendererBuilder,
			[typeof(ExportableRenderSurface)] = RendererBuilder,
			[typeof(ImportableRenderSurface)] = RendererBuilder,
			[typeof(RendererCompositor)] = RendererBuilder,
			[typeof(BackdropTexture)] = AssetLoader,
			[typeof(Font)] = AssetLoader,
			[typeof(MeshAnimation)] = ((LocalMeshBuilder) MeshBuilder).AnimationTableProvider,
			[typeof(MeshNode)] = ((LocalMeshBuilder) MeshBuilder).AnimationTableProvider,
			[typeof(MeshGroupAnimationTable)] = ((LocalMeshBuilder) MeshBuilder).MeshGroupAnimationTableImplProvider,
			[typeof(DynamicVertexBuffer)] = MeshBuilder,
			[typeof(ResourceGroup)] = _resourceGroupProvider,
		});
	}

	/// <summary>
	/// Constructs and initializes a new <see cref="LocalTinyFfrFactory"/> and executes local initialization work.
	/// </summary>
	/// <remarks>
	/// Only one <see cref="LocalTinyFfrFactory"/> may be live at any given time; disposing this instance (see <see cref="Dispose"/>) is required before another can be constructed.
	/// This must be constructed on, and subsequently used only from, whichever thread you intend to treat as the "primary" thread for TinyFFR's purposes.
	/// </remarks>
	/// <param name="factoryConfig">General factory-level configuration. Defaults to <see langword="new"/> <see cref="LocalTinyFfrFactoryConfig"/> if <see langword="null"/>.</param>
	/// <param name="localLoopBuilderConfig">Configuration for the <see cref="ILocalApplicationLoopBuilder"/>. Defaults to <see langword="new"/> <see cref="LocalApplicationLoopBuilderConfig"/>() if <see langword="null"/>.</param>
	/// <param name="windowBuilderConfig">Configuration for the <see cref="IWindowBuilder"/>. Defaults to <see langword="new"/> <see cref="WindowBuilderConfig"/>() if <see langword="null"/>.</param>
	/// <param name="assetLoaderConfig">Configuration for the <see cref="ILocalAssetLoader"/>. Defaults to <see langword="new"/> <see cref="LocalAssetLoaderConfig"/>() if <see langword="null"/>.</param>
	/// <param name="rendererBuilderConfig">Configuration for the <see cref="IRendererBuilder"/>. Defaults to <see langword="new"/> <see cref="RendererBuilderConfig"/>() if <see langword="null"/>.</param>
	/// <param name="assetBakeryConfig">Configuration for the <see cref="IAssetBakery"/>. Defaults to <see langword="new"/> <see cref="AssetBakeryConfig"/>() if <see langword="null"/>.</param>
	/// <exception cref="InvalidOperationException">Thrown if another <see cref="LocalTinyFfrFactory"/> is already live.</exception>
	/// <exception cref="ArgumentException">Thrown if <paramref name="factoryConfig"/>'s <see cref="LocalTinyFfrFactoryConfig.UploadMemoryBufferStallThresholdBytes"/> is less than its <see cref="LocalTinyFfrFactoryConfig.UploadMemoryBufferFlushThresholdBytes"/>.</exception>
	public unsafe LocalTinyFfrFactory(LocalTinyFfrFactoryConfig? factoryConfig = null, LocalApplicationLoopBuilderConfig? localLoopBuilderConfig = null, WindowBuilderConfig? windowBuilderConfig = null, LocalAssetLoaderConfig? assetLoaderConfig = null, RendererBuilderConfig? rendererBuilderConfig = null, AssetBakeryConfig? assetBakeryConfig = null) {
		if (_instance != null) throw new InvalidOperationException($"Only one {nameof(LocalTinyFfrFactory)} may be live at any given time. Dispose the previous instance before creating another one.");

		factoryConfig ??= new();
		if (factoryConfig.BrowserMode && factoryConfig.ThreadingConfig.WorkerThreadCount is > 0) {
			throw new ArgumentException(
				$"Worker threads are not supported in browser mode; {nameof(ThreadingConfig.WorkerThreadCount)} must be null or 0.",
				nameof(factoryConfig)
			);
		}
		if (factoryConfig.UploadMemoryBufferStallThresholdBytes < factoryConfig.UploadMemoryBufferFlushThresholdBytes) {
			throw new ArgumentException(
				$"{nameof(LocalTinyFfrFactoryConfig.UploadMemoryBufferStallThresholdBytes)} ({factoryConfig.UploadMemoryBufferStallThresholdBytes}) must not be less than " +
				$"{nameof(LocalTinyFfrFactoryConfig.UploadMemoryBufferFlushThresholdBytes)} ({factoryConfig.UploadMemoryBufferFlushThresholdBytes}).",
				nameof(factoryConfig)
			);
		}
		windowBuilderConfig ??= new();
		assetLoaderConfig ??= new();
		rendererBuilderConfig ??= new();
		localLoopBuilderConfig ??= new();
		assetBakeryConfig ??= new();

		try {
			Log.Receiver = factoryConfig.Logger;

			ThreadSafetyTracker.SetPrimaryThread(Thread.CurrentThread);
			LocalFileSystemUtils.EnsureThreadLocalBufferIsAllocated();
			LocalFileSystemUtils.AttemptToEnsureApplicationDataFolderExists();
			LocalNativeUtils.InitializeNativeLibIfNecessary(factoryConfig.HeadlessMode);
			var actualRenderingApi = rendererBuilderConfig.GetActualRenderingApi();

			var quantifiedMemoryUsage = factoryConfig.QuantifiedMemoryUsage;
			TinyFfrArrayPool.MaxRetainedLargeBufferBytes = quantifiedMemoryUsage.MaxRetainedLargeBufferBytes;

			OnFactoryBuild(
				rendererBuilderConfig.EnableVSync,
				quantifiedMemoryUsage.CommandBufferSizeMb,
				quantifiedMemoryUsage.MinCommandBufferSizeMb,
				quantifiedMemoryUsage.PerRenderPassArenaSizeMb,
				quantifiedMemoryUsage.DriverHandleArenaSizeMb,
				quantifiedMemoryUsage.PerFrameCommandsSizeMb,
				(int) actualRenderingApi,
				(void*) (delegate* unmanaged<void>) &LocalRendererBuilder.RenewSwapchains
			).ThrowIfFailure();
			LocalNativeUtils.EnableQueuedCommandFlushing(quantifiedMemoryUsage.MinCommandBufferSizeMb * MemoryUsageRubricExtensions.BytesPerMb);

			TextureCompressor.AscertainCompressionSupport();

			_threadPool = new CooperativeThreadPool(factoryConfig.ThreadingConfig, factoryConfig.BrowserMode);
			if (!factoryConfig.BrowserMode && SynchronizationContext.Current == null && factoryConfig.ThreadingConfig.InstallTinyFfrSynchronizationContextIfNonePreExisting) {
				SynchronizationContext.SetSynchronizationContext(new TinyFfrSynchronizationContext(_threadPool));
			}
			var resourceGroupProviderRef = new DeferredRef<LocalResourceGroupImplProvider>();
			var bakeryRef = new DeferredRef<LocalAssetBakery>();
			_gpuHoldingBufferPool = new FixedByteSlabPool(factoryConfig.MaxRetainedUploadMemoryBytes, factoryConfig.UploadMemoryBufferMaxRetentionTime);
			_gpuHoldingBufferFlushThresholdBytes = factoryConfig.UploadMemoryBufferFlushThresholdBytes;
			_gpuHoldingBufferStallThresholdBytes = factoryConfig.UploadMemoryBufferStallThresholdBytes;
			_globals = new LocalFactoryGlobalObjectGroup(
				this,
				_threadPool,
				_resourceNameMap,
				_dependencyTracker,
				_stringPool,
				_heapPool,
				resourceGroupProviderRef,
				bakeryRef,
				factoryConfig.EnhanceSecurity,
				factoryConfig.HeadlessMode,
				factoryConfig.BrowserMode
			);
			_resourceGroupProvider = new(_globals);
			resourceGroupProviderRef.Resolve(_resourceGroupProvider);

			_displayDiscoverer = new LocalDisplayDiscoverer(_globals);
			_windowBuilder = new LocalWindowBuilder(_globals, windowBuilderConfig, actualRenderingApi, _displayDiscoverer.All.ToArray().AsMemory());
			_applicationLoopBuilder = new LocalApplicationLoopBuilder(localLoopBuilderConfig, _globals);
			_assetLoader = new LocalAssetLoader(_globals, assetLoaderConfig);
			_assetBakery = new LocalAssetBakery(_globals, assetBakeryConfig);
			bakeryRef.Resolve(_assetBakery);
			_cameraBuilder = new LocalCameraBuilder(_globals);
			_lightBuilder = new LocalLightBuilder(_globals);
			_objectBuilder = new LocalObjectBuilder(_globals, (LocalMaterialBuilder) _assetLoader.MaterialBuilder);
			_sceneBuilder = new LocalSceneBuilder(_globals, _assetLoader, _cameraBuilder, _objectBuilder);
			_rendererBuilder = new LocalRendererBuilder(_globals, _sceneBuilder, rendererBuilderConfig);
			_resourceAllocator = new LocalResourceAllocator(_globals);
		
			_resourceDirectory = ConstructResourceDirectory();

			_instance = this;
		}
		catch {
			try {
				_threadPool?.Dispose();
			}
			finally {
				if (SynchronizationContext.Current is TinyFfrSynchronizationContext) SynchronizationContext.SetSynchronizationContext(null);
				LocalNativeUtils.DisableQueuedCommandFlushing();
				TinyFfrArrayPool.MaxRetainedLargeBufferBytes = TinyFfrArrayPool.UnlimitedLargeBufferRetention;
				ThreadSafetyTracker.ClearPrimaryThread();
				Log.Receiver = null;
			}
			throw;
		}
	}

	/// <inheritdoc/>
	public override string ToString() => IsDisposed ? "TinyFFR Local Renderer Factory [Disposed]" : "TinyFFR Local Renderer Factory";

	#region Disposal
	/// <summary>
	/// Whether this factory has been disposed.
	/// </summary>
	public bool IsDisposed { get; private set; }

	/// <summary>
	/// Disposes this factory and every resource it still owns, along with the underlying native rendering library.
	/// </summary>
	/// <remarks>
	/// Any resources created via this factory that have not already been disposed are immediately invalidated and must not be accessed afterwards.
	/// Must be called from the same (primary) thread this factory was constructed on.
	/// </remarks>
	public void Dispose() {
		// Maintainer's note: This is not simply accepting IDisposable because we want the flexibility
		// to make the factory objects disposable in future without forgetting to dispose them here.
		// In other words, even if 'o' isn't IDisposable today, it can be made IDisposable tomorrow and we
		// don't have to remember to add a dispose call in this function.
		static void DisposeObjectIfDisposable(object o) {
			(o as IDisposable)?.Dispose();
		}

		if (IsDisposed) return;
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		try {
			DisposeObjectIfDisposable(_threadPool);

			_dependencyTracker.EraseAllDependencies();

			// Maintainer's note: These are disposed in reverse order (e.g. opposite order compared to the order they're constructed in the ctor above)
			// However, by erasing all dependencies (above) we also try to avoid nasty dependency-related exceptions getting thrown which are ultimately not that useful as we're disposing everything anyway.
			DisposeObjectIfDisposable(_resourceDirectory);
			DisposeObjectIfDisposable(_resourceAllocator);
			DisposeObjectIfDisposable(_rendererBuilder);
			DisposeObjectIfDisposable(_sceneBuilder);
			DisposeObjectIfDisposable(_objectBuilder);
			DisposeObjectIfDisposable(_lightBuilder);
			DisposeObjectIfDisposable(_cameraBuilder);
			DisposeObjectIfDisposable(_assetBakery);
			DisposeObjectIfDisposable(_assetLoader);
			DisposeObjectIfDisposable(_applicationLoopBuilder);
			DisposeObjectIfDisposable(_windowBuilder);
			DisposeObjectIfDisposable(_displayDiscoverer);
			DisposeObjectIfDisposable(_resourceGroupProvider);
			DisposeObjectIfDisposable(_resourceNameMap);
			DisposeObjectIfDisposable(_heapPool);
			DisposeObjectIfDisposable(_stringPool);
			DisposeObjectIfDisposable(_dependencyTracker);
			LocalNativeUtils.DisableQueuedCommandFlushing();
			OnFactoryTeardown().ThrowIfFailure();
			LocalNativeUtils.DisposeTemporaryCpuBufferPoolIfSafe(this);
		}
		finally {
			IsDisposed = true;
			_instance = null;
			try {
				OutstandingAsyncOperationRegistry.InvokeDeferredContinuations();
			}
			finally {
				try {
					if (SynchronizationContext.Current is TinyFfrSynchronizationContext) SynchronizationContext.SetSynchronizationContext(null);
					TinyFfrArrayPool.ReleaseAllPooledMemory();
					TinyFfrArrayPool.MaxRetainedLargeBufferBytes = TinyFfrArrayPool.UnlimitedLargeBufferRetention;
					LocalFileSystemUtils.ReleaseThreadLocalBuffers();
				}
				finally {
					ThreadSafetyTracker.ClearPrimaryThread();
					Log.Receiver = null;
				}
			}
		}
	}

	internal void ThrowIfThisIsDisposed() {
		ObjectDisposedException.ThrowIf(IsDisposed, typeof(ITinyFfrFactory));
	}
	#endregion

	#region Native Methods
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "on_factory_build")]
	static extern unsafe InteropResult OnFactoryBuild(InteropBool enableVSync, uint commandBufferSizeMb, uint minCommandBufferSizeMb, uint perRenderPassArenaSizeMb, uint driverHandleArenaSizeMb, uint perFrameCommandsSizeMb, int renderingApiIndex, void* swapchainRenewalHintDelegate);

	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "on_factory_teardown")]
	static extern InteropResult OnFactoryTeardown();
	#endregion
}