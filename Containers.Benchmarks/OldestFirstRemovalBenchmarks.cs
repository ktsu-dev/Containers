// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.Containers.Benchmarks;

using BenchmarkDotNet.Attributes;
using ktsu.Containers;

/// <summary>
/// Benchmarks filling a map and then emptying it oldest-first, as an LRU or FIFO cache evicts
/// (ktsu-dev/Containers#101). Each benchmark includes the fill, so the Dictionary baseline shows its cost.
/// </summary>
[MemoryDiagnoser]
[SimpleJob]
public class OldestFirstRemovalBenchmarks
{
	/// <summary>
	/// Gets or sets the number of elements to add and then remove.
	/// </summary>
	[Params(10_000, 100_000)]
	public int ElementCount { get; set; }

	/// <summary>
	/// Fills an InsertionOrderMap and removes every key oldest-first, one Remove at a time.
	/// </summary>
	/// <returns>The emptied map.</returns>
	[Benchmark]
	public InsertionOrderMap<int, int> InsertionOrderMap_RemoveOldestFirst()
	{
		InsertionOrderMap<int, int> map = new(ElementCount);
		for (int i = 0; i < ElementCount; i++)
		{
			map.Add(i, i);
		}

		for (int i = 0; i < ElementCount; i++)
		{
			map.Remove(i);
		}

		return map;
	}

	/// <summary>
	/// Fills a ContiguousMap and removes all but the newest 10 keys in one RemoveWhere.
	/// </summary>
	/// <returns>The map with the newest 10 keys left.</returns>
	[Benchmark]
	public ContiguousMap<int, int> ContiguousMap_RemoveWhereOldest()
	{
		ContiguousMap<int, int> map = new(ElementCount);
		for (int i = 0; i < ElementCount; i++)
		{
			map.Add(i, i);
		}

		int newest = ElementCount - 10;
		map.RemoveWhere(pair => pair.Key < newest);
		return map;
	}

	/// <summary>
	/// Fills a Dictionary and removes every key oldest-first, as a baseline.
	/// </summary>
	/// <returns>The emptied dictionary.</returns>
	[Benchmark(Baseline = true)]
	public Dictionary<int, int> Dictionary_RemoveOldestFirst()
	{
		Dictionary<int, int> dictionary = new(ElementCount);
		for (int i = 0; i < ElementCount; i++)
		{
			dictionary.Add(i, i);
		}

		for (int i = 0; i < ElementCount; i++)
		{
			dictionary.Remove(i);
		}

		return dictionary;
	}
}
