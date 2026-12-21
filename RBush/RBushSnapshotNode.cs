namespace RBush;

/// <summary>
/// One node of an <see cref="RBushSnapshot{T}"/>.
/// </summary>
/// <typeparam name="T">The type of items in the tree.</typeparam>
public sealed class RBushSnapshotNode<T>
{
	/// <summary>The node's height. A leaf has height 1.</summary>
	public int Height { get; init; }

	/// <summary>The child nodes of an internal node. Null or empty for a leaf.</summary>
	public IReadOnlyList<RBushSnapshotNode<T>>? Children { get; init; }

	/// <summary>The items of a leaf. Null or empty for an internal node.</summary>
	public IReadOnlyList<T>? Items { get; init; }
}
