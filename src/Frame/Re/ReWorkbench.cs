using System.Globalization;
using System.Text;
using Isleep2late.Plugins;

namespace Isleep2late.Files.Services.Re;

public sealed class ReWorkbench : IDisposable
{
	public static string Title => $"{ReBranding.FeatureName} ({ReBranding.PoweredBy})";

	readonly SleighRe? _re;
	readonly string? _why;
	CancellationTokenSource? _cts;

	public ReProject? Project { get; private set; }
	public IReadOnlyList<ReLanguageFiles> Pack { get; }
	public string? PackFolder { get; }
	public ulong Cursor { get; private set; }
	public string NotesDir { get; }

	public ReWorkbench(string notesDir)
	{
		NotesDir = notesDir;
		_re = SleighRe.TryLoad(out var why);
		_why = _re is null ? why : null;
		Pack = SleighPack.Load(out var folder);
		PackFolder = folder;
	}

	public string? Unavailable => _why ?? (Pack.Count == 0 ? "The processor-description pack (org.isleep2late.sleigh-languages) is not installed." : null);

	public bool CanDecompile => _re?.Caps.HasDecompiler == true;

	CancellationToken Fresh()
	{
		_cts?.Cancel();
		_cts?.Dispose();
		_cts = new CancellationTokenSource();
		return _cts.Token;
	}

	public void Cancel() => _cts?.Cancel();

	public async Task<string> OpenAsync(string path, IProgress<double>? progress)
	{
		if (_re is null) return _why ?? "The decompiler library is missing.";
		if (!File.Exists(path)) return "That file does not exist.";
		var ct = Fresh();
		Project?.Dispose();
		Project = await ReProject.OpenAsync(_re, path, NotesDir, ct);
		var img = Project.Image;
		var sb = new StringBuilder();
		sb.Append(img.Description).Append(". ");
		foreach (var w in img.Warnings) sb.Append(w).Append(' ');
		var lang = Project.SuggestLanguage(Pack);
		if (img.Classes.Count > 0) sb.Append($"{img.Classes.Count} classes listed. ");
		if (lang is null) { sb.Append("Pick a processor to disassemble."); return sb.ToString(); }
		var st = await Project.UseLanguageAsync(lang, ct, Pack);
		if (st != ReStatus.Ok) return sb.Append($"The processor {lang.Id} did not open ({st}).").ToString();
		Cursor = img.Entry;
		try
		{
			var a = await Project.AnalyzeAsync(progress, ct);
			sb.Append($"{Project.Functions.Count} functions, {Project.Xrefs.Count} references, {Project.Strings.Count} strings");
			if (Project.Interworking) sb.Append($", {Project.Functions.Values.Count(f => f.Thumb)} THUMB");
			if (a == ReStatus.Limit) sb.Append(" (analysis stopped at its instruction budget)");
			sb.Append('.');
		}
		catch (OperationCanceledException) { sb.Append("Analysis cancelled."); }
		return sb.ToString();
	}

	public async Task<string> SetLanguageAsync(string id)
	{
		if (Project is null) return "Open a file first.";
		var lang = Pack.FirstOrDefault(p => p.Id == id);
		if (lang is null) return "Unknown processor.";
		var ct = Fresh();
		var st = await Project.UseLanguageAsync(lang, ct, Pack);
		if (st != ReStatus.Ok) return $"The processor did not open ({st}).";
		try { await Project.AnalyzeAsync(null, ct); } catch (OperationCanceledException) { return "Analysis cancelled."; }
		return $"{lang.Id}: {Project.Functions.Count} functions.";
	}

	public void Goto(ulong address) => Cursor = address;

	public IReadOnlyList<(ulong Address, string Text)> FunctionRows(string filter)
	{
		if (Project is null) return [];
		return Project.Functions.Values
			.Where(f => filter.Length == 0 || f.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) || f.Address.ToString("x").Contains(filter, StringComparison.OrdinalIgnoreCase))
			.Take(5000)
			.Select(f => (f.Address, $"{f.Address:x8}  {(f.Thumb ? "T " : "")}{f.Name}"))
			.ToList();
	}

	public async Task<string> DisassemblyTextAsync(int count)
	{
		if (Project is null) return "";
		var r = await Project.DisassembleAsync(Cursor, count, Fresh());
		if (r.Value is null) return $"{r.Status}: {r.Message}";
		var sb = new StringBuilder();
		var buf = new byte[16];
		foreach (var i in r.Value)
		{
			if (Project.NameAt(i.Address) is { Length: > 0 } sym) sb.Append('\n').Append(sym).Append(":\n");
			var n = Project.Image.Read(i.Address, buf.AsSpan(0, Math.Min(i.Length, 16)));
			var hex = Convert.ToHexString(buf, 0, n).ToLowerInvariant();
			sb.Append(CultureInfo.InvariantCulture, $"{i.Address:x8}  {hex,-16}  {i.Mnemonic} {i.Operands}");
			if (Project.Notes.TryGetValue(i.Address, out var note)) sb.Append("   ; ").Append(note);
			if (i.Flows.Count > 0 && i.Flows.FirstOrDefault(t => t != i.Address + (ulong)i.Length) is var t && t != 0 && Project.NameAt(t) is { Length: > 0 } target) sb.Append("   -> ").Append(target);
			foreach (var x in Project.XrefsFrom(i.Address).Where(x => x.Kind is "read" or "write" or "ptr").Take(3))
			{
				if (Project.StringAt(x.To) is { } str) sb.Append("   ; ").Append(x.Kind).Append(" \"").Append(str.Text.Length > 48 ? str.Text[..48] + "..." : str.Text).Append('"');
				else if (Project.NameAt(x.To) is { Length: > 0 } dn) sb.Append("   ; ").Append(x.Kind).Append(' ').Append(dn);
			}
			sb.Append('\n');
		}
		return sb.ToString();
	}

	public async Task<string> DecompileTextAsync()
	{
		if (Project is null) return "";
		if (!CanDecompile) return "This build has no decompiler.";
		var f = Project.FunctionContaining(Cursor)?.Address ?? Cursor;
		var r = await Project.DecompileAsync(f, Fresh());
		return r.Status == ReStatus.Ok ? r.Value ?? "" : $"{r.Status}: {r.Value ?? r.Message}";
	}

	public string XrefText()
	{
		if (Project is null) return "";
		var f = Project.FunctionContaining(Cursor);
		var target = f?.Address ?? Cursor;
		var sb = new StringBuilder();
		sb.Append(CultureInfo.InvariantCulture, $"References to {target:x8}{(f is null ? "" : " " + f.Name)}:\n");
		foreach (var x in Project.XrefsTo(target).Take(500))
			sb.Append(CultureInfo.InvariantCulture, $"  {x.From:x8} {x.Kind} from {Project.FunctionContaining(x.From)?.Name ?? "?"}\n");
		sb.Append("Calls out:\n");
		if (f is not null)
		{
			var next = Project.Functions.Keys.FirstOrDefault(k => k > f.Address);
			foreach (var x in Project.Xrefs.Where(x => x.Kind == "call" && x.From >= f.Address && (next == 0 || x.From < next)).Take(500))
				sb.Append(CultureInfo.InvariantCulture, $"  {x.From:x8} -> {x.To:x8} {(Project.Functions.TryGetValue(x.To, out var t) ? t.Name : "")}\n");
		}
		return sb.ToString();
	}

	public string NoteAtCursor() => Project is not null && Project.Notes.TryGetValue(Cursor, out var n) ? n : "";

	public void SetNote(string text) => Project?.SetNote(Cursor, text);

	public void Rename(string name)
	{
		if (Project is null) return;
		var f = Project.FunctionContaining(Cursor);
		var target = f is not null && (Cursor == f.Address || f.End == 0 || Cursor < f.End) && Project.OwnerOf(Cursor) is var o && (o == f.Address || o == ulong.MaxValue && Cursor == f.Address) ? f.Address : Cursor;
		Project.Rename(target, name);
	}

	public string NameAtCursor() => Project?.NameAt(Cursor) ?? "";

	public string SetThumbAtCursor(bool thumb)
	{
		if (Project is null) return "Open a file first.";
		if (!Project.Interworking) return "This processor has no ARM/THUMB pair loaded.";
		var a = Project.FunctionContaining(Cursor) is { } f && f.Address <= Cursor ? f.Address : Cursor;
		Project.SetThumb(a, thumb);
		return $"{a:x8} decodes as {(thumb ? "THUMB" : "ARM")}; analyse again to follow it.";
	}

	public async Task<string> ReanalyzeAsync(IProgress<double>? progress)
	{
		if (Project is null) return "Open a file first.";
		try
		{
			var st = await Project.AnalyzeAsync(progress, Fresh());
			return $"{Project.Functions.Count} functions, {Project.Xrefs.Count} references{(st == ReStatus.Limit ? " (stopped at the instruction budget)" : "")}.";
		}
		catch (OperationCanceledException) { return "Analysis cancelled."; }
	}

	public string LimitsText() => Project is { } p ? $"{p.DecompileLimits.TimeoutMs / 1000} s, {p.DecompileLimits.MaxMemoryMb} MB, {p.DecompileLimits.MaxInstructions} instructions" : "";

	public string SetLimits(string seconds, string megabytes)
	{
		if (Project is null) return "Open a file first.";
		if (!int.TryParse(seconds, out var s) || !int.TryParse(megabytes, out var mb)) return "Type whole numbers: seconds and megabytes.";
		Project.SetDecompileLimits(s * 1000, mb, Project.DecompileLimits.MaxInstructions);
		return "Decompiler limits: " + LimitsText() + ".";
	}

	public string StringsText(string filter)
	{
		if (Project is null) return "";
		var sb = new StringBuilder();
		var rows = Project.Strings.Where(s => filter.Length == 0 || s.Text.Contains(filter, StringComparison.OrdinalIgnoreCase)).Take(3000).ToList();
		sb.Append(CultureInfo.InvariantCulture, $"{Project.Strings.Count} strings{(filter.Length > 0 ? $", {rows.Count} shown" : "")}\n");
		foreach (var s in rows)
		{
			var refs = Project.XrefsTo(s.Address).Count();
			var t = s.Text.Replace("\n", "\\n").Replace("\r", "\\r");
			sb.Append(CultureInfo.InvariantCulture, $"{s.Address:x8}  {s.Encoding,-5} {(refs > 0 ? $"[{refs} ref] " : "")}\"{(t.Length > 160 ? t[..160] + "..." : t)}\"\n");
		}
		return sb.ToString();
	}

	public string SymbolsText(string filter)
	{
		if (Project is null) return "";
		var img = Project.Image;
		bool M(string n) => filter.Length == 0 || n.Contains(filter, StringComparison.OrdinalIgnoreCase);
		var sb = new StringBuilder();
		sb.Append(CultureInfo.InvariantCulture, $"Imports ({img.Imports.Count}):\n");
		foreach (var i in img.Imports.Where(i => M(i.Name) || M(i.Library)).Take(3000))
			sb.Append(CultureInfo.InvariantCulture, $"  {(i.Slot != 0 ? i.Slot.ToString("x8") : "        ")}  {(i.Library.Length > 0 ? i.Library + "!" : "")}{i.Name}\n");
		sb.Append(CultureInfo.InvariantCulture, $"Exports ({img.Exports.Count}):\n");
		foreach (var e in img.Exports.Where(e => M(e.Name)).Take(3000))
			sb.Append(CultureInfo.InvariantCulture, $"  {e.Address:x8}  {e.Name}\n");
		sb.Append(CultureInfo.InvariantCulture, $"Symbols ({img.Symbols.Count}):\n");
		foreach (var s in img.Symbols.Where(s => M(s.Name)).Take(5000))
			sb.Append(CultureInfo.InvariantCulture, $"  {s.Address:x8}  {(s.Function ? "func" : "data")}  {s.Name}\n");
		if (Project.Names.Count > 0)
		{
			sb.Append(CultureInfo.InvariantCulture, $"Your names ({Project.Names.Count}):\n");
			foreach (var (a, n) in Project.Names.Where(n => M(n.Value))) sb.Append(CultureInfo.InvariantCulture, $"  {a:x8}  {n}\n");
		}
		return sb.ToString();
	}

	public string ClassesText(string filter)
	{
		if (Project is null) return "";
		var c = Project.Image.Classes;
		if (c.Count == 0) return "No DEX classes in this file (open a .dex or .apk).";
		var sb = new StringBuilder();
		var rows = c.Where(x => filter.Length == 0 || x.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)).Take(5000).ToList();
		sb.Append(CultureInfo.InvariantCulture, $"{c.Count} classes{(filter.Length > 0 ? $", {rows.Count} shown" : "")}\n");
		foreach (var x in rows)
			sb.Append(CultureInfo.InvariantCulture, $"{x.Name}{(x.Super.Length > 0 && x.Super != "java.lang.Object" ? " : " + x.Super : "")}  ({x.Methods} m, {x.Fields} f)  [{x.Container}]\n");
		return sb.ToString();
	}

	public IReadOnlyList<ReHit> LastHits { get; private set; } = [];

	public string Search(string query, bool bytes, bool matchCase)
	{
		if (Project is null) return "Open a file first.";
		if (bytes)
		{
			if (!ReProject.TryParsePattern(query, out var pat, out var wild)) return "Type hex bytes, ?? for any byte, for example 00 48 ?? 47.";
			LastHits = Project.SearchBytes(pat, wild);
		}
		else LastHits = Project.SearchText(query, matchCase);
		var sb = new StringBuilder();
		sb.Append(CultureInfo.InvariantCulture, $"{LastHits.Count} match(es){(LastHits.Count >= ReProject.MaxHits ? " (first " + ReProject.MaxHits + ")" : "")}\n");
		foreach (var h in LastHits.Take(ReProject.MaxHits))
		{
			var where = Project.FunctionContaining(h.Address) is { } f && Project.OwnerOf(h.Address) == f.Address ? "in " + f.Name : Project.StringAt(h.Address)?.Text ?? "";
			sb.Append(CultureInfo.InvariantCulture, $"{h.Address:x8}  {h.Kind,-7} {where}\n");
		}
		return sb.ToString();
	}

	public async Task<string> ExportListingAsync(string destination, IProgress<double>? progress)
	{
		if (Project is null) return "Open a file first.";
		var ct = Fresh();
		var tmp = destination + ".tmp";
		try
		{
			int lines;
			await using (var w = new StreamWriter(tmp, false, new UTF8Encoding(false)))
				lines = await Project.ExportListingAsync(w, progress, ct);
			File.Move(tmp, destination, true);
			return $"Wrote {Path.GetFileName(destination)}: {lines} instruction lines, {Project.Functions.Count} functions.";
		}
		catch (OperationCanceledException) { TryDelete(tmp); return "Listing export cancelled."; }
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			TryDelete(tmp);
			return "Could not write the listing: " + e.Message;
		}
	}

	static void TryDelete(string path)
	{
		try { File.Delete(path); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
	}

	public string Patch(string hex)
	{
		if (Project is null) return "Open a file first.";
		var bytes = ReProject.ParseHex(hex);
		if (bytes is null) return "Type the new bytes in hex, for example 00 00 A0 E3.";
		return Project.WriteBytes(Cursor, bytes) ?? $"Changed {bytes.Length} byte(s) at {Cursor:x8}; {Project.Edits.Count} edit(s) waiting for a patch file.";
	}

	public async Task<string> ExportPatchAsync(string destination, bool bps)
	{
		if (Project is null || Project.Edits.Count == 0) return "There are no edits to export.";
		try
		{
			var data = bps ? Project.MakeBps() : Project.MakeIps();
			await File.WriteAllBytesAsync(destination, data);
			return $"Wrote {Path.GetFileName(destination)} ({data.Length} bytes). The original file was not changed.";
		}
		catch (Exception e) when (e is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException)
		{
			return "Could not write the patch: " + e.Message;
		}
	}

	public GhidraInstall? DetectGhidra() => GhidraBridge.Detect(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

	public GhidraInstallPlan GhidraPlan() => GhidraBridge.PlanWithJava(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier);

	public JavaRuntime? DetectJava() => GhidraBridge.DetectJava(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

	public async Task<string> InstallGhidraAsync(GhidraInstallPlan plan, bool userConfirmed, IProgress<double>? progress)
	{
		if (!userConfirmed) return "Not installed.";
		var ct = Fresh();
		using var http = new HttpClient { Timeout = TimeSpan.FromHours(2) };
		try
		{
			var folder = await GhidraBridge.InstallAsync(plan, true, async (u, c) => await http.GetStreamAsync(u, c), progress, ct);
			return "Ghidra installed in " + folder + "." + (plan.JavaMissing is { Length: > 0 } m ? " " + m : "");
		}
		catch (Exception e) when (e is HttpRequestException or IOException or InvalidDataException or InvalidOperationException or OperationCanceledException)
		{
			return "Ghidra was not installed: " + e.Message;
		}
	}

	public void Dispose()
	{
		_cts?.Cancel();
		_cts?.Dispose();
		Project?.Dispose();
		_re?.Dispose();
	}
}
