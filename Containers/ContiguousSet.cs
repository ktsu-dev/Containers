// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.Containers;

using System.Collections;
using System.Diagnostics.CodeAnalysis;

/// <summary>
/// Represents a generic set that maintains unique elements in contiguous memory for optimal cache performance.
/// </summary>
/// <remarks>
/// A contiguous memory set maintains all unique elements in a single contiguous block of memory,
/// optimizing cache locality and memory access patterns for better performance while ensuring
/// element uniqueness.
///
/// This implementation uses a managed array for contiguous storage and a hash set for fast
/// uniqueness checks, ensuring that all elements are stored contiguously in memory while
/// providing efficient set operations.
///
/// This implementation supports:
/// <list type="bullet">
///   <item>Adding unique elements while maintaining contiguous memory layout</item>
///   <item>Removing elements by value</item>
///   <item>Fast uniqueness checks with O(1) complexity</item>
///   <item>Set operations like union, intersection, and difference</item>
///   <item>Enumeration with cache-friendly sequential access</item>
///   <item>Guaranteed contiguous memory allocation</item>
/// </list>
///
/// Performance characteristics:
/// <list type="bullet">
///   <item>Add: O(1) average for uniqueness check, O(1) amortized for insertion</item>
///   <item>Contains: O(1) average time complexity</item>
///   <item>Remove: O(n) due to element shifting to maintain contiguity</item>
///   <item>Enumeration: Optimal cache performance due to contiguous layout</item>
/// </list>
/// </remarks>
/// <typeparam name="T">The type of elements stored in the set.</typeparam>
[SuppressMessage(
	"Naming",
	"CA1710:Identifiers should have correct suffix",
	Justification = "ContiguousSet is a known collection name"
)]
public class ContiguousSet<T> : ISet<T>
#if NET5_0_OR_GREATER
		, IReadOnlySet<T>
#else
		, IReadOnlyCollection<T>
#endif
{
	/// <summary>
	/// The backing array that stores elements in contiguous memory.
	/// </summary>
	private T[] items;

	/// <summary>
	/// Incremented by every change, so an enumerator can tell the collection changed under it.
	/// </summary>
	private int version;

	/// <summary>
	/// The internal hash set used for fast uniqueness checks.
	/// </summary>
	private readonly HashSet<T> uniquenessSet;

	/// <summary>
	/// The default initial capacity for the set.
	/// </summary>
	private const int DefaultCapacity = 4;

	/// <summary>
	/// Gets the number of elements in the set.
	/// </summary>
	public int Count { get; private set; }

	/// <summary>
	/// Gets the current capacity of the set.
	/// </summary>
	public int Capacity => items.Length;

	/// <summary>
	/// Gets a value indicating whether the set is read-only.
	/// </summary>
	public bool IsReadOnly => false;

	/// <summary>
	/// Initializes a new instance of the <see cref="ContiguousSet{T}"/> class.
	/// </summary>
	public ContiguousSet()
	{
		items = new T[DefaultCapacity];
		uniquenessSet = [];
		Count = 0;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ContiguousSet{T}"/> class with the specified equality comparer.
	/// </summary>
	/// <param name="comparer">The equality comparer to use for determining element equality.</param>
	/// <exception cref="ArgumentNullException">Thrown when comparer is null.</exception>
	public ContiguousSet(IEqualityComparer<T> comparer)
	{
		Ensure.NotNull(comparer);

		items = new T[DefaultCapacity];
		uniquenessSet = new HashSet<T>(comparer);
		Count = 0;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ContiguousSet{T}"/> class with initial capacity.
	/// </summary>
	/// <param name="capacity">The initial capacity of the set.</param>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when capacity is negative.</exception>
	public ContiguousSet(int capacity)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(capacity);

		items = capacity == 0 ? [] : new T[capacity];
#if NETSTANDARD2_0
		uniquenessSet = [];
#else
		uniquenessSet = new HashSet<T>(capacity);
#endif
		Count = 0;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ContiguousSet{T}"/> class with initial capacity and equality comparer.
	/// </summary>
	/// <param name="capacity">The initial capacity of the set.</param>
	/// <param name="comparer">The equality comparer to use for determining element equality.</param>
	/// <exception cref="ArgumentNullException">Thrown when comparer is null.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when capacity is negative.</exception>
	public ContiguousSet(int capacity, IEqualityComparer<T> comparer)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(capacity);
		Ensure.NotNull(comparer);

		items = capacity == 0 ? [] : new T[capacity];
#if NETSTANDARD2_0
		uniquenessSet = new HashSet<T>(comparer);
#else
		uniquenessSet = new HashSet<T>(capacity, comparer);
#endif
		Count = 0;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ContiguousSet{T}"/> class with elements from an existing collection.
	/// </summary>
	/// <param name="collection">The collection whose elements are copied to the new contiguous set.</param>
	/// <exception cref="ArgumentNullException">Thrown when collection is null.</exception>
	public ContiguousSet(IEnumerable<T> collection)
	{
		Ensure.NotNull(collection);

		items = new T[DefaultCapacity];
		uniquenessSet = [];
		Count = 0;

		foreach (T item in collection)
		{
			Add(item);
		}
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ContiguousSet{T}"/> class with elements from an existing collection and an equality comparer.
	/// </summary>
	/// <param name="collection">The collection whose elements are copied to the new contiguous set.</param>
	/// <param name="comparer">The equality comparer to use for determining element equality.</param>
	/// <exception cref="ArgumentNullException">Thrown when collection or comparer is null.</exception>
	public ContiguousSet(IEnumerable<T> collection, IEqualityComparer<T> comparer)
	{
		Ensure.NotNull(collection);
		Ensure.NotNull(comparer);

		items = new T[DefaultCapacity];
		uniquenessSet = new HashSet<T>(comparer);
		Count = 0;

		foreach (T item in collection)
		{
			Add(item);
		}
	}

	/// <summary>
	/// Adds an element to the set if it doesn't already exist, maintaining contiguous memory layout.
	/// </summary>
	/// <param name="item">The element to add.</param>
	/// <returns>true if the element was added; false if it already exists.</returns>
	/// <remarks>
	/// This operation has O(1) average time complexity for uniqueness check and O(1) amortized for insertion.
	/// The element is added at the end of the contiguous array to maintain cache-friendly layout.
	/// </remarks>
	public bool Add(T item)
	{
		// Grow before touching the uniqueness index, so a failed grow cannot leave an item in the index
		// that the array does not hold. Only a full array pays for the extra lookup.
		if (Count == items.Length)
		{
			if (uniquenessSet.Contains(item))
			{
				return false;
			}

			Grow();
		}

		if (!uniquenessSet.Add(item))
		{
			// Element already exists
			return false;
		}

		items[Count] = item;
		Count++;
		version++;
		return true;
	}

	/// <summary>
	/// Adds an element to the set. This is the explicit interface implementation for ICollection{T}.
	/// </summary>
	/// <param name="item">The element to add.</param>
	void ICollection<T>.Add(T item) => Add(item);

	/// <summary>
	/// Removes all elements from the set.
	/// </summary>
	public void Clear()
	{
		if (SlotClearing.IsNeeded<T>())
		{
			// Clear references to help GC
			Array.Clear(items, 0, Count);
		}
		Count = 0;
		version++;
		uniquenessSet.Clear();
	}

	/// <summary>
	/// Determines whether the set contains the specified element.
	/// </summary>
	/// <param name="item">The element to locate.</param>
	/// <returns>true if the element is found; otherwise, false.</returns>
	/// <remarks>
	/// This operation has O(1) average time complexity.
	/// </remarks>
	public bool Contains(T item) => uniquenessSet.Contains(item);

	/// <summary>
	/// Copies the elements of the set to an array, starting at the specified array index.
	/// </summary>
	/// <param name="array">The destination array.</param>
	/// <param name="arrayIndex">The zero-based index in the destination array at which copying begins.</param>
	/// <exception cref="ArgumentNullException">Thrown when array is null.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when arrayIndex is negative.</exception>
	/// <exception cref="ArgumentException">Thrown when the destination array is too small.</exception>
	public void CopyTo(T[] array, int arrayIndex)
	{
		Ensure.NotNull(array);
		ArgumentOutOfRangeException.ThrowIfNegative(arrayIndex);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(arrayIndex, array.Length);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(Count, array.Length - arrayIndex);

		Array.Copy(items, 0, array, arrayIndex, Count);
	}

	/// <summary>
	/// Removes the specified element from the set.
	/// </summary>
	/// <param name="item">The element to remove.</param>
	/// <returns>true if the element was found and removed; otherwise, false.</returns>
	/// <remarks>
	/// This operation has O(n) time complexity for finding the element in the array
	/// and O(1) average time complexity for removing from the hash set.
	/// Elements are shifted to maintain contiguous memory layout.
	/// </remarks>
	public bool Remove(T item)
	{
		// Find the slot before changing anything, matching with the set's comparer so an item that is
		// equal only under a custom comparer is removed from storage as well as the hash set, and
		// comparing only same-hash pairs, so a comparer that throws leaves the set as it was (#172)
		int index = StoredSlot.IndexOf(items, Count, item, uniquenessSet.Comparer);
		if (index < 0 || !uniquenessSet.Remove(item))
		{
			// Element doesn't exist
			return false;
		}

		Count--;
		version++;
		if (index < Count)
		{
			Array.Copy(items, index + 1, items, index, Count - index);
		}

		if (SlotClearing.IsNeeded<T>())
		{
			items[Count] = default!;
		}

		return true;
	}

	/// <summary>
	/// Returns an enumerator that iterates through the set.
	/// </summary>
	/// <returns>An enumerator for the set.</returns>
	/// <remarks>
	/// The enumerator is a struct, so a <c>foreach</c> over the set itself allocates nothing and calls
	/// <see cref="Enumerator.MoveNext"/> and <see cref="Enumerator.Current"/> directly, as it does over a
	/// <see cref="HashSet{T}"/> (ktsu-dev/Containers#134).
	/// </remarks>
	public Enumerator GetEnumerator() => new(this);

	/// <inheritdoc />
	IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();

	/// <summary>
	/// Returns an enumerator that iterates through the set.
	/// </summary>
	/// <returns>An enumerator for the set.</returns>
	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

	/// <summary>
	/// Enumerates the elements of a <see cref="ContiguousSet{T}"/> without allocating.
	/// </summary>
	/// <remarks>
	/// The version is captured when the enumerator is created, not on the first <see cref="MoveNext"/>, and every
	/// <see cref="MoveNext"/> throws <see cref="InvalidOperationException"/> once the set has changed, as
	/// <see cref="HashSet{T}"/>'s enumerator does.
	/// </remarks>
	[System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1815:Override equals and operator equals on value types", Justification = "An enumerator is not compared, like List<T>.Enumerator.")]
	public struct Enumerator : IEnumerator<T>
	{
		private readonly ContiguousSet<T> owner;
		private readonly int expected;
		private int index;

		internal Enumerator(ContiguousSet<T> owner)
		{
			this.owner = owner;
			expected = owner.version;
			index = 0;
			Current = default!;
		}

		/// <summary>
		/// Gets the element at the enumerator's position.
		/// </summary>
		public T Current { readonly get; private set; }

		/// <inheritdoc />
		readonly object? IEnumerator.Current => Current;

		/// <summary>
		/// Advances to the next element.
		/// </summary>
		/// <returns><see langword="true"/> if there was another element; <see langword="false"/> at the end.</returns>
		/// <exception cref="InvalidOperationException">The set was modified after the enumerator was created.</exception>
		public bool MoveNext()
		{
			Enumeration.ThrowIfModified(expected, owner.version);

			if (index < owner.Count)
			{
				Current = owner.items[index];
				index++;
				return true;
			}

			Current = default!;
			return false;
		}

		/// <summary>
		/// Moves the enumerator back before the first element.
		/// </summary>
		/// <exception cref="InvalidOperationException">The set was modified after the enumerator was created.</exception>
		public void Reset()
		{
			Enumeration.ThrowIfModified(expected, owner.version);
			index = 0;
			Current = default!;
		}

		/// <inheritdoc />
		public readonly void Dispose()
		{
		}
	}

	/// <summary>
	/// Modifies the current set to contain all elements that are present in itself, the specified collection, or both.
	/// </summary>
	/// <param name="other">The collection to compare to the current set.</param>
	/// <exception cref="ArgumentNullException">Thrown when other is null.</exception>
	public void UnionWith(IEnumerable<T> other)
	{
		Ensure.NotNull(other);

		if (ReferenceEquals(other, this))
		{
			return;
		}

		// A lazy view over this set would throw after the first addition (ktsu-dev/Containers#169)
		foreach (T item in Enumeration.Detached(other))
		{
			Add(item);
		}
	}

	/// <summary>
	/// Modifies the current set to contain only elements that are present in that set and in the specified collection.
	/// </summary>
	/// <param name="other">The collection to compare to the current set.</param>
	/// <exception cref="ArgumentNullException">Thrown when other is null.</exception>
	public void IntersectWith(IEnumerable<T> other)
	{
		Ensure.NotNull(other);

		HashSet<T> otherSet = new(other, uniquenessSet.Comparer);

		// Remove items that are not in the other collection
		RemoveWhere(item => !otherSet.Contains(item));
	}

	/// <summary>
	/// Removes all elements in the specified collection from the current set.
	/// </summary>
	/// <param name="other">The collection of items to remove from the set.</param>
	/// <exception cref="ArgumentNullException">Thrown when other is null.</exception>
	public void ExceptWith(IEnumerable<T> other)
	{
		Ensure.NotNull(other);

		// Removing while enumerating this set would skip or throw; excepting a set from itself empties it
		if (ReferenceEquals(other, this))
		{
			Clear();
			return;
		}

		HashSet<T> otherSet = new(other, uniquenessSet.Comparer);

		// Remove matching items in one compaction pass rather than one rescan and shift each
		RemoveWhere(otherSet.Contains);
	}

	/// <summary>
	/// Modifies the current set to contain only elements that are present either in that set or in the specified collection, but not both.
	/// </summary>
	/// <param name="other">The collection to compare to the current set.</param>
	/// <exception cref="ArgumentNullException">Thrown when other is null.</exception>
	public void SymmetricExceptWith(IEnumerable<T> other)
	{
		Ensure.NotNull(other);

		HashSet<T> otherSet = new(other, uniquenessSet.Comparer);

		// Remove items that are in both sets
		RemoveWhere(otherSet.Remove);

		// Add remaining items from other set (items that were only in other)
		foreach (T item in otherSet)
		{
			Add(item);
		}
	}

	/// <summary>
	/// Removes every element that matches <paramref name="shouldRemove"/> in a single compaction pass.
	/// </summary>
	/// <param name="shouldRemove">Called once per element, in order; returns true to drop the element.</param>
	/// <remarks>
	/// O(n), and preserves the order of the elements that remain. Calling <see cref="Remove"/> once per
	/// dropped element would rescan and shift the array each time, which is O(n²) when most elements go.
	/// Goes through <see cref="TwoPassRemoval"/>, so a comparer that throws leaves the set as it was.
	/// </remarks>
	private void RemoveWhere(Func<T, bool> shouldRemove)
	{
		ArraySegment<T> live = new(items, 0, Count);
		bool[]? drop = TwoPassRemoval.Mark<T, ArraySegment<T>>(live, shouldRemove);
		if (drop is null)
		{
			return;
		}

		TwoPassRemoval.RemoveFromIndex<T, ArraySegment<T>>(live, drop, uniquenessSet);
		int write = TwoPassRemoval.Compact<T, ArraySegment<T>>(live, drop);

		if (SlotClearing.IsNeeded<T>())
		{
			Array.Clear(items, write, Count - write);
		}

		Count = write;
		version++;
	}

	/// <summary>
	/// Determines whether the current set is a subset of the specified collection.
	/// </summary>
	/// <param name="other">The collection to compare to the current set.</param>
	/// <returns>true if the current set is a subset of other; otherwise, false.</returns>
	/// <exception cref="ArgumentNullException">Thrown when other is null.</exception>
	public bool IsSubsetOf(IEnumerable<T> other)
	{
		Ensure.NotNull(other);
		return uniquenessSet.IsSubsetOf(other);
	}

	/// <summary>
	/// Determines whether the current set is a superset of the specified collection.
	/// </summary>
	/// <param name="other">The collection to compare to the current set.</param>
	/// <returns>true if the current set is a superset of other; otherwise, false.</returns>
	/// <exception cref="ArgumentNullException">Thrown when other is null.</exception>
	public bool IsSupersetOf(IEnumerable<T> other)
	{
		Ensure.NotNull(other);
		return uniquenessSet.IsSupersetOf(other);
	}

	/// <summary>
	/// Determines whether the current set is a proper subset of the specified collection.
	/// </summary>
	/// <param name="other">The collection to compare to the current set.</param>
	/// <returns>true if the current set is a proper subset of other; otherwise, false.</returns>
	/// <exception cref="ArgumentNullException">Thrown when other is null.</exception>
	public bool IsProperSubsetOf(IEnumerable<T> other)
	{
		Ensure.NotNull(other);
		return uniquenessSet.IsProperSubsetOf(other);
	}

	/// <summary>
	/// Determines whether the current set is a proper superset of the specified collection.
	/// </summary>
	/// <param name="other">The collection to compare to the current set.</param>
	/// <returns>true if the current set is a proper superset of other; otherwise, false.</returns>
	/// <exception cref="ArgumentNullException">Thrown when other is null.</exception>
	public bool IsProperSupersetOf(IEnumerable<T> other)
	{
		Ensure.NotNull(other);
		return uniquenessSet.IsProperSupersetOf(other);
	}

	/// <summary>
	/// Determines whether the current set and a specified collection share common elements.
	/// </summary>
	/// <param name="other">The collection to compare to the current set.</param>
	/// <returns>true if the current set and other share at least one common element; otherwise, false.</returns>
	/// <exception cref="ArgumentNullException">Thrown when other is null.</exception>
	public bool Overlaps(IEnumerable<T> other)
	{
		Ensure.NotNull(other);
		return uniquenessSet.Overlaps(other);
	}

	/// <summary>
	/// Determines whether the current set and the specified collection contain the same elements.
	/// </summary>
	/// <param name="other">The collection to compare to the current set.</param>
	/// <returns>true if the current set is equal to other; otherwise, false.</returns>
	/// <exception cref="ArgumentNullException">Thrown when other is null.</exception>
	public bool SetEquals(IEnumerable<T> other)
	{
		Ensure.NotNull(other);
		return uniquenessSet.SetEquals(other);
	}

	/// <summary>
	/// Ensures that the set has enough capacity for the specified number of elements.
	/// </summary>
	/// <param name="capacity">The minimum capacity required.</param>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when capacity is negative.</exception>
	/// <remarks>
	/// This method can be used to pre-allocate memory and avoid multiple reallocations
	/// when the final size is known in advance. This maintains the contiguous memory guarantee.
	/// </remarks>
	public void EnsureCapacity(int capacity)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(capacity);

		if (items.Length < capacity)
		{
			Grow(capacity);
		}

#if !NETSTANDARD2_0
		// Presize the hash index too, or it rehashes its way up to the final size as the elements arrive.
		uniquenessSet.EnsureCapacity(capacity);
#endif
	}

	/// <summary>
	/// Sets the capacity to the actual number of elements, reducing memory usage.
	/// </summary>
	/// <remarks>
	/// This method creates a new contiguous memory block sized exactly for the current elements,
	/// potentially reducing memory usage while maintaining the contiguous memory guarantee.
	/// </remarks>
	public void TrimExcess()
	{
		if (Count < items.Length * 0.9) // Only trim if there's significant unused space
		{
			T[] newItems = Count == 0 ? [] : new T[Count];
			Array.Copy(items, newItems, Count);
			items = newItems;
		}

		// The hash index is the larger of the two structures, and it keeps its peak size until it is trimmed itself.
		uniquenessSet.TrimExcess();
	}

	/// <summary>
	/// Gets a read-only span representing the elements in the set.
	/// </summary>
	/// <returns>A read-only span over the set's elements.</returns>
	/// <remarks>
	/// This method provides direct access to the contiguous memory, enabling high-performance
	/// operations and interoperability with other APIs that work with spans. The span is read-only
	/// because writing an element through it would bypass the uniqueness index.
	/// </remarks>
	public ReadOnlySpan<T> AsSpan() => new(items, 0, Count);

	/// <summary>
	/// Gets a read-only span representing the elements in the set.
	/// </summary>
	/// <returns>A read-only span over the set's elements.</returns>
	/// <remarks>
	/// This method provides direct read-only access to the contiguous memory, enabling high-performance
	/// operations while preventing modifications.
	/// </remarks>
	public ReadOnlySpan<T> AsReadOnlySpan() => new(items, 0, Count);

	/// <summary>
	/// Creates a shallow copy of the set.
	/// </summary>
	/// <returns>A new set containing all elements from the original set with contiguous memory layout.</returns>
	public ContiguousSet<T> Clone()
	{
		ContiguousSet<T> clone = new(Count, uniquenessSet.Comparer);
		Array.Copy(items, clone.items, Count);
		clone.Count = Count;
		foreach (T item in items.AsSpan(0, Count))
		{
			clone.uniquenessSet.Add(item);
		}
		return clone;
	}

	/// <summary>
	/// Grows the set's capacity.
	/// </summary>
	/// <param name="minimumCapacity">The minimum required capacity.</param>
	private void Grow(int minimumCapacity = 0)
	{
		int newCapacity = Growth.NextCapacity(items.Length, minimumCapacity, DefaultCapacity);
		T[] newItems = new T[newCapacity];
		Array.Copy(items, newItems, Count);
		items = newItems;
	}
}
