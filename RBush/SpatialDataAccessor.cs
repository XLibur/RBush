namespace RBush;

/// <summary>
/// The accessor used by <see cref="RBush{T}"/>: reads <see cref="ISpatialData.Envelope"/>.
/// </summary>
/// <typeparam name="T">The type of items in the tree.</typeparam>
public readonly struct SpatialDataAccessor<T> : IEnvelopeAccessor<T>, IEquatable<SpatialDataAccessor<T>>
	where T : ISpatialData
{
	/// <inheritdoc/>
	public Envelope GetEnvelope(in T item) => item.Envelope;

	/// <inheritdoc/>
	public bool Equals(SpatialDataAccessor<T> other) => true;

	/// <inheritdoc/>
	public override bool Equals(object? obj) => obj is SpatialDataAccessor<T>;

	/// <inheritdoc/>
	public override int GetHashCode() => 0;

	/// <summary>Always <see langword="true"/>: the accessor has no state.</summary>
	public static bool operator ==(SpatialDataAccessor<T> left, SpatialDataAccessor<T> right) => left.Equals(right);

	/// <summary>Always <see langword="false"/>: the accessor has no state.</summary>
	public static bool operator !=(SpatialDataAccessor<T> left, SpatialDataAccessor<T> right) => !left.Equals(right);
}
