using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Is2l.Host;

public static class HostTapAssist
{
	public const string Slot = "host.tap-assist";
}

public enum HostCorner
{
	TopLeft,
	TopRight,
	BottomLeft,
	BottomRight,
}

public enum HostTapCancel
{
	Quiet,
	PadPressed,
}

public sealed record HostLuma(int Width, int Height, byte[] Luma);

public sealed record HostTapDialog(int X0, int Y0, int X1, int Y1, int Paper, IReadOnlyList<(int Lo, int Hi)> Lines);

public sealed record HostTap(double X, double Y, int Width, int Height)
{
	public bool WidePicture { get; init; }

	public bool Single { get; init; }

	public Action? Fallback { get; init; }

	public Func<bool>? MayWalk { get; init; }

	public double? WalkX { get; init; }

	public double? WalkY { get; init; }

	public Action? Blind { get; init; }
}

public sealed record HostTapAssistParts(Func<CancellationToken, Task<HostLuma?>> Grab, Action<uint> Hold, Action<string> Say)
{
	public Func<uint, int, CancellationToken, Task<byte[]?>>? IntroRead { get; init; }

	public Action<string>? Trace { get; init; }
}

public interface ITapAssistRun
{
	bool Tap(HostTap tap);

	void Cancel(HostTapCancel why);

	void TextBoxNext(bool on, bool only);

	HostCorner? HintAt { get; }

	bool Busy { get; }
}

public interface ITapAssist
{
	ITapAssistRun? Create(HostTapAssistParts parts);

	bool TextAt(HostLuma picture, double x, double y, bool loose);

	bool BlockAt(HostLuma picture, double x, double y, bool paperOnly);

	HostTapDialog? DialogOn(HostLuma picture);

	bool ChoiceBesides(HostLuma picture, HostTapDialog dialog);

	bool DialogSteady(HostLuma before, HostLuma now, HostTapDialog dialog);
}
