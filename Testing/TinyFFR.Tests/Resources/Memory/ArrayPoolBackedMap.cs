// Created on 2024-11-26 by Ben Bowen
// (c) Egodystonic / TinyFFR 2024

using System.Collections.Concurrent;
using System.Reflection;
using System.Threading;

namespace Egodystonic.TinyFFR.Resources.Memory;

[TestFixture]
class ArrayPoolBackedMapTest {
	const int NumValues = 1000;
	ArrayPoolBackedMap<int, int> _map = null!;

	[SetUp]
	public void SetUpTest() {
		_map = new();
		for (var i = 0; i < NumValues; ++i) _map.Add(i, i * 2);
	}

	[TearDown]
	public void TearDownTest() {
		_map.Dispose();
	}

	[Test]
	public void ShouldCorrectlyEnumerate() {
		var keys = new List<int>();
		var values = new List<int>();
		
		foreach (var kvp in _map) {
			keys.Add(kvp.Key);
			values.Add(kvp.Value);
		}

		Assert.AreEqual(NumValues, keys.Count);
		Assert.AreEqual(NumValues, values.Count);

		var keyLedger = new bool[NumValues];
		
		for (var i = 0; i < NumValues; ++i) {
			Assert.AreEqual(keys[i] * 2, values[i]);
			keyLedger[keys[i]] = true;
		}

		Assert.IsTrue(keyLedger.All(v => v));
		
		keyLedger = new bool[NumValues];

		for (var i = 0; i < NumValues; ++i) {
			var kvp = _map.GetPairAtIndex(i);
			Assert.AreEqual(kvp.Key * 2, kvp.Value);
			keyLedger[kvp.Key] = true;
		}

		Assert.IsTrue(keyLedger.All(v => v));

		keyLedger = new bool[NumValues];
		foreach (var key in _map.Keys) {
			keyLedger[key] = true;
		}
		Assert.IsTrue(keyLedger.All(v => v));

		keyLedger = new bool[NumValues];
		foreach (var value in _map.Values) {
			keyLedger[value / 2] = true;
		}
		Assert.IsTrue(keyLedger.All(v => v));
	}

	[Test]
	public void ShouldCorrectlySetCount() {
		Assert.AreEqual(NumValues, _map.Count);
		_map.Remove(1);
		Assert.AreEqual(NumValues - 1, _map.Count);
		_map.Remove(1);
		Assert.AreEqual(NumValues - 1, _map.Count);
		_map.Remove(-1);
		Assert.AreEqual(NumValues - 1, _map.Count);
		_map.Remove(2);
		Assert.AreEqual(NumValues - 2, _map.Count);
		_map.Add(NumValues, NumValues * 2);
		Assert.AreEqual(NumValues - 1, _map.Count);
	}

	[Test]
	public void ShouldCorrectlyAddItems() {
		_map.Add(NumValues, NumValues * 2);
		Assert.AreEqual(NumValues * 2, _map[NumValues]);
		_map.Add(new(NumValues + 1, NumValues * 2 + 2));
		Assert.AreEqual(NumValues * 2 + 2, _map[NumValues + 1]);
		_map[2] = 3;
		Assert.AreEqual(3, _map[2]);
	}

	[Test]
	public void ShouldCorrectlyClear() {
		_map.Clear();
		Assert.AreEqual(0, _map.Count);
		var result = 0;
		foreach (var kvp in _map) result += 1;
		Assert.AreEqual(0, result);
		
		_map.Add(1, 2);
		_map.Add(2, 4);
		_map.Add(3, 6);
		_map.Clear();
		Assert.AreEqual(0, _map.Count);
		foreach (var kvp in _map) result += 1;
		Assert.AreEqual(0, result);
	}

	[Test]
	public void ShouldCorrectlyRemove() {
		void AssertItemMissing(int key) {
			Assert.IsFalse(_map.ContainsKey(key));
			Assert.IsTrue(_map.All(kvp => kvp.Key != key));
		}

		Assert.IsTrue(_map.Remove(3));
		Assert.AreEqual(NumValues - 1, _map.Count);
		AssertItemMissing(3);
		Assert.IsFalse(_map.Remove(3));
		Assert.AreEqual(NumValues - 1, _map.Count);
		Assert.IsTrue(_map.Remove(new KeyValuePair<int, int>(4, 8)));
		Assert.AreEqual(NumValues - 2, _map.Count);
		AssertItemMissing(4);
		Assert.IsFalse(_map.Remove(new KeyValuePair<int, int>(4, 8)));
		Assert.IsFalse(_map.Remove(new KeyValuePair<int, int>(5, 8)));
		Assert.AreEqual(10, _map[5]);
	}

	[Test]
	public void ShouldCorrectlyRetrieveValues() {
		Assert.IsTrue(_map.TryGetValue(3, out var v));
		Assert.AreEqual(6, v);
		Assert.IsFalse(_map.TryGetValue(-1, out v));
		Assert.AreEqual(6, _map[3]);
	}

	[Test]
	public void ShouldCorrectlyCopy() {
		var tooSmall = new KeyValuePair<int, int>[NumValues - 1];
		var bigEnough = new KeyValuePair<int, int>[NumValues + 1];

		Assert.Catch(() => _map.CopyTo(tooSmall, 0));
		Assert.Catch(() => _map.CopyTo(bigEnough, 2));
		Assert.Catch(() => _map.CopyTo(bigEnough, -1));
		_map.CopyTo(bigEnough, 1);
		Assert.AreEqual(default(KeyValuePair<int, int>), bigEnough[0]);

		var keyLedger = new bool[NumValues];

		for (var i = 0; i < NumValues; ++i) {
			var kvp = bigEnough[i + 1];
			Assert.AreEqual(kvp.Key * 2, kvp.Value);
			keyLedger[kvp.Key] = true;
		}
		Assert.IsTrue(keyLedger.All(v => v));

		var intArr = new int[NumValues];

		Assert.Catch(() => _map.CopyKeysTo(intArr[1..]));
		_map.CopyKeysTo(intArr);
		keyLedger = new bool[NumValues];
		for (var i = 0; i < NumValues; ++i) {
			keyLedger[intArr[i]] = true;
		}
		Assert.IsTrue(keyLedger.All(v => v));

		Assert.Catch(() => _map.CopyValuesTo(intArr[1..]));
		_map.CopyValuesTo(intArr);
		keyLedger = new bool[NumValues];
		for (var i = 0; i < NumValues; ++i) {
			keyLedger[intArr[i] / 2] = true;
		}
		Assert.IsTrue(keyLedger.All(v => v));
	}

	[Test]
	public void ShouldCorrectlyDetermineContains() {
		Assert.AreEqual(true, _map.ContainsKey(0));
		Assert.AreEqual(true, _map.ContainsKey(NumValues - 1));
		Assert.AreEqual(true, _map.Contains(new(4, 8)));
		Assert.AreEqual(false, _map.ContainsKey(-1));
		Assert.AreEqual(false, _map.Contains(new(4, 7)));
	}

	[Test]
	public void ShouldCorrectlyAddRange() {
		_map.AddRange(new KeyValuePair<int, int>[] { new(NumValues, 1), new(NumValues + 1, 2) }.AsSpan());
		_map.AddRange(Enumerable.Range(NumValues + 2, 10).Select(i => new KeyValuePair<int, int>(i, -i)));
		_map.AddRange(new[] { new KeyValuePair<int, int>(-1, 7) });
		Assert.AreEqual(NumValues + 13, _map.Count);
		Assert.AreEqual(1, _map[NumValues]);
		Assert.AreEqual(2, _map[NumValues + 1]);
		Assert.AreEqual(-(NumValues + 11), _map[NumValues + 11]);
		Assert.AreEqual(7, _map[-1]);
	}

	[Test]
	public void AddRangeShouldThrowOnDuplicateKeys() {
		Assert.Throws<ArgumentException>(() => _map.AddRange(new KeyValuePair<int, int>[] { new(-5, 0), new(3, 0) }.AsSpan()));
		Assert.AreEqual(true, _map.ContainsKey(-5));
		Assert.AreEqual(NumValues + 1, _map.Count);

		Assert.Throws<ArgumentException>(() => _map.AddRange(new List<KeyValuePair<int, int>> { new(-6, 0), new(-6, 1) }));
		Assert.Throws<ArgumentException>(() => _map.AddRange((IEnumerable<KeyValuePair<int, int>>) _map));
	}

	[Test]
	public void ClearShouldZeroReferenceValuesInBuckets() {
		var map = new ArrayPoolBackedMap<int, string>();
		for (var i = 0; i < 100; ++i) map.Add(i, i.ToString());

		map.Clear();
		Assert.AreEqual(0, map.Count);

		var buckets = (Array) typeof(ArrayPoolBackedMap<int, string>).GetField("_buckets", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(map)!;
		var numBuckets = (int) typeof(ArrayPoolBackedMap<int, string>).GetField("_numBuckets", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(map)!;
		var backingArrayField = typeof(ArrayPoolBackedVector<KeyValuePair<int, string>>).GetField("_backingArray", BindingFlags.NonPublic | BindingFlags.Instance)!;
		for (var b = 0; b < numBuckets; ++b) {
			var backingArray = (KeyValuePair<int, string>[]) backingArrayField.GetValue(buckets.GetValue(b))!;
			foreach (var kvp in backingArray) Assert.IsNull(kvp.Value, $"Bucket {b} still holds a stale value.");
		}
		map.Dispose();
	}

	[Test]
	public void ClearingAnEmptyMapShouldLeaveItUsable() {
		var map = new ArrayPoolBackedMap<int, int>();
		map.Clear();
		map.Clear();
		map.Clear();
		map.Add(1, 2);
		Assert.AreEqual(2, map[1]);
		map.Dispose();
	}

	readonly record struct ConcurrentStressKey(int Value);

	[Test]
	public void MapsGrownAndDisposedConcurrentlyOnDifferentThreadsShouldNotCorruptEachOther() {
		const int ThreadCount = 8;
		const int IterationsPerThread = 400;
		const int EntriesPerMap = 300;
		var failures = new ConcurrentQueue<string>();
		using var startBarrier = new Barrier(ThreadCount);

		var threads = new Thread[ThreadCount];
		for (var t = 0; t < ThreadCount; ++t) {
			var threadIndex = t;
			threads[t] = new Thread(() => {
				startBarrier.SignalAndWait();
				for (var iteration = 0; iteration < IterationsPerThread; ++iteration) {
					try {
						var map = new ArrayPoolBackedMap<ConcurrentStressKey, int>();
						for (var i = 0; i < EntriesPerMap; ++i) map.Add(new ConcurrentStressKey(i), i * 3 + threadIndex);
						if (map.Count != EntriesPerMap) failures.Enqueue($"Thread {threadIndex} iteration {iteration}: count was {map.Count}.");
						for (var i = 0; i < EntriesPerMap; ++i) {
							if (!map.TryGetValue(new ConcurrentStressKey(i), out var value) || value != i * 3 + threadIndex) {
								failures.Enqueue($"Thread {threadIndex} iteration {iteration}: entry {i} was missing or wrong.");
								break;
							}
						}
						map.ClearAndShrinkToInitialBucketCount();
						map.Dispose();
					}
					catch (Exception e) {
						failures.Enqueue($"Thread {threadIndex} iteration {iteration}: {e.GetType().Name}: {e.Message}");
					}
				}
			});
			threads[t].Start();
		}
		foreach (var thread in threads) thread.Join();

		Assert.IsEmpty(failures, $"{failures.Count} failure(s), first: {failures.FirstOrDefault()}");
	}
}
