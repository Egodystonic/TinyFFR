// Created on 2024-08-19 by Ben Bowen
// (c) Egodystonic / TinyFFR 2024

using System.IO;
using Egodystonic.TinyFFR.Assets.Baking;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.Interop;
using Egodystonic.TinyFFR.Rendering;
using Egodystonic.TinyFFR.Rendering.Local;
using Egodystonic.TinyFFR.Resources;
using Egodystonic.TinyFFR.Resources.Memory;
using Egodystonic.TinyFFR.Threading;
using Egodystonic.TinyFFR.World;
using static Egodystonic.TinyFFR.Assets.Baking.BakedResourceSchemata;

namespace Egodystonic.TinyFFR.Assets.Local;

unsafe partial class LocalAssetLoader : IResourceDirectory<BackdropTexture> {
	readonly record struct BackdropTextureData(UIntPtr SkyboxTextureHandle, UIntPtr IblTextureHandle, float MeasuredLux);
	const string DefaultBackdropTextureName = "Unnamed Backdrop Texture";
	const string HdrPreprocessedSkyboxFileSuffix = "_skybox.ktx";
	const string HdrPreprocessedIblFileSuffix = "_ibl.ktx";
	const string HdrPreprocessedSkyboxFileSearch = "*" + HdrPreprocessedSkyboxFileSuffix;
	const string HdrPreprocessedIblFileSearch = "*" + HdrPreprocessedIblFileSuffix;
	readonly LocalBackdropTextureImplProvider _backdropTextureImplProvider;
	readonly WorkerJobSyncHelper<LocalAssetLoader, BackdropLoadContext, BackdropTextureCreationConfig> _backdropLoadWorkerSyncHelper;
	readonly ArrayPoolBackedMap<ResourceHandle<BackdropTexture>, BackdropTextureData> _loadedBackdropTextures = new();
	nuint _prevBackdropTextureHandle = 0;

	#region Creation
	sealed class BackdropLoadContext : WorkerJobSyncHelper<LocalAssetLoader, BackdropLoadContext, BackdropTextureCreationConfig>.WorkerJobSyncHelperContext {
		// Primary thread owned
		public AssetLoadContextDataSource SkyboxSource { get; } = new();
		public AssetLoadContextDataSource IblSource { get; } = new();
		public PooledHeapMemory<char>? DirectoryPath { get; set; } = null;
		public AssetLoadContextDataSource HdrOrExrSource { get; } = new();
		public PooledHeapMemory<char>? DestinationDirectoryPath { get; set; } = null;
		public Quality Resolution { get; set; } = Quality.Standard;
		public BackdropAspectRatioCorrection AspectRatioCorrection { get; set; } = BackdropAspectRatioCorrection.Stretch;

		// Worker thread owned
		public PooledHeapMemory<byte>? SkyboxFileData { get; set; } = null;
		public PooledHeapMemory<byte>? IblFileData { get; set; } = null;

		public override void TearDown() {
			SkyboxFileData?.Dispose();
			SkyboxFileData = null;
			IblFileData?.Dispose();
			IblFileData = null;
			SkyboxSource.Reset();
			IblSource.Reset();
			DirectoryPath?.Dispose();
			DirectoryPath = null;
			HdrOrExrSource.Reset();
			DestinationDirectoryPath?.Dispose();
			DestinationDirectoryPath = null;
			Resolution = Quality.Standard;
			AspectRatioCorrection = BackdropAspectRatioCorrection.Stretch;
			HeapPool = null!;
			Self = null!;
		}
		
		public override void Dispose() { /* no-op */ }
	}

	void SetUpPreprocessedFileContext(BackdropLoadContext context, ReadOnlySpan<char> skyboxKtxFilePath, ReadOnlySpan<char> iblKtxFilePath, ReadOnlySpan<char> name) {
		context.SkyboxSource.SetAsFilePath(skyboxKtxFilePath, _globals.HeapPool);
		context.IblSource.SetAsFilePath(iblKtxFilePath, _globals.HeapPool);
		context.SetName(name);
	}
	void SetUpDirectoryContext(BackdropLoadContext context, ReadOnlySpan<char> directoryPath, ReadOnlySpan<char> name) {
		context.DirectoryPath = _globals.HeapPool.BorrowAndCopy(directoryPath);
		context.SetName(name);
	}
	void SetUpHdrOrExrContext(BackdropLoadContext context, ReadOnlySpan<char> hdrOrExrFilePath, ReadOnlySpan<char> name, Quality resolution, BackdropAspectRatioCorrection aspectRatioCorrection) {
		context.HdrOrExrSource.SetAsFilePath(hdrOrExrFilePath, _globals.HeapPool);
		context.Resolution = resolution;
		context.AspectRatioCorrection = aspectRatioCorrection;
		context.SetName(name);
	}
	void SetUpPreprocessOnlyContext(BackdropLoadContext context, ReadOnlySpan<char> hdrOrExrFilePath, ReadOnlySpan<char> destinationDirectoryPath, Quality resolution, BackdropAspectRatioCorrection aspectRatioCorrection) {
		context.HdrOrExrSource.SetAsFilePath(hdrOrExrFilePath, _globals.HeapPool);
		context.DestinationDirectoryPath = _globals.HeapPool.BorrowAndCopy(destinationDirectoryPath);
		context.Resolution = resolution;
		context.AspectRatioCorrection = aspectRatioCorrection;
	}

	public void PreprocessHdrOrExrTextureToBackdropTextureDirectory(ReadOnlySpan<char> hdrOrExrFilePath, ReadOnlySpan<char> destinationDirectoryPath, Quality backdropTextureResolution = Quality.Standard, BackdropAspectRatioCorrection aspectRatioCorrection = BackdropAspectRatioCorrection.Stretch) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();

		var contextWrapper = _backdropLoadWorkerSyncHelper.CreateContextWrapper();
		SetUpPreprocessOnlyContext(contextWrapper.Context, hdrOrExrFilePath, destinationDirectoryPath, backdropTextureResolution, aspectRatioCorrection);

		_ = contextWrapper.DispatchArbitrarySynchronousOperation(&PreprocessHdrOrExrCore);
	}
	public TinyFfrAsyncOperation PreprocessHdrOrExrTextureToBackdropTextureDirectoryAsync(ReadOnlySpan<char> hdrOrExrFilePath, ReadOnlySpan<char> destinationDirectoryPath, Quality backdropTextureResolution = Quality.Standard, BackdropAspectRatioCorrection aspectRatioCorrection = BackdropAspectRatioCorrection.Stretch) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();

		var contextWrapper = _backdropLoadWorkerSyncHelper.CreateContextWrapper();
		SetUpPreprocessOnlyContext(contextWrapper.Context, hdrOrExrFilePath, destinationDirectoryPath, backdropTextureResolution, aspectRatioCorrection);

		return contextWrapper.DispatchArbitraryAsynchronousOperation(&PreprocessHdrOrExrCore);
	}

	public BackdropTexture LoadBackdropTextureFromPreprocessedDirectory(ReadOnlySpan<char> directoryPath, in BackdropTextureCreationConfig config) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		config.ThrowIfInvalid();

		var contextWrapper = _backdropLoadWorkerSyncHelper.CreateContextWrapper();
		SetUpDirectoryContext(contextWrapper.Context, directoryPath, config.Name);

		return contextWrapper.DispatchResourceReturningSynchronousOperation(&LoadBackdropTextureFromPreprocessedDirectoryCore, in config);
	}
	public TinyFfrAsyncOperation<BackdropTexture> LoadBackdropTextureFromPreprocessedDirectoryAsync(ReadOnlySpan<char> directoryPath, in BackdropTextureCreationConfig config) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		config.ThrowIfInvalid();

		var contextWrapper = _backdropLoadWorkerSyncHelper.CreateContextWrapper();
		SetUpDirectoryContext(contextWrapper.Context, directoryPath, config.Name);

		return contextWrapper.DispatchResourceReturningAsynchronousOperation(&LoadBackdropTextureFromPreprocessedDirectoryCore, in config);
	}

	public BackdropTexture LoadPreprocessedBackdropTexture(ReadOnlySpan<char> skyboxKtxFilePath, ReadOnlySpan<char> iblKtxFilePath, in BackdropTextureCreationConfig config) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		config.ThrowIfInvalid();

		var contextWrapper = _backdropLoadWorkerSyncHelper.CreateContextWrapper();
		SetUpPreprocessedFileContext(contextWrapper.Context, skyboxKtxFilePath, iblKtxFilePath, config.Name);

		return contextWrapper.DispatchResourceReturningSynchronousOperation(&LoadPreprocessedBackdropTextureCore, in config);
	}
	public TinyFfrAsyncOperation<BackdropTexture> LoadPreprocessedBackdropTextureAsync(ReadOnlySpan<char> skyboxKtxFilePath, ReadOnlySpan<char> iblKtxFilePath, in BackdropTextureCreationConfig config) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		config.ThrowIfInvalid();

		var contextWrapper = _backdropLoadWorkerSyncHelper.CreateContextWrapper();
		SetUpPreprocessedFileContext(contextWrapper.Context, skyboxKtxFilePath, iblKtxFilePath, config.Name);

		return contextWrapper.DispatchResourceReturningAsynchronousOperation(&LoadPreprocessedBackdropTextureCore, in config);
	}

	public BackdropTexture LoadBackdropTexture(ReadOnlySpan<char> hdrOrExrFilePath, in BackdropTextureCreationConfig config, Quality backdropTextureResolution = Quality.Standard, BackdropAspectRatioCorrection aspectRatioCorrection = BackdropAspectRatioCorrection.Stretch) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		config.ThrowIfInvalid();

		var contextWrapper = _backdropLoadWorkerSyncHelper.CreateContextWrapper();
		SetUpHdrOrExrContext(contextWrapper.Context, hdrOrExrFilePath, config.Name, backdropTextureResolution, aspectRatioCorrection);

		return contextWrapper.DispatchResourceReturningSynchronousOperation(&LoadBackdropTextureCore, in config);
	}
	public TinyFfrAsyncOperation<BackdropTexture> LoadBackdropTextureAsync(ReadOnlySpan<char> hdrOrExrFilePath, in BackdropTextureCreationConfig config, Quality backdropTextureResolution = Quality.Standard, BackdropAspectRatioCorrection aspectRatioCorrection = BackdropAspectRatioCorrection.Stretch) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		config.ThrowIfInvalid();

		var contextWrapper = _backdropLoadWorkerSyncHelper.CreateContextWrapper();
		SetUpHdrOrExrContext(contextWrapper.Context, hdrOrExrFilePath, config.Name, backdropTextureResolution, aspectRatioCorrection);

		return contextWrapper.DispatchResourceReturningAsynchronousOperation(&LoadBackdropTextureCore, in config);
	}

	enum HdrOrExrFormat {
		Unknown,
		RadianceHdr,
		OpenExr
	}

	static HdrOrExrFormat DetectHdrOrExrFormat(ReadOnlySpan<byte> hdrOrExrData) {
		if (hdrOrExrData.StartsWith("#?"u8)) return HdrOrExrFormat.RadianceHdr;
		if (hdrOrExrData.StartsWith((ReadOnlySpan<byte>) [0x76, 0x2F, 0x31, 0x01])) return HdrOrExrFormat.OpenExr;
		return HdrOrExrFormat.Unknown;
	}

	static void ThrowIfNotHdrOrExrData(ReadOnlySpan<byte> hdrOrExrData, string paramName) {
		ThrowIfAssetDataIsEmpty(hdrOrExrData, paramName);
		if (DetectHdrOrExrFormat(hdrOrExrData) == HdrOrExrFormat.Unknown) {
			throw new ArgumentException("Given data is neither a Radiance HDR (.hdr) nor an OpenEXR (.exr) image.", paramName);
		}
	}

	void SetUpHdrOrExrDataContext(BackdropLoadContext context, ReadOnlySpan<byte> hdrOrExrData, ReadOnlySpan<char> name, Quality resolution, BackdropAspectRatioCorrection aspectRatioCorrection) {
		context.HdrOrExrSource.SetAsOwnedBinarySpan(hdrOrExrData, default, _globals.HeapPool);
		context.Resolution = resolution;
		context.AspectRatioCorrection = aspectRatioCorrection;
		context.SetName(name);
	}

	void SetUpPreprocessedDataContext(BackdropLoadContext context, ReadOnlySpan<byte> skyboxKtxData, ReadOnlySpan<byte> iblKtxData, ReadOnlySpan<char> name) {
		context.SkyboxSource.SetAsOwnedBinarySpan(skyboxKtxData, default, _globals.HeapPool);
		context.IblSource.SetAsOwnedBinarySpan(iblKtxData, default, _globals.HeapPool);
		context.SetName(name);
	}

	public void PreprocessHdrOrExrTextureToBackdropTextureDirectory(ReadOnlySpan<byte> hdrOrExrData, ReadOnlySpan<char> destinationDirectoryPath, Quality backdropTextureResolution = Quality.Standard, BackdropAspectRatioCorrection aspectRatioCorrection = BackdropAspectRatioCorrection.Stretch) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		ThrowIfNotHdrOrExrData(hdrOrExrData, nameof(hdrOrExrData));

		var contextWrapper = _backdropLoadWorkerSyncHelper.CreateContextWrapper();
		SetUpHdrOrExrDataContext(contextWrapper.Context, hdrOrExrData, default, backdropTextureResolution, aspectRatioCorrection);
		contextWrapper.Context.DestinationDirectoryPath = _globals.HeapPool.BorrowAndCopy(destinationDirectoryPath);

		_ = contextWrapper.DispatchArbitrarySynchronousOperation(&PreprocessHdrOrExrCore);
	}
	public TinyFfrAsyncOperation PreprocessHdrOrExrTextureToBackdropTextureDirectoryAsync(ReadOnlySpan<byte> hdrOrExrData, ReadOnlySpan<char> destinationDirectoryPath, Quality backdropTextureResolution = Quality.Standard, BackdropAspectRatioCorrection aspectRatioCorrection = BackdropAspectRatioCorrection.Stretch) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		ThrowIfNotHdrOrExrData(hdrOrExrData, nameof(hdrOrExrData));

		var contextWrapper = _backdropLoadWorkerSyncHelper.CreateContextWrapper();
		SetUpHdrOrExrDataContext(contextWrapper.Context, hdrOrExrData, default, backdropTextureResolution, aspectRatioCorrection);
		contextWrapper.Context.DestinationDirectoryPath = _globals.HeapPool.BorrowAndCopy(destinationDirectoryPath);

		return contextWrapper.DispatchArbitraryAsynchronousOperation(&PreprocessHdrOrExrCore);
	}

	public BackdropTexture LoadPreprocessedBackdropTexture(ReadOnlySpan<byte> skyboxKtxData, ReadOnlySpan<byte> iblKtxData, in BackdropTextureCreationConfig config) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		config.ThrowIfInvalid();
		ThrowIfAssetDataIsEmpty(skyboxKtxData, nameof(skyboxKtxData));
		ThrowIfAssetDataIsEmpty(iblKtxData, nameof(iblKtxData));

		var contextWrapper = _backdropLoadWorkerSyncHelper.CreateContextWrapper();
		SetUpPreprocessedDataContext(contextWrapper.Context, skyboxKtxData, iblKtxData, config.Name);

		return contextWrapper.DispatchResourceReturningSynchronousOperation(&LoadPreprocessedBackdropTextureCore, in config);
	}
	public TinyFfrAsyncOperation<BackdropTexture> LoadPreprocessedBackdropTextureAsync(ReadOnlySpan<byte> skyboxKtxData, ReadOnlySpan<byte> iblKtxData, in BackdropTextureCreationConfig config) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		config.ThrowIfInvalid();
		ThrowIfAssetDataIsEmpty(skyboxKtxData, nameof(skyboxKtxData));
		ThrowIfAssetDataIsEmpty(iblKtxData, nameof(iblKtxData));

		var contextWrapper = _backdropLoadWorkerSyncHelper.CreateContextWrapper();
		SetUpPreprocessedDataContext(contextWrapper.Context, skyboxKtxData, iblKtxData, config.Name);

		return contextWrapper.DispatchResourceReturningAsynchronousOperation(&LoadPreprocessedBackdropTextureCore, in config);
	}

	public BackdropTexture LoadBackdropTexture(ReadOnlySpan<byte> hdrOrExrData, in BackdropTextureCreationConfig config, Quality backdropTextureResolution = Quality.Standard, BackdropAspectRatioCorrection aspectRatioCorrection = BackdropAspectRatioCorrection.Stretch) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		config.ThrowIfInvalid();
		ThrowIfNotHdrOrExrData(hdrOrExrData, nameof(hdrOrExrData));

		var contextWrapper = _backdropLoadWorkerSyncHelper.CreateContextWrapper();
		SetUpHdrOrExrDataContext(contextWrapper.Context, hdrOrExrData, config.Name, backdropTextureResolution, aspectRatioCorrection);

		return contextWrapper.DispatchResourceReturningSynchronousOperation(&LoadBackdropTextureCore, in config);
	}
	public TinyFfrAsyncOperation<BackdropTexture> LoadBackdropTextureAsync(ReadOnlySpan<byte> hdrOrExrData, in BackdropTextureCreationConfig config, Quality backdropTextureResolution = Quality.Standard, BackdropAspectRatioCorrection aspectRatioCorrection = BackdropAspectRatioCorrection.Stretch) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		config.ThrowIfInvalid();
		ThrowIfNotHdrOrExrData(hdrOrExrData, nameof(hdrOrExrData));

		var contextWrapper = _backdropLoadWorkerSyncHelper.CreateContextWrapper();
		SetUpHdrOrExrDataContext(contextWrapper.Context, hdrOrExrData, config.Name, backdropTextureResolution, aspectRatioCorrection);

		return contextWrapper.DispatchResourceReturningAsynchronousOperation(&LoadBackdropTextureCore, in config);
	}

	public BackdropTexture LoadBinaryBackdropTexture(EmbeddedResourceResolver.ResourceDataRef iblData, EmbeddedResourceResolver.ResourceDataRef skyData, in BackdropTextureCreationConfig config) {
		ThrowIfThisIsDisposed();
		config.ThrowIfInvalid();
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		
		var measuredLux = BackdropIntensityUtils.MeasureLuxAtUnitIntensity(new ReadOnlySpan<byte>((byte*) iblData.DataPtr, iblData.DataLenBytes));
		LoadSkyboxFileInToMemory(
			(byte*) skyData.DataPtr, 
			skyData.DataLenBytes, 
			out var skyboxTextureHandle
		).ThrowIfFailure();

		try {
			LoadIblFileInToMemory(
				(byte*) iblData.DataPtr, 
				iblData.DataLenBytes, 
				out var iblTextureHandle
			).ThrowIfFailure();

			return StoreLoadedBackdropTexture(skyboxTextureHandle, iblTextureHandle, measuredLux, config.Name);
		}
		catch {
			UnloadSkyboxFileFromMemory(skyboxTextureHandle);
			throw;
		}
	}

	static object? PreprocessHdrOrExrCore(BackdropLoadContext context) {
		if (context.DestinationDirectoryPath is not { } destinationDirectoryPath) {
			throw new InvalidOperationException("No destination directory path set in context (this is a bug in TinyFFR).");
		}

		GenerateBackdropKtxData(context);
		WriteGeneratedKtxFiles(context, new String(destinationDirectoryPath.Span));
		return null;
	}

	static BackdropTexture LoadBackdropTextureCore(BackdropLoadContext context, in BackdropTextureCreationConfig config) {
		GenerateBackdropKtxData(context);
		return context.GenerateResourceOnPrimaryAndWait(&CompleteBackdropTextureCreation);
	}

	static BackdropTexture LoadBackdropTextureFromPreprocessedDirectoryCore(BackdropLoadContext context, in BackdropTextureCreationConfig config) {
		if (context.DirectoryPath is not { } directoryPath) {
			throw new InvalidOperationException("No directory path set in context (this is a bug in TinyFFR).");
		}

		return LoadBackdropTextureFromDirectory(context, new String(directoryPath.Span));
	}

	static BackdropTexture LoadPreprocessedBackdropTextureCore(BackdropLoadContext context, in BackdropTextureCreationConfig config) {
		if (context.SkyboxSource.Type == AssetLoadContextDataSourceType.Unset || context.IblSource.Type == AssetLoadContextDataSourceType.Unset) {
			throw new InvalidOperationException("No skybox and/or IBL source set in context (this is a bug in TinyFFR).");
		}

		return ReadKtxSourcesAndCreateBackdropTexture(context);
	}

	static BackdropTexture LoadBackdropTextureFromDirectory(BackdropLoadContext context, string directoryPath) {
		string? skyboxFile;
		string? iblFile;
		try {
			skyboxFile = Directory.GetFiles(directoryPath, HdrPreprocessedSkyboxFileSearch).FirstOrDefault();
			iblFile = Directory.GetFiles(directoryPath, HdrPreprocessedIblFileSearch).FirstOrDefault();
		}
		catch (Exception e) {
			throw new InvalidOperationException("Could not load processed HDR directory.", e);
		}

		if (skyboxFile == null || iblFile == null) {
			throw new InvalidOperationException($"Could not find skybox ({HdrPreprocessedSkyboxFileSearch}) and/or IBL ({HdrPreprocessedIblFileSearch}) file in given directory ({directoryPath}).");
		}

		context.SkyboxSource.SetAsFilePath(skyboxFile, context.HeapPool);
		context.IblSource.SetAsFilePath(iblFile, context.HeapPool);
		return ReadKtxSourcesAndCreateBackdropTexture(context);
	}

	static BackdropTexture ReadKtxSourcesAndCreateBackdropTexture(BackdropLoadContext context) {
		try {
			context.SkyboxFileData = context.SkyboxSource.TakeOrExtractToHeapPoolBuffer(context.HeapPool, "KTX file");
			context.IblFileData = context.IblSource.TakeOrExtractToHeapPoolBuffer(context.HeapPool, "KTX file");
		}
		catch (Exception e) {
			context.SkyboxSource.RethrowWrappedExceptionIfSetAsMissingFilePath(e);
			context.IblSource.RethrowWrappedExceptionIfSetAsMissingFilePath(e);
			throw new InvalidOperationException("Error occured when reading and/or loading skybox or IBL file.", e);
		}

		return context.GenerateResourceOnPrimaryAndWait(&CompleteBackdropTextureCreation);
	}

	static void GenerateBackdropKtxData(BackdropLoadContext context) {
		if (context.HdrOrExrSource.Type == AssetLoadContextDataSourceType.Unset) {
			throw new InvalidOperationException("No HDR/EXR source set in context (this is a bug in TinyFFR).");
		}

		var sourceDescription = context.HdrOrExrSource.ToString();
		PooledHeapMemory<byte> sourceData;
		try {
			sourceData = context.HdrOrExrSource.TakeOrExtractToHeapPoolBuffer(context.HeapPool, "HDR/EXR file");
		}
		catch (Exception e) {
			context.HdrOrExrSource.RethrowWrappedExceptionIfSetAsMissingFilePath(e);
			throw new InvalidOperationException($"Could not read HDR/EXR source {sourceDescription}.", e);
		}

		using (sourceData) {
			switch (DetectHdrOrExrFormat(sourceData.Span)) {
				case HdrOrExrFormat.RadianceHdr:
					GenerateBackdropKtxDataFromHdr(context, sourceData.Span, sourceDescription);
					break;
				case HdrOrExrFormat.OpenExr:
					GenerateBackdropKtxDataFromExr(context, sourceData.Span, sourceDescription);
					break;
				default:
					throw new InvalidOperationException($"HDR/EXR source {sourceDescription} is neither a Radiance HDR (.hdr) nor an OpenEXR (.exr) image.");
			}
		}
	}

	static void GenerateBackdropKtxDataFromHdr(BackdropLoadContext context, ReadOnlySpan<byte> hdrData, string sourceDescription) {
		PooledHeapMemory<byte> rgbe;
		int width;
		int height;
		try {
			rgbe = BackdropAspectRatioConformer.DecodeRgbe(context.HeapPool, hdrData, out width, out height);
		}
		catch (Exception e) {
			throw new InvalidOperationException($"Could not decode HDR source {sourceDescription}.", e);
		}

		using (rgbe) {
			var source = new BackdropAspectRatioConformer.RgbeRowSource(rgbe.Span, width, height);
			if (!TryConformBackdropSource(context, source, sourceDescription, out var texels, out var texelsWidth, out var texelsHeight)) {
				texels = BackdropAspectRatioConformer.ReadAllRows(source);
				texelsWidth = width;
				texelsHeight = height;
			}
			GenerateBackdropKtxDataFromTexels(context, texels, texelsWidth, texelsHeight);
		}
	}

	static void GenerateBackdropKtxDataFromExr(BackdropLoadContext context, ReadOnlySpan<byte> exrData, string sourceDescription) {
		const int ExrFloatsPerTexel = 4;
		float* texels;
		int width;
		int height;
		fixed (byte* exrDataPtr = exrData) {
			DecodeExr(exrDataPtr, exrData.Length, out texels, out width, out height).ThrowIfFailure();
		}

		NativeHeapMemory<float> conformedTexels;
		int conformedWidth;
		int conformedHeight;
		try {
			var numFloats = (long) width * height * ExrFloatsPerTexel;
			if (numFloats > Int32.MaxValue) throw new InvalidOperationException($"EXR source {sourceDescription} ({width}x{height}) is too large to load.");
			var source = new BackdropAspectRatioConformer.LinearRowSource(new ReadOnlySpan<float>(texels, (int) numFloats), width, height, ExrFloatsPerTexel);
			if (!TryConformBackdropSource(context, source, sourceDescription, out conformedTexels, out conformedWidth, out conformedHeight)) {
				GenerateBackdropKtxDataFromTexels(context, texels, width, height, ExrFloatsPerTexel);
				return;
			}
		}
		finally {
			_ = FreeDecodedExr(texels);
		}

		GenerateBackdropKtxDataFromTexels(context, conformedTexels, conformedWidth, conformedHeight);
	}

	static bool TryConformBackdropSource<TSource>(BackdropLoadContext context, TSource source, string sourceDescription, out NativeHeapMemory<float> conformedTexels, out int conformedWidth, out int conformedHeight) where TSource : BackdropAspectRatioConformer.IRowSource, allows ref struct {
		if (BackdropAspectRatioConformer.IsSupportedBackdropShape(source.Width, source.Height)) {
			conformedTexels = default;
			conformedWidth = 0;
			conformedHeight = 0;
			return false;
		}

		if (context.AspectRatioCorrection == BackdropAspectRatioCorrection.Throw) {
			throw new InvalidOperationException($"Image {sourceDescription} has an unsupported aspect ratio ({source.Width}x{source.Height}). Backdrop textures must be " +
												$"2:1 equirectangular images, or 4:3/3:4 cross cubemaps whose longer side is a power of two. Pass a " +
												$"{nameof(BackdropAspectRatioCorrection)} value other than {nameof(BackdropAspectRatioCorrection.Throw)} to have " +
												$"the image converted automatically.");
		}

		try {
			conformedTexels = BackdropAspectRatioConformer.Conform(context.HeapPool, source, context.AspectRatioCorrection, out conformedWidth, out conformedHeight);
			return true;
		}
		catch (Exception e) {
			throw new InvalidOperationException($"Could not convert image {sourceDescription} to a 2:1 aspect ratio " +
												$"({nameof(BackdropAspectRatioCorrection)}.{context.AspectRatioCorrection}).", e);
		}
	}

	static void GenerateBackdropKtxDataFromTexels(BackdropLoadContext context, NativeHeapMemory<float> texels, int width, int height) {
		using (texels) {
			fixed (float* texelsPtr = texels.Span) {
				GenerateBackdropKtxDataFromTexels(context, texelsPtr, width, height, BackdropAspectRatioConformer.FloatsPerLinearTexel);
			}
		}
	}

	static void GenerateBackdropKtxDataFromTexels(BackdropLoadContext context, float* texels, int width, int height, int floatsPerTexel) {
		var outputSize = context.Resolution switch {
			Quality.VeryLow => 64,
			Quality.Low => 256,
			Quality.High => 2048,
			Quality.VeryHigh => 4096,
			_ => 512
		};

		GenerateBackdropKtx(texels, width, height, floatsPerTexel, outputSize, out var skyboxKtx, out var skyboxKtxLength, out var iblKtx, out var iblKtxLength).ThrowIfFailure();
		try {
			context.SkyboxFileData = context.HeapPool.BorrowAndCopy(new ReadOnlySpan<byte>(skyboxKtx, skyboxKtxLength));
			context.IblFileData = context.HeapPool.BorrowAndCopy(new ReadOnlySpan<byte>(iblKtx, iblKtxLength));
		}
		finally {
			_ = FreeGeneratedBackdropKtx(skyboxKtx);
			_ = FreeGeneratedBackdropKtx(iblKtx);
		}
	}

	static void WriteGeneratedKtxFiles(BackdropLoadContext context, string destinationDirectoryPath) {
		if (context.SkyboxFileData is not { } skyboxFileData || context.IblFileData is not { } iblFileData) {
			throw new InvalidOperationException("Skybox and/or IBL file data was null (this is a bug in TinyFFR).");
		}

		try {
			Directory.CreateDirectory(destinationDirectoryPath);
			var fileNamePrefix = Path.GetFileNameWithoutExtension(Path.TrimEndingDirectorySeparator(Path.GetFullPath(destinationDirectoryPath)));
			WriteAllBytes(Path.Combine(destinationDirectoryPath, fileNamePrefix + HdrPreprocessedSkyboxFileSuffix), skyboxFileData.Span);
			WriteAllBytes(Path.Combine(destinationDirectoryPath, fileNamePrefix + HdrPreprocessedIblFileSuffix), iblFileData.Span);
		}
		catch (Exception e) {
			throw new InvalidOperationException($"Could not write preprocessed backdrop texture files to directory '{destinationDirectoryPath}'.", e);
		}

		static void WriteAllBytes(string filePath, ReadOnlySpan<byte> data) {
			using var fileHandle = File.OpenHandle(filePath, FileMode.Create, FileAccess.Write);
			RandomAccess.Write(fileHandle, data, 0L);
		}
	}

	static BackdropTexture CompleteBackdropTextureCreation(BackdropLoadContext context) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		if (context.SkyboxFileData is not { } skyboxFileData || context.IblFileData is not { } iblFileData) {
			throw new InvalidOperationException("Skybox and/or IBL file data was null (this is a bug in TinyFFR).");
		}

		var measuredLux = BackdropIntensityUtils.MeasureLuxAtUnitIntensity(iblFileData.Span);
		var skyboxPin = skyboxFileData.FixData();
		try {
			LoadSkyboxFileInToMemory(
				(byte*) skyboxPin.AddrOfPinnedObject(),
				skyboxFileData.Span.Length,
				out var skyboxTextureHandle
			).ThrowIfFailure();

			try {
				var iblPin = iblFileData.FixData();
				try {
					LoadIblFileInToMemory(
						(byte*) iblPin.AddrOfPinnedObject(),
						iblFileData.Span.Length,
						out var iblTextureHandle
					).ThrowIfFailure();

					var result = context.Self.StoreLoadedBackdropTexture(skyboxTextureHandle, iblTextureHandle, measuredLux, context.Name);
					context.Self.RegisterInBakery(result, skyboxFileData.Span, iblFileData.Span, context.Name);
					return result;
				}
				finally {
					iblPin.Free();
				}
			}
			catch {
				UnloadSkyboxFileFromMemory(skyboxTextureHandle);
				throw;
			}
		}
		finally {
			skyboxPin.Free();
		}
	}

	BackdropTexture StoreLoadedBackdropTexture(UIntPtr skyboxTextureHandle, UIntPtr iblTextureHandle, float measuredLux, ReadOnlySpan<char> name) {
		++_prevBackdropTextureHandle;
		var handle = (ResourceHandle<BackdropTexture>) _prevBackdropTextureHandle;
		_globals.StoreResourceNameOrDefaultIfEmpty(handle.Ident, name, DefaultBackdropTextureName);
		_loadedBackdropTextures.Add(_prevBackdropTextureHandle, new(skyboxTextureHandle, iblTextureHandle, measuredLux));
		return HandleToInstance(handle);
	}
	#endregion

	public UIntPtr GetSkyboxTextureHandle(ResourceHandle<BackdropTexture> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _loadedBackdropTextures[handle].SkyboxTextureHandle;
	}
	public UIntPtr GetIndirectLightingTextureHandle(ResourceHandle<BackdropTexture> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _loadedBackdropTextures[handle].IblTextureHandle;
	}
	public float GetMeasuredLux(ResourceHandle<BackdropTexture> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _loadedBackdropTextures[handle].MeasuredLux;
	}

	public string GetNameAsNewStringObject(ResourceHandle<BackdropTexture> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return new String(_globals.GetResourceName(handle.Ident, DefaultBackdropTextureName));
	}
	public int GetNameLength(ResourceHandle<BackdropTexture> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _globals.GetResourceName(handle.Ident, DefaultBackdropTextureName).Length;
	}
	public void CopyName(ResourceHandle<BackdropTexture> handle, Span<char> destinationBuffer) {
		ThrowIfThisOrHandleIsDisposed(handle);
		_globals.CopyResourceName(handle.Ident, DefaultBackdropTextureName, destinationBuffer);
	}

	#region Resource Directory
	unsafe IndirectEnumerable<object, BackdropTexture> IResourceDirectory<BackdropTexture>.AllActiveInstances {
		get {
			static LocalAssetLoader CastSelf(object self) => self as LocalAssetLoader ?? throw new InvalidOperationException($"Enumeration invoked on {self?.GetType().Name}.");
			static int GetCount(object self) => CastSelf(self)._loadedBackdropTextures.Count;
			static int GetVersion(object self) => CastSelf(self)._loadedBackdropTextures.Version;
			static BackdropTexture GetItem(object self, int index) => CastSelf(self).HandleToInstance(CastSelf(self)._loadedBackdropTextures.GetPairAtIndex(index).Key);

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
	public bool ResourceNameMatchIsMatching(BackdropTexture resource, ReadOnlySpan<char> name, bool allowPartialMatch, StringComparison comparisonType) {
		var handle = resource.GetHandleWithoutDisposeCheck();
		ThrowIfThisOrHandleIsDisposed(handle);
		return allowPartialMatch
			? _globals.GetResourceName(handle.Ident, DefaultBackdropTextureName).Contains(name, comparisonType)
			: _globals.GetResourceName(handle.Ident, DefaultBackdropTextureName).Equals(name, comparisonType);
	}
	#endregion
	
	#region Baking
	
	
	void RegisterInBakery(BackdropTexture resource, ReadOnlySpan<byte> skyboxData, ReadOnlySpan<byte> iblData, ReadOnlySpan<char> name) {
		var bakery = _globals.Bakery;
		if (!bakery.Enabled) return;
		
		bakery.StartResourceBake(resource);
		bakery.AddResourceBakeValue(resource, LocalAssetBakery.ResourceNameSectionName, name);
		bakery.AddResourceBakeValue(resource, BackdropTextureBakingSchema.SkyboxData, skyboxData);
		bakery.AddResourceBakeValue(resource, BackdropTextureBakingSchema.IblData, iblData);
		bakery.CompleteResourceBake(resource);
	}

	public BackdropTexture LoadBakedBackdropTexture(ReadOnlySpan<char> bakedAssetFilePath, ReadOnlySpan<char> name = default) {
		return _globals.Bakery.Load<BackdropTexture, BackdropTexture, LocalAssetLoader>(this, bakedAssetFilePath, name, &LoadBakedBackdropTextureCore);
	}
	public BackdropTexture LoadBakedBackdropTexture(ReadOnlySpan<byte> bakedAssetData, ReadOnlySpan<char> name = default) {
		return _globals.Bakery.Load<BackdropTexture, BackdropTexture, LocalAssetLoader>(this, bakedAssetData, name, &LoadBakedBackdropTextureCore);
	}
	
	public TinyFfrAsyncOperation<BackdropTexture> LoadBakedBackdropTextureAsync(ReadOnlySpan<char> bakedAssetFilePath, ReadOnlySpan<char> name = default) {
		return _globals.Bakery.LoadAsync<BackdropTexture, BackdropTexture, LocalAssetLoader>(this, bakedAssetFilePath, name, &LoadBakedBackdropTextureCore);
	}
	public TinyFfrAsyncOperation<BackdropTexture> LoadBakedBackdropTextureAsync(ReadOnlySpan<byte> bakedAssetData, ReadOnlySpan<char> name = default) {
		return _globals.Bakery.LoadAsync<BackdropTexture, BackdropTexture, LocalAssetLoader>(this, bakedAssetData, name, &LoadBakedBackdropTextureCore);
	}
	
	static BackdropTexture LoadBakedBackdropTextureCore(LocalAssetBakery.AssetLoadContext ctx) {
		static BackdropTexture Finalize(LocalAssetBakery.AssetLoadContext ctx) {
			return CreateBackdropTextureFromBakedAsset(ctx.Invoker<LocalAssetLoader>(), ctx.AssetData, ctx.StoredOrOverridingName);
		}
		
		return ctx.GenerateResourceOnPrimaryAndWait(&Finalize);
	}

	static BackdropTexture CreateBackdropTextureFromBakedAsset(LocalAssetLoader self, LoadedBakedAsset assetData, ReadOnlySpan<char> name) {
		var skyboxData = assetData.ExtractSpan<byte>(BackdropTextureBakingSchema.SkyboxData);
		var iblData = assetData.ExtractSpan<byte>(BackdropTextureBakingSchema.IblData);
		var measuredLux = BackdropIntensityUtils.MeasureLuxAtUnitIntensity(iblData);
		fixed (byte* skyboxPin = skyboxData) {
			fixed (byte* iblPin = iblData) {
				LoadSkyboxFileInToMemory(
					skyboxPin,
					skyboxData.Length,
					out var skyboxTextureHandle
				).ThrowIfFailure();

				try {
					LoadIblFileInToMemory(
						iblPin,
						iblData.Length,
						out var iblTextureHandle
					).ThrowIfFailure();

					return self.StoreLoadedBackdropTexture(skyboxTextureHandle, iblTextureHandle, measuredLux, name);
				}
				catch {
					UnloadSkyboxFileFromMemory(skyboxTextureHandle);
					throw;
				}
			}
		}
	}
	#endregion

	#region Native Methods
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "load_skybox_file_in_to_memory")]
	static extern InteropResult LoadSkyboxFileInToMemory(
		byte* dataPtr,
		int dataLen,
		out UIntPtr outTextureHandle
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "unload_skybox_file_from_memory")]
	static extern InteropResult UnloadSkyboxFileFromMemory(
		UIntPtr textureHandle
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "load_ibl_file_in_to_memory")]
	static extern InteropResult LoadIblFileInToMemory(
		byte* dataPtr,
		int dataLen,
		out UIntPtr outTextureHandle
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "unload_ibl_file_from_memory")]
	static extern InteropResult UnloadIblFileFromMemory(
		UIntPtr textureHandle
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "decode_exr")]
	static extern InteropResult DecodeExr(
		byte* data,
		int dataLength,
		out float* outRgbaTexels,
		out int outWidth,
		out int outHeight
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "free_decoded_exr")]
	static extern InteropResult FreeDecodedExr(
		float* rgbaTexels
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "generate_backdrop_ktx")]
	static extern InteropResult GenerateBackdropKtx(
		float* texels,
		int width,
		int height,
		int floatsPerTexel,
		int outputSize,
		out byte* outSkyboxKtx,
		out int outSkyboxKtxLength,
		out byte* outIblKtx,
		out int outIblKtxLength
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "free_generated_backdrop_ktx")]
	static extern InteropResult FreeGeneratedBackdropKtx(
		byte* ktxData
	);
	#endregion
	
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	BackdropTexture HandleToInstance(ResourceHandle<BackdropTexture> h) => new(h, _backdropTextureImplProvider);
	
	#region Disposal
	public bool IsDisposed(ResourceHandle<BackdropTexture> handle) => _isDisposed || !_loadedBackdropTextures.ContainsKey(handle);
	
	public void Dispose(ResourceHandle<BackdropTexture> handle) => Dispose(handle, removeFromCollection: true);
	void Dispose(ResourceHandle<BackdropTexture> handle, bool removeFromCollection) {
		if (IsDisposed(handle)) return;
		_globals.DependencyTracker.ThrowForPrematureDisposalIfTargetHasDependents(HandleToInstance(handle));
		_globals.Bakery.DiscardBakeryDataIfPresent(HandleToInstance(handle));
		var data = _loadedBackdropTextures[handle];
		LocalFrameSynchronizationManager.QueueResourceDisposal(_globals.PrimaryThreadStallingSupported, data.IblTextureHandle, &UnloadIblFileFromMemory);
		LocalFrameSynchronizationManager.QueueResourceDisposal(_globals.PrimaryThreadStallingSupported, data.SkyboxTextureHandle, &UnloadSkyboxFileFromMemory);
		_globals.DisposeResourceNameIfExists(handle.Ident);
		if (removeFromCollection) _loadedBackdropTextures.Remove(handle);
	}
	
	void ThrowIfThisOrHandleIsDisposed(ResourceHandle<BackdropTexture> handle) => ObjectDisposedException.ThrowIf(IsDisposed(handle), typeof(BackdropTexture));
	#endregion
}
