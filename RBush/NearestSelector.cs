using System.Runtime.InteropServices;

namespace RBush;

// The scan behind Knn for indexes that cannot walk themselves best-first.
internal static class NearestSelector
{
	[StructLayout(LayoutKind.Auto)]
	private readonly record struct Candidate<T>(T Item, double Distance, int Index);

	// Orders by distance, then by position in the search result (a stable order).
	private readonly struct CandidateComparer<T> : IComparer<Candidate<T>>
	{
		public int Compare(Candidate<T> x, Candidate<T> y)
		{
			var c = x.Distance.CompareTo(y.Distance);
			return c != 0 ? c : x.Index.CompareTo(y.Index);
		}
	}

	// Scans the items once, keeping the nearest k (or all of them when k <= 0), and
	// returns them nearest first. Equal distances keep their order in `items`.
	internal static List<T> Select<T, TAccessor>(
		IReadOnlyList<T> items,
		TAccessor accessor,
		int k,
		double x,
		double y,
		double? maxDistance,
		Func<T, bool>? predicate)
		where TAccessor : struct, IEnvelopeAccessor<T>
	{
		var bounded = k > 0;
		var capacity = bounded ? Math.Min(k, items.Count) : items.Count;
		if (capacity == 0)
			return [];

		// bounded: a max-heap holding the best `capacity` candidates so far, so the
		// worst of them is always at index 0. unbounded (k <= 0): collect everything.
		var buffer = new Candidate<T>[capacity];
		var size = 0;

		for (var index = 0; index < items.Count; index++)
		{
			var item = items[index];
			var distance = accessor.GetEnvelope(item).DistanceTo(x, y);

			if (maxDistance.HasValue && !(distance <= maxDistance.Value))
				continue;

			// Candidates arrive in increasing index order, so a candidate that ties
			// the current worst on distance loses to it (stable ordering).
			if (bounded && size == capacity && distance.CompareTo(buffer[0].Distance) >= 0)
				continue;

			if (predicate != null && !predicate(item))
				continue;

			var candidate = new Candidate<T>(item, distance, index);
			if (!bounded)
			{
				buffer[size++] = candidate;
			}
			else if (size < capacity)
			{
				buffer[size] = candidate;
				SiftUp(buffer, size);
				size++;
			}
			else
			{
				buffer[0] = candidate;
				SiftDown(buffer, size);
			}
		}

		buffer.AsSpan(0, size).Sort(new CandidateComparer<T>());

		var result = new List<T>(size);
		for (var i = 0; i < size; i++)
			result.Add(buffer[i].Item);
		return result;
	}

	private static bool IsWorse<T>(in Candidate<T> a, in Candidate<T> b)
	{
		var c = a.Distance.CompareTo(b.Distance);
		return c > 0 || (c == 0 && a.Index > b.Index);
	}

	private static void SiftUp<T>(Candidate<T>[] heap, int i)
	{
		while (i > 0)
		{
			var parent = (i - 1) / 2;
			if (!IsWorse(in heap[i], in heap[parent]))
				break;

			(heap[i], heap[parent]) = (heap[parent], heap[i]);
			i = parent;
		}
	}

	private static void SiftDown<T>(Candidate<T>[] heap, int size)
	{
		var i = 0;
		while (true)
		{
			var left = (2 * i) + 1;
			if (left >= size)
				return;

			var worst = left;
			var right = left + 1;
			if (right < size && IsWorse(in heap[right], in heap[left]))
				worst = right;

			if (!IsWorse(in heap[worst], in heap[i]))
				return;

			(heap[i], heap[worst]) = (heap[worst], heap[i]);
			i = worst;
		}
	}
}
