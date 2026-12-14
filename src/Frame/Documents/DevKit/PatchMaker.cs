using Isleep2late.Files.Services.Patch;

namespace Isleep2late.Files.Services.Documents.DevKit;

public enum MadePatchFormat
{
	Ips,
	Ups,
	Bps,
}

public sealed record FileDiffRun(long Offset, int Length);

public sealed record FileDiff(long LengthA, long LengthB, IReadOnlyList<FileDiffRun> Runs, long BytesDiffering)
{
	public string Sentence()
	{
		if (Runs.Count == 0 && LengthA == LengthB)
			return "The two files are the same.";
		var head = string.Join(", ", Runs.Take(8).Select(r => $"0x{r.Offset:X} ({r.Length} bytes)"));
		var more = Runs.Count > 8 ? $" and {Runs.Count - 8} more" : "";
		var size = LengthA == LengthB ? $"Both are {LengthA:N0} bytes." : $"First is {LengthA:N0} bytes, second is {LengthB:N0} bytes.";
		return $"{size} {BytesDiffering:N0} bytes differ in {Runs.Count} runs: {head}{more}.";
	}
}

public static class PatchMaker
{
	public const long IpsLimit = 0xFFFFFF;

	public static FileDiff Compare(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b, int mergeGap = 0)
	{
		var runs = new List<FileDiffRun>();
		var common = Math.Min(a.Length, b.Length);
		long differing = 0;
		var i = 0;
		while (i < common)
		{
			if (a[i] == b[i])
			{
				i++;
				continue;
			}
			var start = i;
			var last = i;
			while (i < common)
			{
				if (a[i] != b[i])
				{
					last = i;
					differing++;
				}
				else if (i - last > mergeGap)
					break;
				i++;
			}
			runs.Add(new FileDiffRun(start, last - start + 1));
			i = last + 1;
		}
		if (b.Length > a.Length)
		{
			runs.Add(new FileDiffRun(a.Length, b.Length - a.Length));
			differing += b.Length - a.Length;
		}
		return new FileDiff(a.Length, b.Length, runs, differing);
	}

	public static byte[] Make(MadePatchFormat format, ReadOnlySpan<byte> source, ReadOnlySpan<byte> target) => format switch
	{
		MadePatchFormat.Ips => MakeIps(source, target),
		MadePatchFormat.Ups => MakeUps(source, target),
		_ => MakeBps(source, target),
	};

	public static string Extension(MadePatchFormat format) => format switch
	{
		MadePatchFormat.Ips => ".ips",
		MadePatchFormat.Ups => ".ups",
		_ => ".bps",
	};

	public static byte[] MakeIps(ReadOnlySpan<byte> source, ReadOnlySpan<byte> target)
	{
		if (target.Length > IpsLimit + 1)
			throw new InvalidDataException("IPS cannot address past 16 MiB; make a BPS or UPS patch instead.");
		using var o = new MemoryStream();
		o.Write("PATCH"u8);
		var diff = Compare(source, target, 5);
		foreach (var run in diff.Runs)
		{
			var off = (int)run.Offset;
			var left = run.Length;
			while (left > 0)
			{
				if (off == 0x454F46)
				{
					off--;
					left++;
				}
				var take = Math.Min(left, 0xFFFF);
				var slice = target.Slice(off, take);
				if (take >= 8 && AllSame(slice))
				{
					WriteBe24(o, off);
					o.WriteByte(0);
					o.WriteByte(0);
					o.WriteByte((byte)(take >> 8));
					o.WriteByte((byte)take);
					o.WriteByte(slice[0]);
				}
				else
				{
					WriteBe24(o, off);
					o.WriteByte((byte)(take >> 8));
					o.WriteByte((byte)take);
					o.Write(slice);
				}
				off += take;
				left -= take;
			}
		}
		o.Write("EOF"u8);
		if (target.Length < source.Length)
			WriteBe24(o, target.Length);
		return o.ToArray();
	}

	public static byte[] MakeUps(ReadOnlySpan<byte> source, ReadOnlySpan<byte> target)
	{
		using var o = new MemoryStream();
		o.Write("UPS1"u8);
		WriteVar(o, (ulong)source.Length);
		WriteVar(o, (ulong)target.Length);
		var len = Math.Max(source.Length, target.Length);
		long pos = 0;
		var i = 0;
		while (i < len)
		{
			var s = i < source.Length ? source[i] : (byte)0;
			var t = i < target.Length ? target[i] : (byte)0;
			if (s == t)
			{
				i++;
				continue;
			}
			WriteVar(o, (ulong)(i - pos));
			while (i < len)
			{
				s = i < source.Length ? source[i] : (byte)0;
				t = i < target.Length ? target[i] : (byte)0;
				if (s == t)
					break;
				o.WriteByte((byte)(s ^ t));
				i++;
			}
			o.WriteByte(0);
			i++;
			pos = i;
		}
		WriteLe32(o, Checksums.Crc32(source));
		WriteLe32(o, Checksums.Crc32(target));
		WriteLe32(o, Checksums.Crc32(o.ToArray()));
		return o.ToArray();
	}

	public static byte[] MakeBps(ReadOnlySpan<byte> source, ReadOnlySpan<byte> target)
	{
		using var o = new MemoryStream();
		o.Write("BPS1"u8);
		WriteVar(o, (ulong)source.Length);
		WriteVar(o, (ulong)target.Length);
		WriteVar(o, 0);
		var i = 0;
		while (i < target.Length)
		{
			var start = i;
			if (i < source.Length && source[i] == target[i])
			{
				while (i < target.Length && i < source.Length && source[i] == target[i])
					i++;
				WriteVar(o, (ulong)(((i - start - 1) << 2) | 0));
			}
			else
			{
				while (i < target.Length && !(i < source.Length && source[i] == target[i] && Matches(source, target, i, 4)))
					i++;
				WriteVar(o, (ulong)(((i - start - 1) << 2) | 1));
				o.Write(target[start..i]);
			}
		}
		WriteLe32(o, Checksums.Crc32(source));
		WriteLe32(o, Checksums.Crc32(target));
		WriteLe32(o, Checksums.Crc32(o.ToArray()));
		return o.ToArray();
	}

	public static PatchResult ApplyToFile(string patchPath, string sourcePath, string outputPath, CancellationToken ct = default)
	{
		var patch = File.ReadAllBytes(patchPath);
		using var src = File.OpenRead(sourcePath);
		var tmp = outputPath + ".part";
		PatchResult result;
		using (var dst = File.Create(tmp))
			result = RomPatch.Apply(patch, src, dst, null, ct, long.MaxValue / 4);
		File.Move(tmp, outputPath, true);
		return result;
	}

	static bool Matches(ReadOnlySpan<byte> s, ReadOnlySpan<byte> t, int at, int n)
	{
		for (var k = 0; k < n; k++)
			if (at + k >= s.Length || at + k >= t.Length || s[at + k] != t[at + k])
				return at + k >= t.Length;
		return true;
	}

	static bool AllSame(ReadOnlySpan<byte> s)
	{
		foreach (var b in s)
			if (b != s[0])
				return false;
		return true;
	}

	static void WriteBe24(Stream o, int v)
	{
		o.WriteByte((byte)(v >> 16));
		o.WriteByte((byte)(v >> 8));
		o.WriteByte((byte)v);
	}

	static void WriteLe32(Stream o, uint v)
	{
		Span<byte> b = stackalloc byte[4];
		System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(b, v);
		o.Write(b);
	}

	public static void WriteVar(Stream o, ulong v)
	{
		while (true)
		{
			var x = (byte)(v & 0x7F);
			v >>= 7;
			if (v == 0)
			{
				o.WriteByte((byte)(0x80 | x));
				return;
			}
			o.WriteByte(x);
			v--;
		}
	}
}
