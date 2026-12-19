// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.Containers;

/// <summary>
/// Finds the storage slot that holds an element of a hash-indexed set, comparing only the elements
/// whose hash code matches, as <see cref="HashSet{T}"/> does.
/// </summary>
/// <remarks>
/// <c>Remove</c> used to take the element out of the hash index first and then scan the storage with
/// <c>comparer.Equals</c> against every element. That called the comparer on pairs whose hash codes
/// differ, which <see cref="HashSet{T}"/> never does, so a comparer that only expects same-hash pairs
/// threw with the element already gone from the index but still in storage (#172). Finding the slot
/// first, and on the same pairs <see cref="HashSet{T}"/> would compare, leaves the set unchanged if
/// the comparer throws.
/// </remarks>
internal static class StoredSlot
{
	/// <summary>
	/// Returns the index of the element in <paramref name="items"/> that <paramref name="comparer"/>
	/// considers equal to <paramref name="item"/>, or -1 if there is none.
	/// </summary>
	/// <typeparam name="T">The element type.</typeparam>
	/// <typeparam name="TList">The storage type.</typeparam>
	/// <param name="items">The storage to search.</param>
	/// <param name="count">The number of elements in use at the start of <paramref name="items"/>.</param>
	/// <param name="item">The element to find.</param>
	/// <param name="comparer">The set's comparer.</param>
	/// <returns>The slot's index, or -1.</returns>
	internal static int IndexOf<T, TList>(TList items, int count, T item, IEqualityComparer<T> comparer)
		where TList : IList<T>
	{
		int hash = Hash(item, comparer);
		for (int index = 0; index < count; index++)
		{
			T candidate = items[index];
			if (Hash(candidate, comparer) == hash && comparer.Equals(candidate, item))
			{
				return index;
			}
		}

		return -1;
	}

	/// <summary>
	/// Hashes a value as <see cref="HashSet{T}"/> does, giving null the hash code 0.
	/// </summary>
	private static int Hash<T>(T value, IEqualityComparer<T> comparer) => value is null ? 0 : comparer.GetHashCode(value);
}
