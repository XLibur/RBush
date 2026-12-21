namespace RBush;

/// <summary>
/// A plain-data copy of an <see cref="RBush{T}"/>'s structure, from
/// <see cref="RBush{T, TAccessor}.ToSnapshot"/>. Load it with
/// <see cref="RBush{T}.FromSnapshot(RBushSnapshot{T}, IEqualityComparer{T}?)"/>.
/// </summary>
/// <remarks>
/// All members are public properties, so serializers such as System.Text.Json can
/// write and read a snapshot. Your serializer settings decide how each item of type
/// <typeparamref name="T"/> is written. Node envelopes are not stored: loading
/// computes them again from the items.
/// </remarks>
/// <typeparam name="T">The type of items in the tree.</typeparam>
public sealed class RBushSnapshot<T>
{
	/// <summary>The snapshot format version that this library writes and reads.</summary>
	public const int CurrentVersion = 1;

	/// <summary>
	/// The snapshot format version. Required, so that data without a version is
	/// rejected instead of being read as the current format.
	/// </summary>
	public required int Version { get; init; }

	/// <summary>The tree's <see cref="RBush{T, TAccessor}.MaxEntries"/>.</summary>
	public int MaxEntries { get; init; }

	/// <summary>The number of items in the tree.</summary>
	public int Count { get; init; }

	/// <summary>The root node.</summary>
	public required RBushSnapshotNode<T> Root { get; init; }
}
