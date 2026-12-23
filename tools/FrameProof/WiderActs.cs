using Is2l.Host;
using Isleep2late.Files.Services;
using Isleep2late.Files.Services.Plugins;

namespace Isleep2late.Files.FrameProof;

internal static partial class PanelProof
{
	private static string Told(PanelAct a) => a.Kind switch { PanelActKind.Down => "down ", PanelActKind.Up => "up ", _ => "" } + a.Id + (a.Text is { } text ? "=" + text : "");

	private static void Holds(Action<bool, string> check)
	{
		var line = "";
		var (there, on, open, over) = (true, true, true, false);
		PanelNode[] Tree() =>
		[
			new PanelNode("name", PanelNodeKind.Entry) { Value = "" },
			new PanelNode("fold", PanelNodeKind.Fold) { Text = "Fold", On = open, Children = there ? [new PanelNode("hold", PanelNodeKind.Hold) { Text = "Hold", Enabled = on, Overlaps = over }] : [] },
			new PanelNode("slow", PanelNodeKind.Button) { Text = "Slow" },
		];
		string Scene(Action<Desk, List<string>> play, List<long>? times = null)
		{
			(there, on, open, over) = (true, true, true, false);
			var said = new List<string>();
			var desk = new Desk(Tree)
			{
				Does = a =>
				{
					said.Add(Told(a));
					times?.Add(a.At);
				},
			};
			desk.Drawer.NextAction();
			play(desk, said);
			return string.Join(", ", said);
		}

		bool Let()
		{
			var times = new List<long>();
			var tap = Scene((d, _) =>
			{
				d.Drawer.Clock = 1000;
				var first = d.Drawer.Pressed("hold");
				var again = d.Drawer.Pressed("hold");
				d.Drawer.Clock = 3000;
				d.Drawer.Released("hold");
				d.Drawer.Released("hold");
				times.Add(first && !again ? 1 : 0);
			}, times);
			var gone = Scene((d, said) =>
			{
				d.Drawer.Pressed("hold");
				there = false;
				d.Surface.DrawNow();
				said.Add("then");
				d.Drawer.Released("hold");
			});
			var off = Scene((d, said) =>
			{
				d.Drawer.Pressed("hold");
				on = false;
				d.Surface.DrawNow();
				said.Add("then");
				d.Drawer.Released("hold");
			});
			var folded = Scene((d, said) =>
			{
				d.Drawer.Pressed("hold");
				open = false;
				d.Surface.DrawNow();
				said.Add("then");
				d.Drawer.Released("hold");
			});
			var stamp = new List<long>();
			var before = System.Diagnostics.Stopwatch.GetTimestamp();
			var hidden = Scene((d, said) =>
			{
				d.Drawer.Pressed("hold");
				d.Surface.Visible = false;
				said.Add("then");
				d.Drawer.Released("hold");
				d.Surface.Visible = true;
			}, stamp);
			var closed = Scene((d, said) =>
			{
				d.Drawer.Pressed("hold");
				d.Surface.Dispose();
				said.Add("then");
				d.Drawer.Released("hold");
			});
			var owed = Scene((d, said) =>
			{
				d.Drawer.Pressed("hold");
				var gate = d.Slow("slow");
				d.Drawer.NextAction();
				d.Drawer.Press("slow");
				d.Drawer.Released("hold");
				said.Add("then");
				d.Surface.Dispose();
				gate.SetResult();
			});
			var notes = new List<string>();
			Wide? wide = null;
			wide = new Wide(() => [new PanelNode("hold", PanelNodeKind.Hold) { Text = "Hold" }], a =>
			{
				wide!.Notes.Add(Told(a));
				return Task.CompletedTask;
			});
			var drawer = new FakeDrawer();
			var surface = PanelSurface.Of(new Provider((_, _) => wide), new PanelHead("desktop", new NoAsk(), work => work()), drawer.Draw);
			drawer.Act = act => _ = surface.ActAsync(act, drawer.Action);
			surface.DrawNow();
			drawer.Pressed("hold");
			surface.Dispose();
			var order = string.Join(", ", wide.Notes.Where(n => n != "view").SkipWhile(n => n != "down hold"));
			var print = PanelTree.Print([new PanelNode("hold", PanelNodeKind.Hold) { Text = "Hold", Subtitle = "while it is held" }]).TrimEnd('\n');
			line = $"let go: {tap} at {string.Join(" ", times)}; gone: {gone}; disabled: {off}; folded: {folded}; hidden: {hidden}; closed: {closed}; closed with the up waiting: {owed}; before the screen ends: {order}; {print}";
			return tap == "down hold, up hold" && times.SequenceEqual([1000L, 3000L, 1L])
				&& gone == "down hold, up hold, then" && off == "down hold, up hold, then" && folded == "down hold, up hold, then"
				&& hidden == "down hold, up hold, then" && stamp.Count == 2 && stamp[1] >= before
				&& closed == "down hold, up hold, then" && owed == "down hold, slow, then, up hold"
				&& order == "down hold, up hold, hidden, closed"
				&& print == "Hold hold \"Hold\" under \"while it is held\"";
		}
		var let = Let();
		var real = line;
		check(let && !Planted("panel-hold-stuck", Let), $"PN82 a hold button tells when it is pressed and when it is let go, once each; the let-go is told also when the button goes away, is disabled or folded away while it is held, when the screen is hidden and when it closes, before the screen is told that it is hidden and ends ({real}) (plant: a hold that the user did not let go by hand is never told as let go, and the check fails)");

		bool Turns()
		{
			var busy = Scene((d, said) =>
			{
				var gate = d.Slow("slow");
				d.Drawer.Press("slow");
				d.Drawer.NextAction();
				d.Drawer.Pressed("hold");
				d.Drawer.Released("hold");
				said.Add("then");
				gate.SetResult();
			});
			var running = Scene((d, said) =>
			{
				var gate = d.Slow("hold");
				d.Drawer.Pressed("hold");
				d.Gates.Remove("hold");
				d.Drawer.Released("hold");
				said.Add("then");
				gate.SetResult();
			});
			var other = Scene((d, said) =>
			{
				d.Drawer.Pressed("hold");
				var gate = d.Slow("slow");
				d.Drawer.NextAction();
				d.Drawer.Press("slow");
				d.Drawer.Released("hold");
				said.Add("then");
				gate.SetResult();
			});
			var beside = Scene((d, said) =>
			{
				over = true;
				d.Surface.DrawNow();
				d.Drawer.Pressed("hold");
				var gate = d.Slow("slow");
				d.Drawer.NextAction();
				d.Drawer.Press("slow");
				d.Drawer.Released("hold");
				said.Add("then");
				gate.SetResult();
			});
			var typed = Scene((d, said) =>
			{
				var gate = d.Slow("name");
				d.Drawer.Type("name", "ab");
				d.Drawer.Pressed("hold");
				d.Drawer.Released("hold");
				said.Add("then");
				gate.SetResult();
			});
			var twice = Scene((d, said) =>
			{
				d.Drawer.Pressed("hold");
				d.Drawer.Released("hold");
				d.Drawer.NextAction();
				d.Drawer.Pressed("hold");
				d.Surface.Visible = false;
				d.Surface.Visible = true;
				d.Drawer.Released("hold");
				d.Drawer.NextAction();
				d.Drawer.Pressed("hold");
				d.Drawer.Released("hold");
			});
			line = $"pressed while another act runs: {busy}; let go while its own press is still told: {running}; let go while another act runs: {other}; the same with a button that overlaps: {beside}; typed text first: {typed}; three holds, the second hidden: {twice}";
			return busy == "slow, then" && running == "down hold, then, up hold" && other == "down hold, slow, then, up hold" && beside == "down hold, slow, up hold, then"
				&& typed == "name=ab, then, down hold, up hold" && twice == "down hold, up hold, down hold, up hold, down hold, up hold";
		}
		var turns = Turns();
		real = line;
		check(turns && !Planted("panel-hold-early", Turns), $"PN83 a hold keeps to the order of what the user did: a press that was not told has no let-go, a let-go waits for its own press and for an act that is running unless the button overlaps, and what was typed is told first ({real}) (plant: a let-go is told while another act runs, and the check fails)");
	}
}
