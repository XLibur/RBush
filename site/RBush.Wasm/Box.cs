using RBush;

namespace RBush.Wasm;

internal sealed class Box(int id, Envelope envelope) : ISpatialData
{
	private Envelope _envelope = envelope;

	public int Id { get; } = id;

	public ref readonly Envelope Envelope => ref _envelope;

	public void MoveTo(in Envelope envelope) => _envelope = envelope;
}
