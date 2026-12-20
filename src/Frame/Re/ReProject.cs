using System.Security.Cryptography;
using System.Text.Json;
using Isleep2late.Files.Services.Re.Loaders;
using Isleep2late.Plugins;

namespace Isleep2late.Files.Services.Re;

public sealed record ReLanguageFiles(string Id, string Sla, string Pspec, string Cspec);

public sealed record ReFunction(ulong Address, string Name, int Instructions, bool Thumb = false, ulong End = 0, string Source = "");

public sealed record ReXref(ulong From, ulong To, string Kind);

public sealed record RePatchEdit(ulong Address, long FileOffset, byte[] Old, byte[] New);

public static class SleighPack
{
	public const string EnvDir = "IS2L_SLEIGH_PACK";
	public const string PluginId = "org.isleep2late.sleigh-languages";
	public const string BundledFolder = "sleigh-languages";
	public const string StampFile = ".is2l-unpacked";

	static readonly object UnpackGate = new();

	public static IEnumerable<string> Candidates()
	{
		if (Environment.GetEnvironmentVariable(EnvDir) is { Length: > 0 } e) yield return e;
		if (InstalledFolder(new Plugins.PluginStore()) is { } installed) yield return installed;
		yield return Path.Combine(AppContext.BaseDirectory, "plugins", BundledFolder);
		yield return Path.Combine(AppContext.BaseDirectory, BundledFolder);
		yield return Path.Combine(AppPaths.AppDataDirectory, "plugins", PluginId);
		if (UnpackedFolder() is { } unpacked) yield return unpacked;
	}

	public static string? InstalledFolder(Plugins.PluginStore store)
	{
		try
		{
			var idDir = Path.Combine(store.RootPath, Plugins.PluginStore.InstalledFolder, PluginId);
			if (!Directory.Exists(idDir) || File.Exists(Path.Combine(idDir, Plugins.PluginStore.RemoveMarker))) return null;
			if (store.LoadPluginState().Disabled.Contains(PluginId)) return null;
			string? best = null;
			Version? bestVersion = null;
			foreach (var dir in Directory.EnumerateDirectories(idDir))
			{
				var name = Path.GetFileName(dir);
				if (name.StartsWith('.') || !File.Exists(Path.Combine(dir, Plugins.PluginManifest.FileName))) continue;
				if (Plugins.PluginVersion.Parse(name) is not { } v) continue;
				if (bestVersion is null || v > bestVersion) { best = dir; bestVersion = v; }
			}
			return best;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
	}

	public static string UnpackTarget => Path.Combine(AppPaths.AppDataDirectory, BundledFolder);

	public static string Stamp(byte[] manifest) =>
		Convert.ToHexString(SHA256.HashData(manifest)).ToLowerInvariant() + " " + FrameVersion.Value;

	public static bool UnpackCurrent(string target, byte[] manifest)
	{
		var stamp = Path.Combine(target, StampFile);
		var copy = Path.Combine(target, Plugins.PluginManifest.FileName);
		try
		{
			return File.Exists(stamp) && File.Exists(copy) && File.ReadAllText(stamp).Trim() == Stamp(manifest) && File.ReadAllBytes(copy).AsSpan().SequenceEqual(manifest);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
	}

	public static string Unpack(string target, byte[] manifest, Action<string> fill)
	{
		lock (UnpackGate)
		{
			if (UnpackCurrent(target, manifest)) return target;
			var fresh = target + ".tmp";
			if (Directory.Exists(fresh)) Directory.Delete(fresh, true);
			Directory.CreateDirectory(fresh);
			fill(fresh);
			File.WriteAllBytes(Path.Combine(fresh, Plugins.PluginManifest.FileName), manifest);
			File.WriteAllText(Path.Combine(fresh, StampFile), Stamp(manifest));
			if (Directory.Exists(target)) Directory.Delete(target, true);
			Directory.Move(fresh, target);
			return target;
		}
	}

	static string? UnpackedFolder()
	{
#if ANDROID
		try
		{
			var assets = global::Android.App.Application.Context.Assets;
			if (assets is null) return null;
			byte[] manifest;
			using (var s = assets.Open(BundledFolder + "/" + Plugins.PluginManifest.FileName))
			using (var m = new MemoryStream())
			{
				s.CopyTo(m);
				manifest = m.ToArray();
			}
			return Unpack(UnpackTarget, manifest, dest => CopyAssets(assets, BundledFolder, dest));
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or global::Java.IO.IOException) { return null; }
#else
		return null;
#endif
	}

#if ANDROID
	static void CopyAssets(global::Android.Content.Res.AssetManager assets, string path, string dest)
	{
		foreach (var name in assets.List(path) ?? [])
		{
			if (name.Length == 0 || name.StartsWith('.') || name.Contains("..", StringComparison.Ordinal)) continue;
			var child = path + "/" + name;
			if (path == BundledFolder && name == Plugins.PluginManifest.FileName) continue;
			var inner = assets.List(child);
			if (inner is { Length: > 0 })
			{
				var sub = Path.Combine(dest, name);
				Directory.CreateDirectory(sub);
				CopyAssets(assets, child, sub);
				continue;
			}
			using var from = assets.Open(child);
			using var to = File.Create(Path.Combine(dest, name));
			from.CopyTo(to);
		}
	}
#endif

	public static IReadOnlyList<ReLanguageFiles> Load(out string? folder)
	{
		foreach (var dir in Candidates())
		{
			var manifest = Path.Combine(dir, "plugin.json");
			if (!File.Exists(manifest)) continue;
			try
			{
				using var doc = JsonDocument.Parse(File.ReadAllText(manifest));
				var list = new List<ReLanguageFiles>();
				foreach (var l in doc.RootElement.GetProperty("contributes").GetProperty("languages").EnumerateArray())
				{
					string P(string k) => l.TryGetProperty(k, out var v) && v.GetString() is { Length: > 0 } s ? Path.Combine(dir, s) : "";
					list.Add(new ReLanguageFiles(l.GetProperty("id").GetString()!, P("sla"), P("pspec"), P("cspec")));
				}
				folder = dir;
				return list;
			}
			catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or IOException) { }
		}
		folder = null;
		return [];
	}
}

public sealed partial class ReProject : IDisposable
{
	public const int MaxFunctions = 20000;
	public const int MaxInstructionsPerFunction = 4000;
	public const int MaxInstructionsTotal = 400000;

	public static ReLimits DefaultDecompileLimits { get; } = new(15000, 768, 200000);

	readonly IRe _re;
	IReLanguage? _language;
	IReLanguage? _thumb;
	byte[] _original;

	public string FilePath { get; }
	public BinaryImage Image { get; private set; }
	public ReLanguageFiles? Language { get; private set; }
	public ReLanguageFiles? ThumbLanguage { get; private set; }
	public bool Interworking => _language is not null && _thumb is not null;
	public string NotesPath { get; }
	public SortedDictionary<ulong, ReFunction> Functions { get; } = [];
	public List<ReXref> Xrefs { get; } = [];
	public SortedDictionary<ulong, string> Notes { get; } = [];
	public SortedDictionary<ulong, string> Names { get; } = [];
	public HashSet<ulong> ThumbHints { get; } = [];
	public SortedDictionary<long, RePatchEdit> Edits { get; } = [];
	public ReLimits DecompileLimits { get; private set; } = DefaultDecompileLimits;
	public string Sha1 { get; }

	ReProject(IRe re, string path, byte[] data, string notesDir)
	{
		_re = re;
		FilePath = path;
		_original = data;
		Image = BinaryLoaders.Load((byte[])data.Clone(), Path.GetFileName(path));
		Sha1 = Convert.ToHexString(SHA1.HashData(data)).ToLowerInvariant();
		NotesPath = Path.Combine(notesDir, Sha1 + ".notes.json");
		LoadNotes();
	}

	public static async Task<ReProject> OpenAsync(IRe re, string path, string notesDir, CancellationToken ct)
	{
		var data = await File.ReadAllBytesAsync(path, ct);
		return new ReProject(re, path, data, notesDir);
	}

	static string? ArmPartner(string id) => id switch
	{
		"ARM:LE:32:v8" => "ARM:LE:32:v8T",
		"ARM:LE:32:v8T" => "ARM:LE:32:v8",
		_ => null
	};

	public async Task<ReStatus> UseLanguageAsync(ReLanguageFiles files, CancellationToken ct, IReadOnlyList<ReLanguageFiles>? pack = null)
	{
		_language?.Dispose();
		_thumb?.Dispose();
		_language = null;
		_thumb = null;
		Language = null;
		ThumbLanguage = null;
		var arm = files;
		ReLanguageFiles? thumb = null;
		if (ArmPartner(files.Id) is { } partnerId && pack?.FirstOrDefault(p => p.Id == partnerId) is { } partner)
		{
			if (files.Id.EndsWith('T')) { arm = partner; thumb = files; }
			else thumb = partner;
		}
		var r = await OpenOne(arm, ct);
		if (r.Status != ReStatus.Ok || r.Value is null) return r.Status;
		_language = r.Value;
		Language = arm;
		if (thumb is not null)
		{
			var t = await OpenOne(thumb, ct);
			if (t.Status == ReStatus.Ok && t.Value is not null) { _thumb = t.Value; ThumbLanguage = thumb; }
		}
		return ReStatus.Ok;
	}

	async Task<ReResult<IReLanguage>> OpenOne(ReLanguageFiles files, CancellationToken ct)
	{
		var cspec = files.Cspec;
		if (Image.CompilerSpecHint is { } hint)
		{
			var alt = Path.Combine(Path.GetDirectoryName(files.Sla) ?? "", hint);
			if (File.Exists(alt)) cspec = alt;
		}
		return await _re.OpenLanguageAsync(files.Sla, files.Pspec, cspec, ct);
	}

	public ReLanguageFiles? SuggestLanguage(IReadOnlyList<ReLanguageFiles> pack) =>
		Image.LanguageId is { } id ? pack.FirstOrDefault(p => p.Id == id) : null;

	bool IsThumbAt(ulong address) =>
		_thumb is not null && (_language is null || (FunctionContaining(address) is { } f ? f.Thumb && (f.End == 0 || address < f.End) || (f.End != 0 && address >= f.End && ThumbHints.Contains(address)) : ThumbHints.Contains(address)));

	(IReLanguage? Lang, string Id) LanguageAt(ulong address) =>
		IsThumbAt(address) ? (_thumb, ThumbLanguage!.Id) : (_language, Language?.Id ?? "");

	public async Task<ReResult<IReadOnlyList<ReInstruction>>> DisassembleAsync(ulong address, int count, CancellationToken ct)
	{
		var (lang, id) = LanguageAt(address);
		return lang is null ? new(ReStatus.BadLanguage, null, "Pick a processor first.") : await _re.DisasmAsync(lang, Image, address, new ReOptions(id) { Count = count }, ReLimits.Default, ct);
	}

	public async Task<ReResult<string>> DecompileAsync(ulong address, CancellationToken ct)
	{
		var (lang, id) = LanguageAt(address);
		return lang is null ? new(ReStatus.BadLanguage, null, "Pick a processor first.") : await _re.DecompileAsync(lang, Image, address, new ReOptions(id), DecompileLimits, ct);
	}

	public void SetDecompileLimits(int timeoutMs, int maxMemoryMb, int maxInstructions)
	{
		DecompileLimits = new ReLimits(Math.Clamp(timeoutMs, 1000, 600000), Math.Clamp(maxMemoryMb, 64, 8192), Math.Clamp(maxInstructions, 1000, 5000000));
		SaveNotes();
	}

	public IEnumerable<ReXref> XrefsTo(ulong address) => _xrefsTo.TryGetValue(address, out var l) ? l : [];

	public IEnumerable<ReXref> XrefsFrom(ulong address) => _xrefsFrom.TryGetValue(address, out var l) ? l : [];

	public ReFunction? FunctionContaining(ulong address)
	{
		if (_owner.TryGetValue(address, out var start) && Functions.TryGetValue(start, out var owned)) return owned;
		ReFunction? best = null;
		foreach (var f in Functions.Values)
		{
			if (f.Address > address) break;
			best = f;
		}
		return best;
	}

	public string NameAt(ulong address) =>
		Names.TryGetValue(address, out var n) ? n
		: Functions.TryGetValue(address, out var f) ? f.Name
		: Image.SymbolAt(address) ?? "";

	public void SetNote(ulong address, string text)
	{
		if (string.IsNullOrWhiteSpace(text)) Notes.Remove(address);
		else Notes[address] = text.Trim();
		SaveNotes();
	}

	public void Rename(ulong address, string name)
	{
		var n = name.Trim();
		if (n.Length == 0)
		{
			Names.Remove(address);
			if (Functions.TryGetValue(address, out var g)) Functions[address] = g with { Name = Image.SymbolAt(address) ?? $"FUN_{address:x8}" };
		}
		else
		{
			Names[address] = n;
			if (Functions.TryGetValue(address, out var f)) Functions[address] = f with { Name = n };
		}
		SaveNotes();
	}

	void ApplyNames()
	{
		foreach (var (a, n) in Names)
			if (Functions.TryGetValue(a, out var f)) Functions[a] = f with { Name = n };
	}

	static Dictionary<ulong, string> HexMap(JsonElement e)
	{
		var d = new Dictionary<ulong, string>();
		if (e.ValueKind != JsonValueKind.Object) return d;
		foreach (var p in e.EnumerateObject())
			if (ulong.TryParse(p.Name, System.Globalization.NumberStyles.HexNumber, null, out var a) && p.Value.GetString() is { } v) d[a] = v;
		return d;
	}

	void LoadNotes()
	{
		try
		{
			if (!File.Exists(NotesPath)) return;
			using var doc = JsonDocument.Parse(File.ReadAllText(NotesPath));
			var root = doc.RootElement;
			if (root.ValueKind != JsonValueKind.Object) return;
			if (!root.TryGetProperty("version", out _))
			{
				foreach (var (a, v) in HexMap(root)) Notes[a] = v;
				return;
			}
			if (root.TryGetProperty("comments", out var c)) foreach (var (a, v) in HexMap(c)) Notes[a] = v;
			if (root.TryGetProperty("names", out var n)) foreach (var (a, v) in HexMap(n)) Names[a] = v;
			if (root.TryGetProperty("thumb", out var t) && t.ValueKind == JsonValueKind.Array)
				foreach (var x in t.EnumerateArray())
					if (x.GetString() is { } hx && ulong.TryParse(hx, System.Globalization.NumberStyles.HexNumber, null, out var ta)) ThumbHints.Add(ta);
			if (root.TryGetProperty("limits", out var l) && l.ValueKind == JsonValueKind.Object)
			{
				int I(string k, int d) => l.TryGetProperty(k, out var v) && v.TryGetInt32(out var i) ? i : d;
				DecompileLimits = new ReLimits(I("timeoutMs", DefaultDecompileLimits.TimeoutMs), I("maxMemoryMb", DefaultDecompileLimits.MaxMemoryMb), I("maxInstructions", DefaultDecompileLimits.MaxInstructions));
			}
		}
		catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException) { }
	}

	void SaveNotes()
	{
		Directory.CreateDirectory(Path.GetDirectoryName(NotesPath)!);
		var tmp = NotesPath + ".tmp";
		var doc = new Dictionary<string, object>
		{
			["version"] = 2,
			["file"] = Path.GetFileName(FilePath),
			["comments"] = Notes.ToDictionary(k => k.Key.ToString("x"), v => v.Value),
			["names"] = Names.ToDictionary(k => k.Key.ToString("x"), v => v.Value),
			["thumb"] = ThumbHints.Order().Select(a => a.ToString("x")).ToList(),
			["limits"] = new Dictionary<string, int> { ["timeoutMs"] = DecompileLimits.TimeoutMs, ["maxMemoryMb"] = DecompileLimits.MaxMemoryMb, ["maxInstructions"] = DecompileLimits.MaxInstructions },
		};
		File.WriteAllText(tmp, JsonSerializer.Serialize(doc, new JsonSerializerOptions { WriteIndented = true }));
		File.Move(tmp, NotesPath, true);
	}

	public string? WriteBytes(ulong address, byte[] bytes)
	{
		if (!Image.DataIsFile) return "This format's code is stored compressed; patching it needs the decompressed file.";
		var off = Image.FileOffsetOf(address);
		if (off < 0 || off + bytes.Length > _original.Length) return "That address is not backed by bytes in the file.";
		for (var i = 0; i < bytes.Length; i++)
		{
			if (Image.FileOffsetOf(address + (ulong)i) != off + i) return "The bytes would cross into another segment.";
		}
		var old = Image.Data.AsSpan((int)off, bytes.Length).ToArray();
		bytes.CopyTo(Image.Data, (int)off);
		Edits[off] = new RePatchEdit(address, off, Edits.TryGetValue(off, out var prev) ? prev.Old : old, bytes);
		return null;
	}

	public void RevertEdits()
	{
		_original.CopyTo(Image.Data, 0);
		Edits.Clear();
	}

	public byte[] Patched() => Image.Data;

	public byte[] MakeIps() => PatchMaker.CreateIps(_original, Image.Data);

	public byte[] MakeBps() => PatchMaker.CreateBps(_original, Image.Data, $"is2l-re {Path.GetFileName(FilePath)} sha1 {Sha1}");

	public static byte[]? ParseHex(string text)
	{
		var t = text.Replace(" ", "").Replace("0x", "", StringComparison.OrdinalIgnoreCase);
		if (t.Length == 0 || t.Length % 2 != 0) return null;
		try { return Convert.FromHexString(t); } catch (FormatException) { return null; }
	}

	public static bool TryParseAddress(string text, out ulong address)
	{
		var t = text.Trim();
		if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) t = t[2..];
		return ulong.TryParse(t, System.Globalization.NumberStyles.HexNumber, null, out address);
	}

	public void Dispose()
	{
		_language?.Dispose();
		_thumb?.Dispose();
		_language = null;
		_thumb = null;
	}
}
