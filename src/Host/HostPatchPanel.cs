using System;
using System.Collections.Generic;

namespace Is2l.Host;

public static class HostPatchPanel
{
	public const string Slot = "host.patch-panel";
}

public enum HostPatchKind
{
	Rewrite,
	AddToModList,
	InstallMod,
}

public sealed record HostPatchIgnored(string Where, string Why);

public sealed record HostPatchFolder(string Describe, int Patches, int IndexRows, DateTime ScannedUtc);

public sealed record HostPatchImage(string Name, long Size, string Crc32, string Sha1, bool Disc);

public sealed record HostPatchOffer(string Id, string Name, HostPatchKind Kind, string FormatName, bool Verified)
{
	public string? Version { get; init; }

	public string? Author { get; init; }

	public string? Description { get; init; }

	public string? Readme { get; init; }

	public string Where { get; init; } = "";

	public long Length { get; init; }
}

public interface IPatchPanel
{
	string Heading { get; }

	string Caption { get; }

	string FolderLine(HostPatchFolder folder);

	string IgnoredLine(IReadOnlyList<HostPatchIgnored> ignored);

	string NoneLine(bool anyInFolder);

	string ImageLine(HostPatchImage image, Func<long, string> size);

	string OfferLine(HostPatchOffer offer);

	string ReadmeOf(HostPatchOffer offer, Func<long, string> size);

	string PlanLine(HostPatchImage image, IReadOnlyList<HostPatchOffer> ordered, Func<long, string> size);

	string ApplyLabel(IReadOnlyList<HostPatchOffer> ordered);
}
