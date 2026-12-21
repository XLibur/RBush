using System.Runtime.CompilerServices;

namespace RBush;

public partial class RBush<T, TAccessor>
{
	/// <summary>
	/// A node in the tree. A leaf (<see cref="Height"/> 1) holds items; any other
	/// node holds child nodes.
	/// </summary>
	public sealed class Node : ISpatialData
	{
		private Envelope _envelope = Envelope.EmptyBounds;

		// Leaf storage: the items and, at the same index, the envelope each item had
		// when it was added. Searches read the envelopes, never the items.
		internal T[] _items = [];
		internal Envelope[] _itemEnvelopes = [];

		// Branch storage.
		internal Node[] _children = [];

		private Node(int height) => Height = height;

		internal static Node CreateLeaf(int capacity) =>
			new(1) { _items = new T[capacity], _itemEnvelopes = new Envelope[capacity] };

		// Takes ownership of the arrays.
		internal static Node CreateLeaf(T[] items, Envelope[] envelopes, int count)
		{
			var node = new Node(1) { _items = items, _itemEnvelopes = envelopes, Count = count };
			node.ResetEnvelope();
			return node;
		}

		internal static Node CreateBranch(int height, int capacity) =>
			new(height) { _children = new Node[capacity] };

		/// <summary>
		/// The height of the node. A leaf has height 1.
		/// </summary>
		public int Height { get; }

		/// <summary>
		/// Whether the node is a leaf, which holds items rather than child nodes.
		/// </summary>
		public bool IsLeaf => Height == 1;

		/// <summary>
		/// The number of items (in a leaf) or child nodes (in any other node).
		/// </summary>
		public int Count { get; private set; }

		/// <summary>
		/// The items of a leaf. Empty for any other node.
		/// </summary>
		public ReadOnlySpan<T> Items => IsLeaf ? _items.AsSpan(0, Count) : default;

		/// <summary>
		/// The child nodes of a node that is not a leaf. Empty for a leaf.
		/// </summary>
		public ReadOnlySpan<Node> Children => IsLeaf ? default : _children.AsSpan(0, Count);

		/// <summary>
		/// The bounding box of everything below this node.
		/// </summary>
		public ref readonly Envelope Envelope => ref _envelope;

		internal void AddItem(T item, in Envelope envelope, int growthLimit)
		{
			if (Count == _items.Length)
			{
				var capacity = NextCapacity(Count, growthLimit);
				Array.Resize(ref _items, capacity);
				Array.Resize(ref _itemEnvelopes, capacity);
			}

			_items[Count] = item;
			_itemEnvelopes[Count] = envelope;
			Count++;
			_envelope = _envelope.Extend(envelope);
		}

		internal void AddChild(Node child, int growthLimit)
		{
			if (Count == _children.Length)
				Array.Resize(ref _children, NextCapacity(Count, growthLimit));

			_children[Count++] = child;
			_envelope = _envelope.Extend(child._envelope);
		}

		// Doubles, but stays within the limit (maxEntries + 1: a node overflows by one
		// before it splits) unless the node is already that full.
		private static int NextCapacity(int count, int growthLimit) =>
			Math.Max(count + 1, Math.Min(Math.Max(4, count * 2), growthLimit));

		// An insert only adds `added` below this node, so the union stays exact.
		internal void ExtendEnvelope(in Envelope added) =>
			_envelope = _envelope.Extend(added);

		// Keeps leaf entries [0, count) in new arrays of the given capacity.
		internal void ReallocateLeaf(int count, int capacity)
		{
			var items = new T[capacity];
			var envelopes = new Envelope[capacity];
			Array.Copy(_items, items, count);
			Array.Copy(_itemEnvelopes, envelopes, count);
			_items = items;
			_itemEnvelopes = envelopes;
			Count = count;
			ResetEnvelope();
		}

		// Keeps entries [0, count) and drops the rest.
		internal void Truncate(int count)
		{
			if (IsLeaf)
			{
				if (RuntimeHelpers.IsReferenceOrContainsReferences<T>())
					Array.Clear(_items, count, Count - count);
			}
			else
			{
				Array.Clear(_children, count, Count - count);
			}

			Count = count;
			ResetEnvelope();
		}

		internal void ResetEnvelope()
		{
			var envelope = Envelope.EmptyBounds;
			if (IsLeaf)
			{
				var envelopes = _itemEnvelopes;
				for (var i = 0; i < Count; i++)
					envelope = envelope.Extend(envelopes[i]);
			}
			else
			{
				var children = _children;
				for (var i = 0; i < Count; i++)
					envelope = envelope.Extend(children[i]._envelope);
			}

			_envelope = envelope;
		}
	}
}
