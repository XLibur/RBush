using System.Diagnostics.CodeAnalysis;

namespace RBush;

public partial class RBush<T>
{
	/// <summary>
	/// Copies the tree's structure into a snapshot that can be serialized and
	/// loaded again with <see cref="FromSnapshot(RBushSnapshot{T}, IEqualityComparer{T}?)"/>.
	/// </summary>
	/// <remarks>
	/// The snapshot holds references to the tree's items, not copies.
	/// The equality comparer is not part of the snapshot.
	/// </remarks>
	/// <returns>A snapshot of the tree.</returns>
	public RBushSnapshot<T> ToSnapshot() =>
		new()
		{
			Version = RBushSnapshot<T>.CurrentVersion,
			MaxEntries = MaxEntries,
			Count = Count,
			Root = ToSnapshotNode(Root),
		};

	private static RBushSnapshotNode<T> ToSnapshotNode(Node node)
	{
		var children = node.Items;
		if (node.IsLeaf)
		{
			var items = new T[children.Count];
			for (var i = 0; i < items.Length; i++)
				items[i] = (T)children[i];
			return new RBushSnapshotNode<T> { Height = 1, Items = items };
		}

		var nodes = new RBushSnapshotNode<T>[children.Count];
		for (var i = 0; i < nodes.Length; i++)
			nodes[i] = ToSnapshotNode((Node)children[i]);
		return new RBushSnapshotNode<T> { Height = node.Height, Children = nodes };
	}

	/// <summary>
	/// Builds a tree from a snapshot made by <see cref="ToSnapshot"/>, keeping its
	/// node structure, without sorting the items again as <see cref="BulkLoad(IEnumerable{T})"/> does.
	/// </summary>
	/// <remarks>
	/// The snapshot is checked in full before the tree is built. Node envelopes are
	/// computed from the items.
	/// </remarks>
	/// <param name="snapshot">The snapshot to load.</param>
	/// <param name="comparer">
	/// The equality comparer for the new tree, or <see langword="null"/> for
	/// <see cref="EqualityComparer{T}.Default"/>.
	/// </param>
	/// <returns>A new tree with the snapshot's structure and items.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The snapshot is not valid: an unknown version, <c>MaxEntries</c> below 4, a missing
	/// or shared node, inconsistent heights, a node over capacity, an empty node below
	/// the root, a null item or an item with an invalid envelope, or a <c>Count</c> that
	/// does not match the items.
	/// </exception>
	[SuppressMessage("Design", "CA1000:Do not declare static members on generic types", Justification = "A factory belongs on the type it builds.")]
	public static RBush<T> FromSnapshot(RBushSnapshot<T> snapshot, IEqualityComparer<T>? comparer = null)
	{
		ArgumentNullException.ThrowIfNull(snapshot);

		if (snapshot.Version != RBushSnapshot<T>.CurrentVersion)
			throw InvalidSnapshot($"Version {snapshot.Version} is not supported; expected {RBushSnapshot<T>.CurrentVersion}.");
		if (snapshot.MaxEntries < MinimumMaxEntries)
			throw InvalidSnapshot($"MaxEntries is {snapshot.MaxEntries}; the minimum is {MinimumMaxEntries}.");
		if (snapshot.Root is null)
			throw InvalidSnapshot("Root is null.");

		var tree = new RBush<T>(snapshot.MaxEntries, comparer ?? EqualityComparer<T>.Default);
		var visited = new HashSet<RBushSnapshotNode<T>>(ReferenceEqualityComparer.Instance);
		long items = 0;
		var root = tree.FromSnapshotNode(snapshot.Root, snapshot.Root.Height, isRoot: true, visited, ref items);

		if (items != snapshot.Count)
			throw InvalidSnapshot($"Count is {snapshot.Count} but the snapshot holds {items} items.");

		tree.Root = root;
		tree.Count = snapshot.Count;
		return tree;
	}

	private Node FromSnapshotNode(
		RBushSnapshotNode<T> node,
		int expectedHeight,
		bool isRoot,
		HashSet<RBushSnapshotNode<T>> visited,
		ref long itemCount)
	{
		if (!visited.Add(node))
			throw InvalidSnapshot("A node appears more than once.");
		if (node.Height < 1 || node.Height != expectedHeight)
			throw InvalidSnapshot($"A node has height {node.Height}; expected {expectedHeight}.");

		var isLeaf = node.Height == 1;
		var (present, absent) = isLeaf ? (node.Items?.Count ?? 0, node.Children?.Count ?? 0) : (node.Children?.Count ?? 0, node.Items?.Count ?? 0);
		if (absent != 0)
			throw InvalidSnapshot(isLeaf ? "A leaf has child nodes." : $"A node at height {node.Height} has items.");
		if (present > MaxEntries)
			throw InvalidSnapshot($"A node at height {node.Height} has {present} children; the maximum is {MaxEntries}.");
		if (present == 0 && !(isRoot && isLeaf))
			throw InvalidSnapshot($"A node at height {node.Height} below the root is empty.");

		var children = new List<ISpatialData>(present);
		if (isLeaf)
		{
			for (var i = 0; i < present; i++)
			{
				var item = node.Items![i];
				if (item is null)
					throw InvalidSnapshot("A leaf holds a null item.");
				if (!item.Envelope.IsValid())
					throw InvalidSnapshot($"An item has an invalid envelope {item.Envelope}.");
				children.Add(item);
			}

			itemCount += present;
		}
		else
		{
			for (var i = 0; i < present; i++)
			{
				var child = node.Children![i]
					?? throw InvalidSnapshot($"A node at height {node.Height} has a null child.");
				children.Add(FromSnapshotNode(child, node.Height - 1, isRoot: false, visited, ref itemCount));
			}
		}

		return new Node(children, node.Height);
	}

	// Errors name FromSnapshot's parameter, including those raised while walking the snapshot's nodes.
	[SuppressMessage("Usage", "CA2208:Instantiate argument exceptions correctly", Justification = "Names FromSnapshot's parameter.")]
	[SuppressMessage("Meziantou.Analyzer", "MA0015:Specify the parameter name in ArgumentException", Justification = "Names FromSnapshot's parameter.")]
	private static ArgumentException InvalidSnapshot(string message) =>
		new($"The snapshot is not valid. {message}", "snapshot");
}
