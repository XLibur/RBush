using System.Diagnostics.CodeAnalysis;

namespace RBush;

public partial class RBush<T, TAccessor>
{
	/// <summary>
	/// Copies the tree's structure into a snapshot that can be serialized and loaded
	/// again with <see cref="FromSnapshot(RBushSnapshot{T}, TAccessor, IEqualityComparer{T}?)"/>.
	/// </summary>
	/// <remarks>
	/// The snapshot holds references to the tree's items, not copies.
	/// The equality comparer and the accessor are not part of the snapshot.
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
		if (node.IsLeaf)
		{
			var items = new T[node.Count];
			for (var i = 0; i < items.Length; i++)
				items[i] = node.Entries[i].Item;
			return new RBushSnapshotNode<T> { Height = 1, Items = items };
		}

		var nodes = new RBushSnapshotNode<T>[node.Count];
		for (var i = 0; i < nodes.Length; i++)
			nodes[i] = ToSnapshotNode(node.ChildNodes[i]);
		return new RBushSnapshotNode<T> { Height = node.Height, Children = nodes };
	}

	/// <summary>
	/// Builds a tree from a snapshot made by <see cref="ToSnapshot"/>, keeping its
	/// node structure, without sorting the items again as <see cref="BulkLoad(IEnumerable{T})"/> does.
	/// </summary>
	/// <remarks>
	/// The snapshot is checked in full before the tree is built. Item envelopes are
	/// read with <paramref name="accessor"/>, and node envelopes are computed from them.
	/// </remarks>
	/// <param name="snapshot">The snapshot to load.</param>
	/// <param name="accessor">Reads the envelope of an element.</param>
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
	public static RBush<T, TAccessor> FromSnapshot(RBushSnapshot<T> snapshot, TAccessor accessor = default, IEqualityComparer<T>? comparer = null)
	{
		CheckSnapshotHeader(snapshot);

		var tree = new RBush<T, TAccessor>(accessor, snapshot.MaxEntries, comparer);
		tree.LoadSnapshot(snapshot);
		return tree;
	}

	// Checks what must hold before a tree can be created for the snapshot.
	private protected static void CheckSnapshotHeader(RBushSnapshot<T> snapshot)
	{
		ArgumentNullException.ThrowIfNull(snapshot);

		if (snapshot.Version != RBushSnapshot<T>.CurrentVersion)
			throw InvalidSnapshot($"Version {snapshot.Version} is not supported; expected {RBushSnapshot<T>.CurrentVersion}.");
		if (snapshot.MaxEntries < MinimumMaxEntries)
			throw InvalidSnapshot($"MaxEntries is {snapshot.MaxEntries}; the minimum is {MinimumMaxEntries}.");
		if (snapshot.Root is null)
			throw InvalidSnapshot("Root is null.");
	}

	// Replaces this (new, empty) tree's contents with the snapshot's, after checking it.
	private protected void LoadSnapshot(RBushSnapshot<T> snapshot)
	{
		var visited = new HashSet<RBushSnapshotNode<T>>(ReferenceEqualityComparer.Instance);
		long items = 0;
		var root = FromSnapshotNode(snapshot.Root, snapshot.Root.Height, isRoot: true, visited, ref items);

		if (items != snapshot.Count)
			throw InvalidSnapshot($"Count is {snapshot.Count} but the snapshot holds {items} items.");

		Root = root;
		Count = snapshot.Count;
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
		var present = (isLeaf ? node.Items?.Count : node.Children?.Count) ?? 0;
		var absent = (isLeaf ? node.Children?.Count : node.Items?.Count) ?? 0;
		if (absent != 0)
			throw InvalidSnapshot(isLeaf ? "A leaf has child nodes." : $"A node at height {node.Height} has items.");
		if (present > MaxEntries)
			throw InvalidSnapshot($"A node at height {node.Height} has {present} children; the maximum is {MaxEntries}.");
		if (present == 0 && !(isRoot && isLeaf))
			throw InvalidSnapshot($"A node at height {node.Height} below the root is empty.");

		if (isLeaf)
		{
			var entries = new LeafEntry[present];
			for (var i = 0; i < present; i++)
			{
				var item = node.Items![i];
				if (item is null)
					throw InvalidSnapshot("A leaf holds a null item.");

				var envelope = _accessor.GetEnvelope(item);
				if (!envelope.IsValid())
					throw InvalidSnapshot($"An item has an invalid envelope {envelope}.");

				entries[i] = new LeafEntry(item, envelope);
			}

			itemCount += present;
			return Node.CreateLeaf(entries, present);
		}

		var branch = Node.CreateBranch(node.Height, present);
		for (var i = 0; i < present; i++)
		{
			var child = node.Children![i]
				?? throw InvalidSnapshot($"A node at height {node.Height} has a null child.");
			branch.AddChild(FromSnapshotNode(child, node.Height - 1, isRoot: false, visited, ref itemCount), NodeCapacity);
		}

		return branch;
	}

	// Errors name FromSnapshot's parameter, including those raised while walking the snapshot's nodes.
	[SuppressMessage("Usage", "CA2208:Instantiate argument exceptions correctly", Justification = "Names FromSnapshot's parameter.")]
	[SuppressMessage("Meziantou.Analyzer", "MA0015:Specify the parameter name in ArgumentException", Justification = "Names FromSnapshot's parameter.")]
	private static ArgumentException InvalidSnapshot(string message) =>
		new($"The snapshot is not valid. {message}", "snapshot");
}
