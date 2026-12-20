// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.Containers.Tests;

using Microsoft.VisualStudio.TestTools.UnitTesting;

/// <summary>
/// Remove must call the comparer only on the pairs <see cref="HashSet{T}"/> would, and must not change
/// the set before it is done calling it, so a comparer that throws leaves the set as it was (#172).
/// </summary>
[TestClass]
public class ThrowingComparerRemoveTests
{
	[TestMethod]
	[DataRow("ContiguousSet")]
	[DataRow("InsertionOrderSet")]
	public void Remove_WithAComparerThatOnlyComparesSameHashPairs_RemovesLikeHashSet(string container)
	{
		ISet<object> set = Create(container, new StrictStringComparer());
		set.Add(1);
		set.Add("a");

		Assert.IsTrue(set.Remove("a"));

		Assert.AreSequenceEqual([1], set);
		Assert.HasCount(1, set);
		Assert.IsFalse(set.Contains("a"));
		Assert.IsTrue(set.Add("a"));
		Assert.HasCount(2, set);
	}

	[TestMethod]
	[DataRow("ContiguousSet")]
	[DataRow("InsertionOrderSet")]
	public void Remove_OfAMissingElement_WithAComparerThatOnlyComparesSameHashPairs_ReturnsFalse(string container)
	{
		ISet<object> set = Create(container, new StrictStringComparer());
		set.Add(1);
		set.Add("a");

		Assert.IsFalse(set.Remove("b"));

		Assert.AreSequenceEqual([1, "a"], set);
	}

	[TestMethod]
	[DataRow("ContiguousSet")]
	[DataRow("InsertionOrderSet")]
	public void Remove_WhenComparerThrows_LeavesSetUnchanged(string container)
	{
		ThrowingComparer comparer = new();
		ISet<string> set = Create(container, comparer);
		set.Add("a");
		set.Add("b");

		comparer.Armed = true;
		Assert.ThrowsExactly<InvalidOperationException>(() => set.Remove("b"));
		comparer.Armed = false;

		Assert.AreSequenceEqual(["a", "b"], set);
		Assert.HasCount(2, set);
		Assert.IsTrue(set.Contains("b"), $"{container} dropped \"b\" from its index");
		Assert.IsFalse(set.Add("b"), $"{container} accepted a second \"b\"");
		Assert.IsTrue(set.Remove("b"));
		Assert.AreSequenceEqual(["a"], set);
	}

	private static ISet<T> Create<T>(string container, IEqualityComparer<T> comparer) => container switch
	{
		"ContiguousSet" => new ContiguousSet<T>(comparer),
		"InsertionOrderSet" => new InsertionOrderSet<T>(comparer),
		_ => throw new ArgumentOutOfRangeException(nameof(container)),
	};

	/// <summary>
	/// Compares strings only. Its hash code separates strings from everything else, so a hash set never
	/// asks it to compare a string with a non-string, and it throws if asked to.
	/// </summary>
	private sealed class StrictStringComparer : IEqualityComparer<object>
	{
		public new bool Equals(object? x, object? y) => (string)x! == (string)y!;

		public int GetHashCode(object obj) => obj is string text ? StringComparer.Ordinal.GetHashCode(text) : (obj.GetHashCode() & 0x3fffffff) | (1 << 30);
	}

	/// <summary>
	/// An ordinal comparer that throws from <see cref="Equals(string, string)"/> once armed.
	/// </summary>
	private sealed class ThrowingComparer : IEqualityComparer<string>
	{
		public bool Armed { get; set; }

		public bool Equals(string? x, string? y)
		{
			ThrowIfArmed();
			return string.Equals(x, y, StringComparison.Ordinal);
		}

		public int GetHashCode(string obj) => StringComparer.Ordinal.GetHashCode(obj);

		private void ThrowIfArmed()
		{
			if (Armed)
			{
				throw new InvalidOperationException("The comparer failed");
			}
		}
	}
}
