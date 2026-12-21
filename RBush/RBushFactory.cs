namespace RBush;

/// <summary>
/// Creates trees whose type arguments are inferred from the arguments.
/// </summary>
/// <remarks>
/// A static class named <c>RBush</c> would clash with the <c>RBush</c> namespace:
/// code with <c>using RBush;</c> at file level would read <c>RBush.Create</c> as a
/// namespace member. Hence the name <c>RBushFactory</c>.
/// </remarks>
public static class RBushFactory
{
	private const int DefaultMaxEntries = 9;

	/// <summary>
	/// Creates an empty tree that reads envelopes with <paramref name="getEnvelope"/>.
	/// </summary>
	/// <example><c>var roads = RBushFactory.Create((Road r) => r.Bounds);</c></example>
	/// <typeparam name="T">The type of items in the tree.</typeparam>
	/// <param name="getEnvelope">Returns the envelope of an item.</param>
	/// <param name="maxEntries">The most children a node may hold; raised to at least 4.</param>
	/// <param name="comparer">The equality comparer, or <see langword="null"/> for the default.</param>
	/// <returns>An empty tree.</returns>
	public static RBush<T, DelegateAccessor<T>> Create<T>(
		Func<T, Envelope> getEnvelope,
		int maxEntries = DefaultMaxEntries,
		IEqualityComparer<T>? comparer = null) =>
		new(new DelegateAccessor<T>(getEnvelope), maxEntries, comparer);

	/// <summary>
	/// Creates a tree that reads envelopes with <paramref name="getEnvelope"/> and bulk-loads <paramref name="items"/>.
	/// </summary>
	/// <typeparam name="T">The type of items in the tree.</typeparam>
	/// <param name="items">The items to load.</param>
	/// <param name="getEnvelope">Returns the envelope of an item.</param>
	/// <param name="maxEntries">The most children a node may hold; raised to at least 4.</param>
	/// <param name="comparer">The equality comparer, or <see langword="null"/> for the default.</param>
	/// <returns>A tree holding <paramref name="items"/>.</returns>
	public static RBush<T, DelegateAccessor<T>> Create<T>(
		IEnumerable<T> items,
		Func<T, Envelope> getEnvelope,
		int maxEntries = DefaultMaxEntries,
		IEqualityComparer<T>? comparer = null)
	{
		var tree = Create(getEnvelope, maxEntries, comparer);
		tree.BulkLoad(items);
		return tree;
	}

	/// <summary>
	/// Creates a tree that reads envelopes with <paramref name="accessor"/> and bulk-loads <paramref name="items"/>.
	/// Both type arguments are inferred.
	/// </summary>
	/// <example><c>var tree = RBushFactory.Create(roads, new RoadEnvelope());</c></example>
	/// <typeparam name="T">The type of items in the tree.</typeparam>
	/// <typeparam name="TAccessor">The accessor type.</typeparam>
	/// <param name="items">The items to load.</param>
	/// <param name="accessor">Reads the envelope of an item.</param>
	/// <param name="maxEntries">The most children a node may hold; raised to at least 4.</param>
	/// <param name="comparer">The equality comparer, or <see langword="null"/> for the default.</param>
	/// <returns>A tree holding <paramref name="items"/>.</returns>
	public static RBush<T, TAccessor> Create<T, TAccessor>(
		IEnumerable<T> items,
		TAccessor accessor,
		int maxEntries = DefaultMaxEntries,
		IEqualityComparer<T>? comparer = null)
		where TAccessor : struct, IEnvelopeAccessor<T>
	{
		var tree = new RBush<T, TAccessor>(accessor, maxEntries, comparer);
		tree.BulkLoad(items);
		return tree;
	}
}
