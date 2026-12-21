namespace RBush;

// A tree that answers nearest-neighbor queries itself. Lets the Knn extension use a
// tree's best-first walk whatever the tree's accessor type.
internal interface IKnnSource<T>
{
	IReadOnlyList<T> Knn(int k, double x, double y, double? maxDistance = null, Func<T, bool>? predicate = null);
}
