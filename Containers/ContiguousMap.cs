// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.Containers;

using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

/// <summary>
/// Represents a generic map/dictionary that maintains key-value pairs in contiguous memory for optimal cache performance.
/// </summary>
/// <remarks>
/// A contiguous memory map maintains all key-value pairs in a single contiguous block of memory,
/// optimizing cache locality and memory access patterns for better performance.
///
/// This implementation uses a managed array for contiguous storage of entries and a dictionary
/// for fast key-based lookups, ensuring that all key-value pairs are stored contiguously in
/// memory while providing efficient map operations.
///
/// This implementation supports:
/// <list type="bullet">
///   <item>Adding key-value pairs while maintaining contiguous memory layout</item>
///   <item>Removing key-value pairs by key</item>
///   <item>Fast key lookup with O(1) complexity</item>
///   <item>Accessing values by key with O(1) complexity</item>
///   <item>Enumeration with cache-friendly sequential access</item>
///   <item>Guaranteed contiguous memory allocation</item>
/// </list>
///
/// Performance characteristics:
/// <list type="bullet">
///   <item>Add: O(1) average for key lookup, O(1) amortized for insertion</item>
///   <item>Access by key: O(1) average time complexity</item>
///   <item>Remove: O(n) due to element shifting to maintain contiguity</item>
///   <item>Enumeration: Optimal cache performance due to contiguous layout</item>
/// </list>
/// </remarks>
/// <typeparam name="TKey">The type of keys in the map.</typeparam>
/// <typeparam name="TValue">The type of values in the map.</typeparam>
[SuppressMessage(
	"Naming",
	"CA1710:Identifiers should have correct suffix",
	Justification = "ContiguousMap is a known collection name"
)]
public class ContiguousMap<TKey, TValue>
	: IDictionary<TKey, TValue>,
		IReadOnlyDictionary<TKey, TValue>,
		IVersionedEntries<TKey, TValue>
	where TKey : notnull
{
	/// <summary>
	/// Represents a key-value pair stored in the map.
	/// </summary>
	/// <remarks>
	/// Initializes a new instance of the <see cref="Entry"/> struct.
	/// </remarks>
	/// <param name="key">The key of the entry.</param>
	/// <param name="value">The value of the entry.</param>
	public struct Entry(TKey key, TValue value) : IEquatable<Entry>
	{
		/// <summary>
		/// The value of the entry. A field rather than an auto-property so the map can hand out a
		/// reference to it from <see cref="GetValueRefOrNullRef"/> without exposing the key.
		/// </summary>
		internal TValue storedValue = value;

		/// <summary>
		/// Gets the key of the entry.
		/// </summary>
		public readonly TKey Key { get; } = key;

		/// <summary>
		/// Gets the value of the entry.
		/// </summary>
		public readonly TValue Value => storedValue;

		/// <summary>
		/// Determines whether the specified object is equal to the current entry.
		/// </summary>
		/// <param name="obj">The object to compare with the current entry.</param>
		/// <returns>true if the specified object is equal to the current entry; otherwise, false.</returns>
		public override readonly bool Equals(object? obj) =>
			obj is Entry other
			&& EqualityComparer<TKey>.Default.Equals(Key, other.Key)
			&& EqualityComparer<TValue>.Default.Equals(Value, other.Value);

		/// <summary>
		/// Determines whether the current entry is equal to another entry.
		/// </summary>
		/// <param name="other">An entry to compare with this entry.</param>
		/// <returns>true if the current entry is equal to the other parameter; otherwise, false.</returns>
		public readonly bool Equals(Entry other) =>
			EqualityComparer<TKey>.Default.Equals(Key, other.Key)
			&& EqualityComparer<TValue>.Default.Equals(Value, other.Value);

		/// <summary>
		/// Returns the hash code for this entry.
		/// </summary>
		/// <returns>A 32-bit signed integer hash code.</returns>
		public override readonly int GetHashCode()
		{
#if NETSTANDARD2_0
			int hash = 17;
			hash = (hash * 31) + (Key?.GetHashCode() ?? 0);
			hash = (hash * 31) + (Value?.GetHashCode() ?? 0);
			return hash;
#else
			return HashCode.Combine(Key, Value);
#endif
		}

		/// <summary>
		/// Determines whether two entries are equal.
		/// </summary>
		/// <param name="left">The first entry to compare.</param>
		/// <param name="right">The second entry to compare.</param>
		/// <returns>true if the entries are equal; otherwise, false.</returns>
		public static bool operator ==(Entry left, Entry right) => left.Equals(right);

		/// <summary>
		/// Determines whether two entries are not equal.
		/// </summary>
		/// <param name="left">The first entry to compare.</param>
		/// <param name="right">The second entry to compare.</param>
		/// <returns>true if the entries are not equal; otherwise, false.</returns>
		public static bool operator !=(Entry left, Entry right) => !(left == right);
	}

	/// <summary>
	/// The backing array that stores key-value pairs in contiguous memory.
	/// </summary>
	private Entry[] items;

	/// <summary>
	/// Incremented by every change, so an enumerator can tell the collection changed under it.
	/// </summary>
	private int version;

	/// <inheritdoc />
	int IVersionedEntries<TKey, TValue>.Version => version;

	/// <inheritdoc />
	TKey IVersionedEntries<TKey, TValue>.KeyAt(int index) => items[index].Key;

	/// <inheritdoc />
	TValue IVersionedEntries<TKey, TValue>.ValueAt(int index) => items[index].Value;

	/// <summary>
	/// The internal dictionary used for fast key-based lookups to array indices.
	/// </summary>
	private readonly Dictionary<TKey, int> keyToIndex;

	/// <summary>
	/// The default initial capacity for the map.
	/// </summary>
	private const int DefaultCapacity = 4;

	/// <summary>
	/// Gets the number of key-value pairs in the map.
	/// </summary>
	public int Count { get; private set; }

	/// <summary>
	/// Gets the current capacity of the map.
	/// </summary>
	public int Capacity => items.Length;

	/// <summary>
	/// Gets a value indicating whether the map is read-only.
	/// </summary>
	public bool IsReadOnly => false;

	/// <summary>
	/// Gets or sets the value associated with the specified key.
	/// </summary>
	/// <param name="key">The key of the value to get or set.</param>
	/// <returns>The value associated with the specified key.</returns>
	/// <exception cref="ArgumentNullException">Thrown when key is null.</exception>
	/// <exception cref="KeyNotFoundException">Thrown when getting a value and the key is not found.</exception>
	public TValue this[TKey key]
	{
		get
		{
			NullKey.ThrowIfNull(key);

			return !keyToIndex.TryGetValue(key, out int index)
				? throw new KeyNotFoundException($"The key '{key}' was not found in the map.")
				: items[index].Value;
		}
		set
		{
			NullKey.ThrowIfNull(key);

			if (keyToIndex.TryGetValue(key, out int index))
			{
				// Key exists, update the value and keep the key that was stored first
				items[index] = new Entry(items[index].Key, value);
				version++;
			}
			else
			{
				// Key doesn't exist, add new entry
				if (Count == items.Length)
				{
					Grow();
				}

				index = Count;
				items[index] = new Entry(key, value);
				keyToIndex[key] = index;
				Count++;
				version++;
			}
		}
	}

	/// <summary>
	/// Gets a collection containing the keys in the map.
	/// </summary>
	public ICollection<TKey> Keys => new KeyCollection(this);

	/// <summary>
	/// Gets a collection containing the values in the map.
	/// </summary>
	public ICollection<TValue> Values => new ValueCollection(this);

	/// <summary>
	/// Gets the keys in the map (read-only).
	/// </summary>
	IEnumerable<TKey> IReadOnlyDictionary<TKey, TValue>.Keys => Keys;

	/// <summary>
	/// Gets the values in the map (read-only).
	/// </summary>
	IEnumerable<TValue> IReadOnlyDictionary<TKey, TValue>.Values => Values;

	/// <summary>
	/// Initializes a new instance of the <see cref="ContiguousMap{TKey, TValue}"/> class.
	/// </summary>
	public ContiguousMap()
	{
		items = new Entry[DefaultCapacity];
		keyToIndex = [];
		Count = 0;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ContiguousMap{TKey, TValue}"/> class with the specified key equality comparer.
	/// </summary>
	/// <param name="comparer">The equality comparer to use for keys.</param>
	/// <exception cref="ArgumentNullException">Thrown when comparer is null.</exception>
	public ContiguousMap(IEqualityComparer<TKey> comparer)
	{
		Ensure.NotNull(comparer);

		items = new Entry[DefaultCapacity];
		keyToIndex = new Dictionary<TKey, int>(comparer);
		Count = 0;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ContiguousMap{TKey, TValue}"/> class with initial capacity.
	/// </summary>
	/// <param name="capacity">The initial capacity of the map.</param>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when capacity is negative.</exception>
	public ContiguousMap(int capacity)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(capacity);

		items = capacity == 0 ? [] : new Entry[capacity];
		keyToIndex = new Dictionary<TKey, int>(capacity);
		Count = 0;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ContiguousMap{TKey, TValue}"/> class with initial capacity and key equality comparer.
	/// </summary>
	/// <param name="capacity">The initial capacity of the map.</param>
	/// <param name="comparer">The equality comparer to use for keys.</param>
	/// <exception cref="ArgumentNullException">Thrown when comparer is null.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when capacity is negative.</exception>
	public ContiguousMap(int capacity, IEqualityComparer<TKey> comparer)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(capacity);
		Ensure.NotNull(comparer);

		items = capacity == 0 ? [] : new Entry[capacity];
		keyToIndex = new Dictionary<TKey, int>(capacity, comparer);
		Count = 0;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ContiguousMap{TKey, TValue}"/> class with key-value pairs from an existing dictionary.
	/// </summary>
	/// <param name="dictionary">The dictionary whose key-value pairs are copied to the new contiguous map.</param>
	/// <exception cref="ArgumentNullException">Thrown when dictionary is null or contains a null key.</exception>
	public ContiguousMap(IDictionary<TKey, TValue> dictionary)
	{
		Ensure.NotNull(dictionary);

		int capacity = dictionary.Count == 0 ? DefaultCapacity : dictionary.Count;
		items = new Entry[capacity];
		keyToIndex = [];
		Count = 0;

		foreach (KeyValuePair<TKey, TValue> pair in dictionary)
		{
			NullKey.ThrowIfNullIn(pair.Key);
			Add(pair.Key, pair.Value);
		}
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ContiguousMap{TKey, TValue}"/> class with key-value pairs from an existing dictionary and a key equality comparer.
	/// </summary>
	/// <param name="dictionary">The dictionary whose key-value pairs are copied to the new contiguous map.</param>
	/// <param name="comparer">The equality comparer to use for keys.</param>
	/// <exception cref="ArgumentNullException">Thrown when dictionary or comparer is null, or dictionary contains a null key.</exception>
	public ContiguousMap(IDictionary<TKey, TValue> dictionary, IEqualityComparer<TKey> comparer)
	{
		Ensure.NotNull(dictionary);
		Ensure.NotNull(comparer);

		int capacity = dictionary.Count == 0 ? DefaultCapacity : dictionary.Count;
		items = new Entry[capacity];
		keyToIndex = new Dictionary<TKey, int>(comparer);
		Count = 0;

		foreach (KeyValuePair<TKey, TValue> pair in dictionary)
		{
			NullKey.ThrowIfNullIn(pair.Key);
			Add(pair.Key, pair.Value);
		}
	}

	/// <summary>
	/// Adds a key-value pair to the map, maintaining contiguous memory layout.
	/// </summary>
	/// <param name="key">The key of the element to add.</param>
	/// <param name="value">The value of the element to add.</param>
	/// <exception cref="ArgumentNullException">Thrown when key is null.</exception>
	/// <exception cref="ArgumentException">Thrown when a key with the same value already exists.</exception>
	/// <remarks>
	/// This operation has O(1) average time complexity.
	/// The key-value pair is added at the end of the contiguous array.
	/// </remarks>
	public void Add(TKey key, TValue value)
	{
		NullKey.ThrowIfNull(key);

		if (keyToIndex.ContainsKey(key))
		{
			throw new ArgumentException(
				$"An element with the key '{key}' already exists.",
				nameof(key)
			);
		}

		if (Count == items.Length)
		{
			Grow();
		}

		int index = Count;
		items[index] = new Entry(key, value);
		keyToIndex[key] = index;
		Count++;
		version++;
	}

	/// <summary>
	/// Removes the element with the specified key from the map.
	/// </summary>
	/// <param name="key">The key of the element to remove.</param>
	/// <returns>true if the element was found and removed; otherwise, false.</returns>
	/// <exception cref="ArgumentNullException">Thrown when key is null.</exception>
	/// <remarks>
	/// This operation has O(n) time complexity as it may need to update indices after removal
	/// and shift elements to maintain contiguous memory layout.
	/// </remarks>
	public bool Remove(TKey key)
	{
		NullKey.ThrowIfNull(key);

		if (!keyToIndex.TryGetValue(key, out int index))
		{
			return false;
		}

		// Remove from the array by shifting elements
		Count--;
		version++;
		if (index < Count)
		{
			Array.Copy(items, index + 1, items, index, Count - index);
		}

		if (SlotClearing.IsNeeded<Entry>())
		{
			items[Count] = default;
		}

		keyToIndex.Remove(key);

		// Update indices in the dictionary for all elements after the removed one
		for (int i = index; i < Count; i++)
		{
			TKey itemKey = items[i].Key;
			keyToIndex[itemKey] = i;
		}

		return true;
	}

	/// <summary>
	/// Removes every element that matches a predicate, keeping the rest in insertion order.
	/// </summary>
	/// <param name="match">The predicate that returns true for each element to remove.</param>
	/// <returns>The number of elements removed.</returns>
	/// <exception cref="ArgumentNullException">Thrown when match is null.</exception>
	/// <remarks>
	/// This operation is O(n) however many elements it removes: the kept elements are moved down once and
	/// reindexed once, where removing them one at a time with <see cref="Remove(TKey)"/> costs O(n) each, so
	/// evicting the oldest k elements that way is O(n * k) (ktsu-dev/Containers#101). If the predicate throws, the
	/// elements removed before it threw stay removed and every other element is kept.
	/// </remarks>
	public int RemoveWhere(Predicate<KeyValuePair<TKey, TValue>> match)
	{
		Ensure.NotNull(match);

		int write = 0;
		int read = 0;
		try
		{
			for (; read < Count; read++)
			{
				Entry entry = items[read];
				if (match(new KeyValuePair<TKey, TValue>(entry.Key, entry.Value)))
				{
					keyToIndex.Remove(entry.Key);
					continue;
				}

				MoveEntry(read, write);
				write++;
			}
		}
		finally
		{
			// Normally nothing is left to move. After a throwing predicate, keep every element it had not decided on.
			for (; read < Count; read++)
			{
				MoveEntry(read, write);
				write++;
			}

			int removed = Count - write;
			if (removed > 0)
			{
				if (SlotClearing.IsNeeded<Entry>())
				{
					Array.Clear(items, write, removed);
				}

				Count = write;
				version++;
			}
		}

		return read - write;
	}

	/// <summary>
	/// Moves the entry at <paramref name="from"/> down to <paramref name="to"/> and reindexes it.
	/// </summary>
	private void MoveEntry(int from, int to)
	{
		if (from != to)
		{
			Entry entry = items[from];
			items[to] = entry;
			keyToIndex[entry.Key] = to;
		}
	}

	/// <summary>
	/// Determines whether the map contains the specified key.
	/// </summary>
	/// <param name="key">The key to locate.</param>
	/// <returns>true if the key is found; otherwise, false.</returns>
	/// <exception cref="ArgumentNullException">Thrown when key is null.</exception>
	/// <remarks>
	/// This operation has O(1) average time complexity.
	/// </remarks>
	public bool ContainsKey(TKey key)
	{
		NullKey.ThrowIfNull(key);
		return keyToIndex.ContainsKey(key);
	}

	/// <summary>
	/// Gets the value associated with the specified key.
	/// </summary>
	/// <param name="key">The key whose value to get.</param>
	/// <param name="value">When this method returns, the value associated with the specified key, if found; otherwise, the default value.</param>
	/// <returns>true if the key was found; otherwise, false.</returns>
	/// <exception cref="ArgumentNullException">Thrown when key is null.</exception>
	/// <remarks>
	/// This operation has O(1) average time complexity.
	/// </remarks>
	public bool TryGetValue(TKey key, [MaybeNullWhen(false)] out TValue value)
	{
		NullKey.ThrowIfNull(key);

		if (keyToIndex.TryGetValue(key, out int index))
		{
			value = items[index].Value;
			return true;
		}

		value = default;
		return false;
	}

	/// <summary>
	/// Adds a key-value pair to the map.
	/// </summary>
	/// <param name="item">The key-value pair to add.</param>
	/// <exception cref="ArgumentException">Thrown when a key with the same value already exists.</exception>
	public void Add(KeyValuePair<TKey, TValue> item) => Add(item.Key, item.Value);

	/// <summary>
	/// Removes all key-value pairs from the map.
	/// </summary>
	public void Clear()
	{
		version++;
		if (SlotClearing.IsNeeded<Entry>())
		{
			// Clear references to help GC
			Array.Clear(items, 0, Count);
		}
		Count = 0;
		keyToIndex.Clear();
	}

	/// <summary>
	/// Determines whether the map contains the specified key-value pair.
	/// </summary>
	/// <param name="item">The key-value pair to locate.</param>
	/// <returns>true if the key-value pair is found; otherwise, false.</returns>
	/// <exception cref="ArgumentNullException">Thrown when the key of <paramref name="item"/> is null.</exception>
	public bool Contains(KeyValuePair<TKey, TValue> item) => PairLookup.Contains(this, item);

	/// <summary>
	/// Copies the key-value pairs of the map to an array, starting at the specified array index.
	/// </summary>
	/// <param name="array">The destination array.</param>
	/// <param name="arrayIndex">The zero-based index in the destination array at which copying begins.</param>
	/// <exception cref="ArgumentNullException">Thrown when array is null.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when arrayIndex is negative.</exception>
	/// <exception cref="ArgumentException">Thrown when the destination array is too small.</exception>
	public void CopyTo(KeyValuePair<TKey, TValue>[] array, int arrayIndex)
	{
		Ensure.NotNull(array);
		ArgumentOutOfRangeException.ThrowIfNegative(arrayIndex);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(arrayIndex, array.Length);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(Count, array.Length - arrayIndex);

		for (int i = 0; i < Count; i++)
		{
			Entry entry = items[i];
			array[arrayIndex + i] = new KeyValuePair<TKey, TValue>(entry.Key, entry.Value);
		}
	}

	/// <summary>
	/// Removes the specified key-value pair from the map.
	/// </summary>
	/// <param name="item">The key-value pair to remove.</param>
	/// <returns>true if the key-value pair was found and removed; otherwise, false.</returns>
	/// <exception cref="ArgumentNullException">Thrown when the key of <paramref name="item"/> is null.</exception>
	public bool Remove(KeyValuePair<TKey, TValue> item) => PairLookup.Contains(this, item) && Remove(item.Key);

	/// <summary>
	/// Returns an enumerator that iterates through the map.
	/// </summary>
	/// <returns>An enumerator for the map.</returns>
	/// <remarks>
	/// The enumerator is a struct, so a <c>foreach</c> over the map itself allocates nothing and calls
	/// <see cref="Enumerator.MoveNext"/> and <see cref="Enumerator.Current"/> directly, as it does over a
	/// <see cref="Dictionary{TKey, TValue}"/> (ktsu-dev/Containers#134).
	/// </remarks>
	public Enumerator GetEnumerator() => new(this);

	/// <inheritdoc />
	IEnumerator<KeyValuePair<TKey, TValue>> IEnumerable<KeyValuePair<TKey, TValue>>.GetEnumerator() => GetEnumerator();

	/// <summary>
	/// Returns an enumerator that iterates through the map.
	/// </summary>
	/// <returns>An enumerator for the map.</returns>
	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

	/// <summary>
	/// Enumerates the elements of a <see cref="ContiguousMap{TKey, TValue}"/> without allocating.
	/// </summary>
	/// <remarks>
	/// The version is captured when the enumerator is created, not on the first <see cref="MoveNext"/>, and every
	/// <see cref="MoveNext"/> throws <see cref="InvalidOperationException"/> once the map has changed, as
	/// <see cref="Dictionary{TKey, TValue}"/>'s enumerator does.
	/// </remarks>
	[System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1815:Override equals and operator equals on value types", Justification = "An enumerator is not compared, like List<T>.Enumerator.")]
	public struct Enumerator : IEnumerator<KeyValuePair<TKey, TValue>>
	{
		private readonly ContiguousMap<TKey, TValue> owner;
		private readonly int expected;
		private int index;

		internal Enumerator(ContiguousMap<TKey, TValue> owner)
		{
			this.owner = owner;
			expected = owner.version;
			index = 0;
			Current = default!;
		}

		/// <summary>
		/// Gets the element at the enumerator's position.
		/// </summary>
		public KeyValuePair<TKey, TValue> Current { readonly get; private set; }

		/// <inheritdoc />
		readonly object? IEnumerator.Current => Current;

		/// <summary>
		/// Advances to the next element.
		/// </summary>
		/// <returns><see langword="true"/> if there was another element; <see langword="false"/> at the end.</returns>
		/// <exception cref="InvalidOperationException">The map was modified after the enumerator was created.</exception>
		public bool MoveNext()
		{
			Enumeration.ThrowIfModified(expected, owner.version);

			if (index < owner.Count)
			{
				Current = new(owner.items[index].Key, owner.items[index].Value);
				index++;
				return true;
			}

			Current = default!;
			return false;
		}

		/// <summary>
		/// Moves the enumerator back before the first element.
		/// </summary>
		/// <exception cref="InvalidOperationException">The map was modified after the enumerator was created.</exception>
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
	/// Ensures that the map has enough capacity for the specified number of elements.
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
		keyToIndex.EnsureCapacity(capacity);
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
			Entry[] newItems = Count == 0 ? [] : new Entry[Count];
			Array.Copy(items, newItems, Count);
			items = newItems;
		}

#if !NETSTANDARD2_0
		// The hash index is the larger of the two structures, and it keeps its peak size until it is trimmed itself.
		keyToIndex.TrimExcess();
#endif
	}

	/// <summary>
	/// Gets a read-only span representing the entries in the map.
	/// </summary>
	/// <returns>A read-only span over the map's entries.</returns>
	/// <remarks>
	/// This method provides direct access to the contiguous memory, enabling high-performance
	/// operations and interoperability with other APIs that work with spans. The span is read-only
	/// because writing an entry through it would change a key without updating the key index; use
	/// <see cref="GetValueRefOrNullRef"/> to update a value in place.
	/// </remarks>
	public ReadOnlySpan<Entry> AsSpan() => new(items, 0, Count);

	/// <summary>
	/// Gets a reference to the value stored for the specified key, or a null reference if the key is not in the map.
	/// </summary>
	/// <param name="key">The key whose value to get.</param>
	/// <returns>
	/// A reference to the stored value, which can be read or written in place, or a null reference when
	/// <paramref name="key"/> is not found. Test for the latter with <c>Unsafe.IsNullRef</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when key is null.</exception>
	/// <remarks>
	/// The key cannot be changed through the returned reference, so the key index stays consistent.
	/// The reference is valid only until the map is next added to or removed from, since either can move
	/// the entry; writing through it does not invalidate enumerators, matching
	/// <c>CollectionsMarshal.GetValueRefOrNullRef</c>.
	/// </remarks>
	public ref TValue GetValueRefOrNullRef(TKey key)
	{
		NullKey.ThrowIfNull(key);

		if (keyToIndex.TryGetValue(key, out int index))
		{
			return ref items[index].storedValue;
		}

		return ref MemoryMarshal.GetReference(Span<TValue>.Empty);
	}

	/// <summary>
	/// Gets a read-only span representing the entries in the map.
	/// </summary>
	/// <returns>A read-only span over the map's entries.</returns>
	/// <remarks>
	/// This method provides direct read-only access to the contiguous memory, enabling high-performance
	/// operations while preventing modifications.
	/// </remarks>
	public ReadOnlySpan<Entry> AsReadOnlySpan() => new(items, 0, Count);

	/// <summary>
	/// Copies the keys of the map, in insertion order, into the start of <paramref name="destination"/>.
	/// </summary>
	/// <param name="destination">The span to fill. It must hold at least <see cref="Count"/> elements.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="destination"/> is shorter than <see cref="Count"/>.</exception>
	/// <remarks>
	/// O(n), with no allocation. For indexed access without any copy, use <see cref="AsReadOnlySpan"/> and read
	/// <see cref="Entry.Key"/>.
	/// </remarks>
	public void CopyKeysTo(Span<TKey> destination)
	{
		if (destination.Length < Count)
		{
			throw new ArgumentException(
				$"The destination span holds {destination.Length} elements, but the map has {Count}.",
				nameof(destination)
			);
		}

		for (int i = 0; i < Count; i++)
		{
			destination[i] = items[i].Key;
		}
	}

	/// <summary>
	/// Copies the values of the map, in insertion order, into the start of <paramref name="destination"/>.
	/// </summary>
	/// <param name="destination">The span to fill. It must hold at least <see cref="Count"/> elements.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="destination"/> is shorter than <see cref="Count"/>.</exception>
	/// <remarks>
	/// O(n), with no allocation. For indexed access without any copy, use <see cref="AsReadOnlySpan"/> and read
	/// <see cref="Entry.Value"/>.
	/// </remarks>
	public void CopyValuesTo(Span<TValue> destination)
	{
		if (destination.Length < Count)
		{
			throw new ArgumentException(
				$"The destination span holds {destination.Length} elements, but the map has {Count}.",
				nameof(destination)
			);
		}

		for (int i = 0; i < Count; i++)
		{
			destination[i] = items[i].Value;
		}
	}

	/// <summary>
	/// Copies the keys in the map into a new array and returns a span over it.
	/// </summary>
	/// <returns>A read-only span over a new array holding the map's keys, in insertion order.</returns>
	/// <remarks>
	/// Despite the name this is not a view: every call allocates an array and copies all n keys, so calling it
	/// inside an indexed loop is O(n²). Use <see cref="CopyKeysTo"/> to fill a buffer you own, or
	/// <see cref="AsReadOnlySpan"/> for zero-copy access to <see cref="Entry.Key"/>.
	/// </remarks>
	[Obsolete("GetKeysSpan allocates and copies every key on each call. Use CopyKeysTo to fill a buffer you own, or AsReadOnlySpan() for zero-copy access to Entry.Key.")]
	public ReadOnlySpan<TKey> GetKeysSpan()
	{
		TKey[] keys = new TKey[Count];
		CopyKeysTo(keys);
		return keys;
	}

	/// <summary>
	/// Copies the values in the map into a new array and returns a span over it.
	/// </summary>
	/// <returns>A read-only span over a new array holding the map's values, in insertion order.</returns>
	/// <remarks>
	/// Despite the name this is not a view: every call allocates an array and copies all n values, so calling it
	/// inside an indexed loop is O(n²). Use <see cref="CopyValuesTo"/> to fill a buffer you own, or
	/// <see cref="AsReadOnlySpan"/> for zero-copy access to <see cref="Entry.Value"/>.
	/// </remarks>
	[Obsolete("GetValuesSpan allocates and copies every value on each call. Use CopyValuesTo to fill a buffer you own, or AsReadOnlySpan() for zero-copy access to Entry.Value.")]
	public ReadOnlySpan<TValue> GetValuesSpan()
	{
		TValue[] values = new TValue[Count];
		CopyValuesTo(values);
		return values;
	}

	/// <summary>
	/// Creates a shallow copy of the map.
	/// </summary>
	/// <returns>A new map containing all key-value pairs from the original map with contiguous memory layout.</returns>
	public ContiguousMap<TKey, TValue> Clone()
	{
		ContiguousMap<TKey, TValue> clone = new(Count, keyToIndex.Comparer);
		Array.Copy(items, clone.items, Count);
		clone.Count = Count;
		for (int i = 0; i < Count; i++)
		{
			clone.keyToIndex[items[i].Key] = i;
		}
		return clone;
	}

	/// <summary>
	/// Grows the map's capacity.
	/// </summary>
	/// <param name="minimumCapacity">The minimum required capacity.</param>
	private void Grow(int minimumCapacity = 0)
	{
		int newCapacity = Growth.NextCapacity(items.Length, minimumCapacity, DefaultCapacity);
		Entry[] newItems = new Entry[newCapacity];
		Array.Copy(items, newItems, Count);
		items = newItems;
	}

	/// <summary>
	/// Collection class for keys.
	/// </summary>
	private sealed class KeyCollection(ContiguousMap<TKey, TValue> map) : ICollection<TKey>
	{
		private readonly ContiguousMap<TKey, TValue> map = map;

		public int Count => map.Count;
		public bool IsReadOnly => true;

		public void Add(TKey item) =>
			throw new NotSupportedException("Keys collection is read-only.");

		public void Clear() => throw new NotSupportedException("Keys collection is read-only.");

		public bool Remove(TKey item) =>
			throw new NotSupportedException("Keys collection is read-only.");

		public bool Contains(TKey item)
		{
			NullKey.ThrowIfNullItem(item);
			return map.ContainsKey(item);
		}

		public void CopyTo(TKey[] array, int arrayIndex)
		{
			Ensure.NotNull(array);
			ArgumentOutOfRangeException.ThrowIfNegative(arrayIndex);
			ArgumentOutOfRangeException.ThrowIfGreaterThan(arrayIndex, array.Length);
			ArgumentOutOfRangeException.ThrowIfGreaterThan(Count, array.Length - arrayIndex);

			for (int i = 0; i < map.Count; i++)
			{
				array[arrayIndex + i] = map.items[i].Key;
			}
		}

		public IEnumerator<TKey> GetEnumerator() => Enumeration.Keys(map);

		IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
	}

	/// <summary>
	/// Collection class for values.
	/// </summary>
	private sealed class ValueCollection(ContiguousMap<TKey, TValue> map) : ICollection<TValue>
	{
		private readonly ContiguousMap<TKey, TValue> map = map;

		public int Count => map.Count;
		public bool IsReadOnly => true;

		public void Add(TValue item) =>
			throw new NotSupportedException("Values collection is read-only.");

		public void Clear() => throw new NotSupportedException("Values collection is read-only.");

		public bool Remove(TValue item) =>
			throw new NotSupportedException("Values collection is read-only.");

		public bool Contains(TValue item)
		{
			for (int i = 0; i < map.Count; i++)
			{
				if (EqualityComparer<TValue>.Default.Equals(map.items[i].Value, item))
				{
					return true;
				}
			}
			return false;
		}

		public void CopyTo(TValue[] array, int arrayIndex)
		{
			Ensure.NotNull(array);
			ArgumentOutOfRangeException.ThrowIfNegative(arrayIndex);
			ArgumentOutOfRangeException.ThrowIfGreaterThan(arrayIndex, array.Length);
			ArgumentOutOfRangeException.ThrowIfGreaterThan(Count, array.Length - arrayIndex);

			for (int i = 0; i < map.Count; i++)
			{
				array[arrayIndex + i] = map.items[i].Value;
			}
		}

		public IEnumerator<TValue> GetEnumerator() => Enumeration.Values(map);

		IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
	}
}
