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
	}
}
