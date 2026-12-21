using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace RBush;

public partial class RBush<T, TAccessor>
{
	/// <summary>
	/// An item stored in a leaf, with the envelope it had when it was added.
	/// </summary>
	[SuppressMessage("Design", "CA1051:Do not declare visible instance fields", Justification = "Searches read the envelope in place; a property would copy it.")]
	[SuppressMessage("Performance", "CA1815:Override equals and operator equals on value types", Justification = "Entries are read, never compared.")]
	[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "An entry belongs to its tree type, as Node does.")]
	[StructLayout(LayoutKind.Auto)]
	public readonly struct LeafEntry(T item, Envelope envelope)
	{
		/// <summary>The envelope the item had when it was added.</summary>
		public readonly Envelope Envelope = envelope;

		/// <summary>The item.</summary>
		public readonly T Item = item;
	}

	/// <summary>
	/// A node in the tree. A leaf (<see cref="Height"/> 1) holds items; any other
	/// node holds child nodes.
	/// </summary>
	public sealed class Node : ISpatialData
	{
		private Envelope _envelope = Envelope.EmptyBounds;

		// A LeafEntry[] for a leaf, a Node[] for any other node. One field rather than
		// two keeps every node 8 bytes smaller.
		private object _storage;

		private Node(int height, object storage)
		{
			Height = height;
			_storage = storage;
		}

		internal static Node CreateLeaf(int capacity) =>
			new(1, new LeafEntry[capacity]);

		// Takes ownership of the array.
		internal static Node CreateLeaf(LeafEntry[] entries, int count)
		{
			var node = new Node(1, entries) { Count = count };
			node.ResetEnvelope();
			return node;
		}

		internal static Node CreateBranch(int height, int capacity) =>
			new(height, new Node[capacity]);

		// The storage, typed. Height decides the type, so the casts are not checked.
		internal LeafEntry[] Entries => Unsafe.As<LeafEntry[]>(_storage);

		internal Node[] ChildNodes => Unsafe.As<Node[]>(_storage);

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
		/// The items of a leaf, each with its stored envelope. Empty for any other node.
		/// </summary>
		public ReadOnlySpan<LeafEntry> Items => IsLeaf ? Entries.AsSpan(0, Count) : default;

		/// <summary>
		/// The child nodes of a node that is not a leaf. Empty for a leaf.
		/// </summary>
		public ReadOnlySpan<Node> Children => IsLeaf ? default : ChildNodes.AsSpan(0, Count);

		/// <summary>
		/// The bounding box of everything below this node.
		/// </summary>
		public ref readonly Envelope Envelope => ref _envelope;

		internal void AddItem(T item, in Envelope envelope, int growthLimit)
		{
			var entries = Entries;
			if (Count == entries.Length)
			{
				Array.Resize(ref entries, NextCapacity(Count, growthLimit));
				_storage = entries;
			}

			entries[Count++] = new LeafEntry(item, envelope);
			_envelope = _envelope.Extend(envelope);
		}

		internal void AddChild(Node child, int growthLimit)
		{
			var children = ChildNodes;
			if (Count == children.Length)
			{
				Array.Resize(ref children, NextCapacity(Count, growthLimit));
				_storage = children;
			}

			children[Count++] = child;
			_envelope = _envelope.Extend(child._envelope);
		}

		// Doubles, but stays within the limit (maxEntries + 1: a node overflows by one
		// before it splits) unless the node is already that full.
		private static int NextCapacity(int count, int growthLimit) =>
			Math.Max(count + 1, Math.Min(Math.Max(4, count * 2), growthLimit));

		// An insert only adds `added` below this node, so the union stays exact.
		internal void ExtendEnvelope(in Envelope added) =>
			_envelope = _envelope.Extend(added);

		// Keeps leaf entries [0, count) in a new array of the given capacity.
		internal void ReallocateLeaf(int count, int capacity)
		{
			var entries = new LeafEntry[capacity];
			Array.Copy(Entries, entries, count);
			_storage = entries;
			Count = count;
			ResetEnvelope();
		}

		// Keeps entries [0, count) and drops the rest.
		internal void Truncate(int count)
		{
			if (IsLeaf)
			{
				if (RuntimeHelpers.IsReferenceOrContainsReferences<T>())
					Array.Clear(Entries, count, Count - count);
			}
			else
			{
				Array.Clear(ChildNodes, count, Count - count);
			}

			Count = count;
			ResetEnvelope();
		}

		internal void ResetEnvelope()
		{
			var envelope = Envelope.EmptyBounds;
			if (IsLeaf)
			{
				var entries = Entries;
				for (var i = 0; i < Count; i++)
					envelope = envelope.Extend(entries[i].Envelope);
			}
			else
			{
				var children = ChildNodes;
				for (var i = 0; i < Count; i++)
					envelope = envelope.Extend(children[i]._envelope);
			}

			_envelope = envelope;
		}
	}
}
