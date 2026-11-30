// Created on 2024-09-27 by Ben Bowen
// (c) Egodystonic / TinyFFR 2024

using System.Threading;

namespace Egodystonic.TinyFFR.Resources.Memory;

sealed unsafe class ArrayPoolBackedObjectPool<T> : IDisposable {
	readonly delegate* managed<T> _newItemCreationFunc;
	readonly ArrayPoolBackedVector<T> _pool;

	public ArrayPoolBackedObjectPool(delegate*<T> newItemCreationFunc, int initialPoolCount = ArrayPoolBackedVector<T>.DefaultInitialCapacity) {
		if (initialPoolCount < 0) throw new ArgumentOutOfRangeException(nameof(initialPoolCount), initialPoolCount, $"Must be a positive value (or 0).");
		_newItemCreationFunc = newItemCreationFunc;
		_pool = new ArrayPoolBackedVector<T>(Math.Max(initialPoolCount * 2, ArrayPoolBackedVector<T>.DefaultInitialCapacity));
		for (var i = 0; i < initialPoolCount; ++i) _pool.Add(_newItemCreationFunc());
	}

	public T Rent() {
		if (_pool.TryRemoveLast(out var result)) return result;
		return _newItemCreationFunc();
	}

	public void Return(T item) {
		_pool.Add(item);
	}

	public void ReleasePooledObjects(bool invokeDisposeOnEachItemBeforeRelease) {
		if (invokeDisposeOnEachItemBeforeRelease) {
			foreach (var item in _pool) {
				(item as IDisposable)?.Dispose();
			}
		}
		_pool.Clear();
	}

	void IDisposable.Dispose() => Dispose(false);
	public void Dispose(bool invokeDisposeOnEachItemBeforeRelease) {
		ReleasePooledObjects(invokeDisposeOnEachItemBeforeRelease);
		_pool.Dispose();
	}
}

sealed unsafe class ArrayPoolBackedObjectPool<T, TArg> : IDisposable {
	readonly delegate* managed<TArg, T> _newItemCreationFunc;
	readonly TArg _arg;
	readonly ArrayPoolBackedVector<T> _pool;

	public ArrayPoolBackedObjectPool(delegate*<TArg, T> newItemCreationFunc, TArg arg, int initialPoolCount = ArrayPoolBackedVector<T>.DefaultInitialCapacity) {
		if (initialPoolCount < 0) throw new ArgumentOutOfRangeException(nameof(initialPoolCount), initialPoolCount, $"Must be a positive value (or 0).");
		_newItemCreationFunc = newItemCreationFunc;
		_pool = new ArrayPoolBackedVector<T>(Math.Max(initialPoolCount * 2, ArrayPoolBackedVector<T>.DefaultInitialCapacity));
		_arg = arg;
		for (var i = 0; i < initialPoolCount; ++i) _pool.Add(_newItemCreationFunc(arg));
	}

	public T Rent() {
		if (_pool.TryRemoveLast(out var result)) return result;
		return _newItemCreationFunc(_arg);
	}

	public void Return(T item) {
		_pool.Add(item);
	}
	
	public void ReleasePooledObjects(bool invokeDisposeOnEachItemBeforeRelease) {
		if (invokeDisposeOnEachItemBeforeRelease) {
			foreach (var item in _pool) {
				(item as IDisposable)?.Dispose();
			}
		}
		_pool.Clear();
	}

	void IDisposable.Dispose() => Dispose(false); 
	public void Dispose(bool invokeDisposeOnEachItemBeforeRelease) {
		ReleasePooledObjects(invokeDisposeOnEachItemBeforeRelease);
		_pool.Dispose();
	}
}

sealed unsafe class VectorPool<T> : IDisposable {
	readonly ArrayPoolBackedObjectPool<ArrayPoolBackedVector<T>> _objectPool;

	public VectorPool(int initialPoolCount = ArrayPoolBackedVector<VectorPool<T>>.DefaultInitialCapacity) : this(&CreateNewVector, initialPoolCount) { }

	public VectorPool(delegate*<ArrayPoolBackedVector<T>> newItemCreationFunc, int initialPoolCount = ArrayPoolBackedVector<VectorPool<T>>.DefaultInitialCapacity) {
		_objectPool = new(newItemCreationFunc, initialPoolCount);
	}

	static ArrayPoolBackedVector<T> CreateNewVector() => new();

	public ArrayPoolBackedVector<T> Rent() => _objectPool.Rent();

	public void Return(ArrayPoolBackedVector<T> item) {
		item.ClearAndShrinkToInitialCapacity();
		_objectPool.Return(item);
	}

	public void ReleaseAllPooledMemory() => _objectPool.ReleasePooledObjects(invokeDisposeOnEachItemBeforeRelease: true);

	public void Dispose() => _objectPool.Dispose(invokeDisposeOnEachItemBeforeRelease: true);
}

sealed unsafe class ThreadSafeVectorPool<T> : IDisposable, IReleasablePool {
	public static ThreadSafeVectorPool<T> Shared { get; } = CreateSharedInstance();

	readonly Lock _lock = new();
	readonly VectorPool<T> _pool;

	public int ReleaseOrder => TinyFfrArrayPool.ObjectPoolReleaseOrder;

	static ThreadSafeVectorPool<T> CreateSharedInstance() {
		var result = new ThreadSafeVectorPool<T>();
		TinyFfrArrayPool.Register(result);
		return result;
	}

	public ThreadSafeVectorPool(int initialPoolCount = ArrayPoolBackedVector<VectorPool<T>>.DefaultInitialCapacity) {
		_pool = new(initialPoolCount);
	}

	public ThreadSafeVectorPool(delegate*<ArrayPoolBackedVector<T>> newItemCreationFunc, int initialPoolCount = ArrayPoolBackedVector<VectorPool<T>>.DefaultInitialCapacity) {
		_pool = new(newItemCreationFunc, initialPoolCount);
	}

	public ArrayPoolBackedVector<T> Rent() {
		lock (_lock) return _pool.Rent();
	}

	public void RentInto(Span<ArrayPoolBackedVector<T>> destination) {
		lock (_lock) {
			for (var i = 0; i < destination.Length; ++i) destination[i] = _pool.Rent();
		}
	}

	public void Return(ArrayPoolBackedVector<T> item) {
		lock (_lock) _pool.Return(item);
	}

	public void ReturnFrom(ReadOnlySpan<ArrayPoolBackedVector<T>> items) {
		lock (_lock) {
			for (var i = 0; i < items.Length; ++i) _pool.Return(items[i]);
		}
	}

	public void ReleaseAllPooledMemory() {
		lock (_lock) _pool.ReleaseAllPooledMemory();
	}

	public void Dispose() {
		lock (_lock) _pool.Dispose();
	}
}

sealed unsafe class MapPool<TKey, TValue> : IDisposable {
	readonly ArrayPoolBackedObjectPool<ArrayPoolBackedMap<TKey, TValue>> _objectPool;

	public MapPool(int initialPoolCount = ArrayPoolBackedVector<MapPool<TKey, TValue>>.DefaultInitialCapacity) : this(&CreateNewMap, initialPoolCount) { }

	public MapPool(delegate*<ArrayPoolBackedMap<TKey, TValue>> newItemCreationFunc, int initialPoolCount = ArrayPoolBackedVector<MapPool<TKey, TValue>>.DefaultInitialCapacity) {
		_objectPool = new(newItemCreationFunc, initialPoolCount);
	}

	static ArrayPoolBackedMap<TKey, TValue> CreateNewMap() => new();

	public ArrayPoolBackedMap<TKey, TValue> Rent() => _objectPool.Rent();

	public void Return(ArrayPoolBackedMap<TKey, TValue> item) {
		item.ClearAndShrinkToInitialBucketCount();
		_objectPool.Return(item);
	}

	public void Dispose() => _objectPool.Dispose(invokeDisposeOnEachItemBeforeRelease: true);
}

sealed unsafe class StringKeyMapPool<TValue> : IDisposable {
	readonly ArrayPoolBackedObjectPool<ArrayPoolBackedStringKeyMap<TValue>> _objectPool;

	public StringKeyMapPool(int initialPoolCount = ArrayPoolBackedVector<StringKeyMapPool<TValue>>.DefaultInitialCapacity) : this(&CreateNewMap, initialPoolCount) { }

	public StringKeyMapPool(delegate*<ArrayPoolBackedStringKeyMap<TValue>> newItemCreationFunc, int initialPoolCount = ArrayPoolBackedVector<StringKeyMapPool<TValue>>.DefaultInitialCapacity) {
		_objectPool = new(newItemCreationFunc, initialPoolCount);
	}

	static ArrayPoolBackedStringKeyMap<TValue> CreateNewMap() => new();

	public ArrayPoolBackedStringKeyMap<TValue> Rent() => _objectPool.Rent();

	public void Return(ArrayPoolBackedStringKeyMap<TValue> item) {
		item.Clear();
		_objectPool.Return(item);
	}

	public void Dispose() => _objectPool.Dispose(invokeDisposeOnEachItemBeforeRelease: true);
}

sealed unsafe class SetPool<T> : IDisposable {
	readonly ArrayPoolBackedObjectPool<ArrayPoolBackedSet<T>> _objectPool;

	public SetPool(int initialPoolCount = ArrayPoolBackedVector<SetPool<T>>.DefaultInitialCapacity) : this(&CreateNewSet, initialPoolCount) { }

	public SetPool(delegate*<ArrayPoolBackedSet<T>> newItemCreationFunc, int initialPoolCount = ArrayPoolBackedVector<SetPool<T>>.DefaultInitialCapacity) {
		_objectPool = new(newItemCreationFunc, initialPoolCount);
	}

	static ArrayPoolBackedSet<T> CreateNewSet() => new();

	public ArrayPoolBackedSet<T> Rent() => _objectPool.Rent();

	public void Return(ArrayPoolBackedSet<T> item) {
		item.ClearAndShrinkToInitialBucketCount();
		_objectPool.Return(item);
	}

	public void Dispose() => _objectPool.Dispose(invokeDisposeOnEachItemBeforeRelease: true);
}