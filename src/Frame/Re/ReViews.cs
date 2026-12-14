using System.Globalization;
using System.Text;
using Isleep2late.Plugins;

namespace Isleep2late.Files.Services.Re;

public sealed record ReString(ulong Address, string Text, string Encoding);

public sealed record ReHit(ulong Address, string Kind);

public sealed partial class ReProject
{
	public const int MinString = 4;
	public const int MaxHits = 1000;

	static bool Printable(byte b) => b is >= 0x20 and < 0x7F or 0x09 or 0x0A or 0x0D;

	readonly Dictionary<ulong, ReString> _stringAt = [];

	public ReString? StringAt(ulong address) => _stringAt.TryGetValue(address, out var s) ? s : null;

	void FindStrings()
	{
		Strings.Clear();
		_stringAt.Clear();
		foreach (var seg in Image.Segments.Where(s => s.DataSize > 0 && s.DataOffset >= 0))
		{
			var len = (int)Math.Min(seg.DataSize, Image.Data.Length - seg.DataOffset);
			if (len <= 0) continue;
			var d = Image.Data.AsSpan((int)seg.DataOffset, len);
			var i = 0;
			while (i < d.Length && Strings.Count < MaxStrings)
			{
				var j = i;
				while (j < d.Length && Printable(d[j])) j++;
				if (j - i >= MinString)
				{
					Strings.Add(new ReString(seg.Address + (ulong)i, Encoding.ASCII.GetString(d[i..Math.Min(j, i + 512)]), "ascii"));
					i = j + 1;
					continue;
				}
				var k = i;
				while (k + 1 < d.Length && Printable(d[k]) && d[k + 1] == 0) k += 2;
				if ((k - i) / 2 >= MinString)
				{
					Strings.Add(new ReString(seg.Address + (ulong)i, Encoding.Unicode.GetString(d[i..Math.Min(k, i + 1024)]), "utf16"));
					i = k + 2;
					continue;
				}
				i = Math.Max(i + 1, j);
			}
		}
		foreach (var s in Strings) _stringAt.TryAdd(s.Address, s);
	}

	public static bool TryParsePattern(string text, out byte[] bytes, out bool[] wild)
	{
		var tokens = text.Replace(",", " ").Split(' ', StringSplitOptions.RemoveEmptyEntries).SelectMany(t => t.Length > 2 && !t.Contains('?') ? Enumerable.Range(0, t.Length / 2).Select(i => t.Substring(i * 2, 2)) : [t]).ToList();
		bytes = new byte[tokens.Count];
		wild = new bool[tokens.Count];
		for (var i = 0; i < tokens.Count; i++)
		{
			var t = tokens[i].StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? tokens[i][2..] : tokens[i];
			if (t is "?" or "??") { wild[i] = true; continue; }
			if (!byte.TryParse(t, NumberStyles.HexNumber, null, out bytes[i])) return false;
		}
		return tokens.Count > 0;
	}

	public IReadOnlyList<ReHit> SearchBytes(byte[] pattern, bool[] wild, string kind = "bytes")
	{
		var hits = new List<ReHit>();
		if (pattern.Length == 0) return hits;
		var anyWild = wild.Any(w => w);
		foreach (var seg in Image.Segments.Where(s => s.DataSize > 0 && s.DataOffset >= 0))
		{
			var len = (int)Math.Min(seg.DataSize, Image.Data.Length - seg.DataOffset);
			if (len < pattern.Length) continue;
			var d = Image.Data.AsSpan((int)seg.DataOffset, len);
			if (!anyWild)
			{
				var at = 0;
				while (hits.Count < MaxHits)
				{
					var f = d[at..].IndexOf(pattern);
					if (f < 0) break;
					hits.Add(new ReHit(seg.Address + (ulong)(at + f), kind));
					at += f + 1;
				}
				continue;
			}
			for (var i = 0; i + pattern.Length <= d.Length && hits.Count < MaxHits; i++)
			{
				var ok = true;
				for (var k = 0; k < pattern.Length && ok; k++) ok = wild[k] || d[i + k] == pattern[k];
				if (ok) hits.Add(new ReHit(seg.Address + (ulong)i, kind));
			}
		}
		return hits;
	}

	public IReadOnlyList<ReHit> SearchText(string text, bool matchCase)
	{
		var hits = new List<ReHit>();
		if (text.Length == 0) return hits;
		if (matchCase)
		{
			var a = Encoding.UTF8.GetBytes(text);
			hits.AddRange(SearchBytes(a, new bool[a.Length], "utf8"));
			var u = Encoding.Unicode.GetBytes(text);
			hits.AddRange(SearchBytes(u, new bool[u.Length], "utf16"));
		}
		else
		{
			foreach (var s in Strings)
				if (s.Text.Contains(text, StringComparison.OrdinalIgnoreCase) && hits.Count < MaxHits) hits.Add(new ReHit(s.Address, s.Encoding));
			foreach (var (a, n) in Names)
				if (n.Contains(text, StringComparison.OrdinalIgnoreCase) && hits.Count < MaxHits) hits.Add(new ReHit(a, "name"));
			foreach (var (a, n) in Notes)
				if (n.Contains(text, StringComparison.OrdinalIgnoreCase) && hits.Count < MaxHits) hits.Add(new ReHit(a, "comment"));
		}
		return hits.DistinctBy(h => (h.Address, h.Kind)).Take(MaxHits).ToList();
	}

	string Label(ulong address)
	{
		var n = NameAt(address);
		return n.Length > 0 ? n : (StringAt(address) is { } s ? "s_" + s.Address.ToString("x") : "");
	}

	public async Task<int> ExportListingAsync(TextWriter w, IProgress<double>? progress, CancellationToken ct)
	{
		var inv = CultureInfo.InvariantCulture;
		await w.WriteLineAsync($"; {ReBranding.FeatureName} ({ReBranding.PoweredBy}) annotated listing");
		await w.WriteLineAsync($"; file {Path.GetFileName(FilePath)} sha1 {Sha1}");
		await w.WriteLineAsync($"; {Image.Description}");
		await w.WriteLineAsync($"; processor {Language?.Id ?? "none"}{(ThumbLanguage is { } t ? " + " + t.Id : "")}");
		await w.WriteLineAsync(string.Create(inv, $"; {Functions.Count} functions, {Xrefs.Count} references, {Strings.Count} strings, {Notes.Count} comments, {Names.Count} names"));
		foreach (var seg in Image.Segments)
			await w.WriteLineAsync(string.Create(inv, $"; segment {seg.Name} {seg.Address:x8}-{seg.Address + seg.Size:x8} {(seg.Exec ? "x" : "-")}{(seg.Write ? "w" : "-")}"));
		if (Image.Imports.Count > 0)
		{
			await w.WriteLineAsync("\n; imports");
			foreach (var i in Image.Imports) await w.WriteLineAsync(string.Create(inv, $";   {(i.Slot != 0 ? i.Slot.ToString("x8") : "        ")}  {(i.Library.Length > 0 ? i.Library + "!" : "")}{i.Name}"));
		}
		if (Image.Exports.Count > 0)
		{
			await w.WriteLineAsync("\n; exports");
			foreach (var e in Image.Exports) await w.WriteLineAsync(string.Create(inv, $";   {e.Address:x8}  {e.Name}"));
		}
		if (Image.Classes.Count > 0)
		{
			await w.WriteLineAsync("\n; classes");
			foreach (var c in Image.Classes) await w.WriteLineAsync($";   {c.Name} extends {c.Super} ({c.Methods} methods, {c.Fields} fields) [{c.Container}]");
		}
		var done = 0;
		var lines = 0;
		var buf = new byte[16];
		foreach (var f in Functions.Values.ToList())
		{
			ct.ThrowIfCancellationRequested();
			await w.WriteLineAsync();
			await w.WriteLineAsync(string.Create(inv, $"; ==== {f.Name} @ {f.Address:x8}{(f.Thumb ? " (THUMB)" : "")} {f.Instructions} instructions, found by {f.Source}"));
			foreach (var x in XrefsTo(f.Address).Take(64))
				await w.WriteLineAsync(string.Create(inv, $";   {x.Kind} from {x.From:x8} {FunctionContaining(x.From)?.Name}"));
			var pc = f.Address;
			var end = f.End > f.Address ? f.End : f.Address + 1;
			while (pc < end)
			{
				var steps = await DecodeStepsAsync(pc, 64, f.Thumb, ct);
				if (steps is not { Count: > 0 }) break;
				var moved = false;
				foreach (var s in steps)
				{
					var i = s.Instruction;
					if (i.Address != pc || pc >= end) break;
					if (OwnerOf(pc) != f.Address && pc != f.Address) { pc += (ulong)i.Length; moved = true; continue; }
					if (pc != f.Address && Label(pc) is { Length: > 0 } lb) await w.WriteLineAsync(lb + ":");
					var n = Image.Read(pc, buf.AsSpan(0, Math.Min(i.Length, 16)));
					var sb = new StringBuilder();
					sb.Append(string.Create(inv, $"{pc:x8}  {Convert.ToHexString(buf, 0, n).ToLowerInvariant(),-16}  {i.Mnemonic} {i.Operands}").TrimEnd());
					var refs = new List<string>();
					foreach (var t2 in s.Targets) if (Label(t2) is { Length: > 0 } tl) refs.Add("-> " + tl);
					foreach (var (a, k, _) in s.Data)
					{
						if (StringAt(a) is { } str) refs.Add($"{k} \"{Short(str.Text)}\"");
						else if (Label(a) is { Length: > 0 } dl) refs.Add($"{k} {dl}");
					}
					if (Notes.TryGetValue(pc, out var note)) refs.Add(note);
					if (refs.Count > 0) sb.Append("   ; ").Append(string.Join("; ", refs));
					await w.WriteLineAsync(sb.ToString());
					lines++;
					pc += (ulong)i.Length;
					moved = true;
				}
				if (!moved) break;
			}
			progress?.Report(++done / (double)Math.Max(1, Functions.Count));
		}
		if (Strings.Count > 0)
		{
			await w.WriteLineAsync("\n; strings");
			foreach (var s in Strings)
			{
				var refs = XrefsTo(s.Address).Take(8).Select(x => x.From.ToString("x8", inv));
				await w.WriteLineAsync(string.Create(inv, $"{s.Address:x8}  {s.Encoding,-5} \"{Short(s.Text)}\"{(refs.Any() ? "   ; from " + string.Join(" ", refs) : "")}"));
			}
		}
		var loose = Notes.Where(n => OwnerOf(n.Key) == ulong.MaxValue).ToList();
		if (loose.Count > 0)
		{
			await w.WriteLineAsync("\n; comments outside functions");
			foreach (var (a, n) in loose) await w.WriteLineAsync(string.Create(inv, $"{a:x8}  ; {n}"));
		}
		return lines;
	}

	static string Short(string s)
	{
		var t = s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t");
		return t.Length > 120 ? t[..120] + "..." : t;
	}
}
