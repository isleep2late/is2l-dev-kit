using System.Buffers.Binary;
using System.Text;

namespace Isleep2late.Files.Services.Documents.DevKit;

public sealed record BinarySection(string Name, long FileOffset, long FileSize, ulong Address, ulong MemorySize, string Flags);

public sealed record BinaryResource(string Path, long FileOffset, long Size);

public sealed record BinaryLayoutInfo(string Kind, string Machine, ulong Entry, IReadOnlyList<BinarySection> Sections, IReadOnlyList<BinaryResource> Resources)
{
	public string Text()
	{
		var sb = new StringBuilder();
		sb.AppendLine($"{Kind}  machine {Machine}  entry 0x{Entry:X}");
		sb.AppendLine("Sections:");
		foreach (var s in Sections)
			sb.AppendLine($"  {s.Name,-20} file 0x{s.FileOffset:X8} +0x{s.FileSize:X}  addr 0x{s.Address:X}  mem 0x{s.MemorySize:X}  {s.Flags}");
		if (Resources.Count > 0)
		{
			sb.AppendLine("Resources:");
			foreach (var r in Resources)
				sb.AppendLine($"  {r.Path,-40} file 0x{r.FileOffset:X8} +0x{r.Size:X}");
		}
		return sb.ToString();
	}
}

public static class BinaryLayout
{
	public static BinaryLayoutInfo? Read(byte[] b)
	{
		if (b.Length > 0x40 && b[0] == 'M' && b[1] == 'Z')
			return Pe(b);
		if (b.Length > 0x34 && b[0] == 0x7F && b[1] == 'E' && b[2] == 'L' && b[3] == 'F')
			return Elf(b);
		return null;
	}

	static BinaryLayoutInfo Pe(byte[] b)
	{
		var pe = BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(0x3C));
		if (pe <= 0 || pe + 24 > b.Length || BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(pe)) != 0x4550)
			return new BinaryLayoutInfo("MZ (DOS, no PE header)", "x86", 0, [], []);
		var machine = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(pe + 4));
		int nsec = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(pe + 6));
		int optSize = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(pe + 20));
		var opt = pe + 24;
		var magic = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(opt));
		var plus = magic == 0x20B;
		var entry = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(opt + 16));
		var imageBase = plus ? BinaryPrimitives.ReadUInt64LittleEndian(b.AsSpan(opt + 24)) : BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(opt + 28));
		var dirs = opt + (plus ? 112 : 96);
		var resRva = dirs + 2 * 8 + 8 <= b.Length ? BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(dirs + 2 * 8)) : 0u;
		var sections = new List<BinarySection>();
		var secAt = opt + optSize;
		for (var i = 0; i < nsec && secAt + 40 <= b.Length; i++, secAt += 40)
		{
			var name = Encoding.ASCII.GetString(b, secAt, 8).TrimEnd('\0');
			var vsize = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(secAt + 8));
			var va = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(secAt + 12));
			var rsize = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(secAt + 16));
			var raw = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(secAt + 20));
			var ch = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(secAt + 36));
			var flags = $"{((ch & 0x40000000) != 0 ? "R" : "-")}{((ch & 0x80000000) != 0 ? "W" : "-")}{((ch & 0x20000000) != 0 ? "X" : "-")}";
			sections.Add(new BinarySection(name, raw, rsize, imageBase + va, vsize, flags));
		}
		long RvaToFile(uint rva)
		{
			foreach (var s in sections)
			{
				var va = (uint)(s.Address - imageBase);
				if (rva >= va && rva < va + Math.Max((uint)s.MemorySize, (uint)s.FileSize))
					return s.FileOffset + (rva - va);
			}
			return -1;
		}
		var resources = new List<BinaryResource>();
		var root = resRva == 0 ? -1 : RvaToFile(resRva);
		if (root > 0)
			Walk(b, root, root, "", 0, resources, RvaToFile);
		var machineName = machine switch { 0x14C => "x86", 0x8664 => "x86-64", 0xAA64 => "ARM64", 0x1C0 or 0x1C4 => "ARM", _ => $"0x{machine:X4}" };
		return new BinaryLayoutInfo(plus ? "PE32+" : "PE32", machineName, imageBase + entry, sections, resources);
	}

	static readonly string[] ResTypes = ["", "CURSOR", "BITMAP", "ICON", "MENU", "DIALOG", "STRING", "FONTDIR", "FONT", "ACCELERATOR", "RCDATA", "MESSAGETABLE", "GROUP_CURSOR", "", "GROUP_ICON", "", "VERSION", "DLGINCLUDE", "", "PLUGPLAY", "VXD", "ANICURSOR", "ANIICON", "HTML", "MANIFEST"];

	static void Walk(byte[] b, long root, long dir, string path, int depth, List<BinaryResource> list, Func<uint, long> rvaToFile)
	{
		if (depth > 3 || dir + 16 > b.Length || list.Count > 5000)
			return;
		int named = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan((int)dir + 12));
		int ids = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan((int)dir + 14));
		for (var i = 0; i < named + ids; i++)
		{
			var e = (int)dir + 16 + i * 8;
			if (e + 8 > b.Length)
				return;
			var nameField = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(e));
			var off = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(e + 4));
			string label;
			if ((nameField & 0x80000000) != 0)
			{
				var at = (int)(root + (nameField & 0x7FFFFFFF));
				int len = at + 2 <= b.Length ? BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(at)) : 0;
				label = at + 2 + len * 2 <= b.Length ? Encoding.Unicode.GetString(b, at + 2, len * 2) : "?";
			}
			else
				label = depth == 0 && nameField < ResTypes.Length && ResTypes[nameField] != "" ? ResTypes[nameField] : nameField.ToString(System.Globalization.CultureInfo.InvariantCulture);
			var p = path.Length == 0 ? label : path + "/" + label;
			if ((off & 0x80000000) != 0)
				Walk(b, root, root + (off & 0x7FFFFFFF), p, depth + 1, list, rvaToFile);
			else
			{
				var de = (int)(root + off);
				if (de + 8 > b.Length)
					continue;
				var rva = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(de));
				var size = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(de + 4));
				list.Add(new BinaryResource(p, rvaToFile(rva), size));
			}
		}
	}

	static BinaryLayoutInfo Elf(byte[] b)
	{
		var is64 = b[4] == 2;
		var le = b[5] == 1;
		ushort U16(long at) => le ? BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan((int)at)) : BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan((int)at));
		uint U32(long at) => le ? BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan((int)at)) : BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan((int)at));
		ulong U64(long at) => le ? BinaryPrimitives.ReadUInt64LittleEndian(b.AsSpan((int)at)) : BinaryPrimitives.ReadUInt64BigEndian(b.AsSpan((int)at));
		ulong Word(long at) => is64 ? U64(at) : U32(at);
		var machine = U16(18);
		var entry = Word(24);
		var shoff = (long)Word(is64 ? 40 : 32);
		int shentsize = U16(is64 ? 58 : 46);
		int shnum = U16(is64 ? 60 : 48);
		int shstrndx = U16(is64 ? 62 : 50);
		var raw = new List<(uint Name, uint Type, ulong Flags, ulong Addr, long Off, long Size)>();
		for (var i = 0; i < shnum && shoff + (i + 1L) * shentsize <= b.Length; i++)
		{
			var s = shoff + i * shentsize;
			raw.Add(is64
				? (U32(s), U32(s + 4), U64(s + 8), U64(s + 16), (long)U64(s + 24), (long)U64(s + 32))
				: (U32(s), U32(s + 4), U32(s + 8), U32(s + 12), U32(s + 16), U32(s + 20)));
		}
		string Name(uint at)
		{
			if (shstrndx >= raw.Count)
				return "";
			var p = raw[shstrndx].Off + at;
			var end = p;
			while (end < b.Length && b[end] != 0)
				end++;
			return p < b.Length ? Encoding.ASCII.GetString(b, (int)p, (int)(end - p)) : "";
		}
		var sections = raw.Select(r => new BinarySection(Name(r.Name), r.Off, r.Type == 8 ? 0 : r.Size, r.Addr, (ulong)r.Size,
			$"{((r.Flags & 2) != 0 ? "A" : "-")}{((r.Flags & 1) != 0 ? "W" : "-")}{((r.Flags & 4) != 0 ? "X" : "-")} type {r.Type}")).ToList();
		var machineName = machine switch { 3 => "x86", 0x3E => "x86-64", 0x28 => "ARM", 0xB7 => "AArch64", 0xF3 => "RISC-V", 8 => "MIPS", 20 => "PowerPC", _ => $"0x{machine:X}" };
		return new BinaryLayoutInfo(is64 ? "ELF64" : "ELF32", machineName, entry, sections, []);
	}
}
