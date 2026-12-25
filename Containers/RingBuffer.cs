// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.Containers;

using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

/// <summary>
/// Represents a fixed-size circular buffer (ring buffer) for storing elements of type <typeparamref name="T"/>.
/// </summary>
/// <remarks>
/// A ring buffer is a data structure that uses a single, fixed-size buffer as if it were connected end-to-end.
/// This implementation uses a power-of-two size to optimize the modulo operations needed for wraparound,
/// replacing division with more efficient bitwise operations.
///
/// When the buffer reaches its capacity, adding more elements will overwrite the oldest elements.
///
/// This implementation supports:
/// <list type="bullet">
///   <item>Accessing elements by index, front, or back</item>
///   <item>Resizing the buffer (which clears existing elements)</item>
///   <item>Resampling the buffer (interpolating or decimating elements)</item>
///   <item>Enumeration through all elements</item>
///   <item>Clearing the buffer to remove all elements</item>
/// </list>
/// </remarks>
/// <typeparam name="T">The type of elements stored in the buffer.</typeparam>
[SuppressMessage(
	"Naming",
	"CA1710:Identifiers should have correct suffix",
	Justification = "RingBuffer is a known collection name"
)]
public class RingBuffer<T> : IReadOnlyList<T>
{
	/// <summary>
	/// Gets or sets the internal buffer array.
	/// </summary>
	/// <remarks>
	/// The internal buffer size is always a power of two, which allows for efficient modulo operations
	/// using bitwise AND when wrapping around the buffer.
	/// </remarks>
	private T[] Buffer { get; set; } = [];

	/// <summary>
	/// Gets or sets the index of the most recently added element.
	/// </summary>
	private int BackIndex { get; set; }

	/// <summary>
	/// Gets or sets the index of the oldest element in the buffer.
	/// </summary>
	private int FrontIndex { get; set; }

	/// <summary>
	/// Gets or sets the capacity of the buffer (always a power of two).
	/// </summary>
	private int Capacity { get; set; }

	/// <summary>
	/// Gets the number of elements the buffer holds when full: the length given to the constructor,
	/// <see cref="Resize"/> or <see cref="Resample"/>.
	/// </summary>
	/// <remarks>
	/// This is the logical length, not the power-of-two size of the storage behind it. Once
	/// <see cref="Count"/> reaches it, each <see cref="PushBack"/> evicts the oldest element.
	/// </remarks>
	public int Length { get; private set; }

	/// <summary>
	/// Gets the number of valid elements in the buffer.
	/// </summary>
	public int Count { get; private set; } // Track number of valid elements

	/// <summary>
	/// Gets a value indicating whether the buffer holds <see cref="Length"/> elements, so the next
	/// <see cref="PushBack"/> evicts the oldest one.
	/// </summary>
	public bool IsFull => Count == Length;

	/// <summary>
	/// Incremented by every change, so an enumerator can tell the buffer changed under it.
	/// </summary>
	private int version;

	/// <summary>
	/// The largest length the buffer accepts: 2^30, the largest power of two an <see cref="int"/> can hold.
	/// </summary>
	private const int MaxLength = 1 << 30;

	/// <summary>
	/// Gets the element at the specified index in the buffer.
	/// </summary>
	/// <param name="index">The index of the element to get.</param>
	/// <returns>The element at the specified index.</returns>
	public T this[int index] => At(index);

	/// <summary>
	/// Initializes a new instance of the <see cref="RingBuffer{T}"/> class with the specified length.
	/// </summary>
	/// <param name="length">The number of elements the buffer should store.</param>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="length"/> is less than one or greater than 2^30.</exception>
	public RingBuffer(int length) => AllocateBuffer(length);

	/// <summary>
	/// Initializes a new instance of the <see cref="RingBuffer{T}"/> class with the specified items and length.
	/// If more items are provided than the buffer length, only the most recent items are kept.
	/// </summary>
	/// <param name="items">The items to prefill the buffer with.</param>
	/// <param name="length">The number of elements the buffer should store.</param>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="length"/> is less than one or greater than 2^30.</exception>
	public RingBuffer(IEnumerable<T> items, int length)
		: this(length)
	{
		Ensure.NotNull(items);

		// Buffer only the last 'length' items if overfilled
		// Convert to array for efficient access and use Skip() to take only the last 'length' items
		T[] itemsArray = [.. items];
		if (itemsArray.Length > length)
		{
			// Take only the last 'length' items
			itemsArray = [.. itemsArray.Skip(itemsArray.Length - length)];
		}

		foreach (T item in itemsArray)
		{
			PushBack(item);
		}
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="RingBuffer{T}"/> class, prefilled with copies of a single value.
	/// </summary>
	/// <param name="value">The value to prefill the buffer with.</param>
	/// <param name="length">The number of elements the buffer should store.</param>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="length"/> is less than one or greater than 2^30.</exception>
	public RingBuffer(T value, int length)
		: this(length)
	{
		for (int i = 0; i < length; i++)
		{
			PushBack(value);
		}
	}

	/// <summary>
	/// Allocates and initializes the internal buffer with the specified length.
	/// </summary>
	/// <param name="length">The number of elements to allocate space for.</param>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="length"/> is less than one or greater than 2^30.</exception>
	private void AllocateBuffer(int length)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(length, MaxLength);

		// Allocate before assigning any field, so a failed allocation leaves the buffer as it was.
		int capacity = NextPower2(length);
		T[] buffer = new T[capacity];

		Length = length;
		Capacity = capacity;
		Buffer = buffer;
		BackIndex = 0;
		FrontIndex = 0;
		Count = 0;
		version++;
	}

	/// <summary>
	/// Adds an element to the back of the buffer, overwriting the oldest element if the buffer is full.
	/// </summary>
	/// <remarks>
	/// This operation has O(1) time complexity. When the buffer reaches its capacity,
	/// the oldest element is overwritten, and the front index is adjusted accordingly.
	///
	/// The wrapping logic uses bitwise AND with (Capacity - 1) which is equivalent to modulo
	/// operation when Capacity is a power of two. This is much faster than using the % operator.
	/// For example, if Capacity = 8 (binary 1000), then (Capacity - 1) = 7 (binary 0111).
	/// Any index &amp; 0111 will wrap values 0-7 back to 0-7, effectively implementing wraparound.
	/// </remarks>
	/// <param name="o">The element to add.</param>
	public void PushBack(T o)
	{
		if (Count == Length)
		{
			// Clear the evicted slot so its element can be collected. When Length is not a power of two
			// the slot lies outside the live window and would otherwise keep the element alive until it
			// is next overwritten.
			Buffer[FrontIndex] = default!;

			// Advance front index with wraparound using bitwise AND for efficiency
			FrontIndex = (FrontIndex + 1) & (Capacity - 1);
		}
		else
		{
			Count++;
		}

		// Write after clearing, because when Length equals Capacity the evicted slot is this one
		Buffer[BackIndex] = o;

		// Advance back index with wraparound using bitwise AND for efficiency
		BackIndex = (BackIndex + 1) & (Capacity - 1);
		version++;
	}

	/// <summary>
	/// Gets the element at the specified logical index in the buffer.
	/// </summary>
	/// <param name="index">The logical index of the element to retrieve.</param>
	/// <returns>The element at the specified index.</returns>
	public T At(int index)
	{
		if (index < 0 || index >= Count)
		{
			throw new ArgumentOutOfRangeException(nameof(index));
		}

		// Calculate actual buffer index with wraparound using bitwise AND for efficiency
		int idx = (FrontIndex + index) & (Capacity - 1);
		return Buffer[idx];
	}

	/// <summary>
	/// Gets the element at the front of the buffer (the oldest element).
	/// </summary>
	/// <returns>The front element.</returns>
	public T Front() =>
		Count == 0 ? throw new InvalidOperationException("Buffer is empty") : Buffer[FrontIndex];

	/// <summary>
	/// Gets the element at the back of the buffer (the most recently added element).
	/// </summary>
	/// <returns>The back element.</returns>
	public T Back() =>
		Count == 0
			? throw new InvalidOperationException("Buffer is empty")
			: Buffer[(BackIndex - 1 + Capacity) & (Capacity - 1)]; // Calculate previous index with wraparound using bitwise AND for efficiency

	/// <summary>
	/// Calculates the next power of two greater than or equal to the specified value.
	/// </summary>
	/// <param name="v">The value to round up.</param>
	/// <returns>The next power of two.</returns>
	private static int NextPower2(int v)
	{
		v--;
		v |= v >> 1;
		v |= v >> 2;
		v |= v >> 4;
		v |= v >> 8;
		v |= v >> 16;
		v++;
		return v;
	}

	/// <summary>
	/// Resizes the buffer to the specified length, discarding all current contents.
	/// </summary>
	/// <param name="length">The new length of the buffer.</param>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="length"/> is less than one or greater than 2^30.</exception>
	public void Resize(int length) => AllocateBuffer(length);

	/// <summary>
	/// Resamples the buffer to a new length, repeating or dropping elements as needed.
	/// </summary>
	/// <remarks>
	/// Each new slot takes the existing element nearest to its centre (nearest-neighbour), since a
	/// generic <typeparamref name="T"/> cannot be interpolated. No new values are created.
	/// If the new length is larger than the old length, every element is repeated as evenly as the
	/// ratio allows: each appears either the rounded-down or the rounded-up number of times, and the
	/// first and last elements stay first and last.
	/// If the new length is smaller, elements are decimated: evenly spaced ones are kept and the rest dropped.
	///
	/// This is useful when you need to change the buffer size while preserving the overall pattern of the data.
	/// For example, resampling time-series data when changing the sampling rate.
	///
	/// If the buffer is empty, this method will resize the buffer without adding any elements.
	/// A part-filled buffer keeps the same fill ratio: its element count is scaled by the ratio of the
	/// new length to the old one and rounded, so resampling to the current length changes nothing.
	/// </remarks>
	/// <param name="length">The new length of the buffer.</param>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="length"/> is less than one or greater than 2^30.</exception>
	public void Resample(int length)
	{
		// Save the current count of valid elements and the length they filled
		int oldCount = Count;
		int oldLength = Length;

		// Create a temporary array to store the current valid elements
		T[] oldData = new T[oldCount];
		for (int i = 0; i < oldCount; i++)
		{
			oldData[i] = At(i);
		}

		// Allocate new buffer with the new length
		AllocateBuffer(length);

		// If there were no elements in the old buffer, we're done
		if (oldCount == 0)
		{
			return;
		}

		// A part-filled buffer stays part-filled: scale the element count by the length ratio,
		// round(oldCount * length / oldLength), kept in [1, length]. Integer arithmetic rounds a
		// half up, and the long product cannot overflow because both factors are at most 2^30.
		int newCount = (int)Math.Min(Math.Max(((2L * oldCount * length) + oldLength) / (2L * oldLength), 1L), length);

		// Resample the data into the new buffer
		for (int i = 0; i < newCount; i++)
		{
			// Take the old element under the centre of new slot i: floor((i + 0.5) * oldCount / newCount).
			// Sampling at the centre spreads repeats evenly where mapping the ends onto each other
			// and rounding leaves ties that all round the same way. Doubling both sides keeps the
			// arithmetic integral, so there are no floating-point ties, and the long product cannot
			// overflow: (2 * i + 1) * oldCount stays below 2^63 for any int i and oldCount.
			int index = (int)(((2L * i) + 1) * oldCount / (2L * newCount));

			PushBack(oldData[index]);
		}
	}

	/// <summary>
	/// Returns an enumerator that iterates through the buffer.
	/// </summary>
	/// <returns>An enumerator for the buffer.</returns>
	/// <remarks>
	/// The enumerator is a struct, so a <c>foreach</c> over the buffer itself allocates nothing and calls
	/// <see cref="Enumerator.MoveNext"/> and <see cref="Enumerator.Current"/> directly, as it does over a
	/// <see cref="Queue{T}"/> (ktsu-dev/Containers#134).
	/// </remarks>
	public Enumerator GetEnumerator() => new(this);

	/// <inheritdoc />
	IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();

	/// <summary>
	/// Returns an enumerator that iterates through the buffer.
	/// </summary>
	/// <returns>An enumerator for the buffer.</returns>
	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

	/// <summary>
	/// Enumerates the elements of a <see cref="RingBuffer{T}"/> without allocating.
	/// </summary>
	/// <remarks>
	/// The version is captured when the enumerator is created, not on the first <see cref="MoveNext"/>, and every
	/// <see cref="MoveNext"/> throws <see cref="InvalidOperationException"/> once the buffer has changed, as
	/// <see cref="Queue{T}"/>'s enumerator does.
	/// </remarks>
	[System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1815:Override equals and operator equals on value types", Justification = "An enumerator is not compared, like List<T>.Enumerator.")]
	public struct Enumerator : IEnumerator<T>
	{
		private readonly RingBuffer<T> owner;
		private readonly int expected;
		private int index;

		internal Enumerator(RingBuffer<T> owner)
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
		/// <exception cref="InvalidOperationException">The buffer was modified after the enumerator was created.</exception>
		public bool MoveNext()
		{
			Enumeration.ThrowIfModified(expected, owner.version);

			if (index < owner.Count)
			{
				Current = owner.At(index);
				index++;
				return true;
			}

			Current = default!;
			return false;
		}

		/// <summary>
		/// Moves the enumerator back before the first element.
		/// </summary>
		/// <exception cref="InvalidOperationException">The buffer was modified after the enumerator was created.</exception>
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
	/// Removes all elements from the buffer without changing its capacity.
	/// </summary>
	/// <remarks>
	/// After calling <see cref="Clear"/>, <see cref="Count"/> will be zero and the buffer will be empty, but the capacity remains unchanged.
	/// </remarks>
	public void Clear()
	{
		if (SlotClearing.IsNeeded<T>())
		{
			// Clear references so cleared elements can be collected
			Array.Clear(Buffer, 0, Buffer.Length);
		}

		BackIndex = 0;
		FrontIndex = 0;
		Count = 0;
		version++;
	}
}
