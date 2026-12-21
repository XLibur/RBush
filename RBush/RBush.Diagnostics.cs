namespace RBush;

public partial class RBush<T, TAccessor>
{
	/// <summary>
	/// Counts the nodes and leaves of the tree.
	/// </summary>
	/// <returns>The tree's shape figures.</returns>
	public RBushStats GetStats()
	{
		var nodes = 0;
		var leaves = 0;
		CountNodes(Root, ref nodes, ref leaves);
		return new RBushStats(Count, Root.Height, nodes, leaves, MaxEntries);
	}

	private static void CountNodes(Node node, ref int nodes, ref int leaves)
	{
		nodes++;
		if (node.IsLeaf)
		{
			leaves++;
			return;
		}

		foreach (var child in node.Children)
			CountNodes(child, ref nodes, ref leaves);
	}

	/// <summary>
	/// Checks that the tree is internally consistent.
	/// </summary>
	/// <remarks>
	/// Use it to find an item whose envelope was changed while it was in the tree: the
	/// accessor then no longer returns the envelope the tree stored for it. It walks the
	/// whole tree and reads every item's envelope, so it is not meant for hot paths.
	/// </remarks>
	/// <exception cref="InvalidOperationException">
	/// An item's envelope differs from the one stored when it was added, a node
	/// envelope does not equal the union of its children, a node is over
	/// <see cref="MaxEntries"/>, a node below the root is empty, child heights are
	/// inconsistent, an item is null or has an invalid envelope, or <see cref="Count"/>
	/// does not match the number of stored items.
	/// </exception>
	public void Validate()
	{
		var items = ValidateNode(Root, isRoot: true);
		if (items != Count)
			throw new InvalidOperationException($"Count is {Count} but the tree holds {items} items.");
	}

	private long ValidateNode(Node node, bool isRoot)
	{
		var count = node.Count;
		if (count > MaxEntries)
			throw new InvalidOperationException($"A node at height {node.Height} has {count} children; the maximum is {MaxEntries}.");
		if (count == 0 && !(isRoot && node.IsLeaf))
			throw new InvalidOperationException($"A node at height {node.Height} below the root is empty.");

		var expected = Envelope.EmptyBounds;
		long items = 0;
		if (node.IsLeaf)
		{
			for (var i = 0; i < count; i++)
			{
				var item = node.Entries[i].Item;
				if (item is null)
					throw new InvalidOperationException("A leaf holds a null item.");

				var stored = node.Entries[i].Envelope;
				if (!stored.IsValid())
					throw new InvalidOperationException($"An item has an invalid envelope {stored}.");

				var actual = _accessor.GetEnvelope(item);
				if (!actual.Equals(stored))
					throw new InvalidOperationException($"An item has envelope {actual}, but the tree stored {stored} when it was added. Was an item's envelope changed while it was in the tree?");

				expected = expected.Extend(stored);
			}

			items = count;
		}
		else
		{
			foreach (var child in node.Children)
			{
				if (child.Height != node.Height - 1)
					throw new InvalidOperationException($"A node at height {node.Height} has a child at height {child.Height}.");

				items += ValidateNode(child, isRoot: false);
				expected = expected.Extend(child.Envelope);
			}
		}

		if (!node.Envelope.Equals(expected))
			throw new InvalidOperationException($"A node at height {node.Height} has envelope {node.Envelope}, but its children span {expected}.");

		return items;
	}
}
