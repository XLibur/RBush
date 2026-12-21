namespace RBush;

public partial class RBush<T>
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

		var items = node.Items;
		for (var i = 0; i < items.Count; i++)
			CountNodes((Node)items[i], ref nodes, ref leaves);
	}

	/// <summary>
	/// Checks that the tree is internally consistent.
	/// </summary>
	/// <remarks>
	/// Use it to find an item whose envelope was changed while it was in the tree,
	/// which leaves node envelopes stale. It walks the whole tree, so it is not meant
	/// for hot paths.
	/// </remarks>
	/// <exception cref="InvalidOperationException">
	/// A node envelope does not equal the union of its children, a node is over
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
		var children = node.Items;
		if (children.Count > MaxEntries)
			throw new InvalidOperationException($"A node at height {node.Height} has {children.Count} children; the maximum is {MaxEntries}.");
		if (children.Count == 0 && !(isRoot && node.IsLeaf))
			throw new InvalidOperationException($"A node at height {node.Height} below the root is empty.");

		long items = 0;
		for (var i = 0; i < children.Count; i++)
		{
			var child = children[i];
			if (node.IsLeaf)
			{
				if (child is null)
					throw new InvalidOperationException("A leaf holds a null item.");
				if (!child.Envelope.IsValid())
					throw new InvalidOperationException($"An item has an invalid envelope {child.Envelope}.");
				items++;
			}
			else
			{
				var childNode = (Node)child;
				if (childNode.Height != node.Height - 1)
					throw new InvalidOperationException($"A node at height {node.Height} has a child at height {childNode.Height}.");
				items += ValidateNode(childNode, isRoot: false);
			}
		}

		var expected = GetEnclosingEnvelope(children);
		if (!node.Envelope.Equals(expected))
			throw new InvalidOperationException($"A node at height {node.Height} has envelope {node.Envelope}, but its children span {expected}. Was an item's envelope changed while it was in the tree?");

		return items;
	}
}
