// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.Containers.Test;

using System.Collections.Generic;

using Microsoft.VisualStudio.TestTools.UnitTesting;

/// <summary>
/// Tests that a <c>foreach</c> over the contiguous containers and the ring buffer binds to their public struct
/// enumerators, so it allocates nothing, and that those enumerators keep the modified-during-enumeration checks
/// (ktsu-dev/Containers#134).
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class StructEnumeratorTests
{
	private const int Size = 1000;

	private static long AllocatedBy(Func<long> loop)
	{
		// The first passes JIT the loop and the enumerator; only a warmed-up pass is measured.
		for (int i = 0; i < 3; i++)
		{
			_ = loop();
		}

		long before = GC.GetAllocatedBytesForCurrentThread();
		long sum = loop();
		long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

		Assert.AreNotEqual(0L, sum, "The loop read nothing, so it measured nothing.");
		return allocated;
	}

	private static long SumOf(ContiguousCollection<int> collection)
	{
		long sum = 0;
		foreach (int item in collection)
		{
			sum += item;
		}

		return sum;
	}

	private static long SumOf(ContiguousSet<int> set)
	{
		long sum = 0;
		foreach (int item in set)
		{
			sum += item;
		}

		return sum;
	}

	private static long SumOf(RingBuffer<int> buffer)
	{
		long sum = 0;
		foreach (int item in buffer)
		{
			sum += item;
		}

		return sum;
	}

	private static long SumOf(ContiguousMap<int, int> map)
	{
		long sum = 0;
		foreach (KeyValuePair<int, int> pair in map)
		{
			sum += pair.Key + pair.Value;
		}

		return sum;
	}

	[TestMethod]
	public void ForeachOverContiguousCollection_AllocatesNothing()
	{
		ContiguousCollection<int> collection = [.. Enumerable.Range(1, Size)];
		Assert.AreEqual(0L, AllocatedBy(() => SumOf(collection)));
	}

	[TestMethod]
	public void ForeachOverContiguousSet_AllocatesNothing()
	{
		ContiguousSet<int> set = [.. Enumerable.Range(1, Size)];
		Assert.AreEqual(0L, AllocatedBy(() => SumOf(set)));
	}

	[TestMethod]
	public void ForeachOverRingBuffer_AllocatesNothing()
	{
		RingBuffer<int> buffer = new(Enumerable.Range(1, Size), Size);
		Assert.AreEqual(0L, AllocatedBy(() => SumOf(buffer)));
	}

	[TestMethod]
	public void ForeachOverContiguousMap_AllocatesNothing()
	{
		ContiguousMap<int, int> map = [];
		for (int i = 1; i <= Size; i++)
		{
			map[i] = i * 2;
		}

		Assert.AreEqual(0L, AllocatedBy(() => SumOf(map)));
	}

	[TestMethod]
	public void StructEnumerators_YieldEveryElementInOrder()
	{
		ContiguousCollection<int> collection = [3, 1, 2];
		ContiguousSet<int> set = [3, 1, 2];
		RingBuffer<int> buffer = new([1, 2, 3, 4], 3);
		ContiguousMap<int, string> map = new() { [2] = "b", [1] = "a" };

		List<int> fromCollection = [];
		foreach (int item in collection)
		{
			fromCollection.Add(item);
		}

		List<int> fromSet = [];
		foreach (int item in set)
		{
			fromSet.Add(item);
		}

		List<int> fromBuffer = [];
		foreach (int item in buffer)
		{
			fromBuffer.Add(item);
		}

		List<KeyValuePair<int, string>> fromMap = [];
		foreach (KeyValuePair<int, string> pair in map)
		{
			fromMap.Add(pair);
		}

		Assert.AreSequenceEqual([.. collection.AsEnumerable()], fromCollection);
		Assert.AreSequenceEqual([.. set.AsEnumerable()], fromSet);
		Assert.AreSequenceEqual([2, 3, 4], fromBuffer);
		Assert.AreSequenceEqual([.. map.AsEnumerable()], fromMap);
		Assert.HasCount(2, fromMap);
	}

	[TestMethod]
	public void ContiguousCollectionEnumerator_ModifiedDuringEnumeration_Throws()
	{
		ContiguousCollection<int> collection = [1, 2, 3];
		ContiguousCollection<int>.Enumerator enumerator = collection.GetEnumerator();
		Assert.IsTrue(enumerator.MoveNext());

		collection.Add(4);

		Assert.ThrowsExactly<InvalidOperationException>(() => enumerator.MoveNext());
	}

	[TestMethod]
	public void ContiguousSetEnumerator_ModifiedBeforeFirstMoveNext_Throws()
	{
		ContiguousSet<int> set = [1, 2, 3];
		ContiguousSet<int>.Enumerator enumerator = set.GetEnumerator();

		_ = set.Add(4);

		Assert.ThrowsExactly<InvalidOperationException>(() => enumerator.MoveNext());
	}

	[TestMethod]
	public void RingBufferEnumerator_ModifiedAfterLastElement_ThrowsOnFinalMoveNext()
	{
		RingBuffer<int> buffer = new([1, 2], 2);
		RingBuffer<int>.Enumerator enumerator = buffer.GetEnumerator();
		Assert.IsTrue(enumerator.MoveNext());
		Assert.IsTrue(enumerator.MoveNext());

		buffer.PushBack(3);

		Assert.ThrowsExactly<InvalidOperationException>(() => enumerator.MoveNext());
	}

	[TestMethod]
	public void ContiguousMapEnumerator_ModifiedDuringEnumeration_Throws()
	{
		ContiguousMap<int, int> map = new() { [1] = 1, [2] = 2 };
		ContiguousMap<int, int>.Enumerator enumerator = map.GetEnumerator();
		Assert.IsTrue(enumerator.MoveNext());

		map[3] = 3;

		Assert.ThrowsExactly<InvalidOperationException>(() => enumerator.MoveNext());
	}

	[TestMethod]
	public void Reset_StartsTheEnumerationAgain()
	{
		ContiguousCollection<int> collection = [5, 6];
		ContiguousCollection<int>.Enumerator enumerator = collection.GetEnumerator();
		Assert.IsTrue(enumerator.MoveNext());
		Assert.IsTrue(enumerator.MoveNext());
		Assert.IsFalse(enumerator.MoveNext());

		enumerator.Reset();

		Assert.IsTrue(enumerator.MoveNext());
		Assert.AreEqual(5, enumerator.Current);
	}
}
