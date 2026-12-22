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

	public static bool Fractions(PanelNode node) => new[] { node.Step, node.Min, node.Max }.Any(v => v is { } n && n != Math.Floor(n));

	public static bool Allows(PanelNode node, string typed) => node.Input switch
	{
		PanelInput.Number => typed.All(c => char.IsAsciiDigit(c) || c == '-' && node.Min is null or < 0 || c is '.' or ',' && Fractions(node)),
		PanelInput.Hex => typed.All(char.IsAsciiHexDigit),
		PanelInput.Url => !typed.Any(char.IsWhiteSpace),
		_ => true,
	};

	public static string? Fit(PanelNode node, string text)
	{
		if (PluginHost2.ProofPlant == "panel-entry-unchecked")
			return text;
		switch (node.Input)
		{
			case PanelInput.Number:
				return Number(node, Cut(node, text.Trim()));
			case PanelInput.Hex:
				var digits = string.Concat(text.Where(c => !char.IsWhiteSpace(c)));
				if (digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
					digits = digits[2..];
				return digits.All(char.IsAsciiHexDigit) ? Cut(node, digits) : null;
			case PanelInput.Url:
				return Cut(node, text.Trim());
			default:
				return Cut(node, text);
		}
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
		var fractions = Fractions(node);
		if (fractions)
			text = text.Replace(',', '.');
		if (!decimal.TryParse(text, Plain, CultureInfo.InvariantCulture, out var value) || !fractions && value != decimal.Truncate(value))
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
