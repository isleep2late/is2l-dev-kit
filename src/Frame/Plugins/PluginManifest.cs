using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Isleep2late.Files.Services.Plugins;

public enum PluginKind
{
	Panel,
	Part,
	Script,
	Data,
}

public sealed record PluginFile(string Path, string Sha256);

public sealed record PluginManifest(
	string Id,
	string Name,
	string Version,
	PluginKind Kind,
	int Api,
	string MinFrame,
	IReadOnlyList<string> Heads,
	string? Assembly,
	string? Part,
	string? Replaces,
	string Author,
	string Summary,
	IReadOnlyList<PluginFile> Files)
{
	public const string FileName = "plugin.json";

	public const string Schema = "is2l-plugin/1";

	public const int MaxFiles = 4000;

	public bool RunsOn(string head) => Heads.Count == 0 || Heads.Any(h => string.Equals(h, head, StringComparison.OrdinalIgnoreCase));

	private static readonly HashSet<string> DeviceNames = new(StringComparer.OrdinalIgnoreCase)
	{
		"con", "prn", "aux", "nul", "conin$", "conout$",
		"com0", "com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9",
		"lpt0", "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9",
	};

	public static bool DeviceName(string segment)
	{
		var dot = segment.IndexOf('.');
		return DeviceNames.Contains((dot < 0 ? segment : segment[..dot]).TrimEnd(' '));
	}

	public static bool IdOk(string? id) =>
		id is { Length: > 0 and <= 80 } && char.IsAsciiLetterOrDigit(id[0]) && char.IsAsciiLetterOrDigit(id[^1])
		&& id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or '.' or '_')
		&& !DeviceName(id);

	public static bool PathOk(string? path)
	{
		if (string.IsNullOrWhiteSpace(path) || path.Length > 240 || path.Contains('\\') || path.Contains(':') || path.StartsWith('/'))
			return false;
		var parts = path.Split('/');
		return parts.All(p => p.Length > 0 && p != "." && p != ".." && p[^1] != '.' && p[^1] != ' ' && p[0] != ' '
			&& !DeviceName(p) && p.All(c => !char.IsControl(c) && c is not ('<' or '>' or '"' or '|' or '?' or '*')));
	}

	public static bool ReservedName(string path) =>
		string.Equals(path, FileName, StringComparison.OrdinalIgnoreCase) || string.Equals(path, PluginSignature.FileName, StringComparison.OrdinalIgnoreCase)
		|| string.Equals(path, PluginStore.RemoveMarker, StringComparison.OrdinalIgnoreCase);

	private static PluginKind? KindOf(string text) => text.Replace("-", "", StringComparison.Ordinal).ToLowerInvariant() switch
	{
		"panel" => PluginKind.Panel,
		"part" => PluginKind.Part,
		"autopilot" => PluginKind.Script,
		"data" => PluginKind.Data,
		_ => null,
	};

	public static (PluginManifest? Manifest, string? Error) Parse(string? json)
	{
		if (string.IsNullOrWhiteSpace(json))
			return (null, "plugin.json is empty");
		try
		{
			using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
			var root = doc.RootElement;
			if (root.ValueKind != JsonValueKind.Object)
				return (null, "plugin.json is not an object");
			var schema = Str(root, "schema");
			if (schema != Schema)
				return (null, $"plugin.json schema is \"{schema}\", not \"{Schema}\"");
			var id = Str(root, "id");
			if (!IdOk(id))
				return (null, "the id must be 1-80 characters of a-z, 0-9, '-', '.' or '_', start and end with a letter or digit, and not be a device name such as con or nul");
			if (PanelOrder.ReservedId(id))
				return (null, PanelOrder.ReservedIdMessage(id!));
			var name = Str(root, "name");
			if (string.IsNullOrWhiteSpace(name))
				return (null, "the plug-in has no name");
			var version = Str(root, "version");
			if (!PluginVersion.Exact(version))
				return (null, $"the version \"{version}\" is not a number like 1.2.3 (digits and dots only)");
			if (KindOf(Str(root, "kind")) is not { } kind)
				return (null, "the kind must be panel, part, autopilot or data");
			var api = 1;
			if (root.TryGetProperty("api", out var a) && (a.ValueKind != JsonValueKind.Number || !a.TryGetInt32(out api) || api < 1))
				return (null, "the api must be a whole number, 1 or higher");
			var minFrame = Str(root, "frame");
			if (minFrame.Length == 0)
				minFrame = "1.0.6";
			if (PluginVersion.Parse(minFrame) is null)
				return (null, $"the frame version \"{minFrame}\" is not a number like 1.0.6");
			var heads = Strs(root, "heads");
			var assembly = Opt(root, "assembly");
			var part = Opt(root, "part");
			var replaces = Opt(root, "replaces");
			if (replaces is not null && !IdOk(replaces))
				return (null, "\"replaces\" is not a plug-in id");
			var files = new List<PluginFile>();
			if (root.TryGetProperty("files", out var fs) && fs.ValueKind == JsonValueKind.Array)
			{
				foreach (var f in fs.EnumerateArray())
				{
					if (f.ValueKind != JsonValueKind.Object)
						return (null, "each entry of \"files\" must be an object with \"path\" and \"sha256\"");
					var path = Str(f, "path");
					var sha = Str(f, "sha256").ToLowerInvariant();
					if (!PathOk(path))
						return (null, $"the file path \"{path}\" is not allowed");
					if (sha.Length != 64 || !sha.All(char.IsAsciiHexDigitLower))
						return (null, $"{path}: sha256 must be 64 hex digits");
					if (ReservedName(path))
						return (null, $"\"files\" must not list {path}: plugin.json, plugin.sig and {PluginStore.RemoveMarker} are the frame's own names");
					if (files.Any(x => string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase)))
						return (null, $"{path} is listed twice");
					files.Add(new PluginFile(path, sha));
				}
			}
			if (files.Count > MaxFiles)
				return (null, $"more than {MaxFiles} files");
			if (kind == PluginKind.Panel && assembly is null)
				return (null, "a panel plug-in names its \"assembly\"");
			if (kind == PluginKind.Part && (assembly is null || part is null))
				return (null, "a part plug-in names its \"part\" and its \"assembly\"");
			if (kind == PluginKind.Part && replaces is null)
				return (null, "a part plug-in names the built-in part it replaces in \"replaces\"");
			if (assembly is not null && !files.Any(f => f.Path == assembly))
				return (null, $"the assembly {assembly} is not in \"files\"");
			if (kind is PluginKind.Script or PluginKind.Data && files.Count == 0)
				return (null, "the plug-in carries no files");
			return (new PluginManifest(id, name.Trim(), version, kind, api, minFrame, heads, assembly, part, replaces, Str(root, "author"), Str(root, "summary"), files), null);
		}
		catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException)
		{
			return (null, "plugin.json is not valid JSON: " + ex.Message);
		}

		static string Str(JsonElement e, string name) =>
			e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()!.Trim() : "";

		static string? Opt(JsonElement e, string name) => Str(e, name) is { Length: > 0 } s ? s : null;

		static IReadOnlyList<string> Strs(JsonElement e, string name) =>
			e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
				? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!.Trim().ToLowerInvariant()).Where(x => x.Length > 0).ToArray()
				: [];
	}
}

public static class PluginVersion
{
	public static bool Exact(string? text) =>
		text is { Length: > 0 and <= 40 } && System.Text.RegularExpressions.Regex.IsMatch(text, "^[0-9]{1,9}(\\.[0-9]{1,9}){1,3}$");

	public static Version? Parse(string? text)
	{
		if (string.IsNullOrWhiteSpace(text))
			return null;
		var core = text.Trim().TrimStart('v', 'V');
		var cut = core.IndexOfAny(['-', '+', ' ']);
		if (cut >= 0)
			core = core[..cut];
		if (!core.Contains('.'))
			core += ".0";
		return Version.TryParse(core, out var v) && v.Major >= 0 ? new Version(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0)) : null;
	}

	public static int Compare(string? a, string? b) => (Parse(a) ?? new Version(0, 0)).CompareTo(Parse(b) ?? new Version(0, 0));
}
