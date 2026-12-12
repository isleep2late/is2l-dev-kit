using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Isleep2late.Files.Services.HexTool;

public sealed class HexTable
{
	public const int MaxKeyBytes = 8;
	public const string EndText = "[END]";

	private readonly Dictionary<int, Dictionary<ulong, string>> byLength = [];
	private readonly List<(string Text, byte[] Bytes)> byText = [];
	private readonly List<int> lengths = [];

	public string Name { get; }

	public int Count { get; private set; }

	public IReadOnlyList<string> Problems { get; }

	private HexTable(string name, List<string> problems)
	{
		Name = name;
		Problems = problems;
	}

	public static HexTable Load(string path) => FromBytes(Path.GetFileName(path), File.ReadAllBytes(path));

	public static HexTable FromBytes(string name, byte[] bytes)
	{
		string text;
		try
		{
			text = HexEncodings.Strict(HexTextEncoding.Utf8).GetString(bytes);
		}
		catch (DecoderFallbackException)
		{
			text = HexEncodings.Lenient(HexTextEncoding.ShiftJis).GetString(bytes);
		}
		return Parse(name, text);
	}

	public static HexTable Parse(string name, string text)
	{
		var problems = new List<string>();
		var table = new HexTable(name, problems);
		var number = 0;
		foreach (var raw in text.Split('\n'))
		{
			number++;
			var line = raw.TrimEnd('\r').TrimStart('﻿');
			if (line.Trim().Length == 0 || line[0] == '#')
				continue;
			var marker = line[0] is '/' or '*' ? line[0] : '\0';
			var body = marker == '\0' ? line : line[1..];
			var eq = body.IndexOf('=');
			var keyText = (eq < 0 ? body : body[..eq]).Trim();
			var value = eq < 0 ? "" : body[(eq + 1)..];
			if (marker == '/' && value.Length == 0)
				value = EndText;
			if (marker == '*' && value.Length == 0)
				value = "\n";
			if (!TryKey(keyText, out var key))
			{
				problems.Add($"line {number}: \"{keyText}\" is not 1 to {MaxKeyBytes} bytes of hex");
				continue;
			}
			if (value.Length == 0)
			{
				problems.Add($"line {number}: no text after =");
				continue;
			}
			table.Add(key, value);
		}
		table.byText.Sort((a, b) => b.Text.Length != a.Text.Length ? b.Text.Length.CompareTo(a.Text.Length) : string.CompareOrdinal(a.Text, b.Text));
		table.lengths.Sort((a, b) => b.CompareTo(a));
		return table;
	}

	private static bool TryKey(string text, out byte[] key)
	{
		key = [];
		if (text.Length == 0 || text.Length % 2 != 0 || text.Length > MaxKeyBytes * 2)
			return false;
		var bytes = new byte[text.Length / 2];
		for (var i = 0; i < bytes.Length; i++)
		{
			if (!byte.TryParse(text.AsSpan(i * 2, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out bytes[i]))
				return false;
		}
		key = bytes;
		return true;
	}

	private static ulong Pack(ReadOnlySpan<byte> bytes)
	{
		ulong v = 0;
		foreach (var b in bytes)
			v = (v << 8) | b;
		return v;
	}

	private void Add(byte[] key, string value)
	{
		if (!byLength.TryGetValue(key.Length, out var map))
		{
			byLength[key.Length] = map = [];
			lengths.Add(key.Length);
		}
		if (map.TryAdd(Pack(key), value))
			Count++;
		else
			map[Pack(key)] = value;
		if (!byText.Any(e => e.Text == value))
			byText.Add((value, key));
	}

	public string Decode(ReadOnlySpan<byte> bytes)
	{
		var sb = new StringBuilder();
		var i = 0;
		while (i < bytes.Length)
		{
			var took = 0;
			foreach (var length in lengths)
			{
				if (i + length > bytes.Length)
					continue;
				if (byLength[length].TryGetValue(Pack(bytes.Slice(i, length)), out var text))
				{
					sb.Append(text);
					took = length;
					break;
				}
			}
			if (took == 0)
			{
				sb.Append('[').Append(bytes[i].ToString("X2", CultureInfo.InvariantCulture)).Append(']');
				took = 1;
			}
			i += took;
		}
		return sb.ToString();
	}

	public bool TryEncode(string text, out byte[] bytes, out string? error)
	{
		var output = new List<byte>();
		var i = 0;
		while (i < text.Length)
		{
			if (text[i] == '[' && i + 3 < text.Length && text[i + 3] == ']'
				&& byte.TryParse(text.AsSpan(i + 1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var literal)
				&& !byText.Any(e => text.AsSpan(i).StartsWith(e.Text, StringComparison.Ordinal)))
			{
				output.Add(literal);
				i += 4;
				continue;
			}
			var matched = false;
			foreach (var (entry, key) in byText)
			{
				if (text.AsSpan(i).StartsWith(entry, StringComparison.Ordinal))
				{
					output.AddRange(key);
					i += entry.Length;
					matched = true;
					break;
				}
			}
			if (!matched)
			{
				bytes = [];
				error = $"The table {Name} has no bytes for \"{text[i]}\" at position {i + 1} of the text.";
				return false;
			}
		}
		bytes = [.. output];
		error = null;
		return true;
	}
}
