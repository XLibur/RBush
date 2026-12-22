using System.Diagnostics;
using RBush;

namespace RBush.Wasm;

// Views of the tree for the site's visualizations. They walk the public Node API
// the same way the library's own search and Knn do, and record what they touch.
internal sealed partial class Scene
{
	public const int Skipped = 0;
	public const int Visited = 1;
	public const int VisitedWithHits = 2;

	// For each node a Search(window) looks at: [outcome, height, minX, minY, maxX, maxY].
	// A child whose box misses the window is Skipped: the search never opens it.
	public double[] SearchTrace(in Envelope window)
	{
		var flat = new List<double>();
		var root = _tree.Root;
		if (root.Count == 0)
			return [];

		if (!root.Envelope.Intersects(window))
		{
			AddNode(flat, Skipped, root);
			return [.. flat];
		}

		var queue = new Queue<RBush<Box>.Node>();
		queue.Enqueue(root);
		while (queue.TryDequeue(out var node))
		{
			if (node.IsLeaf)
			{
				var hits = false;
				foreach (var entry in node.Items)
					hits |= entry.Envelope.Intersects(window);

				AddNode(flat, hits ? VisitedWithHits : Visited, node);
				continue;
			}

			AddNode(flat, Visited, node);
			foreach (var child in node.Children)
			{
				if (child.Envelope.Intersects(window))
					queue.Enqueue(child);
				else
					AddNode(flat, Skipped, child);
			}
		}

		return [.. flat];
	}

	public const int Expanded = 0;
	public const int Found = 1;
	public const int Queued = 2;

	// The best-first walk Knn makes, in order: [kind, height, minX, minY, maxX, maxY, distance].
	// Expanded: a node taken from the queue, whose entries were queued by distance.
	// Found: an item taken from the queue, which joins the result.
	// Queued: a node still waiting when the walk stopped; it was never opened.
	public double[] KnnTrace(int k, double x, double y, double maxDistance)
	{
		var flat = new List<double>();
		var root = _tree.Root;
		if (root.Count == 0)
			return [];

		double? limit = maxDistance > 0 ? maxDistance : null;
		var queue = new PriorityQueue<(RBush<Box>.Node Node, Box? Item), double>();
		queue.Enqueue((root, null), root.Envelope.DistanceTo(x, y));
		var found = 0;
		while (found < k && queue.TryDequeue(out var entry, out var distance))
		{
			if (entry.Item is { } item)
			{
				Add(flat, Found, 0, item.Envelope, distance);
				found++;
				continue;
			}

			var node = entry.Node;
			Add(flat, Expanded, node.Height, node.Envelope, distance);
			if (node.IsLeaf)
			{
				foreach (var e in node.Items)
					EnqueueWithin(queue, (node, e.Item), e.Envelope.DistanceTo(x, y), limit);
			}
			else
			{
				foreach (var child in node.Children)
					EnqueueWithin(queue, (child, null), child.Envelope.DistanceTo(x, y), limit);
			}
		}

		while (queue.TryDequeue(out var left, out var distance))
		{
			if (left.Item is null)
				Add(flat, Queued, left.Node.Height, left.Node.Envelope, distance);
		}

		return [.. flat];
	}

	private static void EnqueueWithin(
		PriorityQueue<(RBush<Box>.Node Node, Box? Item), double> queue,
		(RBush<Box>.Node, Box?) entry,
		double distance,
		double? limit)
	{
		if (limit is not { } max || distance <= max)
			queue.Enqueue(entry, distance);
	}

	// [count, height, nodeCount, leafCount, maxEntries, fillRatio] from GetStats().
	public double[] Stats()
	{
		var stats = _tree.GetStats();
		return [stats.Count, stats.Height, stats.NodeCount, stats.LeafCount, stats.MaxEntries, stats.FillRatio];
	}

	// result[n] is the number of leaves that hold n items.
	public int[] LeafFill()
	{
		var fill = new int[_tree.MaxEntries + 2];
		foreach (var node in AllNodes())
		{
			if (node.IsLeaf && node.Count > 0)
				fill[Math.Min(node.Count, fill.Length - 1)]++;
		}

		return fill;
	}

	// Per level, how much sibling nodes overlap: [height, overlapArea, nodeArea] for each
	// height below the root. overlapArea sums the pairwise intersection of the boxes that
	// share a parent; a search window in that area has to open both.
	public double[] Overlap()
	{
		var height = _tree.Root.Height;
		var overlap = new double[height + 1];
		var area = new double[height + 1];
		foreach (var node in AllNodes())
		{
			if (node.IsLeaf)
				continue;

			var children = node.Children;
			for (var i = 0; i < children.Length; i++)
			{
				area[children[i].Height] += children[i].Envelope.Area;
				for (var j = i + 1; j < children.Length; j++)
				{
					if (children[i].Envelope.Intersects(children[j].Envelope))
						overlap[children[i].Height] += children[i].Envelope.Intersection(children[j].Envelope).Area;
				}
			}
		}

		var flat = new List<double>();
		for (var h = height - 1; h >= 1; h--)
			flat.AddRange([h, overlap[h], area[h]]);
		return [.. flat];
	}

	// Builds the items into one tree per maxEntries value and times each.
	// Per value: [maxEntries, bulkLoadMs, insertMs, searchMs, height, nodeCount].
	public static double[] Sweep(ReadOnlySpan<double> flatItems, int[] maxEntries, ReadOnlySpan<double> flatQueries)
	{
		var boxes = new Box[flatItems.Length / 4];
		for (var i = 0; i < boxes.Length; i++)
			boxes[i] = new Box(i, ReadEnvelope(flatItems, i));

		var queries = new Envelope[flatQueries.Length / 4];
		for (var i = 0; i < queries.Length; i++)
			queries[i] = ReadEnvelope(flatQueries, i);

		var flat = new List<double>();
		var results = new List<Box>();
		foreach (var m in maxEntries)
		{
			var sw = Stopwatch.StartNew();
			var bulk = new RBush<Box>(m);
			bulk.BulkLoad(boxes);
			var bulkMs = sw.Elapsed.TotalMilliseconds;

			sw.Restart();
			var inserted = new RBush<Box>(m);
			foreach (var box in boxes)
				inserted.Insert(box);
			var insertMs = sw.Elapsed.TotalMilliseconds;

			sw.Restart();
			foreach (var q in queries)
			{
				results.Clear();
				_ = bulk.Search(q, results);
			}

			var searchMs = sw.Elapsed.TotalMilliseconds;
			var stats = bulk.GetStats();
			flat.AddRange([bulk.MaxEntries, bulkMs, insertMs, searchMs, stats.Height, stats.NodeCount]);
		}

		return [.. flat];
	}

	private IEnumerable<RBush<Box>.Node> AllNodes()
	{
		var stack = new Stack<RBush<Box>.Node>();
		stack.Push(_tree.Root);
		while (stack.TryPop(out var node))
		{
			yield return node;
			if (node.IsLeaf)
				continue;

			foreach (var child in node.Children.ToArray())
				stack.Push(child);
		}
	}

	private static void AddNode(List<double> flat, int outcome, RBush<Box>.Node node)
	{
		var e = node.Envelope;
		flat.AddRange([outcome, node.Height, e.MinX, e.MinY, e.MaxX, e.MaxY]);
	}

	private static void Add(List<double> flat, int kind, int height, in Envelope e, double distance) =>
		flat.AddRange([kind, height, e.MinX, e.MinY, e.MaxX, e.MaxY, distance]);
}
