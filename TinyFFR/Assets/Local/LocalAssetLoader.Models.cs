// Created on 2024-08-19 by Ben Bowen
// (c) Egodystonic / TinyFFR 2024

using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Egodystonic.TinyFFR.Assets.Baking;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Assets.Materials.Local;
using Egodystonic.TinyFFR.Assets.Meshes;
using Egodystonic.TinyFFR.Assets.Meshes.Local;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.Interop;
using Egodystonic.TinyFFR.Resources;
using Egodystonic.TinyFFR.Resources.Memory;
using Egodystonic.TinyFFR.Threading;
using static Egodystonic.TinyFFR.Assets.Baking.BakedResourceSchemata;

namespace Egodystonic.TinyFFR.Assets.Local;

unsafe partial class LocalAssetLoader : IResourceDirectory<Model> {
	const int ResourceNameIndexSpaceMax = 20;
	const string MeshNameSuffix = " mesh ";
	const string ModelNameSuffix = " model ";
	const string AnimationTableNameSuffix = " animation table";
	
	const string DefaultModelName = "Unnamed Model";
	readonly WorkerJobSyncHelper<LocalAssetLoader, ModelLoadContext, ModelLoadConfig> _modelLoadWorkerSyncHelper;
	readonly ArrayPoolBackedMap<ResourceHandle<Model>, (Mesh Mesh, Material Material)> _loadedModels = new();
	nuint _prevModelHandle = 0;
	
	public Model CreateModel(Mesh mesh, Material material, ReadOnlySpan<char> name) {
		ThrowIfThisIsDisposed();
		++_prevModelHandle;
		var handle = (ResourceHandle<Model>) _prevModelHandle;
		_globals.StoreResourceNameOrDefaultIfEmpty(handle.Ident, name, DefaultModelName);
		_loadedModels.Add(_prevModelHandle, (mesh, material));
		_globals.DependencyTracker.RegisterDependency(HandleToInstance(handle), mesh);
		_globals.DependencyTracker.RegisterDependency(HandleToInstance(handle), material);
		var result = HandleToInstance(handle);
		RegisterInBakery(result, mesh, material);
		return result;
	}

	void RegisterInBakery(Model resource, Mesh mesh, Material material) {
		if (!_globals.Bakery.Enabled) return;
		var bakery = _globals.Bakery;

		bakery.StartResourceBake(resource);
		bakery.AddResourceBakeValue(resource, LocalAssetBakery.ResourceNameSectionName, _globals.GetResourceName(resource.GetHandleWithoutDisposeCheck().Ident, DefaultModelName));
		bakery.AddResourceBakeReference(resource, BakedReferenceSlot.ModelMesh, mesh);
		bakery.AddResourceBakeReference(resource, BakedReferenceSlot.ModelMaterial, material);
		bakery.CompleteResourceBake(resource);
	}
	
	sealed class ModelLoadSubMeshData : IDisposable {
		public PooledHeapMemory<byte>? VertexData { get; set; } = null;
		public PooledHeapMemory<byte>? TriangleData { get; set; } = null;
		public PooledHeapMemory<byte>? InternalNodeData { get; set; } = null;
		public PooledHeapMemory<SkeletalAnimationNode>? SkeletalNodes { get; set; } = null;
		public MeshSkeletalGatherBuffers SkeletalDataRegistry { get; } = new();
		public ModelLoadMaterialTextureRegistry TextureRegistry { get; } = new();
		public GatheredMaterialData? GatheredMaterial { get; set; } = null;
		public int MaterialAssetIndex { get; set; } = -1;
		public int VertexCount { get; set; } = 0;
		public int TriangleCount { get; set; } = 0;
		public int NodeCount { get; set; } = 0;
		public int BoneCount { get; set; } = 0;
		public bool IsSkeletal { get; set; } = false;
		public bool AddedToCombinedSkeleton { get; set; } = false;
		public bool AllowsPerInstanceVertexMutation { get; set; } = false;
		public WireframeGenerationMode WireframeGenerationMode { get; set; } = WireframeGenerationMode.Disabled;
		public PositionedCuboid BoundingBox { get; set; } = default;
		public Vect OriginTranslation { get; set; } = Vect.Zero;
		public float LinearRescalingFactor { get; set; } = 1f;
		public NameSlice Name { get; set; } = default;

		public void DisposeBuffersAndReset() {
			SkeletalDataRegistry.DisposeUntransferredBuffersAndReset();
			TextureRegistry.DisposeBuffersAndReset();
			VertexData?.Dispose();
			VertexData = null;
			TriangleData?.Dispose();
			TriangleData = null;
			GatheredMaterial = null;
			MaterialAssetIndex = -1;
			InternalNodeData?.Dispose();
			InternalNodeData = null;
			SkeletalNodes?.Dispose();
			SkeletalNodes = null;
			VertexCount = 0;
			TriangleCount = 0;
			NodeCount = 0;
			BoneCount = 0;
			IsSkeletal = false;
			AddedToCombinedSkeleton = false;
			AllowsPerInstanceVertexMutation = false;
			WireframeGenerationMode = WireframeGenerationMode.Disabled;
			BoundingBox = default;
			OriginTranslation = Vect.Zero;
			LinearRescalingFactor = 1f;
			Name = default;
		}

		public void Dispose() {
			DisposeBuffersAndReset();
			SkeletalDataRegistry.Dispose();
			TextureRegistry.Dispose();
		}
	}

	sealed class ModelLoadContext : WorkerJobSyncHelper<LocalAssetLoader, ModelLoadContext, ModelLoadConfig>.WorkerJobSyncHelperContext {
		// Primary thread owned
		public AssetLoadContextDataSource Source { get; } = new();

		// Worker thread owned
		public InteropStringBuffer? NameBuffer { get; set; } = null;
		public UIntPtr AssetHandle { get; set; } = UIntPtr.Zero;
		public ModelLoadSubMeshData CurrentSubMeshData { get; } = new();
		public CombinedSkeletonAccumulator CombinedSkeleton { get; } = new();
		public ArrayPoolBackedMap<int, Material> AssetIndexToMaterialMap { get; } = new();

		// Handed across each primary thread hop
		public ResourceGroup? Group { get; set; } = null;
		public int ModelIndex { get; set; } = 0;
		public int TotalResourceCountHint { get; set; } = 0;

		public override void TearDown() {
			if (AssetHandle != UIntPtr.Zero) {
				UnloadAssetFileFromMemory(AssetHandle).ThrowIfFailure();
				AssetHandle = UIntPtr.Zero;
			}
			Group?.Dispose(disposeContainedResources: true);
			Group = null;
			CurrentSubMeshData.DisposeBuffersAndReset();
			CombinedSkeleton.Reset();
			AssetIndexToMaterialMap.Clear();
			NameBuffer?.Dispose();
			NameBuffer = null;
			Source.Reset();
			TotalResourceCountHint = 0;
			ModelIndex = 0;
			HeapPool = null!;
			Self = null!;
		}

		public override void Dispose() {
			CurrentSubMeshData.Dispose();
			CombinedSkeleton.Dispose();
			AssetIndexToMaterialMap.Dispose();
		}
	}

	public ModelBundle LoadBundledAsset(ReadOnlySpan<char> filePath, in ModelCreationConfig config, in ModelReadConfig readConfig) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		config.ThrowIfInvalid();
		readConfig.ThrowIfInvalid();

		var contextWrapper = _modelLoadWorkerSyncHelper.CreateContextWrapper();
		contextWrapper.Context.Source.SetAsFilePath(filePath, _globals.HeapPool);
		contextWrapper.Context.SetName(config.Name.IsEmpty ? Path.GetFileName(filePath) : config.Name);

		return new ModelBundle(contextWrapper.DispatchResourceReturningSynchronousOperation(&LoadBundledAssetCore, new ModelLoadConfig { CreationConfig = config, ReadConfig = readConfig }));
	}

	public TinyFfrAsyncOperation<ModelBundle> LoadBundledAssetAsync(ReadOnlySpan<char> filePath, in ModelCreationConfig config, in ModelReadConfig readConfig) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		config.ThrowIfInvalid();
		readConfig.ThrowIfInvalid();

		var contextWrapper = _modelLoadWorkerSyncHelper.CreateContextWrapper();
		contextWrapper.Context.Source.SetAsFilePath(filePath, _globals.HeapPool);
		contextWrapper.Context.SetName(config.Name.IsEmpty ? Path.GetFileName(filePath) : config.Name);

		return contextWrapper.DispatchWrappedResourceReturningAsynchronousOperation<ResourceGroup, ModelBundle>(&LoadBundledAssetCore, new ModelLoadConfig { CreationConfig = config, ReadConfig = readConfig });
	}

	public ResourceGroup LoadMeshGroup(ReadOnlySpan<char> filePath, in MeshCreationConfig config, in MeshReadConfig readConfig) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		readConfig.ThrowIfInvalid();
		config.ThrowIfInvalid();

		var contextWrapper = _modelLoadWorkerSyncHelper.CreateContextWrapper();
		contextWrapper.Context.Source.SetAsFilePath(filePath, _globals.HeapPool);
		contextWrapper.Context.SetName(config.Name.IsEmpty ? Path.GetFileName(filePath) : config.Name);

		return contextWrapper.DispatchResourceReturningSynchronousOperation(&LoadMeshGroupCore, CreateMeshGroupLoadConfig(in config, in readConfig));
	}

	public TinyFfrAsyncOperation<ResourceGroup> LoadMeshGroupAsync(ReadOnlySpan<char> filePath, in MeshCreationConfig config, in MeshReadConfig readConfig) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		readConfig.ThrowIfInvalid();
		config.ThrowIfInvalid();

		var contextWrapper = _modelLoadWorkerSyncHelper.CreateContextWrapper();
		contextWrapper.Context.Source.SetAsFilePath(filePath, _globals.HeapPool);
		contextWrapper.Context.SetName(config.Name.IsEmpty ? Path.GetFileName(filePath) : config.Name);

		return contextWrapper.DispatchResourceReturningAsynchronousOperation(&LoadMeshGroupCore, CreateMeshGroupLoadConfig(in config, in readConfig));
	}

	public ModelBundle LoadBundledAsset(ReadOnlySpan<byte> data, ReadOnlySpan<char> fileTypeHint, in ModelCreationConfig config, in ModelReadConfig readConfig) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		config.ThrowIfInvalid();
		readConfig.ThrowIfInvalid();
		ThrowIfAssetDataIsEmpty(data, nameof(data));
		Span<byte> fileTypeHintBuffer = stackalloc byte[MaxFileTypeHintLength];
		var normalizedFileTypeHint = NormalizeAndEncodeFileTypeHint(fileTypeHint, fileTypeHintBuffer, nameof(fileTypeHint));

		var contextWrapper = _modelLoadWorkerSyncHelper.CreateContextWrapper();
		fixed (byte* dataPtr = data) {
			contextWrapper.Context.Source.SetAsBorrowedReference(dataPtr, data.Length, normalizedFileTypeHint, _globals.HeapPool);
			contextWrapper.Context.SetName(config.Name.IsEmpty ? DefaultDataAssetGroupName : config.Name);
			return new ModelBundle(contextWrapper.DispatchResourceReturningSynchronousOperation(&LoadBundledAssetCore, new ModelLoadConfig { CreationConfig = config, ReadConfig = readConfig }));
		}
	}

	public TinyFfrAsyncOperation<ModelBundle> LoadBundledAssetAsync(ReadOnlySpan<byte> data, ReadOnlySpan<char> fileTypeHint, in ModelCreationConfig config, in ModelReadConfig readConfig) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		config.ThrowIfInvalid();
		readConfig.ThrowIfInvalid();
		ThrowIfAssetDataIsEmpty(data, nameof(data));
		Span<byte> fileTypeHintBuffer = stackalloc byte[MaxFileTypeHintLength];
		var normalizedFileTypeHint = NormalizeAndEncodeFileTypeHint(fileTypeHint, fileTypeHintBuffer, nameof(fileTypeHint));

		var contextWrapper = _modelLoadWorkerSyncHelper.CreateContextWrapper();
		contextWrapper.Context.Source.SetAsOwnedBinarySpan(data, normalizedFileTypeHint, _globals.HeapPool);
		contextWrapper.Context.SetName(config.Name.IsEmpty ? DefaultDataAssetGroupName : config.Name);

		return contextWrapper.DispatchWrappedResourceReturningAsynchronousOperation<ResourceGroup, ModelBundle>(&LoadBundledAssetCore, new ModelLoadConfig { CreationConfig = config, ReadConfig = readConfig });
	}

	public ResourceGroup LoadMeshGroup(ReadOnlySpan<byte> data, ReadOnlySpan<char> fileTypeHint, in MeshCreationConfig config, in MeshReadConfig readConfig) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		readConfig.ThrowIfInvalid();
		config.ThrowIfInvalid();
		ThrowIfAssetDataIsEmpty(data, nameof(data));
		Span<byte> fileTypeHintBuffer = stackalloc byte[MaxFileTypeHintLength];
		var normalizedFileTypeHint = NormalizeAndEncodeFileTypeHint(fileTypeHint, fileTypeHintBuffer, nameof(fileTypeHint));

		var contextWrapper = _modelLoadWorkerSyncHelper.CreateContextWrapper();
		fixed (byte* dataPtr = data) {
			contextWrapper.Context.Source.SetAsBorrowedReference(dataPtr, data.Length, normalizedFileTypeHint, _globals.HeapPool);
			contextWrapper.Context.SetName(config.Name.IsEmpty ? DefaultDataAssetGroupName : config.Name);
			return contextWrapper.DispatchResourceReturningSynchronousOperation(&LoadMeshGroupCore, CreateMeshGroupLoadConfig(in config, in readConfig));
		}
	}

	public TinyFfrAsyncOperation<ResourceGroup> LoadMeshGroupAsync(ReadOnlySpan<byte> data, ReadOnlySpan<char> fileTypeHint, in MeshCreationConfig config, in MeshReadConfig readConfig) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		readConfig.ThrowIfInvalid();
		config.ThrowIfInvalid();
		ThrowIfAssetDataIsEmpty(data, nameof(data));
		Span<byte> fileTypeHintBuffer = stackalloc byte[MaxFileTypeHintLength];
		var normalizedFileTypeHint = NormalizeAndEncodeFileTypeHint(fileTypeHint, fileTypeHintBuffer, nameof(fileTypeHint));

		var contextWrapper = _modelLoadWorkerSyncHelper.CreateContextWrapper();
		contextWrapper.Context.Source.SetAsOwnedBinarySpan(data, normalizedFileTypeHint, _globals.HeapPool);
		contextWrapper.Context.SetName(config.Name.IsEmpty ? DefaultDataAssetGroupName : config.Name);

		return contextWrapper.DispatchResourceReturningAsynchronousOperation(&LoadMeshGroupCore, CreateMeshGroupLoadConfig(in config, in readConfig));
	}

	static ModelLoadConfig CreateMeshGroupLoadConfig(in MeshCreationConfig config, in MeshReadConfig readConfig) {
		return new ModelLoadConfig {
			CreationConfig = new ModelCreationConfig { MeshConfig = config },
			ReadConfig = new ModelReadConfig { MeshConfig = readConfig }
		};
	}

	static ResourceGroup LoadBundledAssetCore(ModelLoadContext context, in ModelLoadConfig config) => LoadAssetGroupCore(context, in config, includeMaterialsAndModels: true);
	static ResourceGroup LoadMeshGroupCore(ModelLoadContext context, in ModelLoadConfig config) => LoadAssetGroupCore(context, in config, includeMaterialsAndModels: false);

	static ResourceGroup LoadAssetGroupCore(ModelLoadContext context, in ModelLoadConfig config, bool includeMaterialsAndModels) {
		var source = context.Source;
		if (source.Type == AssetLoadContextDataSourceType.Unset) throw new InvalidOperationException("No file path or data set in context (this is a bug in TinyFFR).");
		var isDataSource = source.HasInMemoryData;

		var self = context.Self;
		var creationConfig = config.CreationConfig;
		var readConfig = config.ReadConfig;
		context.CurrentSubMeshData.TextureRegistry.JobExecutionFacade = self._globals.ThreadPoolWorkScheduler;
		context.CurrentSubMeshData.TextureRegistry.CompressedTexturesMustBeBlockAligned = self._globals.CompressedTexturesMustBeBlockAligned;

		try {
			var pathBuffer = self.AssetFilePathBuffer;
			UIntPtr assetHandle;
			if (isDataSource) {
				assetHandle = LoadAssetStreamInToMemory(source, readConfig.MeshConfig.FixCommonExportErrors, readConfig.MeshConfig.OptimizeForGpu);
			}
			else {
				pathBuffer.ConvertFromUtf16(source.AsFilePath);
				LoadAssetFileInToMemory(
					in pathBuffer.AsRef,
					readConfig.MeshConfig.FixCommonExportErrors,
					readConfig.MeshConfig.OptimizeForGpu,
					out assetHandle
				).ThrowIfFailure();
			}
			context.AssetHandle = assetHandle;

			GetLoadedAssetMeshCount(assetHandle, out var meshCount).ThrowIfFailure();
			var materialCount = 0;
			if (includeMaterialsAndModels) {
				if (!isDataSource) pathBuffer.ConvertFromUtf16(Path.GetDirectoryName(source.AsFilePath));
				GetLoadedAssetMaterialCount(assetHandle, out materialCount).ThrowIfFailure();
				GetLoadedAssetTextureCount(assetHandle, out var textureCount).ThrowIfFailure();
				context.TotalResourceCountHint = meshCount + materialCount + textureCount;
			}
			else {
				context.TotalResourceCountHint = meshCount + 1;
			}

			var resourceGroupName = context.Name;
			Span<char> meshNameBuffer = stackalloc char[SpanUtils.GetConcatenatedLength(resourceGroupName, MeshNameSuffix) + ResourceNameIndexSpaceMax];
			SpanUtils.Concatenate(meshNameBuffer, resourceGroupName, MeshNameSuffix);
			var meshNameWriteStartIndex = SpanUtils.GetConcatenatedLength(resourceGroupName, MeshNameSuffix);

			for (var i = 0; i < meshCount; ++i) {
				_ = i.TryFormat(meshNameBuffer[meshNameWriteStartIndex..], out var idxCharsCount, provider: CultureInfo.InvariantCulture);
				var meshName = meshNameBuffer[..(meshNameWriteStartIndex + idxCharsCount)];

				GetLoadedAssetMeshSkeletalBoneCount(assetHandle, i, out var boneCount).ThrowIfFailure();
				var loadSkeletalAnimationData = boneCount > 0 && readConfig.MeshConfig.LoadSkeletalAnimationDataIfPresent;
				if (loadSkeletalAnimationData && boneCount > IMeshBuilder.MaxSkeletalBoneCount) {
					Log.Warning($"Can not load skeletal animation data for {source} (sub-mesh {i}) as its bone count ({boneCount}) is higher than the maximum TinyFFR supports ({IMeshBuilder.MaxSkeletalBoneCount}).");
					loadSkeletalAnimationData = false;
				}

				self.GatherSubMeshOnWorker(context, assetHandle, i, in readConfig, creationConfig.MeshConfig with { Name = meshName }, loadSkeletalAnimationData);

				if (!includeMaterialsAndModels) {
					context.DispatchOnPrimaryAndWait(&CreateSubMeshOnlyResourcesOnPrimary);
					context.CurrentSubMeshData.DisposeBuffersAndReset();
					continue;
				}

				GetLoadedAssetMeshMaterialIndex(assetHandle, i, out var matIndex).ThrowIfFailure();
				if (matIndex < 0 || matIndex >= materialCount) throw new InvalidOperationException($"Mesh at index '{i}' references material at index '{matIndex}' but asset only contains {materialCount} materials.");

				context.CurrentSubMeshData.MaterialAssetIndex = matIndex;
				var isNewMaterial = !context.AssetIndexToMaterialMap.ContainsKey(matIndex);
				if (isNewMaterial) {
					context.CurrentSubMeshData.GatheredMaterial = self.GatherAssetMaterial(
						assetHandle,
						matIndex,
						resourceGroupName,
						creationConfig.TextureConfig,
						creationConfig.TransmissiveMaterialQuality,
						in readConfig,
						in isDataSource ? ref Unsafe.NullRef<byte>() : ref pathBuffer.AsRef,
						context.CurrentSubMeshData.TextureRegistry,
						context.HeapPool
					);
				}

				context.DispatchOnPrimaryAndWait(&CreateSubMeshResourcesOnPrimary);

				context.CurrentSubMeshData.DisposeBuffersAndReset();
			}

			context.CombinedSkeleton.BuildOnWorker(
				assetHandle,
				creationConfig.MeshConfig.OriginTranslation,
				creationConfig.MeshConfig.LinearRescalingFactor,
				readConfig.MeshConfig.AnimationTicksPerSecondOverride,
				context.NameBuffer,
				context.HeapPool
			);

			UnloadAssetFileFromMemory(context.AssetHandle).ThrowIfFailure();
			context.AssetHandle = UIntPtr.Zero;

			return context.GenerateResourceOnPrimaryAndWait(&CompleteModelLoad);
		}
		catch (Exception e) {
			source.RethrowWrappedExceptionIfSetAsMissingFilePath(e);
			throw;
		}
		finally {
			self._assetTextureDecodeCache.Value!.Clear();
		}
	}

	static ResourceGroup GetOrCreateGroupOnPrimary(ModelLoadContext context) {
		if (context.Group is { } existingGroup) return existingGroup;
		var newGroup = context.Self._globals.ResourceGroupProvider.CreateGroup(
			disposeContainedResourcesWhenDisposed: true,
			name: context.Name,
			context.TotalResourceCountHint > 0 ? context.TotalResourceCountHint : LocalResourceGroupImplProvider.DefaultInitialCapacity
		);
		context.Group = newGroup;
		return newGroup;
	}

	static void CreateSubMeshResourcesOnPrimary(ModelLoadContext context) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		var group = GetOrCreateGroupOnPrimary(context);
		var mesh = CreateAndRegisterSubMeshOnPrimary(context, group);
		CreateAndRegisterSubMeshMaterialAndModelOnPrimary(context, group, mesh);
	}

	static void CreateSubMeshOnlyResourcesOnPrimary(ModelLoadContext context) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		_ = CreateAndRegisterSubMeshOnPrimary(context, GetOrCreateGroupOnPrimary(context));
	}

	static Mesh CreateAndRegisterSubMeshOnPrimary(ModelLoadContext context, ResourceGroup group) {
		var mesh = context.Self.CreateSubMeshOnPrimary(context.CurrentSubMeshData);
		group.Add(mesh);
		if (context.CurrentSubMeshData.AddedToCombinedSkeleton) context.CombinedSkeleton.AddBoneSetMeshOnPrimary(mesh);
		return mesh;
	}

	static void CreateAndRegisterSubMeshMaterialAndModelOnPrimary(ModelLoadContext context, ResourceGroup group, Mesh mesh) {
		var self = context.Self;
		Material material;
		if (context.CurrentSubMeshData.GatheredMaterial is { } gatheredMaterial) {
			material = self.MaterializeAssetMaterial(gatheredMaterial, context.CurrentSubMeshData.TextureRegistry, group);
			group.Add(material);
			context.AssetIndexToMaterialMap[context.CurrentSubMeshData.MaterialAssetIndex] = material;
		}
		else {
			material = context.AssetIndexToMaterialMap[context.CurrentSubMeshData.MaterialAssetIndex];
		}

		var resourceGroupName = context.Name;
		Span<char> modelNameBuffer = stackalloc char[SpanUtils.GetConcatenatedLength(resourceGroupName, ModelNameSuffix) + ResourceNameIndexSpaceMax];
		SpanUtils.Concatenate(modelNameBuffer, resourceGroupName, ModelNameSuffix);
		var modelNameWriteStartIndex = SpanUtils.GetConcatenatedLength(resourceGroupName, ModelNameSuffix);
		_ = context.ModelIndex.TryFormat(modelNameBuffer[modelNameWriteStartIndex..], out var modelIndexCharsCount, provider: CultureInfo.InvariantCulture);
		++context.ModelIndex;

		group.Add(self.CreateModel(mesh, material, modelNameBuffer[..(modelNameWriteStartIndex + modelIndexCharsCount)]));
	}

	static ResourceGroup CompleteModelLoad(ModelLoadContext context) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		var group = GetOrCreateGroupOnPrimary(context);

		var resourceGroupName = context.Name;
		Span<char> tableNameBuffer = stackalloc char[SpanUtils.GetConcatenatedLength(resourceGroupName, AnimationTableNameSuffix)];
		SpanUtils.Concatenate(tableNameBuffer, resourceGroupName, AnimationTableNameSuffix);
		if (context.CombinedSkeleton.CreateTableOnPrimary(context.Self._meshBuilder.MeshGroupAnimationTableImplProvider, tableNameBuffer) is { } animationTable) {
			group.Add(animationTable);
		}

		group.Seal();
		context.Group = null;
		return group;
	}

	void GatherSubMeshOnWorker(ModelLoadContext context, UIntPtr assetHandle, int subMeshIndex, in ModelReadConfig readConfig, in MeshCreationConfig meshConfig, bool loadSkeletalAnimationData) {
		var buffers = context.CurrentSubMeshData;
		buffers.IsSkeletal = loadSkeletalAnimationData;
		buffers.OriginTranslation = meshConfig.OriginTranslation;
		buffers.LinearRescalingFactor = meshConfig.LinearRescalingFactor;
		buffers.Name = buffers.SkeletalDataRegistry.AppendName(meshConfig.Name);

		if (loadSkeletalAnimationData) {
			GatherSubMeshVertexDataOnWorker<MeshVertexSkeletal>(assetHandle, subMeshIndex, readConfig.MeshConfig.CorrectFlippedOrientation, in meshConfig, buffers, context.HeapPool);
			GatherSubMeshSkeletalDataOnWorker(context, assetHandle, subMeshIndex, in readConfig);
			if (buffers is { VertexData: { } skeletalVertexData, TriangleData: { } skeletalTriangleData, SkeletalNodes: { } gatheredSkeletalNodes }) {
				buffers.BoundingBox = CalculateSkeletalBoundingBoxOnWorker(
					MemoryMarshal.Cast<byte, MeshVertexSkeletal>(skeletalVertexData.Span)[..buffers.VertexCount],
					MemoryMarshal.Cast<byte, VertexTriangle>(skeletalTriangleData.Span)[..buffers.TriangleCount],
					gatheredSkeletalNodes.Span[..buffers.NodeCount],
					buffers.BoneCount,
					buffers.OriginTranslation,
					buffers.LinearRescalingFactor,
					buffers.SkeletalDataRegistry,
					context.HeapPool,
					in meshConfig,
					readConfig.MeshConfig.CorrectFlippedOrientation,
					buffers.BoundingBox
				);
			}
		}
		else {
			GatherSubMeshVertexDataOnWorker<MeshVertex>(assetHandle, subMeshIndex, readConfig.MeshConfig.CorrectFlippedOrientation, in meshConfig, buffers, context.HeapPool);
		}
	}

	static void GatherSubMeshVertexDataOnWorker<TVertex>(UIntPtr assetHandle, int subMeshIndex, bool correctFlippedOrientation, in MeshCreationConfig meshConfig, ModelLoadSubMeshData buffers, ThreadSafeHeapPoolWrapper heapPool) where TVertex : unmanaged, IMeshVertex {
		GetLoadedAssetMeshVertexCount(assetHandle, subMeshIndex, out var vertexCount).ThrowIfFailure();
		GetLoadedAssetMeshTriangleCount(assetHandle, subMeshIndex, out var triangleCount).ThrowIfFailure();
		ThrowIfAssetBufferSizeExceedsMaximum((long) vertexCount * sizeof(TVertex), $"mesh vertex data ({vertexCount} vertices)");
		ThrowIfAssetBufferSizeExceedsMaximum((long) triangleCount * sizeof(VertexTriangle), $"mesh triangle data ({triangleCount} triangles)");

		var vertexData = heapPool.Borrow<byte>(vertexCount * sizeof(TVertex));
		buffers.VertexData = vertexData;
		var triangleData = heapPool.Borrow<byte>(triangleCount * sizeof(VertexTriangle));
		buffers.TriangleData = triangleData;
		buffers.VertexCount = vertexCount;
		buffers.TriangleCount = triangleCount;
		buffers.AllowsPerInstanceVertexMutation = meshConfig.AllowsPerInstanceVertexMutation;
		buffers.WireframeGenerationMode = LocalMeshBuilder.GetEffectiveWireframeGenerationMode<TVertex>(in meshConfig);

		fixed (byte* vertexBufferPtr = vertexData.Span)
		fixed (byte* triangleBufferPtr = triangleData.Span) {
			var vertexPtr = (TVertex*) vertexBufferPtr;
			var trianglePtr = (VertexTriangle*) triangleBufferPtr;

			CopySubMeshDataFromAsset(assetHandle, correctFlippedOrientation, subMeshIndex, vertexPtr, vertexCount, trianglePtr, triangleCount);

			var vertexSpan = new Span<TVertex>(vertexPtr, vertexCount);
			var triangleSpan = new Span<VertexTriangle>(trianglePtr, triangleCount);

			LocalMeshBuilder.ValidateMeshData(vertexSpan, triangleSpan, in meshConfig);
			if (meshConfig.FlipTriangles) LocalMeshBuilder.FlipTriangleWindings(triangleSpan);
			LocalMeshBuilder.ApplyVertexTransforms(vertexSpan, in meshConfig);
			buffers.BoundingBox = LocalMeshBuilder.CalculateMeshBoundingBox(vertexSpan, in meshConfig);
		}
	}

	static void GatherSubMeshSkeletalDataOnWorker(ModelLoadContext context, UIntPtr assetHandle, int subMeshIndex, in ModelReadConfig readConfig) {
		var buffers = context.CurrentSubMeshData;
		GetLoadedAssetMeshSkeletalNodeCount(assetHandle, subMeshIndex, out var nodeCount).ThrowIfFailure();
		ThrowIfAssetBufferSizeExceedsMaximum((long) nodeCount * sizeof(NodeHandle), $"mesh skeletal node data ({nodeCount} nodes)");

		var internalNodeData = context.HeapPool.Borrow<byte>(nodeCount * sizeof(NodeHandle));
		buffers.InternalNodeData = internalNodeData;
		var translatedNodeBuffer = context.HeapPool.Borrow<SkeletalAnimationNode>(nodeCount);
		buffers.SkeletalNodes = translatedNodeBuffer;
		buffers.NodeCount = nodeCount;

		InteropStringBuffer nameBuffer;
		if (context.NameBuffer is { } existingNameBuffer) {
			nameBuffer = existingNameBuffer;
		}
		else {
			nameBuffer = new InteropStringBuffer(context.Self._maxAnimationAndNodeNameLengthChars, addOneForNullTerminator: true);
			context.NameBuffer = nameBuffer;
		}

		fixed (byte* internalNodeBufferPtr = internalNodeData.Span) {
			var nodeHandles = (NodeHandle*) internalNodeBufferPtr;
			GenerateLoadedAssetMeshSkeletalNodeFlatBuffer(assetHandle, subMeshIndex, nodeHandles, nodeCount).ThrowIfFailure();

			var maxNodeNameLength = 0;
			for (var n = 0; n < nodeCount; ++n) {
				GetLoadedAssetMeshSkeletalNode(
					nodeHandles,
					nodeCount,
					n,
					out var inverseBindPoseMatrix,
					out var defaultTransformMatrix,
					out var parentNodeIndex,
					out var boneIndex,
					out var nameLength
				).ThrowIfFailure();

				translatedNodeBuffer.Span[n] = new(
					defaultTransformMatrix,
					inverseBindPoseMatrix,
					parentNodeIndex >= 0 ? parentNodeIndex : null,
					boneIndex >= 0 ? boneIndex : null
				);
				maxNodeNameLength = Int32.Max(nameLength, maxNodeNameLength);
			}

			buffers.BoneCount = LocalMeshBuilder.CalculateAndValidateBoneCount(translatedNodeBuffer.Span);
			if (buffers.BoneCount > 0) {
				context.CombinedSkeleton.AddSkeletalSubMeshOnWorker(new ReadOnlySpan<NodeHandle>(nodeHandles, nodeCount), translatedNodeBuffer.Span[..nodeCount], buffers.BoneCount, context.HeapPool);
				buffers.AddedToCombinedSkeleton = true;
			}

			GatherMeshAnimations(assetHandle, nodeHandles, nodeCount, readConfig.MeshConfig.AnimationTicksPerSecondOverride, nameBuffer, context.HeapPool, buffers.SkeletalDataRegistry);
			GatherNodeNames(new ReadOnlySpan<NodeHandle>(nodeHandles, nodeCount), maxNodeNameLength, nameBuffer, context.HeapPool, buffers.SkeletalDataRegistry);
		}
	}

	Mesh CreateSubMeshOnPrimary(ModelLoadSubMeshData buffers) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		if (buffers.VertexData is not { } vertexData || buffers.TriangleData is not { } triangleData) {
			throw new InvalidOperationException("Mesh vertex and/or triangle data was null (this is a bug in TinyFFR).");
		}

		var name = buffers.SkeletalDataRegistry.GetName(buffers.Name);
		var triangles = MemoryMarshal.Cast<byte, VertexTriangle>(triangleData.Span)[..buffers.TriangleCount];

		if (!buffers.IsSkeletal) {
			return _meshBuilder.CreateMeshFromPreValidatedAndTransformedData(
				MemoryMarshal.Cast<byte, MeshVertex>(vertexData.Span)[..buffers.VertexCount],
				triangles,
				buffers.BoundingBox,
				buffers.AllowsPerInstanceVertexMutation,
				buffers.WireframeGenerationMode,
				name,
				0
			);
		}

		if (buffers.SkeletalNodes is not { } skeletalNodes) {
			throw new InvalidOperationException("Skeletal node data was null (this is a bug in TinyFFR).");
		}

		var boneCount = buffers.BoneCount;
		var mesh = _meshBuilder.CreateMeshFromPreValidatedAndTransformedData(
			MemoryMarshal.Cast<byte, MeshVertexSkeletal>(vertexData.Span)[..buffers.VertexCount],
			triangles,
			buffers.BoundingBox,
			buffers.AllowsPerInstanceVertexMutation,
			buffers.WireframeGenerationMode,
			name,
			boneCount == 0 ? 1 : boneCount
		);

		if (boneCount == 0) {
			var defaultNode = new SkeletalAnimationNode(Matrix4x4.Identity, Matrix4x4.Identity, null, 0);
			_meshBuilder.AttachSkeletonToMesh(mesh, 1, new ReadOnlySpan<SkeletalAnimationNode>(in defaultNode), buffers.OriginTranslation, buffers.LinearRescalingFactor);
		}
		else {
			_meshBuilder.AttachSkeletonToMesh(mesh, boneCount, skeletalNodes.Span[..buffers.NodeCount], buffers.OriginTranslation, buffers.LinearRescalingFactor);
		}

		AttachGatheredMeshAnimations(_meshBuilder, mesh, buffers.SkeletalDataRegistry);
		ApplyGatheredNodeNames(_meshBuilder, mesh, buffers.SkeletalDataRegistry);
		return mesh;
	}

	public Mesh GetMesh(ResourceHandle<Model> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _loadedModels[handle].Mesh;
	}
	public Material GetMaterial(ResourceHandle<Model> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _loadedModels[handle].Material;
	}
	
	#region Baking
	public ResourceGroup LoadBakedModel(ReadOnlySpan<char> bakedAssetFilePath, ReadOnlySpan<char> name = default) {
		return _globals.Bakery.Load<Model, ResourceGroup, LocalAssetLoader>(this, bakedAssetFilePath, name, &LoadBakedModelCore);
	}
	public ResourceGroup LoadBakedModel(ReadOnlySpan<byte> bakedAssetData, ReadOnlySpan<char> name = default) {
		return _globals.Bakery.Load<Model, ResourceGroup, LocalAssetLoader>(this, bakedAssetData, name, &LoadBakedModelCore);
	}

	public TinyFfrAsyncOperation<ResourceGroup> LoadBakedModelAsync(ReadOnlySpan<char> bakedAssetFilePath, ReadOnlySpan<char> name = default) {
		return _globals.Bakery.LoadAsync<Model, ResourceGroup, LocalAssetLoader>(this, bakedAssetFilePath, name, &LoadBakedModelCore);
	}
	public TinyFfrAsyncOperation<ResourceGroup> LoadBakedModelAsync(ReadOnlySpan<byte> bakedAssetData, ReadOnlySpan<char> name = default) {
		return _globals.Bakery.LoadAsync<Model, ResourceGroup, LocalAssetLoader>(this, bakedAssetData, name, &LoadBakedModelCore);
	}

	public ResourceGroup LoadBakedResourceGroup(ReadOnlySpan<char> bakedAssetFilePath, ReadOnlySpan<char> name = default) {
		return _globals.Bakery.Load<ResourceGroup, ResourceGroup, LocalAssetLoader>(this, bakedAssetFilePath, name, &LoadBakedResourceGroupCore);
	}
	public ResourceGroup LoadBakedResourceGroup(ReadOnlySpan<byte> bakedAssetData, ReadOnlySpan<char> name = default) {
		return _globals.Bakery.Load<ResourceGroup, ResourceGroup, LocalAssetLoader>(this, bakedAssetData, name, &LoadBakedResourceGroupCore);
	}

	public TinyFfrAsyncOperation<ResourceGroup> LoadBakedResourceGroupAsync(ReadOnlySpan<char> bakedAssetFilePath, ReadOnlySpan<char> name = default) {
		return _globals.Bakery.LoadAsync<ResourceGroup, ResourceGroup, LocalAssetLoader>(this, bakedAssetFilePath, name, &LoadBakedResourceGroupCore);
	}
	public TinyFfrAsyncOperation<ResourceGroup> LoadBakedResourceGroupAsync(ReadOnlySpan<byte> bakedAssetData, ReadOnlySpan<char> name = default) {
		return _globals.Bakery.LoadAsync<ResourceGroup, ResourceGroup, LocalAssetLoader>(this, bakedAssetData, name, &LoadBakedResourceGroupCore);
	}

	public ModelBundle LoadBakedBundledAsset(ReadOnlySpan<char> bakedAssetFilePath, ReadOnlySpan<char> name = default) {
		return new ModelBundle(_globals.Bakery.Load<ResourceGroup, ResourceGroup, LocalAssetLoader>(this, bakedAssetFilePath, name, &LoadBakedResourceGroupCore));
	}
	public ModelBundle LoadBakedBundledAsset(ReadOnlySpan<byte> bakedAssetData, ReadOnlySpan<char> name = default) {
		return new ModelBundle(_globals.Bakery.Load<ResourceGroup, ResourceGroup, LocalAssetLoader>(this, bakedAssetData, name, &LoadBakedResourceGroupCore));
	}

	public TinyFfrAsyncOperation<ModelBundle> LoadBakedBundledAssetAsync(ReadOnlySpan<char> bakedAssetFilePath, ReadOnlySpan<char> name = default) {
		return _globals.Bakery.LoadWrappedAsync<ResourceGroup, ResourceGroup, ModelBundle, LocalAssetLoader>(this, bakedAssetFilePath, name, &LoadBakedResourceGroupCore);
	}
	public TinyFfrAsyncOperation<ModelBundle> LoadBakedBundledAssetAsync(ReadOnlySpan<byte> bakedAssetData, ReadOnlySpan<char> name = default) {
		return _globals.Bakery.LoadWrappedAsync<ResourceGroup, ResourceGroup, ModelBundle, LocalAssetLoader>(this, bakedAssetData, name, &LoadBakedResourceGroupCore);
	}

	static ResourceGroup LoadBakedModelCore(LocalAssetBakery.AssetLoadContext ctx) {
		static ResourceGroup Finalize(LocalAssetBakery.AssetLoadContext ctx) {
			ThreadSafetyTracker.AssertCurrentThreadIsPrimary();

			var assetData = ctx.AssetData;
			var self = ctx.Invoker<LocalAssetLoader>();
			var name = ctx.StoredOrOverridingName;

			var group = self._globals.ResourceGroupProvider.CreateGroup(disposeContainedResourcesWhenDisposed: true, name);
			using var resolver = new BakedAssetResolver(assetData, group, self);
			try {
				resolver.MaterializeAll();
				group.Add(CreateModelFromBakedAsset(self, name, BakedPoolKind.Root, -1, in resolver));
			}
			catch {
				group.Dispose();
				throw;
			}

			group.Seal();
			return group;
		}

		return ctx.GenerateResourceOnPrimaryAndWait(&Finalize);
	}

	static ResourceGroup LoadBakedResourceGroupCore(LocalAssetBakery.AssetLoadContext ctx) {
		static ResourceGroup Finalize(LocalAssetBakery.AssetLoadContext ctx) {
			ThreadSafetyTracker.AssertCurrentThreadIsPrimary();

			var assetData = ctx.AssetData;
			var self = ctx.Invoker<LocalAssetLoader>();
			var name = ctx.StoredOrOverridingName;

			var group = self._globals.ResourceGroupProvider.CreateGroup(disposeContainedResourcesWhenDisposed: true, name);
			using var resolver = new BakedAssetResolver(assetData, group, self);
			try {
				resolver.MaterializeAll();
			}
			catch {
				group.Dispose();
				throw;
			}

			group.Seal();
			return group;
		}

		return ctx.GenerateResourceOnPrimaryAndWait(&Finalize);
	}

	static Model CreateModelFromBakedAsset(LocalAssetLoader self, ReadOnlySpan<char> name, BakedPoolKind ownerKind, int ownerIndex, in BakedAssetResolver resolver) {
		var mesh = resolver.ResolveMesh(ownerKind, ownerIndex, BakedReferenceSlot.ModelMesh);
		var material = resolver.ResolveMaterial(ownerKind, ownerIndex, BakedReferenceSlot.ModelMaterial);
		return self.CreateModel(mesh, material, name);
	}
	#endregion

	public string GetNameAsNewStringObject(ResourceHandle<Model> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return new String(_globals.GetResourceName(handle.Ident, DefaultModelName));
	}
	public int GetNameLength(ResourceHandle<Model> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _globals.GetResourceName(handle.Ident, DefaultModelName).Length;
	}
	public void CopyName(ResourceHandle<Model> handle, Span<char> destinationBuffer) {
		ThrowIfThisOrHandleIsDisposed(handle);
		_globals.CopyResourceName(handle.Ident, DefaultModelName, destinationBuffer);
	}
	
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	Model HandleToInstance(ResourceHandle<Model> h) => new(h, this);

	#region Resource Directory
	public IndirectEnumerable<object, Model> AllActiveInstances {
		get {
			static LocalAssetLoader CastSelf(object self) => self as LocalAssetLoader ?? throw new InvalidOperationException($"Enumeration invoked on {self?.GetType().Name}.");
			static int GetCount(object self) => CastSelf(self)._loadedModels.Count;
			static int GetVersion(object self) => CastSelf(self)._loadedModels.Version;
			static Model GetItem(object self, int index) => CastSelf(self).HandleToInstance(CastSelf(self)._loadedModels.GetPairAtIndex(index).Key);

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
	public bool ResourceNameMatchIsMatching(Model resource, ReadOnlySpan<char> name, bool allowPartialMatch, StringComparison comparisonType) {
		var handle = resource.GetHandleWithoutDisposeCheck();
		ThrowIfThisOrHandleIsDisposed(handle);
		return allowPartialMatch
			? _globals.GetResourceName(handle.Ident, DefaultModelName).Contains(name, comparisonType)
			: _globals.GetResourceName(handle.Ident, DefaultModelName).Equals(name, comparisonType);
	}
	#endregion

	const string DefaultDataAssetGroupName = "Asset Data";
	public const int MaxFileTypeHintLength = 200;

	public static void ThrowIfAssetDataIsEmpty(ReadOnlySpan<byte> data, string paramName) {
		if (data.IsEmpty) throw new ArgumentException("Asset data must not be empty.", paramName);
	}

	public static ReadOnlySpan<byte> NormalizeAndEncodeFileTypeHint(ReadOnlySpan<char> fileTypeHint, Span<byte> destination, string paramName) {
		fileTypeHint = fileTypeHint.Trim();
		if (fileTypeHint.Length > 0 && fileTypeHint[0] == '.') fileTypeHint = fileTypeHint[1..];
		if (fileTypeHint.Length > MaxFileTypeHintLength) {
			throw new ArgumentException($"File type hint must be no more than {MaxFileTypeHintLength} characters long.", paramName);
		}
		if (Ascii.ToLower(fileTypeHint, destination, out var hintByteCount) != System.Buffers.OperationStatus.Done) {
			throw new ArgumentException("File type hint must contain only ASCII characters.", paramName);
		}
		return destination[..hintByteCount];
	}

	static UIntPtr LoadAssetStreamInToMemory(AssetLoadContextDataSource source, bool fixCommonExportErrors, bool optimizeForGpu) {
		return LoadAssetStreamInToMemory(source.InMemoryData, source.FileTypeHint, fixCommonExportErrors, optimizeForGpu);
	}

	static UIntPtr LoadAssetStreamInToMemory(ReadOnlySpan<byte> data, ReadOnlySpan<byte> fileTypeHint, bool fixCommonExportErrors, bool optimizeForGpu) {
		LoadAssetStreamInToMemory(
			in MemoryMarshal.GetReference(data),
			data.Length,
			in MemoryMarshal.GetReference(fileTypeHint),
			fileTypeHint.Length,
			fixCommonExportErrors,
			optimizeForGpu,
			out var assetHandle
		).ThrowIfFailure();
		return assetHandle;
	}

	#region Native Methods
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "load_asset_stream_in_to_memory")]
	static extern InteropResult LoadAssetStreamInToMemory(
		ref readonly byte dataPtr,
		int dataLengthBytes,
		ref readonly byte asciiFileTypeHintPtr,
		int fileTypeHintLengthBytes,
		InteropBool fixCommonImporterErrors,
		InteropBool optimize,
		out UIntPtr outAssetHandle
	);

	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "load_asset_file_in_to_memory")]
	static extern InteropResult LoadAssetFileInToMemory(
		ref readonly byte utf8FileNameBufferPtr,
		InteropBool fixCommonImporterErrors,
		InteropBool optimize,
		out UIntPtr outAssetHandle
	);

	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "get_loaded_asset_material_count")]
	static extern InteropResult GetLoadedAssetMaterialCount(
		UIntPtr assetHandle,
		out int outMaterialCount
	);

	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "get_loaded_asset_texture_count")]
	static extern InteropResult GetLoadedAssetTextureCount(
		UIntPtr assetHandle,
		out int outTextureCount
	);
	
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "get_loaded_asset_mesh_material_index")]
	static extern InteropResult GetLoadedAssetMeshMaterialIndex(
		UIntPtr assetHandle,
		int meshIndex,
		out int outMaterialIndex
	);
	
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "get_loaded_asset_texture_size")]
	static extern InteropResult GetLoadedAssetTextureSize(
		UIntPtr assetHandle,
		int textureIndex,
		ref readonly byte utf8AssetRootDirPathBufferPtr,
		out int outWidth,
		out int outHeight
	);
	
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "get_loaded_asset_texture_data")]
	static extern InteropResult GetLoadedAssetTextureData(
		UIntPtr assetHandle,
		int textureIndex,
		ref readonly byte utf8AssetRootDirPathBufferPtr,
		void* dataBufferPtr,
		int bufferLengthBytes,
		out int outWidth,
		out int outHeight
	);
	
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "get_loaded_asset_texture_path_len")]
	static extern InteropResult GetLoadedAssetTextureExternalPathLength(
		UIntPtr assetHandle,
		int materialIndex,
		int textureIndex,
		ref readonly byte utf8AssetRootDirPathBufferPtr,
		out int stringLengthCharsWithoutNullTerminator
	);
	
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "get_loaded_asset_texture_path")]
	static extern InteropResult GetLoadedAssetTextureExternalPath(
		UIntPtr assetHandle,
		int materialIndex,
		int textureIndex,
		ref readonly byte utf8AssetRootDirPathBufferPtr,
		byte* stringBufferPtr,
		int stringBufferLengthBytes
	);
	
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "get_loaded_asset_material_data")]
	static extern InteropResult GetLoadedAssetMaterialData(
		UIntPtr assetHandle,
		int materialIndex,
		ShininessMapInterpretation shininessMapInterpretation,
		AssetMaterialParamGroup* paramGroupPtr,
		out int outAlphaFormat,
		out float outRefractionThickness
	);

	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "unload_asset_file_from_memory")]
	static extern InteropResult UnloadAssetFileFromMemory(
		UIntPtr assetHandle
	);
	#endregion
	
	#region Disposal
	public bool IsDisposed(ResourceHandle<Model> handle) => _isDisposed || !_loadedModels.ContainsKey(handle);

	public void Dispose(ResourceHandle<Model> handle) => Dispose(handle, removeFromCollection: true);
	void Dispose(ResourceHandle<Model> handle, bool removeFromCollection) {
		if (IsDisposed(handle)) return;
		_globals.DependencyTracker.ThrowForPrematureDisposalIfTargetHasDependents(HandleToInstance(handle));
		_globals.Bakery.DiscardBakeryDataIfPresent(HandleToInstance(handle));
		_globals.DependencyTracker.DeregisterAllDependencies(HandleToInstance(handle));
		_globals.DisposeResourceNameIfExists(handle.Ident);
		if (removeFromCollection) _loadedModels.Remove(handle);
	}
	
	void ThrowIfThisOrHandleIsDisposed(ResourceHandle<Model> handle) => ObjectDisposedException.ThrowIf(IsDisposed(handle), typeof(Model));
	#endregion
}