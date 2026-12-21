using System.Runtime.InteropServices;

namespace RBush;

/// <summary>
/// Shape figures for an <see cref="RBush{T}"/>, from <see cref="RBush{T, TAccessor}.GetStats"/>.
/// </summary>
/// <param name="Count">The number of items in the tree.</param>
/// <param name="Height">The height of the root. A tree that is a single leaf has height 1.</param>
/// <param name="NodeCount">The number of nodes, leaves included.</param>
/// <param name="LeafCount">The number of leaf nodes.</param>
/// <param name="MaxEntries">The most children a node may hold.</param>
[StructLayout(LayoutKind.Auto)]
public readonly record struct RBushStats(
	int Count,
	int Height,
	int NodeCount,
	int LeafCount,
	int MaxEntries)
{
	/// <summary>
	/// How full the leaves are: <see cref="Count"/> divided by
	/// <see cref="LeafCount"/> × <see cref="MaxEntries"/>. 0 for an empty tree.
	/// </summary>
	public double FillRatio =>
		LeafCount == 0 ? 0 : Count / ((double)LeafCount * MaxEntries);
}
