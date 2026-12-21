using System.Text.Json;

namespace RBush.Test;

public class SnapshotAndDiagnosticsTests
{
	private static readonly IEqualityComparer<Box> s_byReference = ReferenceEqualityComparer.Instance;

	// Mutable item with reference equality, so its envelope can be changed in place.
	private sealed class Box(double minX, double minY, double maxX, double maxY) : ISpatialData
	{
		private Envelope _envelope = new(minX, minY, maxX, maxY);

		public ref readonly Envelope Envelope => ref _envelope;

		public void MoveTo(double x, double y) => _envelope = new Envelope(x, y, x + 1, y + 1);
	}

	// JSON-friendly item: plain properties, envelope exposed only through the interface.
	private sealed record Site(string Id, double MinX, double MinY, double MaxX, double MaxY) : ISpatialData
	{
		private readonly Envelope _envelope = new(MinX, MinY, MaxX, MaxY);

		ref readonly Envelope ISpatialData.Envelope => ref _envelope;
	}

	private static List<Box> CreateBoxes(int count, int seed)
	{
		var random = new Random(seed);
		var boxes = new List<Box>(count);
		for (var i = 0; i < count; i++)
		{
			var x = random.NextDouble() * 1000;
			var y = random.NextDouble() * 1000;
			boxes.Add(new Box(x, y, x + (random.NextDouble() * 20), y + (random.NextDouble() * 20)));
		}

		return boxes;
	}

	// A tree built by BulkLoad, then reshaped by single inserts and deletes.
	private static (RBush<Box> Tree, List<Box> Items) CreateMixedTree(int maxEntries, int seed)
	{
		var items = CreateBoxes(2000, seed);
		var tree = new RBush<Box>(maxEntries, s_byReference);
		tree.BulkLoad(items.Take(1200));
		foreach (var box in items.Skip(1200))
			tree.Insert(box);

		var random = new Random(seed + 1);
		for (var i = 0; i < 700; i++)
		{
			var index = random.Next(items.Count);
			_ = tree.Delete(items[index]);
			items.RemoveAt(index);
		}

		return (tree, items);
	}

	private static RBushSnapshot<Box> ValidSnapshot() =>
		new()
		{
			Version = 1,
			MaxEntries = 4,
			Count = 2,
			Root = new RBushSnapshotNode<Box>
			{
				Height = 2,
				Children =
				[
					new() { Height = 1, Items = [new Box(0, 0, 1, 1)] },
					new() { Height = 1, Items = [new Box(5, 5, 6, 6)] },
				],
			},
		};

	[Test]
	[Arguments(0, 4)]
	[Arguments(3, 4)]
	[Arguments(4, 4)]
	[Arguments(16, 16)]
	public async Task MaxEntriesReportsClampedCapacity(int requested, int expected) =>
		await Assert.That(new RBush<Box>(requested).MaxEntries).IsEqualTo(expected);

	[Test]
	public async Task MaxEntriesDefaultsToNine() =>
		await Assert.That(new RBush<Box>().MaxEntries).IsEqualTo(9);

	[Test]
	public async Task GetStatsOfEmptyTree()
	{
		var stats = new RBush<Box>().GetStats();

		await Assert.That(stats).IsEqualTo(new RBushStats(Count: 0, Height: 1, NodeCount: 1, LeafCount: 1, MaxEntries: 9));
		await Assert.That(stats.FillRatio).IsEqualTo(0);
	}

	[Test]
	public async Task GetStatsMatchesTreeWalk()
	{
		var (tree, items) = CreateMixedTree(maxEntries: 6, seed: 3);

		var nodes = 0;
		var leaves = 0;
		var pending = new Stack<RBush<Box>.Node>([tree.Root]);
		while (pending.TryPop(out var node))
		{
			nodes++;
			if (node.IsLeaf)
			{
				leaves++;
			}
			else
			{
				foreach (var child in node.Children)
					pending.Push((RBush<Box>.Node)child);
			}
		}

		var stats = tree.GetStats();

		await Assert.That(stats).IsEqualTo(new RBushStats(items.Count, tree.Root.Height, nodes, leaves, 6));
		await Assert.That(stats.FillRatio).IsEqualTo(items.Count / (leaves * 6.0));
	}

	[Test]
	[Arguments(4)]
	[Arguments(9)]
	[Arguments(16)]
	public async Task ValidatePassesAfterMixedOperations(int maxEntries)
	{
		var (tree, _) = CreateMixedTree(maxEntries, seed: maxEntries);

		tree.Validate();
		new RBush<Box>(maxEntries).Validate();
		await Assert.That(tree.Count).IsEqualTo(1300);
	}

	[Test]
	public async Task ValidateDetectsAnEnvelopeChangedInPlace()
	{
		var (tree, items) = CreateMixedTree(maxEntries: 9, seed: 5);
		items[10].MoveTo(5000, 5000);

		var ex = Assert.Throws<InvalidOperationException>(tree.Validate);

		await Assert.That(ex.Message).Contains("changed while it was in the tree");
	}

	[Test]
	[Arguments(4)]
	[Arguments(9)]
	public async Task SnapshotRoundTripKeepsStructureAndItems(int maxEntries)
	{
		var (tree, items) = CreateMixedTree(maxEntries, seed: 11);

		var loaded = RBush<Box>.FromSnapshot(tree.ToSnapshot(), s_byReference);

		loaded.Validate();
		await Assert.That(loaded.GetStats()).IsEqualTo(tree.GetStats());
		await Assert.That(loaded.Envelope).IsEqualTo(tree.Envelope);
		await Assert.That(loaded.Search().SequenceEqual(tree.Search(), s_byReference)).IsTrue();

		var query = new Envelope(200, 200, 600, 600);
		await Assert.That(loaded.Search(query).ToHashSet(s_byReference).SetEquals(tree.Search(query))).IsTrue();

		// The loaded tree uses the supplied comparer and keeps working.
		await Assert.That(loaded.Delete(items[0])).IsTrue();
		loaded.Insert(new Box(1, 1, 2, 2));
		loaded.Validate();
		await Assert.That(loaded.Count).IsEqualTo(items.Count);
	}

	[Test]
	public async Task SnapshotOfEmptyTreeRoundTrips()
	{
		var loaded = RBush<Box>.FromSnapshot(new RBush<Box>(12).ToSnapshot());

		loaded.Validate();
		await Assert.That(loaded.Count).IsEqualTo(0);
		await Assert.That(loaded.MaxEntries).IsEqualTo(12);
		await Assert.That(loaded.Envelope).IsEqualTo(Envelope.EmptyBounds);
	}

	[Test]
	public async Task SnapshotRoundTripsThroughSystemTextJson()
	{
		var random = new Random(17);
		var sites = Enumerable.Range(0, 500).Select(i =>
		{
			var x = random.NextDouble() * 100;
			var y = random.NextDouble() * 100;
			return new Site($"s{i}", x, y, x + 1, y + 1);
		}).ToList();
		var tree = new RBush<Site>(8);
		tree.BulkLoad(sites);

		var json = JsonSerializer.Serialize(tree.ToSnapshot());
		var loaded = RBush<Site>.FromSnapshot(JsonSerializer.Deserialize<RBushSnapshot<Site>>(json)!);

		loaded.Validate();
		await Assert.That(loaded.GetStats()).IsEqualTo(tree.GetStats());
		await Assert.That(loaded.Search().SequenceEqual(tree.Search())).IsTrue();
		await Assert.That(json).DoesNotContain("Envelope");
	}

	[Test]
	public async Task DeserializingWithoutVersionFails()
	{
		var json = JsonSerializer.Serialize(new RBush<Site>().ToSnapshot())
			.Replace("\"Version\":1,", "", StringComparison.Ordinal);

		await Assert.That(json).DoesNotContain("Version");
		_ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<RBushSnapshot<Site>>(json));
	}

	// Keyed by text the error message must contain.
	private static readonly Dictionary<string, Func<RBushSnapshot<Box>>> s_invalidSnapshots = new(StringComparer.Ordinal)
	{
		["Version 2"] = () => new() { Version = 2, MaxEntries = 4, Count = 2, Root = ValidSnapshot().Root },
		["minimum is 4"] = () => new() { Version = 1, MaxEntries = 3, Count = 2, Root = ValidSnapshot().Root },
		["Root is null"] = () => new() { Version = 1, MaxEntries = 4, Count = 0, Root = null! },
		["Count is 3"] = () => new() { Version = 1, MaxEntries = 4, Count = 3, Root = ValidSnapshot().Root },
		["expected 2"] = () => WithRoot(new() { Height = 3, Children = ValidSnapshot().Root.Children }, count: 2),
		["height 2 below the root is empty"] = () => WithRoot(new() { Height = 2, Children = [] }, count: 0),
		["height 1 below the root is empty"] = () => WithRoot(new() { Height = 2, Children = [new() { Height = 1, Items = [] }] }, count: 0),
		["maximum is 4"] = () => WithRoot(new() { Height = 1, Items = [.. CreateBoxes(5, 1)] }, count: 5),
		["leaf has child nodes"] = () => WithRoot(new() { Height = 1, Items = [new Box(0, 0, 1, 1)], Children = [new() { Height = 1 }] }, count: 1),
		["has items"] = () => WithRoot(new() { Height = 2, Children = [new() { Height = 1, Items = [new Box(0, 0, 1, 1)] }], Items = [new Box(0, 0, 1, 1)] }, count: 1),
		["invalid envelope"] = () => WithRoot(new() { Height = 1, Items = [new Box(2, 0, 1, 1)] }, count: 1),
		["null item"] = () => WithRoot(new() { Height = 1, Items = [null!] }, count: 1),
		["null child"] = () => WithRoot(new() { Height = 2, Children = [null!] }, count: 0),
		["more than once"] = () =>
		{
			var shared = new RBushSnapshotNode<Box> { Height = 1, Items = [new Box(0, 0, 1, 1)] };
			return WithRoot(new() { Height = 2, Children = [shared, shared] }, count: 2);
		},
		["height 0"] = () => WithRoot(new() { Height = 0 }, count: 0),
	};

	private static RBushSnapshot<Box> WithRoot(RBushSnapshotNode<Box> root, int count) =>
		new() { Version = 1, MaxEntries = 4, Count = count, Root = root };

	public static IEnumerable<string> InvalidSnapshotReasons() => s_invalidSnapshots.Keys;

	[Test]
	[MethodDataSource(nameof(InvalidSnapshotReasons))]
	public async Task FromSnapshotRejectsInvalidSnapshot(string reason)
	{
		var snapshot = s_invalidSnapshots[reason]();

		var ex = Assert.Throws<ArgumentException>(() => RBush<Box>.FromSnapshot(snapshot));

		await Assert.That(ex.ParamName).IsEqualTo("snapshot");
		await Assert.That(ex.Message).Contains(reason);
	}

	[Test]
	public async Task FromSnapshotAcceptsTheValidBaseline()
	{
		var tree = RBush<Box>.FromSnapshot(ValidSnapshot());

		tree.Validate();
		await Assert.That(tree.Count).IsEqualTo(2);
		await Assert.That(tree.Envelope).IsEqualTo(new Envelope(0, 0, 6, 6));
	}

	[Test]
	public async Task FromSnapshotRejectsNull() =>
		await Assert.That(Assert.Throws<ArgumentNullException>(() => RBush<Box>.FromSnapshot(null!)).ParamName).IsEqualTo("snapshot");
}
