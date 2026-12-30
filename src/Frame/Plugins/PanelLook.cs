using System;
using System.Linq;
using Is2l.Host;

namespace Isleep2late.Files.Services.Plugins;

public static class PanelLook
{
	public static bool Marked(PanelNode node) => node is { Kind: PanelNodeKind.Heading, Landmark: true };

	public static readonly IReadOnlyList<string> MarkKeys = ["ButtonBorderBrushPointerOver", "ButtonBorderBrushPressed", "ButtonBorderBrushDisabled"];

	public static bool Greyed(PanelNode node) => node is { Kind: PanelNodeKind.Check, Enabled: false } && PluginHost2.ProofPlant != "panel-tick-bright";

	public static double Points(PanelNode node, bool phone)
	{
		var points = Points(node.Size, phone);
		return Marked(node) && points is (12 or 14) && PluginHost2.ProofPlant != "panel-landmark-as-header" ? points + 1 : points;
	}

	public static double? Reveal(double top, double height, double from, double room) =>
		top >= from - 1 && top + height <= from + room + 1 && PluginHost2.ProofPlant != "panel-reveal-always" ? null : Math.Max(0, top);

	public const double PaneGap = 10;

	public const double ShortestPane = 240;

	public static double Least(PanelNode pane) => pane.MinWidth > 0 ? pane.MinWidth : pane.Weight > 0 ? 240 : 300;

	public static bool Stacked(PanelNode panes, double width) =>
		PluginHost2.ProofPlant != "panel-panes-squeezed" && width > 0 && width < panes.Children.Sum(Least) + PaneGap * (panes.Children.Count - 1);

	public static (double Width, double Height) Picture(PanelNode node, double wide, double high)
	{
		var (width, height) = (Math.Max(0, node.Width), Math.Max(0, node.Height));
		if (width > 0 && height > 0 || wide <= 0 || high <= 0)
			return (width, height);
		if (width > 0)
			return (width, width * high / wide);
		if (height > 0)
			return (height * wide / high, height);
		return (wide, high);
	}

	public static (string Fill, string Edge)? Tone(PanelTone tone) => PluginHost2.ProofPlant == "panel-tone-plain" ? null : tone switch
	{
		PanelTone.Accent => ("#2B1B17", "#E4572E"),
		PanelTone.Good => ("#13251F", "#2FA36B"),
		PanelTone.Warn => ("#2A2414", "#E4B02E"),
		PanelTone.Danger => ("#2C1518", "#C8434B"),
		_ => null,
	};

	public static bool Framed(PanelNode node) => node is { Kind: PanelNodeKind.Group, Framed: true } && PluginHost2.ProofPlant != "panel-frame-undrawn";

	public static string? Under(PanelNode node) => node is { Kind: PanelNodeKind.Button or PanelNodeKind.Hold, Subtitle.Length: > 0 } ? node.Subtitle : null;

	public static (double Points, double Across, double Down, double Least) PhoneButton(PanelNode node) => node switch
	{
		{ Size: PanelTextSize.Tiny, Weight: > 0 } when PluginHost2.ProofPlant != "panel-narrow-button-wide" => (10, 2, 4, 44),
		{ Size: PanelTextSize.Tiny or PanelTextSize.Small } => (12, 10, 4, 34),
		_ => (14, 14, 8, 44),
	};

	public static bool Sharp(double shown, double natural) => natural > 0 && shown >= natural * 2;

	public static double Points(PanelTextSize size, bool phone) => size switch
	{
		PanelTextSize.Tiny => phone ? 11 : 9,
		PanelTextSize.Small => phone ? 12 : 10,
		PanelTextSize.Title => phone ? 18 : 13,
		PanelTextSize.Large => phone ? 24 : 18,
		_ => phone ? 14 : 11,
	};
}
