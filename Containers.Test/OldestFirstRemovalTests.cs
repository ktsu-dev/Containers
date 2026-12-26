// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.Containers.Tests;

using Microsoft.VisualStudio.TestTools.UnitTesting;

/// <summary>
/// Evicting from an insertion-ordered map oldest-first, as an LRU or FIFO cache does, must not reindex every
/// remaining entry per removal (ktsu-dev/Containers#101).
/// </summary>
[TestClass]
public class OldestFirstRemovalTests
{
	private const int N = 2000;

	[TestMethod]
	public void InsertionOrderMap_RemovingOldestFirst_IsLinear()
	{
		CountingComparer comparer = new();
		InsertionOrderMap<int, int> map = new(comparer);
		for (int i = 0; i < N; i++)
		{
			map.Add(i, i);
		}

		comparer.Calls = 0;
		for (int i = 0; i < N; i++)
		{
			Assert.IsTrue(map.Remove(i));
		}

		// Reindexing every later entry per removal hashes about N * N / 2 = 2,000,000 times
		Assert.IsLessThan(10 * N, comparer.Calls, $"{comparer.Calls} key hashes to remove {N} keys oldest-first");
		Assert.IsEmpty(map);
	}

	[TestMethod]
	public void InsertionOrderMap_AddNewestRemoveOldest_KeepsEveryEntryReachable()
	{
		InsertionOrderMap<int, string> map = [];
		for (int i = 0; i < 10; i++)
		{
			map.Add(i, $"v{i}");
		}

		// A FIFO cache of 10: each add evicts the oldest
		for (int i = 10; i < 1000; i++)
		{
			map.Add(i, $"v{i}");
			Assert.IsTrue(map.Remove(i - 10));
		}

		int[] expected = [.. Enumerable.Range(990, 10)];
		Assert.AreSequenceEqual(expected, map.Keys);
		Assert.AreSequenceEqual(expected.Select(i => $"v{i}"), map.Values);
		foreach (int key in expected)
		{
			Assert.AreEqual($"v{key}", map[key]);
		}

		Assert.IsFalse(map.ContainsKey(989));
	}

	[TestMethod]
	public void InsertionOrderMap_RemovingFromEitherHalf_KeepsOrderAndLookups()
	{
		InsertionOrderMap<int, string> map = [];
		for (int i = 0; i < 10; i++)
		{
			map.Add(i, $"v{i}");
		}

		Assert.IsTrue(map.Remove(2)); // front half
		Assert.IsTrue(map.Remove(8)); // back half
		Assert.IsTrue(map.Remove(0)); // oldest
		Assert.IsTrue(map.Remove(9)); // newest
		Assert.IsFalse(map.Remove(2));
		map[1] = "one";
		map[42] = "v42";

		int[] keys = [1, 3, 4, 5, 6, 7, 42];
		Assert.AreSequenceEqual(keys, map.Keys);
		Assert.HasCount(keys.Length, map);
		foreach (int key in keys)
		{
			Assert.AreEqual(key == 1 ? "one" : $"v{key}", map[key]);
		}

		KeyValuePair<int, string>[] pairs = new KeyValuePair<int, string>[keys.Length + 1];
		map.CopyTo(pairs, 1);
		Assert.AreSequenceEqual(keys, pairs.Skip(1).Select(p => p.Key));

		int[] keyArray = new int[keys.Length];
		map.Keys.CopyTo(keyArray, 0);
		Assert.AreSequenceEqual(keys, keyArray);

		string[] valueArray = new string[keys.Length];
		map.Values.CopyTo(valueArray, 0);
		Assert.AreSequenceEqual(map.Values, valueArray);
	}

	[TestMethod]
	public void InsertionOrderMap_RemovedValues_AreNotContainedOrRetained()
	{
		InsertionOrderMap<int, object> map = [];
		WeakReference[] references = new WeakReference[8];
		AddValues(map, references);

		// Oldest-first removal leaves vacated slots at the front until they are compacted
		Assert.IsTrue(map.Remove(0));
		Assert.IsTrue(map.Remove(1));
		Assert.IsFalse(map.Values.Contains(null!));

		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();

		Assert.IsFalse(references[0].IsAlive, "the value of the oldest removed key is still referenced");
		Assert.IsFalse(references[1].IsAlive, "the value of the second removed key is still referenced");
		Assert.HasCount(6, map);
	}

	[TestMethod]
	public void InsertionOrderMap_ClearAfterOldestFirstRemoval_StartsEmpty()
	{
		InsertionOrderMap<int, int> map = [];
		for (int i = 0; i < 6; i++)
		{
			map.Add(i, i);
		}

		Assert.IsTrue(map.Remove(0));
		map.Clear();
		map.Add(7, 7);

		Assert.AreSequenceEqual([7], map.Keys);
		Assert.AreEqual(7, map[7]);
	}

	[TestMethod]
	public void ContiguousMap_RemoveWhere_RemovingOldest_IsLinear()
	{
		CountingComparer comparer = new();
		ContiguousMap<int, int> map = new(comparer);
		for (int i = 0; i < N; i++)
		{
			map.Add(i, i);
		}

		comparer.Calls = 0;
		int removed = map.RemoveWhere(pair => pair.Key < N - 10);

		Assert.AreEqual(N - 10, removed);
		Assert.IsLessThan(3 * N, comparer.Calls, $"{comparer.Calls} key hashes to remove {removed} keys");
		Assert.AreSequenceEqual(Enumerable.Range(N - 10, 10), map.Keys);
		Assert.AreSequenceEqual(Enumerable.Range(N - 10, 10), map.AsSpan().ToArray().Select(e => e.Key));
	}

	[TestMethod]
	public void ContiguousMap_RemoveWhere_KeepsOrderAndLookups()
	{
		ContiguousMap<int, string> map = [];
		for (int i = 0; i < 10; i++)
		{
			map.Add(i, $"v{i}");
		}

		int removed = map.RemoveWhere(pair => pair.Key % 3 == 0);

		int[] keys = [1, 2, 4, 5, 7, 8];
		Assert.AreEqual(4, removed);
		Assert.AreSequenceEqual(keys, map.Keys);
		foreach (int key in keys)
		{
			Assert.AreEqual($"v{key}", map[key]);
		}

		Assert.IsFalse(map.ContainsKey(3));
		Assert.IsTrue(map.Remove(5));
		map.Add(3, "again");
		Assert.AreSequenceEqual([1, 2, 4, 7, 8, 3], map.Keys);
	}

	[TestMethod]
	public void ContiguousMap_RemoveWhere_InvalidatesEnumeratorsOnlyWhenItRemoves()
	{
		ContiguousMap<int, int> map = new() { { 1, 1 }, { 2, 2 } };

		using (IEnumerator<KeyValuePair<int, int>> untouched = ((IEnumerable<KeyValuePair<int, int>>)map).GetEnumerator())
		{
			Assert.AreEqual(0, map.RemoveWhere(_ => false));
			Assert.IsTrue(untouched.MoveNext());
		}

		using IEnumerator<KeyValuePair<int, int>> stale = ((IEnumerable<KeyValuePair<int, int>>)map).GetEnumerator();
		Assert.AreEqual(1, map.RemoveWhere(pair => pair.Key == 1));
		Assert.ThrowsExactly<InvalidOperationException>(() => stale.MoveNext());
	}

	[TestMethod]
	public void ContiguousMap_RemoveWhere_WhenThePredicateThrows_KeepsTheUndecidedElements()
	{
		ContiguousMap<int, string> map = [];
		for (int i = 0; i < 6; i++)
		{
			map.Add(i, $"v{i}");
		}

		Assert.ThrowsExactly<InvalidOperationException>(() => map.RemoveWhere(pair =>
			pair.Key == 3 ? throw new InvalidOperationException("boom") : pair.Key % 2 == 0));

		// 0 and 2 were removed before the predicate threw on 3; 3, 4 and 5 were never decided
		int[] keys = [1, 3, 4, 5];
		Assert.AreSequenceEqual(keys, map.Keys);
		Assert.HasCount(keys.Length, map);
		foreach (int key in keys)
		{
			Assert.AreEqual($"v{key}", map[key]);
		}

		Assert.IsFalse(map.ContainsKey(0));
		Assert.IsFalse(map.ContainsKey(2));
	}

	[TestMethod]
	public void ContiguousMap_RemoveWhere_NullPredicate_Throws()
	{
		ContiguousMap<int, int> map = [];
		Assert.ThrowsExactly<ArgumentNullException>(() => map.RemoveWhere(null!));
	}

	private static void AddValues(InsertionOrderMap<int, object> map, WeakReference[] references)
	{
		for (int i = 0; i < references.Length; i++)
		{
			object value = new();
			references[i] = new WeakReference(value);
			map.Add(i, value);
		}
	}

	/// <summary>
	/// Counts how often a map hashes a key, which is how often it looks one up or reindexes one.
	/// </summary>
	private sealed class CountingComparer : IEqualityComparer<int>
	{
		public int Calls { get; set; }

		public bool Equals(int x, int y) => x == y;

		public int GetHashCode(int obj)
		{
			Calls++;
			return obj;
		}
	}
}
