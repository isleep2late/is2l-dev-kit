using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Isleep2late.Files.Services.Plugins;

public enum PluginKind
{
	Panel,
	Part,
	AutoPilot,
	Data,
	Core,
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
	IReadOnlyDictionary<string, string> Assemblies,
	string? Part,
	string? Replaces,
	string Author,
	string Summary,
	IReadOnlyList<PluginFile> Files)
{
	public const string FileName = "plugin.json";

	public const string Schema = "is2l-plugin/1";

	public const string Schema2 = "is2l-plugin/2";

	public const string AnyPlatform = "any";

	public int SchemaVersion { get; init; } = 1;

	public string TextSha256 { get; init; } = "";

	public IReadOnlyList<string> Requires { get; init; } = [];

	public IReadOnlyList<string> Permissions { get; init; } = [];

	public IReadOnlyDictionary<string, JsonElement> Contributes { get; init; } = new Dictionary<string, JsonElement>();

	public IReadOnlyList<string> IgnoredContributes { get; init; } = [];

	public IReadOnlyDictionary<string, IReadOnlyList<string>> NativeFiles { get; init; } = new Dictionary<string, IReadOnlyList<string>>();

	public IReadOnlyDictionary<string, JsonElement> Extensions { get; init; } = new Dictionary<string, JsonElement>();

	public bool Asks(string permission) => Permissions.Contains(permission, StringComparer.Ordinal);

	public bool ShipsNative => NativeFiles.Count > 0 || Asks(Isleep2late.Plugins.Permissions.Native);

	public IReadOnlyList<string> NativeFor(string rid) => NativeFiles.TryGetValue(rid, out var list) ? list : [];

	public const int MaxFiles = 4000;

	public bool RunsOn(string head) => Heads.Count == 0 || Heads.Any(h => string.Equals(h, head, StringComparison.OrdinalIgnoreCase));

	public static IReadOnlyList<string> KnownHeads { get; } = [Isleep2late.Plugins.PluginApi.HeadDesktop, Isleep2late.Plugins.PluginApi.HeadAndroid, Isleep2late.Plugins.PluginApi.HeadIos];

	public static IReadOnlyList<string> CodeHeads { get; } = [Isleep2late.Plugins.PluginApi.HeadDesktop, Isleep2late.Plugins.PluginApi.HeadAndroid];

	public string? AssemblyFor(string head) =>
		Assemblies.TryGetValue(head, out var own) ? own : Assembly;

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
		"autopilot" => PluginHost2.ProofPlant == "dk-autopilot-kind" ? PluginKind.Data : PluginKind.AutoPilot,
		"data" => PluginKind.Data,
		"core" => PluginKind.Core,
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
			if (schema != Schema && schema != Schema2)
				return (null, $"plugin.json schema is \"{schema}\", not \"{Schema}\" or \"{Schema2}\"");
			var v2 = schema == Schema2;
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
				return (null, v2 ? "the kind must be panel, part, autopilot, data or core" : "the kind must be panel, part, autopilot or data");
			if (kind == PluginKind.Core && !v2)
				return (null, $"a core plug-in needs schema \"{Schema2}\"");
			var api = 1;
			if (root.TryGetProperty("api", out var a) && (a.ValueKind != JsonValueKind.Number || !a.TryGetInt32(out api) || api < 1))
				return (null, "the api must be a whole number, 1 or higher");
			if (v2 && !root.TryGetProperty("api", out _))
				api = Isleep2late.Plugins.PluginApi.Frozen;
			if (v2 && api < Isleep2late.Plugins.PluginApi.Frozen)
				return (null, $"a \"{Schema2}\" plug-in has api {Isleep2late.Plugins.PluginApi.Frozen} or higher");
			var minFrame = Str(root, "frame");
			if (minFrame.Length == 0)
				minFrame = "1.0.6";
			if (PluginVersion.Parse(minFrame) is null)
				return (null, $"the frame version \"{minFrame}\" is not a number like 1.0.6");
			var heads = Strs(root, "heads");
			var assembly = Opt(root, "assembly");
			var assemblies = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			if (root.TryGetProperty("assemblies", out var perHead))
			{
				if (perHead.ValueKind != JsonValueKind.Object)
					return (null, "\"assemblies\" must be an object that names one file for each head, such as {\"desktop\": \"MyPanel.dll\", \"android\": \"MyPanelPhone.dll\"}");
				foreach (var entry in perHead.EnumerateObject())
				{
					var head = entry.Name.Trim().ToLowerInvariant();
					if (!KnownHeads.Contains(head))
						return (null, $"\"assemblies\" names the head \"{entry.Name}\"; the heads are {string.Join(", ", KnownHeads.SkipLast(1))} and {KnownHeads[^1]}");
					if (entry.Value.ValueKind != JsonValueKind.String || entry.Value.GetString()!.Trim() is not { Length: > 0 } file)
						return (null, $"\"assemblies\" names no file for {head}");
					if (!assemblies.TryAdd(head, file))
						return (null, $"\"assemblies\" names {head} twice");
				}
			}
			var part = Opt(root, "part");
			var replaces = Opt(root, "replaces");
			if (replaces is not null && !IdOk(replaces))
				return (null, "\"replaces\" is not a plug-in id");
			var files = new List<PluginFile>();
			var native = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
			var sections = new List<(string Platform, JsonElement List)>();
			if (root.TryGetProperty("files", out var fs) && fs.ValueKind == JsonValueKind.Array)
				sections.Add((AnyPlatform, fs));
			else if (v2 && root.TryGetProperty("files", out fs) && fs.ValueKind == JsonValueKind.Object)
			{
				foreach (var sec in fs.EnumerateObject())
				{
					var platform = sec.Name.Trim();
					if (platform.Length == 0 || platform.Length > 40 || !platform.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or '_'))
						return (null, $"\"files\" names the platform \"{sec.Name}\"; use \"any\" or a runtime id such as linux-x64");
					if (sec.Value.ValueKind != JsonValueKind.Array)
						return (null, $"\"files\".{platform} must be a list");
					sections.Add((platform, sec.Value));
				}
			}
			else if (root.TryGetProperty("files", out fs) && fs.ValueKind != JsonValueKind.Null)
				return (null, v2 ? "\"files\" must be a list, or an object of lists keyed by platform (\"any\", \"linux-x64\", ...)" : "\"files\" must be a list");
			foreach (var (platform, list) in sections)
			{
				var mine = new List<string>();
				foreach (var f in list.EnumerateArray())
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
					mine.Add(path);
				}
				if (platform != AnyPlatform && mine.Count > 0)
					native[platform] = mine;
			}
			var requires = new List<string>();
			if (root.TryGetProperty("requires", out var req) && req.ValueKind == JsonValueKind.Object && req.TryGetProperty("capabilities", out var capList))
			{
				if (capList.ValueKind != JsonValueKind.Array)
					return (null, "\"requires\".capabilities must be a list such as [\"sdk/2\", \"doc/1\"]");
				foreach (var c in capList.EnumerateArray())
				{
					var text = c.ValueKind == JsonValueKind.String ? c.GetString()!.Trim() : "";
					if (Isleep2late.Plugins.Capability.Parse(text) is null)
						return (null, $"\"requires\" lists \"{text}\", which is not a capability like sdk/2 or view/1.2");
					requires.Add(text);
				}
			}
			var permissions = new List<string>();
			if (root.TryGetProperty("permissions", out var perms))
			{
				if (perms.ValueKind != JsonValueKind.Array)
					return (null, "\"permissions\" must be a list such as [\"documents.read\"]");
				foreach (var pe in perms.EnumerateArray())
				{
					var text = pe.ValueKind == JsonValueKind.String ? pe.GetString()!.Trim() : "";
					if (!Isleep2late.Plugins.Permissions.Frozen.Contains(text))
						return (null, $"\"permissions\" lists \"{text}\", which is not a permission this frame knows ({string.Join(", ", Isleep2late.Plugins.Permissions.Frozen)})");
					if (Isleep2late.Plugins.Permissions.Reserved.Contains(text))
						return (null, $"the permission \"{text}\" is reserved and granted to no plug-in in {Isleep2late.Plugins.PluginApi.FrozenFrame}");
					if (!permissions.Contains(text))
						permissions.Add(text);
				}
			}
			if (native.Count > 0 && !permissions.Contains(Isleep2late.Plugins.Permissions.Native))
				return (null, $"the plug-in ships native files for {string.Join(", ", native.Keys)} but does not ask for the \"native\" permission");
			var contributes = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
			var ignored = new List<string>();
			if (root.TryGetProperty("contributes", out var contrib))
			{
				if (contrib.ValueKind != JsonValueKind.Object)
					return (null, "\"contributes\" must be an object");
				foreach (var c in contrib.EnumerateObject())
				{
					if (Isleep2late.Plugins.Contributes.Frozen.Contains(c.Name))
					{
						if (c.Value.ValueKind != JsonValueKind.Array)
							return (null, $"\"contributes\".{c.Name} must be a list");
						contributes[c.Name] = c.Value.Clone();
					}
					else
						ignored.Add(c.Name);
				}
			}
			if (contributes.ContainsKey(Isleep2late.Plugins.Contributes.Tools) && !permissions.Contains(Isleep2late.Plugins.Permissions.ProcessExternal))
				return (null, "the plug-in contributes \"tools\" but does not ask for the \"process.external\" permission");
			if (kind == PluginKind.Core && !contributes.ContainsKey(Isleep2late.Plugins.Contributes.Cores))
				return (null, "a core plug-in lists at least one entry in \"contributes\".cores");
			var extensions = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
			if (root.TryGetProperty("extensions", out var ext) && ext.ValueKind == JsonValueKind.Object)
				foreach (var e in ext.EnumerateObject())
					extensions[e.Name] = e.Value.Clone();
			if (files.Count > MaxFiles)
				return (null, $"more than {MaxFiles} files");
			if (kind == PluginKind.Panel && assembly is null && assemblies.Count == 0)
				return (null, "a panel plug-in names its \"assembly\", or one file for each head in \"assemblies\"");
			if (kind != PluginKind.Panel && assemblies.Count > 0)
				return (null, "only a panel plug-in can name \"assemblies\"");
			if (kind == PluginKind.Panel && assembly is null && (heads.Count == 0 ? CodeHeads : heads).FirstOrDefault(h => !assemblies.ContainsKey(h)) is { } bare)
				return (null, $"the plug-in says it runs on {bare} but \"assemblies\" names no file for {bare}");
			if (assemblies.FirstOrDefault(a => !files.Any(f => f.Path == a.Value)) is { Value: { } missing })
				return (null, $"the assembly {missing} is not in \"files\"");
			if (kind == PluginKind.Part && (assembly is null || part is null))
				return (null, "a part plug-in names its \"part\" and its \"assembly\"");
			if (kind == PluginKind.Part && replaces is null)
				return (null, "a part plug-in names the built-in part it replaces in \"replaces\"");
			if (assembly is not null && !files.Any(f => f.Path == assembly))
				return (null, $"the assembly {assembly} is not in \"files\"");
			if (kind is PluginKind.AutoPilot or PluginKind.Data or PluginKind.Core && files.Count == 0)
				return (null, "the plug-in carries no files");
			return (new PluginManifest(id, name.Trim(), version, kind, api, minFrame, heads, assembly, assemblies, part, replaces, Str(root, "author"), Str(root, "summary"), files)
			{
				SchemaVersion = v2 ? 2 : 1,
				TextSha256 = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(json))),
				Requires = requires,
				Permissions = permissions,
				Contributes = contributes,
				IgnoredContributes = ignored,
				NativeFiles = native,
				Extensions = extensions,
			}, null);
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
