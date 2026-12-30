using Is2l.Host;
using Isleep2late.Files.Services.Plugins;

namespace Isleep2late.Files.FrameProof;

internal static partial class PanelProof
{
	private static void Places(Action<bool, string> check)
	{
		var line = "";
		bool Rests()
		{
			(double Top, double Height, double From, double Room, double? To)[] cases =
			[
				(100, 40, 0, 500, null), (0, 500, 0, 500, null), (460, 40, 0, 500, null), (100.4, 40, 101, 500, null),
				(480, 40, 0, 500, 480), (100, 40, 300, 500, 100), (100, 900, 0, 500, 100), (-3, 40, 300, 500, 0), (20, 40, 0, 0, 20),
			];
			var got = cases.Select(c => PanelLook.Reveal(c.Top, c.Height, c.From, c.Room)).ToList();
			line = string.Join(" ", got.Select(g => g?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "stays"));
			return got.SequenceEqual(cases.Select(c => c.To));
		}
		var rests = Rests();
		var real = line;
		check(rests && !Planted("panel-reveal-always", Rests), $"PN89 a panel that asks to show a line moves only when the line is not whole in view, and then its start goes to the top; both heads ask the same rule ({real}) (plant: it always moves, and the check fails)");
	}
}
