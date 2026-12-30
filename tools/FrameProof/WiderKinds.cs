using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Is2l.Host;
using Isleep2late.Files.Services.Plugins;

namespace Isleep2late.Files.FrameProof;

internal static partial class PanelProof
{
	private sealed class Gallery : IPanelPictures
	{
		public readonly Dictionary<string, byte[]> Held = new(StringComparer.Ordinal);
		public readonly List<string> Asked = [];
		public bool Broken;

		public event Action<string>? Arrived;

		public byte[]? Find(string key)
		{
			Asked.Add(key);
			if (Broken)
				throw new InvalidOperationException("no");
			return Held.GetValueOrDefault(key);
		}

		public void Give(string key, byte[] pixels)
		{
			Held[key] = pixels;
			Arrived?.Invoke(key);
		}
	}

	private sealed class Vault : IPanelSecrets
	{
		public readonly Dictionary<string, string> Held = new(StringComparer.Ordinal);
		public bool Broken;

		public bool Has(string name) => Held.ContainsKey(name);

		public void Set(string name, string? text)
		{
			if (Broken)
				throw new InvalidOperationException("the text was " + text);
			if (string.IsNullOrEmpty(text))
				Held.Remove(name);
			else
				Held[name] = text;
		}
	}

	private static void Secrets(Action<bool, string> check)
	{
		const string word = "a-made-up-word-0451";
		var line = "";
		bool Hidden()
		{
			var vault = new Vault();
			var log = new List<string>();
			var acts = new List<string>();
			IPanelParts? parts = null;
			IReadOnlyList<PanelNode> View() =>
			[
				new PanelNode("key", PanelNodeKind.Secret) { Text = "Service key", Value = "service.key", Hint = "Paste the key" },
				new PanelNode("bare", PanelNodeKind.Secret) { Text = "Other" },
				new PanelNode("go", PanelNodeKind.Button) { Text = "Go" },
				Text("state", parts?.HasSecret("service.key") == true ? "set" : "not set"),
			];
			var drawer = new FakeDrawer { Secrets = vault, Log = log.Add };
			using var surface = PanelSurface.Of(new Provider((_, p) =>
			{
				parts = p;
				return new Screen(View, a =>
				{
					acts.Add($"{a.Kind} {a.Id} {a.On} [{a.Text ?? "none"}]");
					return Task.CompletedTask;
				});
			}), new PanelHead("desktop", new NoAsk(), work => work()) { Log = log.Add, Secrets = vault }, drawer.Draw);
			drawer.Act = act => _ = surface.ActAsync(act, drawer.Action);
			surface.DrawNow();
			string State(string id) => drawer.ViewOf(id)!.Secret;
			string Told() => PanelTree.Find(surface.Last, "state")!.Text;
			var before = $"{State("key")}/{State("bare")}/{Told()}";
			drawer.ViewOf("key")!.Typed = word;
			drawer.NextAction();
			drawer.Press("go");
			var kept = $"{State("key")}/{Told()}/{vault.Held.GetValueOrDefault("service.key") == word}/{drawer.ViewOf("key")!.Typed.Length}";
			drawer.ViewOf("bare")!.Typed = word;
			drawer.Keep("bare");
			var named = vault.Held.ContainsKey("bare") && !parts!.HasSecret("") && !parts.HasSecret("nothing");
			drawer.Keep("key");
			drawer.Clear("key");
			var cleared = $"{State("key")}/{Told()}/{vault.Held.ContainsKey("service.key")}";
			vault.Broken = true;
			drawer.ViewOf("key")!.Typed = word;
			drawer.Keep("key");
			vault.Broken = false;
			var broken = $"{State("key")}/{drawer.ViewOf("key")!.Typed.Length}";
			vault.Held["service.key"] = word;
			parts!.Changed();
			var outside = $"{State("key")}/{Told()}";
			var bare = new FakeDrawer();
			bare.Draw(View());
			bare.ViewOf("key")!.Typed = word;
			bare.Keep("key");
			var without = $"{bare.ViewOf("key")!.Secret}/{bare.ViewOf("key")!.Typed.Length}";
			var seen = acts.Concat(log).Append(PanelTree.Print(surface.Last)).Append(drawer.TypedIn("key") ?? "").Concat(PanelTree.Marks(surface.Last).Select(n => n.Text)).Concat(PanelTree.All(surface.Last).Select(n => n.Text + n.Value + n.Hint + n.Tip));
			var leaks = seen.Count(s => s.Contains(word, StringComparison.Ordinal));
			line = $"{before}; {kept}; {named}; {cleared}; {broken}; {outside}; {without}; {string.Join(", ", acts)}; {string.Join(" | ", log)}; the text is in {leaks} of what the add-on, the print and the log saw";
			return before == "not set/not set/not set" && kept == "set/set/True/0" && named && cleared == "not set/not set/False" && broken == "not set/0" && outside == "set/set" && without == "no store/0"
				&& string.Join(", ", acts) == "Commit key True [none], Press go False [none], Commit bare True [none], Commit key False [none]"
				&& log.Count == 1 && log[0] == "the secret service.key could not be kept (InvalidOperationException)" && leaks == 0;
		}
		var hidden = Hidden();
		var real = line;
		check(hidden && !real.Contains(word, StringComparison.Ordinal) && !Planted("panel-secret-told", Hidden) && !Planted("panel-secret-logged", Hidden),
			$"PN78 a secret is typed into a control of the app and kept by the app under a name: the add-on is told only that it is set or cleared and can ask whether it is set; the text is in no act, no tree, no print, no landmark and no log line, also when keeping it fails, and an app that keeps no secrets says so ({real}) (plants: the act carries the text; the text is logged; the check fails each time)");

		bool Ordered()
		{
			var vault = new Vault();
			var desk = new Desk(() => [new PanelNode("key", PanelNodeKind.Secret) { Text = "Key" }, new PanelNode("go", PanelNodeKind.Button) { Text = "Go" }, new PanelNode("slow", PanelNodeKind.Button) { Text = "Slow" }]);
			desk.Drawer.Secrets = vault;
			var gate = desk.Slow("slow");
			desk.Drawer.NextAction();
			desk.Drawer.Press("slow");
			desk.Drawer.NextAction();
			desk.Drawer.ViewOf("key")!.Typed = word;
			desk.Drawer.Keep("key");
			desk.Drawer.NextAction();
			desk.Drawer.Press("go");
			var during = $"{desk.Said}/{vault.Held.ContainsKey("key")}";
			gate.SetResult();
			var after = desk.Said;
			desk.Drawer.NextAction();
			desk.Drawer.ViewOf("key")!.Typed = word + "2";
			desk.Drawer.Press("go");
			var both = desk.Said;
			line = $"{during}; {after}; {both}";
			return during == "slow/True" && after == "slow, key" && both == "slow, key, key, go";
		}
		var ordered = Ordered();
		real = line;
		check(ordered && !Planted("panel-secret-told", Ordered), $"PN79 that a secret was set is told like committed text: while another act runs it waits and is told afterwards, a press made meanwhile is dropped as before, and a press that follows the typing in the same action comes after it ({real}) (plant: the act carries the text, and the check fails)");
	}

	private static void Looks(Action<bool, string> check)
	{
		var line = "";
		bool Drawn()
		{
			static PanelNode[] Tree(PanelTone tone, bool chosen, string? under) =>
			[
				new PanelNode("card", PanelNodeKind.Card)
				{
					Tone = tone,
					Children =
					[
						new PanelNode("row", PanelNodeKind.Row) { Chosen = chosen, Children = [new PanelNode("b", PanelNodeKind.Button) { Text = "Title", Subtitle = under, Chosen = chosen }] },
						new PanelNode("p", PanelNodeKind.Progress),
					],
				},
			];
			var drawer = new FakeDrawer();
			drawer.Draw(Tree(PanelTone.Plain, false, null));
			var views = new[] { "card", "row", "b", "p" }.Select(id => drawer.ViewOf(id)).ToList();
			var (made, at) = (drawer.Made, drawer.Changes);
			var steps = new List<int>();
			foreach (var next in new[] { Tree(PanelTone.Warn, false, null), Tree(PanelTone.Warn, true, null), Tree(PanelTone.Warn, true, "Under \n it"), Tree(PanelTone.Warn, true, "Under \n it"), Tree(PanelTone.Plain, false, null) })
			{
				drawer.Draw(next);
				steps.Add(drawer.Changes - at);
				at = drawer.Changes;
			}
			var same = views.SequenceEqual(new[] { "card", "row", "b", "p" }.Select(id => drawer.ViewOf(id))) && drawer.Made == made;
			var print = PanelTree.Print(Tree(PanelTone.Warn, true, "Under \n it"));
			var plain = PanelTree.Print(Tree(PanelTone.Plain, false, null)) == Earlier(Tree(PanelTone.Plain, false, null));
			var tones = Enum.GetValues<PanelTone>().Select(PanelLook.Tone).ToList();
			var under = $"{PanelLook.Under(new PanelNode("b", PanelNodeKind.Button) { Subtitle = "s" })}/{PanelLook.Under(new PanelNode("b", PanelNodeKind.Button) { Subtitle = "" }) ?? "none"}/{PanelLook.Under(new PanelNode("t", PanelNodeKind.Text) { Subtitle = "s" }) ?? "none"}";
			line = $"changes {string.Join(" ", steps)}; views kept {same}; {print.Replace("\n", " / ", StringComparison.Ordinal).Replace("\t", "", StringComparison.Ordinal)}; plain as before {plain}; {tones.Count(t => t is not null)} tones of {tones.Count} drawn, {tones.Distinct().Count()} looks; {under}";
			return string.Join(" ", steps) == "1 2 1 0 3" && same && plain && tones[0] is null && tones.Skip(1).All(t => t is not null) && tones.Distinct().Count() == tones.Count && under == "s/none/none"
				&& print == "Card card tone Warn\n\tRow row chosen\n\t\tButton b \"Title\" chosen under \"Under \\n it\"\n\tProgress p\n";
		}
		var drawn = Drawn();
		var real = line;
		check(drawn && !Planted("panel-tone-plain", Drawn), $"PN80 a card has a tone, a button and a row can be drawn as chosen, and a button can carry a second line: each is a change of the view that is there, none makes a new view, and each is printed only when it is set ({real}) (plant: every tone is drawn plain, and the check fails)");

		bool Timed()
		{
			var times = new List<string>();
			var desk = new Desk(() => [new PanelNode("name", PanelNodeKind.Entry) { Value = "" }, new PanelNode("go", PanelNodeKind.Button) { Text = "Go" }, new PanelNode("slow", PanelNodeKind.Button) { Text = "Slow" }]) { Does = a => times.Add($"{a.Id}@{a.At}") };
			var gate = desk.Slow("slow");
			desk.Drawer.Clock = 1000;
			desk.Drawer.NextAction();
			desk.Drawer.Press("slow");
			desk.Drawer.Clock = 2000;
			desk.Drawer.NextAction();
			desk.Drawer.Type("name", "ab");
			desk.Drawer.Commit("name");
			desk.Drawer.Clock = 9000;
			gate.SetResult();
			desk.Drawer.Clock = 9500;
			desk.Drawer.NextAction();
			desk.Drawer.Press("go");
			var real = new FakeDrawer { RealTime = true };
			PanelAct? got = null;
			real.Act = act => got = act;
			real.Draw([new PanelNode("go", PanelNodeKind.Button) { Text = "Go" }]);
			var before = System.Diagnostics.Stopwatch.GetTimestamp();
			real.Press("go");
			var after = System.Diagnostics.Stopwatch.GetTimestamp();
			var own = new FakeDrawer { Clock = 5 };
			PanelAct? kept = null;
			own.Act = act => kept = act;
			own.Draw([new PanelNode("go", PanelNodeKind.Button) { Text = "Go" }]);
			own.Said(new PanelAct("go", PanelActKind.Press) { At = 77 });
			line = $"{string.Join(", ", times)}; the clock of the app {got is { At: var at } && at >= before && at <= after}; a time given by the renderer is kept {kept?.At}";
			return string.Join(", ", times) == "slow@1000, name@2000, go@9500" && got is { At: var stamp } && stamp >= before && stamp <= after && before > 0 && kept?.At == 77;
		}
		var timed = Timed();
		real = line;
		check(timed && !Planted("panel-act-untimed", Timed), $"PN81 every act carries the time at which the user did it, also when it is told later because another act was running ({real}) (plant: no time is given, and the check fails)");
	}

	private static PanelNode Pic(string id, string key, double width = 0, double height = 0) => new(id, PanelNodeKind.Picture) { Text = "alt " + id, Value = key, Width = width, Height = height };

	private static void Pictures(Action<bool, string> check)
	{
		var line = "";
		bool Late()
		{
			var gallery = new Gallery();
			var log = new List<string>();
			var drawer = new FakeDrawer { Pictures = gallery, Log = log.Add };
			gallery.Arrived += drawer.Arrived;
			string Shown() => string.Join(", ", drawer.Root.Select(v => $"{v.Id} {v.Picture} {v.Painted}"));
			var one = PanelPictures.Png(4, 2, new byte[32]);
			var two = PanelPictures.Png(3, 3, new byte[36]);
			PanelNode[] first = [Pic("a", "one", 40), Pic("b", "two"), Pic("c", "one", 0, 10)];
			drawer.Draw(first);
			var before = Shown();
			gallery.Give("one", one);
			var arrived = Shown();
			var changes = drawer.Changes;
			drawer.Draw([Pic("a", "one", 40), Pic("b", "two"), Pic("c", "one", 0, 10)]);
			gallery.Give("one", one);
			var still = drawer.Changes - changes;
			drawer.Draw([Pic("a", "two", 40), Pic("c", "one", 0, 10)]);
			gallery.Give("two", two);
			var swapped = Shown();
			gallery.Broken = true;
			drawer.Draw([Pic("a", "three", 40), Pic("c", "one", 0, 10)]);
			var broken = Shown();
			var bare = new FakeDrawer();
			bare.Draw([Pic("a", "one", 40, 30), Pic("b", "")]);
			var without = string.Join(", ", bare.Root.Select(v => $"{v.Id} {v.Picture} {v.Text}"));
			var old = Earlier([Pic("a", "one", 40, 30)]);
			var now = PanelTree.Print([Pic("a", "one", 40, 30.5), Pic("b", "two")]);
			line = $"{before}; {arrived}; {still}; {swapped}; {broken}; {without}; {log.Count} line; {now.Replace("\n", " / ", StringComparison.Ordinal)}";
			return before == "a none 40x0 1, b none 0x0 1, c none 0x10 1"
				&& arrived == $"a {one.Length} 40x20 2, b none 0x0 1, c {one.Length} 20x10 2"
				&& still == 0
				&& swapped == $"a {two.Length} 40x40 4, c {one.Length} 20x10 2"
				&& broken == $"a none 40x0 5, c {one.Length} 20x10 2"
				&& without == "a none 40x30 alt a, b none 0x0 alt b"
				&& log.Count == 1 && log[0] == "the picture three could not be found (InvalidOperationException: no)"
				&& old == "Picture a \"alt a\" value \"one\"\n"
				&& now == "Picture a \"alt a\" value \"one\" wide 40 high 30.5\nPicture b \"alt b\" value \"two\"\n";
		}
		var late = Late();
		var real = line;
		check(late && !Planted("panel-picture-stale", Late), $"PN74 a picture is named by a key and the app supplies it: one that is not there yet leaves its place, and when it arrives every place that shows that key is painted once and nothing else is; a changed key asks again, an app without pictures shows the words, and a failing source is said in the log ({real}) (plant: an arrival is not shown, and the check fails)");

		bool Sized()
		{
			var png = PanelPictures.Png(5, 3, new byte[60]);
			byte[] gif = [.. "GIF89a"u8, 7, 0, 9, 0, 0, 0, 0];
			var bmp = new byte[30];
			(bmp[0], bmp[1]) = ((byte) 'B', (byte) 'M');
			BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(18), 11);
			BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(22), -13);
			byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 4, 1, 2, 0xFF, 0xC0, 0, 11, 8, 0, 17, 0, 15, 3, 0, 0];
			byte[] webp = [.. "RIFF"u8, 22, 0, 0, 0, .. "WEBP"u8, .. "VP8X"u8, 10, 0, 0, 0, 0, 0, 0, 0, 18, 0, 0, 20, 0, 0];
			byte[][] files = [png, gif, bmp, jpeg, webp, [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30], []];
			var sizes = string.Join(" ", files.Select(f => PanelPictures.Size(f) is var (w, h) ? $"{w}x{h}" : "none"));
			static string Rule(double width, double height, double wide, double high) => PanelLook.Picture(new PanelNode("p", PanelNodeKind.Picture) { Width = width, Height = height }, wide, high) is var (w, h) ? $"{w}x{h}" : "";
			var rule = $"{Rule(0, 0, 5, 3)} {Rule(10, 0, 5, 3)} {Rule(0, 6, 5, 3)} {Rule(10, 10, 5, 3)} {Rule(10, 0, 0, 0)} {Rule(0, 0, 0, 0)} {Rule(-4, -4, 5, 3)}";
			var dots = new byte[16];
			dots[0] = 255;
			var made = PanelPictures.Png(2, 2, dots);
			var refused = 0;
			foreach (var (w, h, n) in new[] { (0, 1, 0), (1, 0, 0), (2, 2, 15), (20000, 1, 80000) })
			{
				try
				{
					PanelPictures.Png(w, h, new byte[n]);
				}
				catch (ArgumentException)
				{
					refused++;
				}
			}
			line = $"{sizes}; {rule}; {made.Length} bytes, {refused} refused; sharp {PanelLook.Sharp(32, 16)} {PanelLook.Sharp(31, 16)} {PanelLook.Sharp(32, 0)}";
			return sizes == "5x3 7x9 11x13 15x17 19x21 none none" && rule == "5x3 10x6 10x6 10x10 10x0 0x0 5x3" && made.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }) && refused == 4
				&& PanelLook.Sharp(32, 16) && !PanelLook.Sharp(31, 16) && !PanelLook.Sharp(32, 0);
		}
		var sized = Sized();
		real = line;
		check(sized && !Planted("panel-picture-unsized", Sized), $"PN75 a picture takes the size it was given; with one side given the other follows its shape, with none it has its own size, and the size is read from the file itself for the usual kinds of picture file ({real}) (plant: no size is read, and the check fails)");

		bool Kept()
		{
			var folder = Path.Combine(Path.GetTempPath(), "frameproof-pictures-" + Guid.NewGuid().ToString("N")[..8]);
			try
			{
				var (package, data) = (Path.Combine(folder, "package"), Path.Combine(folder, "data"));
				Directory.CreateDirectory(Path.Combine(package, "pictures"));
				Directory.CreateDirectory(data);
				var png = PanelPictures.Png(2, 1, new byte[8]);
				File.WriteAllBytes(Path.Combine(package, "pictures", "a.png"), png);
				File.WriteAllBytes(Path.Combine(data, "made.png"), png);
				File.WriteAllBytes(Path.Combine(folder, "outside.png"), png);
				File.WriteAllBytes(Path.Combine(package, "empty.png"), []);
				using (var big = File.Create(Path.Combine(package, "big.png")))
					big.SetLength(PanelPictureFiles.Largest + 1);
				for (var i = 0; i < PanelPictureFiles.Most + 2; i++)
					File.WriteAllBytes(Path.Combine(data, $"p{i}.png"), png);
				var files = new PanelPictureFiles([package, data], work => work());
				var arrived = new List<string>();
				files.Arrived += arrived.Add;
				var first = files.Find("pictures/a.png") is null;
				var second = files.Find("pictures/a.png") is { } found && found.AsSpan().SequenceEqual(png) && ReferenceEquals(found, files.Find("pictures/a.png"));
				var made = files.Find("made.png") is null && files.Find("made.png") is not null;
				string[] outside = ["../outside.png", "pictures/../../outside.png", Path.Combine(folder, "outside.png"), "pictures\\a.png", "C:a.png", "pictures//a.png", "pictures/./a.png", ".", "", " "];
				var refused = outside.Count(k => PanelPictureFiles.PathOf(package, k) is null && files.Find(k) is null && files.Find(k) is null);
				var none = files.Find("pictures/none.png") is null && files.Find("pictures/none.png") is null && files.Find("empty.png") is null && files.Find("empty.png") is null && files.Find("big.png") is null && files.Find("big.png") is null;
				var told = string.Join(" ", arrived);
				for (var i = 0; i < PanelPictureFiles.Most + 2; i++)
					files.Find($"p{i}.png");
				var dropped = files.Find("pictures/a.png") is null && files.Find($"p{PanelPictureFiles.Most + 1}.png") is not null;
				var slow = new List<Action>();
				var later = new PanelPictureFiles([package], slow.Add);
				var asked = later.Find("pictures/a.png") is null && later.Find("pictures/a.png") is null && slow.Count == 1;
				slow[0]();
				line = $"{first} {second} {made}; {refused} of {outside.Length} refused; {none}; {told}; {dropped}; {asked} {later.Find("pictures/a.png") is not null} {later.Reads}";
				return first && second && made && refused == outside.Length && none && told == "pictures/a.png made.png" && dropped && asked && later.Find("pictures/a.png") is not null && later.Reads == 1;
			}
			finally
			{
				Directory.Delete(folder, true);
			}
		}
		var kept = Kept();
		real = line;
		check(kept && !Planted("panel-picture-outside", Kept), $"PN76 where the app takes a key for a picture file of the add-on, the file is read off the screen's own work, from the add-on's own folders and nowhere else: a key that points outside is refused, a missing, empty or too large file shows nothing, and no more than a fixed number of files is held ({real}) (plant: a key may point outside, and the check fails)");

		var grown = new Random(20261223);
		var trees = new List<IReadOnlyList<PanelNode>>();
		for (var i = 0; i < 2000; i++)
		{
			var next = 0;
			trees.Add(Grown(grown, 0, ref next));
		}
		using (var surface = PanelSurface.Of(new Is2lExamples.DescribedPanel.EveryKindProvider(), new PanelHead("desktop", new NoAsk(), work => work()), new FakeDrawer().Draw))
		{
			surface.DrawNow();
			trees.Add(surface.Last);
			foreach (var act in new PanelAct[] { new("place", PanelActKind.Open), new("allowed", PanelActKind.Toggle) { On = false }, new("table", PanelActKind.Choose) { Index = 1, Text = "Blue" }, new("live", PanelActKind.Commit) { Text = "word" }, new("take", PanelActKind.Press) })
			{
				surface.ActAsync(act).GetAwaiter().GetResult();
				trees.Add(surface.Last);
			}
		}
		bool Alike() => trees.All(t => PanelTree.Print(t) == Earlier(t));
		var kinds = trees.SelectMany(PanelTree.All).Select(n => n.Kind).Distinct().Count();
		check(Alike() && !Planted("panel-print-wider", Alike) && kinds == (int) PanelNodeKind.Panes + 1, $"PN77 a tree that uses only the kinds and properties of panel/1 and panel/1.1 prints exactly as it did before panel/1.2: {trees.Count - 2000} states of the example and 2000 made-up trees, {trees.Sum(t => PanelTree.All(t).Count())} nodes of {kinds} kinds (plant: a new property is printed when it is not set, and the check fails)");

		bool Finite()
		{
			string Shown(PanelNode node)
			{
				using var seat = PanelSurface.Of(new Provider((_, _) => new Screen(() => [Text("before"), node])), new PanelHead("desktop", new NoAsk(), work => work()), new FakeDrawer().Draw);
				seat.DrawNow();
				return seat.Last is [{ Id: PanelSurface.FaultId } fault] ? fault.Text : string.Join(" ", seat.Last.Select(n => n.Id));
			}
			PanelNode Picture() => new("shape", PanelNodeKind.Picture) { Value = "a.png" };
			var drawn = Shown(Picture() with { Width = 40, Height = 30, MinWidth = 10, Weight = 2 });
			PanelNode[] endless =
			[
				Picture() with { Width = double.PositiveInfinity }, Picture() with { Width = double.NaN }, Picture() with { Height = double.PositiveInfinity }, Picture() with { Height = double.NaN },
				new("pages", PanelNodeKind.Panes) { Children = [new("left", PanelNodeKind.Group) { MinWidth = double.PositiveInfinity }] }, new("across", PanelNodeKind.Row) { Children = [new("wide", PanelNodeKind.Text) { Weight = double.PositiveInfinity }] },
				new("table", PanelNodeKind.Table) { Columns = [new("One") { Weight = double.NegativeInfinity }], Rows = [new("r", "row")] },
			];
			var refused = endless.Select(Shown).ToList();
			line = $"{drawn}; {refused.Count(r => r.Contains("is no number a view can have", StringComparison.Ordinal))} of {endless.Length} refused, {refused[0]}";
			return drawn.EndsWith("shape", StringComparison.Ordinal) && refused.All(r => r.Contains("is no number a view can have", StringComparison.Ordinal));
		}
		var finite = Finite();
		real = line;
		check(finite && !Planted("panel-size-unchecked", Finite), $"PN88 a width, a height, a least width or a weight that has no end or is not a number is refused with one line, before a view is given it ({real}) (plant: it is not looked at, and the check fails)");

		bool Seen()
		{
			var tick = new PanelNode("tick", PanelNodeKind.Check) { Text = "tick" };
			var (on, off) = (PanelLook.Greyed(tick), PanelLook.Greyed(tick with { Enabled = false }));
			var keeps = PanelLook.MarkKeys.Any(k => k.EndsWith("PointerOver", StringComparison.Ordinal)) && PanelLook.MarkKeys.Any(k => k.EndsWith("Pressed", StringComparison.Ordinal));
			line = $"greyed when enabled {on}, when disabled {off}; the mark is set for {PanelLook.MarkKeys.Count} states of the button {keeps}";
			return !on && off && keeps;
		}
		var seen = Seen();
		real = line;
		check(seen && !Planted("panel-tick-bright", Seen), $"PN89 on the desktop the words of a tick that is disabled are drawn in the theme's grey, and a chosen button keeps its mark while the mouse is on it or it is pressed ({real}) (plant: the words stay bright, and the check fails)");
	}
}
