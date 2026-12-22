using System;
using System.Globalization;
using System.Linq;
using Is2l.Host;

namespace Isleep2late.Files.Services.Plugins;

public static class PanelInputs
{
	public const int LeastDelay = 50;

	public const int NudgeDelay = 400;

	private const NumberStyles Plain = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;

	public static bool Fractions(PanelNode node) => node is { Step: null, Min: null, Max: null } || new[] { node.Step, node.Min, node.Max }.Any(v => v is { } n && n != Math.Floor(n));

	public static bool Allows(PanelNode node, string typed) => node.Input switch
	{
		PanelInput.Number => typed.All(c => char.IsAsciiDigit(c) || c == '-' && (PluginHost2.ProofPlant != "panel-minus-swallowed" || node.Min is null or < 0) || c is '.' or ',' && (PluginHost2.ProofPlant != "panel-point-swallowed" || Fractions(node))),
		PanelInput.Hex => typed.All(char.IsAsciiHexDigit),
		PanelInput.Url => !typed.Any(char.IsWhiteSpace),
		_ => true,
	};

	public static int BoxLimit(PanelNode node) => node.Input == PanelInput.Text ? Math.Max(0, node.MaxLength) : 0;

	private static bool Marked(string digits) => digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase);

	private static string Clean(PanelNode node, string text)
	{
		if (node.Input == PanelInput.Text)
			return text;
		if (node.Input != PanelInput.Hex)
			return text.Trim();
		var digits = string.Concat(text.Where(c => !char.IsWhiteSpace(c)));
		return Marked(digits) ? digits[2..] : digits;
	}

	public static bool Takes(PanelNode node, string text, int from, int to, string typed)
	{
		(from, to) = (Math.Clamp(Math.Min(from, to), 0, text.Length), Math.Clamp(Math.Max(from, to), 0, text.Length));
		var next = text[..from] + typed + text[to..];
		if (!Allows(node, typed) && !(node.Input == PanelInput.Hex && Marked(next) && next[2..].All(char.IsAsciiHexDigit)))
			return false;
		return node.MaxLength <= 0 || BoxLimit(node) > 0 || next.Length <= text.Length || Clean(node, next).Length <= node.MaxLength;
	}

	private static string? Digits(PanelNode node, string added)
	{
		if (node.Input != PanelInput.Hex || PluginHost2.ProofPlant == "panel-paste-mark-kept")
			return null;
		var digits = string.Concat(added.Where(c => !char.IsWhiteSpace(c)));
		return digits.Length > 2 && Marked(digits) && digits[2..].All(char.IsAsciiHexDigit) ? digits[2..] : null;
	}

	private static (int Head, int Tail) Around(string was, string now)
	{
		var head = 0;
		while (head < was.Length && head < now.Length && was[head] == now[head])
			head++;
		var tail = 0;
		while (tail < was.Length - head && tail < now.Length - head && was[^(tail + 1)] == now[^(tail + 1)])
			tail++;
		return (head, tail);
	}

	private static (string Text, int Caret)? Plainer(PanelNode node, string was, string now)
	{
		if (node.Input != PanelInput.Hex || was.Length == 0)
			return null;
		var (head, tail) = Around(was, now);
		if (head > 0 && was[head - 1] == '0' && now[head..^tail] is ['x' or 'X', .., '0'])
			(head, tail) = (head - 1, tail + 1);
		return head + tail > 0 && Digits(node, now[head..^tail]) is { } digits ? (now[..head] + digits + now[^tail..], head + digits.Length) : null;
	}

	public static (string Text, int Caret)? Shorter(PanelNode node, string was, string now)
	{
		if (Plainer(node, was, now) is var (plain, at))
			return Shorter(node, was, plain) ?? (plain, at);
		if (node.MaxLength <= 0 || BoxLimit(node) > 0 || now.Length <= node.MaxLength)
			return null;
		if (PluginHost2.ProofPlant == "panel-paste-cut-first")
			return (Cut(node, now), node.MaxLength);
		var whole = Clean(node, now);
		if (whole.Length <= node.MaxLength)
			return (whole, whole.Length);
		var (head, tail) = Around(was, now);
		var added = Clean(node, now[head..^tail]);
		var room = Math.Max(0, node.MaxLength - head - tail);
		if (added.Length > room)
			added = added[..room];
		return (now[..head] + added + now[^tail..], head + added.Length);
	}

	public static (string Text, int Caret) Pasted(PanelNode node, string text, int from, int to, string added)
	{
		(from, to) = (Math.Clamp(Math.Min(from, to), 0, text.Length), Math.Clamp(Math.Max(from, to), 0, text.Length));
		if (to - from < text.Length && Digits(node, added) is { } digits)
			added = digits;
		added = added.ReplaceLineEndings(node.Lines > 1 && PluginHost2.ProofPlant != "panel-paste-lines-joined" ? "\n" : " ");
		var next = text[..from] + added + text[to..];
		return Shorter(node, text, next) ?? (next, from + added.Length);
	}

	public static string? Fit(PanelNode node, string text)
	{
		if (PluginHost2.ProofPlant == "panel-entry-unchecked")
			return text;
		var clean = Clean(node, text);
		return node.Input switch
		{
			PanelInput.Number => Number(node, Cut(node, clean)),
			PanelInput.Hex => !clean.All(char.IsAsciiHexDigit) || clean.Length == 0 && text.Any(c => !char.IsWhiteSpace(c)) ? null : Cut(node, clean),
			_ => Cut(node, clean),
		};
	}

	private static string Cut(PanelNode node, string text)
	{
		if (node.MaxLength <= 0 || text.Length <= node.MaxLength)
			return text;
		var at = node.MaxLength;
		return char.IsHighSurrogate(text[at - 1]) ? text[..(at - 1)] : text[..at];
	}

	private static string? Number(PanelNode node, string text)
	{
		if (text.Length == 0)
			return "";
		if (Fractions(node))
			text = text.Replace(',', '.');
		else if (text.Contains('.'))
			return null;
		if (!decimal.TryParse(text, Plain, CultureInfo.InvariantCulture, out var value))
			return null;
		var held = Hold(node, value);
		return held == value && char.IsAsciiDigit(text[^1]) && (char.IsAsciiDigit(text[0]) || text[0] == '-' && char.IsAsciiDigit(text[1])) ? text : Write(held);
	}

	private static string Write(decimal value) => value.ToString("0.############################", CultureInfo.InvariantCulture);

	private static decimal Of(double value) => value >= (double) decimal.MaxValue ? decimal.MaxValue : value <= (double) decimal.MinValue ? decimal.MinValue : double.IsNaN(value) ? 0 : (decimal) value;

	private static decimal Hold(PanelNode node, decimal value)
	{
		if (node.Max is { } most && value > Of(most))
			value = Of(most);
		if (node.Min is { } least && value < Of(least))
			value = Of(least);
		return value;
	}

	public static string Nudge(PanelNode node, string text, bool up)
	{
		if (!decimal.TryParse(text.Replace(',', '.'), Plain, CultureInfo.InvariantCulture, out var value))
			return Write(Hold(node, 0));
		if (!Fractions(node))
			value = decimal.Truncate(value);
		var step = node.Step is { } s && s > 0 ? Of(s) : 1;
		try
		{
			value = up ? value + step : value - step;
		}
		catch (OverflowException)
		{
		}
		return Write(Hold(node, value));
	}
}
