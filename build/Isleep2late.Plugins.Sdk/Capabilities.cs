using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text.Json;

namespace Isleep2late.Plugins;

public static class Caps
{
	public const string Sdk = "sdk/2";
	public const string Doc = "doc/1";
	public const string Files = "files/1";
	public const string View = "view/1";
	public const string Video = "video/1";
	public const string Core = "core/1";
	public const string CoreNative = "core/1.native";
	public const string Data = "data/1";
	public const string Script = "script/1";
	public const string Re = "re/1";
	public const string Process = "process/1";
	public const string Debug = "debug/1";

	public static IReadOnlyList<string> Frozen { get; } = [Sdk, Doc, Files, View, Video, Core, CoreNative, Data, Script, Re, Process, Debug];
}

public static class Kinds
{
	public const string Panel = "panel";
	public const string Part = "part";
	public const string AutoPilot = "autopilot";
	public const string Data = "data";
	public const string Core = "core";

	public static IReadOnlyList<string> Frozen { get; } = [Panel, Part, AutoPilot, Data, Core];
}

public static class DataTypes
{
	public const string ViewProfile = "view-profile";
	public const string Patch = "patch";
	public const string Cheats = "cheats";
	public const string Format = "format";
	public const string SleighLanguage = "sleigh-language";

	public static IReadOnlyList<string> Known { get; } = [ViewProfile, Patch, Cheats, Format, SleighLanguage];
}

public static class Contributes
{
	public const string Formats = "formats";
	public const string Openers = "openers";
	public const string Analyzers = "analyzers";
	public const string Containers = "containers";
	public const string Exporters = "exporters";
	public const string Views = "views";
	public const string SendTo = "sendTo";
	public const string Systems = "systems";
	public const string Cores = "cores";
	public const string ViewProfiles = "viewProfiles";
	public const string Languages = "languages";
	public const string Scripts = "scripts";
	public const string Tools = "tools";

	public static IReadOnlyList<string> Frozen { get; } = [Formats, Openers, Analyzers, Containers, Exporters, Views, SendTo, Systems, Cores, ViewProfiles, Languages, Scripts, Tools];
}

public static class Permissions
{
	public const string DocumentsRead = "documents.read";
	public const string DocumentsWrite = "documents.write";
	public const string FilesPick = "files.pick";
	public const string FilesWorkspace = "files.workspace";
	public const string ProcessExternal = "process.external";
	public const string Native = "native";
	public const string MemoryRead = "memory.read";
	public const string MemoryWrite = "memory.write";
	public const string InputInject = "input.inject";
	public const string VideoTap = "video.tap";
	public const string ViewControl = "view.control";
	public const string SavesRead = "saves.read";
	public const string Debug = "debug";
	public const string Network = "network";

	public static IReadOnlyList<string> Frozen { get; } = [DocumentsRead, DocumentsWrite, FilesPick, FilesWorkspace, ProcessExternal, Native, MemoryRead, MemoryWrite, InputInject, VideoTap, ViewControl, SavesRead, Debug, Network];

	public static IReadOnlyList<string> Reserved { get; } = [Network];

	public static IReadOnlyList<string> NeedSignature { get; } = [Native];

	public static IReadOnlyList<string> WarnUnsigned { get; } = [DocumentsWrite, ProcessExternal];

	public static IReadOnlyList<string> DesktopOnly { get; } = [ProcessExternal];
}

public readonly record struct Capability(string Name, int Major, int Minor, string Feature)
{
	[EditorBrowsable(EditorBrowsableState.Never)]
	public static bool ProofLooseMajor { get; set; }

	public static Capability? Parse(string? text)
	{
		if (string.IsNullOrWhiteSpace(text))
			return null;
		var slash = text.IndexOf('/');
		if (slash <= 0 || slash == text.Length - 1)
			return null;
		var name = text[..slash];
		var rest = text[(slash + 1)..];
		var feature = "";
		var dot = rest.IndexOf('.');
		var majorText = dot < 0 ? rest : rest[..dot];
		var minor = 0;
		if (dot >= 0)
		{
			var tail = rest[(dot + 1)..];
			if (int.TryParse(tail, out var m) && m >= 0)
				minor = m;
			else if (tail.Length > 0 && tail.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or '_'))
				feature = tail;
			else
				return null;
		}
		if (!int.TryParse(majorText, out var major) || major < 1)
			return null;
		if (!name.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or '_' or '.'))
			return null;
		return new Capability(name, major, minor, feature);
	}

	public bool Satisfies(Capability required) =>
		Name == required.Name && Feature == required.Feature
		&& (ProofLooseMajor ? Major >= required.Major : Major == required.Major)
		&& (Major != required.Major || Minor >= required.Minor);

	public override string ToString() => Feature.Length > 0 ? $"{Name}/{Major}.{Feature}" : Minor > 0 ? $"{Name}/{Major}.{Minor}" : $"{Name}/{Major}";

	public static IReadOnlyList<string> Missing(IEnumerable<string> required, IEnumerable<string> offered)
	{
		var have = offered.Select(Parse).Where(c => c is not null).Select(c => c!.Value).ToList();
		var missing = new List<string>();
		foreach (var r in required)
		{
			if (Parse(r) is not { } need || !have.Any(h => h.Satisfies(need)))
				missing.Add(r);
		}
		return missing;
	}
}

public interface IHostCapabilities
{
	IReadOnlyList<string> Offered { get; }

	bool Has(string capability);

	string? VersionOf(string name);

	bool CoreNative { get; }

	IReadOnlyDictionary<string, JsonElement> Extensions { get; }
}

public sealed class HostCapabilities : IHostCapabilities
{
	public HostCapabilities(IEnumerable<string> offered, bool coreNative, IReadOnlyDictionary<string, JsonElement>? extensions = null)
	{
		Offered = offered.Where(o => Capability.Parse(o) is not null).Distinct(StringComparer.Ordinal).ToList();
		CoreNative = coreNative;
		Extensions = extensions ?? new Dictionary<string, JsonElement>();
	}

	public IReadOnlyList<string> Offered { get; }

	public bool CoreNative { get; }

	public IReadOnlyDictionary<string, JsonElement> Extensions { get; }

	public bool Has(string capability) =>
		Capability.Missing([capability], Offered).Count == 0 && (capability != Caps.CoreNative || CoreNative);

	public string? VersionOf(string name) =>
		Offered.Select(Capability.Parse).Where(c => c is { } v && v.Name == name && v.Feature.Length == 0).Select(c => c!.Value.ToString()).FirstOrDefault();
}
