using System.Formats.Tar;
using System.IO.Compression;
using System.Text;

namespace Isleep2late.Files.Services.Documents.DevKit;

public sealed record ArMember(string Name, byte[] Data);

public static class ArArchive
{
	public static List<ArMember> Read(byte[] b)
	{
		if (b.Length < 8 || Encoding.ASCII.GetString(b, 0, 8) != "!<arch>\n")
			throw new InvalidDataException("Not an ar archive (.deb).");
		var list = new List<ArMember>();
		var at = 8;
		while (at + 60 <= b.Length)
		{
			var name = Encoding.ASCII.GetString(b, at, 16).Trim().TrimEnd('/');
			var size = long.Parse(Encoding.ASCII.GetString(b, at + 48, 10).Trim(), System.Globalization.CultureInfo.InvariantCulture);
			at += 60;
			if (at + size > b.Length)
				throw new InvalidDataException("ar member runs past the end.");
			list.Add(new ArMember(name, b.AsSpan(at, (int)size).ToArray()));
			at += (int)size + (int)(size & 1);
		}
		return list;
	}

	public static byte[] Write(IEnumerable<ArMember> members)
	{
		using var o = new MemoryStream();
		o.Write("!<arch>\n"u8);
		var stamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		foreach (var m in members)
		{
			var head = $"{m.Name,-16}{stamp,-12}{0,-6}{0,-6}{"100644",-8}{m.Data.Length,-10}`\n";
			o.Write(Encoding.ASCII.GetBytes(head));
			o.Write(m.Data);
			if ((m.Data.Length & 1) != 0)
				o.WriteByte((byte)'\n');
		}
		return o.ToArray();
	}
}

public sealed class DebPackage
{
	public List<ArMember> Members { get; }

	public string ControlName { get; }

	public string RepackedControlName { get; private set; } = "control.tar.gz";

	public Dictionary<string, byte[]> ControlFiles { get; } = new(StringComparer.Ordinal);

	DebPackage(List<ArMember> members)
	{
		Members = members;
		var control = members.FirstOrDefault(m => m.Name.StartsWith("control.tar", StringComparison.Ordinal)) ?? throw new InvalidDataException("No control.tar member in this .deb.");
		ControlName = control.Name;
		using var tar = new TarReader(Decompress(control.Name, control.Data));
		while (tar.GetNextEntry() is { } e)
		{
			if (e.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile) || e.DataStream is null)
				continue;
			using var ms = new MemoryStream();
			e.DataStream.CopyTo(ms);
			ControlFiles[e.Name.TrimStart('.', '/')] = ms.ToArray();
		}
	}

	public static DebPackage Open(byte[] deb) => new(ArArchive.Read(deb));

	public string Control
	{
		get => ControlFiles.TryGetValue("control", out var c) ? Encoding.UTF8.GetString(c) : "";
		set => ControlFiles["control"] = Encoding.UTF8.GetBytes(value.EndsWith('\n') ? value : value + "\n");
	}

	public static IReadOnlyList<(string Field, string Value)> Fields(string control)
	{
		var list = new List<(string, string)>();
		foreach (var line in control.Split('\n'))
		{
			if (line.Length == 0)
				continue;
			if (char.IsWhiteSpace(line[0]) && list.Count > 0)
			{
				var (f, v) = list[^1];
				list[^1] = (f, v + "\n" + line.Trim());
				continue;
			}
			var colon = line.IndexOf(':');
			if (colon > 0)
				list.Add((line[..colon], line[(colon + 1)..].Trim()));
		}
		return list;
	}

	public static string Validate(string control)
	{
		var f = Fields(control).Select(x => x.Field).ToHashSet(StringComparer.OrdinalIgnoreCase);
		var missing = new[] { "Package", "Version", "Architecture", "Maintainer", "Description" }.Where(x => !f.Contains(x)).ToList();
		return missing.Count == 0 ? "" : $"control is missing: {string.Join(", ", missing)}.";
	}

	public byte[] Repack()
	{
		using var tarBytes = new MemoryStream();
		using (var w = new TarWriter(tarBytes, TarEntryFormat.Gnu, leaveOpen: true))
		{
			foreach (var (name, data) in ControlFiles.OrderBy(k => k.Key == "control" ? 0 : 1))
			{
				var mode = name is "preinst" or "postinst" or "prerm" or "postrm" or "config"
					? UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute
					: UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
				w.WriteEntry(new GnuTarEntry(TarEntryType.RegularFile, "./" + name) { Mode = mode, DataStream = new MemoryStream(data) });
			}
		}
		var packed = new MemoryStream();
		if (ControlName.EndsWith(".zst", StringComparison.Ordinal))
		{
			RepackedControlName = "control.tar.zst";
			using var z = new ZstdSharp.CompressionStream(packed, 19, leaveOpen: true);
			z.Write(tarBytes.ToArray());
		}
		else if (ControlName == "control.tar")
		{
			RepackedControlName = "control.tar";
			packed.Write(tarBytes.ToArray());
		}
		else
		{
			RepackedControlName = "control.tar.gz";
			using var z = new GZipStream(packed, CompressionLevel.Optimal, true);
			z.Write(tarBytes.ToArray());
		}
		var members = new List<ArMember>();
		foreach (var m in Members)
			members.Add(m.Name == ControlName ? new ArMember(RepackedControlName, packed.ToArray()) : m);
		return ArArchive.Write(members);
	}

	public static Stream Decompress(string name, byte[] data)
	{
		var raw = new MemoryStream(data);
		if (name.EndsWith(".gz", StringComparison.Ordinal))
			return Buffer(new GZipStream(raw, CompressionMode.Decompress));
		if (name.EndsWith(".xz", StringComparison.Ordinal))
			return Buffer(new SharpCompress.Compressors.Xz.XZStream(raw));
		if (name.EndsWith(".zst", StringComparison.Ordinal))
			return Buffer(new ZstdSharp.DecompressionStream(raw));
		return raw;
	}

	static MemoryStream Buffer(Stream s)
	{
		var m = new MemoryStream();
		using (s)
			s.CopyTo(m);
		m.Position = 0;
		return m;
	}

	public IReadOnlyList<string> DataListing(int max = 2000)
	{
		var data = Members.FirstOrDefault(m => m.Name.StartsWith("data.tar", StringComparison.Ordinal));
		if (data is null)
			return [];
		var list = new List<string>();
		using var tar = new TarReader(Decompress(data.Name, data.Data));
		while (tar.GetNextEntry() is { } e && list.Count < max)
			list.Add($"{e.Name}  {e.Length:N0}");
		return list;
	}
}
