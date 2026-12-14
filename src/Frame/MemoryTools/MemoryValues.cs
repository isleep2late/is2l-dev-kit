using System;
using System.Buffers.Binary;
using System.Globalization;

namespace Isleep2late.Files.Services.MemoryTools;

public enum MemoryValueType { U8, U16, U32, F32 }

public enum MemorySearchMode { Exact, Changed, Unchanged, Greater, Less, Increased, Decreased, Unknown }

public static class MemoryValues
{
	public static int Size(MemoryValueType type) => type switch
	{
		MemoryValueType.U8 => 1,
		MemoryValueType.U16 => 2,
		_ => 4,
	};

	public static string Label(MemoryValueType type) => type switch
	{
		MemoryValueType.U8 => "8-bit",
		MemoryValueType.U16 => "16-bit",
		MemoryValueType.U32 => "32-bit",
		_ => "float",
	};

	public static double Decode(ReadOnlySpan<byte> bytes, MemoryValueType type, bool bigEndian) => type switch
	{
		MemoryValueType.U8 => bytes[0],
		MemoryValueType.U16 => bigEndian ? BinaryPrimitives.ReadUInt16BigEndian(bytes) : BinaryPrimitives.ReadUInt16LittleEndian(bytes),
		MemoryValueType.U32 => bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(bytes) : BinaryPrimitives.ReadUInt32LittleEndian(bytes),
		_ => bigEndian ? BinaryPrimitives.ReadSingleBigEndian(bytes) : BinaryPrimitives.ReadSingleLittleEndian(bytes),
	};

	public static byte[] Encode(double value, MemoryValueType type, bool bigEndian)
	{
		var bytes = new byte[Size(type)];
		switch (type)
		{
			case MemoryValueType.U8:
				bytes[0] = unchecked((byte) (long) value);
				break;
			case MemoryValueType.U16:
				if (bigEndian) BinaryPrimitives.WriteUInt16BigEndian(bytes, unchecked((ushort) (long) value));
				else BinaryPrimitives.WriteUInt16LittleEndian(bytes, unchecked((ushort) (long) value));
				break;
			case MemoryValueType.U32:
				if (bigEndian) BinaryPrimitives.WriteUInt32BigEndian(bytes, unchecked((uint) (long) value));
				else BinaryPrimitives.WriteUInt32LittleEndian(bytes, unchecked((uint) (long) value));
				break;
			default:
				if (bigEndian) BinaryPrimitives.WriteSingleBigEndian(bytes, (float) value);
				else BinaryPrimitives.WriteSingleLittleEndian(bytes, (float) value);
				break;
		}
		return bytes;
	}

	public static bool TryParse(string? text, MemoryValueType type, out double value)
	{
		value = 0;
		var t = (text ?? "").Trim();
		if (t.Length == 0)
			return false;
		if (type != MemoryValueType.F32 && t.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
		{
			if (!ulong.TryParse(t[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex))
				return false;
			value = hex;
		}
		else if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
			return false;
		if (type == MemoryValueType.F32)
			return !double.IsNaN(value);
		var max = type switch { MemoryValueType.U8 => byte.MaxValue, MemoryValueType.U16 => ushort.MaxValue, _ => (double) uint.MaxValue };
		return value >= -max / 2 - 1 && value <= max && value == Math.Floor(value);
	}

	public static bool TryParseAddress(string? text, out ulong address)
	{
		var t = (text ?? "").Trim();
		if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
			t = t[2..];
		t = t.Replace("_", "").Replace(" ", "");
		return ulong.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out address);
	}

	public static string Format(double value, MemoryValueType type) => type == MemoryValueType.F32
		? value.ToString("G7", CultureInfo.InvariantCulture)
		: $"{(ulong) value} (0x{(ulong) value:X})";

	public static bool Matches(MemorySearchMode mode, double now, double before, double target, bool hasBefore) => mode switch
	{
		MemorySearchMode.Exact => now == target,
		MemorySearchMode.Greater => hasBefore && double.IsNaN(target) ? now > before : now > target,
		MemorySearchMode.Less => hasBefore && double.IsNaN(target) ? now < before : now < target,
		MemorySearchMode.Changed => hasBefore && now != before,
		MemorySearchMode.Unchanged => hasBefore && now == before,
		MemorySearchMode.Increased => hasBefore && now > before,
		MemorySearchMode.Decreased => hasBefore && now < before,
		_ => true,
	};
}
