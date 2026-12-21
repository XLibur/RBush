using System.Diagnostics.CodeAnalysis;

namespace RBush;

/// <summary>
/// An implementation of the R-tree data structure for 2-d spatial indexing, for items
/// whose envelope is read by an accessor.
/// </summary>
/// <remarks>
/// <para>
/// Use <see cref="RBush{T}"/> for items that implement <see cref="ISpatialData"/>.
/// Use this type for other items, with a struct that implements
/// <see cref="IEnvelopeAccessor{T}"/>, or create one from a lambda with
/// <see cref="RBushFactory"/>.
/// </para>
/// <para>
/// <b>Thread safety:</b> any number of threads may call the search methods
/// (<c>Search</c>, <c>SearchContained</c>, <c>SearchCount</c>, <c>Any</c> and
/// <c>Knn</c>) at the same time, provided no thread is modifying the tree.
/// <see cref="Insert(T)"/>, <see cref="BulkLoad(IEnumerable{T})"/>,
/// <see cref="Delete(T)"/>, <see cref="Update(T, in Envelope)"/> and
/// <see cref="Clear"/> need exclusive access: do not call them concurrently
/// with each other or with a search.
/// </para>
/// <para>
/// The tree stores each item's envelope when the item is added. The envelope must
/// not change while the item is in the tree. To move an item, use
/// <see cref="Update(T, in Envelope)"/>, or delete it, change it and insert it again.
/// </para>
/// </remarks>
/// <typeparam name="T">The type of elements in the index.</typeparam>
/// <typeparam name="TAccessor">Reads the envelope of an element.</typeparam>
public partial class RBush<T, TAccessor> : ISpatialDatabase<T>, ISpatialIndex<T>, IKnnSource<T>
	where TAccessor : struct, IEnvelopeAccessor<T>
{
	private protected const int DefaultMaxEntries = 9;
	private protected const int MinimumMaxEntries = 4;
	private const int MinimumMinEntries = 2;
	private const double DefaultFillFactor = 0.4;

	private readonly IEqualityComparer<T> _comparer;
	private readonly TAccessor _accessor;
	private readonly int _minEntries;

	/// <summary>
	/// The root of the R-tree.
	/// </summary>
	public Node Root { get; private set; }

	/// <summary>
	/// The bounding box of all elements currently in the data structure.
	/// </summary>
	public ref readonly Envelope Envelope => ref Root.Envelope;

	/// <summary>
	/// Initializes an empty tree with the default node size, the default
	/// <see cref="IEqualityComparer{T}"/> and a default <typeparamref name="TAccessor"/>.
	/// </summary>
	public RBush()
		: this(accessor: default, DefaultMaxEntries, comparer: null) { }

	/// <summary>
	/// Initializes an empty tree with a custom node size, the default
	/// <see cref="IEqualityComparer{T}"/> and a default <typeparamref name="TAccessor"/>.
	/// </summary>
	/// <param name="maxEntries">The most children a node may hold; raised to at least 4.</param>
	public RBush(int maxEntries)
		: this(accessor: default, maxEntries, comparer: null) { }

	/// <summary>
	/// Initializes an empty tree with a custom node size, a custom
	/// <see cref="IEqualityComparer{T}"/> and a default <typeparamref name="TAccessor"/>.
	/// </summary>
	/// <param name="maxEntries">The most children a node may hold; raised to at least 4.</param>
	/// <param name="comparer">The equality comparer used to find items to delete.</param>
	/// <exception cref="ArgumentNullException"><paramref name="comparer"/> is <see langword="null"/>.</exception>
	public RBush(int maxEntries, IEqualityComparer<T> comparer)
		: this(accessor: default, maxEntries, comparer ?? throw new ArgumentNullException(nameof(comparer))) { }

	/// <summary>
	/// Initializes an empty tree that reads envelopes with <paramref name="accessor"/>.
	/// </summary>
	/// <param name="accessor">Reads the envelope of an element. Use this to give the accessor state.</param>
	/// <param name="maxEntries">The most children a node may hold; raised to at least 4.</param>
	/// <param name="comparer">The equality comparer used to find items to delete, or <see langword="null"/> for the default.</param>
	public RBush(TAccessor accessor, int maxEntries = DefaultMaxEntries, IEqualityComparer<T>? comparer = null)
	{
		_accessor = accessor;
		_comparer = comparer ?? EqualityComparer<T>.Default;
		MaxEntries = Math.Max(MinimumMaxEntries, maxEntries);
		_minEntries = Math.Max(MinimumMinEntries, (int)Math.Ceiling(MaxEntries * DefaultFillFactor));

		Clear();
	}

	/// <summary>
	/// Gets the number of items currently stored in the tree.
	/// </summary>
	public int Count { get; private set; }

	/// <summary>
	/// Gets the most children a node may hold: the <c>maxEntries</c> given to the
	/// constructor, raised to at least 4.
	/// </summary>
	public int MaxEntries { get; }

	// A node holds at most MaxEntries + 1 entries: one over, just before it splits.
	private int NodeCapacity => MaxEntries + 1;

	/// <summary>
	/// Removes all elements from the tree.
	/// </summary>
	[MemberNotNull(nameof(Root))]
	public void Clear()
	{
		Root = Node.CreateLeaf(capacity: 0);
		Count = 0;
	}

	/// <summary>
	/// Get all of the elements within the tree.
	/// </summary>
	/// <returns>
	/// A list of every element contained in the tree.
	/// </returns>
	public IReadOnlyList<T> Search()
	{
		var items = new List<T>(Count);
		AddAllItems(items, Root);
		return items;
	}

	/// <summary>
	/// Get all of the elements from this tree
	/// within the <paramref name="boundingBox"/> bounding box.
	/// </summary>
	/// <param name="boundingBox">The area for which to find elements.</param>
	/// <returns>
	/// A list of the points that are within the bounding box.
	/// </returns>
	public IReadOnlyList<T> Search(in Envelope boundingBox) =>
		DoSearch(boundingBox);

	/// <summary>
	/// Get the elements from this tree whose envelope lies
	/// completely inside the <paramref name="boundingBox"/> bounding box.
	/// </summary>
	/// <remarks>
	/// <see cref="Search(in Envelope)"/> returns every element that touches the
	/// box; this method returns only those that are entirely within it. The order
	/// of the results is not specified.
	/// </remarks>
	/// <param name="boundingBox">The area that must contain the elements.</param>
	/// <returns>
	/// A list of the elements whose envelopes are contained by the bounding box.
	/// </returns>
	public IReadOnlyList<T> SearchContained(in Envelope boundingBox) =>
		DoSearchContained(boundingBox);

	/// <summary>
	/// Appends the elements that touch <paramref name="boundingBox"/> to
	/// <paramref name="results"/>, without allocating a result list.
	/// </summary>
	/// <remarks>
	/// <paramref name="results"/> is not cleared: matches are added after
	/// any items it already holds.
	/// </remarks>
	/// <param name="boundingBox">The area for which to find elements.</param>
	/// <param name="results">The list to append matches to.</param>
	/// <returns>The number of elements appended.</returns>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Appending into a caller-owned List<T> is the point of this overload.")]
	[SuppressMessage("Meziantou.Analyzer", "MA0016:Prefer using collection abstraction instead of implementation", Justification = "Appending into a caller-owned List<T> is the point of this overload.")]
	public int Search(in Envelope boundingBox, List<T> results)
	{
		ArgumentNullException.ThrowIfNull(results);

		var before = results.Count;
		var sink = new ListSink(results);
		DoSearch(boundingBox, ref sink);
		return results.Count - before;
	}

	/// <summary>
	/// Appends the elements whose envelope lies completely inside
	/// <paramref name="boundingBox"/> to <paramref name="results"/>.
	/// </summary>
	/// <remarks>
	/// <paramref name="results"/> is not cleared: matches are added after
	/// any items it already holds.
	/// </remarks>
	/// <param name="boundingBox">The area that must contain the elements.</param>
	/// <param name="results">The list to append matches to.</param>
	/// <returns>The number of elements appended.</returns>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Appending into a caller-owned List<T> is the point of this overload.")]
	[SuppressMessage("Meziantou.Analyzer", "MA0016:Prefer using collection abstraction instead of implementation", Justification = "Appending into a caller-owned List<T> is the point of this overload.")]
	public int SearchContained(in Envelope boundingBox, List<T> results)
	{
		ArgumentNullException.ThrowIfNull(results);

		var before = results.Count;
		var sink = new ListSink(results);
		DoSearchContained(boundingBox, ref sink);
		return results.Count - before;
	}

	/// <summary>
	/// Counts the elements that touch <paramref name="boundingBox"/>
	/// (the same elements <see cref="Search(in Envelope)"/> returns) without allocating.
	/// </summary>
	/// <remarks>
	/// Named <c>SearchCount</c> because <see cref="Count"/> is the item count property.
	/// </remarks>
	/// <param name="boundingBox">The area for which to count elements.</param>
	/// <returns>The number of matching elements.</returns>
	public int SearchCount(in Envelope boundingBox) =>
		DoCount(boundingBox);

	/// <summary>
	/// Determines whether any element touches <paramref name="boundingBox"/>.
	/// Stops at the first match and does not allocate.
	/// </summary>
	/// <param name="boundingBox">The area to test.</param>
	/// <returns><see langword="true"/> if at least one element touches the box.</returns>
	public bool Any(in Envelope boundingBox) =>
		DoAny(boundingBox);

	/// <summary>
	/// Determines whether the tree holds <paramref name="item"/>, found by descending
	/// on its envelope and matching with the tree's equality comparer (as
	/// <see cref="Delete(T)"/> does), without removing it.
	/// </summary>
	/// <param name="item">The item to look for.</param>
	/// <returns><see langword="true"/> if an equal item with that envelope is in the tree.</returns>
	public bool Contains(T item)
	{
		// Guard on `is null` first so value-type T is never boxed.
		if (item is null)
			ArgumentNullException.ThrowIfNull(item);

		return DoContains(Root, item, _accessor.GetEnvelope(item));
	}

	/// <summary>
	/// Moves an item whose envelope has changed: removes it using
	/// <paramref name="oldEnvelope"/> and inserts it again at its current envelope.
	/// </summary>
	/// <remarks>
	/// The tree locates items by envelope, so the envelope the item had when it was
	/// inserted must be supplied. If the item is not found there, the tree is left
	/// unchanged and <see langword="false"/> is returned. The item is matched with the
	/// tree's equality comparer, so a mutated item must still compare equal to the
	/// stored one. Items equal under the comparer that sit under the old envelope are
	/// all removed and one copy is reinserted. Needs exclusive access, like <see cref="Insert(T)"/>.
	/// </remarks>
	/// <param name="item">The item, already carrying its new envelope.</param>
	/// <param name="oldEnvelope">The envelope the item had in the tree.</param>
	/// <returns><see langword="true"/> if the item was found and moved.</returns>
	/// <exception cref="ArgumentException">
	/// The current envelope of <paramref name="item"/> is invalid (NaN or minimum above maximum). The tree is unchanged.
	/// </exception>
	public bool Update(T item, in Envelope oldEnvelope)
	{
		// Guard on `is null` first so value-type T is never boxed.
		if (item is null)
			ArgumentNullException.ThrowIfNull(item);

		// Validate the new envelope before touching the tree so a failure leaves it unchanged.
		var envelope = _accessor.GetEnvelope(item);
		if (!envelope.IsValid())
			ThrowInvalidEnvelope(nameof(item), envelope, index: null);

		if (!DoDelete(Root, item, oldEnvelope))
			return false;

		CondenseRoot();
		InsertItem(item, envelope);
		return true;
	}

	/// <summary>
	/// Adds an object to the tree.
	/// </summary>
	/// <param name="item">
	/// The object to be added to the tree.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="item"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The envelope of <paramref name="item"/> contains a NaN coordinate
	/// or has a minimum greater than its maximum.
	/// </exception>
	public void Insert(T item)
	{
		// Guard on `is null` first so value-type T is never boxed.
		if (item is null)
			ArgumentNullException.ThrowIfNull(item);

		var envelope = _accessor.GetEnvelope(item);
		if (!envelope.IsValid())
			ThrowInvalidEnvelope(nameof(item), envelope, index: null);

		InsertItem(item, envelope);
	}

	/// <summary>
	/// Adds all of the elements from the collection to the tree.
	/// </summary>
	/// <param name="items">
	/// A collection of items to add to the tree.
	/// </param>
	/// <remarks>
	/// For multiple items, this method is more performant than
	/// adding items individually via <see cref="Insert(T)"/>.
	/// </remarks>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="items"/> is <see langword="null"/> or contains a <see langword="null"/> item.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// An item has an envelope with a NaN coordinate or a minimum greater than its maximum.
	/// Every item is checked before the tree is changed, so the tree is unchanged on failure.
	/// </exception>
	public void BulkLoad(IEnumerable<T> items)
	{
		ArgumentNullException.ThrowIfNull(items);

		// The tree is built from sorted keys, so an array is only read and need not be
		// copied. Anything else is enumerated once, into an array.
		var data = items as T[] ?? items.ToArray();
		if (data.Length == 0) return;

		var envelopes = ReadEnvelopes(data, nameof(items));

		if ((Root.IsLeaf && Root.Count + data.Length < MaxEntries) || data.Length < _minEntries)
		{
			for (var i = 0; i < data.Length; i++)
				InsertItem(data[i], envelopes[i]);
			return;
		}

		var dataRoot = BuildTree(data, envelopes);
		Count += data.Length;

		if (Root.Count == 0)
		{
			Root = dataRoot;
		}
		else if (Root.Height == dataRoot.Height)
		{
			if (Root.Count + dataRoot.Count <= MaxEntries)
				MoveEntries(dataRoot, Root);
			else
				SplitRoot(dataRoot);
		}
		else
		{
			if (Root.Height < dataRoot.Height)
			{
				(Root, dataRoot) = (dataRoot, Root);
			}

			InsertNode(dataRoot, Root.Height - dataRoot.Height);
		}
	}

	private void MoveEntries(Node from, Node to)
	{
		if (from.IsLeaf)
		{
			var entries = from.Entries;
			for (var i = 0; i < from.Count; i++)
				to.AddItem(entries[i].Item, entries[i].Envelope, NodeCapacity);
		}
		else
		{
			for (var i = 0; i < from.Count; i++)
				to.AddChild(from.ChildNodes[i], NodeCapacity);
		}
	}

	// Reads every envelope once, checking items and envelopes before the tree changes.
	private Envelope[] ReadEnvelopes(T[] data, string paramName)
	{
		// Every element is written below, so the array need not be zeroed.
		var envelopes = GC.AllocateUninitializedArray<Envelope>(data.Length);
		for (var i = 0; i < data.Length; i++)
		{
			var item = data[i];
			if (item is null)
				throw new ArgumentNullException(paramName, $"The item at index {i} is null.");

			envelopes[i] = _accessor.GetEnvelope(item);
			if (!envelopes[i].IsValid())
				ThrowInvalidEnvelope(paramName, envelopes[i], index: i);
		}

		return envelopes;
	}

	[DoesNotReturn]
	private static void ThrowInvalidEnvelope(string paramName, in Envelope envelope, int? index)
	{
		var where = index is { } i ? $"The item at index {i}" : "The item";
		throw new ArgumentException(
			$"{where} has an invalid envelope {envelope}: coordinates must not be NaN and each minimum must not exceed its maximum.",
			paramName);
	}

	/// <summary>
	/// Removes an object from the tree.
	/// </summary>
	/// <param name="item">
	/// The object to be removed from the tree.
	/// </param>
	/// <returns><see langword="bool" /> indicating whether the item was deleted.</returns>
	public bool Delete(T item)
	{
		// Guard on `is null` first so value-type T is never boxed.
		if (item is null)
			ArgumentNullException.ThrowIfNull(item);

		var deleted = DoDelete(Root, item, _accessor.GetEnvelope(item));
		if (deleted)
			CondenseRoot();

		return deleted;
	}

	// Shrinks the tree when deletions leave the root with at most one child.
	private void CondenseRoot()
	{
		while (!Root.IsLeaf && Root.Count <= 1)
		{
			if (Root.Count == 0)
			{
				Clear();
				return;
			}

			Root = Root.ChildNodes[0];
		}
	}

	private bool DoDelete(Node node, T item, in Envelope envelope)
	{
		if (!node.Envelope.Contains(envelope))
			return false;

		if (node.IsLeaf)
		{
			// Compacts the leaf in place, keeping items that do not match.
			var entries = node.Entries;
			var count = node.Count;
			var write = 0;
			for (var read = 0; read < count; read++)
			{
				if (_comparer.Equals(entries[read].Item, item))
					continue;

				if (write != read)
					entries[write] = entries[read];

				write++;
			}

			var removed = count - write;
			if (removed == 0)
				return false;

			node.Truncate(write);
			Count -= removed;
			return true;
		}

		var flag = false;
		var children = node.ChildNodes;
		for (var i = 0; i < node.Count; i++)
			flag |= DoDelete(children[i], item, envelope);

		if (flag)
		{
			// Drop children that became empty so they are neither kept in
			// memory nor visited by later inserts and searches.
			var write = 0;
			for (var read = 0; read < node.Count; read++)
			{
				if (children[read].Count != 0)
					children[write++] = children[read];
			}

			node.Truncate(write);
		}

		return flag;
	}

	/// <summary>
	/// Get the <paramref name="k"/> nearest neighbors to a specific point.
	/// </summary>
	/// <param name="k">The number of items to return; 0 or less returns every item in range.</param>
	/// <param name="x">The x-coordinate of the point.</param>
	/// <param name="y">The y-coordinate of the point.</param>
	/// <param name="maxDistance">The largest distance an item may be from the point; optional.</param>
	/// <param name="predicate">A function to test each element for a condition; optional.</param>
	/// <remarks>
	/// Distance is measured to the item's envelope and is 0 for a point inside it.
	/// Results are ordered nearest first; elements at equal distance appear in the order
	/// <c>Search()</c> returns them. <paramref name="predicate"/> is only called for elements
	/// that could be part of the result, possibly in a different order than the tree stores them.
	/// </remarks>
	/// <returns>Up to <paramref name="k"/> elements, nearest first.</returns>
	public IReadOnlyList<T> Knn(int k, double x, double y, double? maxDistance = null, Func<T, bool>? predicate = null)
	{
		// The best-first walk needs a position key per item; a tree too deep to encode
		// one (only possible with a tiny node size and a huge tree) scans every item
		// instead. Search() lists items depth-first, so ties keep the same order.
		if (KnnSearch(k, x, y, maxDistance, predicate) is { } nearest)
			return nearest;

		return NearestSelector.Select(Search(), _accessor, k, x, y, maxDistance, predicate);
	}
}
