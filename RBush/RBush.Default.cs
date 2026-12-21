using System.Diagnostics.CodeAnalysis;

namespace RBush;

/// <summary>
/// An implementation of the R-tree data structure for 2-d spatial indexing, for items
/// that implement <see cref="ISpatialData"/>.
/// </summary>
/// <remarks>
/// <para>
/// This is <see cref="RBush{T, TAccessor}"/> with an accessor that reads
/// <see cref="ISpatialData.Envelope"/>. For items that do not implement
/// <see cref="ISpatialData"/>, use <see cref="RBush{T, TAccessor}"/> or <see cref="RBushFactory"/>.
/// </para>
/// <para>
/// <b>Thread safety:</b> any number of threads may call the search methods at the
/// same time, provided no thread is modifying the tree. Methods that change the
/// tree need exclusive access.
/// </para>
/// <para>
/// An item's <see cref="ISpatialData.Envelope"/> must not change while the item
/// is in the tree. To move an item, use <see cref="RBush{T, TAccessor}.Update(T, in Envelope)"/>,
/// or delete it, change it and insert it again.
/// </para>
/// </remarks>
/// <typeparam name="T">The type of elements in the index.</typeparam>
public class RBush<T> : RBush<T, SpatialDataAccessor<T>>
	where T : ISpatialData
{
	/// <summary>
	/// Initializes an empty tree with the default node size and the default
	/// <see cref="IEqualityComparer{T}"/>.
	/// </summary>
	public RBush() { }

	/// <summary>
	/// Initializes an empty tree with a custom node size and the default
	/// <see cref="IEqualityComparer{T}"/>.
	/// </summary>
	/// <param name="maxEntries">The most children a node may hold; raised to at least 4.</param>
	public RBush(int maxEntries)
		: base(maxEntries) { }

	/// <summary>
	/// Initializes an empty tree with a custom node size and a custom
	/// <see cref="IEqualityComparer{T}"/>.
	/// </summary>
	/// <param name="maxEntries">The most children a node may hold; raised to at least 4.</param>
	/// <param name="comparer">The equality comparer used to find items to delete.</param>
	/// <exception cref="ArgumentNullException"><paramref name="comparer"/> is <see langword="null"/>.</exception>
	public RBush(int maxEntries, IEqualityComparer<T> comparer)
		: base(maxEntries, comparer) { }

	/// <summary>
	/// Builds a tree from a snapshot made by <see cref="RBush{T, TAccessor}.ToSnapshot"/>,
	/// keeping its node structure.
	/// </summary>
	/// <param name="snapshot">The snapshot to load.</param>
	/// <param name="comparer">
	/// The equality comparer for the new tree, or <see langword="null"/> for
	/// <see cref="EqualityComparer{T}.Default"/>.
	/// </param>
	/// <returns>A new tree with the snapshot's structure and items.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The snapshot is not valid.</exception>
	/// <seealso cref="RBush{T, TAccessor}.FromSnapshot(RBushSnapshot{T}, TAccessor, IEqualityComparer{T}?)"/>
	[SuppressMessage("Design", "CA1000:Do not declare static members on generic types", Justification = "A factory belongs on the type it builds.")]
	public static RBush<T> FromSnapshot(RBushSnapshot<T> snapshot, IEqualityComparer<T>? comparer = null)
	{
		CheckSnapshotHeader(snapshot);

		var tree = new RBush<T>(snapshot.MaxEntries, comparer ?? EqualityComparer<T>.Default);
		tree.LoadSnapshot(snapshot);
		return tree;
	}
}
