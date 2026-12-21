using System;

namespace Is2l.Host;

public static class HostFrameTapSlot
{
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

	bool Peek(uint address, Span<byte> into);
}
