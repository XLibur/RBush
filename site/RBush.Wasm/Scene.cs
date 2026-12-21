using System.Diagnostics;
using RBush;

namespace RBush.Wasm;

internal sealed class Scene(int maxEntries)
{
	private readonly RBush<Box> _tree = new(maxEntries);
	private readonly Dictionary<int, Box> _boxes = [];
	private int _nextId;

	public int Count => _tree.Count;

	public int Height => _tree.Root.Height;

	public int BulkLoad(ReadOnlySpan<double> flat)
	{
		var firstId = _nextId;
		var boxes = new Box[flat.Length / 4];
		for (var i = 0; i < boxes.Length; i++)
			boxes[i] = Add(ReadEnvelope(flat, i));

		_tree.BulkLoad(boxes);
		return firstId;
	}

	public int Insert(in Envelope envelope)
	{
		var box = Add(envelope);
		_tree.Insert(box);
		return box.Id;
	}

	public bool Delete(int id) =>
		_boxes.Remove(id, out var box) && _tree.Delete(box);

	public void Clear()
	{
		_tree.Clear();
		_boxes.Clear();
		_nextId = 0;
	}

	// rebuild: move every box, then Clear() and BulkLoad() the whole tree instead of calling Update() per box.
	public void MoveAll(ReadOnlySpan<double> flatWithIds, bool rebuild)
	{
		for (var i = 0; i < flatWithIds.Length / 5; i++)
		{
			var o = i * 5;
			if (!_boxes.TryGetValue((int)flatWithIds[o], out var box))
				continue;

			var old = box.Envelope;
			box.MoveTo(new Envelope(flatWithIds[o + 1], flatWithIds[o + 2], flatWithIds[o + 3], flatWithIds[o + 4]));
			if (!rebuild)
				_ = _tree.Update(box, old);
		}

		if (rebuild)
		{
			_tree.Clear();
			_tree.BulkLoad(_boxes.Values);
		}
	}

	public int[] Search(in Envelope envelope) => Ids(_tree.Search(envelope));

	public int[] SearchContained(in Envelope envelope) => Ids(_tree.SearchContained(envelope));

	public int[] Knn(int k, double x, double y, double maxDistance) =>
		Ids(_tree.Knn(k, x, y, maxDistance > 0 ? maxDistance : null));

	public int[] CollidingPairs()
	{
		var pairs = new List<int>();
		var hits = new List<Box>();
		foreach (var box in _boxes.Values)
		{
			hits.Clear();
			_ = _tree.Search(box.Envelope, hits);
			foreach (var other in hits)
			{
				if (other.Id > box.Id)
				{
					pairs.Add(box.Id);
					pairs.Add(other.Id);
				}
			}
		}

		return [.. pairs];
	}

	public double[] Nodes()
	{
		var flat = new List<double>();
		var stack = new Stack<RBush<Box>.Node>();
		stack.Push(_tree.Root);
		while (stack.TryPop(out var node))
		{
			if (node.Children.Count == 0)
				continue;

			var e = node.Envelope;
			flat.AddRange([node.Height, e.MinX, e.MinY, e.MaxX, e.MaxY]);
			if (node.IsLeaf)
				continue;

			foreach (var child in node.Children)
				stack.Push((RBush<Box>.Node)child);
		}

		return [.. flat];
	}

	// Runs the same window queries through the tree and through a linear scan.
	// Returns [treeMs, scanMs, treeHits, scanHits].
	public double[] CompareSearch(ReadOnlySpan<double> flatQueries)
	{
		var queries = new Envelope[flatQueries.Length / 4];
		for (var i = 0; i < queries.Length; i++)
			queries[i] = ReadEnvelope(flatQueries, i);

		var results = new List<Box>();
		long treeHits = 0;
		var sw = Stopwatch.StartNew();
		foreach (var q in queries)
		{
			results.Clear();
			treeHits += _tree.Search(q, results);
		}

		var treeMs = sw.Elapsed.TotalMilliseconds;

		var all = _boxes.Values.ToArray();
		long scanHits = 0;
		sw.Restart();
		foreach (var q in queries)
		{
			foreach (var box in all)
			{
				if (q.Intersects(box.Envelope))
					scanHits++;
			}
		}

		var scanMs = sw.Elapsed.TotalMilliseconds;
		return [treeMs, scanMs, treeHits, scanHits];
	}

	private Box Add(in Envelope envelope)
	{
		var box = new Box(_nextId++, envelope);
		_boxes.Add(box.Id, box);
		return box;
	}

	private static Envelope ReadEnvelope(ReadOnlySpan<double> flat, int index)
	{
		var o = index * 4;
		return new Envelope(flat[o], flat[o + 1], flat[o + 2], flat[o + 3]);
	}

	private static int[] Ids(IReadOnlyList<Box> boxes)
	{
		var ids = new int[boxes.Count];
		for (var i = 0; i < ids.Length; i++)
			ids[i] = boxes[i].Id;
		return ids;
	}
}
