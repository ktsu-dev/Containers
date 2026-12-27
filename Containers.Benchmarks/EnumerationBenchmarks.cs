// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.Containers.Benchmarks;

using BenchmarkDotNet.Attributes;
using ktsu.Containers;

/// <summary>
/// <c>foreach</c> over the contiguous containers and the ring buffer against <see cref="List{T}"/> and
/// <see cref="Dictionary{TKey, TValue}"/>. Each binds to a public struct enumerator, so the loop should allocate
/// nothing and stay within about 1.3x of the BCL collection (ktsu-dev/Containers#134).
/// </summary>
[MemoryDiagnoser]
[SimpleJob]
public class EnumerationBenchmarks
{
	private List<int> list = [];
	private ContiguousCollection<int> contiguousCollection = [];
	private ContiguousSet<int> contiguousSet = [];
	private RingBuffer<int> ringBuffer = new(1);
	private Dictionary<int, int> dictionary = [];
	private ContiguousMap<int, int> contiguousMap = [];

	/// <summary>
	/// Gets or sets the number of elements to enumerate.
	/// </summary>
	[Params(100, 1000, 10000)]
	public int ElementCount { get; set; }

	/// <summary>
	/// Fills every container with the same elements.
	/// </summary>
	[GlobalSetup]
	public void Setup()
	{
		Random random = new(42);
		int[] data = [.. Enumerable.Range(0, ElementCount).Select(_ => random.Next())];

		list = [.. data];
		contiguousCollection = [.. data];
		contiguousSet = [.. data];
		ringBuffer = new(data, ElementCount);
		dictionary = [];
		contiguousMap = [];
		for (int i = 0; i < ElementCount; i++)
		{
			dictionary[i] = data[i];
			contiguousMap[i] = data[i];
		}
	}

	/// <summary>Baseline: foreach over a <see cref="List{T}"/>.</summary>
	/// <returns>The sum of the elements.</returns>
	[Benchmark(Baseline = true)]
	public long ListForeach()
	{
		long sum = 0;
		foreach (int item in list)
		{
			sum += item;
		}

		return sum;
	}

	/// <summary>foreach over a <see cref="ContiguousCollection{T}"/>.</summary>
	/// <returns>The sum of the elements.</returns>
	[Benchmark]
	public long ContiguousCollectionForeach()
	{
		long sum = 0;
		foreach (int item in contiguousCollection)
		{
			sum += item;
		}

		return sum;
	}

	/// <summary>foreach over a <see cref="ContiguousSet{T}"/>.</summary>
	/// <returns>The sum of the elements.</returns>
	[Benchmark]
	public long ContiguousSetForeach()
	{
		long sum = 0;
		foreach (int item in contiguousSet)
		{
			sum += item;
		}

		return sum;
	}

	/// <summary>foreach over a <see cref="RingBuffer{T}"/>.</summary>
	/// <returns>The sum of the elements.</returns>
	[Benchmark]
	public long RingBufferForeach()
	{
		long sum = 0;
		foreach (int item in ringBuffer)
		{
			sum += item;
		}

		return sum;
	}

	/// <summary>foreach over a <see cref="Dictionary{TKey, TValue}"/>.</summary>
	/// <returns>The sum of the keys and values.</returns>
	[Benchmark]
	public long DictionaryForeach()
	{
		long sum = 0;
		foreach (KeyValuePair<int, int> pair in dictionary)
		{
			sum += pair.Key + pair.Value;
		}

		return sum;
	}

	/// <summary>foreach over a <see cref="ContiguousMap{TKey, TValue}"/>.</summary>
	/// <returns>The sum of the keys and values.</returns>
	[Benchmark]
	public long ContiguousMapForeach()
	{
		long sum = 0;
		foreach (KeyValuePair<int, int> pair in contiguousMap)
		{
			sum += pair.Key + pair.Value;
		}

		return sum;
	}
}
