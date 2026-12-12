using System;
using System.Collections.Generic;
using System.Text;

namespace Isleep2late.Files.Services.HexTool;

public enum HexTextEncoding
{
	Ascii,
	Utf8,
	Utf16Le,
	Utf16Be,
	ShiftJis,
}

public static class HexEncodings
{
	static HexEncodings() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

	public static IReadOnlyList<HexTextEncoding> All { get; } =
		[HexTextEncoding.Ascii, HexTextEncoding.Utf8, HexTextEncoding.Utf16Le, HexTextEncoding.Utf16Be, HexTextEncoding.ShiftJis];

	public static string Name(HexTextEncoding encoding) => encoding switch
	{
		HexTextEncoding.Ascii => "ASCII",
		HexTextEncoding.Utf8 => "UTF-8",
		HexTextEncoding.Utf16Le => "UTF-16 LE",
		HexTextEncoding.Utf16Be => "UTF-16 BE",
		HexTextEncoding.ShiftJis => "Shift-JIS",
		_ => encoding.ToString(),
	};

	public static Encoding Strict(HexTextEncoding encoding) => Make(encoding, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);

	public static Encoding Lenient(HexTextEncoding encoding) => Make(encoding, EncoderFallback.ReplacementFallback, DecoderFallback.ReplacementFallback);

	private static Encoding Make(HexTextEncoding encoding, EncoderFallback encoder, DecoderFallback decoder) => encoding switch
	{
		HexTextEncoding.Ascii => Encoding.GetEncoding("us-ascii", encoder, decoder),
		HexTextEncoding.Utf8 => Encoding.GetEncoding("utf-8", encoder, decoder),
		HexTextEncoding.Utf16Le => Encoding.GetEncoding("utf-16LE", encoder, decoder),
		HexTextEncoding.Utf16Be => Encoding.GetEncoding("utf-16BE", encoder, decoder),
		HexTextEncoding.ShiftJis => Encoding.GetEncoding(932, encoder, decoder),
		_ => throw new ArgumentOutOfRangeException(nameof(encoding)),
	};

	public static bool TryEncode(HexTextEncoding encoding, string text, out byte[] bytes, out string? error)
	{
		try
		{
			bytes = Strict(encoding).GetBytes(text);
			error = null;
			return true;
		}
		catch (EncoderFallbackException ex)
		{
			bytes = [];
			error = $"{Name(encoding)} has no bytes for the character at position {ex.Index + 1} of the text.";
			return false;
		}
	}

	public static string Decode(HexTextEncoding encoding, ReadOnlySpan<byte> bytes) => Lenient(encoding).GetString(bytes);

	public static string Printable(string text)
	{
		var sb = new StringBuilder(text.Length);
		foreach (var c in text)
			sb.Append(char.IsControl(c) ? '.' : c);
		return sb.ToString();
	}

	public static char Cell(byte b) => b is >= 0x20 and < 0x7F ? (char)b : '.';
}
