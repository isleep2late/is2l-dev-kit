using System.IO.Compression;
using System.Text;

namespace Isleep2late.Files.Services.Re.Loaders;

public sealed class DexLoader : IBinaryLoader
{
	public const int MaxClasses = 200000;

	public string Id => "dex";
	public string Name => "Android DEX";

	public bool Matches(ReadOnlySpan<byte> d, string fileName) =>
		d.Length >= 0x70 && d[0] == (byte)'d' && d[1] == (byte)'e' && d[2] == (byte)'x' && d[3] == (byte)'\n';

	public BinaryImage Load(byte[] data, string fileName)
	{
		var img = new BinaryImage { Format = Id, Description = $"DEX version {Encoding.ASCII.GetString(data, 4, 3)}, Dalvik bytecode (class listing only)", Data = data };
		img.Segments.Add(new ReSegment("dex", 0, (ulong)data.Length, 0, data.Length, false, false));
		ReadClasses(data, Path.GetFileName(fileName), img.Classes);
		img.Warnings.Add("Dalvik bytecode is listed by class; there is no Dalvik processor description in the pack.");
		return img;
	}

	internal static void ReadClasses(byte[] d, string container, List<ReClass> into)
	{
		uint stringIdsSize = BinaryLoaders.U32(d, 0x38), stringIdsOff = BinaryLoaders.U32(d, 0x3C);
		uint typeIdsSize = BinaryLoaders.U32(d, 0x40), typeIdsOff = BinaryLoaders.U32(d, 0x44);
		uint classDefsSize = BinaryLoaders.U32(d, 0x60), classDefsOff = BinaryLoaders.U32(d, 0x64);
		string Str(uint idx)
		{
			if (idx >= stringIdsSize || stringIdsOff + idx * 4L + 4 > d.Length) return "?";
			long o = BinaryLoaders.U32(d, stringIdsOff + idx * 4L);
			if (o >= d.Length) return "?";
			while (o < d.Length && (d[(int)o] & 0x80) != 0) o++;
			o++;
			return BinaryImage.CString(d, o, 1024);
		}
		string Type(uint idx)
		{
			if (idx == 0xFFFFFFFF) return "";
			if (idx >= typeIdsSize || typeIdsOff + idx * 4L + 4 > d.Length) return "?";
			return Pretty(Str(BinaryLoaders.U32(d, typeIdsOff + idx * 4L)));
		}
		for (uint i = 0; i < Math.Min(classDefsSize, (uint)MaxClasses) && into.Count < MaxClasses; i++)
		{
			long o = classDefsOff + i * 32L;
			if (o + 32 > d.Length) break;
			var name = Type(BinaryLoaders.U32(d, o));
			var super = Type(BinaryLoaders.U32(d, o + 8));
			long data = BinaryLoaders.U32(d, o + 24);
			int methods = 0, fields = 0;
			if (data > 0 && data < d.Length)
			{
				var p = data;
				var sf = Uleb(d, ref p); var inf = Uleb(d, ref p); var dm = Uleb(d, ref p); var vm = Uleb(d, ref p);
				fields = (int)Math.Min(int.MaxValue, (long)sf + inf);
				methods = (int)Math.Min(int.MaxValue, (long)dm + vm);
			}
			into.Add(new ReClass(container, name, super, methods, fields));
		}
	}

	static uint Uleb(ReadOnlySpan<byte> d, ref long p)
	{
		uint r = 0;
		for (var shift = 0; shift < 35 && p < d.Length; shift += 7)
		{
			var b = d[(int)p++];
			r |= (uint)(b & 0x7F) << shift;
			if ((b & 0x80) == 0) break;
		}
		return r;
	}

	public static string Pretty(string descriptor) =>
		descriptor.StartsWith('L') && descriptor.EndsWith(';') ? descriptor[1..^1].Replace('/', '.') : descriptor;
}

public sealed class ApkLoader : IBinaryLoader
{
	public string Id => "apk";
	public string Name => "Android APK";

	public bool Matches(ReadOnlySpan<byte> d, string fileName) =>
		d.Length > 4 && d[0] == (byte)'P' && d[1] == (byte)'K' && d[2] == 3 && d[3] == 4 &&
		(fileName.EndsWith(".apk", StringComparison.OrdinalIgnoreCase) || fileName.EndsWith(".aab", StringComparison.OrdinalIgnoreCase) || fileName.EndsWith(".xapk", StringComparison.OrdinalIgnoreCase) || HasDex(d));

	static bool HasDex(ReadOnlySpan<byte> d)
	{
		ReadOnlySpan<byte> needle = "classes.dex"u8;
		return d[..Math.Min(d.Length, 1 << 20)].IndexOf(needle) >= 0 || (d.Length > (1 << 20) && d[^Math.Min(d.Length, 1 << 20)..].IndexOf(needle) >= 0);
	}

	public BinaryImage Load(byte[] data, string fileName)
	{
		var img = new BinaryImage { Format = Id, Description = "Android package", Data = data };
		img.Segments.Add(new ReSegment("apk", 0, (ulong)data.Length, 0, data.Length, false, false));
		var dexCount = 0;
		var libs = new List<string>();
		using var zip = new ZipArchive(new MemoryStream(data, false), ZipArchiveMode.Read);
		foreach (var e in zip.Entries)
		{
			if (e.FullName.StartsWith("lib/", StringComparison.Ordinal) && e.FullName.EndsWith(".so", StringComparison.Ordinal)) libs.Add(e.FullName);
			if (!(e.FullName.StartsWith("classes", StringComparison.Ordinal) && e.FullName.EndsWith(".dex", StringComparison.Ordinal) && !e.FullName.Contains('/'))) continue;
			if (e.Length > 256L << 20 || img.Classes.Count >= DexLoader.MaxClasses) continue;
			using var s = e.Open();
			using var ms = new MemoryStream((int)e.Length);
			s.CopyTo(ms);
			var dex = ms.ToArray();
			if (dex.Length < 0x70) continue;
			DexLoader.ReadClasses(dex, e.FullName, img.Classes);
			dexCount++;
		}
		foreach (var l in libs) img.Imports.Add(new ReImport("native", l, 0));
		img.Warnings.Add($"{dexCount} DEX file(s), {img.Classes.Count} classes, {libs.Count} native libraries. Open a lib/<abi>/*.so from the package to disassemble it.");
		return new BinaryImage { Format = img.Format, Description = $"Android package: {dexCount} DEX, {img.Classes.Count} classes, {libs.Count} native libraries", Data = data }.WithClasses(img);
	}
}

static class BinaryImageClassCopy
{
	public static BinaryImage WithClasses(this BinaryImage target, BinaryImage from)
	{
		target.Segments.AddRange(from.Segments);
		target.Classes.AddRange(from.Classes);
		target.Imports.AddRange(from.Imports);
		target.Warnings.AddRange(from.Warnings);
		return target;
	}
}
