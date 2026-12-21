using System.Text.Json;

namespace RBush.Test;

public class AccessorTreeTests
{
	// An item that does not implement ISpatialData.
	private sealed record Road(int Id, Envelope Bounds);

	private readonly struct RoadEnvelope : IEnvelopeAccessor<Road>
	{
		public Envelope GetEnvelope(in Road item) => item.Bounds;
	}

	// A stateful accessor over plain ints.
	private readonly struct ById(IReadOnlyDictionary<int, Envelope> boxes) : IEnvelopeAccessor<int>
	{
		public Envelope GetEnvelope(in int item) => boxes[item];
	}

	// The same items as ISpatialData, for comparison with RBush<T>.
	private sealed class SpatialRoad(Road road) : ISpatialData, IEquatable<SpatialRoad>
	{
		private readonly Envelope _envelope = road.Bounds;

		public Road Road { get; } = road;

		public ref readonly Envelope Envelope => ref _envelope;

		public bool Equals(SpatialRoad? other) => other is not null && Road.Equals(other.Road);

		public override bool Equals(object? obj) => Equals(obj as SpatialRoad);

		public override int GetHashCode() => Road.GetHashCode();
	}

	private sealed class RoadTree() : RBush<Road, RoadEnvelope>(maxEntries: 6);

	private static List<Road> CreateRoads(int count, int seed, int firstId = 0)
	{
		var random = new Random(seed);
		var roads = new List<Road>(count);
		for (var i = 0; i < count; i++)
		{
			var x = random.Next(1000);
			var y = random.Next(1000);
			roads.Add(new Road(firstId + i, new Envelope(x, y, x + random.Next(30), y + random.Next(30))));
		}

		return roads;
	}

	private static List<Road> Roads(IReadOnlyList<SpatialRoad> items) =>
		items.Select(i => i.Road).ToList();

	// Runs the same operations through RBush<T> and an accessor tree, which share one
	// engine, and requires identical results and identical shape, order included.
	[Test]
	[Arguments(4)]
	[Arguments(9)]
	[Arguments(16)]
	public async Task AccessorTreeMatchesSpatialDataTree(int maxEntries)
	{
		var roads = CreateRoads(3000, seed: maxEntries);
		// Compare by id, so a moved road still matches its stored copy.
		var spatial = new RBush<SpatialRoad>(maxEntries, EqualityComparer<SpatialRoad>.Create((a, b) => a?.Road.Id == b?.Road.Id, r => r.Road.Id));
		var accessor = new RBush<Road, RoadEnvelope>(new RoadEnvelope(), maxEntries, EqualityComparer<Road>.Create((a, b) => a?.Id == b?.Id, r => r.Id));

		spatial.BulkLoad(roads.Take(1500).Select(r => new SpatialRoad(r)));
		accessor.BulkLoad(roads.Take(1500));
		foreach (var road in roads.Skip(1500))
		{
			spatial.Insert(new SpatialRoad(road));
			accessor.Insert(road);
		}

		var random = new Random(maxEntries + 1);
		for (var i = 0; i < 800; i++)
		{
			var road = roads[random.Next(roads.Count)];
			await Assert.That(accessor.Delete(road)).IsEqualTo(spatial.Delete(new SpatialRoad(road)));
		}

		var updated = 0;
		for (var i = 0; i < 200; i++)
		{
			var road = roads[random.Next(roads.Count)];
			var moved = road with { Bounds = new Envelope(road.Bounds.MinX + 5, road.Bounds.MinY, road.Bounds.MaxX + 5, road.Bounds.MaxY) };
			var spatialMoved = new SpatialRoad(moved);
			var accessorUpdated = accessor.Update(moved, road.Bounds);
			await Assert.That(accessorUpdated).IsEqualTo(spatial.Update(spatialMoved, road.Bounds));
			if (accessorUpdated)
				updated++;
		}

		await Assert.That(updated).IsGreaterThan(50);

		accessor.Validate();
		spatial.Validate();
		await Assert.That(accessor.GetStats()).IsEqualTo(spatial.GetStats());
		await Assert.That(accessor.Envelope).IsEqualTo(spatial.Envelope);
		await Assert.That(accessor.Search().SequenceEqual(Roads(spatial.Search()))).IsTrue();

		for (var q = 0; q < 50; q++)
		{
			var x = random.Next(1000);
			var y = random.Next(1000);
			var box = new Envelope(x, y, x + random.Next(200), y + random.Next(200));
			await Assert.That(accessor.Search(box).SequenceEqual(Roads(spatial.Search(box)))).IsTrue();
			await Assert.That(accessor.SearchContained(box).SequenceEqual(Roads(spatial.SearchContained(box)))).IsTrue();
			await Assert.That(accessor.SearchCount(box)).IsEqualTo(spatial.SearchCount(box));
			await Assert.That(accessor.Any(box)).IsEqualTo(spatial.Any(box));
			await Assert.That(accessor.Knn(7, x, y).SequenceEqual(Roads(spatial.Knn(7, x, y)))).IsTrue();
			await Assert.That(accessor.Knn(0, x, y, maxDistance: 40).SequenceEqual(Roads(spatial.Knn(0, x, y, maxDistance: 40)))).IsTrue();
			await Assert.That(accessor.Knn(5, x, y, predicate: r => r.Id % 3 == 0)
				.SequenceEqual(Roads(spatial.Knn(5, x, y, predicate: r => r.Road.Id % 3 == 0)))).IsTrue();
		}

		foreach (var road in roads.Take(300))
			await Assert.That(accessor.Contains(road)).IsEqualTo(spatial.Contains(new SpatialRoad(road)));
	}

	[Test]
	public async Task StatefulAccessorIndexesStructItemsWithoutBoxing()
	{
		var boxes = new Dictionary<int, Envelope>();
		for (var i = 0; i < 500; i++)
			boxes[i] = new Envelope(i % 50, i / 50, (i % 50) + 1, (i / 50) + 1);

		var tree = new RBush<int, ById>(new ById(boxes));
		tree.BulkLoad(boxes.Keys);

		tree.Validate();
		var found = tree.Search(new Envelope(0, 0, 0.5, 0.5));
		await Assert.That(found).IsEquivalentTo([0]);
		await Assert.That(tree.Knn(1, 49.5, 9.5).Single()).IsEqualTo(499);
		await Assert.That(tree.Delete(0)).IsTrue();
		await Assert.That(tree.Count).IsEqualTo(499);
	}

	[Test]
	public async Task ValidateDetectsAccessorResultChangedWhileInTree()
	{
		var boxes = new Dictionary<int, Envelope>();
		for (var i = 0; i < 100; i++)
			boxes[i] = new Envelope(i, i, i + 1, i + 1);
		var tree = new RBush<int, ById>(new ById(boxes));
		tree.BulkLoad(boxes.Keys);

		boxes[42] = new Envelope(500, 500, 501, 501);

		var ex = Assert.Throws<InvalidOperationException>(tree.Validate);
		await Assert.That(ex.Message).Contains("changed while it was in the tree");
	}

	[Test]
	public async Task SearchUsesTheEnvelopeStoredAtInsert()
	{
		// The accessor runs once per insert; searches read the stored envelope.
		var calls = 0;
		var tree = RBushFactory.Create((Road r) =>
		{
			calls++;
			return r.Bounds;
		});
		var roads = CreateRoads(200, seed: 3);
		tree.BulkLoad(roads);
		var afterLoad = calls;

		_ = tree.Search(new Envelope(0, 0, 1000, 1000));
		_ = tree.Knn(10, 500, 500);
		_ = tree.SearchContained(new Envelope(0, 0, 500, 500));

		await Assert.That(afterLoad).IsEqualTo(200);
		await Assert.That(calls).IsEqualTo(200);
	}

	[Test]
	public async Task FactoriesInferTypes()
	{
		var roads = CreateRoads(100, seed: 5);

		RBush<Road, DelegateAccessor<Road>> fromLambda = RBushFactory.Create((Road r) => r.Bounds, maxEntries: 5);
		fromLambda.BulkLoad(roads);
		var loadedFromLambda = RBushFactory.Create(roads, r => r.Bounds);
		RBush<Road, RoadEnvelope> fromAccessor = RBushFactory.Create(roads, new RoadEnvelope());

		await Assert.That(fromLambda.MaxEntries).IsEqualTo(5);
		await Assert.That(fromLambda.Count).IsEqualTo(100);
		await Assert.That(loadedFromLambda.Search().SequenceEqual(fromAccessor.Search())).IsTrue();
	}

	[Test]
	public async Task DelegateAccessorRejectsMissingDelegate()
	{
		_ = Assert.Throws<ArgumentNullException>(() => _ = new DelegateAccessor<Road>(null!));

		var tree = new RBush<Road, DelegateAccessor<Road>>();
		var ex = Assert.Throws<InvalidOperationException>(() => tree.Insert(new Road(1, new Envelope(0, 0, 1, 1))));

		await Assert.That(ex.Message).Contains("no delegate");
		await Assert.That(tree.Count).IsEqualTo(0);
	}

	[Test]
	public async Task SubclassGivesAShortName()
	{
		var tree = new RoadTree();
		tree.BulkLoad(CreateRoads(50, seed: 7));

		await Assert.That(tree.MaxEntries).IsEqualTo(6);
		await Assert.That(tree.Count).IsEqualTo(50);
	}

	[Test]
	public async Task SnapshotRoundTripsWithAccessor()
	{
		var tree = new RBush<Road, RoadEnvelope>(8);
		tree.BulkLoad(CreateRoads(400, seed: 9));

		var json = JsonSerializer.Serialize(tree.ToSnapshot());
		var loaded = RBush<Road, RoadEnvelope>.FromSnapshot(JsonSerializer.Deserialize<RBushSnapshot<Road>>(json)!);

		loaded.Validate();
		await Assert.That(loaded.GetStats()).IsEqualTo(tree.GetStats());
		await Assert.That(loaded.Search().SequenceEqual(tree.Search())).IsTrue();
	}

	[Test]
	public async Task SpatialDataTreeFromSnapshotKeepsItsType()
	{
		var tree = new RBush<Point>();
		tree.BulkLoad(Enumerable.Range(0, 50).Select(i => new Point(i, i, i + 1, i + 1)));

		RBush<Point> loaded = RBush<Point>.FromSnapshot(tree.ToSnapshot());

		await Assert.That(loaded.Count).IsEqualTo(50);
	}

	[Test]
	public async Task NodesExposeItemsOrChildren()
	{
		var tree = new RBush<Road, RoadEnvelope>(4);
		tree.BulkLoad(CreateRoads(100, seed: 11));

		var root = tree.Root;
		var rootItems = root.Items.Length;
		var rootChildren = root.Children.Length;
		var leaf = root;
		while (!leaf.IsLeaf)
			leaf = leaf.Children[0];
		var leafItems = leaf.Items.Length;
		var storedMatches = true;
		foreach (var entry in leaf.Items)
			storedMatches &= entry.Envelope.Equals(entry.Item.Bounds);
		var leafChildren = leaf.Children.Length;

		await Assert.That(root.IsLeaf).IsFalse();
		await Assert.That(rootItems).IsEqualTo(0);
		await Assert.That(rootChildren).IsEqualTo(root.Count);
		await Assert.That(leafChildren).IsEqualTo(0);
		await Assert.That(leafItems).IsEqualTo(leaf.Count);
		await Assert.That(storedMatches).IsTrue();
	}

	[Test]
	public async Task KnnExtensionUsesTheTreeThroughTheInterface()
	{
		var tree = new RBush<Point>();
		tree.BulkLoad(Enumerable.Range(0, 100).Select(i => new Point(i, 0, i, 0)));
		ISpatialIndex<Point> index = tree;

		var nearest = index.Knn(3, 50.2, 0);

		await Assert.That(nearest.Select(p => p.Envelope.MinX).SequenceEqual([50.0, 51.0, 49.0])).IsTrue();
	}
}
