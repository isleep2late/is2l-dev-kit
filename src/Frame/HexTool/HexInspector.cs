using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Isleep2late.Files.Services.HexTool;

public sealed record HexInspectRow(string Name, string Value);

public static class HexInspector
{
	public const int Wanted = 64;
	public const int TextBytes = 32;

	private static string Need(int bytes) => $"(needs {bytes} bytes)";

	private static string F(IFormattable value) => value.ToString(null, CultureInfo.InvariantCulture);

	public static string Bits(byte b) => Convert.ToString(b, 2).PadLeft(8, '0');

	public static IReadOnlyList<HexInspectRow> Inspect(ReadOnlySpan<byte> b, HexTable? table = null)
	{
		var rows = new List<HexInspectRow>();
		if (b.Length == 0)
		{
			rows.Add(new("bytes", "(end of file)"));
			return rows;
		}
		rows.Add(new("uint8", F(b[0])));
		rows.Add(new("int8", F((sbyte)b[0])));
		rows.Add(new("uint16 LE", b.Length >= 2 ? F(BinaryPrimitives.ReadUInt16LittleEndian(b)) : Need(2)));
		rows.Add(new("uint16 BE", b.Length >= 2 ? F(BinaryPrimitives.ReadUInt16BigEndian(b)) : Need(2)));
		rows.Add(new("int16 LE", b.Length >= 2 ? F(BinaryPrimitives.ReadInt16LittleEndian(b)) : Need(2)));
		rows.Add(new("int16 BE", b.Length >= 2 ? F(BinaryPrimitives.ReadInt16BigEndian(b)) : Need(2)));
		rows.Add(new("uint32 LE", b.Length >= 4 ? F(BinaryPrimitives.ReadUInt32LittleEndian(b)) : Need(4)));
		rows.Add(new("uint32 BE", b.Length >= 4 ? F(BinaryPrimitives.ReadUInt32BigEndian(b)) : Need(4)));
		rows.Add(new("int32 LE", b.Length >= 4 ? F(BinaryPrimitives.ReadInt32LittleEndian(b)) : Need(4)));
		rows.Add(new("int32 BE", b.Length >= 4 ? F(BinaryPrimitives.ReadInt32BigEndian(b)) : Need(4)));
		rows.Add(new("uint64 LE", b.Length >= 8 ? F(BinaryPrimitives.ReadUInt64LittleEndian(b)) : Need(8)));
		rows.Add(new("uint64 BE", b.Length >= 8 ? F(BinaryPrimitives.ReadUInt64BigEndian(b)) : Need(8)));
		rows.Add(new("int64 LE", b.Length >= 8 ? F(BinaryPrimitives.ReadInt64LittleEndian(b)) : Need(8)));
		rows.Add(new("int64 BE", b.Length >= 8 ? F(BinaryPrimitives.ReadInt64BigEndian(b)) : Need(8)));
		rows.Add(new("float LE", b.Length >= 4 ? F(BinaryPrimitives.ReadSingleLittleEndian(b)) : Need(4)));
		rows.Add(new("float BE", b.Length >= 4 ? F(BinaryPrimitives.ReadSingleBigEndian(b)) : Need(4)));
		rows.Add(new("double LE", b.Length >= 8 ? F(BinaryPrimitives.ReadDoubleLittleEndian(b)) : Need(8)));
		rows.Add(new("double BE", b.Length >= 8 ? F(BinaryPrimitives.ReadDoubleBigEndian(b)) : Need(8)));
		var bits = new StringBuilder();
		for (var i = 0; i < Math.Min(4, b.Length); i++)
			bits.Append(i == 0 ? "" : " ").Append(Bits(b[i]));
		rows.Add(new("bits", bits.ToString()));
		var text = b[..Math.Min(TextBytes, b.Length)];
		foreach (var encoding in HexEncodings.All)
			rows.Add(new(HexEncodings.Name(encoding), HexEncodings.Printable(HexEncodings.Decode(encoding, text))));
		if (table is not null)
			rows.Add(new($"table {table.Name}", HexEncodings.Printable(table.Decode(text))));
		return rows;
	}

	public static string? Value(IReadOnlyList<HexInspectRow> rows, string name)
	{
		foreach (var row in rows)
		{
			if (row.Name == name)
				return row.Value;
		}
		return null;
	}
}
