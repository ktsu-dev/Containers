// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.Containers.Tests;

using System.Runtime.CompilerServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class RingBufferTests
{
	[TestMethod]
	public void Length_IsTheLengthGivenToEachConstructor()
	{
		Assert.AreEqual(5, new RingBuffer<int>(5).Length);
		Assert.AreEqual(3, new RingBuffer<int>([1, 2, 3, 4, 5], 3).Length);
		Assert.AreEqual(4, new RingBuffer<int>([1, 2], 4).Length);
		Assert.AreEqual(6, new RingBuffer<int>(7, 6).Length);
	}

	[TestMethod]
	public void Length_FollowsResizeAndResample()
	{
		RingBuffer<int> buffer = new([1, 2, 3], 3);

		buffer.Resize(5);
		Assert.AreEqual(5, buffer.Length);

		buffer.PushBack(1);
		buffer.PushBack(2);
		buffer.Resample(buffer.Length * 2);
		Assert.AreEqual(10, buffer.Length);
		Assert.AreEqual(4, buffer.Count, "A part-filled buffer keeps its fill ratio, so Count is not the length");

		buffer.Resample(buffer.Length / 4);
		Assert.AreEqual(2, buffer.Length);
	}

	[TestMethod]
	public void Length_IsUnchangedByAFailedResize()
	{
		RingBuffer<int> buffer = new([1, 2, 3], 3);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => buffer.Resize(0));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => buffer.Resize((1 << 30) + 1));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => buffer.Resample(-1));

		Assert.AreEqual(3, buffer.Length);
		Assert.IsTrue(buffer.IsFull);
	}

	[TestMethod]
	public void IsFull_IsTrueFromTheLengththPushOn()
	{
		// 5 is not a power of two, so the backing storage is larger than the length
		RingBuffer<int> buffer = new(5);

		for (int i = 0; i < 5; i++)
		{
			Assert.IsFalse(buffer.IsFull, $"Full after {i} pushes");
			buffer.PushBack(i);
		}

		Assert.IsTrue(buffer.IsFull);
		buffer.PushBack(5);
		Assert.IsTrue(buffer.IsFull, "Still full after a push that evicts");
		Assert.AreEqual(1, buffer.Front());

		buffer.Clear();
		Assert.IsFalse(buffer.IsFull);
	}

	[TestMethod]
	public void Constructor_InitializesCorrectly()
	{
		RingBuffer<int> buffer = new(4);
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => buffer.At(0));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => buffer.At(1));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => buffer.At(2));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => buffer.At(3));
	}

	[TestMethod]
	public void PushBack_OverwritesOldestElement()
	{
		RingBuffer<int> buffer = new(3);
		buffer.PushBack(1);
		buffer.PushBack(2);
		buffer.PushBack(3);
		buffer.PushBack(4); // Overwrites the oldest (1)
		Assert.AreEqual(2, buffer.At(0));
		Assert.AreEqual(3, buffer.At(1));
		Assert.AreEqual(4, buffer.At(2));
	}

	[TestMethod]
	public void FrontAndBack_ReturnCorrectElements()
	{
		RingBuffer<int> buffer = new(3);
		buffer.PushBack(10);
		buffer.PushBack(20);
		buffer.PushBack(30);
		Assert.AreEqual(10, buffer.Front());
		Assert.AreEqual(30, buffer.Back());
		buffer.PushBack(40);
		Assert.AreEqual(20, buffer.Front());
		Assert.AreEqual(40, buffer.Back());
	}

	[TestMethod]
	public void Resize_ResetsBuffer()
	{
		RingBuffer<int> buffer = new(3);
		buffer.PushBack(1);
		buffer.PushBack(2);
		buffer.Resize(2);
		buffer.PushBack(5);
		buffer.PushBack(6);
		Assert.AreEqual(5, buffer.At(0));
		Assert.AreEqual(6, buffer.At(1));
	}

	[TestMethod]
	public void Resample_InterpolatesOrDecimates()
	{
		RingBuffer<int> buffer = new(4);
		buffer.PushBack(1);
		buffer.PushBack(2);
		buffer.PushBack(3);
		buffer.PushBack(4);
		buffer.Resample(2);
		Assert.AreEqual(buffer.At(0), buffer.At(0)); // Just check no exception and valid access
		Assert.AreEqual(buffer.At(1), buffer.At(1));
		buffer.Resample(4);
		Assert.AreEqual(buffer.At(0), buffer.At(0));
		Assert.AreEqual(buffer.At(3), buffer.At(3));
	}

	[TestMethod]
	public void PrefillConstructor_FillsBufferCorrectly()
	{
		RingBuffer<int> buffer = new([1, 2, 3], 3);
		Assert.AreEqual(1, buffer.At(0));
		Assert.AreEqual(2, buffer.At(1));
		Assert.AreEqual(3, buffer.At(2));
	}

	[TestMethod]
	public void PrefillConstructor_OverwritesOldestWhenOverfilled()
	{
		RingBuffer<int> buffer = new([1, 2, 3, 4, 5], 3);
		Assert.AreEqual(3, buffer.At(0));
		Assert.AreEqual(4, buffer.At(1));
		Assert.AreEqual(5, buffer.At(2));
	}

	[TestMethod]
	public void ValuePrefillConstructor_FillsWithZeros()
	{
		RingBuffer<int> buffer = new(0, 5);
		for (int i = 0; i < 5; i++)
		{
			Assert.AreEqual(0, buffer.At(i));
		}
	}

	[TestMethod]
	public void ValuePrefillConstructor_FillsWithCustomValue()
	{
		RingBuffer<string> buffer = new("abc", 3);
		for (int i = 0; i < 3; i++)
		{
			Assert.AreEqual("abc", buffer.At(i));
		}
	}

	[TestMethod]
	public void EmptyBuffer_ThrowsOnFrontAndBack()
	{
		RingBuffer<int> buffer = new(3);
		Assert.ThrowsExactly<InvalidOperationException>(() => buffer.Front());
		Assert.ThrowsExactly<InvalidOperationException>(() => buffer.Back());
	}

	[TestMethod]
	public void Indexer_ReturnsCorrectValue()
	{
		RingBuffer<int> buffer = new(3);
		buffer.PushBack(1);
		buffer.PushBack(2);
		buffer.PushBack(3);

		Assert.AreEqual(1, buffer[0]);
		Assert.AreEqual(2, buffer[1]);
		Assert.AreEqual(3, buffer[2]);
	}

	[TestMethod]
	public void Count_ReflectsActualElementCount()
	{
		RingBuffer<int> buffer = new(5);
		Assert.AreEqual(0, buffer.Count);

		buffer.PushBack(1);
		Assert.AreEqual(1, buffer.Count);

		buffer.PushBack(2);
		buffer.PushBack(3);
		Assert.AreEqual(3, buffer.Count);

		// Fill to capacity
		buffer.PushBack(4);
		buffer.PushBack(5);
		Assert.AreEqual(5, buffer.Count);

		// Exceed capacity, should stay at 5 but overwrite oldest elements
		buffer.PushBack(6);
		buffer.PushBack(7);
		Assert.AreEqual(5, buffer.Count);
	}

	[TestMethod]
	public void Resample_EmptyBuffer_DoesNotThrow()
	{
		RingBuffer<int> buffer = new(5);
		buffer.Resample(10); // Should not throw
		Assert.AreEqual(0, buffer.Count);
	}

	[TestMethod]
	public void Resize_LargerSize_StartsEmpty()
	{
		RingBuffer<int> buffer = new(3);
		buffer.PushBack(1);
		buffer.PushBack(2);
		buffer.PushBack(3);
		Assert.AreEqual(3, buffer.Count);

		buffer.Resize(5);
		Assert.AreEqual(0, buffer.Count); // Should be empty after resize
	}

	[TestMethod]
	public void Enumerate_YieldsElementsInCorrectOrder()
	{
		int[] values = [10, 20, 30];
		RingBuffer<int> buffer = new(values, 3);

		int index = 0;
		foreach (int item in buffer)
		{
			Assert.AreEqual(values[index], item);
			index++;
		}

		Assert.AreEqual(values.Length, index); // Ensure we enumerated all elements
	}

	[TestMethod]
	public void EnumerableConstructor_WithNullItems_ThrowsArgumentNullException()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new RingBuffer<int>(null!, 3));
	}

	[TestMethod]
	public void PushBack_ManyElements_MaintainsCorrectOrder()
	{
		RingBuffer<int> buffer = new(3);

		// Add more elements than the buffer size to test wraparound behavior
		for (int i = 1; i <= 10; i++)
		{
			buffer.PushBack(i);
		}

		// Should contain the last 3 elements
		Assert.AreEqual(8, buffer.At(0));
		Assert.AreEqual(9, buffer.At(1));
		Assert.AreEqual(10, buffer.At(2));
	}

	[TestMethod]
	public void ResampleWithSpecificValues_CorrectlyInterpolates()
	{
		RingBuffer<int> buffer = new(3);
		buffer.PushBack(10);
		buffer.PushBack(20);
		buffer.PushBack(30);

		// Resample to a larger size
		buffer.Resample(5);

		// Nearest-neighbour, not interpolation: five slots over three samples, so two of them
		// appear twice and one once.
		Assert.AreSequenceEqual([10, 10, 20, 30, 30], buffer);
	}

	[TestMethod]
	[DataRow(new[] { 0, 1, 2, 3, 4 }, 9, new[] { 0, 0, 1, 1, 2, 3, 3, 4, 4 }, DisplayName = "5 to 9")]
	[DataRow(new[] { 0, 10 }, 3, new[] { 0, 10, 10 }, DisplayName = "2 to 3")]
	[DataRow(new[] { 0, 1, 2 }, 12, new[] { 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2 }, DisplayName = "3 to 12")]
	[DataRow(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 }, 3, new[] { 1, 4, 7 }, DisplayName = "9 to 3")]
	public void Resample_PicksTheNearestSampleToEachSlotsCentre(int[] source, int length, int[] expected)
	{
		ArgumentNullException.ThrowIfNull(source);
		RingBuffer<int> buffer = new(source, source.Length);

		buffer.Resample(length);

		Assert.AreSequenceEqual(expected, buffer);
	}

	[TestMethod]
	public void Resample_Upsampling_RepeatsEverySampleEvenly()
	{
		for (int oldCount = 1; oldCount <= 12; oldCount++)
		{
			for (int length = oldCount; length <= 40; length++)
			{
				RingBuffer<int> buffer = new(Enumerable.Range(0, oldCount), oldCount);

				buffer.Resample(length);

				int fewest = length / oldCount;
				int most = (length + oldCount - 1) / oldCount;
				foreach (IGrouping<int, int> repeats in buffer.GroupBy(value => value))
				{
					Assert.IsTrue(
						repeats.Count() >= fewest && repeats.Count() <= most,
						$"{oldCount} to {length}: sample {repeats.Key} appears {repeats.Count()} times, expected {fewest} to {most}.");
				}

				Assert.AreEqual(0, buffer.Front(), $"{oldCount} to {length}: the first sample must come first.");
				Assert.AreEqual(oldCount - 1, buffer.Back(), $"{oldCount} to {length}: the last sample must come last.");
			}
		}
	}

	[TestMethod]
	public void Clear_EmptiesBufferAndResetsCount()
	{
		RingBuffer<int> buffer = new(3);
		buffer.PushBack(1);
		buffer.PushBack(2);
		buffer.PushBack(3);
		Assert.AreEqual(3, buffer.Count);
		buffer.Clear();
		Assert.AreEqual(0, buffer.Count);
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => buffer.At(0));
		Assert.ThrowsExactly<InvalidOperationException>(() => buffer.Front());
		Assert.ThrowsExactly<InvalidOperationException>(() => buffer.Back());
	}

	[TestMethod]
	public void Clear_AllowsReuseAfterClearing()
	{
		RingBuffer<int> buffer = new(2);
		buffer.PushBack(5);
		buffer.PushBack(6);
		buffer.Clear();
		buffer.PushBack(7);
		Assert.AreEqual(1, buffer.Count);
		Assert.AreEqual(7, buffer.At(0));
	}

	[TestMethod]
	public void Clear_ReleasesReferencesToClearedElements()
	{
		RingBuffer<object> buffer = new(4);
		WeakReference[] references = FillWithUnreferencedObjects(buffer, 3);

		buffer.Clear();
		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();

		Assert.IsFalse(references.Any(r => r.IsAlive));
	}

	[TestMethod]
	public void PushBack_ReleasesReferenceToEvictedElement()
	{
		// Length 5 is backed by a capacity of 8, so the evicted slot is not overwritten by the next push
		RingBuffer<object> buffer = new(5);
		WeakReference[] references = FillWithUnreferencedObjects(buffer, 1);
		for (int i = 0; i < 5; i++)
		{
			buffer.PushBack(i);
		}

		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();

		object[] expected = [0, 1, 2, 3, 4];
		Assert.AreSequenceEqual(expected, buffer);
		Assert.IsFalse(references[0].IsAlive);
	}

	[TestMethod]
	public void PushBack_FullPowerOfTwoBuffer_KeepsNewestElements()
	{
		// Length equals capacity, so the evicted front slot is the one the new element is written to
		RingBuffer<int> buffer = new([1, 2, 3, 4], 4);
		buffer.PushBack(5);
		buffer.PushBack(6);

		Assert.AreSequenceEqual(Enumerable.Range(3, 4), buffer);
		Assert.AreEqual(3, buffer.Front());
		Assert.AreEqual(6, buffer.Back());
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static WeakReference[] FillWithUnreferencedObjects(RingBuffer<object> buffer, int count)
	{
		WeakReference[] references = new WeakReference[count];
		for (int i = 0; i < count; i++)
		{
			object item = new();
			buffer.PushBack(item);
			references[i] = new WeakReference(item);
		}

		return references;
	}

	[TestMethod]
	public void Constructor_NonPositiveLength_Throws()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RingBuffer<int>(0));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RingBuffer<int>(-1));
	}

	[TestMethod]
	public void Constructor_PrefillValue_NonPositiveLength_Throws()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RingBuffer<int>(42, 0));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RingBuffer<int>(42, -1));
	}

	[TestMethod]
	public void Constructor_PrefillItems_NonPositiveLength_Throws()
	{
		int[] items = [1, 2, 3];
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RingBuffer<int>(items, 0));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RingBuffer<int>(items, -1));
	}

	[TestMethod]
	public void Resize_NonPositiveLength_Throws()
	{
		RingBuffer<int> buffer = new(3);
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => buffer.Resize(0));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => buffer.Resize(-1));
	}

	[TestMethod]
	public void Constructor_LengthAbove2Pow30_Throws()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RingBuffer<byte>((1 << 30) + 1));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RingBuffer<byte>(int.MaxValue));
	}

	[TestMethod]
	public void Resize_LengthAbove2Pow30_ThrowsAndLeavesBufferUnchanged()
	{
		RingBuffer<int> buffer = new([1, 2], 4);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => buffer.Resize((1 << 30) + 1));
		Assert.AreSequenceEqual([1, 2], buffer);

		for (int i = 3; i <= 10; i++)
		{
			buffer.PushBack(i);
		}

		Assert.AreSequenceEqual([7, 8, 9, 10], buffer);
	}

	[TestMethod]
	public void Resample_LengthAbove2Pow30_ThrowsAndLeavesBufferUnchanged()
	{
		RingBuffer<int> buffer = new([1, 2, 3], 4);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => buffer.Resample((1 << 30) + 1));
		Assert.AreSequenceEqual([1, 2, 3], buffer);
	}

	[TestMethod]
	public void Resample_LargeBufferToSameLength_KeepsContents()
	{
		const int length = 50_000;
		RingBuffer<int> buffer = new(Enumerable.Range(0, length), length);

		buffer.Resample(length);

		Assert.AreSequenceEqual(Enumerable.Range(0, length), buffer);
	}

	[TestMethod]
	public void Resample_PartFilledToSameLength_LeavesCountAndContentsUnchanged()
	{
		RingBuffer<int> buffer = new(10);
		buffer.PushBack(1);
		buffer.PushBack(2);

		buffer.Resample(10);

		Assert.AreSequenceEqual([1, 2], buffer);
	}

	[TestMethod]
	public void Resample_SingleElementToSameLength_StaysSingle()
	{
		RingBuffer<int> buffer = new(4);
		buffer.PushBack(7);

		buffer.Resample(4);

		Assert.AreSequenceEqual([7], buffer);
	}

	[TestMethod]
	public void Resample_PartFilled_ScalesCountByLengthRatio()
	{
		RingBuffer<int> buffer = new(1000);
		for (int i = 0; i < 10; i++)
		{
			buffer.PushBack(i);
		}

		buffer.Resample(2000);

		Assert.HasCount(20, buffer);
		Assert.AreSequenceEqual(Enumerable.Range(0, 10).SelectMany(i => new[] { i, i }), buffer);
	}

	[TestMethod]
	public void Resample_PartFilledDownsample_KeepsAtLeastOneElement()
	{
		RingBuffer<int> buffer = new(1000);
		buffer.PushBack(5);

		buffer.Resample(10);

		Assert.AreSequenceEqual([5], buffer);
	}

	[TestMethod]
	public void Resample_UpsampleToMillionsOfElements_Succeeds()
	{
		RingBuffer<int> buffer = new(Enumerable.Range(0, 1000), 1000);

		buffer.Resample(3_000_000);

		Assert.HasCount(3_000_000, buffer);
		Assert.AreEqual(0, buffer.Front());
		Assert.AreEqual(999, buffer.Back());
	}

	[TestMethod]
	public void Resample_NonPositiveLength_Throws()
	{
		RingBuffer<int> buffer = new(3);
		buffer.PushBack(1);
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => buffer.Resample(0));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => buffer.Resample(-1));
	}

	[TestMethod]
	public void Constructor_MinimumLength_IsUsable()
	{
		RingBuffer<int> buffer = new(1);
		buffer.PushBack(1);
		buffer.PushBack(2);
		Assert.AreEqual(1, buffer.Count);
		Assert.AreEqual(2, buffer.At(0));
	}

	[TestMethod]
	public void Enumerate_PushBackDuringForeach_Throws() =>
		AssertModificationDuringForeachThrows(buffer => buffer.PushBack(5));

	[TestMethod]
	public void Enumerate_ClearDuringForeach_Throws() =>
		AssertModificationDuringForeachThrows(buffer => buffer.Clear());

	[TestMethod]
	public void Enumerate_ResizeDuringForeach_Throws() =>
		AssertModificationDuringForeachThrows(buffer => buffer.Resize(8));

	[TestMethod]
	public void Enumerate_ResampleDuringForeach_Throws() =>
		AssertModificationDuringForeachThrows(buffer => buffer.Resample(8));

	[TestMethod]
	public void Enumerate_ModifiedAfterLastElement_ThrowsOnFinalMoveNext()
	{
		RingBuffer<int> buffer = new([1, 2], 2);
		using IEnumerator<int> enumerator = ((IEnumerable<int>)buffer).GetEnumerator();
		Assert.IsTrue(enumerator.MoveNext());
		Assert.IsTrue(enumerator.MoveNext());

		buffer.PushBack(3);

		Assert.ThrowsExactly<InvalidOperationException>(() => enumerator.MoveNext());
	}

	[TestMethod]
	public void Enumerate_ModifiedBetweenEnumerations_DoesNotThrow()
	{
		RingBuffer<int> buffer = new([1, 2, 3, 4], 4);
		_ = buffer.ToArray();
		buffer.PushBack(5);

		Assert.AreSequenceEqual(Enumerable.Range(2, 4), buffer);
	}

	private static void AssertModificationDuringForeachThrows(Action<RingBuffer<int>> modify)
	{
		RingBuffer<int> buffer = new([1, 2, 3, 4], 4);

		Assert.ThrowsExactly<InvalidOperationException>(() =>
		{
			foreach (int item in buffer)
			{
				if (item == 1)
				{
					modify(buffer);
				}
			}
		});
	}
}
