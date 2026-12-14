using System.Buffers.Binary;
using System.Text;

namespace Isleep2late.Files.Services.Documents.DevKit;

public sealed class ResStringPool
{
	public List<string> Strings { get; } = [];

	public bool Utf8 { get; private set; }

	public byte[] StyleBlock { get; private set; } = [];

	public int StyleCount { get; private set; }

	public static ResStringPool Parse(ReadOnlySpan<byte> chunk)
	{
		var pool = new ResStringPool();
		var headerSize = BinaryPrimitives.ReadUInt16LittleEndian(chunk[2..]);
		var size = (int)BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);
		var count = (int)BinaryPrimitives.ReadUInt32LittleEndian(chunk[8..]);
		pool.StyleCount = (int)BinaryPrimitives.ReadUInt32LittleEndian(chunk[12..]);
		var flags = BinaryPrimitives.ReadUInt32LittleEndian(chunk[16..]);
		var stringsStart = (int)BinaryPrimitives.ReadUInt32LittleEndian(chunk[20..]);
		var stylesStart = (int)BinaryPrimitives.ReadUInt32LittleEndian(chunk[24..]);
		pool.Utf8 = (flags & 0x100) != 0;
		for (var i = 0; i < count; i++)
		{
			var off = stringsStart + (int)BinaryPrimitives.ReadUInt32LittleEndian(chunk[(headerSize + i * 4)..]);
			pool.Strings.Add(pool.Utf8 ? ReadUtf8(chunk, off) : ReadUtf16(chunk, off));
		}
		if (pool.StyleCount > 0 && stylesStart > 0)
		{
			var styleOffsets = chunk.Slice(headerSize + count * 4, pool.StyleCount * 4).ToArray();
			pool.StyleBlock = [.. styleOffsets, .. chunk[stylesStart..size].ToArray()];
		}
		return pool;
	}

	static string ReadUtf8(ReadOnlySpan<byte> c, int off)
	{
		off += (c[off] & 0x80) != 0 ? 2 : 1;
		int len = c[off];
		if ((len & 0x80) != 0)
		{
			len = ((len & 0x7F) << 8) | c[off + 1];
			off += 2;
		}
		else
			off++;
		return Encoding.UTF8.GetString(c.Slice(off, len));
	}

	static string ReadUtf16(ReadOnlySpan<byte> c, int off)
	{
		int len = BinaryPrimitives.ReadUInt16LittleEndian(c[off..]);
		off += 2;
		if ((len & 0x8000) != 0)
		{
			len = ((len & 0x7FFF) << 16) | BinaryPrimitives.ReadUInt16LittleEndian(c[off..]);
			off += 2;
		}
		return Encoding.Unicode.GetString(c.Slice(off, len * 2));
	}

	public byte[] Build()
	{
		using var data = new MemoryStream();
		var offsets = new List<int>();
		foreach (var s in Strings)
		{
			offsets.Add((int)data.Position);
			if (Utf8)
			{
				var bytes = Encoding.UTF8.GetBytes(s);
				Len8(data, s.Length);
				Len8(data, bytes.Length);
				data.Write(bytes);
				data.WriteByte(0);
			}
			else
			{
				if (s.Length > 0x7FFF)
				{
					W16(data, 0x8000 | (s.Length >> 16));
					W16(data, s.Length & 0xFFFF);
				}
				else
					W16(data, s.Length);
				data.Write(Encoding.Unicode.GetBytes(s));
				W16(data, 0);
			}
		}
		while (data.Length % 4 != 0)
			data.WriteByte(0);
		var styleOffsets = StyleCount * 4;
		var headerSize = 28;
		var stringsStart = headerSize + Strings.Count * 4 + styleOffsets;
		var stylesStart = StyleCount > 0 ? stringsStart + (int)data.Length : 0;
		var size = stringsStart + (int)data.Length + (StyleCount > 0 ? StyleBlock.Length - styleOffsets : 0);
		using var o = new MemoryStream();
		W16(o, 0x0001);
		W16(o, headerSize);
		W32(o, size);
		W32(o, Strings.Count);
		W32(o, StyleCount);
		W32(o, Utf8 ? 0x100 : 0);
		W32(o, stringsStart);
		W32(o, stylesStart);
		foreach (var off in offsets)
			W32(o, off);
		if (StyleCount > 0)
			o.Write(StyleBlock, 0, styleOffsets);
		data.Position = 0;
		data.CopyTo(o);
		if (StyleCount > 0)
			o.Write(StyleBlock, styleOffsets, StyleBlock.Length - styleOffsets);
		return o.ToArray();
	}

	static void Len8(Stream o, int n)
	{
		if (n > 0x7F)
			o.WriteByte((byte)(0x80 | (n >> 8)));
		o.WriteByte((byte)n);
	}

	internal static void W16(Stream o, int v)
	{
		o.WriteByte((byte)v);
		o.WriteByte((byte)(v >> 8));
	}

	internal static void W32(Stream o, int v)
	{
		Span<byte> b = stackalloc byte[4];
		BinaryPrimitives.WriteInt32LittleEndian(b, v);
		o.Write(b);
	}
}

public static class AndroidBinaryXml
{
	public static bool IsBinaryXml(ReadOnlySpan<byte> b) => b.Length >= 8 && BinaryPrimitives.ReadUInt16LittleEndian(b) == 0x0003;

	public static string Decode(byte[] b)
	{
		if (!IsBinaryXml(b))
			throw new InvalidDataException("Not Android binary XML.");
		var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n");
		ResStringPool? pool = null;
		var ns = new List<(string Prefix, string Uri)>();
		var pendingNs = new List<(string Prefix, string Uri)>();
		var depth = 0;
		string S(int i) => i >= 0 && pool is not null && i < pool.Strings.Count ? pool.Strings[i] : "";
		int at = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(2));
		while (at + 8 <= b.Length)
		{
			var type = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(at));
			var hsize = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(at + 2));
			var size = (int)BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(at + 4));
			if (size < 8 || at + size > b.Length)
				break;
			var c = b.AsSpan(at, size);
			var body = c[hsize..];
			switch (type)
			{
				case 0x0001:
					pool = ResStringPool.Parse(c);
					break;
				case 0x0100:
					{
						var pair = (S(BinaryPrimitives.ReadInt32LittleEndian(body)), S(BinaryPrimitives.ReadInt32LittleEndian(body[4..])));
						ns.Add(pair);
						pendingNs.Add(pair);
						break;
					}
				case 0x0102:
					{
						var name = S(BinaryPrimitives.ReadInt32LittleEndian(body[4..]));
						int attrStart = BinaryPrimitives.ReadUInt16LittleEndian(body[8..]);
						int attrSize = BinaryPrimitives.ReadUInt16LittleEndian(body[10..]);
						int attrCount = BinaryPrimitives.ReadUInt16LittleEndian(body[12..]);
						sb.Append(new string('\t', depth)).Append('<').Append(name);
						foreach (var (p, u) in pendingNs)
							sb.Append($" xmlns:{p}=\"{Esc(u)}\"");
						pendingNs.Clear();
						for (var i = 0; i < attrCount; i++)
						{
							var a = body.Slice(attrStart + i * attrSize, 20);
							var nsUri = S(BinaryPrimitives.ReadInt32LittleEndian(a));
							var an = S(BinaryPrimitives.ReadInt32LittleEndian(a[4..]));
							var raw = BinaryPrimitives.ReadInt32LittleEndian(a[8..]);
							var dt = a[15];
							var data = BinaryPrimitives.ReadInt32LittleEndian(a[16..]);
							var prefix = ns.LastOrDefault(x => x.Uri == nsUri).Prefix;
							sb.Append(' ').Append(string.IsNullOrEmpty(prefix) ? "" : prefix + ":").Append(an).Append("=\"").Append(Esc(raw >= 0 ? S(raw) : Typed(dt, data, S))).Append('"');
						}
						sb.Append(">\n");
						depth++;
						break;
					}
				case 0x0103:
					depth = Math.Max(0, depth - 1);
					sb.Append(new string('\t', depth)).Append("</").Append(S(BinaryPrimitives.ReadInt32LittleEndian(body[4..]))).Append(">\n");
					break;
				case 0x0104:
					sb.Append(new string('\t', depth)).Append(Esc(S(BinaryPrimitives.ReadInt32LittleEndian(body)))).Append('\n');
					break;
			}
			at += size;
		}
		return sb.ToString();
	}

	static string Typed(byte type, int data, Func<int, string> s) => type switch
	{
		0x01 => $"@0x{data:X8}",
		0x02 => $"?0x{data:X8}",
		0x03 => s(data),
		0x04 => BitConverter.Int32BitsToSingle(data).ToString(System.Globalization.CultureInfo.InvariantCulture),
		0x10 => data.ToString(System.Globalization.CultureInfo.InvariantCulture),
		0x11 => $"0x{data:X}",
		0x12 => data != 0 ? "true" : "false",
		>= 0x1C and <= 0x1F => $"#{data:X8}",
		_ => $"(type 0x{type:X2}) 0x{data:X8}",
	};

	static string Esc(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace("\"", "&quot;");

	public static ResStringPool Strings(byte[] b)
	{
		int at = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(2));
		var size = (int)BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(at + 4));
		if (BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(at)) != 0x0001)
			throw new InvalidDataException("No string pool where one belongs.");
		return ResStringPool.Parse(b.AsSpan(at, size));
	}

	public static byte[] ReplaceString(byte[] b, string oldValue, string newValue, out int replaced)
	{
		int at = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(2));
		var size = (int)BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(at + 4));
		var pool = ResStringPool.Parse(b.AsSpan(at, size));
		replaced = 0;
		for (var i = 0; i < pool.Strings.Count; i++)
			if (pool.Strings[i] == oldValue)
			{
				pool.Strings[i] = newValue;
				replaced++;
			}
		if (replaced == 0)
			return b;
		var built = pool.Build();
		using var o = new MemoryStream();
		o.Write(b, 0, at);
		o.Write(built);
		o.Write(b, at + size, b.Length - at - size);
		var outBytes = o.ToArray();
		BinaryPrimitives.WriteInt32LittleEndian(outBytes.AsSpan(4), outBytes.Length);
		return outBytes;
	}

	public static byte[] SetIntAttribute(byte[] b, string attribute, int value, out int changed)
	{
		var outBytes = (byte[])b.Clone();
		var pool = Strings(b);
		changed = 0;
		int at = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(2));
		while (at + 8 <= outBytes.Length)
		{
			var type = BinaryPrimitives.ReadUInt16LittleEndian(outBytes.AsSpan(at));
			var hsize = BinaryPrimitives.ReadUInt16LittleEndian(outBytes.AsSpan(at + 2));
			var size = (int)BinaryPrimitives.ReadUInt32LittleEndian(outBytes.AsSpan(at + 4));
			if (size < 8)
				break;
			if (type == 0x0102)
			{
				var body = outBytes.AsSpan(at + hsize);
				int attrStart = BinaryPrimitives.ReadUInt16LittleEndian(body[8..]);
				int attrSize = BinaryPrimitives.ReadUInt16LittleEndian(body[10..]);
				int attrCount = BinaryPrimitives.ReadUInt16LittleEndian(body[12..]);
				for (var i = 0; i < attrCount; i++)
				{
					var a = body.Slice(attrStart + i * attrSize, 20);
					var n = BinaryPrimitives.ReadInt32LittleEndian(a[4..]);
					if (n >= 0 && n < pool.Strings.Count && pool.Strings[n] == attribute && a[15] is 0x10 or 0x11 && BinaryPrimitives.ReadInt32LittleEndian(a[8..]) < 0)
					{
						BinaryPrimitives.WriteInt32LittleEndian(a[16..], value);
						changed++;
					}
				}
			}
			at += size;
		}
		return outBytes;
	}
}

public static class ResourcesArsc
{
	public static (ResStringPool Values, IReadOnlyList<string> Packages) Read(byte[] b)
	{
		if (b.Length < 12 || BinaryPrimitives.ReadUInt16LittleEndian(b) != 0x0002)
			throw new InvalidDataException("Not a resources.arsc table.");
		int at = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(2));
		ResStringPool? values = null;
		var packages = new List<string>();
		while (at + 8 <= b.Length)
		{
			var type = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(at));
			var size = (int)BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(at + 4));
			if (size < 8 || at + size > b.Length)
				break;
			if (type == 0x0001 && values is null)
				values = ResStringPool.Parse(b.AsSpan(at, size));
			else if (type == 0x0200)
			{
				var id = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(at + 8));
				var name = Encoding.Unicode.GetString(b, at + 12, 256).TrimEnd('\0');
				packages.Add($"0x{id:X2} {name}");
			}
			at += size;
		}
		return (values ?? new ResStringPool(), packages);
	}

	public static string Describe(byte[] b, int max = 5000)
	{
		var (values, packages) = Read(b);
		var sb = new StringBuilder();
		sb.AppendLine($"Packages: {string.Join(", ", packages)}");
		sb.AppendLine($"Value strings: {values.Strings.Count:N0} ({(values.Utf8 ? "UTF-8" : "UTF-16")})");
		for (var i = 0; i < Math.Min(max, values.Strings.Count); i++)
			sb.AppendLine($"{i,6}  {values.Strings[i].Replace("\n", "\\n")}");
		if (values.Strings.Count > max)
			sb.AppendLine($"... {values.Strings.Count - max:N0} more");
		return sb.ToString();
	}
}
