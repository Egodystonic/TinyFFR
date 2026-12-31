// Created on 2026-09-08 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System.Buffers;
using System.Threading;

namespace Egodystonic.TinyFFR.Resources.Memory;

interface IReleasablePool {
	int ReleaseOrder { get; }
	void ReleaseAllPooledMemory();
}

static class TinyFfrArrayPool {
	public const int LargeBufferThresholdBytes = 1024 * 1024;
	public const int MinimumBucketLength = 16;
	public const long UnlimitedLargeBufferRetention = Int64.MaxValue;

	// Object pools must be released before array pools: releasing a pooled object returns its backing array
	// to an array pool, so doing it the other way round would leave those arrays retained after the valve.
	public const int ObjectPoolReleaseOrder = 0;
	public const int ArrayPoolReleaseOrder = 1;

	static readonly Lock _registryLock = new();
	static IReleasablePool[] _registeredPools = new IReleasablePool[16];
	static int _registeredPoolCount;
	static long _maxRetainedLargeBufferBytes = UnlimitedLargeBufferRetention;
	static long _retainedLargeBufferBytes;

	public static long MaxRetainedLargeBufferBytes {
		get => Volatile.Read(ref _maxRetainedLargeBufferBytes);
		set {
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			Volatile.Write(ref _maxRetainedLargeBufferBytes, value);
		}
	}
	public static long RetainedLargeBufferBytes => Volatile.Read(ref _retainedLargeBufferBytes);

	internal static bool TryAddRetainedLargeBufferBytes(long numBytes) {
		if (Interlocked.Add(ref _retainedLargeBufferBytes, numBytes) <= MaxRetainedLargeBufferBytes) return true;
		RemoveRetainedLargeBufferBytes(numBytes);
		return false;
	}
	internal static void RemoveRetainedLargeBufferBytes(long numBytes) => Interlocked.Add(ref _retainedLargeBufferBytes, -numBytes);

	internal static void Register(IReleasablePool pool) {
		lock (_registryLock) {
			if (_registeredPoolCount == _registeredPools.Length) {
				var grown = new IReleasablePool[_registeredPools.Length * 2];
				Array.Copy(_registeredPools, grown, _registeredPoolCount);
				_registeredPools = grown;
			}
			_registeredPools[_registeredPoolCount++] = pool;
		}
	}

	public static void ReleaseAllPooledMemory() {
		lock (_registryLock) {
			for (var order = ObjectPoolReleaseOrder; order <= ArrayPoolReleaseOrder; ++order) {
				for (var i = 0; i < _registeredPoolCount; ++i) {
					if (_registeredPools[i].ReleaseOrder == order) _registeredPools[i].ReleaseAllPooledMemory();
				}
			}
		}
	}
}

// Maintainer's note: This exists because ArrayPool<T>.Shared caches only a bounded number of buffers per
// array-size bucket (s_maxArraysPerPartition, 32, times one partition per core) and silently DISCARDS every
// return beyond that. TinyFFR routinely holds tens of thousands of small buffers rented simultaneously (one
// dependency-tracker set per live resource, each of which rents again for its own buckets), far past that
// ceiling, so the overwhelming majority of returns were being thrown away and re-allocated on the next use
// This pool retains every returned buffer indefinitely instead, freeing them only when ReleaseAllPooledMemory
// is called (which LocalTinyFfrFactory does upon disposal, bounding retention to one factory's lifetime)
// Buffers larger than LargeBufferThresholdBytes are delegated to ArrayPool<T>.Shared, which was measured to
// handle multi-megabyte asset buffers better than we would and whose bounded retention is desirable there;
// unless MaxRetainedLargeBufferBytes is set (according to the factory's MemoryUsageRubric), in which case we
// retain them ourselves up to that total and leave the rest to the GC.
sealed class TinyFfrArrayPool<T> : ArrayPool<T>, IReleasablePool {
	const int MinimumBucketLength = TinyFfrArrayPool.MinimumBucketLength;
	const int MinimumBucketLengthLog2 = 4;
	const int InitialBucketStoreCapacity = 16;
	const int MaxBucketLength = 1 << 30;

	// ReSharper disable StaticMemberInGenericType This is deliberate specialization over T
	static readonly int ElementSizeBytes = Unsafe.SizeOf<T>();
	static readonly int PooledBucketCount = CalculatePooledBucketCount();
	static readonly int MaxPooledLength = PooledBucketCount > 0 ? MinimumBucketLength << (PooledBucketCount - 1) : 0;
	static readonly int TotalBucketCount = GetBucketIndex(MaxBucketLength) + 1;
	static readonly object[] BucketLocks = CreateBucketLocks();
	static readonly T[]?[][] BucketStores = CreateBucketStores();
	static readonly int[] BucketStoreCounts = new int[TotalBucketCount];

	public static readonly new TinyFfrArrayPool<T> Shared = new();

	[ThreadStatic] static T[]?[]? _threadLocalBuffers;
	[ThreadStatic] static int _threadLocalEpoch;
	static int _epoch;
	// ReSharper restore StaticMemberInGenericType

#if DEBUG
	static readonly HashSet<T[]> RentedArrays = new(ReferenceComparer.Instance);

	sealed class ReferenceComparer : IEqualityComparer<T[]> {
		public static readonly ReferenceComparer Instance = new();
		public bool Equals(T[]? x, T[]? y) => ReferenceEquals(x, y);
		public int GetHashCode(T[] obj) => RuntimeHelpers.GetHashCode(obj);
	}
#endif

	TinyFfrArrayPool() => TinyFfrArrayPool.Register(this);

	static int CalculatePooledBucketCount() {
		var result = 0;
		var length = (long) MinimumBucketLength;
		while (length * ElementSizeBytes <= TinyFfrArrayPool.LargeBufferThresholdBytes && length <= Int32.MaxValue) {
			++result;
			length <<= 1;
		}
		return result;
	}

	static object[] CreateBucketLocks() {
		var result = new object[TotalBucketCount];
		for (var i = 0; i < result.Length; ++i) result[i] = new object();
		return result;
	}

	static T[]?[][] CreateBucketStores() {
		var result = new T[TotalBucketCount][][];
		for (var i = 0; i < result.Length; ++i) result[i] = CreateBucketStore(i);
		return result;
	}

	static T[][] CreateBucketStore(int bucketIndex) => new T[bucketIndex < PooledBucketCount ? InitialBucketStoreCapacity : 0][];

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static int GetBucketIndex(int length) => BitOperations.Log2((uint) (length - 1) | (MinimumBucketLength - 1)) - MinimumBucketLengthLog2 + 1;

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	static int GetBucketLength(int bucketIndex) => MinimumBucketLength << bucketIndex;

	static bool IsBucketLength(int length) => length <= MaxBucketLength && length == GetBucketLength(GetBucketIndex(length));

	static T[]?[] GetThreadLocalBuffers() {
		var currentEpoch = Volatile.Read(ref _epoch);
		if (_threadLocalBuffers is not { } buffers || _threadLocalEpoch != currentEpoch) {
			buffers = new T[PooledBucketCount][];
			_threadLocalBuffers = buffers;
			_threadLocalEpoch = currentEpoch;
		}
		return buffers;
	}

	public override T[] Rent(int minimumLength) {
		ArgumentOutOfRangeException.ThrowIfNegative(minimumLength);
		if (minimumLength == 0) return Array.Empty<T>();
		if (minimumLength > MaxPooledLength) return RentLarge(minimumLength);

		var bucketIndex = GetBucketIndex(minimumLength);
		var result = RentFromThreadLocal(bucketIndex) ?? RentFromBucketStore(bucketIndex) ?? new T[GetBucketLength(bucketIndex)];

#if DEBUG
		lock (RentedArrays) {
			if (!RentedArrays.Add(result)) {
				throw new InvalidOperationException($"{nameof(TinyFfrArrayPool<T>)} handed out an array it believes is already rented (this is a bug in TinyFFR).");
			}
		}
#endif

		return result;
	}

	static T[] RentLarge(int minimumLength) {
		var maxRetainedBytes = TinyFfrArrayPool.MaxRetainedLargeBufferBytes;
		if (maxRetainedBytes == TinyFfrArrayPool.UnlimitedLargeBufferRetention) return ArrayPool<T>.Shared.Rent(minimumLength);
		if (minimumLength > MaxBucketLength) return GC.AllocateUninitializedArray<T>(minimumLength);

		var bucketIndex = GetBucketIndex(minimumLength);
		var bucketLength = GetBucketLength(bucketIndex);
		var bucketSizeBytes = (long) bucketLength * ElementSizeBytes;
		if (bucketSizeBytes > maxRetainedBytes) return GC.AllocateUninitializedArray<T>(minimumLength);
		if (RentFromBucketStore(bucketIndex) is not { } result) return GC.AllocateUninitializedArray<T>(bucketLength);

		TinyFfrArrayPool.RemoveRetainedLargeBufferBytes(bucketSizeBytes);
		return result;
	}

	static void ReturnLarge(T[] array, bool clearArray) {
		if (!IsBucketLength(array.Length)) return;
		if (TinyFfrArrayPool.MaxRetainedLargeBufferBytes == TinyFfrArrayPool.UnlimitedLargeBufferRetention) {
			ArrayPool<T>.Shared.Return(array, clearArray);
			return;
		}

		if (!TinyFfrArrayPool.TryAddRetainedLargeBufferBytes((long) array.Length * ElementSizeBytes)) return;
		if (clearArray) Array.Clear(array);
		ReturnToBucketStore(GetBucketIndex(array.Length), array);
	}

	static T[]? RentFromThreadLocal(int bucketIndex) {
		var buffers = GetThreadLocalBuffers();
		var result = buffers[bucketIndex];
		if (result != null) buffers[bucketIndex] = null;
		return result;
	}

	static T[]? RentFromBucketStore(int bucketIndex) {
		lock (BucketLocks[bucketIndex]) {
			var count = BucketStoreCounts[bucketIndex];
			if (count == 0) return null;

			var store = BucketStores[bucketIndex];
			var result = store[--count];
			store[count] = null;
			BucketStoreCounts[bucketIndex] = count;
			return result;
		}
	}

	public override void Return(T[] array, bool clearArray = false) {
		ArgumentNullException.ThrowIfNull(array);
		if (array.Length == 0) return;

		if (array.Length > MaxPooledLength) {
			ReturnLarge(array, clearArray);
			return;
		}

		var bucketIndex = GetBucketIndex(array.Length);
		if (array.Length != GetBucketLength(bucketIndex)) {
#if DEBUG
			throw new ArgumentException($"Array of length {array.Length} can not have been rented from {nameof(TinyFfrArrayPool<T>)}.", nameof(array));
#else
			return;
#endif
		}

#if DEBUG
		lock (RentedArrays) {
			if (!RentedArrays.Remove(array)) {
				throw new ArgumentException($"Array was returned to {nameof(TinyFfrArrayPool<T>)} but was not rented from it, or has already been returned.", nameof(array));
			}
		}
#endif

		if (clearArray) Array.Clear(array);
		if (ReturnToThreadLocal(bucketIndex, array)) return;
		ReturnToBucketStore(bucketIndex, array);
	}

	static bool ReturnToThreadLocal(int bucketIndex, T[] array) {
		var buffers = GetThreadLocalBuffers();
		if (buffers[bucketIndex] != null) return false;
		buffers[bucketIndex] = array;
		return true;
	}

	static void ReturnToBucketStore(int bucketIndex, T[] array) {
		lock (BucketLocks[bucketIndex]) {
			var store = BucketStores[bucketIndex];
			var count = BucketStoreCounts[bucketIndex];

			if (count == store.Length) {
				var grown = new T[Int32.Max(store.Length * 2, InitialBucketStoreCapacity)][];
				Array.Copy(store, grown, count);
				store = grown;
				BucketStores[bucketIndex] = store;
			}

			store[count] = array;
			BucketStoreCounts[bucketIndex] = count + 1;
		}
	}

	public int ReleaseOrder => TinyFfrArrayPool.ArrayPoolReleaseOrder;

	public void ReleaseAllPooledMemory() {
		for (var i = 0; i < TotalBucketCount; ++i) {
			lock (BucketLocks[i]) {
				if (i >= PooledBucketCount) TinyFfrArrayPool.RemoveRetainedLargeBufferBytes((long) GetBucketLength(i) * ElementSizeBytes * BucketStoreCounts[i]);
				BucketStores[i] = CreateBucketStore(i);
				BucketStoreCounts[i] = 0;
			}
		}
		Interlocked.Increment(ref _epoch);
	}

	public override string ToString() => $"TinyFFR Array Pool <{typeof(T).Name}>";
}
