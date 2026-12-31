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

		bool Frames()
		{
			static PanelNode[] Tree(bool framed, string text) => [new("group", PanelNodeKind.Group) { Framed = framed, Children = [Text("one") with { Text = text }, Text("two")] }, Text("after") with { Framed = framed }];
			var drawer = new FakeDrawer();
			drawer.Draw(Tree(false, "a"));
			var (plain, after) = (drawer.ViewOf("group"), drawer.ViewOf("after"));
			drawer.Draw(Tree(true, "a"));
			var (framed, one) = (drawer.ViewOf("group"), drawer.ViewOf("one"));
			drawer.Draw(Tree(true, "b"));
			var kept = ReferenceEquals(framed, drawer.ViewOf("group")) && ReferenceEquals(one, drawer.ViewOf("one")) && one!.Text == "b";
			drawer.Draw(Tree(false, "b"));
			var back = !ReferenceEquals(framed, drawer.ViewOf("group"));
			var print = PanelTree.Print(Tree(true, "a"));
			line = $"another view {!ReferenceEquals(plain, framed)}, back {back}, kept while framed {kept}, the text beside it kept {ReferenceEquals(after, drawer.ViewOf("after"))}; {print.Split('\n')[0]}";
			return !ReferenceEquals(plain, framed) && back && kept && ReferenceEquals(after, drawer.ViewOf("after")) && print.StartsWith("Group group framed\n", StringComparison.Ordinal) && PanelTree.Print(Tree(false, "a")) == Earlier(Tree(false, "a"));
		}
		var frames = Frames();
		real = line;
		check(frames && !Planted("panel-frame-undrawn", Frames), $"PN90 a group of rows can have a frame: with it and without it the group is another view, what is inside is kept while the frame stays, and it is printed only when it is set ({real}) (plant: the frame is not looked at, and the check fails)");

		bool Closes()
		{
			string Run(params string[] steps)
			{
				var (up, shut) = (false, 0);
				var end = new PanelPageEnd(() =>
				{
					if (up)
						shut++;
					up = false;
				});
				foreach (var step in steps)
				{
					if (step == "end")
						end.End();
					else
					{
						up = true;
						end.Opened();
					}
				}
				return $"{(up ? "open" : "closed")} {shut}";
			}
			line = $"never ended {Run("up")}; ended later {Run("up", "end")}; ended before it was up {Run("end", "up")}; ended on both sides {Run("end", "end", "up", "end")}";
			return line == "never ended open 0; ended later closed 1; ended before it was up closed 1; ended on both sides closed 1";
		}
		var closes = Closes();
		real = line;
		check(closes && !Planted("panel-page-left-open", Closes), $"PN91 a page of a panel whose opener ends before the page is up is closed as soon as it is up, and one that is up is closed at once ({real}) (plant: an end that comes too early is lost, and the check fails)");

		bool Narrow()
		{
			(double, double, double, double) Face(PanelTextSize size, double weight) => PanelLook.PhoneButton(new PanelNode("b", PanelNodeKind.Button) { Size = size, Weight = weight });
			var (cell, alone, small, body) = (Face(PanelTextSize.Tiny, 1), Face(PanelTextSize.Tiny, 0), Face(PanelTextSize.Small, 1), Face(PanelTextSize.Body, 1));
			line = $"tiny in a shared row {cell}; tiny alone {alone}; small {small}; body {body}";
			return cell == (10, 2, 4, 44) && alone == (12, 10, 4, 34) && small == alone && body == (14, 14, 8, 44);
		}
		var narrow = Narrow();
		real = line;
		check(narrow && !Planted("panel-narrow-button-wide", Narrow), $"PN92 on a phone a Tiny button that shares its row by weight has a narrow edge and stays high enough for a finger, and every other button looks as before ({real}) (plant: it gets the wide edge, and the check fails)");
	}
}
