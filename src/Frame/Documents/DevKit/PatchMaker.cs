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

	const int BpsHashBits = 20;
	const int BpsChain = 48;
	const int BpsMinCopy = 6;

	public static byte[] MakeBps(ReadOnlySpan<byte> source, ReadOnlySpan<byte> target)
	{
		using var o = new MemoryStream();
		o.Write("BPS1"u8);
		WriteVar(o, (ulong)source.Length);
		WriteVar(o, (ulong)target.Length);
		WriteVar(o, 0);
		var size = 1 << BpsHashBits;
		var headS = new int[size];
		var headT = new int[size];
		Array.Fill(headS, -1);
		Array.Fill(headT, -1);
		var prevS = new int[Math.Max(source.Length, 1)];
		var prevT = new int[Math.Max(target.Length, 1)];
		for (var k = 0; k + 4 <= source.Length; k++)
		{
			var h = Hash4(source, k);
			prevS[k] = headS[h];
			headS[h] = k;
		}
		long sourceRel = 0;
		long targetRel = 0;
		var indexed = 0;
		var literal = -1;
		var i = 0;
		while (i < target.Length)
		{
			for (; indexed < i && indexed + 4 <= target.Length; indexed++)
			{
				var h = Hash4(target, indexed);
				prevT[indexed] = headT[h];
				headT[h] = indexed;
			}
			var readLen = 0;
			while (i + readLen < target.Length && i + readLen < source.Length && source[i + readLen] == target[i + readLen])
				readLen++;
			int copyS = 0, atS = -1, copyT = 0, atT = -1;
			if (i + 4 <= target.Length)
			{
				var h = Hash4(target, i);
				var n = 0;
				for (var c = headS[h]; c >= 0 && n < BpsChain; c = prevS[c], n++)
				{
					var l = 0;
					while (c + l < source.Length && i + l < target.Length && source[c + l] == target[i + l])
						l++;
					if (l > copyS || (l == copyS && Math.Abs(c - sourceRel) < Math.Abs(atS - sourceRel)))
					{
						copyS = l;
						atS = c;
					}
				}
				n = 0;
				for (var c = headT[h]; c >= 0 && n < BpsChain; c = prevT[c], n++)
				{
					var l = 0;
					while (i + l < target.Length && target[c + l] == target[i + l])
						l++;
					if (l > copyT)
					{
						copyT = l;
						atT = c;
					}
				}
			}
			var best = Math.Max(copyS, copyT);
			if (readLen >= 1 && readLen + 2 >= best)
			{
				FlushLiteral(o, target, ref literal, i);
				WriteVar(o, (ulong)(((long)readLen - 1) << 2));
				i += readLen;
			}
			else if (best >= BpsMinCopy)
			{
				FlushLiteral(o, target, ref literal, i);
				if (copyS >= copyT)
				{
					WriteVar(o, (ulong)(((long)copyS - 1) << 2 | 2));
					WriteSigned(o, atS - sourceRel);
					sourceRel = atS + copyS;
					i += copyS;
				}
				else
				{
					WriteVar(o, (ulong)(((long)copyT - 1) << 2 | 3));
					WriteSigned(o, atT - targetRel);
					targetRel = atT + copyT;
					i += copyT;
				}
			}
			else
			{
				if (literal < 0)
					literal = i;
				i++;
			}
		}
		FlushLiteral(o, target, ref literal, i);
		WriteLe32(o, Checksums.Crc32(source));
		WriteLe32(o, Checksums.Crc32(target));
		WriteLe32(o, Checksums.Crc32(o.ToArray()));
		return o.ToArray();
	}

	static void FlushLiteral(Stream o, ReadOnlySpan<byte> target, ref int literal, int end)
	{
		if (literal < 0)
			return;
		WriteVar(o, (ulong)(((long)(end - literal) - 1) << 2 | 1));
		o.Write(target[literal..end]);
		literal = -1;
	}

	static void WriteSigned(Stream o, long delta) =>
		WriteVar(o, (ulong)(Math.Abs(delta) << 1 | (delta < 0 ? 1L : 0L)));

	static int Hash4(ReadOnlySpan<byte> b, int at) =>
		(int)((System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(b[at..]) * 2654435761u) >> (32 - BpsHashBits));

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
