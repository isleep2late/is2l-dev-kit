using System.Text;
using Isleep2late.Files.Services.Patch;

namespace Isleep2late.Files.Services.Re;

public static class PatchMaker
{
	internal static bool ProofIpsSkipEof;
	internal static bool ProofBpsBadCrc;

	public const int IpsMaxOffset = 0xFFFFFF;
	const int IpsMaxRecord = 0xFFFF;

	public static byte[] CreateIps(ReadOnlySpan<byte> source, ReadOnlySpan<byte> target)
	{
		if (target.Length > IpsMaxOffset + 1)
			throw new InvalidOperationException("IPS cannot describe files over 16 MB; make a BPS patch instead.");
		var o = new MemoryStream();
		o.Write("PATCH"u8);
		var i = 0;
		while (i < target.Length)
		{
			if (i < source.Length && source[i] == target[i]) { i++; continue; }
			var start = i;
			while (i < target.Length && i - start < IpsMaxRecord && !(i < source.Length && source[i] == target[i] && Same(source, target, i, 6)))
				i++;
			if (start == 0x454F46)
			{
				start--;
			}
			var len = i - start;
			var run = 1;
			while (run < len && target[start + run] == target[start]) run++;
			o.WriteByte((byte)(start >> 16)); o.WriteByte((byte)(start >> 8)); o.WriteByte((byte)start);
			if (run == len && len > 3)
			{
				o.WriteByte(0); o.WriteByte(0);
				o.WriteByte((byte)(len >> 8)); o.WriteByte((byte)len);
				o.WriteByte(target[start]);
			}
			else
			{
				o.WriteByte((byte)(len >> 8)); o.WriteByte((byte)len);
				o.Write(target.Slice(start, len));
			}
		}
		if (!ProofIpsSkipEof) o.Write("EOF"u8);
		if (target.Length < source.Length)
		{
			var t = target.Length;
			o.WriteByte((byte)(t >> 16)); o.WriteByte((byte)(t >> 8)); o.WriteByte((byte)t);
		}
		return o.ToArray();
	}

	static bool Same(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b, int at, int n)
	{
		for (var k = 0; k < n; k++)
		{
			var p = at + k;
			if (p >= b.Length) return true;
			if (p >= a.Length || a[p] != b[p]) return false;
		}
		return true;
	}

	static void Varint(Stream o, ulong v)
	{
		while (true)
		{
			var x = (byte)(v & 0x7f);
			v >>= 7;
			if (v == 0) { o.WriteByte((byte)(0x80 | x)); return; }
			o.WriteByte(x);
			v--;
		}
	}

	public static byte[] CreateBps(ReadOnlySpan<byte> source, ReadOnlySpan<byte> target, string metadata = "")
	{
		var o = new MemoryStream();
		o.Write("BPS1"u8);
		Varint(o, (ulong)source.Length);
		Varint(o, (ulong)target.Length);
		var meta = Encoding.UTF8.GetBytes(metadata);
		Varint(o, (ulong)meta.Length);
		o.Write(meta);
		var i = 0;
		var pendingStart = -1;
		void Flush(MemoryStream s, ReadOnlySpan<byte> t, int end)
		{
			if (pendingStart < 0) return;
			var n = end - pendingStart;
			Varint(s, ((ulong)(n - 1) << 2) | 1);
			s.Write(t.Slice(pendingStart, n));
			pendingStart = -1;
		}
		while (i < target.Length)
		{
			var same = 0;
			while (i + same < target.Length && i + same < source.Length && source[i + same] == target[i + same]) same++;
			if (same >= 4 || (same > 0 && i + same == target.Length))
			{
				Flush(o, target, i);
				Varint(o, (ulong)(same - 1) << 2);
				i += same;
			}
			else
			{
				if (pendingStart < 0) pendingStart = i;
				i += Math.Max(1, same);
			}
		}
		Flush(o, target, i);
		var sc = Checksums.Crc32(source);
		var tc = Checksums.Crc32(target) ^ (ProofBpsBadCrc ? 1u : 0u);
		Span<byte> b = stackalloc byte[4];
		BitConverter.TryWriteBytes(b, sc); o.Write(b);
		BitConverter.TryWriteBytes(b, tc); o.Write(b);
		var pc = Checksums.Crc32(o.ToArray());
		BitConverter.TryWriteBytes(b, pc); o.Write(b);
		return o.ToArray();
	}
}
