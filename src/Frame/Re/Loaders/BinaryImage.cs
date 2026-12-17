using System.Buffers.Binary;
using System.Text;
using Isleep2late.Plugins;

namespace Isleep2late.Files.Services.Re.Loaders;

public sealed record ReSegment(string Name, ulong Address, ulong Size, long DataOffset, long DataSize, bool Exec, bool Write);

public sealed record ReSymbol(ulong Address, string Name, bool Function);

public sealed record ReClass(string Container, string Name, string Super, int Methods, int Fields);

public sealed record ReImport(string Library, string Name, ulong Slot);

public sealed class BinaryImage : IReBytes
{
	public required string Format { get; init; }
	public required string Description { get; init; }
	public string? LanguageId { get; init; }
	public string? CompilerSpecHint { get; init; }
	public ulong Entry { get; init; }
	public required byte[] Data { get; init; }
	public bool DataIsFile { get; init; } = true;
	public List<ReSegment> Segments { get; } = [];
	public List<ReSymbol> Symbols { get; } = [];
	public List<string> Warnings { get; } = [];
	public List<ReImport> Imports { get; } = [];
	public List<ReSymbol> Exports { get; } = [];
	public List<ReClass> Classes { get; } = [];
	public bool BigEndian { get; init; }

	readonly Dictionary<ulong, string> _names = [];

	public void IndexSymbols()
	{
		_names.Clear();
		foreach (var s in Symbols) _names.TryAdd(s.Address, s.Name);
	}

	public ReSegment? SegmentAt(ulong address)
	{
		foreach (var s in Segments)
			if (address >= s.Address && address - s.Address < s.Size) return s;
		return null;
	}

	public long DataOffsetOf(ulong address)
	{
		var s = SegmentAt(address);
		if (s is null) return -1;
		var rel = (long)(address - s.Address);
		return rel < s.DataSize ? s.DataOffset + rel : -1;
	}

	public long FileOffsetOf(ulong address) => DataIsFile ? DataOffsetOf(address) : -1;

	public int Read(ulong address, Span<byte> destination)
	{
		var done = 0;
		while (done < destination.Length)
		{
			var a = address + (ulong)done;
			var s = SegmentAt(a);
			if (s is null) break;
			var rel = (long)(a - s.Address);
			var room = (long)Math.Min((ulong)(destination.Length - done), s.Size - (ulong)rel);
			for (long i = 0; i < room; i++)
			{
				var off = rel + i;
				destination[done + (int)i] = off < s.DataSize && s.DataOffset + off < Data.Length ? Data[s.DataOffset + off] : (byte)0;
			}
			done += (int)room;
		}
		return done;
	}

	public string? SymbolAt(ulong address) => _names.TryGetValue(address, out var n) ? n : null;

	internal static string CString(ReadOnlySpan<byte> d, long off, int max = 512)
	{
		if (off < 0 || off >= d.Length) return "";
		var end = (int)off;
		var lim = (int)Math.Min(d.Length, off + max);
		while (end < lim && d[end] != 0) end++;
		return Encoding.UTF8.GetString(d[(int)off..end]);
	}
}

public interface IBinaryLoader
{
	string Id { get; }
	string Name { get; }
	bool Matches(ReadOnlySpan<byte> data, string fileName);
	BinaryImage Load(byte[] data, string fileName);
}

public static class BinaryLoaders
{
	public static IReadOnlyList<IBinaryLoader> All { get; } = [new ElfLoader(), new PeLoader(), new MachOLoader(), new DexLoader(), new ApkLoader()];

	public static IBinaryLoader? Find(ReadOnlySpan<byte> data, string fileName)
	{
		foreach (var l in All)
			if (l.Matches(data, fileName)) return l;
		return null;
	}

	public static BinaryImage Load(byte[] data, string fileName)
	{
		var l = Find(data, fileName);
		BinaryImage img;
		if (l is null)
		{
			img = new BinaryImage { Format = "raw", Description = "Raw bytes (no known header); pick a processor", Data = data };
			img.Segments.Add(new ReSegment("raw", 0, (ulong)data.Length, 0, data.Length, true, true));
		}
		else
		{
			try { img = l.Load(data, fileName); }
			catch (Exception e) when (e is IndexOutOfRangeException or ArgumentOutOfRangeException or ArgumentException or InvalidDataException or OverflowException)
			{
				img = new BinaryImage { Format = "raw", Description = $"{l.Name} header is damaged ({e.Message}); shown as raw bytes", Data = data };
				img.Segments.Add(new ReSegment("raw", 0, (ulong)data.Length, 0, data.Length, true, true));
			}
		}
		img.IndexSymbols();
		return img;
	}

	internal static uint U32(ReadOnlySpan<byte> d, long o, bool be = false) => be ? BinaryPrimitives.ReadUInt32BigEndian(d[(int)o..]) : BinaryPrimitives.ReadUInt32LittleEndian(d[(int)o..]);
	internal static ushort U16(ReadOnlySpan<byte> d, long o, bool be = false) => be ? BinaryPrimitives.ReadUInt16BigEndian(d[(int)o..]) : BinaryPrimitives.ReadUInt16LittleEndian(d[(int)o..]);
	internal static ulong U64(ReadOnlySpan<byte> d, long o, bool be = false) => be ? BinaryPrimitives.ReadUInt64BigEndian(d[(int)o..]) : BinaryPrimitives.ReadUInt64LittleEndian(d[(int)o..]);
}

public sealed class ElfLoader : IBinaryLoader
{
	public string Id => "elf";
	public string Name => "ELF";

	public bool Matches(ReadOnlySpan<byte> d, string fileName) => d.Length >= 52 && d[0] == 0x7F && d[1] == (byte)'E' && d[2] == (byte)'L' && d[3] == (byte)'F';

	public BinaryImage Load(byte[] data, string fileName)
	{
		ReadOnlySpan<byte> d = data;
		var is64 = d[4] == 2;
		var be = d[5] == 2;
		var machine = BinaryLoaders.U16(d, 18, be);
		ulong entry = is64 ? BinaryLoaders.U64(d, 24, be) : BinaryLoaders.U32(d, 24, be);
		long phoff = is64 ? (long)BinaryLoaders.U64(d, 32, be) : BinaryLoaders.U32(d, 28, be);
		long shoff = is64 ? (long)BinaryLoaders.U64(d, 40, be) : BinaryLoaders.U32(d, 32, be);
		int phentsize = BinaryLoaders.U16(d, is64 ? 54 : 42, be), phnum = BinaryLoaders.U16(d, is64 ? 56 : 44, be);
		int shentsize = BinaryLoaders.U16(d, is64 ? 58 : 46, be), shnum = BinaryLoaders.U16(d, is64 ? 60 : 48, be);
		var (lang, cspec, arch) = (machine, is64, be) switch
		{
			(62, true, false) => ("x86:LE:64:default", "x86-64-gcc.cspec", "x86-64"),
			(183, true, false) => ("AARCH64:LE:64:v8A", "AARCH64.cspec", "AArch64"),
			(40, false, false) => ((entry & 1) != 0 ? "ARM:LE:32:v8T" : "ARM:LE:32:v8", "ARM.cspec", "ARM"),
			(8, false, false) => ("MIPS:LE:32:default", "mips32le.cspec", "MIPS32 LE"),
			(3, false, false) => ("x86:LE:32:default", "x86gcc.cspec", "x86 32-bit"),
			(8, false, true) => ("MIPS:BE:32:default", "mips32be.cspec", "MIPS32 BE"),
			(20, false, true) => ("PowerPC:BE:32:default", "ppc_32.cspec", "PowerPC 32 BE"),
			(4, false, true) => ("68000:BE:32:default", "68000.cspec", "Motorola 68k"),
			(243, true, false) => ("RISCV:LE:64:default", "riscv64-fp.cspec", "RISC-V 64"),
			(243, false, false) => ("RISCV:LE:32:default", "riscv32-fp.cspec", "RISC-V 32"),
			_ => ((string?)null, (string?)null, $"machine {machine}")
		};
		var img = new BinaryImage { Format = Id, Description = $"ELF{(is64 ? 64 : 32)} {(be ? "big" : "little")}-endian, {arch}", LanguageId = lang, CompilerSpecHint = cspec, Entry = entry & ~1UL, Data = data, BigEndian = be };
		for (var i = 0; i < phnum && phoff > 0; i++)
		{
			var o = phoff + (long)i * phentsize;
			if (o + phentsize > d.Length) break;
			if (BinaryLoaders.U32(d, o, be) != 1) continue;
			uint flags = is64 ? BinaryLoaders.U32(d, o + 4, be) : BinaryLoaders.U32(d, o + 24, be);
			long off = is64 ? (long)BinaryLoaders.U64(d, o + 8, be) : BinaryLoaders.U32(d, o + 4, be);
			ulong va = is64 ? BinaryLoaders.U64(d, o + 16, be) : BinaryLoaders.U32(d, o + 8, be);
			long filesz = is64 ? (long)BinaryLoaders.U64(d, o + 32, be) : BinaryLoaders.U32(d, o + 16, be);
			ulong memsz = is64 ? BinaryLoaders.U64(d, o + 40, be) : BinaryLoaders.U32(d, o + 20, be);
			filesz = Math.Max(0, Math.Min(filesz, d.Length - off));
			img.Segments.Add(new ReSegment($"LOAD{i}", va, Math.Max(memsz, (ulong)filesz), off, filesz, (flags & 1) != 0, (flags & 2) != 0));
		}
		var sections = new List<(uint type, long off, long size, uint link, long entsize, ulong addr, uint flags, uint name)>();
		for (var i = 0; i < shnum && shoff > 0; i++)
		{
			var o = shoff + (long)i * shentsize;
			if (o + shentsize > d.Length) break;
			if (is64)
				sections.Add((BinaryLoaders.U32(d, o + 4, be), (long)BinaryLoaders.U64(d, o + 24, be), (long)BinaryLoaders.U64(d, o + 32, be), BinaryLoaders.U32(d, o + 40, be), (long)BinaryLoaders.U64(d, o + 56, be), BinaryLoaders.U64(d, o + 16, be), (uint)BinaryLoaders.U64(d, o + 8, be), BinaryLoaders.U32(d, o, be)));
			else
				sections.Add((BinaryLoaders.U32(d, o + 4, be), BinaryLoaders.U32(d, o + 16, be), BinaryLoaders.U32(d, o + 20, be), BinaryLoaders.U32(d, o + 24, be), BinaryLoaders.U32(d, o + 36, be), BinaryLoaders.U32(d, o + 12, be), BinaryLoaders.U32(d, o + 8, be), BinaryLoaders.U32(d, o, be)));
		}
		if (img.Segments.Count == 0)
		{
			foreach (var s in sections)
				if ((s.flags & 2) != 0 && s.type != 8 && s.off + s.size <= d.Length)
					img.Segments.Add(new ReSegment("section", s.addr, (ulong)s.size, s.off, s.size, (s.flags & 4) != 0, (s.flags & 1) != 0));
		}
		foreach (var s in sections)
		{
			if (s.type != 2 && s.type != 11) continue;
			if (s.link >= sections.Count) continue;
			var str = sections[(int)s.link];
			var es = s.entsize > 0 ? s.entsize : (is64 ? 24 : 16);
			var n = Math.Min(s.size / es, 200000);
			for (long k = 1; k < n; k++)
			{
				var o = s.off + k * es;
				if (o + es > d.Length) break;
				uint nameOff = BinaryLoaders.U32(d, o, be);
				byte info = is64 ? d[(int)o + 4] : d[(int)o + 12];
				ushort shndx = is64 ? BinaryLoaders.U16(d, o + 6, be) : BinaryLoaders.U16(d, o + 14, be);
				ulong value = is64 ? BinaryLoaders.U64(d, o + 8, be) : BinaryLoaders.U32(d, o + 4, be);
				var type = info & 0xF;
				if (shndx == 0)
				{
					if (s.type == 11 && img.Imports.Count < 100000 && BinaryImage.CString(d, str.off + nameOff) is { Length: > 0 } imp) img.Imports.Add(new ReImport("", imp, 0));
					continue;
				}
				if (value == 0) continue;
				if (type != 2 && type != 1) continue;
				var name = BinaryImage.CString(d, str.off + nameOff);
				if (name.Length == 0) continue;
				var sym = new ReSymbol(machine == 40 ? value & ~1UL : value, name, type == 2);
				img.Symbols.Add(sym);
				if (s.type == 11 && (info >> 4) is 1 or 2) img.Exports.Add(sym);
			}
		}
		if (img.LanguageId is null) img.Warnings.Add($"No processor description for {arch}; disassembly needs a matching sleigh-language pack.");
		return img;
	}
}

public sealed class PeLoader : IBinaryLoader
{
	public string Id => "pe";
	public string Name => "PE (EXE/DLL)";

	public bool Matches(ReadOnlySpan<byte> d, string fileName)
	{
		if (d.Length < 0x40 || d[0] != (byte)'M' || d[1] != (byte)'Z') return false;
		var pe = BinaryLoaders.U32(d, 0x3C);
		return pe + 24 < d.Length && d[(int)pe] == (byte)'P' && d[(int)pe + 1] == (byte)'E' && d[(int)pe + 2] == 0 && d[(int)pe + 3] == 0;
	}

	public BinaryImage Load(byte[] data, string fileName)
	{
		ReadOnlySpan<byte> d = data;
		long pe = BinaryLoaders.U32(d, 0x3C);
		var machine = BinaryLoaders.U16(d, pe + 4);
		int nsec = BinaryLoaders.U16(d, pe + 6);
		int optSize = BinaryLoaders.U16(d, pe + 20);
		var opt = pe + 24;
		var magic = BinaryLoaders.U16(d, opt);
		var pe32plus = magic == 0x20B;
		uint entryRva = BinaryLoaders.U32(d, opt + 16);
		ulong imageBase = pe32plus ? BinaryLoaders.U64(d, opt + 24) : BinaryLoaders.U32(d, opt + 28);
		var dirs = opt + (pe32plus ? 112 : 96);
		uint exportRva = optSize > (dirs - opt) + 8 ? BinaryLoaders.U32(d, dirs) : 0;
		var (lang, cspec, arch) = machine switch
		{
			0x8664 => ("x86:LE:64:default", "x86-64-win.cspec", "x86-64"),
			0xAA64 => ("AARCH64:LE:64:v8A", "AARCH64.cspec", "ARM64"),
			0x1C0 or 0x1C2 or 0x1C4 => ((entryRva & 1) != 0 || machine != 0x1C0 ? "ARM:LE:32:v8T" : "ARM:LE:32:v8", "ARM.cspec", "ARM"),
			0x14C => ("x86:LE:32:default", "x86win.cspec", "x86 32-bit"),
			_ => ((string?)null, (string?)null, $"machine 0x{machine:X}")
		};
		var img = new BinaryImage { Format = Id, Description = $"PE{(pe32plus ? "32+" : "32")} {arch}", LanguageId = lang, CompilerSpecHint = cspec, Entry = imageBase + entryRva, Data = data };
		var sec = opt + optSize;
		var headerSize = (long)Math.Min(d.Length, 0x1000);
		img.Segments.Add(new ReSegment("headers", imageBase, (ulong)headerSize, 0, headerSize, false, false));
		for (var i = 0; i < nsec; i++)
		{
			var o = sec + i * 40L;
			if (o + 40 > d.Length) break;
			var name = Encoding.ASCII.GetString(d.Slice((int)o, 8)).TrimEnd('\0');
			uint vsize = BinaryLoaders.U32(d, o + 8), va = BinaryLoaders.U32(d, o + 12), rawSize = BinaryLoaders.U32(d, o + 16), raw = BinaryLoaders.U32(d, o + 20), ch = BinaryLoaders.U32(d, o + 36);
			long fs = Math.Max(0, Math.Min(rawSize, d.Length - (long)raw));
			img.Segments.Add(new ReSegment(name, imageBase + va, Math.Max(vsize, (uint)fs), raw, fs, (ch & 0x20000000) != 0, (ch & 0x80000000) != 0));
		}
		if (exportRva != 0)
		{
			var ex = img.DataOffsetOf(imageBase + exportRva);
			if (ex > 0 && ex + 40 <= d.Length)
			{
				uint nNames = BinaryLoaders.U32(d, ex + 24), funcs = BinaryLoaders.U32(d, ex + 28), names = BinaryLoaders.U32(d, ex + 32), ords = BinaryLoaders.U32(d, ex + 36);
				long fo = img.DataOffsetOf(imageBase + funcs), no = img.DataOffsetOf(imageBase + names), oo = img.DataOffsetOf(imageBase + ords);
				for (uint k = 0; k < Math.Min(nNames, 100000u) && fo > 0 && no > 0 && oo > 0; k++)
				{
					if (no + k * 4 + 4 > d.Length || oo + k * 2 + 2 > d.Length) break;
					var nm = img.DataOffsetOf(imageBase + BinaryLoaders.U32(d, no + k * 4));
					int ord = BinaryLoaders.U16(d, oo + k * 2);
					if (fo + ord * 4 + 4 > d.Length) continue;
					uint rva = BinaryLoaders.U32(d, fo + ord * 4);
					var sym = new ReSymbol(imageBase + rva, BinaryImage.CString(d, nm), true);
					img.Symbols.Add(sym);
					img.Exports.Add(sym);
				}
			}
		}
		uint importRva = optSize > (dirs - opt) + 16 ? BinaryLoaders.U32(d, dirs + 8) : 0;
		if (importRva != 0) ReadPeImports(img, d, imageBase, importRva, pe32plus);
		if (img.LanguageId is null) img.Warnings.Add($"No processor description for {arch}; disassembly needs a matching sleigh-language pack.");
		return img;
	}

	static void ReadPeImports(BinaryImage img, ReadOnlySpan<byte> d, ulong imageBase, uint importRva, bool pe32plus)
	{
		var desc = img.DataOffsetOf(imageBase + importRva);
		var width = pe32plus ? 8 : 4;
		for (var n = 0; desc > 0 && desc + 20 <= d.Length && n < 4096; n++, desc += 20)
		{
			uint ilt = BinaryLoaders.U32(d, desc), nameRva = BinaryLoaders.U32(d, desc + 12), iat = BinaryLoaders.U32(d, desc + 16);
			if (nameRva == 0 && iat == 0) break;
			var lib = BinaryImage.CString(d, img.DataOffsetOf(imageBase + nameRva), 256);
			var table = img.DataOffsetOf(imageBase + (ilt != 0 ? ilt : iat));
			for (var k = 0; table > 0 && table + (k + 1) * width <= d.Length && k < 65536; k++)
			{
				var e = pe32plus ? BinaryLoaders.U64(d, table + k * width) : BinaryLoaders.U32(d, table + k * width);
				if (e == 0) break;
				var slot = imageBase + iat + (ulong)(k * width);
				var ordinal = pe32plus ? (e >> 63) != 0 : (e >> 31) != 0;
				var name = ordinal ? $"#{e & 0xFFFF}" : BinaryImage.CString(d, img.DataOffsetOf(imageBase + (uint)(e & 0x7FFFFFFF)) is var o && o > 0 ? o + 2 : -1, 256);
				img.Imports.Add(new ReImport(lib, name, slot));
				img.Symbols.Add(new ReSymbol(slot, $"{lib}::{name}", false));
			}
		}
	}
}

public sealed class MachOLoader : IBinaryLoader
{
	public string Id => "macho";
	public string Name => "Mach-O";

	public bool Matches(ReadOnlySpan<byte> d, string fileName)
	{
		if (d.Length < 32) return false;
		var m = BinaryLoaders.U32(d, 0);
		var mb = BinaryLoaders.U32(d, 0, true);
		return m is 0xFEEDFACF or 0xFEEDFACE or 0xCEFAEDFE or 0xCFFAEDFE || (mb == 0xCAFEBABE && BinaryLoaders.U32(d, 4, true) is > 0 and < 32);
	}

	public BinaryImage Load(byte[] data, string fileName)
	{
		ReadOnlySpan<byte> d = data;
		long baseOff = 0;
		var note = "";
		if (BinaryLoaders.U32(d, 0, true) == 0xCAFEBABE)
		{
			var n = BinaryLoaders.U32(d, 4, true);
			long pick = -1;
			for (var i = 0; i < n; i++)
			{
				var o = 8 + i * 20;
				var cpu = BinaryLoaders.U32(d, o, true);
				var off = BinaryLoaders.U32(d, o + 8, true);
				if (pick < 0 || cpu == 0x0100000C) pick = off;
			}
			baseOff = pick;
			note = $" (universal binary, {n} slices, showing {(BinaryLoaders.U32(d, baseOff + 4) == 0x0100000C || BinaryLoaders.U32(d, baseOff + 4, true) == 0x0100000C ? "arm64" : "the first slice")})";
		}
		var magicLe = BinaryLoaders.U32(d, baseOff);
		var be = magicLe is 0xCEFAEDFE or 0xCFFAEDFE;
		var is64 = magicLe is 0xFEEDFACF or 0xCFFAEDFE;
		var cputype = BinaryLoaders.U32(d, baseOff + 4, be);
		var ncmds = BinaryLoaders.U32(d, baseOff + 16, be);
		var cmd = baseOff + (is64 ? 32 : 28);
		var (lang, cspec, arch) = cputype switch
		{
			0x01000007 => ("x86:LE:64:default", "x86-64-gcc.cspec", "x86-64"),
			0x0100000C => ("AARCH64:LE:64:v8A", "AARCH64.cspec", "arm64"),
			12 => ("ARM:LE:32:v8", "ARM.cspec", "arm"),
			7 => ("x86:LE:32:default", "x86gcc.cspec", "i386"),
			18 => ("PowerPC:BE:32:default", "ppc_32.cspec", "ppc"),
			0x01000012 => ("PowerPC:BE:64:default", "ppc_64.cspec", "ppc64"),
			_ => ((string?)null, (string?)null, $"cpu 0x{cputype:X}")
		};
		var img = new BinaryImage { Format = Id, Description = $"Mach-O {(is64 ? 64 : 32)}-bit {arch}{note}", LanguageId = lang, CompilerSpecHint = cspec, Data = data, BigEndian = be };
		ulong textVm = 0;
		ulong threadEntry = 0;
		long entryOff = -1;
		uint symoff = 0, nsyms = 0, stroff = 0;
		for (var i = 0; i < Math.Min(ncmds, 4096u); i++)
		{
			if (cmd + 8 > d.Length) break;
			var c = BinaryLoaders.U32(d, cmd, be);
			var size = BinaryLoaders.U32(d, cmd + 4, be);
			if (c == 0x19 || c == 0x1)
			{
				var name = Encoding.ASCII.GetString(d.Slice((int)cmd + 8, 16)).TrimEnd('\0');
				ulong vm = c == 0x19 ? BinaryLoaders.U64(d, cmd + 24, be) : BinaryLoaders.U32(d, cmd + 24, be);
				ulong vmsize = c == 0x19 ? BinaryLoaders.U64(d, cmd + 32, be) : BinaryLoaders.U32(d, cmd + 28, be);
				long fo = c == 0x19 ? (long)BinaryLoaders.U64(d, cmd + 40, be) : BinaryLoaders.U32(d, cmd + 32, be);
				long fsz = c == 0x19 ? (long)BinaryLoaders.U64(d, cmd + 48, be) : BinaryLoaders.U32(d, cmd + 36, be);
				uint prot = BinaryLoaders.U32(d, cmd + (c == 0x19 ? 60 : 44));
				if (name == "__TEXT") textVm = vm;
				if (name != "__PAGEZERO" && vmsize > 0)
				{
					fsz = Math.Max(0, Math.Min(fsz, d.Length - (baseOff + fo)));
					img.Segments.Add(new ReSegment(name, vm, vmsize, baseOff + fo, fsz, (prot & 4) != 0, (prot & 2) != 0));
				}
			}
			else if (c == 0x80000028) entryOff = (long)BinaryLoaders.U64(d, cmd + 8, be);
			else if (c == 0x5 && threadEntry == 0 && cputype is 18 or 0x01000012 && cmd + 24 <= d.Length) threadEntry = cputype == 18 ? BinaryLoaders.U32(d, cmd + 16, be) : BinaryLoaders.U64(d, cmd + 16, be);
			else if (c == 0x2) { symoff = BinaryLoaders.U32(d, cmd + 8, be); nsyms = BinaryLoaders.U32(d, cmd + 12, be); stroff = BinaryLoaders.U32(d, cmd + 16, be); }
			if (size < 8) break;
			cmd += size;
		}
		var entry = entryOff >= 0 ? textVm + (ulong)entryOff : threadEntry;
		var es = is64 ? 16 : 12;
		for (long k = 0; k < Math.Min(nsyms, 200000u); k++)
		{
			var o = baseOff + symoff + k * es;
			if (o + es > d.Length) break;
			var strx = BinaryLoaders.U32(d, o, be);
			var type = d[(int)o + 4];
			var sect = d[(int)o + 5];
			ulong value = is64 ? BinaryLoaders.U64(d, o + 8, be) : BinaryLoaders.U32(d, o + 8, be);
			if ((type & 0xE0) == 0 && (type & 0x0E) == 0 && (type & 1) != 0)
			{
				if (BinaryImage.CString(d, baseOff + stroff + strx) is { Length: > 0 } imp) img.Imports.Add(new ReImport("", imp, 0));
				continue;
			}
			if ((type & 0xE0) != 0 || (type & 0x0E) != 0x0E || sect == 0 || value == 0) continue;
			var name = BinaryImage.CString(d, baseOff + stroff + strx);
			if (name.Length == 0) continue;
			var seg = img.SegmentAt(value);
			var sym = new ReSymbol(value, name, seg?.Exec == true);
			img.Symbols.Add(sym);
			if ((type & 1) != 0) img.Exports.Add(sym);
		}
		return new BinaryImage { Format = img.Format, Description = img.Description, LanguageId = img.LanguageId, CompilerSpecHint = img.CompilerSpecHint, Data = data, Entry = entry, BigEndian = be }.With(img);
	}
}

static class BinaryImageCopy
{
	public static BinaryImage With(this BinaryImage target, BinaryImage from)
	{
		target.Segments.AddRange(from.Segments);
		target.Symbols.AddRange(from.Symbols);
		target.Imports.AddRange(from.Imports);
		target.Exports.AddRange(from.Exports);
		target.Warnings.AddRange(from.Warnings);
		return target;
	}
}

public static class Lz4
{
	public static int DecodeBlock(ReadOnlySpan<byte> src, Span<byte> dst)
	{
		int si = 0, di = 0;
		while (si < src.Length)
		{
			int token = src[si++];
			int lit = token >> 4;
			if (lit == 15) { int b; do { b = src[si++]; lit += b; } while (b == 255); }
			if (di + lit > dst.Length || si + lit > src.Length) throw new InvalidDataException("LZ4 literal overrun");
			src.Slice(si, lit).CopyTo(dst[di..]);
			si += lit; di += lit;
			if (si >= src.Length) break;
			int off = src[si] | (src[si + 1] << 8);
			si += 2;
			if (off == 0 || off > di) throw new InvalidDataException("LZ4 bad offset");
			int len = token & 15;
			if (len == 15) { int b; do { b = src[si++]; len += b; } while (b == 255); }
			len += 4;
			if (di + len > dst.Length) throw new InvalidDataException("LZ4 match overrun");
			for (var i = 0; i < len; i++) dst[di + i] = dst[di - off + i];
			di += len;
		}
		return di;
	}
}
