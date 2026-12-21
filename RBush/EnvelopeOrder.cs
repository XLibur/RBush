namespace RBush;

// Sort orders for node splits. Structs, so the sort is specialized for each.
internal static class EnvelopeOrder
{
	internal readonly struct ByMinX : IComparer<Envelope>
	{
		public int Compare(Envelope x, Envelope y) => x.MinX.CompareTo(y.MinX);
	}

	internal readonly struct ByMinY : IComparer<Envelope>
	{
		public int Compare(Envelope x, Envelope y) => x.MinY.CompareTo(y.MinY);
	}
}
