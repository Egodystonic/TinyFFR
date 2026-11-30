// Created on 2024-08-19 by Ben Bowen
// (c) Egodystonic / TinyFFR 2024

using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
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
	const string HdrPreprocessorNameWin = "cmgen.exe";
	const string HdrPreprocessorNameLinux = "cmgen";
	const string HdrPreprocessorNameMacos = "cmgen_mac";
	const string HdrPreprocessorResourceNameStart = "Assets.Local.";
	const string HdrPreprocessedSkyboxFileSearch = "*_skybox.ktx";
	const string HdrPreprocessedIblFileSearch = "*_ibl.ktx";
	readonly string _hdrPreprocessorFilePath;
	readonly string _hdrPreprocessorResourceName;
	readonly LocalBackdropTextureImplProvider _backdropTextureImplProvider;
	readonly TimeSpan _maxHdrProcessingTime;
	readonly WorkerJobSyncHelper<LocalAssetLoader, BackdropLoadContext, BackdropTextureCreationConfig> _backdropLoadWorkerSyncHelper;
	readonly ArrayPoolBackedMap<ResourceHandle<BackdropTexture>, BackdropTextureData> _loadedBackdropTextures = new();
	nuint _prevBackdropTextureHandle = 0;
	bool _hdrPreprocessorHasBeenExtracted = false;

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
		public string? PerCallWorkspaceDirectory { get; set; } = null;

		public override void TearDown() {
			SkyboxFileData?.Dispose();
			SkyboxFileData = null;
			IblFileData?.Dispose();
			IblFileData = null;
			if (PerCallWorkspaceDirectory is { } workspaceDir) {
				try {
					Directory.Delete(workspaceDir, recursive: true);
				}
#pragma warning disable CA1031 // "Don't catch & swallow exceptions" -- A workspace directory we can not delete must not fail the load that already succeeded
				catch (Exception e) {
					Console.WriteLine($"Could not clear out backdrop texture generation workspace directory at {workspaceDir}: {e.GetAllMessages()}");
				}
#pragma warning restore CA1031
				PerCallWorkspaceDirectory = null;
			}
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

	void ExtractHdrPreprocessorIfNecessary() {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		if (_hdrPreprocessorHasBeenExtracted) return;

		try {
			var data = EmbeddedResourceResolver.GetResource(_hdrPreprocessorResourceName);
			File.WriteAllBytes(_hdrPreprocessorFilePath, data.AsSpan);
			if (!OperatingSystem.IsWindows()) {
				var chmodProc = Process.Start("chmod", $"+x \"{_hdrPreprocessorFilePath}\"");
				if (!chmodProc.WaitForExit(_maxHdrProcessingTime) || chmodProc.ExitCode != 0) {
					throw new InvalidOperationException($"Could not set execution permission on extracted HDR preprocessor executable (" +
														$"{(chmodProc.HasExited ? $"0x{chmodProc.ExitCode.ToString("x", CultureInfo.InvariantCulture)}" : "timed out")}).");
				}
			}
		}
		catch (Exception e) {
			throw new InvalidOperationException($"Could not extract HDR preprocessor executable ({_hdrPreprocessorResourceName}) " +
												$"to target directory ({LocalFileSystemUtils.ApplicationDataDirectoryPath}).", e);
		}

		_hdrPreprocessorHasBeenExtracted = true;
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
		ExtractHdrPreprocessorIfNecessary();
		context.HdrOrExrSource.SetAsFilePath(hdrOrExrFilePath, _globals.HeapPool);
		context.Resolution = resolution;
		context.AspectRatioCorrection = aspectRatioCorrection;
		context.SetName(name);
	}
	void SetUpPreprocessOnlyContext(BackdropLoadContext context, ReadOnlySpan<char> hdrOrExrFilePath, ReadOnlySpan<char> destinationDirectoryPath, Quality resolution, BackdropAspectRatioCorrection aspectRatioCorrection) {
		ExtractHdrPreprocessorIfNecessary();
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

	const string HdrWorkspaceSourceFileName = "source.hdr";
	const string ExrWorkspaceSourceFileName = "source.exr";

	static string? GetHdrOrExrWorkspaceSourceFileName(ReadOnlySpan<byte> hdrOrExrData) {
		if (hdrOrExrData.StartsWith("#?"u8)) return HdrWorkspaceSourceFileName;
		if (hdrOrExrData.StartsWith((ReadOnlySpan<byte>) [0x76, 0x2F, 0x31, 0x01])) return ExrWorkspaceSourceFileName;
		return null;
	}

	static void ThrowIfNotHdrOrExrData(ReadOnlySpan<byte> hdrOrExrData, string paramName) {
		ThrowIfAssetDataIsEmpty(hdrOrExrData, paramName);
		if (GetHdrOrExrWorkspaceSourceFileName(hdrOrExrData) == null) {
			throw new ArgumentException("Given data is neither a Radiance HDR (.hdr) nor an OpenEXR (.exr) image.", paramName);
		}
	}

	void SetUpHdrOrExrDataContext(BackdropLoadContext context, ReadOnlySpan<byte> hdrOrExrData, ReadOnlySpan<char> name, Quality resolution, BackdropAspectRatioCorrection aspectRatioCorrection) {
		ExtractHdrPreprocessorIfNecessary();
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

	static string WriteHdrOrExrDataToWorkspaceFile(BackdropLoadContext context, string workspaceDirectory) {
		var data = context.HdrOrExrSource.InMemoryData;
		var sourceFileName = GetHdrOrExrWorkspaceSourceFileName(data) ?? throw new InvalidOperationException("HDR/EXR data in context is neither HDR nor EXR (this is a bug in TinyFFR).");
		var sourceFilePath = Path.Combine(workspaceDirectory, sourceFileName);
		using var destination = new FileStream(sourceFilePath, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 1 << 20);
		destination.Write(data);
		return sourceFilePath;
	}

	static string CreatePerCallWorkspaceDirectory(BackdropLoadContext context) {
		var workspaceDirectory = Path.Combine(ILocalAssetLoader.HdrExrToKtxWorkspaceDirectoryPath, Guid.NewGuid().ToString("N"));
		context.PerCallWorkspaceDirectory = workspaceDirectory;
		Directory.CreateDirectory(workspaceDirectory);
		return workspaceDirectory;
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
		if (context.HdrOrExrSource.HasInMemoryData && context.DestinationDirectoryPath is { } dataDestinationDirectoryPath) {
			var sourceFilePath = WriteHdrOrExrDataToWorkspaceFile(context, CreatePerCallWorkspaceDirectory(context));
			RunHdrPreprocessor(context, sourceFilePath, new String(dataDestinationDirectoryPath.Span));
			return null;
		}
		if (context.HdrOrExrSource.Type != AssetLoadContextDataSourceType.FilePath || context.DestinationDirectoryPath is not { } destinationDirectoryPath) {
			throw new InvalidOperationException("No HDR/EXR file path and/or destination directory path set in context (this is a bug in TinyFFR).");
		}

		RunHdrPreprocessor(context, context.HdrOrExrSource.AsFilePath, new String(destinationDirectoryPath.Span));
		return null;
	}

	static BackdropTexture LoadBackdropTextureCore(BackdropLoadContext context, in BackdropTextureCreationConfig config) {
		if (context.HdrOrExrSource.HasInMemoryData) {
			var dataWorkspaceDirectory = "<uncreated workspace>";
			try {
				dataWorkspaceDirectory = CreatePerCallWorkspaceDirectory(context);
				var sourceFilePath = WriteHdrOrExrDataToWorkspaceFile(context, dataWorkspaceDirectory);
				RunHdrPreprocessor(context, sourceFilePath, dataWorkspaceDirectory);
			}
			catch (Exception e) {
				throw new InvalidOperationException("Can not generate and load HDR data: When attempting to preprocess " +
													$"and generate KTX files in directory '{dataWorkspaceDirectory}', an error was encountered.", e);
			}
			return LoadBackdropTextureFromDirectory(context, dataWorkspaceDirectory);
		}
		if (context.HdrOrExrSource.Type != AssetLoadContextDataSourceType.FilePath) {
			throw new InvalidOperationException("No HDR/EXR file path set in context (this is a bug in TinyFFR).");
		}

		var workspaceDirectory = Path.Combine(ILocalAssetLoader.HdrExrToKtxWorkspaceDirectoryPath, Guid.NewGuid().ToString("N"));
		try {
			context.PerCallWorkspaceDirectory = workspaceDirectory;
			Directory.CreateDirectory(workspaceDirectory);
			RunHdrPreprocessor(context, context.HdrOrExrSource.AsFilePath, workspaceDirectory);
		}
		catch (Exception e) {
			throw new InvalidOperationException("Can not generate and load HDR file: When attempting to preprocess " +
												$"and generate KTX files in directory '{workspaceDirectory}', an error was encountered.", e);
		}

		return LoadBackdropTextureFromDirectory(context, workspaceDirectory);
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

	static void RunHdrPreprocessor(BackdropLoadContext context, ReadOnlySpan<char> hdrOrExrFilePath, string destinationDirectoryPath) {
		var self = context.Self;
		var fileString = new String(hdrOrExrFilePath);

		if (!File.Exists(self._hdrPreprocessorFilePath)) {
			throw new InvalidOperationException($"Can not preprocess HDR textures as the preprocessor executable ({self._hdrPreprocessorResourceName}) " +
												$"is not present at the expected location ({self._hdrPreprocessorFilePath}).");
		}
		if (!File.Exists(fileString)) {
			throw new ArgumentException($"File '{fileString}' does not exist.", nameof(hdrOrExrFilePath));
		}

		string? conformedSourceDirectory = null;
		try {
			var preprocessorInputFilePath = fileString;
			if (RequiresAspectRatioCorrection(context, fileString)) {
				conformedSourceDirectory = Path.Combine(destinationDirectoryPath, Guid.NewGuid().ToString("N"));
				preprocessorInputFilePath = Path.Combine(conformedSourceDirectory, Path.GetFileName(fileString));
				WriteAspectRatioCorrectedHdr(context, fileString, conformedSourceDirectory, preprocessorInputFilePath);
			}

			RunHdrPreprocessorExecutable(context, preprocessorInputFilePath, destinationDirectoryPath);
		}
		finally {
			if (conformedSourceDirectory != null && Directory.Exists(conformedSourceDirectory)) {
				try {
					Directory.Delete(conformedSourceDirectory, recursive: true);
				}
#pragma warning disable CA1031 // "Don't catch & swallow exceptions" -- A leftover intermediate file must not fail a preprocessing operation that already succeeded
				catch (Exception e) {
					Console.WriteLine($"Could not delete intermediate aspect-ratio-corrected HDR directory at {conformedSourceDirectory}: {e.GetAllMessages()}");
				}
#pragma warning restore CA1031
			}
		}
	}

	static bool RequiresAspectRatioCorrection(BackdropLoadContext context, string hdrOrExrFilePath) {
		if (!Path.GetExtension(hdrOrExrFilePath.AsSpan()).Equals(".hdr", StringComparison.OrdinalIgnoreCase)) return false;

		Span<byte> header = stackalloc byte[RadianceHdrConformer.MaxHeaderSizeBytes];
		int headerLength;
		try {
			using var fileHandle = File.OpenHandle(hdrOrExrFilePath);
			headerLength = RandomAccess.Read(fileHandle, header, 0L);
		}
		catch (Exception e) {
			throw new InvalidOperationException($"Could not read header of HDR file '{hdrOrExrFilePath}'.", e);
		}

		if (!RadianceHdrConformer.TryReadHeader(header[..headerLength], out var width, out var height, out _, out _)) return false;
		if (RadianceHdrConformer.IsCmgenCompatible(width, height)) return false;

		if (context.AspectRatioCorrection == BackdropAspectRatioCorrection.Throw) {
			throw new InvalidOperationException($"HDR file '{hdrOrExrFilePath}' has an unsupported aspect ratio ({width}x{height}). Backdrop textures must be " +
												$"2:1 equirectangular images, or 4:3/3:4 cross cubemaps whose longer side is a power of two. Pass a " +
												$"{nameof(BackdropAspectRatioCorrection)} value other than {nameof(BackdropAspectRatioCorrection.Throw)} to have " +
												$"the image converted automatically.");
		}
		return true;
	}

	static void WriteAspectRatioCorrectedHdr(BackdropLoadContext context, string sourceFilePath, string intermediateDirectoryPath, string intermediateFilePath) {
		try {
			Directory.CreateDirectory(intermediateDirectoryPath);
			using var sourceData = LocalFileSystemUtils.ReadFileIntoPooledMemory(context.HeapPool, sourceFilePath, "HDR file");
			using var destination = new FileStream(intermediateFilePath, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 1 << 20);
			RadianceHdrConformer.WriteConformed(context.HeapPool, sourceData.Span, context.AspectRatioCorrection, destination);
		}
		catch (Exception e) {
			throw new InvalidOperationException($"Could not convert HDR file '{sourceFilePath}' to a 2:1 aspect ratio " +
												$"({nameof(BackdropAspectRatioCorrection)}.{context.AspectRatioCorrection}).", e);
		}
	}

	static void RunHdrPreprocessorExecutable(BackdropLoadContext context, string hdrOrExrFilePath, string destinationDirectoryPath) {
		var self = context.Self;
		try {
			var quality = context.Resolution switch {
				Quality.VeryLow => "64",
				Quality.Low => "256",
				Quality.High => "2048",
				Quality.VeryHigh => "4096",
				_ => "512"
			};
			var startInfo = new ProcessStartInfo(self._hdrPreprocessorFilePath, "-q -s " + quality + " -f ktx -x \"" + destinationDirectoryPath + "\" \"" + hdrOrExrFilePath + "\"") {
				UseShellExecute = false,
				RedirectStandardError = true
			};
			var errorOutput = new StringBuilder();
			using var process = new Process { StartInfo = startInfo };
			process.ErrorDataReceived += (_, e) => {
				if (e.Data == null) return;
				lock (errorOutput) errorOutput.AppendLine(e.Data);
			};
			process.Start();
			process.BeginErrorReadLine();

			if (!process.WaitForExit(self._maxHdrProcessingTime)) {
				try {
					process.Kill(entireProcessTree: true);
				}
#pragma warning disable CA1031 // "Don't catch & swallow exceptions" -- In this case we don't care if we couldn't kill the process, we're going to throw an exception anyway
				catch { /* no op */ }
#pragma warning restore CA1031

				throw new InvalidOperationException($"Aborting HDR preprocessing operation after timeout of {self._maxHdrProcessingTime.ToStringMs()}. " +
													$"This value can be altered by setting the {nameof(LocalAssetLoaderConfig.MaxHdrProcessingTime)} configuration " +
													$"value on the {nameof(LocalAssetLoaderConfig)} instance passed in to the factory constructor.");
			}
			process.WaitForExit();

			if (!Directory.Exists(destinationDirectoryPath) || Directory.GetFiles(destinationDirectoryPath, HdrPreprocessedSkyboxFileSearch).Length == 0 || Directory.GetFiles(destinationDirectoryPath, HdrPreprocessedIblFileSearch).Length == 0) {
				string preprocessorOutput;
				lock (errorOutput) preprocessorOutput = errorOutput.ToString().Trim();
				throw new InvalidOperationException(preprocessorOutput.Length > 0
					? $"Error when processing texture. Preprocessor output: {preprocessorOutput}"
					: "Error when processing texture. Check arguments and file formats.");
			}
		}
		catch (Exception e) {
			throw new InvalidOperationException("Can not preprocess HDR textures as there was an issue encountered when running the preprocessor executable.", e);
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
		LocalFrameSynchronizationManager.QueueResourceDisposal(data.IblTextureHandle, &UnloadIblFileFromMemory);
		LocalFrameSynchronizationManager.QueueResourceDisposal(data.SkyboxTextureHandle, &UnloadSkyboxFileFromMemory);
		_globals.DisposeResourceNameIfExists(handle.Ident);
		if (removeFromCollection) _loadedBackdropTextures.Remove(handle);
	}
	
	void ThrowIfThisOrHandleIsDisposed(ResourceHandle<BackdropTexture> handle) => ObjectDisposedException.ThrowIf(IsDisposed(handle), typeof(BackdropTexture));
	#endregion
}
