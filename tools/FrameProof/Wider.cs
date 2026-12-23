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
	}
}
