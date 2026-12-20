// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.Containers;

/// <summary>
/// Removes the elements a predicate selects in two passes, so a predicate that throws changes nothing.
/// </summary>
/// <remarks>
/// The set operations' predicates call the user's comparer. Compacting while one of them could still
/// throw, as <see cref="List{T}.RemoveAll"/> does, left a set half compacted: an element duplicated,
/// another lost, and the hash index disagreeing with the storage (#162). The first pass only records
/// which elements to drop. Removing them from a set's hash index calls the comparer too, so that is done
/// between the two, and undone if it throws (#173). The last pass makes no comparer call, and compacts
/// in order.
/// </remarks>
internal static class TwoPassRemoval
{
	/// <summary>
	/// Calls <paramref name="shouldRemove"/> once per element, in order, and records its answers.
	/// </summary>
	/// <returns>A flag per element, or null when nothing is to be dropped (allocating nothing).</returns>
	internal static bool[]? Mark<T, TList>(TList items, Func<T, bool> shouldRemove)
		where TList : IList<T>
	{
		bool[]? drop = null;
		for (int index = 0; index < items.Count; index++)
		{
			if (shouldRemove(items[index]))
			{
				drop ??= new bool[items.Count];
				drop[index] = true;
			}
		}

		return drop;
	}

	/// <summary>
	/// Removes the elements flagged in <paramref name="drop"/> from <paramref name="index"/>, putting back
	/// the ones already removed if its comparer throws, so the index still matches the untouched storage.
	/// </summary>
	/// <param name="items">The elements <paramref name="drop"/> was marked against.</param>
	/// <param name="drop">The flags from <see cref="Mark{T, TList}"/>.</param>
	/// <param name="index">The hash index holding every element of <paramref name="items"/>.</param>
	internal static void RemoveFromIndex<T, TList>(TList items, bool[] drop, HashSet<T> index)
		where TList : IList<T>
	{
		int read = 0;
		try
		{
			for (; read < drop.Length; read++)
			{
				if (drop[read])
				{
					_ = index.Remove(items[read]);
				}
			}
		}
		catch
		{
			for (int restore = 0; restore < read; restore++)
			{
				if (drop[restore])
				{
					_ = index.Add(items[restore]);
				}
			}

			throw;
		}
	}

	/// <summary>
	/// Moves the elements not flagged in <paramref name="drop"/> to the front, preserving their order.
	/// </summary>
	/// <param name="items">The elements <paramref name="drop"/> was marked against.</param>
	/// <param name="drop">The flags from <see cref="Mark{T, TList}"/>.</param>
	/// <returns>How many elements were kept; the slots from there on are stale and the caller's to clear.</returns>
	/// <remarks>Makes no comparer call, so it cannot be interrupted part way.</remarks>
	internal static int Compact<T, TList>(TList items, bool[] drop)
		where TList : IList<T>
	{
		int write = 0;
		for (int read = 0; read < drop.Length; read++)
		{
			if (!drop[read])
			{
				items[write++] = items[read];
			}
		}

		return write;
	}

	/// <summary>
	/// Removes every element of <paramref name="items"/> that <paramref name="shouldRemove"/> selects.
	/// </summary>
	/// <param name="items">The elements.</param>
	/// <param name="shouldRemove">Called once per element, in order; returns true to drop the element.</param>
	/// <param name="index">A hash index of <paramref name="items"/> to remove the dropped elements from, or null.</param>
	/// <returns>true if anything was removed; otherwise the list is untouched, so its enumerators stay valid.</returns>
	internal static bool RemoveWhere<T>(List<T> items, Func<T, bool> shouldRemove, HashSet<T>? index)
	{
		bool[]? drop = Mark<T, List<T>>(items, shouldRemove);
		if (drop is null)
		{
			return false;
		}

		if (index is not null)
		{
			RemoveFromIndex<T, List<T>>(items, drop, index);
		}

		int kept = Compact<T, List<T>>(items, drop);
		items.RemoveRange(kept, items.Count - kept);
		return true;
	}
}
