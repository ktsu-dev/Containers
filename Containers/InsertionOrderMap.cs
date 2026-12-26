// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.Containers;

using System.Collections;
using System.Diagnostics.CodeAnalysis;

/// <summary>
/// Represents a generic map/dictionary that maintains key-value pairs in insertion order by key.
/// </summary>
/// <remarks>
/// An insertion-order map maintains key-value pairs in the exact order keys were first added,
/// preserving the insertion sequence without any sorting or reordering.
///
/// This implementation uses a list for order preservation and a dictionary for fast key lookups,
/// providing efficient insertion-order enumeration and O(1) key-based access.
///
/// This implementation supports:
/// <list type="bullet">
///   <item>Adding key-value pairs while maintaining insertion order by key</item>
///   <item>Removing key-value pairs by key</item>
///   <item>Fast key lookup with O(1) complexity</item>
///   <item>Accessing values by key with O(1) complexity</item>
///   <item>Enumeration in insertion key order</item>
/// </list>
/// </remarks>
/// <typeparam name="TKey">The type of keys in the map.</typeparam>
/// <typeparam name="TValue">The type of values in the map.</typeparam>
[SuppressMessage(
	"Naming",
	"CA1710:Identifiers should have correct suffix",
	Justification = "InsertionOrderMap is a known collection name"
)]
public class InsertionOrderMap<TKey, TValue>
	: IDictionary<TKey, TValue>,
		IReadOnlyDictionary<TKey, TValue>,
		IVersionedEntries<TKey, TValue>
	where TKey : notnull
{
	/// <summary>
	/// Represents a key-value pair stored in the map.
	/// </summary>
	private struct Entry(TKey key, TValue value)
	{
		public TKey Key { get; set; } = key;
		public TValue Value { get; set; } = value;
	}

	/// <summary>
	/// The internal list that stores key-value pairs in insertion order by key. The live entries are
	/// <c>items[head..]</c>; the slots before <see cref="head"/> are vacated ones awaiting compaction.
	/// </summary>
	private readonly List<Entry> items;

	/// <summary>
	/// The position in <see cref="items"/> of the oldest live entry. Removing an entry from the front half moves the
	/// entries before it up one slot and advances this, so removing oldest-first costs O(1) rather than reindexing
	/// every remaining entry (ktsu-dev/Containers#101).
	/// </summary>
	private int head;

	/// <summary>
	/// Incremented by every change, so an enumerator can tell the collection changed under it.
	/// </summary>
	private int version;

	/// <inheritdoc />
	int IVersionedEntries<TKey, TValue>.Version => version;

	/// <inheritdoc />
	TKey IVersionedEntries<TKey, TValue>.KeyAt(int index) => EntryAt(index).Key;

	/// <inheritdoc />
	TValue IVersionedEntries<TKey, TValue>.ValueAt(int index) => EntryAt(index).Value;

	/// <summary>
	/// Gets the live entry at an insertion-order index, skipping the vacated slots before <see cref="head"/>.
	/// </summary>
	private Entry EntryAt(int index) => items[head + index];

	/// <summary>
	/// The internal dictionary used for fast key-based lookups. It maps each key to its entry's position in
	/// <see cref="items"/>, not to its insertion-order index.
	/// </summary>
	private readonly Dictionary<TKey, int> keyToIndex;

	/// <summary>
	/// Gets the number of key-value pairs in the map.
	/// </summary>
	public int Count => items.Count - head;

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
				// Key exists, update the value
				Entry entry = items[index];
				entry.Value = value;
				items[index] = entry;
				version++;
			}
			else
			{
				// Key doesn't exist, add new entry
				index = items.Count;
				items.Add(new Entry(key, value));
				version++;
				keyToIndex[key] = index;
			}
		}
	}

	/// <summary>
	/// Gets a collection containing the keys in the map in insertion order.
	/// </summary>
	public ICollection<TKey> Keys => new KeyCollection(this);

	/// <summary>
	/// Gets a collection containing the values in the map in the order of their corresponding insertion keys.
	/// </summary>
	public ICollection<TValue> Values => new ValueCollection(this);

	/// <summary>
	/// Gets the keys in the map in insertion order (read-only).
	/// </summary>
	IEnumerable<TKey> IReadOnlyDictionary<TKey, TValue>.Keys => Keys;

	/// <summary>
	/// Gets the values in the map in the order of their corresponding insertion keys (read-only).
	/// </summary>
	IEnumerable<TValue> IReadOnlyDictionary<TKey, TValue>.Values => Values;

	/// <summary>
	/// Initializes a new instance of the <see cref="InsertionOrderMap{TKey, TValue}"/> class.
	/// </summary>
	public InsertionOrderMap()
	{
		items = [];
		keyToIndex = [];
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="InsertionOrderMap{TKey, TValue}"/> class with the specified key equality comparer.
	/// </summary>
	/// <param name="comparer">The equality comparer to use for keys.</param>
	/// <exception cref="ArgumentNullException">Thrown when comparer is null.</exception>
	public InsertionOrderMap(IEqualityComparer<TKey> comparer)
	{
		Ensure.NotNull(comparer);

		items = [];
		keyToIndex = new Dictionary<TKey, int>(comparer);
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="InsertionOrderMap{TKey, TValue}"/> class with initial capacity.
	/// </summary>
	/// <param name="capacity">The initial capacity of the map.</param>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when capacity is negative.</exception>
	public InsertionOrderMap(int capacity)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(capacity);

		items = new List<Entry>(capacity);
		keyToIndex = new Dictionary<TKey, int>(capacity);
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="InsertionOrderMap{TKey, TValue}"/> class with initial capacity and key equality comparer.
	/// </summary>
	/// <param name="capacity">The initial capacity of the map.</param>
	/// <param name="comparer">The equality comparer to use for keys.</param>
	/// <exception cref="ArgumentNullException">Thrown when comparer is null.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when capacity is negative.</exception>
	public InsertionOrderMap(int capacity, IEqualityComparer<TKey> comparer)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(capacity);
		Ensure.NotNull(comparer);

		items = new List<Entry>(capacity);
		keyToIndex = new Dictionary<TKey, int>(capacity, comparer);
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="InsertionOrderMap{TKey, TValue}"/> class with key-value pairs from an existing dictionary.
	/// </summary>
	/// <param name="dictionary">The dictionary whose key-value pairs are copied to the new insertion-order map.</param>
	/// <exception cref="ArgumentNullException">Thrown when dictionary is null or contains a null key.</exception>
	public InsertionOrderMap(IDictionary<TKey, TValue> dictionary)
	{
		Ensure.NotNull(dictionary);

		items = [];
		keyToIndex = [];

		foreach (KeyValuePair<TKey, TValue> pair in dictionary)
		{
			NullKey.ThrowIfNullIn(pair.Key);
			Add(pair.Key, pair.Value);
		}
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="InsertionOrderMap{TKey, TValue}"/> class with key-value pairs from an existing dictionary and a key equality comparer.
	/// </summary>
	/// <param name="dictionary">The dictionary whose key-value pairs are copied to the new insertion-order map.</param>
	/// <param name="comparer">The equality comparer to use for keys.</param>
	/// <exception cref="ArgumentNullException">Thrown when dictionary or comparer is null, or dictionary contains a null key.</exception>
	public InsertionOrderMap(IDictionary<TKey, TValue> dictionary, IEqualityComparer<TKey> comparer)
	{
		Ensure.NotNull(dictionary);
		Ensure.NotNull(comparer);

		items = [];
		keyToIndex = new Dictionary<TKey, int>(comparer);

		foreach (KeyValuePair<TKey, TValue> pair in dictionary)
		{
			NullKey.ThrowIfNullIn(pair.Key);
			Add(pair.Key, pair.Value);
		}
	}

	/// <summary>
	/// Adds a key-value pair to the map in insertion order.
	/// </summary>
	/// <param name="key">The key of the element to add.</param>
	/// <param name="value">The value of the element to add.</param>
	/// <exception cref="ArgumentNullException">Thrown when key is null.</exception>
	/// <exception cref="ArgumentException">Thrown when a key with the same value already exists.</exception>
	/// <remarks>
	/// This operation has O(1) average time complexity.
	/// The key-value pair is added at the end of the collection to maintain insertion order.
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

		int index = items.Count;
		items.Add(new Entry(key, value));
		version++;
		keyToIndex[key] = index;
	}

	/// <summary>
	/// Removes the element with the specified key from the map.
	/// </summary>
	/// <param name="key">The key of the element to remove.</param>
	/// <returns>true if the element was found and removed; otherwise, false.</returns>
	/// <exception cref="ArgumentNullException">Thrown when key is null.</exception>
	/// <remarks>
	/// Removing an element moves whichever side of it is shorter, so this operation is O(min(k, n - k)) for the
	/// element at insertion-order index k. Removing the oldest or the newest element is amortized O(1), so the map
	/// can be emptied oldest-first, as an LRU or FIFO cache evicts, in O(n) total.
	/// </remarks>
	public bool Remove(TKey key)
	{
		NullKey.ThrowIfNull(key);

		if (!keyToIndex.TryGetValue(key, out int index))
		{
			return false;
		}

		keyToIndex.Remove(key);
		version++;

		if (index - head < Count / 2)
		{
			// Front half: move the older entries up one slot over the removed one, and vacate the head slot
			for (int i = index; i > head; i--)
			{
				Entry moved = items[i - 1];
				items[i] = moved;
				keyToIndex[moved.Key] = i;
			}

			items[head] = default;
			head++;

			// Drop the vacated slots once they are at least half the list, so the cost is amortized over the
			// removals that made them and the list does not grow without bound under add-newest, remove-oldest use
			if (head >= items.Count - head)
			{
				Compact();
			}
		}
		else
		{
			// Back half: close the gap by moving the newer entries down one slot
			items.RemoveAt(index);
			ReindexFrom(index);
		}

		return true;
	}

	/// <summary>
	/// Removes the vacated slots before <see cref="head"/>, moving every live entry to the front of the list.
	/// </summary>
	private void Compact()
	{
		items.RemoveRange(0, head);
		head = 0;
		ReindexFrom(0);
	}

	/// <summary>
	/// Points each key from <paramref name="start"/> to the end of <see cref="items"/> at its entry's position.
	/// </summary>
	private void ReindexFrom(int start)
	{
		for (int position = start; position < items.Count; position++)
		{
			keyToIndex[items[position].Key] = position;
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
		items.Clear();
		head = 0;
		version++;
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
			Entry entry = EntryAt(i);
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
	/// Returns an enumerator that iterates through the map in insertion order.
	/// </summary>
	/// <returns>An enumerator for the map.</returns>
	public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() => Enumeration.Pairs(this);

	/// <summary>
	/// Returns an enumerator that iterates through the map.
	/// </summary>
	/// <returns>An enumerator for the map.</returns>
	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

	/// <summary>
	/// Creates a shallow copy of the map.
	/// </summary>
	/// <returns>A new map containing all key-value pairs from the original map in the same insertion order.</returns>
	public InsertionOrderMap<TKey, TValue> Clone() => new(this, keyToIndex.Comparer);

	/// <summary>
	/// Collection class for keys that maintains insertion order.
	/// </summary>
	private sealed class KeyCollection(InsertionOrderMap<TKey, TValue> map) : ICollection<TKey>
	{
		private readonly InsertionOrderMap<TKey, TValue> map = map;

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
				array[arrayIndex + i] = map.EntryAt(i).Key;
			}
		}

		public IEnumerator<TKey> GetEnumerator() => Enumeration.Keys(map);

		IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
	}

	/// <summary>
	/// Collection class for values that maintains insertion order.
	/// </summary>
	private sealed class ValueCollection(InsertionOrderMap<TKey, TValue> map) : ICollection<TValue>
	{
		private readonly InsertionOrderMap<TKey, TValue> map = map;

		public int Count => map.Count;
		public bool IsReadOnly => true;

		public void Add(TValue item) =>
			throw new NotSupportedException("Values collection is read-only.");

		public void Clear() => throw new NotSupportedException("Values collection is read-only.");

		public bool Remove(TValue item) =>
			throw new NotSupportedException("Values collection is read-only.");

		// Only the live entries: a vacated slot before head holds a default value that is not in the map
		public bool Contains(TValue item) =>
			map.items.Skip(map.head).Any(entry => EqualityComparer<TValue>.Default.Equals(entry.Value, item));

		public void CopyTo(TValue[] array, int arrayIndex)
		{
			Ensure.NotNull(array);
			ArgumentOutOfRangeException.ThrowIfNegative(arrayIndex);
			ArgumentOutOfRangeException.ThrowIfGreaterThan(arrayIndex, array.Length);
			ArgumentOutOfRangeException.ThrowIfGreaterThan(Count, array.Length - arrayIndex);

			for (int i = 0; i < map.Count; i++)
			{
				array[arrayIndex + i] = map.EntryAt(i).Value;
			}
		}

		public IEnumerator<TValue> GetEnumerator() => Enumeration.Values(map);

		IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
	}
}
