using System.Numerics;
using System.Runtime.InteropServices;

namespace RBush;

public partial class RBush<T, TAccessor>
{
	// Heaps larger than this are not kept for reuse, so one huge query does not
	// pin memory for the life of the tree.
	private const int MaxRetainedHeapSize = 4096;

	// An entry in the best-first queue: a node, or an item given as its leaf and its
	// index there (so struct items are never boxed), with the distance from the query
	// point to its envelope and its position in depth-first order.
	// The lowest bit of Path marks an item rather than a branch. The bit sits below
	// every position bit, so it never changes the order.
	[StructLayout(LayoutKind.Auto)]
	private readonly record struct KnnEntry(double Distance, ulong Path, Node Node, int Index);

	private const ulong ItemFlag = 1;

	// Reused by Knn queries. A query takes it with Interlocked.Exchange and puts it
	// back when done; a concurrent query that finds it taken allocates its own.
	private KnnEntry[]? _knnHeap;

	/// <summary>
	/// Finds the nearest items to a point by walking the tree best-first.
	/// </summary>
	/// <returns>
	/// The items nearest first (equal distances in <c>Search()</c> order), or
	/// <see langword="null"/> when the tree is too deep to encode a position,
	/// in which case the caller must use another strategy.
	/// </returns>
	private List<T>? KnnSearch(int k, double x, double y, double? maxDistance, Func<T, bool>? predicate)
	{
		if (Root.Count == 0)
			return [];

		// Each level of the tree gets `bits` bits of a 64-bit position key (bit 0 is kept for the item flag), holding the
		// child index + 1. Comparing keys then equals comparing positions in a
		// depth-first walk (a parent sorts before its children), which is the
		// order Search() returns items in.
		var bits = BitOperations.Log2((uint)MaxEntries + 1) + 1;
		var rootHeight = Root.Height;
		if (bits * rootHeight > 63)
			return null;

		var heap = Interlocked.Exchange(ref _knnHeap, value: null) ?? new KnnEntry[32];
		var size = 0;
		// With no k and a maxDistance the match count is unknown and may be tiny, so
		// start small and let the list grow.
		var capacity = k > 0 ? Math.Min(k, Count) : (maxDistance.HasValue ? 0 : Count);
		var result = new List<T>(capacity);

		Push(ref heap, ref size, new KnnEntry(Root.Envelope.DistanceTo(x, y), 0, Root, 0));

		while (size > 0 && (k <= 0 || result.Count < k))
		{
			var entry = Pop(heap, ref size);
			if ((entry.Path & ItemFlag) != 0)
			{
				var item = entry.Node.Entries[entry.Index].Item;
				if (predicate == null || predicate(item))
					result.Add(item);
				continue;
			}

			PushEntries(ref heap, ref size, entry, bits * (rootHeight - entry.Node.Height + 1), x, y, maxDistance);
		}

		Array.Clear(heap, 0, size);
		if (heap.Length <= MaxRetainedHeapSize)
			_knnHeap = heap;
		return result;
	}

	// Queues the entries of entry's node, each with its distance and position key.
	// `levelBits` is the number of key bits used by this node's level and those above.
	private static void PushEntries(ref KnnEntry[] heap, ref int size, in KnnEntry entry, int levelBits, double x, double y, double? maxDistance)
	{
		var node = entry.Node;
		var shift = 64 - levelBits;
		var count = node.Count;
		if (node.IsLeaf)
		{
			var entries = node.Entries;
			for (var i = 0; i < count; i++)
			{
				var distance = entries[i].Envelope.DistanceTo(x, y);
				if (maxDistance.HasValue && !(distance <= maxDistance.Value))
					continue;

				var path = entry.Path | ((ulong)(i + 1) << shift) | ItemFlag;
				Push(ref heap, ref size, new KnnEntry(distance, path, node, i));
			}

			return;
		}

		var children = node.ChildNodes;
		for (var i = 0; i < count; i++)
		{
			var child = children[i];
			var distance = child.Envelope.DistanceTo(x, y);
			if (maxDistance.HasValue && !(distance <= maxDistance.Value))
				continue;

			var path = entry.Path | ((ulong)(i + 1) << shift);
			Push(ref heap, ref size, new KnnEntry(distance, path, child, 0));
		}
	}

	private static bool Precedes(in KnnEntry a, in KnnEntry b)
	{
		var c = a.Distance.CompareTo(b.Distance);
		return c < 0 || (c == 0 && a.Path < b.Path);
	}

	private static void Push(ref KnnEntry[] heap, ref int size, in KnnEntry entry)
	{
		if (size == heap.Length)
			Array.Resize(ref heap, size * 2);

		var i = size++;
		while (i > 0)
		{
			var parent = (i - 1) / 2;
			if (!Precedes(in entry, in heap[parent]))
				break;

			heap[i] = heap[parent];
			i = parent;
		}

		heap[i] = entry;
	}

	private static KnnEntry Pop(KnnEntry[] heap, ref int size)
	{
		var top = heap[0];
		var last = heap[--size];
		heap[size] = default;
		if (size == 0)
			return top;

		var i = 0;
		while (true)
		{
			var child = (2 * i) + 1;
			if (child >= size)
				break;

			if (child + 1 < size && Precedes(in heap[child + 1], in heap[child]))
				child++;

			if (!Precedes(in heap[child], in last))
				break;

			heap[i] = heap[child];
			i = child;
		}

		heap[i] = last;
		return top;
	}
}
