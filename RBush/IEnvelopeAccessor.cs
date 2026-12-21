namespace RBush;

/// <summary>
/// Reads the envelope of an item for an <see cref="RBush{T, TAccessor}"/>.
/// </summary>
/// <remarks>
/// <para>
/// Implement it on a struct. The tree is compiled separately for each struct
/// accessor, so the call can be inlined.
/// </para>
/// <para>
/// The tree reads an item's envelope once when the item is added and keeps it, and
/// reads it again when the item is removed, looked up or validated. The accessor must
/// return the same envelope for as long as the item is in the tree.
/// </para>
/// </remarks>
/// <typeparam name="T">The type of items in the tree.</typeparam>
public interface IEnvelopeAccessor<T>
{
	/// <summary>
	/// Returns the bounding box of <paramref name="item"/>.
	/// </summary>
	/// <param name="item">The item.</param>
	/// <returns>The item's envelope.</returns>
	Envelope GetEnvelope(in T item);
}
