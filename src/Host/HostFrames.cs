using System;
using System.Collections.Generic;

namespace Is2l.Host;

public static class HostFrames
{
	public const string Slot = "host.frames";

	public const string None = "none";

	public const string SystemToken = "{system}";
}

public readonly record struct HostRect(int X, int Y, int W, int H)
{
	public int Right => X + W;

	public int Bottom => Y + H;
}

public sealed record HostFrameChoice(string Id, string Label)
{
	public string Wanted { get; init; } = "";

	public IReadOnlyList<string> FilePatterns { get; init; } = ["*.png"];

	public string? FileName { get; init; }

	public bool ScreenFromUser { get; init; }
}

public sealed record HostFrameRequest(string Choice, string System)
{
	public int PictureWidth { get; init; }

	public int PictureHeight { get; init; }

	public ReadOnlyMemory<byte> File { get; init; }

	public bool CheckOnly { get; init; }

	public HostRect? Screen { get; init; }
}

public sealed record HostFrameArt(int Width, int Height, uint[] Argb, HostRect Screen, int ScreenScale, string Source, bool DrawnByCode);

public sealed record HostFrameAnswer(HostFrameArt? Art, string? Why);

public interface IGameFrameProvider
{
	IReadOnlyList<HostFrameChoice> Choices(string system);

	HostFrameAnswer Art(HostFrameRequest request);
}
