using Is2l.Host;

namespace Isleep2late.Files.Services.Plugins;

public static class PanelLook
{
	public static double Points(PanelTextSize size, bool phone) => size switch
	{
		PanelTextSize.Tiny => phone ? 11 : 9,
		PanelTextSize.Small => phone ? 12 : 10,
		PanelTextSize.Title => phone ? 18 : 13,
		PanelTextSize.Large => phone ? 24 : 18,
		_ => phone ? 14 : 11,
	};
}
