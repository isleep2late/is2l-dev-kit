using System.Linq;
using Is2l.Host;

namespace Isleep2late.Files.Services.Plugins;

public static class PanelLook
{
	public static bool Marked(PanelNode node) => node is { Kind: PanelNodeKind.Heading, Landmark: true };

	public static double Points(PanelNode node, bool phone)
	{
		var points = Points(node.Size, phone);
		return Marked(node) && points is (12 or 14) && PluginHost2.ProofPlant != "panel-landmark-as-header" ? points + 1 : points;
	}

	public const double PaneGap = 10;

	public const double ShortestPane = 240;

	public static double Least(PanelNode pane) => pane.MinWidth > 0 ? pane.MinWidth : pane.Weight > 0 ? 240 : 300;

	public static bool Stacked(PanelNode panes, double width) =>
		PluginHost2.ProofPlant != "panel-panes-squeezed" && width > 0 && width < panes.Children.Sum(Least) + PaneGap * (panes.Children.Count - 1);

	public static double Points(PanelTextSize size, bool phone) => size switch
	{
		PanelTextSize.Tiny => phone ? 11 : 9,
		PanelTextSize.Small => phone ? 12 : 10,
		PanelTextSize.Title => phone ? 18 : 13,
		PanelTextSize.Large => phone ? 24 : 18,
		_ => phone ? 14 : 11,
	};
}
