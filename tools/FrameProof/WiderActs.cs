using Is2l.Host;
using Isleep2late.Files.Services;
using Isleep2late.Files.Services.Plugins;

namespace Isleep2late.Files.FrameProof;

internal static partial class PanelProof
{
	private static string Told(PanelAct a) => a.Kind switch { PanelActKind.Down => "down ", PanelActKind.Up => "up ", _ => "" } + a.Id + (a.Text is { } text ? "=" + text : "");

	private sealed class Forward(byte[] bytes) : Stream
	{
		private int at;

		public override bool CanRead => true;

		public override bool CanSeek => false;

		public override bool CanWrite => false;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override void Flush()
		{
		}

		public override int Read(byte[] buffer, int offset, int count)
		{
			var taken = Math.Min(count, bytes.Length - at);
			Array.Copy(bytes, at, buffer, offset, taken);
			at += taken;
			return taken;
		}

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
	}

	private sealed class OldFile(byte[] bytes) : IPanelFile
	{
		public string Name => "old.bin";

		public long? Length => bytes.Length;

		public Task<Stream> OpenAsync(CancellationToken token) => Task.FromResult<Stream>(new Forward(bytes));
	}

	private sealed class Stock : IPanelNatives
	{
		public readonly List<string> Notes = [];
		public bool Fails;
		private int made;

		public bool Has(string name) => name is "pad" or "meter";

		public object? Make(string name)
		{
			if (Fails)
				throw new InvalidOperationException("no control today");
			Notes.Add($"make {name}");
			return $"{name} {++made}";
		}

		public void Release(string name, object control) => Notes.Add($"release {control}");
	}

	private static void Natives(Action<bool, string> check)
	{
		var line = "";
		bool Placed()
		{
			static PanelNode Place(string id, string name, string text = "No control here.") => new(id, PanelNodeKind.Native) { Value = name, Text = text };
			var stock = new Stock();
			var log = new List<string>();
			var drawer = new FakeDrawer { Natives = stock, Log = log.Add };
			drawer.Draw([Place("a", "pad"), Place("b", "pad"), Place("c", "none")]);
			var first = $"{drawer.ViewOf("a")!.Own} / {drawer.ViewOf("b")!.Own} / {drawer.ViewOf("c")!.Own ?? "words: " + drawer.ViewOf("c")!.Text}";
			var view = drawer.ViewOf("a");
			drawer.Draw([Place("a", "pad", "Other words."), Place("b", "pad"), Place("c", "none")]);
			var kept = ReferenceEquals(view, drawer.ViewOf("a")) && (string?) view!.Own == "pad 1";
			drawer.Draw([Place("a", "meter"), Place("c", "none")]);
			var other = $"{drawer.ViewOf("a")!.Own}, the earlier view {(ReferenceEquals(view, drawer.ViewOf("a")) ? "kept" : "taken out " + view!.Unplaced)}";
			drawer.Draw([]);
			var notes = string.Join(", ", stock.Notes);
			stock.Fails = true;
			drawer.Draw([Place("a", "pad")]);
			var failed = $"{drawer.ViewOf("a")!.Own ?? "words"}; {string.Join(" | ", log)}";
			var none = new FakeDrawer();
			none.Draw([Place("a", "pad")]);
			IPanelParts? parts = null;
			using (var surface = PanelSurface.Of(new Provider((_, p) => { parts = p; return new Screen(() => [Place("a", "pad")]); }), new PanelHead("desktop", new NoAsk(), work => work()) { Natives = new Stock() }, new FakeDrawer().Draw))
				surface.DrawNow();
			IPanelParts? bare = null;
			using (var surface = PanelSurface.Of(new Provider((_, p) => { bare = p; return new Screen(() => [Place("a", "pad")]); }), new PanelHead("desktop", new NoAsk(), work => work()), new FakeDrawer().Draw))
				surface.DrawNow();
			var asked = $"{parts!.HasNative("pad")} {parts.HasNative("none")} {parts.HasNative("")} {bare!.HasNative("pad")}";
			var print = PanelTree.Print([Place("a", "pad")]).TrimEnd('\n');
			line = $"{first}; redrawn with other words: the same control {kept}; another name: {other}; {notes}; a control that cannot be made: {failed}; an app without controls of its own: {none.ViewOf("a")!.Own ?? "words"}; asked: {asked}; {print}";
			return first == "pad 1 / pad 2 / words: No control here." && kept && other == "meter 3, the earlier view taken out 1"
				&& notes == "make pad, make pad, release pad 2, release pad 1, make meter, release meter 3"
				&& failed == "words; this app's own control pad could not be made (InvalidOperationException: no control today)" && none.ViewOf("a")!.Own is null
				&& asked == "True False False False" && print == "Native a \"No control here.\" value \"pad\"";
		}
		var placed = Placed();
		var real = line;
		check(placed && !Planted("panel-native-kept", Placed), $"PN85 a place for the app's own control holds the control the app makes for that name, one for each place, kept while the node stays and given back when it goes; another name is another control, and where the app has none the words of the node are shown ({real}) (plant: the control of the earlier name is kept, and the check fails)");
	}

	private static void Sample(Action<bool, string> check)
	{
		var folder = Path.Combine(Path.GetTempPath(), "frameproof-sample-" + Guid.NewGuid().ToString("N")[..8]);
		try
		{
			var provider = new Is2lExamples.DescribedPanel.WiderProvider(folder);
			var opened = new List<string>();
			var vault = new Vault();
			var head = new PanelHead("desktop", new NoAsk(), work => work())
			{
				Secrets = vault,
				Natives = new Stock(),
				Open = opening =>
				{
					opened.Add($"{opening.Surface}|{opening.Title}|{opening.Argument}");
					return Task.FromResult<string?>("back");
				},
			};
			var drawer = new FakeDrawer { Secrets = vault };
			string first, print, last, note, guarded;
			IReadOnlyList<PanelNode> start, end;
			using (var surface = PanelSurface.Of(provider, head, drawer.Draw))
			{
				drawer.Act = act => _ = surface.ActAsync(act, drawer.Action);
				surface.DrawNow();
				surface.ActAsync(new PanelAct("refresh", PanelActKind.Toggle) { On = false }).GetAwaiter().GetResult();
				start = surface.Last;
				string Of(string id) => PanelTree.Find(surface.Last, id)?.Text ?? "none";
				first = $"{Of("answer")} {Of("key.said")} {Of("native.said")}";
				foreach (var act in new PanelAct[]
				{
					new("name", PanelActKind.Commit) { Text = "words" }, new("choose", PanelActKind.Press), new("tone", PanelActKind.Choose) { Index = 4, Text = "Danger" }, new("speed:2", PanelActKind.Press), new("line.pick:0", PanelActKind.Press),
					new("known", PanelActKind.Toggle) { On = true }, new("hold", PanelActKind.Down) { At = 5 }, new("hold", PanelActKind.Up) { At = 5 }, new("open", PanelActKind.Press), new("pick", PanelActKind.Press),
				})
					surface.ActAsync(act).GetAwaiter().GetResult();
				drawer.ViewOf("key")!.Typed = "a-made-up-word-0452";
				drawer.Keep("key");
				end = surface.Last;
				print = PanelTree.Print(end);
				last = string.Join(" / ", Of("name.said"), Of("answer"), Of("card.text"), Of("hold.said"), Of("note"), Of("file.said"), Of("key.said"));
			}
			using (var opening = PanelSurface.Of(new PanelOpening(provider, Is2lExamples.DescribedPanel.WiderProvider.NoteSurface, "A note", "words", CancellationToken.None), head, new FakeDrawer().Draw))
			{
				opening.DrawNow();
				var free = opening.MayCloseAsync().GetAwaiter().GetResult();
				opening.ActAsync(new PanelAct("asks", PanelActKind.Toggle) { On = true }).GetAwaiter().GetResult();
				note = $"{PanelTree.Find(opening.Last, "came")?.Text}; may close {free}, then {opening.MayCloseAsync().GetAwaiter().GetResult()}";
			}
			using (var nothing = PanelSurface.Of(new PanelOpening(provider, "no such surface", "None", null, CancellationToken.None), head, new FakeDrawer().Draw))
			{
				nothing.DrawNow();
				guarded = $"{nothing.Last.Count} nodes";
			}
			string Left()
			{
				using (var closed = PanelSurface.Of(provider, head, new FakeDrawer().Draw))
				{
					closed.DrawNow();
					closed.ActAsync(new PanelAct("hold", PanelActKind.Down) { At = System.Diagnostics.Stopwatch.GetTimestamp() }).GetAwaiter().GetResult();
				}
				using var next = PanelSurface.Of(provider, head, new FakeDrawer().Draw);
				next.DrawNow();
				return PanelTree.Find(next.Last, "hold.left")?.Text ?? "none";
			}
			var left = Left();
			var lifted = left.StartsWith("The page before this one ended with 1 presses and 1 let-gos", StringComparison.Ordinal)
				&& !Planted("panel-hold-stuck", () => Left().StartsWith("The page before this one ended with 1 presses and 1 let-gos", StringComparison.Ordinal));
			var all = PanelTree.All(start).ToList();
			var after = PanelTree.All(end).ToList();
			PanelNodeKind[] kinds = [PanelNodeKind.Picture, PanelNodeKind.Secret, PanelNodeKind.Hold, PanelNodeKind.Native];
			var held = kinds.Where(k => all.Any(n => n.Kind == k)).ToList();
			var looks = $"{all.Count(n => n.Kind == PanelNodeKind.Card && n.Tone != PanelTone.Plain)} toned, {all.Count(n => n.Kind == PanelNodeKind.Button && n.Chosen)} chosen button, {all.Count(n => n.Kind == PanelNodeKind.Row && n.Chosen)} chosen row, {all.Count(n => PanelLook.Under(n) is not null)} with a second line, {all.Count(n => n is { Kind: PanelNodeKind.Progress, Part: null })} endless";
			var changed = $"{after.First(n => n.Id == "card").Tone} {after.First(n => n.Id == "speed:2").Chosen} {after.First(n => n.Id == "line:0").Chosen} {after.First(n => n.Id == "work").Part is not null}";
			var secret = !print.Contains("a-made-up-word-0452", StringComparison.Ordinal) && vault.Held.ContainsKey(Is2lExamples.DescribedPanel.WiderScreen.KeyName);
			check(held.Count == kinds.Length && PanelTree.Problem(start) is null && PanelTree.Problem(end) is null
				&& first == "Nothing was asked yet. No key is set. The add-on was told 0 times and never saw the text. The app says that it has no control named kit.slider."
				&& looks == "1 toned, 1 chosen button, 1 chosen row, 3 with a second line, 1 endless" && changed == "Danger True True True"
				&& last == "The add-on has: words / The question was closed without an answer. / A card with the tone Danger. / Pressed 1 times, let go 1 times, held for 0.0 seconds. / The note was closed with: back / No file was picked. / A key is set. The add-on was told 1 times and never saw the text."
				&& string.Join(",", opened) == "note|A note|words" && note == "It was opened with: words; may close True, then False" && guarded == "0 nodes" && secret && lifted
				&& print.Contains(" tone Danger", StringComparison.Ordinal) && print.Contains(" chosen", StringComparison.Ordinal) && print.Contains(" framed", StringComparison.Ordinal) && print.Contains(" under \"", StringComparison.Ordinal),
				$"PN87 the third page of the example holds every kind and look that {HostPanels.Wider} adds ({string.Join(", ", held)}; {looks}), and its acts work through a surface: {last}; opened {string.Join(",", opened)}; the note: {note}; a surface it does not have: {guarded}; after the acts {changed}; the typed key is in no print {secret}; a page closed while its hold button is down tells the next one: {left}");
		}
		finally
		{
			try
			{
				Directory.Delete(folder, true);
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
			}
		}
	}

	private static void Later(Action<bool, string> check)
	{
		var line = "";
		bool Again()
		{
			var gallery = new Gallery();
			var log = new List<string>();
			var drawer = new FakeDrawer { Pictures = gallery, Log = log.Add };
			PanelNode[] tree = [Pic("a", "late", 40, 30), Pic("b", "")];
			var asked = new List<int>();
			drawer.Draw(tree);
			asked.Add(gallery.Asked.Count);
			drawer.Draw(tree);
			asked.Add(gallery.Asked.Count);
			var png = PanelPictures.Png(4, 3, new byte[48]);
			gallery.Held["late"] = png;
			drawer.Draw(tree);
			asked.Add(gallery.Asked.Count);
			var shown = $"{drawer.ViewOf("a")!.Picture} {drawer.ViewOf("a")!.Painted}";
			drawer.Draw(tree);
			drawer.Draw(tree);
			asked.Add(gallery.Asked.Count);
			var settled = $"{drawer.ViewOf("a")!.Picture} {drawer.ViewOf("a")!.Painted}";
			gallery.Broken = true;
			drawer.Draw([Pic("a", "bad", 40, 30)]);
			drawer.Draw([Pic("a", "bad", 40, 30)]);
			drawer.Draw([Pic("a", "bad", 40, 30)]);
			asked.Add(gallery.Asked.Count);
			line = $"asked {string.Join(" ", asked)}; {shown}; {settled}; a source that fails says so {log.Count} time";
			return string.Join(" ", asked) == "1 2 3 3 6" && shown == $"{png.Length} 40x30 2" && settled == shown && log.Count == 1;
		}
		var again = Again();
		var real = line;
		check(again && !Planted("panel-picture-once", Again), $"PN86 a picture that was not there when the page was drawn is asked for again at each redraw and painted when it is there, a picture that is there is not asked for again, and a source that fails is named once ({real}) (plant: a picture is asked for once, and the check fails)");
	}

	private static void Files(Action<bool, string> check)
	{
		var line = "";
		bool Written()
		{
			static bool Wrote(IPanelFile file, Func<Stream, CancellationToken, Task> write, CancellationToken token = default) => file.WriteAsync(write, token).GetAwaiter().GetResult();
			static Func<Stream, CancellationToken, Task> Words(string text) => async (stream, token) => await stream.WriteAsync(System.Text.Encoding.UTF8.GetBytes(text), token);
			var folder = Path.Combine(Path.GetTempPath(), "frameproof-files-" + Guid.NewGuid().ToString("N")[..8]);
			var held = Path.Combine(folder, "held");
			Directory.CreateDirectory(held);
			try
			{
				var said = new List<string>();
				var path = Path.Combine(folder, "save.bin");
				File.WriteAllBytes(path, Enumerable.Range(0, 200).Select(i => (byte) i).ToArray());
				if (!OperatingSystem.IsWindows())
					File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);
				IPanelFile file = new PanelDiskFile(path, said.Add);
				var facts = $"{file.Name} {file.Length} {file.LocalPath == path} {file.CanWrite}";
				int sought;
				using (var stream = file.OpenSeekableAsync(default).GetAwaiter().GetResult())
				{
					stream.Seek(-4, SeekOrigin.End);
					sought = stream.ReadByte();
				}
				var wrote = Wrote(file, Words("new words"));
				var after = $"{File.ReadAllText(path)}/{file.Length}";
				var mode = OperatingSystem.IsWindows() ? "640" : Convert.ToString((int) File.GetUnixFileMode(path), 8);
				var closing = Wrote(file, (stream, _) =>
				{
					using var writer = new StreamWriter(stream);
					writer.Write("closed by the writer");
					return Task.CompletedTask;
				});
				var closed = File.ReadAllText(path);
				string failed;
				try
				{
					Wrote(file, async (stream, token) =>
					{
						await stream.WriteAsync(new byte[5000], token);
						await stream.FlushAsync(token);
						throw new InvalidOperationException("stopped half way");
					});
					failed = "no failure";
				}
				catch (InvalidOperationException ex)
				{
					failed = ex.Message;
				}
				var kept = File.ReadAllText(path) == closed;
				using var cancel = new CancellationTokenSource();
				string cancelled;
				try
				{
					Wrote(file, async (stream, token) =>
					{
						await stream.WriteAsync(new byte[10], token);
						cancel.Cancel();
					}, cancel.Token);
					cancelled = "written";
				}
				catch (OperationCanceledException)
				{
					cancelled = "cancelled";
				}
				var still = File.ReadAllText(path) == closed;
				var left = string.Join(" ", Directory.GetFiles(folder).Select(Path.GetFileName));
				File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.ReadOnly);
				var locked = $"{file.CanWrite} {Wrote(file, (_, _) => throw new InvalidOperationException("never"))} {File.ReadAllText(path) == closed}";
				File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly);
				var linked = "kept True, target changed";
				var inside = "new True, kept True";
				if (!OperatingSystem.IsWindows())
				{
					var link = Path.Combine(folder, "link.bin");
					File.CreateSymbolicLink(link, path);
					var through = Wrote(new PanelDiskFile(link), Words("through the link"));
					linked = $"kept {through && new FileInfo(link).LinkTarget is not null}, target {(File.ReadAllText(path) == "through the link" ? "changed" : "as it was")}";
					var deep = Path.Combine(held, "a.bin");
					File.WriteAllText(deep, "old");
					File.SetUnixFileMode(held, UnixFileMode.UserRead | UnixFileMode.UserExecute);
					try
					{
						var put = Wrote(new PanelDiskFile(deep), Words("new")) && File.ReadAllText(deep) == "new";
						try
						{
							Wrote(new PanelDiskFile(deep), (_, _) => throw new InvalidOperationException("stopped"));
						}
						catch (InvalidOperationException)
						{
						}
						inside = $"new {put}, kept {File.ReadAllText(deep) == "new"}";
					}
					finally
					{
						File.SetUnixFileMode(held, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
					}
				}
				IPanelFile fresh = new PanelDiskFile(Path.Combine(folder, "fresh.bin"));
				var made = $"{fresh.Length?.ToString() ?? "none"} {fresh.CanWrite} {Wrote(fresh, Words("made"))} {fresh.Length}";
				IPanelFile gone = new PanelDiskFile(Path.Combine(folder, "none", "x.bin"), said.Add);
				var nowhere = $"{gone.CanWrite} {Wrote(gone, (_, _) => throw new InvalidOperationException("never"))}";
				IPanelFile old = new OldFile([1, 2, 3, 4, 5]);
				using var copy = old.OpenSeekableAsync(default).GetAwaiter().GetResult();
				copy.Seek(3, SeekOrigin.Begin);
				var olds = $"{old.LocalPath ?? "none"} {old.CanWrite} {Wrote(old, (_, _) => throw new InvalidOperationException("never"))} {copy.CanSeek} {copy.Length} {copy.ReadByte()}";
				line = $"{facts}; seek {sought}; written {wrote}: {after}, mode {mode}; a writer that closes the stream {closing}: {closed}; a writer that fails: {failed}, the file as it was {kept}; cancelled: {cancelled}, as it was {still}; files left: {left}; read-only: {locked}; a link: {linked}; in a folder that takes no new file: {inside}; a new file: {made}; no folder: {nowhere}; said: {string.Join(" | ", said)}; a file written before: {olds}";
				return facts == "save.bin 200 True True" && sought == 196 && wrote && after == "new words/9" && mode == "640" && closing && closed == "closed by the writer"
					&& failed == "stopped half way" && kept && cancelled == "cancelled" && still && left == "save.bin" && locked == "False False True"
					&& linked == "kept True, target changed" && inside == "new True, kept True" && made == "none True True 4" && nowhere == "False False"
					&& string.Join(" | ", said) == "Not written: save.bin is read-only. | Not written: the folder of x.bin is not there." && olds == "none False False True 5 4";
			}
			finally
			{
				try
				{
					Directory.Delete(folder, true);
				}
				catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
				{
				}
			}
		}
		var written = Written();
		var real = line;
		check(written && !Planted("panel-file-torn", Written), $"PN84 a picked file with a place on disk gives its path, a stream that can seek and a way to write back that is all or nothing: a writer that fails or is cancelled leaves the file as it was, a link stays a link, the mode is kept, and nothing is left beside the file; a file written for {HostPanels.Capability} answers no path, no writing and a copy that can seek ({real}) (plant: the file is written in place, and the check fails)");
	}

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
