// Created on 2026-11-29 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Resources.Memory;
using Egodystonic.TinyFFR.Threading;

namespace Egodystonic.TinyFFR.Assets.Local;

unsafe partial class LocalAssetLoader {
	readonly WorkerJobSyncHelper<LocalAssetLoader, CombinedTextureLoadContext, TextureCombinedLoadConfig> _combinedTextureLoadWorkerSyncHelper;

	sealed unsafe class CombinedTextureLoadContext : WorkerJobSyncHelper<LocalAssetLoader, CombinedTextureLoadContext, TextureCombinedLoadConfig>.WorkerJobSyncHelperContext {
		public TextureCreationMetadata CreationMetadata { get; } = new();

		// Primary thread owned
		public AssetLoadContextDataSource SourceA { get; } = new();
		public AssetLoadContextDataSource SourceB { get; } = new();
		public AssetLoadContextDataSource SourceC { get; } = new();
		public AssetLoadContextDataSource SourceD { get; } = new();
		public TextureLoadUnion TextureA => TextureLoadUnion.FromSource(SourceA);
		public TextureLoadUnion TextureB => TextureLoadUnion.FromSource(SourceB);
		public TextureLoadUnion TextureC => TextureLoadUnion.FromSource(SourceC);
		public TextureLoadUnion TextureD => TextureLoadUnion.FromSource(SourceD);

		public override void TearDown() {
			CreationMetadata.TearDown();
			SourceA.Reset();
			SourceB.Reset();
			SourceC.Reset();
			SourceD.Reset();
			HeapPool = null!;
			Self = null!;
		}
		
		public override void Dispose() { /* no-op */ }
	}

	PooledHeapMemory<TexelRgba32> ReadTextureForCombination(TextureLoadUnion source, TextureReadMetadata metadata, in TextureProcessingConfig processingConfig) {
		processingConfig.ThrowIfInvalid();
		var result = _globals.HeapPool.ThreadSafeWrapper.Borrow<TexelRgba32>(metadata.Dimensions.Area);
		ReadTextureCore(source, in processingConfig, result.Span);
		return result;
	}
	
	void CombineTextures<TTexel>(
		TextureLoadUnion aSource, in TextureProcessingConfig aProcessingConfig, TextureReadMetadata aMetadata,
		TextureLoadUnion bSource, in TextureProcessingConfig bProcessingConfig, TextureReadMetadata bMetadata,
		TextureCombinationConfig combinationConfig, Span<TTexel> destinationBuffer
	) where TTexel : unmanaged, IConversionSupplyingTexel<TTexel, TexelRgba32> {
		using var aPool = ReadTextureForCombination(aSource, aMetadata, in aProcessingConfig);
		using var bPool = ReadTextureForCombination(bSource, bMetadata, in bProcessingConfig);
		var destDimensions = TextureUtils.GetCombinedTextureDimensions(aMetadata.Dimensions, bMetadata.Dimensions);
		if (destinationBuffer.Length < destDimensions.Area) {
			throw new ArgumentException(
				$"Destination buffer length needs to be at least {destDimensions.Area} " +
				$"(output combined texture would have dimensions {destDimensions}). " +
				$"Calculate the dimensions of the output texture first using {nameof(ReadCombinedTextureMetadata)}.",
				nameof(destinationBuffer)
			);
		}

		var aBuffer = aPool.Span;
		var bBuffer = bPool.Span;

		if (typeof(TTexel) == typeof(TexelRgba32)) {
			var rgbaBuffer = MemoryMarshal.Cast<TTexel, TexelRgba32>(destinationBuffer);
			TextureUtils.CombineTextures(aBuffer, aMetadata.Dimensions, bBuffer, bMetadata.Dimensions, combinationConfig, rgbaBuffer);
		}
		else {
			using var destPool = _globals.HeapPool.ThreadSafeWrapper.Borrow<TexelRgba32>(destDimensions.Area);
			TextureUtils.CombineTextures(aBuffer, aMetadata.Dimensions, bBuffer, bMetadata.Dimensions, combinationConfig, destPool.Span);
			for (var i = 0; i < destDimensions.Area; ++i) destinationBuffer[i] = TTexel.ConvertFrom(destPool.Span[i]);
		}
	}
	void CombineTextures<TTexel>(
		TextureLoadUnion aSource, in TextureProcessingConfig aProcessingConfig, TextureReadMetadata aMetadata,
		TextureLoadUnion bSource, in TextureProcessingConfig bProcessingConfig, TextureReadMetadata bMetadata,
		TextureLoadUnion cSource, in TextureProcessingConfig cProcessingConfig, TextureReadMetadata cMetadata,
		TextureCombinationConfig combinationConfig, Span<TTexel> destinationBuffer
	) where TTexel : unmanaged, IConversionSupplyingTexel<TTexel, TexelRgba32> {
		using var aPool = ReadTextureForCombination(aSource, aMetadata, in aProcessingConfig);
		using var bPool = ReadTextureForCombination(bSource, bMetadata, in bProcessingConfig);
		using var cPool = ReadTextureForCombination(cSource, cMetadata, in cProcessingConfig);
		var destDimensions = TextureUtils.GetCombinedTextureDimensions(aMetadata.Dimensions, bMetadata.Dimensions, cMetadata.Dimensions);
		if (destinationBuffer.Length < destDimensions.Area) {
			throw new ArgumentException(
				$"Destination buffer length needs to be at least {destDimensions.Area} " +
				$"(output combined texture would have dimensions {destDimensions}). " +
				$"Calculate the dimensions of the output texture first using {nameof(ReadCombinedTextureMetadata)}.",
				nameof(destinationBuffer)
			);
		}

		var aBuffer = aPool.Span;
		var bBuffer = bPool.Span;
		var cBuffer = cPool.Span;

		if (typeof(TTexel) == typeof(TexelRgba32)) {
			var rgbaBuffer = MemoryMarshal.Cast<TTexel, TexelRgba32>(destinationBuffer);
			TextureUtils.CombineTextures(aBuffer, aMetadata.Dimensions, bBuffer, bMetadata.Dimensions, cBuffer, cMetadata.Dimensions, combinationConfig, rgbaBuffer);
		}
		else {
			using var destPool = _globals.HeapPool.ThreadSafeWrapper.Borrow<TexelRgba32>(destDimensions.Area);
			TextureUtils.CombineTextures(aBuffer, aMetadata.Dimensions, bBuffer, bMetadata.Dimensions, cBuffer, cMetadata.Dimensions, combinationConfig, destPool.Span);
			for (var i = 0; i < destDimensions.Area; ++i) destinationBuffer[i] = TTexel.ConvertFrom(destPool.Span[i]);
		}
	}
	void CombineTextures<TTexel>(
		TextureLoadUnion aSource, in TextureProcessingConfig aProcessingConfig, TextureReadMetadata aMetadata,
		TextureLoadUnion bSource, in TextureProcessingConfig bProcessingConfig, TextureReadMetadata bMetadata,
		TextureLoadUnion cSource, in TextureProcessingConfig cProcessingConfig, TextureReadMetadata cMetadata,
		TextureLoadUnion dSource, in TextureProcessingConfig dProcessingConfig, TextureReadMetadata dMetadata,
		TextureCombinationConfig combinationConfig, Span<TTexel> destinationBuffer
	) where TTexel : unmanaged, IConversionSupplyingTexel<TTexel, TexelRgba32> {
		using var aPool = ReadTextureForCombination(aSource, aMetadata, in aProcessingConfig);
		using var bPool = ReadTextureForCombination(bSource, bMetadata, in bProcessingConfig);
		using var cPool = ReadTextureForCombination(cSource, cMetadata, in cProcessingConfig);
		using var dPool = ReadTextureForCombination(dSource, dMetadata, in dProcessingConfig);
		var destDimensions = TextureUtils.GetCombinedTextureDimensions(aMetadata.Dimensions, bMetadata.Dimensions, cMetadata.Dimensions, dMetadata.Dimensions);
		if (destinationBuffer.Length < destDimensions.Area) {
			throw new ArgumentException(
				$"Destination buffer length needs to be at least {destDimensions.Area} " +
				$"(output combined texture would have dimensions {destDimensions}). " +
				$"Calculate the dimensions of the output texture first using {nameof(ReadCombinedTextureMetadata)}.",
				nameof(destinationBuffer)
			);
		}

		var aBuffer = aPool.Span;
		var bBuffer = bPool.Span;
		var cBuffer = cPool.Span;
		var dBuffer = dPool.Span;

		if (typeof(TTexel) == typeof(TexelRgba32)) {
			var rgbaBuffer = MemoryMarshal.Cast<TTexel, TexelRgba32>(destinationBuffer);
			TextureUtils.CombineTextures(aBuffer, aMetadata.Dimensions, bBuffer, bMetadata.Dimensions, cBuffer, cMetadata.Dimensions, dBuffer, dMetadata.Dimensions, combinationConfig, rgbaBuffer);
		}
		else {
			using var destPool = _globals.HeapPool.ThreadSafeWrapper.Borrow<TexelRgba32>(destDimensions.Area);
			TextureUtils.CombineTextures(aBuffer, aMetadata.Dimensions, bBuffer, bMetadata.Dimensions, cBuffer, cMetadata.Dimensions, dBuffer, dMetadata.Dimensions, combinationConfig, destPool.Span);
			for (var i = 0; i < destDimensions.Area; ++i) destinationBuffer[i] = TTexel.ConvertFrom(destPool.Span[i]);
		}
	}

	void SetUpCombinedTextureLoadContext(CombinedTextureLoadContext context, ReadOnlySpan<char> aFilePath, ReadOnlySpan<char> bFilePath, ReadOnlySpan<char> cFilePath, ReadOnlySpan<char> dFilePath, int sourceCount, ReadOnlySpan<char> name) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		context.SetName(name);
		context.SourceA.SetAsFilePath(aFilePath, _globals.HeapPool);
		context.SourceB.SetAsFilePath(bFilePath, _globals.HeapPool);
		if (sourceCount > 2) context.SourceC.SetAsFilePath(cFilePath, _globals.HeapPool);
		if (sourceCount > 3) context.SourceD.SetAsFilePath(dFilePath, _globals.HeapPool);
	}

	Texture DispatchSynchronousCombinedLoad(ReadOnlySpan<char> aFilePath, in TextureProcessingConfig aProcessingConfig, ReadOnlySpan<char> bFilePath, in TextureProcessingConfig bProcessingConfig, ReadOnlySpan<char> cFilePath, in TextureProcessingConfig cProcessingConfig, ReadOnlySpan<char> dFilePath, in TextureProcessingConfig dProcessingConfig, int sourceCount, TextureCombinationConfig combinationConfig, in TextureCreationConfig finalOutputConfig) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		finalOutputConfig.ThrowIfInvalid();
		combinationConfig.ThrowIfInvalid(sourceCount);

		var contextWrapper = _combinedTextureLoadWorkerSyncHelper.CreateContextWrapper();
		SetUpCombinedTextureLoadContext(contextWrapper.Context, aFilePath, bFilePath, cFilePath, dFilePath, sourceCount, finalOutputConfig.Name);

		return contextWrapper.DispatchResourceReturningSynchronousOperation(
			&LoadCombinedTextureCore,
			new TextureCombinedLoadConfig {
				CreationConfig = finalOutputConfig,
				CombinationConfig = combinationConfig,
				ProcessingConfigA = aProcessingConfig,
				ProcessingConfigB = bProcessingConfig,
				ProcessingConfigC = cProcessingConfig,
				ProcessingConfigD = dProcessingConfig,
				SourceCount = sourceCount
			}
		);
	}

	TinyFfrAsyncOperation<Texture> DispatchAsynchronousCombinedLoad(ReadOnlySpan<char> aFilePath, in TextureProcessingConfig aProcessingConfig, ReadOnlySpan<char> bFilePath, in TextureProcessingConfig bProcessingConfig, ReadOnlySpan<char> cFilePath, in TextureProcessingConfig cProcessingConfig, ReadOnlySpan<char> dFilePath, in TextureProcessingConfig dProcessingConfig, int sourceCount, TextureCombinationConfig combinationConfig, in TextureCreationConfig finalOutputConfig) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		finalOutputConfig.ThrowIfInvalid();
		combinationConfig.ThrowIfInvalid(sourceCount);

		var contextWrapper = _combinedTextureLoadWorkerSyncHelper.CreateContextWrapper();
		SetUpCombinedTextureLoadContext(contextWrapper.Context, aFilePath, bFilePath, cFilePath, dFilePath, sourceCount, finalOutputConfig.Name);

		return contextWrapper.DispatchResourceReturningAsynchronousOperation(
			&LoadCombinedTextureCore,
			new TextureCombinedLoadConfig {
				CreationConfig = finalOutputConfig,
				CombinationConfig = combinationConfig,
				ProcessingConfigA = aProcessingConfig,
				ProcessingConfigB = bProcessingConfig,
				ProcessingConfigC = cProcessingConfig,
				ProcessingConfigD = dProcessingConfig,
				SourceCount = sourceCount
			}
		);
	}

	static void ThrowIfCombinedTextureDataIsEmpty(ReadOnlySpan<byte> aData, ReadOnlySpan<byte> bData, ReadOnlySpan<byte> cData, ReadOnlySpan<byte> dData, int sourceCount) {
		ThrowIfAssetDataIsEmpty(aData, nameof(aData));
		ThrowIfAssetDataIsEmpty(bData, nameof(bData));
		if (sourceCount > 2) ThrowIfAssetDataIsEmpty(cData, nameof(cData));
		if (sourceCount > 3) ThrowIfAssetDataIsEmpty(dData, nameof(dData));
	}

	static TextureCombinedLoadConfig CreateCombinedLoadConfig(in TextureProcessingConfig aProcessingConfig, in TextureProcessingConfig bProcessingConfig, in TextureProcessingConfig cProcessingConfig, in TextureProcessingConfig dProcessingConfig, int sourceCount, TextureCombinationConfig combinationConfig, in TextureCreationConfig finalOutputConfig) {
		return new TextureCombinedLoadConfig {
			CreationConfig = finalOutputConfig,
			CombinationConfig = combinationConfig,
			ProcessingConfigA = aProcessingConfig,
			ProcessingConfigB = bProcessingConfig,
			ProcessingConfigC = cProcessingConfig,
			ProcessingConfigD = dProcessingConfig,
			SourceCount = sourceCount
		};
	}

	Texture DispatchSynchronousCombinedDataLoad(ReadOnlySpan<byte> aData, in TextureProcessingConfig aProcessingConfig, ReadOnlySpan<byte> bData, in TextureProcessingConfig bProcessingConfig, ReadOnlySpan<byte> cData, in TextureProcessingConfig cProcessingConfig, ReadOnlySpan<byte> dData, in TextureProcessingConfig dProcessingConfig, int sourceCount, TextureCombinationConfig combinationConfig, in TextureCreationConfig finalOutputConfig) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		finalOutputConfig.ThrowIfInvalid();
		combinationConfig.ThrowIfInvalid(sourceCount);
		ThrowIfCombinedTextureDataIsEmpty(aData, bData, cData, dData, sourceCount);

		var contextWrapper = _combinedTextureLoadWorkerSyncHelper.CreateContextWrapper();
		var context = contextWrapper.Context;
		fixed (byte* aPtr = aData, bPtr = bData, cPtr = cData, dPtr = dData) {
			context.SetName(finalOutputConfig.Name);
			context.SourceA.SetAsBorrowedReference(aPtr, aData.Length, default, _globals.HeapPool);
			context.SourceB.SetAsBorrowedReference(bPtr, bData.Length, default, _globals.HeapPool);
			if (sourceCount > 2) context.SourceC.SetAsBorrowedReference(cPtr, cData.Length, default, _globals.HeapPool);
			if (sourceCount > 3) context.SourceD.SetAsBorrowedReference(dPtr, dData.Length, default, _globals.HeapPool);
			return contextWrapper.DispatchResourceReturningSynchronousOperation(
				&LoadCombinedTextureCore,
				CreateCombinedLoadConfig(in aProcessingConfig, in bProcessingConfig, in cProcessingConfig, in dProcessingConfig, sourceCount, combinationConfig, in finalOutputConfig)
			);
		}
	}

	TinyFfrAsyncOperation<Texture> DispatchAsynchronousCombinedDataLoad(ReadOnlySpan<byte> aData, in TextureProcessingConfig aProcessingConfig, ReadOnlySpan<byte> bData, in TextureProcessingConfig bProcessingConfig, ReadOnlySpan<byte> cData, in TextureProcessingConfig cProcessingConfig, ReadOnlySpan<byte> dData, in TextureProcessingConfig dProcessingConfig, int sourceCount, TextureCombinationConfig combinationConfig, in TextureCreationConfig finalOutputConfig) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		finalOutputConfig.ThrowIfInvalid();
		combinationConfig.ThrowIfInvalid(sourceCount);
		ThrowIfCombinedTextureDataIsEmpty(aData, bData, cData, dData, sourceCount);

		var contextWrapper = _combinedTextureLoadWorkerSyncHelper.CreateContextWrapper();
		var context = contextWrapper.Context;
		context.SetName(finalOutputConfig.Name);
		context.SourceA.SetAsOwnedBinarySpan(aData, default, _globals.HeapPool);
		context.SourceB.SetAsOwnedBinarySpan(bData, default, _globals.HeapPool);
		if (sourceCount > 2) context.SourceC.SetAsOwnedBinarySpan(cData, default, _globals.HeapPool);
		if (sourceCount > 3) context.SourceD.SetAsOwnedBinarySpan(dData, default, _globals.HeapPool);

		return contextWrapper.DispatchResourceReturningAsynchronousOperation(
			&LoadCombinedTextureCore,
			CreateCombinedLoadConfig(in aProcessingConfig, in bProcessingConfig, in cProcessingConfig, in dProcessingConfig, sourceCount, combinationConfig, in finalOutputConfig)
		);
	}

	public Texture LoadCombinedTextureFromDataAndFile(ReadOnlySpan<byte> aData, in TextureProcessingConfig aProcessingConfig, ReadOnlySpan<char> bFilePath, in TextureProcessingConfig bProcessingConfig, TextureCombinationConfig combinationConfig, in TextureCreationConfig finalOutputConfig) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		finalOutputConfig.ThrowIfInvalid();
		combinationConfig.ThrowIfInvalid(2);
		ThrowIfAssetDataIsEmpty(aData, nameof(aData));

		var contextWrapper = _combinedTextureLoadWorkerSyncHelper.CreateContextWrapper();
		var context = contextWrapper.Context;
		fixed (byte* aPtr = aData) {
			context.SetName(finalOutputConfig.Name);
			context.SourceA.SetAsBorrowedReference(aPtr, aData.Length, default, _globals.HeapPool);
			context.SourceB.SetAsFilePath(bFilePath, _globals.HeapPool);
			return contextWrapper.DispatchResourceReturningSynchronousOperation(
				&LoadCombinedTextureCore,
				CreateCombinedLoadConfig(in aProcessingConfig, in bProcessingConfig, TextureProcessingConfig.None, TextureProcessingConfig.None, 2, combinationConfig, in finalOutputConfig)
			);
		}
	}

	public TinyFfrAsyncOperation<Texture> LoadCombinedTextureFromDataAndFileAsync(ReadOnlySpan<byte> aData, in TextureProcessingConfig aProcessingConfig, ReadOnlySpan<char> bFilePath, in TextureProcessingConfig bProcessingConfig, TextureCombinationConfig combinationConfig, in TextureCreationConfig finalOutputConfig) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		finalOutputConfig.ThrowIfInvalid();
		combinationConfig.ThrowIfInvalid(2);
		ThrowIfAssetDataIsEmpty(aData, nameof(aData));

		var contextWrapper = _combinedTextureLoadWorkerSyncHelper.CreateContextWrapper();
		var context = contextWrapper.Context;
		context.SetName(finalOutputConfig.Name);
		context.SourceA.SetAsOwnedBinarySpan(aData, default, _globals.HeapPool);
		context.SourceB.SetAsFilePath(bFilePath, _globals.HeapPool);

		return contextWrapper.DispatchResourceReturningAsynchronousOperation(
			&LoadCombinedTextureCore,
			CreateCombinedLoadConfig(in aProcessingConfig, in bProcessingConfig, TextureProcessingConfig.None, TextureProcessingConfig.None, 2, combinationConfig, in finalOutputConfig)
		);
	}

	public Texture LoadCombinedTexture(
		ReadOnlySpan<char> aFilePath, in TextureProcessingConfig aProcessingConfig,
		ReadOnlySpan<char> bFilePath, in TextureProcessingConfig bProcessingConfig,
		TextureCombinationConfig combinationConfig, in TextureCreationConfig finalOutputConfig
	) => DispatchSynchronousCombinedLoad(aFilePath, in aProcessingConfig, bFilePath, in bProcessingConfig, default, TextureProcessingConfig.None, default, TextureProcessingConfig.None, 2, combinationConfig, in finalOutputConfig);
	public Texture LoadCombinedTexture(
		ReadOnlySpan<byte> aData, in TextureProcessingConfig aProcessingConfig,
		ReadOnlySpan<byte> bData, in TextureProcessingConfig bProcessingConfig,
		TextureCombinationConfig combinationConfig, in TextureCreationConfig finalOutputConfig
	) => DispatchSynchronousCombinedDataLoad(aData, in aProcessingConfig, bData, in bProcessingConfig, default, TextureProcessingConfig.None, default, TextureProcessingConfig.None, 2, combinationConfig, in finalOutputConfig);

	public Texture LoadCombinedTexture(
		ReadOnlySpan<char> aFilePath, in TextureProcessingConfig aProcessingConfig,
		ReadOnlySpan<char> bFilePath, in TextureProcessingConfig bProcessingConfig,
		ReadOnlySpan<char> cFilePath, in TextureProcessingConfig cProcessingConfig,
		TextureCombinationConfig combinationConfig, in TextureCreationConfig finalOutputConfig
	) => DispatchSynchronousCombinedLoad(aFilePath, in aProcessingConfig, bFilePath, in bProcessingConfig, cFilePath, in cProcessingConfig, default, TextureProcessingConfig.None, 3, combinationConfig, in finalOutputConfig);
	public Texture LoadCombinedTexture(
		ReadOnlySpan<byte> aData, in TextureProcessingConfig aProcessingConfig,
		ReadOnlySpan<byte> bData, in TextureProcessingConfig bProcessingConfig,
		ReadOnlySpan<byte> cData, in TextureProcessingConfig cProcessingConfig,
		TextureCombinationConfig combinationConfig, in TextureCreationConfig finalOutputConfig
	) => DispatchSynchronousCombinedDataLoad(aData, in aProcessingConfig, bData, in bProcessingConfig, cData, in cProcessingConfig, default, TextureProcessingConfig.None, 3, combinationConfig, in finalOutputConfig);

	public Texture LoadCombinedTexture(
		ReadOnlySpan<char> aFilePath, in TextureProcessingConfig aProcessingConfig,
		ReadOnlySpan<char> bFilePath, in TextureProcessingConfig bProcessingConfig,
		ReadOnlySpan<char> cFilePath, in TextureProcessingConfig cProcessingConfig,
		ReadOnlySpan<char> dFilePath, in TextureProcessingConfig dProcessingConfig,
		TextureCombinationConfig combinationConfig, in TextureCreationConfig finalOutputConfig
	) => DispatchSynchronousCombinedLoad(aFilePath, in aProcessingConfig, bFilePath, in bProcessingConfig, cFilePath, in cProcessingConfig, dFilePath, in dProcessingConfig, 4, combinationConfig, in finalOutputConfig);
	public Texture LoadCombinedTexture(
		ReadOnlySpan<byte> aData, in TextureProcessingConfig aProcessingConfig,
		ReadOnlySpan<byte> bData, in TextureProcessingConfig bProcessingConfig,
		ReadOnlySpan<byte> cData, in TextureProcessingConfig cProcessingConfig,
		ReadOnlySpan<byte> dData, in TextureProcessingConfig dProcessingConfig,
		TextureCombinationConfig combinationConfig, in TextureCreationConfig finalOutputConfig
	) => DispatchSynchronousCombinedDataLoad(aData, in aProcessingConfig, bData, in bProcessingConfig, cData, in cProcessingConfig, dData, in dProcessingConfig, 4, combinationConfig, in finalOutputConfig);

	public TinyFfrAsyncOperation<Texture> LoadCombinedTextureAsync(
		ReadOnlySpan<char> aFilePath, in TextureProcessingConfig aProcessingConfig,
		ReadOnlySpan<char> bFilePath, in TextureProcessingConfig bProcessingConfig,
		TextureCombinationConfig combinationConfig, in TextureCreationConfig finalOutputConfig
	) => DispatchAsynchronousCombinedLoad(aFilePath, in aProcessingConfig, bFilePath, in bProcessingConfig, default, TextureProcessingConfig.None, default, TextureProcessingConfig.None, 2, combinationConfig, in finalOutputConfig);
	public TinyFfrAsyncOperation<Texture> LoadCombinedTextureAsync(
		ReadOnlySpan<byte> aData, in TextureProcessingConfig aProcessingConfig,
		ReadOnlySpan<byte> bData, in TextureProcessingConfig bProcessingConfig,
		TextureCombinationConfig combinationConfig, in TextureCreationConfig finalOutputConfig
	) => DispatchAsynchronousCombinedDataLoad(aData, in aProcessingConfig, bData, in bProcessingConfig, default, TextureProcessingConfig.None, default, TextureProcessingConfig.None, 2, combinationConfig, in finalOutputConfig);

	public TinyFfrAsyncOperation<Texture> LoadCombinedTextureAsync(
		ReadOnlySpan<char> aFilePath, in TextureProcessingConfig aProcessingConfig,
		ReadOnlySpan<char> bFilePath, in TextureProcessingConfig bProcessingConfig,
		ReadOnlySpan<char> cFilePath, in TextureProcessingConfig cProcessingConfig,
		TextureCombinationConfig combinationConfig, in TextureCreationConfig finalOutputConfig
	) => DispatchAsynchronousCombinedLoad(aFilePath, in aProcessingConfig, bFilePath, in bProcessingConfig, cFilePath, in cProcessingConfig, default, TextureProcessingConfig.None, 3, combinationConfig, in finalOutputConfig);
	public TinyFfrAsyncOperation<Texture> LoadCombinedTextureAsync(
		ReadOnlySpan<byte> aData, in TextureProcessingConfig aProcessingConfig,
		ReadOnlySpan<byte> bData, in TextureProcessingConfig bProcessingConfig,
		ReadOnlySpan<byte> cData, in TextureProcessingConfig cProcessingConfig,
		TextureCombinationConfig combinationConfig, in TextureCreationConfig finalOutputConfig
	) => DispatchAsynchronousCombinedDataLoad(aData, in aProcessingConfig, bData, in bProcessingConfig, cData, in cProcessingConfig, default, TextureProcessingConfig.None, 3, combinationConfig, in finalOutputConfig);

	public TinyFfrAsyncOperation<Texture> LoadCombinedTextureAsync(
		ReadOnlySpan<char> aFilePath, in TextureProcessingConfig aProcessingConfig,
		ReadOnlySpan<char> bFilePath, in TextureProcessingConfig bProcessingConfig,
		ReadOnlySpan<char> cFilePath, in TextureProcessingConfig cProcessingConfig,
		ReadOnlySpan<char> dFilePath, in TextureProcessingConfig dProcessingConfig,
		TextureCombinationConfig combinationConfig, in TextureCreationConfig finalOutputConfig
	) => DispatchAsynchronousCombinedLoad(aFilePath, in aProcessingConfig, bFilePath, in bProcessingConfig, cFilePath, in cProcessingConfig, dFilePath, in dProcessingConfig, 4, combinationConfig, in finalOutputConfig);
	public TinyFfrAsyncOperation<Texture> LoadCombinedTextureAsync(
		ReadOnlySpan<byte> aData, in TextureProcessingConfig aProcessingConfig,
		ReadOnlySpan<byte> bData, in TextureProcessingConfig bProcessingConfig,
		ReadOnlySpan<byte> cData, in TextureProcessingConfig cProcessingConfig,
		ReadOnlySpan<byte> dData, in TextureProcessingConfig dProcessingConfig,
		TextureCombinationConfig combinationConfig, in TextureCreationConfig finalOutputConfig
	) => DispatchAsynchronousCombinedDataLoad(aData, in aProcessingConfig, bData, in bProcessingConfig, cData, in cProcessingConfig, dData, in dProcessingConfig, 4, combinationConfig, in finalOutputConfig);

	static Texture LoadCombinedTextureCore(CombinedTextureLoadContext context, in TextureCombinedLoadConfig config) {
		var self = context.Self;
		var creationConfig = config.CreationConfig;
		var combinationConfig = config.CombinationConfig;
		var sourceCount = config.SourceCount;
		var data = context.CreationMetadata;

		ApplyCreationConfigToMetadata(data, in creationConfig);

		var aMetadata = self.ReadTextureMetadataCore(context.TextureA);
		var bMetadata = self.ReadTextureMetadataCore(context.TextureB);
		var cMetadata = sourceCount > 2 ? self.ReadTextureMetadataCore(context.TextureC) : default;
		var dMetadata = sourceCount > 3 ? self.ReadTextureMetadataCore(context.TextureD) : default;

		var destDimensions = sourceCount switch {
			2 => TextureUtils.GetCombinedTextureDimensions(aMetadata.Dimensions, bMetadata.Dimensions),
			3 => TextureUtils.GetCombinedTextureDimensions(aMetadata.Dimensions, bMetadata.Dimensions, cMetadata.Dimensions),
			_ => TextureUtils.GetCombinedTextureDimensions(aMetadata.Dimensions, bMetadata.Dimensions, cMetadata.Dimensions, dMetadata.Dimensions)
		};

		data.Dimensions = destDimensions;
		data.IsRgba = combinationConfig.OutputTextureWAlphaChannelSource != null;

		var destTexelSizeBytes = data.IsRgba ? sizeof(TexelRgba32) : sizeof(TexelRgb24);
		ThrowIfAssetBufferSizeExceedsMaximum((long) destDimensions.Area * destTexelSizeBytes, $"combined texture ({destDimensions.X}x{destDimensions.Y})");
		var destBuffer = context.HeapPool.Borrow<byte>(destDimensions.Area * destTexelSizeBytes);
		data.OwnedTexelData = destBuffer;

		if (data.IsRgba) {
			var destSpan = MemoryMarshal.Cast<byte, TexelRgba32>(destBuffer.Span);
			CombineSourcesOnWorker(context, in config, aMetadata, bMetadata, cMetadata, dMetadata, destSpan);
			TextureUtils.ProcessTexture(destSpan, destDimensions, creationConfig.ProcessingToApply);
		}
		else {
			var destSpan = MemoryMarshal.Cast<byte, TexelRgb24>(destBuffer.Span);
			CombineSourcesOnWorker(context, in config, aMetadata, bMetadata, cMetadata, dMetadata, destSpan);
			TextureUtils.ProcessTexture(destSpan, destDimensions, creationConfig.ProcessingToApply);
		}

		CompressTextureIfRequested(data, context.HeapPool, context.Self._globals.ThreadPoolWorkScheduler, context.Self._globals.CompressedTexturesMustBeBlockAligned);

		return context.GenerateResourceOnPrimaryAndWait(&CompleteTextureLoad);
	}

	static void CombineSourcesOnWorker<TTexel>(CombinedTextureLoadContext context, in TextureCombinedLoadConfig config, TextureReadMetadata aMetadata, TextureReadMetadata bMetadata, TextureReadMetadata cMetadata, TextureReadMetadata dMetadata, Span<TTexel> destinationBuffer) where TTexel : unmanaged, IConversionSupplyingTexel<TTexel, TexelRgba32> {
		var self = context.Self;
		switch (config.SourceCount) {
			case 2:
				self.CombineTextures(
					context.TextureA, config.ProcessingConfigA, aMetadata,
					context.TextureB, config.ProcessingConfigB, bMetadata,
					config.CombinationConfig, destinationBuffer
				);
				break;
			case 3:
				self.CombineTextures(
					context.TextureA, config.ProcessingConfigA, aMetadata,
					context.TextureB, config.ProcessingConfigB, bMetadata,
					context.TextureC, config.ProcessingConfigC, cMetadata,
					config.CombinationConfig, destinationBuffer
				);
				break;
			default:
				self.CombineTextures(
					context.TextureA, config.ProcessingConfigA, aMetadata,
					context.TextureB, config.ProcessingConfigB, bMetadata,
					context.TextureC, config.ProcessingConfigC, cMetadata,
					context.TextureD, config.ProcessingConfigD, dMetadata,
					config.CombinationConfig, destinationBuffer
				);
				break;
		}
	}

	static Texture CompleteTextureLoad(CombinedTextureLoadContext context) => CompleteTextureLoad(context.Self, context.CreationMetadata, context.Name);

	public TextureReadMetadata ReadCombinedTextureMetadata(ReadOnlySpan<char> aFilePath, ReadOnlySpan<char> bFilePath) {
		var aMetadata = ReadTextureMetadata(aFilePath);
		var bMetadata = ReadTextureMetadata(bFilePath);
		return new(
			TextureUtils.GetCombinedTextureDimensions(aMetadata.Dimensions, bMetadata.Dimensions), 
			aMetadata.IncludesAlphaChannel || bMetadata.IncludesAlphaChannel
		);
	}
	public TextureReadMetadata ReadCombinedTextureMetadata(ReadOnlySpan<byte> aData, ReadOnlySpan<byte> bData) {
		var aMetadata = ReadTextureMetadata(aData);
		var bMetadata = ReadTextureMetadata(bData);
		return new(
			TextureUtils.GetCombinedTextureDimensions(aMetadata.Dimensions, bMetadata.Dimensions), 
			aMetadata.IncludesAlphaChannel || bMetadata.IncludesAlphaChannel
		);
	}
	public TextureReadMetadata ReadCombinedTextureMetadata(ReadOnlySpan<char> aFilePath, ReadOnlySpan<char> bFilePath, ReadOnlySpan<char> cFilePath) {
		var aMetadata = ReadTextureMetadata(aFilePath);
		var bMetadata = ReadTextureMetadata(bFilePath);
		var cMetadata = ReadTextureMetadata(cFilePath);
		return new(
			TextureUtils.GetCombinedTextureDimensions(aMetadata.Dimensions, bMetadata.Dimensions, cMetadata.Dimensions),
			aMetadata.IncludesAlphaChannel || bMetadata.IncludesAlphaChannel || cMetadata.IncludesAlphaChannel
		);
	}
	public TextureReadMetadata ReadCombinedTextureMetadata(ReadOnlySpan<byte> aData, ReadOnlySpan<byte> bData, ReadOnlySpan<byte> cData) {
		var aMetadata = ReadTextureMetadata(aData);
		var bMetadata = ReadTextureMetadata(bData);
		var cMetadata = ReadTextureMetadata(cData);
		return new(
			TextureUtils.GetCombinedTextureDimensions(aMetadata.Dimensions, bMetadata.Dimensions, cMetadata.Dimensions),
			aMetadata.IncludesAlphaChannel || bMetadata.IncludesAlphaChannel || cMetadata.IncludesAlphaChannel
		);
	}
	public TextureReadMetadata ReadCombinedTextureMetadata(ReadOnlySpan<char> aFilePath, ReadOnlySpan<char> bFilePath, ReadOnlySpan<char> cFilePath, ReadOnlySpan<char> dFilePath) {
		var aMetadata = ReadTextureMetadata(aFilePath);
		var bMetadata = ReadTextureMetadata(bFilePath);
		var cMetadata = ReadTextureMetadata(cFilePath);
		var dMetadata = ReadTextureMetadata(dFilePath);
		return new(
			TextureUtils.GetCombinedTextureDimensions(aMetadata.Dimensions, bMetadata.Dimensions, cMetadata.Dimensions, dMetadata.Dimensions),
			aMetadata.IncludesAlphaChannel || bMetadata.IncludesAlphaChannel || cMetadata.IncludesAlphaChannel || dMetadata.IncludesAlphaChannel
		);
	}
	public TextureReadMetadata ReadCombinedTextureMetadata(ReadOnlySpan<byte> aData, ReadOnlySpan<byte> bData, ReadOnlySpan<byte> cData, ReadOnlySpan<byte> dData) {
		var aMetadata = ReadTextureMetadata(aData);
		var bMetadata = ReadTextureMetadata(bData);
		var cMetadata = ReadTextureMetadata(cData);
		var dMetadata = ReadTextureMetadata(dData);
		return new(
			TextureUtils.GetCombinedTextureDimensions(aMetadata.Dimensions, bMetadata.Dimensions, cMetadata.Dimensions, dMetadata.Dimensions),
			aMetadata.IncludesAlphaChannel || bMetadata.IncludesAlphaChannel || cMetadata.IncludesAlphaChannel || dMetadata.IncludesAlphaChannel
		);
	}

	public int ReadCombinedTexture<TTexel>(
		ReadOnlySpan<char> aFilePath, in TextureProcessingConfig aProcessingConfig,
		ReadOnlySpan<char> bFilePath, in TextureProcessingConfig bProcessingConfig,
		TextureCombinationConfig combinationConfig, in TextureProcessingConfig finalOutputProcessingConfig, Span<TTexel> destinationBuffer
	) where TTexel : unmanaged, IConversionSupplyingTexel<TTexel, TexelRgba32> {
		var aMetadata = ReadTextureMetadata(aFilePath);
		var bMetadata = ReadTextureMetadata(bFilePath);
		var destDimensions = TextureUtils.GetCombinedTextureDimensions(aMetadata.Dimensions, bMetadata.Dimensions);

		CombineTextures(TextureLoadUnion.FromFile(aFilePath), in aProcessingConfig, aMetadata, TextureLoadUnion.FromFile(bFilePath), in bProcessingConfig, bMetadata, combinationConfig, destinationBuffer);
		TextureUtils.ProcessTexture(destinationBuffer, destDimensions, in finalOutputProcessingConfig);
		return destDimensions.Area;
	}
	public int ReadCombinedTexture<TTexel>(
		ReadOnlySpan<byte> aData, in TextureProcessingConfig aProcessingConfig,
		ReadOnlySpan<byte> bData, in TextureProcessingConfig bProcessingConfig,
		TextureCombinationConfig combinationConfig, in TextureProcessingConfig finalOutputProcessingConfig, Span<TTexel> destinationBuffer
	) where TTexel : unmanaged, IConversionSupplyingTexel<TTexel, TexelRgba32> {
		var aMetadata = ReadTextureMetadata(aData);
		var bMetadata = ReadTextureMetadata(bData);
		var destDimensions = TextureUtils.GetCombinedTextureDimensions(aMetadata.Dimensions, bMetadata.Dimensions);

		CombineTextures(TextureLoadUnion.FromData(aData), in aProcessingConfig, aMetadata, TextureLoadUnion.FromData(bData), in bProcessingConfig, bMetadata, combinationConfig, destinationBuffer);
		TextureUtils.ProcessTexture(destinationBuffer, destDimensions, in finalOutputProcessingConfig);
		return destDimensions.Area;
	}
	public int ReadCombinedTexture<TTexel>(
		ReadOnlySpan<char> aFilePath, in TextureProcessingConfig aProcessingConfig,
		ReadOnlySpan<char> bFilePath, in TextureProcessingConfig bProcessingConfig,
		ReadOnlySpan<char> cFilePath, in TextureProcessingConfig cProcessingConfig,
		TextureCombinationConfig combinationConfig, in TextureProcessingConfig finalOutputProcessingConfig, Span<TTexel> destinationBuffer
	) where TTexel : unmanaged, IConversionSupplyingTexel<TTexel, TexelRgba32> {
		var aMetadata = ReadTextureMetadata(aFilePath);
		var bMetadata = ReadTextureMetadata(bFilePath);
		var cMetadata = ReadTextureMetadata(cFilePath);
		var destDimensions = TextureUtils.GetCombinedTextureDimensions(aMetadata.Dimensions, bMetadata.Dimensions, cMetadata.Dimensions);

		CombineTextures(TextureLoadUnion.FromFile(aFilePath), in aProcessingConfig, aMetadata, TextureLoadUnion.FromFile(bFilePath), in bProcessingConfig, bMetadata, TextureLoadUnion.FromFile(cFilePath), in cProcessingConfig, cMetadata, combinationConfig, destinationBuffer);
		TextureUtils.ProcessTexture(destinationBuffer, destDimensions, in finalOutputProcessingConfig);
		return destDimensions.Area;
	}
	public int ReadCombinedTexture<TTexel>(
		ReadOnlySpan<byte> aData, in TextureProcessingConfig aProcessingConfig,
		ReadOnlySpan<byte> bData, in TextureProcessingConfig bProcessingConfig,
		ReadOnlySpan<byte> cData, in TextureProcessingConfig cProcessingConfig,
		TextureCombinationConfig combinationConfig, in TextureProcessingConfig finalOutputProcessingConfig, Span<TTexel> destinationBuffer
	) where TTexel : unmanaged, IConversionSupplyingTexel<TTexel, TexelRgba32> {
		var aMetadata = ReadTextureMetadata(aData);
		var bMetadata = ReadTextureMetadata(bData);
		var cMetadata = ReadTextureMetadata(cData);
		var destDimensions = TextureUtils.GetCombinedTextureDimensions(aMetadata.Dimensions, bMetadata.Dimensions, cMetadata.Dimensions);

		CombineTextures(TextureLoadUnion.FromData(aData), in aProcessingConfig, aMetadata, TextureLoadUnion.FromData(bData), in bProcessingConfig, bMetadata, TextureLoadUnion.FromData(cData), in cProcessingConfig, cMetadata, combinationConfig, destinationBuffer);
		TextureUtils.ProcessTexture(destinationBuffer, destDimensions, in finalOutputProcessingConfig);
		return destDimensions.Area;
	}
	public int ReadCombinedTexture<TTexel>(
		ReadOnlySpan<char> aFilePath, in TextureProcessingConfig aProcessingConfig,
		ReadOnlySpan<char> bFilePath, in TextureProcessingConfig bProcessingConfig,
		ReadOnlySpan<char> cFilePath, in TextureProcessingConfig cProcessingConfig,
		ReadOnlySpan<char> dFilePath, in TextureProcessingConfig dProcessingConfig,
		TextureCombinationConfig combinationConfig, in TextureProcessingConfig finalOutputProcessingConfig, Span<TTexel> destinationBuffer
	) where TTexel : unmanaged, IConversionSupplyingTexel<TTexel, TexelRgba32> {
		var aMetadata = ReadTextureMetadata(aFilePath);
		var bMetadata = ReadTextureMetadata(bFilePath);
		var cMetadata = ReadTextureMetadata(cFilePath);
		var dMetadata = ReadTextureMetadata(dFilePath);
		var destDimensions = TextureUtils.GetCombinedTextureDimensions(aMetadata.Dimensions, bMetadata.Dimensions, cMetadata.Dimensions, dMetadata.Dimensions);

		CombineTextures(TextureLoadUnion.FromFile(aFilePath), in aProcessingConfig, aMetadata, TextureLoadUnion.FromFile(bFilePath), in bProcessingConfig, bMetadata, TextureLoadUnion.FromFile(cFilePath), in cProcessingConfig, cMetadata, TextureLoadUnion.FromFile(dFilePath), in dProcessingConfig, dMetadata, combinationConfig, destinationBuffer);
		TextureUtils.ProcessTexture(destinationBuffer, destDimensions, in finalOutputProcessingConfig);
		return destDimensions.Area;
	}
	public int ReadCombinedTexture<TTexel>(
		ReadOnlySpan<byte> aData, in TextureProcessingConfig aProcessingConfig,
		ReadOnlySpan<byte> bData, in TextureProcessingConfig bProcessingConfig,
		ReadOnlySpan<byte> cData, in TextureProcessingConfig cProcessingConfig,
		ReadOnlySpan<byte> dData, in TextureProcessingConfig dProcessingConfig,
		TextureCombinationConfig combinationConfig, in TextureProcessingConfig finalOutputProcessingConfig, Span<TTexel> destinationBuffer
	) where TTexel : unmanaged, IConversionSupplyingTexel<TTexel, TexelRgba32> {
		var aMetadata = ReadTextureMetadata(aData);
		var bMetadata = ReadTextureMetadata(bData);
		var cMetadata = ReadTextureMetadata(cData);
		var dMetadata = ReadTextureMetadata(dData);
		var destDimensions = TextureUtils.GetCombinedTextureDimensions(aMetadata.Dimensions, bMetadata.Dimensions, cMetadata.Dimensions, dMetadata.Dimensions);

		CombineTextures(TextureLoadUnion.FromData(aData), in aProcessingConfig, aMetadata, TextureLoadUnion.FromData(bData), in bProcessingConfig, bMetadata, TextureLoadUnion.FromData(cData), in cProcessingConfig, cMetadata, TextureLoadUnion.FromData(dData), in dProcessingConfig, dMetadata, combinationConfig, destinationBuffer);
		TextureUtils.ProcessTexture(destinationBuffer, destDimensions, in finalOutputProcessingConfig);
		return destDimensions.Area;
	}
}