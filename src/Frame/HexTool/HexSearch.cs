using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Isleep2late.Files.Services.HexTool;

public enum HexSearchMode
{
	Text,
	Hex,
	Regex,
}

public sealed record HexQuery(HexSearchMode Mode, string Pattern)
{
	public HexTextEncoding Encoding { get; init; } = HexTextEncoding.Utf8;

	public bool IgnoreCase { get; init; }

	public HexTable? Table { get; init; }

	public bool RegexOnText { get; init; }

	public string? Replacement { get; init; }
}

public readonly record struct HexMatch(long Offset, int Length, byte[]? Replacement)
{
	public string? Refused { get; init; }
}

public abstract class HexMatcher
{
	public const int ChunkBytes = 1 << 20;
	public const int RegexOverlap = 1 << 16;
	public const int RegexContext = 1 << 16;
	public const int HighByteBase = 0xE000;
	public static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(10);

	public abstract string Describe { get; }

	public abstract IEnumerable<HexMatch> Find(IHexSource source, CancellationToken cancel = default);

	public static HexMatcher? Compile(HexQuery query, out string? error)
	{
		error = null;
		if (string.IsNullOrEmpty(query.Pattern))
		{
			error = "Type something to find.";
			return null;
		}
		switch (query.Mode)
		{
			case HexSearchMode.Hex:
			{
				if (!TryParseHex(query.Pattern, true, out var value, out var mask, out error))
					return null;
				if (mask.All(m => m == 0))
				{
					error = "The pattern needs at least one byte that is not ??.";
					return null;
				}
				byte[]? replacement = null;
				if (query.Replacement is { } hex)
				{
					if (hex.Trim().Length == 0)
						replacement = [];
					else if (!TryParseHex(hex, false, out replacement, out _, out error))
					{
						error = "Replacement: " + error;
						return null;
					}
				}
				return new LiteralMatcher(value, mask, null, Enumerable.Range(0, value.Length + 1).ToArray(), replacement, $"hex {FormatHex(value, mask)}");
			}
			case HexSearchMode.Text:
			{
				if (!TryEncodeText(query, query.Pattern, out var bytes, out error))
					return null;
				if (bytes.Length == 0)
				{
					error = "That text has no bytes in this encoding.";
					return null;
				}
				byte[]? replacement = null;
				if (query.Replacement is { } text && !TryEncodeText(query, text, out replacement, out error))
				{
					error = "Replacement: " + error;
					return null;
				}
				var name = query.Table is { } t ? $"table {t.Name}" : HexEncodings.Name(query.Encoding);
				if (!query.IgnoreCase || query.Table is not null)
					return new LiteralMatcher(bytes, Filled(bytes.Length), null, [0, bytes.Length], replacement, $"text \"{query.Pattern}\" as {name}");
				return FoldedText(query, replacement, name);
			}
			default:
				return RegexMatcher.Create(query, out error);
		}
	}

	private static byte[] Filled(int length)
	{
		var mask = new byte[length];
		Array.Fill(mask, (byte)0xFF);
		return mask;
	}

	private static bool TryEncodeText(HexQuery query, string text, out byte[] bytes, out string? error) =>
		query.Table is { } table ? table.TryEncode(text, out bytes, out error) : HexEncodings.TryEncode(query.Encoding, text, out bytes, out error);

	private static HexMatcher? FoldedText(HexQuery query, byte[]? replacement, string name)
	{
		var value = new List<byte>();
		var alt = new List<byte>();
		var groups = new List<int> { 0 };
		var enumerator = StringInfo.GetTextElementEnumerator(query.Pattern);
		while (enumerator.MoveNext())
		{
			var element = (string)enumerator.Current;
			var lower = element.ToLowerInvariant();
			var upper = element.ToUpperInvariant();
			HexEncodings.TryEncode(query.Encoding, lower, out var a, out _);
			if (!HexEncodings.TryEncode(query.Encoding, upper, out var b, out _) || b.Length != a.Length)
				b = a;
			if (!HexEncodings.TryEncode(query.Encoding, element, out var exact, out _))
				return null;
			if (a.Length != exact.Length)
				a = b = exact;
			value.AddRange(a);
			alt.AddRange(b);
			groups.Add(value.Count);
		}
		return new LiteralMatcher([.. value], Filled(value.Count), [.. alt], [.. groups], replacement, $"text \"{query.Pattern}\" as {name}, any case");
	}

	public static bool TryParseHex(string text, bool wildcards, out byte[] value, out byte[] mask, out string? error)
	{
		value = [];
		mask = [];
		error = null;
		var digits = new StringBuilder();
		for (var i = 0; i < text.Length; i++)
		{
			var c = text[i];
			if (char.IsWhiteSpace(c) || c is ',' or ':' or '-' or '_')
				continue;
			if (c == '0' && i + 1 < text.Length && text[i + 1] is 'x' or 'X' && digits.Length % 2 == 0)
			{
				i++;
				continue;
			}
			if (Uri.IsHexDigit(c) || (wildcards && c == '?'))
			{
				digits.Append(c);
				continue;
			}
			error = wildcards
				? $"\"{c}\" is not a hex digit or ?. Write bytes like 4D 5A ?? 00."
				: $"\"{c}\" is not a hex digit. Write bytes like 4D 5A 00.";
			return false;
		}
		if (digits.Length == 0)
		{
			error = "Type bytes in hex, like 4D 5A.";
			return false;
		}
		if (digits.Length % 2 != 0)
		{
			error = "Every byte needs two hex digits; one digit is left over.";
			return false;
		}
		value = new byte[digits.Length / 2];
		mask = new byte[value.Length];
		for (var i = 0; i < value.Length; i++)
		{
			for (var n = 0; n < 2; n++)
			{
				var c = digits[i * 2 + n];
				var shift = n == 0 ? 4 : 0;
				if (c == '?')
					continue;
				value[i] |= (byte)(Convert.ToInt32(c.ToString(), 16) << shift);
				mask[i] |= (byte)(0xF << shift);
			}
		}
		return true;
	}

	public static string FormatHex(ReadOnlySpan<byte> value, ReadOnlySpan<byte> mask)
	{
		var sb = new StringBuilder(value.Length * 3);
		for (var i = 0; i < value.Length; i++)
		{
			if (i > 0)
				sb.Append(' ');
			sb.Append((mask[i] & 0xF0) == 0 ? '?' : "0123456789ABCDEF"[value[i] >> 4]);
			sb.Append((mask[i] & 0x0F) == 0 ? '?' : "0123456789ABCDEF"[value[i] & 0xF]);
		}
		return sb.ToString();
	}

	public static string FormatHex(ReadOnlySpan<byte> value)
	{
		var sb = new StringBuilder(value.Length * 3);
		for (var i = 0; i < value.Length; i++)
		{
			if (i > 0)
				sb.Append(' ');
			sb.Append(value[i].ToString("X2", CultureInfo.InvariantCulture));
		}
		return sb.ToString();
	}

	private sealed class LiteralMatcher(byte[] value, byte[] mask, byte[]? alt, int[] groups, byte[]? replacement, string describe) : HexMatcher
	{
		private readonly bool exact = alt is null && mask.All(m => m == 0xFF);
		private readonly int anchor = Array.FindIndex(mask, m => m == 0xFF);

		public override string Describe => describe;

		private bool At(ReadOnlySpan<byte> data, int p)
		{
			if (exact)
				return data.Slice(p, value.Length).SequenceEqual(value);
			for (var g = 0; g + 1 < groups.Length; g++)
			{
				int s = groups[g], e = groups[g + 1];
				var ok = true;
				for (var i = s; i < e && ok; i++)
					ok = (data[p + i] & mask[i]) == value[i];
				if (ok)
					continue;
				if (alt is null || !data.Slice(p + s, e - s).SequenceEqual(alt.AsSpan(s, e - s)))
					return false;
			}
			return true;
		}

		private int Next(ReadOnlySpan<byte> data, int from, int last)
		{
			if (anchor < 0)
				return from <= last ? from : -1;
			if (from > last)
				return -1;
			var window = data.Slice(from + anchor, last - from + 1);
			var hit = alt is null || alt[anchor] == value[anchor] ? window.IndexOf(value[anchor]) : window.IndexOfAny(value[anchor], alt[anchor]);
			return hit < 0 ? -1 : from + hit;
		}

		public override IEnumerable<HexMatch> Find(IHexSource source, CancellationToken cancel = default)
		{
			var size = value.Length;
			var total = source.Length;
			if (total < size)
				yield break;
			var buffer = new byte[Math.Max(ChunkBytes, size * 2)];
			long position = 0;
			var kept = 0;
			long floor = 0;
			var hits = new List<int>();
			while (position + kept < total || kept >= size)
			{
				cancel.ThrowIfCancellationRequested();
				var read = source.Read(position + kept, buffer.AsSpan(kept));
				var have = kept + read;
				if (have < size)
					yield break;
				hits.Clear();
				Scan(buffer.AsSpan(0, have), position, floor, hits);
				foreach (var p in hits)
				{
					floor = position + p + size;
					yield return new HexMatch(position + p, size, replacement);
				}
				if (read == 0)
					yield break;
				var keep = Math.Min(size - 1, have);
				buffer.AsSpan(have - keep, keep).CopyTo(buffer);
				position += have - keep;
				kept = keep;
				if (position + kept >= total)
					yield break;
			}
		}

		private void Scan(ReadOnlySpan<byte> data, long position, long floor, List<int> hits)
		{
			var last = data.Length - value.Length;
			var p = (int)Math.Max(0, floor - position);
			while (p <= last)
			{
				p = Next(data, p, last);
				if (p < 0)
					return;
				if (At(data, p))
				{
					hits.Add(p);
					p += value.Length;
				}
				else
					p++;
			}
		}
	}

	private sealed class RegexMatcher : HexMatcher
	{
		private readonly Regex regex;
		private readonly Encoding? text;
		private readonly Encoding? strict;
		private readonly string encodingName;
		private readonly string? template;
		private readonly bool fromMatch;
		private readonly string describe;

		private RegexMatcher(Regex regex, HexTextEncoding? encoding, string? template, string describe)
		{
			this.regex = regex;
			text = encoding is { } e ? HexEncodings.Lenient(e) : null;
			strict = encoding is { } s ? HexEncodings.Strict(s) : null;
			encodingName = encoding is { } n ? HexEncodings.Name(n) : "bytes";
			this.template = template;
			fromMatch = template is not null && template.Replace("$$", "", StringComparison.Ordinal).Contains('$');
			this.describe = describe;
		}

		public override string Describe => describe;

		public static HexMatcher? Create(HexQuery query, out string? error)
		{
			error = null;
			if (query.RegexOnText && query.Table is not null)
			{
				error = "A regular expression cannot run on table text; use bytes (\\xHH) or one of the encodings.";
				return null;
			}
			Regex regex;
			try
			{
				var options = RegexOptions.CultureInvariant | (query.IgnoreCase ? RegexOptions.IgnoreCase : RegexOptions.None);
				regex = new Regex(query.RegexOnText ? query.Pattern : BytePattern(query.Pattern), options, RegexTimeout);
			}
			catch (ArgumentException ex)
			{
				error = $"The regular expression is not valid: {ex.Message}";
				return null;
			}
			var template = query.Replacement;
			if (template is not null && !query.RegexOnText)
			{
				template = Unescape(template, out error);
				if (template is null)
					return null;
			}
			var what = query.RegexOnText ? $"regex /{query.Pattern}/ on {HexEncodings.Name(query.Encoding)} text" : $"regex /{query.Pattern}/ on bytes";
			return new RegexMatcher(regex, query.RegexOnText ? query.Encoding : null, template, what + (query.IgnoreCase ? ", any case" : ""));
		}

		private static bool Hex(string pattern, int at, int count)
		{
			if (at + count > pattern.Length)
				return false;
			for (var i = 0; i < count; i++)
			{
				if (!Uri.IsHexDigit(pattern[at + i]))
					return false;
			}
			return true;
		}

		private static string BytePattern(string pattern)
		{
			var sb = new StringBuilder(pattern.Length + 16);
			for (var i = 0; i < pattern.Length; i++)
			{
				var c = pattern[i];
				if (c != '\\' || i + 1 >= pattern.Length)
				{
					sb.Append(c is >= (char)0x80 and <= (char)0xFF ? (char)(HighByteBase + c) : c);
					continue;
				}
				var n = pattern[i + 1];
				var digits = n == 'x' ? 2 : n == 'u' ? 4 : 0;
				if (digits > 0 && Hex(pattern, i + 2, digits))
				{
					var value = Convert.ToInt32(pattern.Substring(i + 2, digits), 16);
					if (value is >= 0x80 and <= 0xFF)
						sb.Append("\\u").Append((HighByteBase + value).ToString("X4", CultureInfo.InvariantCulture));
					else
						sb.Append(pattern, i, digits + 2);
					i += digits + 1;
					continue;
				}
				sb.Append(c).Append(n);
				i++;
			}
			return sb.ToString();
		}

		private static string? Unescape(string template, out string? error)
		{
			error = null;
			var sb = new StringBuilder(template.Length);
			for (var i = 0; i < template.Length; i++)
			{
				var c = template[i];
				if (c > 0xFF)
				{
					error = $"Replacement: \"{c}\" is not one byte. On bytes, write it as \\xHH, or tick \"regex on text\".";
					return null;
				}
				if (c != '\\' || i + 1 >= template.Length)
				{
					sb.Append(c);
					continue;
				}
				var n = template[++i];
				if (n == 'x' && i + 2 < template.Length && byte.TryParse(template.AsSpan(i + 1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var b))
				{
					sb.Append(b == '$' ? "$$" : ((char)b).ToString());
					i += 2;
					continue;
				}
				sb.Append(n switch { 'n' => '\n', 'r' => '\r', 't' => '\t', '0' => '\0', '\\' => '\\', _ => n });
			}
			return sb.ToString();
		}

		private HexMatch Make(Match match, long start, long end, IHexSource source)
		{
			var length = (int)(end - start);
			if (template is null)
				return new HexMatch(start, length, null);
			var result = match.Result(template);
			if (text is null || strict is null)
			{
				var bytes = new byte[result.Length];
				for (var i = 0; i < bytes.Length; i++)
					bytes[i] = (byte)(result[i] >= HighByteBase ? result[i] - HighByteBase : result[i]);
				return new HexMatch(start, length, bytes);
			}
			byte[] encoded;
			try
			{
				encoded = strict.GetBytes(result);
			}
			catch (EncoderFallbackException ex)
			{
				return new HexMatch(start, length, text.GetBytes(result)) { Refused = $"{encodingName} has no bytes for the character at position {ex.Index + 1} of the replacement" };
			}
			if (fromMatch)
			{
				var original = new byte[length];
				var read = source.Read(start, original);
				byte[]? again = null;
				try
				{
					again = strict.GetBytes(match.Value);
				}
				catch (EncoderFallbackException)
				{
				}
				if (again is null || read != length || !again.AsSpan().SequenceEqual(original))
					return new HexMatch(start, length, encoded) { Refused = $"the match holds bytes that are not {encodingName} text, and a replacement built from the match would change them" };
			}
			return new HexMatch(start, length, encoded);
		}

		public override IEnumerable<HexMatch> Find(IHexSource source, CancellationToken cancel = default)
		{
			var total = source.Length;
			var buffer = new byte[ChunkBytes];
			var mapped = text is null ? new char[ChunkBytes] : [];
			var chars = new StringBuilder();
			var offsets = new List<long>();
			var decoder = text?.GetDecoder();
			var one = new char[8];
			long position = 0;
			long pending = 0;
			long floor = 0;
			var scan = 0;
			while (position < total)
			{
				cancel.ThrowIfCancellationRequested();
				var read = source.Read(position, buffer);
				if (read == 0)
					break;
				if (decoder is null)
				{
					for (var i = 0; i < read; i++)
					{
						mapped[i] = (char)(buffer[i] < 0x80 ? buffer[i] : HighByteBase + buffer[i]);
						offsets.Add(position + i);
					}
					chars.Append(mapped, 0, read);
					pending = position + read;
				}
				else
				{
					for (var i = 0; i < read; i++)
					{
						var made = decoder.GetChars(buffer, i, 1, one, 0, false);
						if (made == 0)
							continue;
						for (var k = 0; k < made; k++)
							offsets.Add(pending);
						if (made >= 2 && !char.IsLowSurrogate(one[made - 1]))
							offsets[^1] = position + i;
						chars.Append(one, 0, made);
						pending = position + i + 1;
					}
				}
				position += read;
				var last = position >= total;
				var all = chars.ToString();
				var limit = last ? all.Length : Math.Max(scan, all.Length - RegexOverlap);
				var resume = limit;
				long End(int index) => index < offsets.Count ? offsets[index] : pending;
				var found = new List<HexMatch>();
				for (var m = regex.Match(all, scan); m.Success; m = m.NextMatch())
				{
					if (m.Index >= limit && !last)
						break;
					if (m.Length == 0)
						continue;
					var start = offsets[m.Index];
					if (start < floor)
						continue;
					var end = End(m.Index + m.Length);
					floor = end;
					resume = Math.Max(resume, m.Index + m.Length);
					found.Add(Make(m, start, end, source));
				}
				foreach (var hit in found)
					yield return hit;
				if (last)
					yield break;
				var drop = Math.Max(0, resume - RegexContext);
				chars.Remove(0, drop);
				offsets.RemoveRange(0, drop);
				scan = resume - drop;
			}
		}
	}
}
