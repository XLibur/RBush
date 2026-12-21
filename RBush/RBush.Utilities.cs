using System.Buffers;
using System.Runtime.InteropServices;

namespace RBush;

public partial class RBush<T, TAccessor>
{
	#region Search
	// One cached traversal queue. A search takes it with an atomic exchange and
	// puts it back when done; a concurrent search that finds it taken simply
	// allocates its own, so concurrent searches stay safe.
	private Queue<Node>? _searchQueue;

	// Receives search results. Add returns false to stop the traversal early.
	private interface IResultSink
	{
		bool Add(T item);
	}

	private struct ListSink(List<T> list) : IResultSink
	{
		public bool Add(T item)
		{
			list.Add(item);
			return true;
		}
	}

	private struct CountSink : IResultSink
	{
		public int Count { get; private set; }

		public bool Add(T item)
		{
			Count++;
			return true;
		}
	}

	private struct FirstSink : IResultSink
	{
		public bool Found { get; private set; }

		public bool Add(T item)
		{
			Found = true;
			return false;
		}
	}

	private List<T> DoSearch(in Envelope boundingBox)
	{
		var intersections = new List<T>();
		var sink = new ListSink(intersections);
		DoSearch(boundingBox, ref sink);
		return intersections;
	}

	private List<T> DoSearchContained(in Envelope boundingBox)
	{
		var contained = new List<T>();
		var sink = new ListSink(contained);
		DoSearchContained(boundingBox, ref sink);
		return contained;
	}

	// The one traversal behind every intersection query. TSink is a struct so the
	// JIT specializes (and inlines) the sink calls for each query kind.
	private void DoSearch<TSink>(in Envelope boundingBox, ref TSink sink)
		where TSink : struct, IResultSink
	{
		if (!Root.Envelope.Intersects(boundingBox))
			return;

		var queue = Interlocked.Exchange(ref _searchQueue, value: null) ?? new Queue<Node>();
		queue.Enqueue(Root);
		var more = true;

		while (more && queue.Count != 0)
		{
			var node = queue.Dequeue();
			var count = node.Count;

			if (node.IsLeaf)
			{
				var entries = node.Entries;
				for (var i = 0; i < count; i++)
				{
					if (entries[i].Envelope.Intersects(boundingBox) && !sink.Add(entries[i].Item))
					{
						more = false;
						break;
					}
				}
			}
			else
			{
				var children = node.ChildNodes;
				for (var i = 0; i < count; i++)
				{
					var child = children[i];
					if (child.Envelope.Intersects(boundingBox))
						queue.Enqueue(child);
				}
			}
		}

		// hand the queue back for the next search (cleared if we stopped early)
		queue.Clear();
		_searchQueue = queue;
	}

	// Inner nodes are pruned with Intersects, not Contains: a node's envelope is the
	// union of its children, so it can be larger than the box while some of its
	// children are still inside it. Contains is only the test for the items.
	// When a node lies wholly inside the box, all of its items do, so they are
	// added without testing each one.
	private void DoSearchContained<TSink>(in Envelope boundingBox, ref TSink sink)
		where TSink : struct, IResultSink
	{
		if (!Root.Envelope.Intersects(boundingBox))
			return;

		var queue = Interlocked.Exchange(ref _searchQueue, value: null) ?? new Queue<Node>();
		queue.Enqueue(Root);
		var more = true;

		while (more && queue.Count != 0)
		{
			var node = queue.Dequeue();
			var count = node.Count;

			if (boundingBox.Contains(node.Envelope))
			{
				more = VisitAll(node, ref sink);
			}
			else if (node.IsLeaf)
			{
				var entries = node.Entries;
				for (var i = 0; i < count; i++)
				{
					if (boundingBox.Contains(entries[i].Envelope) && !sink.Add(entries[i].Item))
					{
						more = false;
						break;
					}
				}
			}
			else
			{
				var children = node.ChildNodes;
				for (var i = 0; i < count; i++)
				{
					var child = children[i];
					if (child.Envelope.Intersects(boundingBox))
						queue.Enqueue(child);
				}
			}
		}

		queue.Clear();
		_searchQueue = queue;
	}

	private static bool VisitAll<TSink>(Node node, ref TSink sink)
		where TSink : struct, IResultSink
	{
		var count = node.Count;
		if (node.IsLeaf)
		{
			var entries = node.Entries;
			for (var i = 0; i < count; i++)
			{
				if (!sink.Add(entries[i].Item))
					return false;
			}
		}
		else
		{
			var children = node.ChildNodes;
			for (var i = 0; i < count; i++)
			{
				if (!VisitAll(children[i], ref sink))
					return false;
			}
		}

		return true;
	}

	private int DoCount(in Envelope boundingBox)
	{
		var sink = new CountSink();
		DoSearch(boundingBox, ref sink);
		return sink.Count;
	}

	private bool DoAny(in Envelope boundingBox)
	{
		var sink = new FirstSink();
		DoSearch(boundingBox, ref sink);
		return sink.Found;
	}

	// Descends only into nodes whose envelope contains the item's envelope (as Delete does).
	private bool DoContains(Node node, T item, in Envelope envelope)
	{
		if (!node.Envelope.Contains(envelope))
			return false;

		var count = node.Count;
		if (node.IsLeaf)
		{
			var entries = node.Entries;
			for (var i = 0; i < count; i++)
			{
				if (_comparer.Equals(entries[i].Item, item))
					return true;
			}

			return false;
		}

		var children = node.ChildNodes;
		for (var i = 0; i < count; i++)
		{
			if (DoContains(children[i], item, envelope))
				return true;
		}

		return false;
	}

	private static void AddAllItems(List<T> list, Node node)
	{
		if (node.IsLeaf)
		{
			var entries = node.Entries;
			for (var i = 0; i < node.Count; i++)
				list.Add(entries[i].Item);
			return;
		}

		var children = node.ChildNodes;
		for (var i = 0; i < node.Count; i++)
			AddAllItems(list, children[i]);
	}
	#endregion

	#region Insert
	// Reused across inserts to avoid allocating a path list per insert.
	// Insert is not safe for concurrent use, so a single buffer is fine.
	private readonly List<Node> _path = [];

	// Walks down from the root to the node that should receive an entry with this
	// envelope: a leaf, or the node at `depth` levels (counting the root as one).
	private List<Node> FindCoveringArea(in Envelope area, int depth)
	{
		var path = _path;
		path.Clear();
		var node = Root;

		while (true)
		{
			path.Add(node);
			if (node.IsLeaf || path.Count == depth) return path;

			var children = node.ChildNodes;
			var next = children[0];
			var nextArea = next.Envelope.Extend(area).Area;

			for (var i = 0; i < node.Count; i++)
			{
				var child = children[i];
				var newArea = child.Envelope.Extend(area).Area;
				if (newArea > nextArea)
					continue;

				if (newArea == nextArea
					&& child.Envelope.Area >= next.Envelope.Area)
				{
					continue;
				}

				next = child;
				nextArea = newArea;
			}

			node = next;
		}
	}

	private void InsertItem(T item, in Envelope envelope)
	{
		var path = FindCoveringArea(envelope, Root.Height);
		path[^1].AddItem(item, envelope, NodeCapacity);
		Count++;
		FixPathAfterInsert(path, envelope);
	}

	// Inserts a whole subtree `depth` levels below the root (BulkLoad merging trees).
	private void InsertNode(Node node, int depth)
	{
		var path = FindCoveringArea(node.Envelope, depth);
		path[^1].AddChild(node, NodeCapacity);
		FixPathAfterInsert(path, node.Envelope);
	}

	// Splits overfull nodes from the bottom of the path up, and widens the others.
	// Every node on the path only gained `added` below it, so widening by it keeps
	// each envelope the exact union of its children.
	private void FixPathAfterInsert(List<Node> path, in Envelope added)
	{
		for (var depth = path.Count - 1; depth >= 0; depth--)
		{
			var node = path[depth];
			if (node.Count > MaxEntries)
			{
				var newNode = SplitNode(node);
				if (depth == 0)
					SplitRoot(newNode);
				else
					path[depth - 1].AddChild(newNode, NodeCapacity);
			}
			else
			{
				node.ExtendEnvelope(added);
			}
		}

		// don't keep nodes alive through the reusable buffer
		path.Clear();
	}

	#region SplitNode
	private void SplitRoot(Node newNode)
	{
		var root = Node.CreateBranch(Root.Height + 1, NodeCapacity);
		root.AddChild(Root, NodeCapacity);
		root.AddChild(newNode, NodeCapacity);
		Root = root;
	}

	// Sorts the node's entries along the better axis, then moves those after the
	// best split point into a new node, which it returns.
	private Node SplitNode(Node node)
	{
		var count = node.Count;
		var splitPoint = SortForSplit(node);

		if (node.IsLeaf)
		{
			// Both halves keep full-size arrays: sizing them to fit saves memory but
			// makes every split and every later growth allocate again.
			var moved = count - splitPoint;
			var entries = new LeafEntry[NodeCapacity];
			Array.Copy(node.Entries, splitPoint, entries, 0, moved);
			node.Truncate(splitPoint);
			return Node.CreateLeaf(entries, moved);
		}

		var newNode = Node.CreateBranch(node.Height, NodeCapacity);
		for (var i = splitPoint; i < count; i++)
			newNode.AddChild(node.ChildNodes[i], NodeCapacity);
		node.Truncate(splitPoint);
		return newNode;
	}

	// Copies the entries' envelopes out as sort keys, sorts keys and entries together,
	// and returns the best split index.
	private int SortForSplit(Node node)
	{
		var count = node.Count;
		const int StackLimit = 32;
		Envelope[]? rented = null;
		Span<Envelope> keys = count <= StackLimit
			? stackalloc Envelope[StackLimit]
			: (rented = ArrayPool<Envelope>.Shared.Rent(count));
		keys = keys[..count];
		try
		{
			if (node.IsLeaf)
			{
				// Entries are large (an envelope and an item), so sort their indices
				// with the keys and then move each entry once.
				var entries = node.Entries.AsSpan(0, count);
				for (var i = 0; i < count; i++)
					keys[i] = entries[i].Envelope;

				Span<int> order = count <= StackLimit ? stackalloc int[StackLimit] : new int[count];
				order = order[..count];
				for (var i = 0; i < count; i++)
					order[i] = i;

				var splitPoint = SortAndSplit(keys, order);
				Permute(entries, order);
				return splitPoint;
			}

			var children = node.ChildNodes.AsSpan(0, count);
			for (var i = 0; i < count; i++)
				keys[i] = children[i].Envelope;
			return SortAndSplit(keys, children);
		}
		finally
		{
			// Envelope holds no references, so there is nothing to clear.
			if (rented is not null)
				ArrayPool<Envelope>.Shared.Return(rented);
		}
	}

	// Puts values[order[i]] at position i, following each cycle of the permutation.
	// order is used as scratch and is left as the identity.
	private static void Permute(Span<LeafEntry> values, Span<int> order)
	{
		for (var start = 0; start < order.Length; start++)
		{
			if (order[start] == start)
				continue;

			var first = values[start];
			var at = start;
			while (order[at] != start)
			{
				var from = order[at];
				values[at] = values[from];
				order[at] = at;
				at = from;
			}

			values[at] = first;
			order[at] = at;
		}
	}

	// Sorts entries by min x and by min y, keeps the axis whose candidate splits have
	// the smaller total margin, and returns the best split index along it.
	private int SortAndSplit<TValue>(Span<Envelope> keys, Span<TValue> values)
	{
		keys.Sort(values, default(EnvelopeOrder.ByMinX));
		var splitsByX = GetPotentialSplitMargins(keys);
		keys.Sort(values, default(EnvelopeOrder.ByMinY));
		var splitsByY = GetPotentialSplitMargins(keys);

		if (splitsByX < splitsByY)
			keys.Sort(values, default(EnvelopeOrder.ByMinX));

		return GetBestSplitIndex(keys);
	}

	private double GetPotentialSplitMargins(ReadOnlySpan<Envelope> keys) =>
		GetPotentialEnclosingMargins(keys, reverse: false) +
		GetPotentialEnclosingMargins(keys, reverse: true);

	// When reverse is true, walks the keys back to front, so no reversed copy is needed.
	private double GetPotentialEnclosingMargins(ReadOnlySpan<Envelope> keys, bool reverse)
	{
		var count = keys.Length;
		var envelope = Envelope.EmptyBounds;
		var i = 0;
		for (; i < _minEntries; i++)
		{
			envelope = envelope.Extend(keys[reverse ? count - 1 - i : i]);
		}

		var totalMargin = envelope.Margin;
		for (; i < count - _minEntries; i++)
		{
			envelope = envelope.Extend(keys[reverse ? count - 1 - i : i]);
			totalMargin += envelope.Margin;
		}

		return totalMargin;
	}

	private int GetBestSplitIndex(ReadOnlySpan<Envelope> keys)
	{
		var count = keys.Length;

		// suffix[i] encloses keys[i..]; left is extended incrementally.
		// Candidates are visited in ascending order and only a strictly better
		// one replaces the current best, so ties keep the lowest index.
		// Small scratch buffer on the stack; fall back to the pool for unusually
		// large nodes (a custom, large maxEntries).
		const int StackLimit = 32;
		Envelope[]? rented = null;
		Span<Envelope> suffix = count + 1 <= StackLimit
			? stackalloc Envelope[StackLimit]
			: (rented = ArrayPool<Envelope>.Shared.Rent(count + 1));

		try
		{
			suffix[count] = Envelope.EmptyBounds;
			for (var i = count - 1; i >= _minEntries; i--)
				suffix[i] = suffix[i + 1].Extend(keys[i]);

			var left = Envelope.EmptyBounds;
			for (var i = 0; i < _minEntries; i++)
				left = left.Extend(keys[i]);

			var bestIndex = _minEntries;
			var bestOverlap = double.MaxValue;
			var bestArea = double.MaxValue;
			for (var i = _minEntries; i < count; i++)
			{
				var right = suffix[i];
				var overlap = left.Intersection(right).Area;
				var totalArea = left.Area + right.Area;
				if (overlap < bestOverlap || (overlap == bestOverlap && totalArea < bestArea))
				{
					bestIndex = i;
					bestOverlap = overlap;
					bestArea = totalArea;
				}

				left = left.Extend(keys[i]);
			}

			return bestIndex;
		}
		finally
		{
			// Envelope holds no references, so there is nothing to clear.
			if (rented is not null)
				ArrayPool<Envelope>.Shared.Return(rented);
		}
	}
	#endregion
	#endregion

	#region BuildTree
	// data and envelopes are read, never changed: envelopes[i] is the envelope of
	// data[i]. The partial ordering moves small keys, not the items and envelopes:
	// a key holds no references, so a swap needs no GC write barrier, and it is
	// 24 bytes rather than 40. keys[j].Index maps sorted position j back to data
	// and envelopes, and each leaf reads its items and envelopes once, through it.
	private Node BuildTree(T[] data, Envelope[] envelopes)
	{
		// Every element is written below, so the array need not be zeroed.
		var keys = GC.AllocateUninitializedArray<SortKey>(data.Length);
		for (var i = 0; i < keys.Length; i++)
			keys[i] = new SortKey(envelopes[i].MinX, envelopes[i].MinY, i);

		var treeHeight = GetDepth(data.Length);
		var rootMaxEntries = (int)Math.Ceiling(data.Length / Math.Pow(MaxEntries, treeHeight - 1));
		return BuildNodes(data, envelopes, keys, 0, data.Length, treeHeight, rootMaxEntries);
	}

	private int GetDepth(int numNodes)
	{
		// Smallest height h such that MaxEntries^h >= numNodes. Integer
		// arithmetic avoids floating-point error in Math.Log for exact powers.
		var height = 0;
		long capacity = 1;
		while (capacity < numNodes)
		{
			capacity *= MaxEntries;
			height++;
		}

		return height;
	}

	// Builds the subtree for the items that keys[start..start+count) point to. Instead
	// of sorting, the keys are partially ordered in place (OMT with multi-select): only
	// the slice boundaries are put in order, the contents of each slice are left unordered.
	private Node BuildNodes(T[] data, Envelope[] envelopes, SortKey[] keys, int start, int count, int height, int maxEntries)
	{
		if (count <= maxEntries)
		{
			if (height == 1)
			{
				var entries = new LeafEntry[count];
				for (var i = 0; i < count; i++)
				{
					var index = keys[start + i].Index;
					entries[i] = new LeafEntry(data[index], envelopes[index]);
				}

				return Node.CreateLeaf(entries, count);
			}

			var single = Node.CreateBranch(height, NodeCapacity);
			single.AddChild(BuildNodes(data, envelopes, keys, start, count, height - 1, MaxEntries), NodeCapacity);
			return single;
		}

		var nodeSize = (count + (maxEntries - 1)) / maxEntries;
		var subSortLength = nodeSize * (int)Math.Ceiling(Math.Sqrt(maxEntries));
		var end = start + count;

		MultiSelect(keys, start, end - 1, subSortLength, byX: true);

		var node = Node.CreateBranch(height, maxEntries);
		for (var subStart = start; subStart < end; subStart += subSortLength)
		{
			var subCount = Math.Min(subSortLength, end - subStart);
			MultiSelect(keys, subStart, subStart + subCount - 1, nodeSize, byX: false);

			for (var nodeStart = subStart; nodeStart < subStart + subCount; nodeStart += nodeSize)
			{
				var nodeCount = Math.Min(nodeSize, subStart + subCount - nodeStart);
				node.AddChild(BuildNodes(data, envelopes, keys, nodeStart, nodeCount, height - 1, MaxEntries), NodeCapacity);
			}
		}

		return node;
	}

	#region MultiSelect
	[StructLayout(LayoutKind.Auto)]
	private readonly record struct SortKey(double MinX, double MinY, int Index);

	private static double Key(in SortKey key, bool byX) =>
		byX ? key.MinX : key.MinY;

	// Reorders keys[left..right] so that every multiple-of-n offset from left is a
	// boundary: all keys before it are <= and all keys after it are >=.
	// Uses an explicit stack, so no recursion depth issues.
	private static void MultiSelect(SortKey[] keys, int left, int right, int n, bool byX)
	{
		var stack = new Stack<(int Left, int Right)>();
		stack.Push((left, right));

		while (stack.Count > 0)
		{
			(left, right) = stack.Pop();
			if (right - left <= n)
				continue;

			var mid = left + (int)Math.Ceiling((right - left) / (double)n / 2) * n;
			Select(keys, mid, left, right, byX);

			stack.Push((left, mid));
			stack.Push((mid, right));
		}
	}

	// Quickselect with a three-way partition (robust against many equal keys):
	// afterwards keys[k] holds the key that a full sort would put there.
	private static void Select(SortKey[] keys, int k, int left, int right, bool byX)
	{
		while (right > left)
		{
			var pivot = MedianOfThree(keys, left, right, byX);
			var lt = left;
			var gt = right;
			var i = left;
			while (i <= gt)
			{
				var c = Key(keys[i], byX).CompareTo(pivot);
				if (c < 0)
				{
					(keys[lt], keys[i]) = (keys[i], keys[lt]);
					lt++;
					i++;
				}
				else if (c > 0)
				{
					(keys[i], keys[gt]) = (keys[gt], keys[i]);
					gt--;
				}
				else
				{
					i++;
				}
			}

			if (k < lt)
				right = lt - 1;
			else if (k > gt)
				left = gt + 1;
			else
				return;
		}
	}

	private static double MedianOfThree(SortKey[] keys, int left, int right, bool byX)
	{
		var a = Key(keys[left], byX);
		var b = Key(keys[left + ((right - left) >> 1)], byX);
		var c = Key(keys[right], byX);
		if (a.CompareTo(b) > 0) (a, b) = (b, a);
		if (b.CompareTo(c) > 0) b = c;
		return a.CompareTo(b) > 0 ? a : b;
	}
	#endregion
	#endregion
}
