namespace RBush;

/// <summary>
/// An accessor that reads envelopes through a delegate, so a tree can be built from a
/// lambda with <see cref="RBushFactory.Create{T}(Func{T, Envelope}, int, IEqualityComparer{T}?)"/>.
/// </summary>
/// <remarks>
/// The tree stores each item's envelope when the item is added, so the delegate is
/// called on insert, delete, lookup and validation, not during searches.
/// <para>
/// Build a tree with <see cref="RBushFactory"/> or with a constructor that takes the
/// accessor. A constructor without one uses <see langword="default"/>, which has no
/// delegate, so the first insert throws <see cref="InvalidOperationException"/>.
/// </para>
/// </remarks>
/// <typeparam name="T">The type of items in the tree.</typeparam>
public readonly struct DelegateAccessor<T> : IEnvelopeAccessor<T>, IEquatable<DelegateAccessor<T>>
{
	private readonly Func<T, Envelope>? _getEnvelope;

	/// <summary>
	/// Creates an accessor that calls <paramref name="getEnvelope"/>.
	/// </summary>
	/// <param name="getEnvelope">Returns the envelope of an item.</param>
	/// <exception cref="ArgumentNullException"><paramref name="getEnvelope"/> is <see langword="null"/>.</exception>
	public DelegateAccessor(Func<T, Envelope> getEnvelope)
	{
		ArgumentNullException.ThrowIfNull(getEnvelope);
		_getEnvelope = getEnvelope;
	}

	/// <inheritdoc/>
	/// <exception cref="InvalidOperationException">The accessor was created with <see langword="default"/>, so it has no delegate.</exception>
	public Envelope GetEnvelope(in T item) =>
		_getEnvelope is { } getEnvelope
			? getEnvelope(item)
			: throw new InvalidOperationException("This DelegateAccessor has no delegate. Create it with new DelegateAccessor<T>(getEnvelope).");

	/// <inheritdoc/>
	public bool Equals(DelegateAccessor<T> other) => _getEnvelope == other._getEnvelope;

	/// <inheritdoc/>
	public override bool Equals(object? obj) => obj is DelegateAccessor<T> other && Equals(other);

	/// <inheritdoc/>
	public override int GetHashCode() => _getEnvelope?.GetHashCode() ?? 0;

	/// <summary>Whether both accessors use the same delegate.</summary>
	public static bool operator ==(DelegateAccessor<T> left, DelegateAccessor<T> right) => left.Equals(right);

	/// <summary>Whether the accessors use different delegates.</summary>
	public static bool operator !=(DelegateAccessor<T> left, DelegateAccessor<T> right) => !left.Equals(right);
}
