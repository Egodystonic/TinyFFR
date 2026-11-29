// Created on 2026-08-29 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System.Buffers.Binary;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Text;
using System.Threading;
using Egodystonic.TinyFFR.Assets.Local;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Assets.Meshes;
using Egodystonic.TinyFFR.Assets.Text;
using Egodystonic.TinyFFR.Environment;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.Resources;
using Egodystonic.TinyFFR.Resources.Memory;
using Egodystonic.TinyFFR.Threading;
using static Egodystonic.TinyFFR.Assets.Baking.BakedResourceSchemata;

namespace Egodystonic.TinyFFR.Assets.Baking;

static class BakedValueTypeConverter<T> where T : unmanaged {
	public static readonly Type Converted = typeof(T).IsEnum ? typeof(T).GetEnumUnderlyingType() : typeof(T);
}

sealed unsafe class LocalAssetBakery : IAssetBakery, IDisposable {
	public const string ResourceNameSectionName = "resource_name";
	const int InitialResourceMemoryAllocationSize = 1024;
	
	static ReadOnlySpan<byte> BakedAssetStreamStartString => "_TinyFFR"u8; // 8 bytes long for alignment
	const int FileHeaderLengthBytes = 20; // BakedAssetStreamStartString.Length + two version numbers + type ID
	static ReadOnlySpan<byte> SectionStartString => "SectionStart"u8;
	
	// Maintainer's note: Changing the order of these is a schema major version change
	// Adding new types on to the end is a minor change
	static readonly Type[] _typeIdToTypeMap = new[] {
		typeof(byte[]),
		typeof(byte),
		typeof(ushort),
		typeof(uint),
		typeof(ulong),
		typeof(sbyte),
		typeof(short),
		typeof(int),
		typeof(long),
		typeof(float),
		typeof(double),
		typeof(bool),
		typeof(char),
		typeof(TimeSpan),
		typeof(string),
		typeof(BackdropTexture),
		typeof(Font),
		typeof(Material),
		typeof(Mesh),
		typeof(MeshAnimation),
		typeof(MeshNode),
		typeof(Model),
		typeof(Texture),
		typeof(Matrix4x4),
		typeof(PositionedCuboid),
		typeof(ResourceGroup),
		typeof(MeshGroupAnimationTable)
	};
#pragma warning disable CA1859 // "Don't use readonlydict for increased performance" -- I don't need perf, I need the intentionality of read-only; that's why I chose that interface :/
	static readonly IReadOnlyDictionary<Type, int> _typeToTypeIdMap = _typeIdToTypeMap.Select((t, i) => (Type: t, Id: i)).ToDictionary(tuple => tuple.Type, tuple => tuple.Id);
#pragma warning restore CA1859
	
	readonly record struct BakedData(PooledHeapMemory<byte> Buffer, int CursorPos);
	readonly record struct PendingFinalizer(object Invoker, UIntPtr Func, UIntPtr InvocationThunk);
	readonly record struct BakePoolReference(ResourceStub Owner, BakedReferenceSlot Slot, ResourceStub Target, BakedPoolKind TargetKind);
	readonly record struct BakePoolLocation(BakedPoolKind Kind, int Index);
	public readonly struct AssetLoadConfig : IConfigStruct<AssetLoadConfig> {
		public void* Callback { get; init; }
		
		public static int GetHeapStorageFormattedLength(in AssetLoadConfig src) => UIntPtr.Size;
		public static void AllocateAndConvertToHeapStorage(Span<byte> dest, in AssetLoadConfig src) { BinaryPrimitives.WriteUIntPtrLittleEndian(dest, (UIntPtr) src.Callback); }
		public static AssetLoadConfig ConvertFromAllocatedHeapStorage(ReadOnlySpan<byte> src) => new() { Callback = (void*) BinaryPrimitives.ReadUIntPtrLittleEndian(src) };
		public static void DisposeAllocatedHeapStorage(ReadOnlySpan<byte> src) { }
	}
	
	readonly LocalFactoryGlobalObjectGroup _globals;
	readonly AssetBakeryConfig _config;
	readonly ArrayPoolBackedMap<ResourceStub, BakedData> _inProgressResources = new();
	readonly ArrayPoolBackedMap<ResourceStub, PendingFinalizer> _pendingFinalizers = new();
	readonly ArrayPoolBackedVector<BakePoolReference> _references = new();
	readonly ArrayPoolBackedMap<ResourceStub, BakePoolLocation> _poolIndexMap = new();
	readonly ArrayPoolBackedVector<ResourceStub> _poolWorkQueue = new();
	readonly ArrayPoolBackedVector<ResourceStub> _poolTextures = new();
	readonly ArrayPoolBackedVector<ResourceStub> _poolMaterials = new();
	readonly ArrayPoolBackedVector<ResourceStub> _poolMeshes = new();
	readonly ArrayPoolBackedVector<ResourceStub> _poolModels = new();
	readonly ArrayPoolBackedVector<ResourceStub> _poolAnimationTables = new();
	readonly ArrayPoolBackedVector<ResourceStub> _poolFonts = new();
	readonly ArrayPoolBackedVector<ResourceStub> _poolBackdropTextures = new();
	readonly ArrayPoolBackedLruCache<ResourceStub, BakedData> _resourcesReadyForBaking;
	readonly ArrayPoolBackedObjectPool<LoadedBakedAsset, LocalAssetBakery> _loadedAssetPool;
	readonly WorkerJobSyncHelper<LocalAssetBakery, AssetLoadContext, AssetLoadConfig> _loadSyncHelper;
	readonly Lock _loadedAssetPoolLock = new();
	bool _isDisposed = false;

	public bool Enabled {
		get; 
		set {
			if (field == value) return;
			if (value) ThrowIfThisIsDisposed();
			field = value;
			if (!value) {
				ClearBakeryMemory();
			}
		}
	}
	
	public sealed class AssetLoadContext : WorkerJobSyncHelper<LocalAssetBakery, AssetLoadContext, AssetLoadConfig>.WorkerJobSyncHelperContext {
		public object This { get; set; } = null!;
		public LoadedBakedAsset AssetData { get; set; } = null!;
		public AssetLoadContextDataSource Source { get; } = new();
		
		public TThis Invoker<TThis>() where TThis : class => (TThis) This;
		public ReadOnlySpan<char> StoredOrOverridingName {
			get {
				if (!Name.IsEmpty) return Name;
				return AssetData.ExtractString(ResourceNameSectionName, Name);
			}
		}
		
		public override void TearDown() {
			AssetData?.Dispose();
			AssetData = null!;
			Source.Reset();
			This = null!;
		}
		
		public override void Dispose() {
			/* no-op */
		}
	}

	public LocalAssetBakery(LocalFactoryGlobalObjectGroup globals, AssetBakeryConfig config) {
		_globals = globals;
		_config = config;
		_resourcesReadyForBaking = new(_config.MaxResourcesInBakeryMemory, &CacheEvictionCallback, this);
		lock (_loadedAssetPoolLock) {
			_loadedAssetPool = new(&CreateNewLoadedAssetObject, this);
		}
		_loadSyncHelper = new(this, _globals.HeapPool.ThreadSafeWrapper, _globals.PrimaryThreadDispatcher, _globals.SynchronousWorkScheduler, _globals.ThreadPoolWorkScheduler);
		Enabled = config.Enabled;
	}
	
	ArrayPoolBackedVector<ResourceStub> GetPoolList(BakedPoolKind kind) => kind switch {
		BakedPoolKind.Texture => _poolTextures,
		BakedPoolKind.Material => _poolMaterials,
		BakedPoolKind.Mesh => _poolMeshes,
		BakedPoolKind.Model => _poolModels,
		BakedPoolKind.AnimationTable => _poolAnimationTables,
		BakedPoolKind.Font => _poolFonts,
		BakedPoolKind.BackdropTexture => _poolBackdropTextures,
		_ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
	};

	#region Bake
	public void Bake(BackdropTexture resource, ReadOnlySpan<char> filePath) => Bake<BackdropTexture>(resource, filePath);
	public void Bake(Font resource, ReadOnlySpan<char> filePath) => Bake<Font>(resource, filePath);
	public void Bake(Material resource, ReadOnlySpan<char> filePath) => Bake<Material>(resource, filePath);
	public void Bake(Mesh resource, ReadOnlySpan<char> filePath) => Bake<Mesh>(resource, filePath);
	public void Bake(Model resource, ReadOnlySpan<char> filePath) => Bake<Model>(resource, filePath);
	public void Bake(Texture resource, ReadOnlySpan<char> filePath) => Bake<Texture>(resource, filePath);

	public void Bake(ResourceGroup resource, ReadOnlySpan<char> filePath) {
		static ResourceStub GetStub<TResource>(TResource resource) where TResource : IResource => resource.AsStub;
		
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposedOrDisabled();
		
		var rootStub = GetStub(resource);
		StartResourceBake(resource);
		try {
			WriteInProgressString(rootStub, ResourceNameSectionName, _globals.GetResourceName(rootStub.Ident, default));

			ClearPoolState();
			foreach (var texture in resource.Textures) AddToPool(GetStub(texture), BakedPoolKind.Texture);
			foreach (var material in resource.Materials) AddToPool(GetStub(material), BakedPoolKind.Material);
			foreach (var mesh in resource.Meshes) AddToPool(GetStub(mesh), BakedPoolKind.Mesh);
			foreach (var model in resource.Models) AddToPool(GetStub(model), BakedPoolKind.Model);
			foreach (var animationTable in resource.AnimationTables) AddToPool(GetStub(animationTable), BakedPoolKind.AnimationTable);
			foreach (var font in resource.Fonts) AddToPool(GetStub(font), BakedPoolKind.Font);
			foreach (var backdropTexture in resource.BackdropTextures) AddToPool(GetStub(backdropTexture), BakedPoolKind.BackdropTexture);
			FormalizePendingPoolReferences(rootStub);
			WritePoolsAndReferenceTable(rootStub);

			var finalizedData = _inProgressResources[rootStub];
			LocalFileSystemUtils.WriteFile(filePath, finalizedData.Buffer.Span[..finalizedData.CursorPos]);
		}
		finally {
			if (_inProgressResources.Remove(rootStub, out var rootData)) rootData.Buffer.Dispose();
			ClearPoolState();
		}
	}
	
	public void StartResourceBake<TResource>(TResource resource) where TResource : IResource {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposedOrDisabled();
		var buffer = _globals.HeapPool.Borrow(InitialResourceMemoryAllocationSize);
		var cursor = 0;
		
		BakedAssetStreamStartString.CopyTo(buffer.Span);
		cursor += BakedAssetStreamStartString.Length;
		
		BinaryPrimitives.WriteInt32LittleEndian(buffer.Span[cursor..], BakedResourceSchemata.VersionMajor);
		cursor += sizeof(int);
		
		BinaryPrimitives.WriteInt32LittleEndian(buffer.Span[cursor..], BakedResourceSchemata.VersionMinor);
		cursor += sizeof(int);
		
		if (!_typeToTypeIdMap.TryGetValue(typeof(TResource), out var typeId)) {
			throw new InvalidOperationException($"Could not bake resource {resource} as it is of unsupported type {typeof(TResource).Name} (this is a bug in TinyFFR).");
		}
		BinaryPrimitives.WriteInt32LittleEndian(buffer.Span[cursor..], typeId);
		cursor += sizeof(int);
		
		Debug.Assert(cursor == FileHeaderLengthBytes);
		_inProgressResources.Add(resource.AsStub, new(buffer, cursor));
	}
	
	public void AddResourceBakeValue<TResource, T>(TResource resource, ReadOnlySpan<char> sectionName, T value) where TResource : IResource where T : unmanaged {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposedOrDisabled();
		
		WriteInProgressValue(resource.AsStub, sectionName, value);
	}

	void WriteInProgressValue<T>(ResourceStub stub, ReadOnlySpan<char> sectionName, T value) where T : unmanaged {
		var dataLengthBytes = Unsafe.SizeOf<T>();
		var tuple = WriteSectionHeaderAndEnsureSpaceForData(stub, sectionName, BakedValueTypeConverter<T>.Converted, dataLengthBytes);

		fixed (byte* bufPtr = tuple.Buffer.Span) {
			Unsafe.WriteUnaligned(bufPtr + tuple.CursorPos, value);
		}
		_inProgressResources[stub] = tuple with { CursorPos = tuple.CursorPos + dataLengthBytes };
	}

	void WritePoolEntryForStub(ResourceStub root, ReadOnlySpan<char> sectionName, ResourceStub target, Type targetType) {
		var finalizedData = BorrowFinalizedBakeData(target, out var dataIsTemporary);
		try {
			var dataLengthBytes = finalizedData.CursorPos - FileHeaderLengthBytes;
			var tuple = WriteSectionHeaderAndEnsureSpaceForData(root, sectionName, targetType, dataLengthBytes);

			finalizedData.Buffer.Span[FileHeaderLengthBytes..finalizedData.CursorPos].CopyTo(tuple.Buffer.Span[tuple.CursorPos..]);
			_inProgressResources[root] = tuple with { CursorPos = tuple.CursorPos + dataLengthBytes };
		}
		finally {
			if (dataIsTemporary && _inProgressResources.Remove(target, out var temporaryData)) temporaryData.Buffer.Dispose();
		}
	}

	BakedData BorrowFinalizedBakeData(ResourceStub stub, out bool dataIsTemporary) {
		if (!_resourcesReadyForBaking.TryGet(stub, out var bakeData)) {
			throw new AssetBakeException(
				$"Can not prepare '{stub.GetNameAsNewStringObject()}' for bake because it was not created when this asset bakery was {nameof(Enabled)}, " +
				$"or because {nameof(AssetBakeryConfig.MaxResourcesInBakeryMemory)} in the given {nameof(AssetBakeryConfig)} is too low to accomodate " +
				$"all sub-resources. Increase this value to accomodate baking larger resources (or resources with many sub-assets)."
			);
		}

		if (!_pendingFinalizers.TryGetValue(stub, out var finalizer)) {
			dataIsTemporary = false;
			return bakeData;
		}

		var workingBuffer = _globals.HeapPool.Borrow(bakeData.CursorPos);
		bakeData.Buffer.Span[..bakeData.CursorPos].CopyTo(workingBuffer.Span);
		_inProgressResources.Add(stub, new BakedData(workingBuffer, bakeData.CursorPos));
		try {
			((delegate* managed<object, LocalAssetBakery, ResourceStub, UIntPtr, void>) finalizer.InvocationThunk.ToPointer())(finalizer.Invoker, this, stub, finalizer.Func);
		}
		catch {
			if (_inProgressResources.Remove(stub, out var failedData)) failedData.Buffer.Dispose();
			throw;
		}

		dataIsTemporary = true;
		return _inProgressResources[stub];
	}

	public void AddResourceBakeValue<TResource>(TResource resource, ReadOnlySpan<char> sectionName, ReadOnlySpan<byte> data) where TResource : IResource {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposedOrDisabled();
		WriteInProgressBytes(resource.AsStub, sectionName, data);
	}

	void WriteInProgressBytes(ResourceStub stub, ReadOnlySpan<char> sectionName, ReadOnlySpan<byte> data) {
		var tuple = WriteSectionHeaderAndEnsureSpaceForData(stub, sectionName, typeof(byte[]), data.Length);

		data.CopyTo(tuple.Buffer.Span[tuple.CursorPos..]);
		_inProgressResources[stub] = tuple with { CursorPos = tuple.CursorPos + data.Length };
	}
	
	public void AddResourceBakeValue<TResource>(TResource resource, ReadOnlySpan<char> sectionName, ReadOnlySpan<char> str) where TResource : IResource {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposedOrDisabled();
		
		WriteInProgressString(resource.AsStub, sectionName, str);
	}

	void WriteInProgressString(ResourceStub stub, ReadOnlySpan<char> sectionName, ReadOnlySpan<char> str) {
		var asBytes = MemoryMarshal.AsBytes(str);
		var tuple = WriteSectionHeaderAndEnsureSpaceForData(stub, sectionName, typeof(string), asBytes.Length);

		asBytes.CopyTo(tuple.Buffer.Span[tuple.CursorPos..]);
		_inProgressResources[stub] = tuple with { CursorPos = tuple.CursorPos + asBytes.Length };
	}
	
	BakedData WriteSectionHeaderAndEnsureSpaceForData(ResourceStub stub, ReadOnlySpan<char> sectionName, Type type, int dataLengthBytes) {
		if (sectionName.IsEmpty) {
			throw new ArgumentException("Section name may not be empty (this is a bug in TinyFFR).", nameof(sectionName));
		}
		if (!_typeToTypeIdMap.TryGetValue(type, out var typeId)) {
			throw new InvalidOperationException($"Could not bake resource {stub.GetNameAsNewStringObject()} as sub-resource or value '{sectionName}' is of unsupported type {type.Name} (this is a bug in TinyFFR).");
		}
		var tuple = _inProgressResources[stub];
		var headerLengthBytes = SectionStartString.Length + sizeof(int) + Encoding.UTF8.GetByteCount(sectionName) + sizeof(int) * 2;
		var buffer = EnsureSpace(stub, tuple, headerLengthBytes + dataLengthBytes);
		var headerSpan = buffer.Span.Slice(tuple.CursorPos, headerLengthBytes);
		SectionStartString.CopyTo(headerSpan);
		var sectionNameByteCount = Encoding.UTF8.GetBytes(sectionName, headerSpan[(SectionStartString.Length + sizeof(int))..]);
		BinaryPrimitives.WriteInt32LittleEndian(headerSpan[(SectionStartString.Length)..], sectionNameByteCount);
		BinaryPrimitives.WriteInt32LittleEndian(headerSpan[(SectionStartString.Length + sizeof(int) + sectionNameByteCount)..], typeId);
		BinaryPrimitives.WriteInt32LittleEndian(headerSpan[(SectionStartString.Length + sizeof(int) + sectionNameByteCount + sizeof(int))..], dataLengthBytes);
		
		return _inProgressResources[stub] = new(buffer, tuple.CursorPos + headerLengthBytes);
	}
	
	PooledHeapMemory<byte> EnsureSpace(ResourceStub stub, BakedData tuple, int requiredLength) {
		if (tuple.Buffer.Span.Length - tuple.CursorPos >= requiredLength) return tuple.Buffer;
		var requiredTotalLength = (long) tuple.CursorPos + requiredLength;
		if (requiredTotalLength > LocalAssetLoader.MaxAssetBufferSizeBytes) {
			throw new AssetBakeException(
				$"Can not bake resource '{_globals.GetResourceName(stub.Ident, default)}' as its baked data would exceed the maximum size TinyFFR can load " +
				$"for a single baked asset ({LocalAssetLoader.MaxAssetBufferSizeBytes} bytes). Consider baking its sub-resources separately or reducing texture sizes."
			);
		}
		var newBuffer = _globals.HeapPool.Borrow((int) Int64.Min(Int64.Max((long) tuple.Buffer.Span.Length * 2L, requiredTotalLength), LocalAssetLoader.MaxAssetBufferSizeBytes));
		_inProgressResources[stub] = new(newBuffer, tuple.CursorPos);
		tuple.Buffer.Span.CopyTo(newBuffer.Span);
		tuple.Buffer.Dispose();
		return newBuffer;
	}
	
	public void CompleteResourceBake<TResource>(TResource resource) where TResource : IResource {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		_inProgressResources.Remove(resource.AsStub, out var tuple);
		_resourcesReadyForBaking.AddOrSet(resource.AsStub, tuple);
	}

	public void CompleteResourceBakePendingFinalization<TResource>(TResource resource, object invoker, delegate* managed<object, LocalAssetBakery, TResource, void> finalizer) where TResource : IResource<TResource> {
		static void ThunkFinalizer(object invoker, LocalAssetBakery bakery, ResourceStub stub, UIntPtr finalizerFunc) {
			((delegate* managed<object, LocalAssetBakery, TResource, void>) finalizerFunc.ToPointer())(invoker, bakery, TResource.CreateFromStub(stub));
		}
		
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		CompleteResourceBake(resource);
		_pendingFinalizers[resource.AsStub] = new PendingFinalizer(invoker, (UIntPtr) finalizer, (UIntPtr) (delegate* managed<object, LocalAssetBakery, ResourceStub, UIntPtr, void>) &ThunkFinalizer);
	}

	public void AddResourceBakeReference<TResource, TTarget>(TResource resource, BakedReferenceSlot slot, TTarget target) where TResource : IResource where TTarget : IResource {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposedOrDisabled();
		_references.Add(new BakePoolReference(resource.AsStub, slot, target.AsStub, GetPoolKindForType(typeof(TTarget))));
	}

	public void DiscardBakeryDataIfPresent<TResource>(TResource resource) where TResource : IResource {
		if (!Enabled) return;
		var stub = resource.AsStub;
		if (_resourcesReadyForBaking.Remove(stub, out var bakeData)) bakeData.Buffer.Dispose();
		_pendingFinalizers.Remove(stub);
		RemoveReferencesOwnedBy(stub);
	}

	void RemoveReferencesOwnedBy(ResourceStub stub) {
		for (var i = _references.Count - 1; i >= 0; --i) {
			if (_references[i].Owner == stub) _references.RemoveAt(i);
		}
	}

	void Bake<TResource>(TResource resource, ReadOnlySpan<char> filePath) where TResource : IResource<TResource> {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposedOrDisabled();
		var rootStub = resource.AsStub;
		if (!_resourcesReadyForBaking.TryGet(rootStub, out var bakeData)) {
			throw new AssetBakeException(
				$"Resource was not created when this asset bakery was {nameof(Enabled)} OR " +
				$"was created too long ago (in which case try increasing " +
				$"{nameof(AssetBakeryConfig)}.{nameof(AssetBakeryConfig.MaxResourcesInBakeryMemory)})."
			);
		}

		var workingBuffer = _globals.HeapPool.Borrow(bakeData.CursorPos);
		bakeData.Buffer.Span[..bakeData.CursorPos].CopyTo(workingBuffer.Span);
		_inProgressResources.Add(rootStub, new BakedData(workingBuffer, bakeData.CursorPos));
		try {
			if (_pendingFinalizers.TryGetValue(rootStub, out var finalizer)) {
				((delegate* managed<object, LocalAssetBakery, TResource, void>) finalizer.Func.ToPointer())(finalizer.Invoker, this, resource);
			}

			ClearPoolState();
			_poolWorkQueue.Add(rootStub);
			FormalizePendingPoolReferences(rootStub);
			WritePoolsAndReferenceTable(rootStub);

			var finalizedData = _inProgressResources[rootStub];
			LocalFileSystemUtils.WriteFile(filePath, finalizedData.Buffer.Span[..finalizedData.CursorPos]);
		}
		finally {
			if (_inProgressResources.Remove(rootStub, out var finalData)) finalData.Buffer.Dispose();
			ClearPoolState();
		}
	}

	void ClearPoolState() {
		_poolIndexMap.Clear();
		_poolWorkQueue.Clear();
		_poolTextures.Clear();
		_poolMaterials.Clear();
		_poolMeshes.Clear();
		_poolModels.Clear();
		_poolAnimationTables.Clear();
		_poolFonts.Clear();
		_poolBackdropTextures.Clear();
	}

	void AddToPool(ResourceStub stub, BakedPoolKind kind) {
		if (kind == BakedPoolKind.Root) {
			throw new InvalidOperationException($"Can not add resource '{stub.GetNameAsNewStringObject()}' to a bake pool as its type is not poolable (this is a bug in TinyFFR).");
		}
		if (_poolIndexMap.ContainsKey(stub)) return;
		var poolList = GetPoolList(kind);
		_poolIndexMap.Add(stub, new BakePoolLocation(kind, poolList.Count));
		poolList.Add(stub);
		_poolWorkQueue.Add(stub);
	}

	void FormalizePendingPoolReferences(ResourceStub root) {
		for (var queueIndex = 0; queueIndex < _poolWorkQueue.Count; ++queueIndex) {
			var current = _poolWorkQueue[queueIndex];
			for (var referenceIndex = 0; referenceIndex < _references.Count; ++referenceIndex) {
				var reference = _references[referenceIndex];
				if (reference.Owner != current || reference.Target == root) continue;
				AddToPool(reference.Target, reference.TargetKind);
			}
		}
	}

	void WritePoolsAndReferenceTable(ResourceStub root) {
		void WritePool(ResourceStub root, BakedPoolKind kind, Span<char> sectionNameBuffer) {
			var poolList = GetPoolList(kind);
			WriteInProgressValue(root, AssetPoolSchema.GetCountSectionName(kind), poolList.Count);
			var entryType = GetTypeForPoolKind(kind);
			for (var i = 0; i < poolList.Count; ++i) {
				WritePoolEntryForStub(root, AssetPoolSchema.WriteEntrySectionName(sectionNameBuffer, kind, i), poolList[i], entryType);
			}
		}
		
		Span<char> sectionNameBuffer = stackalloc char[AssetPoolSchema.MaxPoolSectionNameLength];
		WritePool(root, BakedPoolKind.Texture, sectionNameBuffer);
		WritePool(root, BakedPoolKind.Material, sectionNameBuffer);
		WritePool(root, BakedPoolKind.Mesh, sectionNameBuffer);
		WritePool(root, BakedPoolKind.Model, sectionNameBuffer);
		WritePool(root, BakedPoolKind.AnimationTable, sectionNameBuffer);
		WritePool(root, BakedPoolKind.Font, sectionNameBuffer);
		WritePool(root, BakedPoolKind.BackdropTexture, sectionNameBuffer);

		using var entries = _globals.HeapPool.Borrow<AssetPoolSchema.BakedReferenceEntry>(Int32.Max(_references.Count, 1));
		var entryCount = 0;
		for (var referenceIndex = 0; referenceIndex < _references.Count; ++referenceIndex) {
			var reference = _references[referenceIndex];
			if (!_poolIndexMap.TryGetValue(reference.Target, out var targetLocation)) continue;

			BakedPoolKind ownerKind;
			int ownerIndex;
			if (reference.Owner == root) {
				ownerKind = BakedPoolKind.Root;
				ownerIndex = -1;
			}
			else if (_poolIndexMap.TryGetValue(reference.Owner, out var ownerLocation)) {
				ownerKind = ownerLocation.Kind;
				ownerIndex = ownerLocation.Index;
			}
			else continue;

			entries.Span[entryCount++] = new AssetPoolSchema.BakedReferenceEntry((int) ownerKind, ownerIndex, (int) reference.Slot, (int) targetLocation.Kind, targetLocation.Index);
		}

		WriteInProgressBytes(root, AssetPoolSchema.ReferenceTable, MemoryMarshal.AsBytes(entries.Span[..entryCount]));
	}
	#endregion
	
	#region Load
	static LoadedBakedAsset CreateNewLoadedAssetObject(LocalAssetBakery @this) => new(@this, &ReturnLoadedAssetObject);
	static void ReturnLoadedAssetObject(LocalAssetBakery @this, LoadedBakedAsset asset) {
		if (!asset.IsRootAsset) return;
		var stream = asset.Stream;
		lock (@this._loadedAssetPoolLock) {
			ReturnAssetTreeToPool(@this, asset);
		}
		stream.Dispose();
	}
	static void ReturnAssetTreeToPool(LocalAssetBakery @this, LoadedBakedAsset asset) {
		Debug.Assert(@this._loadedAssetPoolLock.IsHeldByCurrentThread);
		foreach (var sectionValue in asset.Sections.Values) {
			if (sectionValue.SubAsset is { } subAsset) ReturnAssetTreeToPool(@this, subAsset);
		}
		asset.Sections.Clear();
		asset.Type = null!;
		asset.Stream = default;
		asset.IsRootAsset = false;
		@this._loadedAssetPool.Return(asset);
	}
	
	LoadedBakedAsset RentLoadedBakedAsset() {
		lock (_loadedAssetPoolLock) {
			return _loadedAssetPool.Rent();
		}
	}
	
	LoadedBakedAsset Load<TResource>(AssetLoadContextDataSource source) where TResource : IResource {
		if (!_typeToTypeIdMap.TryGetValue(typeof(TResource), out _)) {
			throw new InvalidOperationException($"Could not load {typeof(TResource).Name} resource {source} because of unsupported type ID (this is a bug in TinyFFR).");
		}
		
		var stream = source.TakeOrExtractToHeapPoolBuffer(_globals.HeapPool.ThreadSafeWrapper, "Baked resource");
		return LoadFromStream<TResource>(stream, source);
	}

	LoadedBakedAsset LoadFromStream<TResource>(PooledHeapMemory<byte> stream, AssetLoadContextDataSource source) where TResource : IResource {
		try {
			if (!_typeToTypeIdMap.TryGetValue(typeof(TResource), out var typeId)) {
				throw new InvalidOperationException($"Could not load {typeof(TResource).Name} resource {source} because of unsupported type ID (this is a bug in TinyFFR).");
			}

			var span = stream.Span;
			if (span.Length < FileHeaderLengthBytes) throw new AssetBakeException("Stream length shorter than expected file header length.");
			if (!span[..BakedAssetStreamStartString.Length].SequenceEqual(BakedAssetStreamStartString)) throw new AssetBakeException("File header corrupt or not a TinyFFR baked asset.");
			if (BinaryPrimitives.ReadInt32LittleEndian(span[BakedAssetStreamStartString.Length..]) != BakedResourceSchemata.VersionMajor) throw new AssetBakeException("Baked asset was made with an incompatible TinyFFR library version.");
			if (_config.RequireStrictAssetBakeSchemaMatch && BinaryPrimitives.ReadInt32LittleEndian(span[(BakedAssetStreamStartString.Length + sizeof(int))..]) != BakedResourceSchemata.VersionMinor) {
				throw new AssetBakeException($"Baked asset was made with an incompatible TinyFFR library version (failed due to {nameof(AssetBakeryConfig.RequireStrictAssetBakeSchemaMatch)} being true).");
			}
			var declaredTypeId = BinaryPrimitives.ReadInt32LittleEndian(span[(BakedAssetStreamStartString.Length + sizeof(int) * 2)..]);
			if (declaredTypeId != typeId) {
				var declaredTypeName = declaredTypeId >= 0 && declaredTypeId < _typeIdToTypeMap.Length ? _typeIdToTypeMap[declaredTypeId].Name : $"<unknown type ID {declaredTypeId}>";
				throw new AssetBakeException($"Baked asset declares itself as being of type '{declaredTypeName}' but was being loaded as a '{typeof(TResource).Name}'.");
			}

			return ReadAssetFromStream(typeof(TResource), stream, FileHeaderLengthBytes, stream.Span.Length, isRootAsset: true);
		}
		catch (Exception e) {
			stream.Dispose();
			throw new AssetBakeException($"Could not load baked {typeof(TResource).Name} {source}.", e);
		}
	}
	
	LoadedBakedAsset ReadAssetFromStream(Type type, PooledHeapMemory<byte> stream, int cursor, int assetEndPoint, bool isRootAsset) {
		var span = stream.Span[cursor..assetEndPoint];

		var result = RentLoadedBakedAsset();
		result.Stream = stream;
		result.Type = type;
		result.IsRootAsset = isRootAsset;

		try {
			while (cursor < assetEndPoint) {
				// Section header
				if (span.Length < SectionStartString.Length || !span[..SectionStartString.Length].SequenceEqual(SectionStartString)) {
					throw new AssetBakeException($"Corrupt file (incomplete section header at byte {cursor}).");
				}
				cursor += SectionStartString.Length;
				span = stream.Span[cursor..assetEndPoint];
			
				// Section name length
				if (span.Length < sizeof(int)) {
					throw new AssetBakeException($"Corrupt file (incomplete section header at byte {cursor}).");
				}
				var expectedSectionNameLength = BinaryPrimitives.ReadInt32LittleEndian(span);
				cursor += sizeof(int);
				span = stream.Span[cursor..assetEndPoint];
			
				// Section name
				if (expectedSectionNameLength <= 0 || expectedSectionNameLength > span.Length) {
					throw new AssetBakeException($"Corrupt file (section header declared section name length of {expectedSectionNameLength} at byte {cursor - sizeof(int)}).");
				}
				var utf16Length = Encoding.UTF8.GetCharCount(span[..expectedSectionNameLength]);
				using var utf16Buffer = _globals.HeapPool.ThreadSafeWrapper.Borrow<char>(utf16Length);
				Encoding.UTF8.GetChars(span[..expectedSectionNameLength], utf16Buffer.Span);
				cursor += expectedSectionNameLength;
				span = stream.Span[cursor..assetEndPoint];
			
				// Type ID
				if (span.Length < sizeof(int)) {
					throw new AssetBakeException($"Corrupt file (section header ended before declaring type ID at byte {cursor}).");
				}
				var typeId = BinaryPrimitives.ReadInt32LittleEndian(span);
				cursor += sizeof(int);
				span = stream.Span[cursor..assetEndPoint];
				
				// Data
				if (span.Length < sizeof(int)) {
					throw new AssetBakeException($"Corrupt file (section header ended before declaring data length at byte {cursor}).");
				}
				var dataLength = BinaryPrimitives.ReadInt32LittleEndian(span);
				cursor += sizeof(int);
				span = stream.Span[cursor..assetEndPoint];
				
				if (dataLength < 0 || dataLength > span.Length) {
					throw new AssetBakeException($"Corrupt file (section header indicated data length ({dataLength}) longer than the remainder of the stream ({span.Length}) at byte {cursor}).");
				}
				
				if (typeId < 0 || typeId >= _typeIdToTypeMap.Length) {
					if (_config.RequireStrictAssetBakeSchemaMatch) {
						throw new AssetBakeException(
							$"Baked asset declares embedded data value of type '{typeId}' at byte {cursor - sizeof(int) * 2}) which is unknown to this version of TinyFFR " +
							$"(failed due to {nameof(AssetBakeryConfig.RequireStrictAssetBakeSchemaMatch)} being true)."
						);
					}
				}
				else {
					var sectionType = _typeIdToTypeMap[typeId];
					LoadedBakedAsset? subAsset = null; 
					if (sectionType.IsAssignableTo(typeof(IResource))) {
						subAsset = ReadAssetFromStream(sectionType, stream, cursor, cursor + dataLength, isRootAsset: false);
					}
					result.Sections.Add(utf16Buffer.Span, new BakedAssetStreamSection(sectionType, cursor, dataLength, subAsset));
				}
				
				cursor += dataLength;
				span = stream.Span[cursor..assetEndPoint];
			}
		}
		catch {
			lock (_loadedAssetPoolLock) {
				ReturnAssetTreeToPool(this, result);
			}
			throw;
		}
		
		return result;
	}
	
	static TResult ExecuteLoad<TAsset, TResult>(AssetLoadContext ctx, in AssetLoadConfig cfg) where TAsset : IResource where TResult : struct, IResource<TResult> {
		ctx.AssetData = ctx.Self.Load<TAsset>(ctx.Source);
		return ((delegate* managed<AssetLoadContext, TResult>) cfg.Callback)(ctx);
	}

	WorkerJobSyncHelper<LocalAssetBakery, AssetLoadContext, AssetLoadConfig>.WorkerJobSyncContextWrapper CreateLoadContextWrapper<TThis>(TThis @this, ReadOnlySpan<char> nameOverride) where TThis : class {
		var ctxWrapper = _loadSyncHelper.CreateContextWrapper();
		ctxWrapper.Context.SetName(nameOverride);
		ctxWrapper.Context.This = @this;
		return ctxWrapper;
	}

	public TResult Load<TAsset, TResult, TThis>(TThis @this, ReadOnlySpan<char> bakedAssetFilePath, ReadOnlySpan<char> nameOverride, delegate* managed<AssetLoadContext, TResult> callback) where TAsset : IResource where TResult : struct, IResource<TResult> where TThis : class {
		var ctxWrapper = CreateLoadContextWrapper(@this, nameOverride);
		ctxWrapper.Context.Source.SetAsFilePath(bakedAssetFilePath, ctxWrapper.Context.HeapPool);
		return ctxWrapper.DispatchResourceReturningSynchronousOperation(&ExecuteLoad<TAsset, TResult>, new AssetLoadConfig { Callback = callback });
	}

	public TinyFfrAsyncOperation<TResult> LoadAsync<TAsset, TResult, TThis>(TThis @this, ReadOnlySpan<char> bakedAssetFilePath, ReadOnlySpan<char> nameOverride, delegate* managed<AssetLoadContext, TResult> callback) where TAsset : IResource where TResult : struct, IResource<TResult> where TThis : class {
		var ctxWrapper = CreateLoadContextWrapper(@this, nameOverride);
		ctxWrapper.Context.Source.SetAsFilePath(bakedAssetFilePath, ctxWrapper.Context.HeapPool);
		return ctxWrapper.DispatchResourceReturningAsynchronousOperation(&ExecuteLoad<TAsset, TResult>, new AssetLoadConfig { Callback = callback });
	}

	public TinyFfrAsyncOperation<TWrapper> LoadWrappedAsync<TAsset, TResult, TWrapper, TThis>(TThis @this, ReadOnlySpan<char> bakedAssetFilePath, ReadOnlySpan<char> nameOverride, delegate* managed<AssetLoadContext, TResult> callback) where TAsset : IResource where TResult : struct, IResource<TResult> where TWrapper : IResourceWrapper<TWrapper, TResult> where TThis : class {
		var ctxWrapper = CreateLoadContextWrapper(@this, nameOverride);
		ctxWrapper.Context.Source.SetAsFilePath(bakedAssetFilePath, ctxWrapper.Context.HeapPool);
		return ctxWrapper.DispatchWrappedResourceReturningAsynchronousOperation<TResult, TWrapper>(&ExecuteLoad<TAsset, TResult>, new AssetLoadConfig { Callback = callback });
	}

	public TResult Load<TAsset, TResult, TThis>(TThis @this, ReadOnlySpan<byte> bakedAssetData, ReadOnlySpan<char> nameOverride, delegate* managed<AssetLoadContext, TResult> callback) where TAsset : IResource where TResult : struct, IResource<TResult> where TThis : class {
		LocalAssetLoader.ThrowIfAssetDataIsEmpty(bakedAssetData, nameof(bakedAssetData));
		var ctxWrapper = CreateLoadContextWrapper(@this, nameOverride);
		fixed (byte* dataPtr = bakedAssetData) {
			ctxWrapper.Context.Source.SetAsBorrowedReference(dataPtr, bakedAssetData.Length, default, ctxWrapper.Context.HeapPool);
			return ctxWrapper.DispatchResourceReturningSynchronousOperation(&ExecuteLoad<TAsset, TResult>, new AssetLoadConfig { Callback = callback });
		}
	}

	public TinyFfrAsyncOperation<TResult> LoadAsync<TAsset, TResult, TThis>(TThis @this, ReadOnlySpan<byte> bakedAssetData, ReadOnlySpan<char> nameOverride, delegate* managed<AssetLoadContext, TResult> callback) where TAsset : IResource where TResult : struct, IResource<TResult> where TThis : class {
		LocalAssetLoader.ThrowIfAssetDataIsEmpty(bakedAssetData, nameof(bakedAssetData));
		var ctxWrapper = CreateLoadContextWrapper(@this, nameOverride);
		ctxWrapper.Context.Source.SetAsOwnedBinarySpan(bakedAssetData, default, ctxWrapper.Context.HeapPool);
		return ctxWrapper.DispatchResourceReturningAsynchronousOperation(&ExecuteLoad<TAsset, TResult>, new AssetLoadConfig { Callback = callback });
	}

	public TinyFfrAsyncOperation<TWrapper> LoadWrappedAsync<TAsset, TResult, TWrapper, TThis>(TThis @this, ReadOnlySpan<byte> bakedAssetData, ReadOnlySpan<char> nameOverride, delegate* managed<AssetLoadContext, TResult> callback) where TAsset : IResource where TResult : struct, IResource<TResult> where TWrapper : IResourceWrapper<TWrapper, TResult> where TThis : class {
		LocalAssetLoader.ThrowIfAssetDataIsEmpty(bakedAssetData, nameof(bakedAssetData));
		var ctxWrapper = CreateLoadContextWrapper(@this, nameOverride);
		ctxWrapper.Context.Source.SetAsOwnedBinarySpan(bakedAssetData, default, ctxWrapper.Context.HeapPool);
		return ctxWrapper.DispatchWrappedResourceReturningAsynchronousOperation<TResult, TWrapper>(&ExecuteLoad<TAsset, TResult>, new AssetLoadConfig { Callback = callback });
	}
	#endregion
	
	public void ClearBakeryMemory() {
		_resourcesReadyForBaking.Clear(invokeCacheEvictionCallbackOnAllContainedValues: true);
	}

	static void CacheEvictionCallback(object? @this, ResourceStub key, BakedData value) {
		value.Buffer.Dispose();
		var self = (LocalAssetBakery) @this!;
		self._pendingFinalizers.Remove(key);
		self.RemoveReferencesOwnedBy(key);
	}
	
	void ThrowIfThisIsDisposedOrDisabled() {
		ThrowIfThisIsDisposed();
		ThrowIfThisIsDisabled();
	}
	void ThrowIfThisIsDisabled() {
		if (!Enabled) throw new InvalidOperationException("Attempted resource bake on disabled bakery (this is a bug in TinyFFR).");
	}
	void ThrowIfThisIsDisposed() => ObjectDisposedException.ThrowIf(_isDisposed, this);

	public void Dispose() {
		try {
			if (_isDisposed) return;
			Enabled = false;
			foreach (var val in _inProgressResources.Values) {
				val.Buffer.Dispose();
			}
			_inProgressResources.Dispose();
			_resourcesReadyForBaking.Dispose(invokeCacheEvictionCallbackOnAllContainedValues: true);
			_pendingFinalizers.Dispose();
			_references.Dispose();
			_poolIndexMap.Dispose();
			_poolWorkQueue.Dispose();
			_poolTextures.Dispose();
			_poolMaterials.Dispose();
			_poolMeshes.Dispose();
			_poolModels.Dispose();
			_poolAnimationTables.Dispose();
			_poolFonts.Dispose();
			_poolBackdropTextures.Dispose();
			lock (_loadedAssetPoolLock) {
				_loadedAssetPool.Dispose(invokeDisposeOnEachItemBeforeRelease: false);
			}
			_loadSyncHelper.Dispose();
		}
		finally {
			_isDisposed = true;
		}
	}
}