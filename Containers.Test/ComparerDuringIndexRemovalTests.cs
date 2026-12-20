// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.Containers.Tests;

using Microsoft.VisualStudio.TestTools.UnitTesting;

/// <summary>
/// Removing a dropped element from a set's hash index calls the user's comparer too, so a comparer
/// that throws there must leave the set as it was. It used to run while the storage was half
/// compacted, duplicating one element and losing another (#173, after #162).
/// </summary>
[TestClass]
public class ComparerDuringIndexRemovalTests
{
	private const string Poison = "m";

	// "a" is dropped and "k" kept before the poisoned "m", which is dropped too.
	private static readonly string[] Elements = ["a", "k", Poison, "c"];

	private static readonly string[] Remaining = ["k", "c"];

	private static readonly object[] IssueElements = ["a", "c", 1];

	[TestMethod]
	[DataRow("ContiguousSet", "IntersectWith")]
	[DataRow("ContiguousSet", "ExceptWith")]
	[DataRow("ContiguousSet", "SymmetricExceptWith")]
	[DataRow("InsertionOrderSet", "IntersectWith")]
	[DataRow("InsertionOrderSet", "ExceptWith")]
	[DataRow("InsertionOrderSet", "SymmetricExceptWith")]
	public void SetOperation_WhenRemovingFromTheIndexThrows_LeavesSetUnchanged(string container, string operation)
	{
		IndexRefusingComparer comparer = new();
		ISet<string> set = Create(container, comparer);
		foreach (string element in Elements)
		{
			set.Add(element);
		}

		string[] before = [.. set];

		// Copies, so the operation's own lookups compare two instances and only the index's removal
		// compares the stored instance with itself.
		string[] other = operation == "IntersectWith" ? [Copy("k"), Copy("c")] : [Copy("a"), Copy(Poison)];
		comparer.Armed = true;

		Assert.ThrowsExactly<InvalidOperationException>(() => Apply(set, operation, other));

		comparer.Armed = false;
		CollectionAssert.AreEqual(before, set.ToArray(), $"{container}.{operation} changed the set's storage");
		Assert.AreEqual(before.Length, set.Count);
		foreach (string element in Elements)
		{
			Assert.IsTrue(set.Contains(element), $"{container} lost {element} from its index");
			Assert.IsFalse(set.Add(element), $"{container} accepted a second {element}");
		}

		Assert.AreEqual(before.Length, set.Count);
		Assert.IsTrue(set.Remove("k"));
		CollectionAssert.DoesNotContain(set.ToArray(), "k", $"{container} still enumerates a removed element");
	}

	[TestMethod]
	[DataRow("ContiguousSet")]
	[DataRow("InsertionOrderSet")]
	public void IntersectWith_FromTheIssue_LeavesSetUnchanged(string container)
	{
		ISet<object> set = container == "ContiguousSet"
			? new ContiguousSet<object>(new StrictStringComparer())
			: new InsertionOrderSet<object>(new StrictStringComparer());
		set.Add("a");
		set.Add("c");
		set.Add(1);

		Assert.ThrowsExactly<InvalidCastException>(() => set.IntersectWith(["c"]));

		CollectionAssert.AreEqual(IssueElements, set.ToArray());
		Assert.AreEqual(3, set.Count);
	}

	[TestMethod]
	[DataRow("ContiguousSet", "IntersectWith")]
	[DataRow("ContiguousSet", "ExceptWith")]
	[DataRow("ContiguousSet", "SymmetricExceptWith")]
	[DataRow("InsertionOrderSet", "IntersectWith")]
	[DataRow("InsertionOrderSet", "ExceptWith")]
	[DataRow("InsertionOrderSet", "SymmetricExceptWith")]
	public void SetOperation_WithAWellBehavedComparer_StillRemovesFromStorageAndIndex(string container, string operation)
	{
		ISet<string> set = Create(container, new IndexRefusingComparer());
		foreach (string element in Elements)
		{
			set.Add(element);
		}

		string[] other = operation == "IntersectWith" ? ["k", "c"] : ["a", Poison];
		Apply(set, operation, other);

		CollectionAssert.AreEqual(Remaining, set.ToArray());
		Assert.AreEqual(2, set.Count);
		Assert.IsFalse(set.Contains("a"));
		Assert.IsFalse(set.Contains(Poison));
		Assert.IsTrue(set.Add("a"));
	}

	private static string Copy(string value) => new(value.AsSpan());

	private static ISet<string> Create(string container, IndexRefusingComparer comparer) => container switch
	{
		"ContiguousSet" => new ContiguousSet<string>(comparer),
		"InsertionOrderSet" => new InsertionOrderSet<string>(comparer),
		_ => throw new ArgumentOutOfRangeException(nameof(container), container, null),
	};

	private static void Apply(ISet<string> set, string operation, string[] other)
	{
		switch (operation)
		{
			case "IntersectWith":
				set.IntersectWith(other);
				break;
			case "ExceptWith":
				set.ExceptWith(other);
				break;
			case "SymmetricExceptWith":
				set.SymmetricExceptWith(other);
				break;
			default:
				throw new ArgumentOutOfRangeException(nameof(operation), operation, null);
		}
	}

	/// <summary>
	/// Ordinal string comparison that, once armed, refuses to compare the stored <see cref="Poison"/>
	/// instance with itself, which only the set's own index removal does.
	/// </summary>
	private sealed class IndexRefusingComparer : IEqualityComparer<string>
	{
		public bool Armed { get; set; }

		public bool Equals(string? x, string? y)
		{
			ThrowIfPoisoned(x, y);
			return string.Equals(x, y, StringComparison.Ordinal);
		}

		public int GetHashCode(string obj) => StringComparer.Ordinal.GetHashCode(obj);

		private void ThrowIfPoisoned(string? x, string? y)
		{
			if (Armed && ReferenceEquals(x, y) && x == Poison)
			{
				throw new InvalidOperationException("The comparer refused the poisoned element");
			}
		}
	}

	/// <summary>
	/// The issue's comparer: it casts both sides to string, so comparing the int element throws.
	/// </summary>
	private sealed class StrictStringComparer : IEqualityComparer<object>
	{
		public new bool Equals(object? x, object? y) => (string)x! == (string)y!;

		public int GetHashCode(object obj) => obj.ToString()!.GetHashCode(StringComparison.Ordinal);
	}
}
