using Is2l.Host;
using Isleep2late.Files.Services;
using Isleep2late.Files.Services.Plugins;
using Isleep2late.Plugins;

namespace Isleep2late.Files.FrameProof;

internal static partial class PanelProof
{
	private sealed class OldAsk : IPanelAsk
	{
		public readonly List<string> Said = [];

		public Task<bool> Confirm(string title, string text, string yes, string no) => Task.FromResult(false);

		public Task<string?> Prompt(string title, string text, string initial) => Task.FromResult<string?>(null);

		public Task<IReadOnlyList<IPanelFile>> PickFiles(string title, IReadOnlyList<string> patterns, bool many) => Task.FromResult<IReadOnlyList<IPanelFile>>([]);

		public Task<string?> PickFolder(string title) => Task.FromResult<string?>(null);

		public void Status(string line) => Said.Add(line);
	}

	private sealed class Wide(Func<IReadOnlyList<PanelNode>> view, Func<PanelAct, Task>? act = null) : IPanelScreen
	{
		public readonly List<string> Notes = [];
		public Func<Task<bool>>? Guard;

		public IReadOnlyList<PanelNode> View()
		{
			if (Notes.Count == 0 || Notes[^1] != "view")
				Notes.Add("view");
			return view();
		}

		public Task ActAsync(PanelAct a, CancellationToken token) => act?.Invoke(a) ?? Task.CompletedTask;

		public Task<bool> MayClose(CancellationToken token) => Guard?.Invoke() ?? Task.FromResult(true);

		public void Shown(bool shown) => Notes.Add(shown ? "shown" : "hidden");

		public void Dispose() => Notes.Add("closed");
	}

	private static void Wider(Action<bool, string> check)
	{
		var offered = PluginHost2.Capabilities(PluginApi.HeadDesktop, true).Offered;
		IPanelParts? told = null;
		using (var level = PanelSurface.Of(new Provider((_, p) => { told = p; return new Screen(() => [Text("line")]); }), new PanelHead("desktop", new NoAsk(), work => work()), new FakeDrawer().Draw))
			level.DrawNow();
		var old = new OldAsk();
		IPanelAsk ask = old;
		var wrote = 0;
		var answers = $"{ask.Choose("Title", "Text", ["One", "Two"]).GetAwaiter().GetResult()}, {ask.Copy("words").GetAwaiter().GetResult()}, {ask.SaveFile("Title", "name.txt", (_, _) => { wrote++; return Task.CompletedTask; }).GetAwaiter().GetResult() ?? "nothing"}, {ask.OpenLink("https://example.org/").GetAwaiter().GetResult()}, {ask.OpenFolder(Path.GetTempPath()).GetAwaiter().GetResult()}";
		ask.Tell("Title", "told in the status line").GetAwaiter().GetResult();
		check(offered.Contains(HostPanels.Capability) && offered.Contains(HostPanels.Later) && offered.Contains(HostPanels.Wider) && told!.Has(HostPanels.Wider) && told.Has(HostPanels.Later) && !told.Has("panel/1.3")
			&& answers == "-1, False, nothing, False, False" && wrote == 0 && string.Join("|", old.Said) == "told in the status line" && HostPanels.Closed == -1,
			$"PN69 the frame offers {HostPanels.Wider} beside {HostPanels.Capability} and {HostPanels.Later}, and a panel is told so; an ask written for {HostPanels.Capability} still answers the new questions: Choose is closed, Tell goes to the status line, and nothing is copied, saved or opened ({answers}; {string.Join("|", old.Said)})");

		var line = "";
		bool Picks()
		{
			string[] picked = ["a.bin", "notes.txt", "C.SAV", "deep/d.BIN", "bin"];
			string Of(IReadOnlyList<string> patterns, bool many)
			{
				var taken = PanelAsks.Taken(picked, name => name, patterns, many, out var left);
				return $"{string.Join(" ", taken)}{(left is null ? "" : " [" + left + "]")}";
			}
			line = string.Join("; ", Of(["*.bin", "*.sav"], true), Of(["*.bin", "*.sav"], false), Of([], true), Of([], false), Of(["no?es.*"], true), Of(["*.png"], true));
			return line == "a.bin C.SAV deep/d.BIN [notes.txt, bin are not of the kind asked for (*.bin, *.sav) and were left out.]; a.bin [notes.txt, bin are not of the kind asked for (*.bin, *.sav) and were left out.]; a.bin notes.txt C.SAV deep/d.BIN bin; a.bin; notes.txt [a.bin, C.SAV, deep/d.BIN, bin are not of the kind asked for (no?es.*) and were left out.];  [a.bin, notes.txt, C.SAV, deep/d.BIN, bin are not of the kind asked for (*.png) and were left out.]"
				&& string.Join(" ", PanelAsks.Endings(["*.bin", " *.SAV ", "*.bin"])) == ".bin .SAV" && PanelAsks.Endings(["*.bin", "save*"]).Count == 0 && PanelAsks.Endings(["*.tar.gz"]).Count == 0 && PanelAsks.Endings([]).Count == 0;
		}
		var picks = Picks();
		var real = line;
		check(picks && !Planted("panel-pick-unfiltered", Picks), $"PN70 files picked for a panel are held to the patterns asked for, in any letter case, and to one file when one was asked for; what was left out is named ({real}) (plant: every picked file is taken, and the check fails)");

		var folder = Path.Combine(Path.GetTempPath(), "frameproof-asks-" + Guid.NewGuid().ToString("N")[..8]);
		Directory.CreateDirectory(folder);
		var file = Path.Combine(folder, "file.txt");
		File.WriteAllText(file, "x");
		bool Links()
		{
			string[] good = ["https://example.org/a?b=c", " http://example.org ", "HTTPS://EXAMPLE.ORG/"];
			string[] bad = ["", " ", "example.org", "/etc/hosts", "file:///etc/hosts", "javascript:alert(1)", "ftp://example.org/", "mailto:someone@example.org", "https://", "intent://example.org/#Intent;scheme=https;end"];
			line = $"{good.Count(g => PanelAsks.Link(g) is not null)} of {good.Length} taken, {bad.Count(b => PanelAsks.Link(b) is null)} of {bad.Length} refused";
			return good.All(g => PanelAsks.Link(g) is not null) && bad.All(b => PanelAsks.Link(b) is null) && PanelAsks.Link(null) is null;
		}
		var links = Links();
		real = line;
		var folders = PanelAsks.Folder(folder) == folder && PanelAsks.Folder(file) is null && PanelAsks.Folder("relative") is null && PanelAsks.Folder(Path.Combine(folder, "missing")) is null && PanelAsks.Folder(null) is null && PanelAsks.Folder("") is null;
		var names = $"{PanelAsks.FileName("../../up.txt")}, {PanelAsks.FileName("a\\b/c.png")}, {PanelAsks.FileName("")}, {PanelAsks.FileName(null)}, {PanelAsks.FileName(".hidden")}, {PanelAsks.FileName("dir/")}";
		Directory.Delete(folder, true);
		check(links && !Planted("panel-link-any", Links) && folders && names == "up.txt, c.png, file, file, hidden, dir" && PanelAsks.Chosen(["a", "b", "b"], "b") == 1 && PanelAsks.Chosen(["a"], null) == HostPanels.Closed && PanelAsks.Chosen(["a"], "c") == HostPanels.Closed,
			$"PN71 a panel can have only a web address opened, and only a folder that is there; a file is saved under a plain name without folders ({real}; {names}) (plant: every address is taken, and the check fails)");

		Opening(check);
		Pictures(check);
		Secrets(check);
		Looks(check);
		Places(check);
		Holds(check);
		Files(check);
		Natives(check);
		Later(check);
		Sample(check);
	}

	private static void Opening(Action<bool, string> check)
	{
		var line = "";
		bool Opens()
		{
			var log = new List<string>();
			var children = new List<PanelSurface>();
			var screens = new Dictionary<string, Wide>();
			var parts = new Dictionary<string, IPanelParts>();
			PanelHead? head = null;
			Task<string?> Window(PanelOpening opening)
			{
				var child = PanelSurface.Of(opening, head!, new FakeDrawer().Draw);
				children.Add(child);
				child.Shut = child.Dispose;
				opening.Ending.Register(child.Dispose);
				child.DrawNow();
				return child.Result;
			}
			head = new PanelHead("desktop", new NoAsk(), work => work()) { Log = log.Add, Open = Window };
			var provider = new Provider((surface, p) =>
			{
				parts[surface] = p;
				return surface == "nothing" ? null : screens[surface] = new Wide(() => [Text(surface)]);
			});
			using var top = PanelSurface.Of(provider, head, new FakeDrawer().Draw);
			top.DrawNow();
			var first = parts["panel"].Open("detail", "A title", "item 7");
			var argument = $"{parts["panel"].Argument ?? "none"}/{parts["detail"].Argument}/{children[0].Name}/{children[0].Opened}";
			parts["panel"].Close("ignored");
			var early = first.IsCompleted;
			parts["detail"].Close("saved");
			var saved = $"{first.IsCompleted} {first.GetAwaiter().GetResult()} {screens["detail"].Notes[^1]}";
			var second = parts["panel"].Open("detail", "A title");
			var refuses = screens["detail"];
			refuses.Guard = () => Task.FromResult(false);
			var kept = children[1].MayCloseAsync().GetAwaiter().GetResult();
			refuses.Guard = () => throw new InvalidOperationException("no");
			var broken = children[1].MayCloseAsync().GetAwaiter().GetResult();
			refuses.Guard = null;
			var may = children[1].MayCloseAsync().GetAwaiter().GetResult();
			children[1].Dispose();
			var closed = $"{second.IsCompleted} {second.GetAwaiter().GetResult() ?? "nothing"}";
			var third = parts["panel"].Open("detail", "A title", "kept open");
			var missing = parts["panel"].Open("nothing", "A title");
			var blank = string.Join("|", PanelTree.All(children[3].Last).Select(n => n.Text));
			children[3].Dispose();
			top.Dispose();
			var after = $"{third.IsCompleted} {third.GetAwaiter().GetResult() ?? "nothing"} {screens["detail"].Notes[^1]}";
			var late = parts["panel"].Open("detail", "A title").GetAwaiter().GetResult() ?? "nothing";
			line = $"{argument}; {early}; {saved}; guard {kept}, broken {broken}, free {may}; {closed}; [{blank}] {missing.GetAwaiter().GetResult() ?? "nothing"}; {after}; {late}; {children.Count} opened; {log.Count(l => l.Contains("asked whether it may close", StringComparison.Ordinal))} line";
			return line == "none/item 7/detail/True; False; True saved closed; guard False, broken True, free True; True nothing; [] nothing; True nothing closed; nothing; 4 opened; 1 line";
		}
		var opens = Opens();
		var real = line;
		var none = new List<string>();
		IPanelParts? alone = null;
		using (var bare = PanelSurface.Of(new Provider((_, p) => { alone = p; return new Screen(() => [Text("line")]); }), new PanelHead("desktop", new NoAsk(), work => work()) { Log = none.Add }, new FakeDrawer().Draw))
		{
			bare.DrawNow();
			var nothing = alone!.Open("detail", "A title").GetAwaiter().GetResult();
			alone.Close("x");
			check(opens && !Planted("panel-close-unguarded", Opens) && nothing is null && none.Count == 1 && none[0].EndsWith("detail was not opened, because this app has no window or page of its own for a panel", StringComparison.Ordinal),
				$"PN72 a panel opens another of its surfaces in a window or page of its own with an argument, and is given the result when that one closes itself, nothing when the user closes it and nothing when it could not be opened; the opened one is asked before the user may close it, and one that fails when asked closes; closing the panel closes what it opened ({real}) (plant: nothing is asked before closing, and the check fails)");
		}

		bool Notices()
		{
			Wide? screen = null;
			var surface = PanelSurface.Of(new Provider((_, _) => screen = new Wide(() => [Text("line")])), new PanelHead("desktop", new NoAsk(), work => work()), new FakeDrawer().Draw);
			surface.OnScreen = false;
			surface.DrawNow();
			var unseen = string.Join(" ", screen!.Notes);
			surface.Visible = true;
			surface.Visible = true;
			surface.Visible = false;
			surface.Visible = false;
			surface.Visible = true;
			surface.Dispose();
			surface.Visible = false;
			Wide? plain = null;
			var other = PanelSurface.Of(new Provider((_, _) => plain = new Wide(() => [Text("line")])), new PanelHead("desktop", new NoAsk(), work => work()), new FakeDrawer().Draw);
			other.DrawNow();
			other.Dispose();
			line = $"{unseen}; {string.Join(" ", screen.Notes)}; {string.Join(" ", plain!.Notes)}";
			return line == "view; view shown hidden shown hidden closed; shown view hidden closed";
		}
		var notices = Notices();
		real = line;
		check(notices && !Planted("panel-hidden-untold", Notices), $"PN73 a screen is told when it comes on screen and when it leaves it, once each time, and it is told that it is hidden before it is closed; where no renderer says otherwise it counts as shown from the start ({real}) (plant: hiding is not told, and the check fails)");
	}
}
