// Created on 2024-09-27 by Ben Bowen
// (c) Egodystonic / TinyFFR 2024

using Egodystonic.TinyFFR.Assets.Local;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Resources;
using Egodystonic.TinyFFR.Resources.Memory;
using System;
using System.Buffers;
using System.Globalization;
using Egodystonic.TinyFFR.Assets.Baking;
using Egodystonic.TinyFFR.Threading;

namespace Egodystonic.TinyFFR.Factory.Local;

sealed class LocalFactoryGlobalObjectGroup {
	readonly ArrayPoolBackedMap<ResourceIdent, ManagedStringPool.RentedStringHandle> _resourceNameMap;
	readonly DeferredRef<LocalResourceGroupImplProvider> _resourceGroupProvider;
	readonly DeferredRef<LocalAssetBakery> _bakery;
	readonly LocalTinyFfrFactory _factory;
	readonly CooperativeThreadPool _threadPool;

	public IResourceDependencyTracker DependencyTracker { get; }
	public ManagedStringPool StringPool { get; }
	public HeapPool HeapPool { get; }
	public LocalResourceGroupImplProvider ResourceGroupProvider => _resourceGroupProvider;
	public LocalAssetBakery Bakery => _bakery;
	public bool InEnhancedSecurityEnvironment { get; }
	public bool InHeadlessEnvironment { get; }
	public bool InBrowserEnvironment { get; }
	public bool PrimaryThreadStallingSupported => !InBrowserEnvironment;
	public bool CompressedTexturesMustBeBlockAligned => InBrowserEnvironment;

	public IJobExecutionFacade SynchronousWorkScheduler => IJobExecutionFacade.Synchronous;
	public IJobExecutionFacade ThreadPoolWorkScheduler => _threadPool;
	public IPrimaryThreadDispatcher PrimaryThreadDispatcher => _threadPool;

	public LocalFactoryGlobalObjectGroup(LocalTinyFfrFactory factory, CooperativeThreadPool threadPool, ArrayPoolBackedMap<ResourceIdent, ManagedStringPool.RentedStringHandle> resourceNameMap, IResourceDependencyTracker dependencyTracker, ManagedStringPool stringPool, HeapPool heapPool, DeferredRef<LocalResourceGroupImplProvider> resourceGroupProviderRef, DeferredRef<LocalAssetBakery> bakeryRef, bool inEnhancedSecurityEnvironment, bool inHeadlessEnvironment, bool inBrowserEnvironment) {
		ArgumentNullException.ThrowIfNull(factory);
		ArgumentNullException.ThrowIfNull(threadPool);
		ArgumentNullException.ThrowIfNull(resourceNameMap);
		ArgumentNullException.ThrowIfNull(dependencyTracker);
		ArgumentNullException.ThrowIfNull(stringPool);
		ArgumentNullException.ThrowIfNull(heapPool);
		ArgumentNullException.ThrowIfNull(resourceGroupProviderRef);

		_factory = factory;
		_threadPool = threadPool;
		_resourceNameMap = resourceNameMap;
		DependencyTracker = dependencyTracker;
		StringPool = stringPool;
		HeapPool = heapPool;
		_resourceGroupProvider = resourceGroupProviderRef;
		_bakery = bakeryRef;
		InEnhancedSecurityEnvironment = inEnhancedSecurityEnvironment;
		InHeadlessEnvironment = inHeadlessEnvironment;
		InBrowserEnvironment = inBrowserEnvironment;
	}

	public void StoreResourceNameOrDefaultIfEmpty(ResourceIdent ident, ReadOnlySpan<char> name, ReadOnlySpan<char> fallbackStart) {
		const int DefaultOverrideNameStackBufferLengthAddition = 20;

		if (!name.IsEmpty) {
			_resourceNameMap.Add(ident, StringPool.RentAndCopy(name));		
			return;
		}

		Span<char> tempNameSpace = stackalloc char[fallbackStart.Length + DefaultOverrideNameStackBufferLengthAddition];
		fallbackStart.CopyTo(tempNameSpace);
		tempNameSpace[fallbackStart.Length] = ' ';
		if (!ident.RawResourceHandle.TryFormat(tempNameSpace[(fallbackStart.Length + 1)..], out var resHandleCharCount, "X", CultureInfo.InvariantCulture)) return;
		_resourceNameMap.Add(ident, StringPool.RentAndCopy(tempNameSpace[..(fallbackStart.Length + 1 + resHandleCharCount)]));
	}

	public void StoreResourceNameIfNotEmpty(ResourceIdent ident, ReadOnlySpan<char> name) {
		if (name.IsEmpty) return;
		_resourceNameMap.Add(ident, StringPool.RentAndCopy(name));
	}
	
	public void StoreMandatoryResourceName(ResourceIdent ident, ReadOnlySpan<char> name) {
		if (name.IsEmpty) throw new ArgumentException($"Name for {ident} is mandatory (can not be empty)!", nameof(name));
		_resourceNameMap.Add(ident, StringPool.RentAndCopy(name));
	}

	public ReadOnlySpan<char> GetResourceName(ResourceIdent ident, ReadOnlySpan<char> fallback) {
		return _resourceNameMap.TryGetValue(ident, out var handle) ? handle.AsSpan : fallback;
	}
	public ReadOnlySpan<char> GetMandatoryResourceName(ResourceIdent ident) {
		return _resourceNameMap[ident].AsSpan;
	}

	public int CopyResourceName(ResourceIdent ident, ReadOnlySpan<char> fallback, Span<char> dest) {
		var span = GetResourceName(ident, fallback);
		span.CopyTo(dest);
		return span.Length;
	}
	public int CopyMandatoryResourceName(ResourceIdent ident, Span<char> dest) {
		var span = GetMandatoryResourceName(ident);
		span.CopyTo(dest);
		return span.Length;
	}

	public void DisposeResourceNameIfExists(ResourceIdent ident) {
		if (!_resourceNameMap.Remove(ident, out var handle)) return;
		StringPool.Return(handle);
	}

	public void ReplaceResourceName(ResourceIdent ident, ReadOnlySpan<char> newName) {
		DisposeResourceNameIfExists(ident);
		StoreResourceNameIfNotEmpty(ident, newName);
	}
	
	public TResource? FindResourceByName<TResource, TEnumerable>(IResourceImplProvider<TResource> requestingImplProvider, TEnumerable resourceHandles, ReadOnlySpan<char> name, bool allowPartialMatch, StringComparison comparisonType) where TResource : struct, IResource<TResource> where TEnumerable : IEnumerable<ResourceHandle<TResource>> {
		foreach (var handle in resourceHandles) {
			if (!_resourceNameMap.TryGetValue(handle.Ident, out var nameBuffer)) continue;
			var isMatch = allowPartialMatch switch {
				true => nameBuffer.AsSpan.Contains(name, comparisonType),
				false => nameBuffer.AsSpan.Equals(name, comparisonType)
			};
			if (isMatch) return TResource.CreateFromHandleAndImpl(handle, requestingImplProvider);
		}
		return null;
	}

	public TemporaryLoadSpaceBuffer CreateGpuHoldingBufferAndCopyData<T>(ReadOnlySpan<T> data) where T : unmanaged => LocalNativeUtils.CreateGpuHoldingBufferAndCopyData(_factory, data);
	public TemporaryLoadSpaceBuffer CreateGpuHoldingBuffer<T>(int numElements) where T : unmanaged => LocalNativeUtils.CreateGpuHoldingBuffer<T>(_factory, numElements);
	public TemporaryLoadSpaceBuffer CreateGpuHoldingBuffer(int sizeBytes) => LocalNativeUtils.CreateGpuHoldingBuffer(_factory, sizeBytes);
	public unsafe TemporaryLoadSpaceBuffer CreateGpuHoldingBuffer(int sizeBytes, delegate* managed<nuint, Span<byte>, void> readbackFunc) => LocalNativeUtils.CreateGpuHoldingBuffer(_factory, sizeBytes, readbackFunc);
	public void ReleaseGpuHoldingBufferWithoutGpuSubmission(nuint bufferId) => LocalNativeUtils.DeallocateRentedBuffer(bufferId);
	
	public void ExecutePendingCooperativePrimaryThreadJobs(TimeSpan? maxExecutionTime) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		((IPrimaryThreadDispatcher) _threadPool).ExecutePendingCooperativeJobs(maxExecutionTime);
	}
}