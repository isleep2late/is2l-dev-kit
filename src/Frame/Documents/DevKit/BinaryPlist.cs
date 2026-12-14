using System.Buffers.Binary;
using System.Text;
using System.Xml.Linq;

namespace Isleep2late.Files.Services.Documents.DevKit;

public static class BinaryPlist
{
	public static bool IsBinary(ReadOnlySpan<byte> b) => b.Length >= 8 && b[..8].SequenceEqual("bplist00"u8);

	public static object? Read(byte[] b)
	{
		if (!IsBinary(b))
			return FromXml(Encoding.UTF8.GetString(b));
		var t = b.AsSpan(b.Length - 32);
		int offSize = t[6], refSize = t[7];
		var count = (long)BinaryPrimitives.ReadUInt64BigEndian(t[8..]);
		var top = (long)BinaryPrimitives.ReadUInt64BigEndian(t[16..]);
		var table = (long)BinaryPrimitives.ReadUInt64BigEndian(t[24..]);
		long Uint(long at, int n)
		{
			long v = 0;
			for (var i = 0; i < n; i++)
				v = (v << 8) | b[at + i];
			return v;
		}
		long Offset(long obj) => Uint(table + obj * offSize, offSize);
		var depth = 0;
		object? Obj(long index)
		{
			if (index >= count || ++depth > 512)
				throw new InvalidDataException("Broken binary plist.");
			try
			{
				var at = Offset(index);
				var marker = b[at];
				int hi = marker >> 4, lo = marker & 0xF;
				long p = at + 1;
				long Len()
				{
					if (lo != 0xF)
						return lo;
					var n = 1 << (b[p] & 0xF);
					var v = Uint(p + 1, n);
					p += 1 + n;
					return v;
				}
				switch (hi)
				{
					case 0x0:
						return lo switch { 8 => false, 9 => true, _ => null };
					case 0x1:
						{
							var n = 1 << lo;
							return n == 8 ? (long)Uint(p, 8) : Uint(p, n);
						}
					case 0x2:
						return lo == 2 ? BinaryPrimitives.ReadSingleBigEndian(b.AsSpan((int)p)) : BinaryPrimitives.ReadDoubleBigEndian(b.AsSpan((int)p));
					case 0x3:
						return DateTime.UnixEpoch.AddSeconds(978307200 + BinaryPrimitives.ReadDoubleBigEndian(b.AsSpan((int)p)));
					case 0x4:
						{
							var n = Len();
							return b.AsSpan((int)p, (int)n).ToArray();
						}
					case 0x5:
						{
							var n = Len();
							return Encoding.ASCII.GetString(b, (int)p, (int)n);
						}
					case 0x6:
						{
							var n = Len();
							return Encoding.BigEndianUnicode.GetString(b, (int)p, (int)n * 2);
						}
					case 0x8:
						return new PlistUid(Uint(p, lo + 1));
					case 0xA:
						{
							var n = Len();
							var list = new List<object?>();
							for (var i = 0; i < n; i++)
								list.Add(Obj(Uint(p + i * refSize, refSize)));
							return list;
						}
					case 0xD:
						{
							var n = Len();
							var dict = new Dictionary<string, object?>();
							for (var i = 0; i < n; i++)
							{
								var k = Obj(Uint(p + i * refSize, refSize))?.ToString() ?? "";
								dict[k] = Obj(Uint(p + (n + i) * refSize, refSize));
							}
							return dict;
						}
					default:
						throw new InvalidDataException($"Unknown plist object 0x{marker:X2}.");
				}
			}
			finally
			{
				depth--;
			}
		}
		return Obj(top);
	}

	public static byte[] WriteBinary(object? root)
	{
		var objs = new List<object?>();
		var refs = new List<List<int>>();
		int Add(object? o)
		{
			var idx = objs.Count;
			objs.Add(o);
			refs.Add([]);
			if (o is Dictionary<string, object?> d)
			{
				var keys = d.Keys.Select(k => Add(k)).ToList();
				var vals = d.Values.Select(Add).ToList();
				refs[idx] = [.. keys, .. vals];
			}
			else if (o is List<object?> l)
				refs[idx] = l.Select(Add).ToList();
			return idx;
		}
		Add(root);
		var refSize = objs.Count < 256 ? 1 : objs.Count < 65536 ? 2 : 4;
		using var m = new MemoryStream();
		m.Write("bplist00"u8);
		var offsets = new long[objs.Count];
		void Be(long v, int n)
		{
			for (var i = n - 1; i >= 0; i--)
				m.WriteByte((byte)(v >> (8 * i)));
		}
		void Head(int hi, long len)
		{
			if (len < 15)
				m.WriteByte((byte)((hi << 4) | (int)len));
			else
			{
				m.WriteByte((byte)((hi << 4) | 0xF));
				if (len < 256) { m.WriteByte(0x10); Be(len, 1); }
				else if (len < 65536) { m.WriteByte(0x11); Be(len, 2); }
				else { m.WriteByte(0x12); Be(len, 4); }
			}
		}
		for (var i = 0; i < objs.Count; i++)
		{
			offsets[i] = m.Position;
			switch (objs[i])
			{
				case null: m.WriteByte(0); break;
				case bool v: m.WriteByte(v ? (byte)9 : (byte)8); break;
				case long or int or uint or short or byte:
					m.WriteByte(0x13);
					Be(Convert.ToInt64(objs[i]), 8);
					break;
				case double or float:
					m.WriteByte(0x23);
					Be(BitConverter.DoubleToInt64Bits(Convert.ToDouble(objs[i])), 8);
					break;
				case DateTime dt:
					m.WriteByte(0x33);
					Be(BitConverter.DoubleToInt64Bits((dt.ToUniversalTime() - DateTime.UnixEpoch).TotalSeconds - 978307200), 8);
					break;
				case byte[] data: Head(4, data.Length); m.Write(data); break;
				case PlistUid u: m.WriteByte(0x83); Be(u.Value, 4); break;
				case string s:
					if (s.All(c => c < 128))
					{
						Head(5, s.Length);
						m.Write(Encoding.ASCII.GetBytes(s));
					}
					else
					{
						Head(6, s.Length);
						m.Write(Encoding.BigEndianUnicode.GetBytes(s));
					}
					break;
				case Dictionary<string, object?> d:
					Head(0xD, d.Count);
					foreach (var r in refs[i]) Be(r, refSize);
					break;
				case List<object?> l:
					Head(0xA, l.Count);
					foreach (var r in refs[i]) Be(r, refSize);
					break;
				default:
					throw new InvalidDataException($"Cannot write {objs[i]!.GetType().Name} to a plist.");
			}
		}
		var table = m.Position;
		var offSize = table < 256 ? 1 : table < 65536 ? 2 : table < 0x1000000 ? 3 : 4;
		foreach (var o in offsets)
			Be(o, offSize);
		m.Write(new byte[6]);
		m.WriteByte((byte)offSize);
		m.WriteByte((byte)refSize);
		Be(objs.Count, 8);
		Be(0, 8);
		Be(table, 8);
		return m.ToArray();
	}

	public static string ToXml(object? root)
	{
		XElement E(object? o) => o switch
		{
			null => new XElement("string"),
			bool v => new XElement(v ? "true" : "false"),
			long or int or uint or short or byte => new XElement("integer", Convert.ToInt64(o)),
			double or float => new XElement("real", Convert.ToDouble(o).ToString("R", System.Globalization.CultureInfo.InvariantCulture)),
			DateTime d => new XElement("date", d.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")),
			byte[] data => new XElement("data", Convert.ToBase64String(data)),
			PlistUid u => new XElement("dict", new XElement("key", "CF$UID"), new XElement("integer", u.Value)),
			Dictionary<string, object?> d => new XElement("dict", d.SelectMany(kv => new[] { new XElement("key", kv.Key), E(kv.Value) })),
			List<object?> l => new XElement("array", l.Select(E)),
			_ => new XElement("string", o.ToString()),
		};
		var doc = new XDocument(new XDocumentType("plist", "-//Apple//DTD PLIST 1.0//EN", "http://www.apple.com/DTDs/PropertyList-1.0.dtd", null), new XElement("plist", new XAttribute("version", "1.0"), E(root)));
		return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" + doc.ToString();
	}

	public static object? FromXml(string xml)
	{
		var doc = XDocument.Parse(xml, LoadOptions.None);
		var top = doc.Root?.Name.LocalName == "plist" ? doc.Root.Elements().FirstOrDefault() : doc.Root;
		object? V(XElement e) => e.Name.LocalName switch
		{
			"true" => true,
			"false" => false,
			"integer" => long.Parse(e.Value.Trim(), System.Globalization.CultureInfo.InvariantCulture),
			"real" => double.Parse(e.Value.Trim(), System.Globalization.CultureInfo.InvariantCulture),
			"date" => DateTime.Parse(e.Value.Trim(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal),
			"data" => Convert.FromBase64String(string.Concat(e.Value.Where(c => !char.IsWhiteSpace(c)))),
			"array" => e.Elements().Select(V).ToList(),
			"dict" => Dict(e),
			_ => e.Value,
		};
		Dictionary<string, object?> Dict(XElement e)
		{
			var d = new Dictionary<string, object?>();
			var items = e.Elements().ToList();
			for (var i = 0; i + 1 < items.Count; i += 2)
				d[items[i].Value] = V(items[i + 1]);
			return d;
		}
		return top is null ? null : V(top);
	}
}

public sealed record PlistUid(long Value);
