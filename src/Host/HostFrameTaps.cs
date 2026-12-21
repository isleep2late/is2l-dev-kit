using System;

namespace Is2l.Host;

public static class HostFrameTapSlot
{
	public const int Writer = 250;

	public const int ReadOnly = 300;

	public const int Last = 999;
}

public interface IHostFrameTaps
{
	IDisposable Add(IHostFrameTap tap, bool forThisSessionOnly = false);
}

public interface IHostFrameTap
{
	int Slot { get; }

	string Name { get; }

	void OnFrame(IHostFrame frame);
}

public interface IHostFrame
{
	string Core { get; }

	bool Scripted { get; }

	string? Unsupported => null;

	bool Peek(uint address, Span<byte> into);

	bool PeekAt(ulong address, Span<byte> into) => address <= uint.MaxValue && Peek((uint) address, into);

	bool Poke(uint address, ReadOnlySpan<byte> bytes) => false;

	bool PokeAt(ulong address, ReadOnlySpan<byte> bytes) => address <= uint.MaxValue && Poke((uint) address, bytes);
}
