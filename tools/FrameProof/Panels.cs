using Is2l.Host;
using Isleep2late.Files.Services;
using Isleep2late.Files.Services.Plugins;
using Isleep2late.Plugins;

namespace Isleep2late.Files.FrameProof;

internal static partial class PanelProof
{
	private sealed class FakeView(string id, PanelNodeKind kind)
	{
		public readonly string Id = id;
		public readonly PanelNodeKind Kind = kind;
		public readonly List<FakeView> Children = [];
		public string Text = "";
		public bool Focused;
		public string Typed = "";
		public IReadOnlyList<string> Items = [];
		public int Index = -1;
		public int Filled;
		public bool On;
		public string Picture = "";
		public int Painted;
		public string Secret = "";
		public object? Own;
		public int Unplaced;
	}

	private sealed class FakeDrawer : PanelDrawer<FakeView>
	{
		public readonly List<FakeView> Root = [];
		public bool Fires;
		public long Clock;
		private readonly List<(long Due, Action Work)> waiting = [];

		protected override FakeView Make(PanelNode node) => new(node.Id, node.Kind);

		protected override void Set(FakeView view, PanelNode node, PanelNode? was)
		{
			view.Text = node.Text;
			view.On = node.Enabled;
			if (node.Kind == PanelNodeKind.Entry)
				SetEntry(view, node, was, view.Focused);
			if (node.Kind == PanelNodeKind.Picker)
				SetPicker(view, node, was);
			if (node.Kind == PanelNodeKind.Picture)
				SetPicture(view, node, was);
			if (node.Kind == PanelNodeKind.Secret)
				SetSecret(view, node, was);
			if (node.Kind == PanelNodeKind.Native && was is null)
				view.Own = Native(view, node);
			if (node.Kind == PanelNodeKind.Switch && Fires)
				Said(new PanelAct(node.Id, PanelActKind.Toggle) { On = node.On });
		}

		protected override void Unplaced(FakeView view) => view.Unplaced++;

		protected override void Fill(FakeView view, PanelNode node) => (view.Items, view.Index, view.Filled) = (node.Choices, PanelTree.Chosen(node), view.Filled + 1);

		protected override void Secret(FakeView view, PanelNode node, bool held) => view.Secret = !KeepsSecrets ? "no store" : held ? "set" : "not set";

		protected override string? Take(FakeView view)
		{
			var text = view.Typed;
			view.Typed = "";
			return text;
		}

		protected override void Pictured(FakeView view, PanelNode node, byte[]? pixels, bool fresh)
		{
			var (wide, high) = pixels is null ? (0, 0) : PanelPictures.Size(pixels) ?? (0, 0);
			var (width, height) = PanelLook.Picture(node, wide, high);
			view.Picture = $"{(pixels is null ? "none" : pixels.Length.ToString())} {width}x{height}";
			if (fresh)
				view.Painted++;
		}

		public int Puts;
		public bool Broken;

		protected override void Put(FakeView view, string text)
		{
			if (Broken)
				throw new ArgumentOutOfRangeException("length");
			Puts++;
			view.Typed = text;
		}

		protected override long Now => Clock;

		public bool RealTime;

		protected override long Stamp => RealTime ? base.Stamp : Clock;

		protected override void After(int milliseconds, Action work) => waiting.Add((Clock + milliseconds, work));

		public void Wait(int milliseconds)
		{
			Clock += milliseconds;
			foreach (var next in waiting.Where(w => w.Due <= Clock).ToList())
			{
				waiting.Remove(next);
				next.Work();
			}
		}

		public void Type(string id, string text)
		{
			ViewOf(id)!.Typed = text;
			Typed(id, text);
		}

		public void Press(string id) => Said(new PanelAct(id, PanelActKind.Press));

		protected override void Insert(FakeView? parent, int index, FakeView child) => (parent?.Children ?? Root).Insert(index, child);

		protected override void Remove(FakeView? parent, FakeView child)
		{
			child.Focused = false;
			(parent?.Children ?? Root).Remove(child);
		}

		public string Shape => string.Join(",", Root.Select(Of));

		private static string Of(FakeView v) => v.Id + (v.Children.Count == 0 ? "" : "(" + string.Join(",", v.Children.Select(Of)) + ")");
	}

	private sealed class NoAsk : IPanelAsk
	{
		public Task<bool> Confirm(string title, string text, string yes, string no) => Task.FromResult(false);

		public Task<string?> Prompt(string title, string text, string initial) => Task.FromResult<string?>(null);

		public Task<IReadOnlyList<IPanelFile>> PickFiles(string title, IReadOnlyList<string> patterns, bool many) => Task.FromResult<IReadOnlyList<IPanelFile>>([]);

		public Task<string?> PickFolder(string title) => Task.FromResult<string?>(null);

		public void Status(string line)
		{
		}
	}

	private sealed class Screen(Func<IReadOnlyList<PanelNode>> view, Func<PanelAct, Task>? act = null) : IPanelScreen
	{
		public bool Closed;

		public IReadOnlyList<PanelNode> View() => view();

		public Task ActAsync(PanelAct a, CancellationToken token) => act?.Invoke(a) ?? Task.CompletedTask;

		public void Dispose() => Closed = true;
	}

	private sealed class Provider(Func<string, IPanelParts, IPanelScreen?> open) : IPanelProvider
	{
		public int Opens;

		public int Contract => HostPanels.Contract;

		public IPanelScreen? Open(string surface, IPanelParts parts)
		{
			Opens++;
			return open(surface, parts);
		}
	}

	private static PanelNode Text(string id, string text = "") => new(id, PanelNodeKind.Text) { Text = text.Length == 0 ? id : text };

	private static Provider Says(string line, Func<PanelAct, Task>? act = null) =>
		new((_, _) => new Screen(() => [Text("line", line), new PanelNode("press", PanelNodeKind.Button) { Text = "Press" }], act));

	private class Counted<T>(IReadOnlyList<T> all) : IReadOnlyList<T>
	{
		public int Reads;

		public int Count => all.Count;

		public T this[int index] => all[index];

		public IEnumerator<T> GetEnumerator()
		{
			Reads++;
			return all.GetEnumerator();
		}

		System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
	}

	private sealed class Counted(IReadOnlyList<PanelNode> all) : Counted<PanelNode>(all);

	private static PanelNode[] Nested(int levels)
	{
		var inside = Text("d" + (levels - 1));
		for (var i = levels - 2; i >= 0; i--)
			inside = new PanelNode("d" + i, PanelNodeKind.Group) { Children = [inside] };
		return [inside];
	}

	private static SlotOwner Who(string id, bool seeded) => new(id, id, "1.0.0", seeded, true, false, []);

	private static bool Planted(string plant, Func<bool> check)
	{
		PluginHost2.ProofPlant = plant;
		try
		{
			return check();
		}
		catch (Exception)
		{
			return false;
		}
		finally
		{
			PluginHost2.ProofPlant = "";
		}
	}

	private static int slots;

	private static HostSlot<IPanelProvider> Slot(IPanelProvider? builtIn) => PluginSlots.Define(HostPanels.SlotOf("proof-" + ++slots), SlotTrust.Trusted, builtIn);

	private static (PanelSurface Surface, List<string> Log, List<string> Drawn) Seat(HostSlot<IPanelProvider> slot, string surface = "section")
	{
		var log = new List<string>();
		var drawn = new List<string>();
		var made = new PanelSurface(slot, surface, new PanelHead("desktop", new NoAsk(), work => work()) { Log = log.Add }, tree => drawn.Add(string.Join("|", PanelTree.All(tree).Select(n => n.Text))));
		return (made, log, drawn);
	}

	public static void Run(Action<bool, string> check)
	{
		check(PanelTree.Problem([Text("a"), new PanelNode("g", PanelNodeKind.Group) { Children = [Text("a")] }]) is { } twice && twice.Contains("used twice", StringComparison.Ordinal) && PanelTree.Problem([Text(" ")]) is not null && PanelTree.Problem([Text("a"), Text("b")]) is null,
			"PN1 a described panel whose tree uses an id twice, or leaves one empty, is refused with the id");

		PanelNode[] Tree(string status, bool extra) =>
		[
			Text("head"),
			.. extra ? [Text("extra")] : Array.Empty<PanelNode>(),
			new("row", PanelNodeKind.Row) { Children = [new("entry", PanelNodeKind.Entry) { Value = "kept" }, new("go", PanelNodeKind.Button) { Text = "Go" }] },
			Text("status", status),
		];
		var equal = new FakeDrawer();
		equal.Draw(Tree("one", false));
		var (made, changes) = (equal.Made, equal.Changes);
		equal.Draw(Tree("one", false));
		check(made == 5 && equal.Made == made && equal.Changes == changes, $"PN2 drawing an equal tree again makes no view and no change ({made} views made once, {equal.Changes - changes} changes the second time)");

		var focusLine = "";
		bool Focus()
		{
			var d = new FakeDrawer();
			d.Draw(Tree("one", false));
			var entry = d.ViewOf("entry")!;
			entry.Focused = true;
			entry.Typed = "half a wor";
			d.Draw(Tree("two", true));
			d.Draw(Tree("three", false));
			var same = ReferenceEquals(entry, d.ViewOf("entry")) && entry is { Focused: true, Typed: "half a wor" };
			focusLine = $"{d.Shape}, {d.ViewOf("status")!.Text}, typed \"{d.ViewOf("entry")!.Typed}\"";
			return same && d.Shape == "head,row(entry,go),status" && d.ViewOf("status")!.Text == "three";
		}
		var focus = Focus();
		var focusReal = focusLine;
		check(focus && !Planted("panel-rebuild-all", Focus), $"PN3 a focused entry keeps its view and the text being typed while lines around it come, go and change ({focusReal}) (plant: every draw makes all views again, and the check fails)");

		var fired = 0;
		bool Quiet()
		{
			fired = 0;
			var d = new FakeDrawer { Fires = true, Act = _ => fired++ };
			d.Draw([new PanelNode("s", PanelNodeKind.Switch) { On = false }]);
			d.Draw([new PanelNode("s", PanelNodeKind.Switch) { On = true }]);
			return fired == 0;
		}
		check(Quiet() && !Planted("panel-self-firing", Quiet), "PN4 setting a switch from the tree raises no act (plant: the guard is off, and the check fails)");

		var moves = new FakeDrawer();
		moves.Draw([Text("a"), Text("b"), Text("c")]);
		var b = moves.ViewOf("b");
		moves.Draw([Text("c"), Text("b"), Text("d")]);
		var snap = new FakeDrawer();
		snap.Draw([new PanelNode("s", PanelNodeKind.Switch) { On = true }]);
		var before = snap.Changes;
		snap.Touch("s");
		snap.Draw([new PanelNode("s", PanelNodeKind.Switch) { On = true }]);
		check(moves.Shape == "c,b,d" && ReferenceEquals(b, moves.ViewOf("b")) && moves.ViewOf("a") is null && snap.Changes == before + 1, $"PN5 lines are moved by id without being made again ({moves.Shape}), and a control the user changed is set back when the tree still says the old value");

		var strange = new PanelNode("later", (PanelNodeKind) 90) { Text = "from a later contract" };
		check(!FakeDrawer.Known(strange.Kind) && PanelTree.Print([strange]) == "90 later \"from a later contract\"\n", "PN6 a node of a kind this host does not know prints its text");

		var nullLine = "";
		bool NextOnNull()
		{
			var slot = Slot(Says("built-in"));
			using var only = PluginSlots.Fill(Who("user.partial", false), slot.Name, new Provider((s, _) => s == "page" ? new Screen(() => [Text("line", "user page")]) : null));
			using var seeded = PluginSlots.Fill(Who("seed.whole", true), slot.Name, Says("seed"));
			var (section, _, a) = Seat(slot);
			var (page, _, p) = Seat(slot, "page");
			section.DrawNow();
			page.DrawNow();
			nullLine = $"section: {a[^1]}, page: {p[^1]}";
			return a[^1] == "seed|Press" && p[^1] == "user page" && slot.Fillers.All(f => f.Fault is null);
		}
		var nullOk = NextOnNull();
		var nullReal = nullLine;
		check(nullOk && !Planted("panel-null-blank", NextOnNull), $"PN7 a provider that has no screen for a surface is passed over without a fault: the next one draws it ({nullReal}) (plant: the surface stays blank, and the check fails)");

		string Fall(IPanelProvider bad)
		{
			var slot = Slot(Says("built-in"));
			using var filled = PluginSlots.Fill(Who("seed.bad", true), slot.Name, bad);
			var (surface, log, drawn) = Seat(slot);
			surface.DrawNow();
			surface.DrawNow();
			return $"{drawn[^1]}; {log.Count(l => l.Contains(" failed ", StringComparison.Ordinal))} line; {log[^1][(log[^1].LastIndexOf(':') + 2)..]}; faulted {slot.Fillers[0].Fault is not null}";
		}
		const string Fell = "built-in|Press; 1 line; drawn by the built-in one; faulted True";
		var opens = Fall(new Provider((_, _) => throw new InvalidOperationException("no")));
		var views = Fall(new Provider((_, _) => new Screen(() => throw new InvalidOperationException("no"))));
		var doubled = Fall(new Provider((_, _) => new Screen(() => [Text("x"), Text("x")])));
		check(opens == Fell && views == Fell && doubled == Fell, $"PN8 a provider that throws while it opens, throws while it describes itself or uses an id twice is set aside until restart with one failure line, the built-in copy draws, and the log names who drew ({opens})");

		var knotLine = "";
		bool Knots()
		{
			static string Drawn(IReadOnlyList<PanelNode> tree)
			{
				var slot = Slot(Says("built-in"));
				using var filled = PluginSlots.Fill(Who("seed.knot", true), slot.Name, new Provider((_, _) => new Screen(() => tree)));
				var (surface, log, drawn) = Seat(slot);
				surface.DrawNow();
				surface.DrawNow();
				var told = log.Where(l => l.Contains("described itself wrongly", StringComparison.Ordinal)).ToList();
				return $"{drawn[^1]}, {told.Count} line, {(told.Count == 0 ? "" : told[0][(told[0].LastIndexOf(": ", StringComparison.Ordinal) + 2)..told[0].LastIndexOf(");", StringComparison.Ordinal)])}";
			}
			var itself = new List<PanelNode>();
			itself.Add(new("g", PanelNodeKind.Group) { Children = itself });
			var round = new List<PanelNode>();
			round.Add(new("a", PanelNodeKind.Group) { Children = [new("b", PanelNodeKind.Fold) { Children = round }] });
			var shared = new Counted([Text("leaf")]);
			var all = new List<Counted> { shared };
			for (var i = 0; i < 10; i++)
				all.Add(shared = new([new("l" + i, PanelNodeKind.Group) { Children = shared }, new("r" + i, PanelNodeKind.Group) { Children = shared }]));
			var many = Drawn(shared);
			knotLine = string.Join("; ", Drawn(itself), Drawn(round), Drawn(Nested(100_000)), Drawn(Nested(PanelTree.Deepest + 1)), many, $"{all.Max(c => c.Reads)} read");
			return knotLine == "built-in|Press, 1 line, the id g is used twice; built-in|Press, 1 line, the id a is used twice; built-in|Press, 1 line, d32 is more than 32 levels deep; built-in|Press, 1 line, d32 is more than 32 levels deep; built-in|Press, 1 line, the id leaf is used twice; 2 read";
		}
		var knots = Knots();
		var knotReal = knotLine;
		static List<PanelNode> Knot()
		{
			var both = new List<PanelNode>();
			both.AddRange([new("one", PanelNodeKind.Group) { Children = both }, new("two", PanelNodeKind.Group) { Children = both }]);
			return both;
		}
		var both = Knot();
		var steep = Nested(100_000);
		var fullDepth = Seat(Slot(new Provider((_, _) => new Screen(() => Nested(PanelTree.Deepest)))));
		fullDepth.Surface.DrawNow();
		var rowList = new Counted<PanelLine>([new("r", "row")]);
		PanelTree.Taken([.. Enumerable.Range(0, 50).Select(i => new PanelNode("t" + i, PanelNodeKind.List) { Rows = rowList })]);
		check(knots && PanelTree.All(both).Count() == 2 && PanelTree.Print(both) == "Group one\nGroup two\n" && PanelTree.Find(both, "three") is null && !PanelTree.Usable(both, "three") && PanelTree.Shown(both, "two") == "two" && PanelTree.Marks(both).Count == 0 && PanelTree.Same(both, Knot())
			&& PanelTree.All(steep).Count() == PanelTree.Deepest && PanelTree.Same(steep, Nested(100_000)) && PanelTree.All(fullDepth.Surface.Last).Count() == PanelTree.Deepest && rowList.Reads == 1 && !Planted("panel-tree-unchecked", Knots),
			$"PN54 a tree that holds itself, shares one list between nodes of many levels or is more than {PanelTree.Deepest} levels deep is refused with one line without being read again and again, and no walk of a tree runs away; rows that many lists share are copied once ({knotReal}) (plant: the tree is taken unchecked, and the check fails)");

		var ownLine = "";
		bool OwnId()
		{
			var drawer = new FakeDrawer();
			var log = new List<string>();
			using var surface = PanelSurface.Of(new Provider((_, _) => new Screen(() => [Text(PanelSurface.FaultId, "mine"), new("go", PanelNodeKind.Button)], _ => throw new InvalidOperationException("no"))), new PanelHead("desktop", new NoAsk(), work => work()) { Log = log.Add }, drawer.Draw);
			surface.DrawNow();
			surface.ActAsync(new PanelAct("go", PanelActKind.Press)).GetAwaiter().GetResult();
			surface.DrawNow();
			ownLine = $"{drawer.Shape}, {log[0].Contains("the id surface.fault is the app's own", StringComparison.Ordinal)}";
			return ownLine == "surface.fault, True";
		}
		var ownId = OwnId();
		var ownReal = ownLine;
		check(ownId && !Planted("panel-fault-id-taken", OwnId), $"PN59 a tree that uses the id of the app's own reason line is refused with one line, so a failing act cannot put that id there twice ({ownReal}) (plant: the id is taken, and the check fails)");

		var guardLine = "";
		bool Guarded()
		{
			var slot = Slot(new Provider((_, _) => new Screen(() => throw new InvalidOperationException("the copy fails"))));
			var (surface, _, drawn) = Seat(slot);
			surface.DrawNow();
			guardLine = drawn[^1];
			var slot2 = Slot(new Provider((_, _) => throw new InvalidOperationException("the copy does not open")));
			var (surface2, _, drawn2) = Seat(slot2);
			surface2.DrawNow();
			return drawn[^1].Contains("the copy fails", StringComparison.Ordinal) && drawn2[^1].Contains("the copy does not open", StringComparison.Ordinal) && surface.Last is [{ Id: PanelSurface.FaultId }];
		}
		var guarded = Guarded();
		var guardReal = guardLine;
		check(guarded && !Planted("panel-builtin-unguarded", Guarded), $"PN9 when the built-in copy fails too, its place shows one line with the reason and nothing is thrown ({guardReal}) (plant: the built-in copy is not guarded, and the check fails)");

		var runs = 0;
		var actLine = "";
		bool Once()
		{
			runs = 0;
			var slot = Slot(Says("built-in"));
			using var filled = PluginSlots.Fill(Who("seed.acts", true), slot.Name, Says("seed", _ => { runs++; throw new IOException("the download stopped"); }));
			var (surface, _, drawn) = Seat(slot);
			surface.DrawNow();
			surface.ActAsync(new PanelAct("press", PanelActKind.Press)).GetAwaiter().GetResult();
			actLine = $"{runs} run; {drawn[^1]}";
			return runs == 1 && drawn[^1].Contains("the download stopped", StringComparison.Ordinal) && drawn[^1].EndsWith("seed|Press", StringComparison.Ordinal) && slot.Fillers[0].Fault is null;
		}
		var once = Once();
		var onceReal = actLine;
		check(once && !Planted("panel-act-retried", Once), $"PN10 an act that throws runs once: the reason is shown above the panel, the add-on keeps its place and nothing is tried again ({onceReal}) (plant: the act is tried again, and the check fails)");

		runs = 0;
		{
			var slot = Slot(Says("built-in", _ => { runs++; return Task.CompletedTask; }));
			using var filled = PluginSlots.Fill(Who("seed.old", true), slot.Name, Says("seed", _ => throw new MissingMethodException("gone")));
			var (surface, _, drawn) = Seat(slot);
			surface.DrawNow();
			surface.ActAsync(new PanelAct("press", PanelActKind.Press)).GetAwaiter().GetResult();
			check(runs == 0 && slot.Fillers[0].Fault is not null && drawn[^1].EndsWith("built-in|Press", StringComparison.Ordinal) && drawn[^1].Contains("gone", StringComparison.Ordinal), $"PN11 an act that fails to bind to the host sets the add-on aside; the built-in copy draws and does not run the act ({drawn[^1]})");
		}

		{
			var gate = new TaskCompletionSource();
			var ran = new List<string>();
			var slot = Slot(new Provider((_, _) => new Screen(() => [new("long", PanelNodeKind.Button), new("other", PanelNodeKind.Button), new("stop", PanelNodeKind.Button) { Overlaps = true }, new("off", PanelNodeKind.Button) { Enabled = false }],
				a => { ran.Add(a.Id); if (a.Id == "stop") gate.SetResult(); return a.Id == "long" ? gate.Task : Task.CompletedTask; })));
			var (surface, _, _) = Seat(slot);
			surface.DrawNow();
			var first = surface.ActAsync(new PanelAct("long", PanelActKind.Press));
			surface.ActAsync(new PanelAct("other", PanelActKind.Press)).GetAwaiter().GetResult();
			surface.ActAsync(new PanelAct("off", PanelActKind.Press)).GetAwaiter().GetResult();
			surface.ActAsync(new PanelAct("absent", PanelActKind.Press)).GetAwaiter().GetResult();
			surface.ActAsync(new PanelAct("stop", PanelActKind.Press)).GetAwaiter().GetResult();
			first.GetAwaiter().GetResult();
			check(ran.SequenceEqual(["long", "stop"]) && !surface.Busy, $"PN12 one act at a time: while one runs only a control marked as overlapping gets through, and a disabled or unknown control never does (ran: {string.Join(", ", ran)})");
		}

		{
			var work = new Queue<Action>();
			var looks = 0;
			IPanelParts? held = null;
			var screen = new Screen(() => { looks++; return [Text("a")]; });
			var slot = Slot(new Provider((_, parts) => { held = parts; return screen; }));
			var surface = new PanelSurface(slot, "section", new PanelHead("desktop", new NoAsk(), work.Enqueue), _ => { });
			surface.DrawNow();
			for (var i = 0; i < 20; i++)
				held!.Changed();
			var queued = work.Count;
			while (work.TryDequeue(out var next))
				next();
			var merged = looks == 2 && queued == 1;
			surface.Visible = false;
			held!.Changed();
			var still = work.Count == 0;
			surface.Visible = true;
			var back = work.Count == 1;
			surface.Dispose();
			work.Dequeue()();
			check(merged && still && back && looks == 2 && screen.Closed, "PN13 twenty changes in one turn make one new description, a hidden surface waits until it is shown, and a closed one is never asked again");
		}

		{
			var slot = Slot(Says("built-in"));
			var (surface, _, drawn) = Seat(slot);
			surface.DrawNow();
			var filled = PluginSlots.Fill(Who("seed.late", true), slot.Name, Says("seed"));
			surface.DrawNow();
			var late = drawn[^1];
			filled.Dispose();
			surface.DrawNow();
			check(late == "seed|Press" && drawn[^1] == "built-in|Press", $"PN14 an add-on that fills the slot after the panel was drawn takes the place at the next draw, and the built-in copy returns when it goes ({late}, then {drawn[^1]})");
		}

		Entries(check);

		var caps = PluginHost2.Capabilities(PluginApi.HeadDesktop, true);
		var (asks, said) = PluginManifest.Parse("{\"schema\":\"is2l-plugin/2\",\"id\":\"proof.product\",\"name\":\"Product add-on\",\"version\":\"1.0.0\",\"kind\":\"panel\",\"api\":2,\"frame\":\"1.0.6\",\"heads\":[\"desktop\"],\"requires\":{\"capabilities\":[\"host/1\",\"panel/1\",\"files.ports/1\"]},\"assembly\":\"P.dll\",\"files\":[{\"path\":\"P.dll\",\"sha256\":\"" + new string('0', 64) + "\"}]}");
		var refused = asks is null ? said : PluginHost2.Admit(asks, SignatureCheck.None, PluginApi.HeadDesktop, true);
		check(caps.Offered.Contains(HostPanels.Capability) && HostInfo.ProductCapabilities.Length == 0 && refused is not null && refused.EndsWith("does not offer files.ports/1", StringComparison.Ordinal), $"PN15 the frame offers {HostPanels.Capability}, and an add-on that needs a product's own ports is refused in the bare kit with the reason ({refused})");

		Wider(check);
	}
	private sealed class Desk
	{
		public readonly FakeDrawer Drawer = new();
		public readonly PanelSurface Surface;
		public readonly List<string> Ran = [];
		public readonly Dictionary<string, TaskCompletionSource> Gates = [];
		public Func<IReadOnlyList<PanelNode>> View;
		public Action<PanelAct>? Does;

		private readonly Queue<Action> posts = [];

		public void Turn()
		{
			while (posts.TryDequeue(out var next))
				next();
		}

		public int Deepest;

		private int depth;

		private void AtOnce(Action work)
		{
			Deepest = Math.Max(Deepest, ++depth);
			if (depth < 40)
				work();
			depth--;
		}

		public Desk(Func<IReadOnlyList<PanelNode>> view, bool queues = false)
		{
			View = view;
			Surface = new PanelSurface(Slot(new Provider((_, _) => new Screen(() => View(), async a =>
			{
				Ran.Add(a.Text is { } text ? $"{a.Id}{(a.Kind == PanelActKind.Edit ? "~" : "=")}{text}" : a.Id);
				Does?.Invoke(a);
				if (Gates.TryGetValue(a.Id, out var gate))
					await gate.Task;
			}))), "section", new PanelHead("desktop", new NoAsk(), queues ? posts.Enqueue : AtOnce), Drawer.Draw);
			Drawer.Act = act => _ = Surface.ActAsync(act, Drawer.Action);
			Drawer.Keeps = Surface.Keeps;
			Surface.DrawNow();
		}

		public TaskCompletionSource Slow(string id) => Gates[id] = new TaskCompletionSource();

		public string Said => string.Join(", ", Ran);
	}

	private sealed class Box(FakeDrawer drawer, PanelNode node)
	{
		public int At;
		public int From;
		public int Inside;
		public int Beyond;
		private readonly Stack<(string Text, int At)> back = [];

		public string Text => drawer.ViewOf(node.Id)!.Typed;

		private void Change(string text, int at)
		{
			back.Push((Text, At));
			Take(text, at);
		}

		private void Take(string text, int at)
		{
			drawer.ViewOf(node.Id)!.Typed = text;
			var puts = drawer.Puts;
			drawer.Typed(node.Id, text, true);
			Inside += drawer.Puts == puts ? 0 : 1;
			Beyond += at <= Text.Length ? 0 : 1;
			At = From = Math.Min(at, Text.Length);
		}

		public void Letter(string key)
		{
			if (key == "\n" && node.Lines <= 1 || !PanelInputs.Takes(node, Text, From, At, key))
				return;
			var (low, high) = (Math.Min(From, At), Math.Max(From, At));
			if (PanelInputs.TooLong(node, Text, From, At, key))
				Paste(key);
			else if (PanelInputs.BoxLimit(node) is var most && (most == 0 || Text.Length - (high - low) < most))
				Change(Text[..low] + key + Text[high..], low + key.Length);
		}

		public void Paste(string text)
		{
			var (next, at) = PanelInputs.Pasted(node, Text, From, At, text);
			Change(next, at);
		}

		public void Erase(bool behind)
		{
			var (low, high) = (Math.Min(From, At), Math.Max(From, At));
			if (low == high)
				(low, high) = behind ? (low, Math.Min(Text.Length, high + 1)) : (Math.Max(0, low - 1), high);
			if (low < high)
				Change(Text[..low] + Text[high..], low);
		}

		public void Undo()
		{
			if (back.TryPop(out var last))
				Take(last.Text, last.At);
		}

		public void Settled()
		{
			back.Clear();
			At = From = Text.Length;
		}
	}

	private static void Before(System.Text.StringBuilder text, IReadOnlyList<PanelNode> tree, int depth)
	{
		foreach (var n in tree)
		{
			text.Append('\t', depth).Append(n.Kind).Append(' ').Append(n.Id);
			if (n.Text.Length > 0)
				text.Append(" \"").Append(Line(n.Text)).Append('"');
			if (n.Kind is PanelNodeKind.Switch or PanelNodeKind.Check or PanelNodeKind.Fold)
				text.Append(n.On ? " on" : " off");
			if (n.Kind == PanelNodeKind.Picker)
				text.Append(" [").Append(string.Join(" | ", n.Choices.Select((c, i) => (i == n.Index ? "*" : "") + Line(c)))).Append(']');
			if (n.Value is { } value)
				text.Append(" value \"").Append(Line(value)).Append('"');
			if (n.Part is { } part)
				text.Append(" part ").Append(part.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
			if (!n.Enabled)
				text.Append(" disabled");
			if (n.Ink != PanelInk.Text)
				text.Append(' ').Append(n.Ink);
			if (n.Role != PanelRole.Plain)
				text.Append(' ').Append(n.Role);
			if (n.Tip is { } tip)
				text.Append(" tip \"").Append(Line(tip)).Append('"');
			text.Append('\n');
			Before(text, n.Children, depth + 1);
		}
	}

	private static string Line(string text) => text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);

	private static PanelNode[] Form(string value = "", int revision = 0, bool go = true) =>
	[
		new("name", PanelNodeKind.Entry) { Value = value, Revision = revision },
		new("go", PanelNodeKind.Button) { Text = "Go", Enabled = go },
		new("clear", PanelNodeKind.Button) { Text = "Clear" },
		new("long", PanelNodeKind.Button) { Text = "Long" },
	];

	private static void Entries(Action<bool, string> check)
	{
		var line = "";
		bool First()
		{
			var desk = new Desk(() => Form());
			desk.Drawer.Type("name", "abc");
			desk.Drawer.NextAction();
			desk.Drawer.Press("go");
			desk.Drawer.NextAction();
			desk.Drawer.Press("go");
			line = desk.Said;
			return line == "name=abc, go, go";
		}
		var first = First();
		var real = line;
		check(first && !Planted("panel-entry-late", First), $"PN16 text typed in an entry reaches the add-on before the press that follows it, even when the entry never lost the focus, and only once ({real}) (plant: the entry is not committed first, and the check fails)");

		bool Held()
		{
			var desk = new Desk(() => Form());
			var gate = desk.Slow("name");
			desk.Drawer.Type("name", "abc");
			desk.Drawer.NextAction();
			desk.Drawer.Left("name");
			desk.Drawer.Press("go");
			desk.Drawer.Press("clear");
			desk.Drawer.NextAction();
			desk.Drawer.Press("clear");
			var early = desk.Said;
			gate.SetResult();
			line = $"{early}; then {desk.Said}";
			return early == "name=abc" && desk.Said == "name=abc, go" && !desk.Surface.Busy;
		}
		var held = Held();
		real = line;
		check(held && !Planted("panel-press-lost", Held), $"PN17 a press made by the tap that commits an entry waits for that commit and runs once; a second press, and a press of a later tap, are dropped as before ({real}) (plant: the press is dropped, and the check fails)");

		bool Dropped()
		{
			var desk = new Desk(() => Form());
			var gate = desk.Slow("long");
			desk.Drawer.Press("long");
			desk.Drawer.Type("name", "abc");
			desk.Drawer.NextAction();
			desk.Drawer.Press("clear");
			desk.Drawer.NextAction();
			desk.Drawer.Press("long");
			var early = desk.Said;
			gate.SetResult();
			line = $"{early}; then {desk.Said}";
			return early == "long" && desk.Said == "long, name=abc";
		}
		var dropped = Dropped();
		real = line;
		check(dropped && !Planted("panel-press-queued", Dropped), $"PN18 a press made while another act runs is dropped, never run later, also when it follows typing; the typed text itself is kept and given when the act ends ({real}) (plant: every press is queued, and the check fails)");

		string Changed(Func<IReadOnlyList<PanelNode>> after)
		{
			var desk = new Desk(() => Form("old"));
			var gate = desk.Slow("long");
			desk.Drawer.Press("long");
			desk.Drawer.Type("name", "abc");
			desk.Drawer.Left("name");
			desk.View = after;
			gate.SetResult();
			return $"{desk.Said} \"{desk.Drawer.ViewOf("name")?.Typed}\"";
		}
		var other = Changed(() => Form("another"));
		var raised = Changed(() => Form("old", 1));
		var gone = Changed(() => [Text("name")]);
		var same = Changed(() => Form("old"));
		check(other == "long \"another\"" && raised == "long \"old\"" && gone == "long \"\"" && same == "long, name=abc \"abc\"", $"PN19 text kept for later is given only while its entry is still the same: a new value, a raised revision or another node drops it ({same}; {other}; {raised}; {gone})");

		var failing = new Desk(() => Form());
		var stop = failing.Slow("name");
		failing.Drawer.Type("name", "bad");
		failing.Drawer.NextAction();
		failing.Drawer.Press("go");
		stop.SetException(new InvalidOperationException("not a name"));
		var refusing = new Desk(() => Form());
		var allowed = refusing.Slow("name");
		refusing.Drawer.Type("name", "abc");
		refusing.Drawer.NextAction();
		refusing.Drawer.Press("go");
		refusing.View = () => Form("abc", 0, false);
		allowed.SetResult();
		check(failing.Said == "name=bad" && failing.Surface.Last[0].Text.Contains("not a name", StringComparison.Ordinal) && refusing.Said == "name=abc", $"PN20 the waiting press is not made when the commit failed or when the commit turned its button off ({failing.Said}; {refusing.Said})");

		static PanelNode[] Live(string value = "", int revision = 0) => [Form(value, revision)[0] with { LiveAfter = 50 }, .. Form()[1..], new("stop", PanelNodeKind.Button) { Overlaps = true }];
		static (Desk Desk, TaskCompletionSource Edit, Func<string> Text) Telling(bool echoes = false)
		{
			var value = "";
			var desk = new Desk(() => Live(value));
			if (echoes)
				desk.Does = a => value = a.Text ?? value;
			var edit = desk.Slow("name");
			desk.Drawer.Type("name", "ab");
			desk.Drawer.Wait(50);
			desk.Surface.DrawNow();
			desk.Drawer.Type("name", "abc");
			return (desk, edit, () => $"{desk.Said} \"{desk.Drawer.ViewOf("name")!.Typed}\"");
		}
		static void Click(Desk desk, string id)
		{
			desk.Drawer.NextAction();
			desk.Drawer.Left("name");
			desk.Drawer.Press(id);
		}
		string Behind(bool echoes)
		{
			var (desk, edit, text) = Telling(echoes);
			Click(desk, "go");
			desk.Drawer.Press("clear");
			Click(desk, "clear");
			desk.Surface.DrawNow();
			var early = text();
			var commit = desk.Slow("name");
			edit.SetResult();
			var between = desk.Said;
			Click(desk, "clear");
			commit.SetResult();
			return $"{early}; {between}; {text()}";
		}
		bool Told()
		{
			line = Behind(false);
			return line == "name~ab \"abc\"; name~ab, name=abc; name~ab, name=abc, go \"abc\"" && Behind(true) == line;
		}
		var told = Told();
		real = line;
		check(told && !Planted("panel-press-behind-live", Told), $"PN40 a press whose own typing is committed while the add-on is still being told a live change waits for that change and for the commit, runs once, and sees the committed text, also when the add-on takes over what it is told; every further press is dropped ({real}) (plant: the press is dropped, and the check fails)");

		string Behind2(Action<Desk> then)
		{
			var (desk, edit, text) = Telling();
			var gate = desk.Slow("stop");
			then(desk);
			edit.TrySetResult();
			gate.SetResult();
			return desk.Said;
		}
		var acting = Behind2(desk =>
		{
			desk.Drawer.NextAction();
			desk.Drawer.Press("stop");
			desk.Drawer.Type("name", "abcd");
			Click(desk, "go");
		});
		var keyed = Behind2(desk =>
		{
			desk.Drawer.NextAction();
			desk.Drawer.Left("name");
			desk.Drawer.NextAction();
			desk.Drawer.Press("go");
		});
		var untyped = Behind2(desk =>
		{
			desk.Drawer.Cancel("name");
			desk.Drawer.NextAction();
			desk.Drawer.Press("go");
		});
		var longer = new Desk(() => Live());
		var held2 = longer.Slow("long");
		longer.Drawer.Press("long");
		longer.Drawer.Type("name", "ab");
		longer.Drawer.Wait(50);
		Click(longer, "go");
		held2.SetResult();
		check(acting == "name~ab, stop, name=abcd" && keyed == "name~ab, name=abc" && untyped == "name~ab, name~" && longer.Said == "long, name=ab", $"PN41 a press is not kept behind an act of the user, nor when an earlier key or tap committed the text, nor when there is no text to commit; a press that may overlap does not wait for a live change ({acting}; {keyed}; {untyped}; {longer.Said})");

		var after = Telling();
		Click(after.Desk, "go");
		after.Desk.Drawer.NextAction();
		after.Desk.Drawer.Type("name", "abcd");
		after.Desk.Drawer.Commit("name");
		after.Edit.SetResult();
		var broke = Telling();
		Click(broke.Desk, "go");
		broke.Desk.Gates.Clear();
		broke.Edit.SetException(new InvalidOperationException("cannot search"));
		var refused2 = Telling();
		Click(refused2.Desk, "go");
		var commits2 = refused2.Desk.Slow("name");
		refused2.Edit.SetResult();
		commits2.SetException(new InvalidOperationException("not a name"));
		var replaced = Telling();
		Click(replaced.Desk, "go");
		replaced.Desk.View = () => Live("other", 1);
		replaced.Edit.SetResult();
		var shut = Telling();
		Click(shut.Desk, "go");
		shut.Desk.View = () => [Live()[0] with { Enabled = false }, .. Live()[1..]];
		shut.Edit.SetResult();
		shut.Desk.View = () => Live();
		shut.Desk.Surface.DrawNow();
		check(after.Desk.Said == "name~ab, name=abc, go, name=abcd" && broke.Desk.Said == "name~ab, name=abc, go" && refused2.Desk.Said == "name~ab, name=abc" && replaced.Text() == "name~ab \"other\"" && shut.Desk.Said == "name~ab, name=abc",
			$"PN42 the waiting press follows the text it was made with, before any later text; it is still made when only the live change failed, and never when the commit failed, was replaced by a new value or could not be given at once ({after.Desk.Said}; {broke.Desk.Said}; {refused2.Desk.Said}; {replaced.Text()}; {shut.Desk.Said})");

		static PanelNode[] Beside(string value = "") => [Live(value)[0] with { Overlaps = true }, .. Live()[1..]];
		static (Desk Desk, TaskCompletionSource Edit) BesideTelling(TaskCompletionSource? commit = null)
		{
			var desk = new Desk(() => Beside());
			var edit = desk.Slow("name");
			desk.Drawer.Type("name", "ab");
			desk.Drawer.Wait(50);
			if (commit is null)
				desk.Gates.Remove("name");
			else
				desk.Gates["name"] = commit;
			return (desk, edit);
		}
		bool Beside2()
		{
			var (at, edit) = BesideTelling();
			Click(at, "go");
			Click(at, "clear");
			var early = at.Said;
			edit.SetResult();
			var commit = new TaskCompletionSource();
			var (held3, edit3) = BesideTelling(commit);
			Click(held3, "go");
			edit3.SetResult();
			var during = held3.Said;
			commit.SetResult();
			line = $"{early}; {at.Said} | {during}; {held3.Said}";
			return line == "name~ab, name=ab; name~ab, name=ab, go | name~ab, name=ab; name~ab, name=ab, go";
		}
		var beside = Beside2();
		real = line;
		var (over, overEdit) = BesideTelling();
		Click(over, "stop");
		var overAtOnce = over.Said;
		overEdit.SetResult();
		var overCommit = new TaskCompletionSource();
		var (over2, _) = BesideTelling(overCommit);
		Click(over2, "stop");
		var overHeld = over2.Said;
		overCommit.SetResult();
		var (blocked, blockedEdit) = BesideTelling();
		var blockedStop = blocked.Slow("stop");
		blocked.Drawer.NextAction();
		blocked.Drawer.Press("stop");
		blocked.Drawer.Type("name", "abc");
		Click(blocked, "go");
		blockedStop.SetResult();
		blockedEdit.SetResult();
		check(beside && overAtOnce == "name~ab, name=ab, stop" && over.Said == overAtOnce && overHeld == "name~ab, name=ab" && over2.Said == "name~ab, name=ab, stop" && blocked.Said == "name~ab, name=ab, stop, name=abc" && !Planted("panel-press-behind-told", Beside2),
			$"PN46 when an entry with Overlaps commits beside its own live change, the press of that action waits for the live change and for the commit, whichever ends last, and runs once; a press with Overlaps waits for the commit only, and behind an act of the user the press is dropped ({real}; {overHeld}; {blocked.Said}) (plant: a press whose commit has ended is dropped, and the check fails)");

		string Start(bool live, bool ended)
		{
			var desk = new Desk(() => live ? Live() : [.. Form(), Live()[^1]]);
			var first = desk.Slow("name");
			desk.Drawer.Type("name", "ab");
			desk.Drawer.Wait(50);
			Click(desk, "go");
			var stop2 = desk.Slow("stop");
			if (ended)
				desk.Gates.Remove("stop");
			desk.Drawer.NextAction();
			desk.Drawer.Press("stop");
			first.SetResult();
			desk.Surface.DrawNow();
			stop2.SetResult();
			desk.Surface.DrawNow();
			return desk.Said;
		}
		string Then(bool slow)
		{
			PanelNode opens = new("pick", PanelNodeKind.Picker) { FillOnOpen = true, Overlaps = true };
			var desk = new Desk(() => [.. Beside(), opens]);
			var edit = desk.Slow("name");
			desk.Drawer.Type("name", "ab");
			desk.Drawer.Wait(50);
			desk.Gates.Clear();
			Click(desk, "go");
			desk.Drawer.NextAction();
			desk.Drawer.Type("name", "abc");
			desk.Drawer.Wait(50);
			desk.Drawer.NextAction();
			desk.Drawer.Opened("pick");
			var early = desk.Said;
			var go = slow ? desk.Slow("go") : null;
			edit.SetResult();
			var beside = desk.Said;
			go?.SetResult();
			return desk.Said == beside ? $"{early}; {beside}" : $"{early}; {beside}; {desk.Said}";
		}
		bool Ordered()
		{
			line = string.Join(" | ", Start(false, true), Start(false, false), Start(true, true), Start(true, false), Then(false), Then(true));
			return line == "name=ab, stop | name=ab, stop | name~ab, stop, name=ab | name~ab, stop, name=ab | name~ab, name=ab; name~ab, name=ab, go, name=abc, pick | name~ab, name=ab; name~ab, name=ab, go, name=abc, pick";
		}
		var ordered = Ordered();
		real = line;
		var sooner = new Desk(() => [new("find", PanelNodeKind.Entry) { LiveAfter = 50, Overlaps = true }, .. Form()]);
		var soonerEdit = sooner.Slow("find");
		sooner.Drawer.Type("find", "q");
		sooner.Drawer.Wait(50);
		sooner.Gates.Clear();
		sooner.Drawer.NextAction();
		sooner.Drawer.Type("name", "abc");
		sooner.Drawer.Commit("name");
		sooner.Drawer.NextAction();
		sooner.Drawer.Type("find", "qr");
		sooner.Drawer.NextAction();
		sooner.Drawer.Press("go");
		var soonerFirst = sooner.Said;
		soonerEdit.SetResult();
		check(ordered && soonerFirst == "find~q, find=qr" && sooner.Said == "find~q, find=qr, name=abc, go" && !Planted("panel-press-after-later", Ordered),
			$"PN47 what the user does reaches the add-on in its order: a waiting press is dropped when another act of the user starts, and the typed text is still given; text typed and a picker opened after a waiting press come after it, also beside a long press, and text committed before it comes first ({real}; {sooner.Said}) (plant: the press is made after the later act, and the check fails)");

		static string Case(string own, string running, string press)
		{
			var desk = new Desk(() => [new("own", PanelNodeKind.Entry) { Overlaps = own != "waits" }, new("typing", PanelNodeKind.Entry) { Overlaps = true }, new("act", PanelNodeKind.Button) { Overlaps = true }, new("go", PanelNodeKind.Button), new("over", PanelNodeKind.Button) { Overlaps = true }]);
			if (own == "failed")
				desk.Does = a => { if (a.Id == "own") throw new InvalidOperationException("no"); };
			TaskCompletionSource? beside = null, commit = null;
			if (running == "edit")
				(beside, _) = (desk.Slow("typing"), desk.Surface.ActAsync(new PanelAct("typing", PanelActKind.Edit) { Text = "t" }, 1));
			if (running == "act")
				(beside, _) = (desk.Slow("act"), desk.Surface.ActAsync(new PanelAct("act", PanelActKind.Press), 2));
			if (own == "runs")
				commit = desk.Slow("own");
			if (own != "none")
				_ = desk.Surface.ActAsync(new PanelAct("own", PanelActKind.Commit) { Text = "o" }, 5);
			_ = desk.Surface.ActAsync(new PanelAct(press, PanelActKind.Press), 5);
			if (desk.Ran.Contains(press))
				return "made";
			beside?.SetResult();
			var after = commit is not null && beside is not null && desk.Ran.Contains(press) ? "waits for less" : "waits";
			commit?.SetResult();
			desk.Surface.DrawNow();
			return !desk.Ran.Contains(press) ? "dropped" : desk.Ran[^1] != press || own != "none" && !desk.Ran.Contains("own=o") ? "out of order" : after;
		}
		var table1 = string.Join("; ", new[] { "none", "ended", "runs", "waits", "failed" }.Select(own => own + ": " + string.Join(", ", new[] { "nothing", "edit", "act" }.Where(r => own != "waits" || r != "nothing").Select(r => Case(own, r, "go") + "/" + Case(own, r, "over")))));
		string During(Action<Desk> then)
		{
			var (desk, edit, _) = Telling();
			Click(desk, "go");
			then(desk);
			edit.SetResult();
			desk.Surface.DrawNow();
			return desk.Said;
		}
		var vanished = During(desk => desk.View = () => [.. Live().Where(n => n.Id != "go")]);
		var turned = During(desk => desk.View = () => Live().Select(n => n.Id == "go" ? n with { Enabled = false } : n).ToArray());
		var left = During(desk => desk.Surface.Dispose());
		var second = During(desk => Click(desk, "clear"));
		check(table1 == "none: made/made, dropped/made, dropped/made; ended: made/made, waits/made, dropped/made; runs: waits/waits, waits/waits, dropped/waits; waits: waits/made, dropped/made; failed: dropped/dropped, dropped/dropped, dropped/dropped"
			&& vanished == "name~ab, name=abc" && turned == vanished && left == "name~ab" && second == "name~ab, name=abc, go",
			$"PN48 every case of the guide's table, for a press and for one that may overlap, by the state of its own commit and by what runs (nothing, a live change, another act): {table1}; a press whose control goes, is disabled or whose panel closes while it waits is dropped, and a second one that is dropped leaves it waiting");

		string Waiting(string first, Action<Desk> then, Action<TaskCompletionSource>? end = null)
		{
			var over = true;
			var desk = new Desk(() => [.. Form(), new("stop", PanelNodeKind.Button) { Overlaps = over }, new("mute", PanelNodeKind.Switch) { Overlaps = true }]);
			var commit = desk.Slow("name");
			desk.Does = a => { if (a.Id == "mute") desk.Ran[^1] = a.On ? "mute" : "loud"; };
			desk.Drawer.Type("name", "ab");
			desk.Drawer.NextAction();
			Do(desk, first);
			then(desk);
			(end ?? (c => c.SetResult()))(commit);
			desk.Surface.DrawNow();
			return desk.Said;
		}
		static void Do(Desk desk, string id) => desk.Drawer.Said(id is "mute" or "loud" ? new PanelAct("mute", PanelActKind.Toggle) { On = id == "mute" } : new PanelAct(id, PanelActKind.Press));
		static void Later(Desk desk, params string[] ids)
		{
			foreach (var id in ids)
			{
				desk.Drawer.NextAction();
				Do(desk, id);
			}
		}
		bool Outlast()
		{
			line = string.Join("; ",
				Waiting("stop", d => Later(d, "mute")),
				Waiting("stop", d => { d.Slow("mute"); Later(d, "mute", "loud"); }),
				Waiting("mute", d => Later(d, "stop")),
				Waiting("stop", d => { Later(d, "mute"); d.Drawer.NextAction(); d.Drawer.Type("name", "abc"); d.Drawer.Commit("name"); }),
				Waiting("stop", d => Later(d, "mute", "go")));
			return line == "name=ab, mute, stop; name=ab, mute, loud, stop; name=ab, stop, mute; name=ab, mute, stop, name=abc; name=ab, mute, stop";
		}
		var outlast = Outlast();
		real = line;
		var instead = string.Join("; ",
			Waiting("stop", d => Later(d, "stop")),
			Waiting("mute", d => Later(d, "loud")),
			Waiting("go", d => Later(d, "mute")),
			Waiting("stop", d => Later(d, "mute"), c => c.SetException(new InvalidOperationException("no"))),
			Waiting("stop", d => { Later(d, "mute"); d.View = () => Form(); }));
		check(outlast && instead == "name=ab, stop; name=ab, loud; name=ab, mute; name=ab, mute; name=ab, mute" && !Planted("panel-stop-dropped", Outlast),
			$"PN58 a waiting press of a control with Overlaps, such as Stop, is not dropped by an act of another control: it is given when its commit has ended, before later text ({real}); it is dropped when the same control is used again, when its commit fails or when its control goes, and a waiting press without Overlaps is dropped as before ({instead}) (plant: every act drops it, and the check fails)");

		bool Filtered()
		{
			string One(string id, int index, string text, bool slow)
			{
				string[] all = ["apple", "banana", "avocado"];
				var filter = "";
				IReadOnlyList<string> Now() => all.Where(a => a.StartsWith(filter, StringComparison.Ordinal)).ToList();
				var desk = new Desk(() => [new("filter", PanelNodeKind.Entry) { Value = filter }, new("rows", PanelNodeKind.List) { Selectable = true, Rows = Now().Select(a => new PanelLine(a, a)).ToList() }, new("names", PanelNodeKind.Picker) { Choices = Now() }], true);
				desk.Does = a => { if (a.Id == "filter") filter = a.Text!; else desk.Ran[^1] = $"{a.Index} {a.Text}"; };
				var gate = slow ? desk.Slow("filter") : null;
				desk.Drawer.Type("filter", "av");
				desk.Drawer.NextAction();
				desk.Drawer.Said(new PanelAct(id, PanelActKind.Choose) { Index = index, Text = text });
				desk.Turn();
				gate?.SetResult();
				desk.Turn();
				return desk.Said;
			}
			line = string.Join(" | ", new[] { "rows", "names" }.SelectMany(id => new[] { true, false }.SelectMany(slow => new[] { One(id, 2, "avocado", slow), One(id, 1, "banana", slow) })));
			return line == "filter=av, 0 avocado | filter=av | filter=av, 0 avocado | filter=av | filter=av, 0 avocado | filter=av | filter=av, 0 avocado | filter=av";
		}
		var filtered = Filtered();
		real = line;
		check(filtered && !Planted("panel-row-old-place", Filtered), $"PN50 a row or a choice made while the typed filter shortens its list is given with its place in the new list, and one that is gone gives nothing ({real}) (plant: the old place is given, and the check fails)");

		bool Still2()
		{
			var name = "";
			var off = false;
			var desk = new Desk(() => [.. name.Length > 0 ? [Text("note")] : Array.Empty<PanelNode>(), .. Form(name, 0, !off)], true);
			desk.Does = a => name = a.Text ?? name;
			string Down(bool turnsOff)
			{
				desk.Ran.Clear();
				(name, off) = ("", false);
				desk.Surface.DrawNow();
				desk.Drawer.Type("name", "abc");
				desk.Drawer.NextAction();
				var old = desk.Surface.Hold();
				var hold = desk.Surface.Hold();
				desk.Surface.Release(old);
				desk.Drawer.Left("name");
				off = turnsOff;
				desk.Turn();
				var under = desk.Drawer.Shape;
				desk.Drawer.Press("go");
				desk.Turn();
				desk.Surface.Release(hold);
				desk.Turn();
				return $"{under}: {desk.Said}: {desk.Drawer.Shape}";
			}
			line = $"{Down(false)} | {Down(true)}";
			return line == "name,go,clear,long: name=abc, go: note,name,go,clear,long | name,go,clear,long: name=abc: note,name,go,clear,long";
		}
		var still2 = Still2();
		real = line;
		var swapped = Slot(Says("built-in", _ => throw new InvalidOperationException("never")));
		var given = 0;
		var first1 = PluginSlots.Fill(Who("user.first", false), swapped.Name, Says("first", _ => { given++; return Task.CompletedTask; }));
		var (swap, _, swapDrawn) = Seat(swapped);
		swap.DrawNow();
		var swapHold = swap.Hold();
		first1.Dispose();
		swap.Redraw();
		swap.ActAsync(new PanelAct("press", PanelActKind.Press), 7).GetAwaiter().GetResult();
		var swapUnder = swapDrawn[^1];
		swap.Release(swapHold);
		check(still2 && swapUnder == "first|Press" && swapDrawn[^1] == "built-in|Press" && given == 0 && !Planted("panel-moved-under-pointer", Still2),
			$"PN51 nothing moves while the pointer is down: the panel is drawn anew after the release, the press reaches its button, and it is still judged by the newest tree and by the add-on that drew the button ({real}) (plant: the panel is drawn at once, and the check fails)");

		bool Answers()
		{
			string One(Func<string, string> keeps, bool raised)
			{
				var (value, revision) = ("", 0);
				var desk = new Desk(() => Live(value, revision));
				desk.Does = a => value = a.Kind == PanelActKind.Commit ? keeps(a.Text!) : value;
				var edit = desk.Slow("name");
				desk.Drawer.Type("name", "Two ");
				desk.Drawer.Wait(50);
				desk.Surface.DrawNow();
				desk.Drawer.Type("name", "Two words");
				Click(desk, "go");
				(value, revision) = (keeps("Two "), raised ? 1 : 0);
				desk.Surface.DrawNow();
				edit.SetResult();
				desk.Surface.DrawNow();
				return $"{desk.Said} \"{desk.Drawer.ViewOf("name")!.Typed}\"";
			}
			line = $"{One(t => t.Trim(), false)}; {One(t => t.ToLowerInvariant(), false)}; {One(t => t.Trim(), true)}";
			return line == "name~Two , name=Two words, go \"Two words\"; name~Two , name=Two words, go \"two words\"; name~Two  \"Two\"";
		}
		var answers = Answers();
		real = line;
		check(answers && !Planted("panel-answer-replaces", Answers), $"PN52 an add-on that keeps the live text trimmed or in lower case does not take away what is typed after it: the whole text and the press arrive; only a raised revision replaces it ({real}) (plant: the shorter value replaces the typed text, and the check fails)");

		var twice3 = new Desk(() => Form());
		var stored = "";
		twice3.View = () => Form(stored);
		twice3.Does = a => stored = a.Text ?? stored;
		var slow1 = twice3.Slow("name");
		twice3.Drawer.Type("name", "one");
		twice3.Drawer.Commit("name");
		twice3.Drawer.Type("name", "two");
		twice3.Drawer.Left("name");
		slow1.SetResult();
		check(twice3.Said == "name=one, name=two" && stored == "two" && twice3.Drawer.ViewOf("name")!.Typed == "two", $"PN43 text committed while the text before it is still being committed is given next, and the entry keeps showing it ({twice3.Said}; \"{stored}\")");

		PanelNode number = new("n", PanelNodeKind.Entry) { Input = PanelInput.Number, Min = -6, Max = 252, Step = 4 };
		PanelNode part = new("p", PanelNodeKind.Entry) { Input = PanelInput.Number, Min = 0, Step = 0.25 };
		PanelNode hex = new("h", PanelNodeKind.Entry) { Input = PanelInput.Hex, MaxLength = 4 };
		PanelNode url = new("u", PanelNodeKind.Entry) { Input = PanelInput.Url };
		PanelNode brief = new("t", PanelNodeKind.Entry) { MaxLength = 3 };
		bool Fits()
		{
			string[] got = [.. new[] { (number, "300"), (number, " 12 "), (number, "-9"), (number, "1.5"), (number, "x"), (number, ""), (number, "007"), (part, "1,5"), (part, ".5"), (part, "-1"), (hex, "0x1f 2"), (hex, "12345"), (hex, "wx"), (url, " https://example.org "), (brief, "four"), (brief, "ab\U0001F9E9") }.Select(t => PanelInputs.Fit(t.Item1, t.Item2) ?? "(back)")];
			line = string.Join(" | ", got);
			return line == "252 | 12 | -6 | (back) | (back) |  | 007 | 1.5 | 0.5 | 0 | 1f2 | 1234 | (back) | https://example.org | fou | ab";
		}
		var fits = Fits();
		real = line;
		var steps = string.Join(" ", new[] { PanelInputs.Nudge(number, "250", true), PanelInputs.Nudge(number, "-4", false), PanelInputs.Nudge(number, "", true), PanelInputs.Nudge(part, "0.5", true), PanelInputs.Nudge(part, "0.1", false) });
		check(fits && steps == "252 -6 0 0.75 0" && !PanelInputs.Allows(number, "e") && PanelInputs.Allows(part, ".") && !PanelInputs.Allows(hex, "g") && PanelInputs.Allows(brief, "é") && !Planted("panel-entry-unchecked", Fits), $"PN23 a number entry keeps to its limits and steps, a hex entry takes hex digits only, an address loses its outer blanks and no text is longer than its maximum; what cannot be made right goes back ({real}; steps {steps}) (plant: the text is taken as it is, and the check fails)");

		PanelNode address = hex with { MaxLength = 8 };
		bool Pasted()
		{
			string One(PanelNode node, string was, string now)
			{
				var desk = new Desk(() => [node with { Value = was }]);
				desk.Drawer.Type(node.Id, now);
				var shown = desk.Drawer.ViewOf(node.Id)!.Typed;
				desk.Drawer.Commit(node.Id);
				return shown + (desk.Said.Length == 0 ? " (nothing)" : desk.Said == $"{node.Id}={shown}" ? "" : $" ({desk.Said})");
			}
			line = string.Join(" | ",
				One(address, "1", "0x02024284"), One(address, "1", "0202 4284"), One(address, "1", " 0X0202 4284\t"), One(address, "", "0x1f"), One(address, "1", "0x"),
				One(address, "02024284", "020249284"), One(address, "ab", "ab0x02024284"), One(address, "0202428411", "020242841"), One(address, "1", "0x0202428455"),
				One(url with { MaxLength = 12 }, "", "  http://a.bc"), One(number with { MaxLength = 2 }, "1", "  12 "));
			return line == "02024284 | 02024284 | 02024284 | 1f | 0x (nothing) | 02024284 (nothing) | ab020242 | 020242841 (h=02024284) | 02024284 | http://a.bc | 12";
		}
		var pasted = Pasted();
		real = line;
		check(pasted && !Planted("panel-paste-cut-first", Pasted)
			&& PanelInputs.Pasted(address, "ABCD", 4, 4, "0x0202") == ("ABCD0202", 8) && PanelInputs.Pasted(address, "12", 2, 0, "0202 4284") == ("02024284", 8) && PanelInputs.Pasted(address, "12", 1, 1, "f") == ("1f2", 2)
			&& PanelInputs.BoxLimit(address) == 0 && PanelInputs.BoxLimit(brief) == 3
			&& PanelInputs.Takes(address, "0", 1, 1, "x") && !PanelInputs.Takes(address, "10", 2, 2, "x") && PanelInputs.Takes(address, "0x0202428", 9, 9, "4") && !PanelInputs.Takes(address, "0x02024284", 10, 10, "4") && !PanelInputs.Takes(address, "02024284", 8, 8, "4") && PanelInputs.Takes(address, "02024284", 8, 7, "4"),
			$"PN44 pasted text is cleaned of 0x and blanks before it is measured against the longest length, so an address keeps all its digits; what is still too long loses the end of what was added, and a digit typed into a full entry is not taken ({real}) (plant: the text is cut first, and the check fails)");

		bool Marks()
		{
			string One(PanelNode node, string was, string now)
			{
				var desk = new Desk(() => [node with { Value = was }]);
				desk.Drawer.Type(node.Id, now);
				var shown = desk.Drawer.ViewOf(node.Id)!.Typed;
				desk.Drawer.Commit(node.Id);
				return desk.Said == $"{node.Id}={shown}" ? shown : $"{shown} ({desk.Said})";
			}
			PanelNode free = hex with { MaxLength = 0 };
			var pastes = new[] { ("AB", 2, 2, "0x4284"), ("AB", 0, 0, "0x4284"), ("ABCD", 2, 2, " 0X 11\t"), ("A0", 1, 1, "0x42"), ("AB", 0, 2, "0x4284"), ("AB", 1, 1, "0xZZ"), ("ABCDEF", 6, 6, "0x4284") };
			line = string.Join(" | ", new[] { address, free }.Select(n => string.Join(" ", pastes.Select(p => PanelInputs.Pasted(n, p.Item1, p.Item2, p.Item3, p.Item4)))))
				+ " | " + string.Join(" ", One(address, "AB", "AB0x4284"), One(free, "AB", "0x4284AB"), One(address, "ABCD", "AB 0X11 CD"), One(address, "A0", "A0x420"), One(free, "A0", "0x42A0"), One(address, "ABCDEF", "ABCDEF0x4284"), One(address, "0", "0x"), One(address, "0x", "0x1"), One(address, "0x1", "0x1f"), One(address, "", "0x1f"));
			return line == "(AB4284, 6) (4284AB, 4) (AB11CD, 4) (A420, 3) (4284, 4) (A0xZZB, 5) (ABCDEF42, 8) | (AB4284, 6) (4284AB, 4) (AB11CD, 4) (A420, 3) (4284, 4) (A0xZZB, 5) (ABCDEF4284, 10)"
				+ " | AB4284 4284AB AB11CD A420 42A0 ABCDEF42 0x () 0x1 (h=1) 0x1f (h=1f) 1f";
		}
		var marks = Marks();
		real = line;
		check(marks && !Planted("panel-paste-mark-kept", Marks), $"PN57 hex digits with 0x in front that are pasted before, behind or into digits that stay lose the 0x at once, with and without a longest length; letters that are no digits are left as they are and go back ({real}) (plant: the 0x stays inside the digits, and the check fails)");

		bool Place()
		{
			PanelNode free = hex with { MaxLength = 0 };
			PanelNode page = url with { MaxLength = 12 };
			string One(PanelNode node, string text, int from, int to, string added, string typed)
			{
				var (now, caret) = PanelInputs.Pasted(node, text, from, to, added);
				foreach (var key in typed.Select(k => k.ToString()).Where(k => PanelInputs.Takes(node, now, caret, caret, k)))
					now = now.Insert(caret++, key);
				return $"{now} {caret}";
			}
			line = string.Join(" | ",
				One(address, "14", 0, 2, "0x02024", "AB"), One(address, "12345678", 0, 8, "0x87654378", ""), One(address, "", 0, 0, "0x1f", "2"), One(free, "14", 2, 0, " 0X02 024", "AB"), One(address, "1144", 1, 2, "0x24", "5"),
				One(address, "0x14", 4, 4, "24", "5"), One(address, "0x14", 2, 4, "0x0202428455", "5"), One(address, "0x1", 2, 3, "2024284", "5"), One(address, "02024284", 2, 4, "0xABCD", "5"), One(page, "http://a.b", 7, 8, " cde ", "f"), One(page, "c", 0, 1, "  http://b.c ", "d"));
			var random = new Random(60);
			var wrong = "";
			var count = 0;
			for (var i = 0; i < 100000; i++)
			{
				string Some(int most) => string.Concat(Enumerable.Range(0, random.Next(most + 1)).Select(_ => "0123456789ABCDEFabcdef"[random.Next(22)]));
				var most = random.Next(4) * 4;
				var node = hex with { MaxLength = most };
				var text = Some(most == 0 ? 12 : most);
				var (from, to) = (random.Next(text.Length + 1), random.Next(text.Length + 1));
				if (random.Next(3) == 0)
					(from, to) = (0, text.Length);
				var added = Some(12) + "7";
				var typed = Some(3);
				var (head, tail) = (text[..Math.Min(from, to)], text[Math.Max(from, to)..]);
				if (added.Length > most - head.Length - tail.Length && most > 0)
					added = added[..(most - head.Length - tail.Length)];
				var all = head.Length + added.Length + tail.Length;
				var kept = most > 0 ? typed[..Math.Min(typed.Length, most - all)] : typed;
				var wanted = $"{head}{added}{kept}{tail} {head.Length + added.Length + kept.Length}";
				var got = One(node, text, from, to, new[] { "", "0x", "0X", " 0x", "0x ", "\t0x" }[random.Next(6)] + added + (added.Length == 0 ? "7" : ""), typed);
				if (got == wanted)
					continue;
				count++;
				if (wrong.Length == 0)
					wrong = $", first \"{text}\" {from} to {to}, \"{added}\" and \"{typed}\": {got}, not {wanted}";
			}
			line += $" | {count} of 100000 random pastes wrong{wrong}";
			return line == "02024AB 7 | 87654378 8 | 1f2 3 | 02024AB 7 | 124544 4 | 14245 5 | 02024284 8 | 20242845 8 | 02AB4284 4 | http://cde.b 10 | http://b.cd 11 | 0 of 100000 random pastes wrong";
		}
		var place = Place();
		real = line;
		check(place && !Planted("panel-paste-place-guessed", Place), $"PN60 what is typed after a paste stands right behind what was pasted, whatever was selected and also when the old and the new digits end alike, and no pasted 0x stays in the entry ({real}) (plant: the place is worked out from the two texts, and the check fails)");

		var pairs = new[] { ("14", "0x02024"), ("14", "0x4284"), ("AB", "0x4284AB"), ("0", "0x420"), ("0", "0x1f"), ("A0", "A0x1f"), ("1234", "0x1234"), ("0x12", "0x1234"), ("01234", "0x1234"), ("1", "0x0202428455"), ("", "0x1f"), ("", "0x1"), ("DFB38F", "DF0x38F"), ("AB12", "AB0x12"), ("AA0A", "0x110A0A10AA"), ("1234", "0x1299999994"), ("0x14", "0x0224"), ("0x020242", "0x0420242"), ("0202428411", "202428411") };
		bool Guessed()
		{
			line = string.Join(" ", pairs.Select(p => PanelInputs.Shorter(address, p.Item1, p.Item2) is var (text, caret) ? $"{text},{caret}" : "-"));
			return line == "02024,5 4284,4 4284AB,4 420,3 1f,2 A1f,3 1234,4 1234,4 - 02024284,8 1f,2 1,1 DF38F,5 AB12,4 110A0A10,8 12999999,8 0224,4 0420242,2 -";
		}
		var guessed = Guessed();
		real = line;
		check(guessed && !Planted("panel-paste-mark-kept", Guessed) && !Planted("panel-replaced-in-part", Guessed), $"PN61 where only the text before and after a paste is known, 0x goes too; when something was taken away and nothing stands in front of the change, the whole text counts as replaced: the caret stands at its end and what is too long is cut there; otherwise the caret stands at the end of the part that changed ({real}) (plants: the 0x stays; the last digits count as kept; both times the check fails)");

		bool Keys()
		{
			PanelNode[] kinds = [address, hex with { MaxLength = 0 }, address with { LiveAfter = 60 }, address with { Lines = 2 }, new("n", PanelNodeKind.Entry) { Input = PanelInput.Number, MaxLength = 4 }, url with { MaxLength = 9 }, url with { MaxLength = 9, Lines = 2 }, brief with { MaxLength = 5 }];
			var (inside, beyond, wrong, told) = (0, 0, 0, 0);
			var first = "";
			var random = new Random(62);
			foreach (var kind in kinds)
			{
				var value = "7";
				var desk = new Desk(() => [kind with { Value = value }]);
				desk.Does = act => value = act.Text ?? value;
				var box = new Box(desk.Drawer, kind);
				box.Settled();
				var (text, at, from, committed) = ("7", 1, 1, "7");
				var before = new Stack<(string, int)>();
				string Plain(string raw) => kind.Input switch
				{
					PanelInput.Text => raw,
					PanelInput.Hex => string.Concat(raw.Split(' ', '\n')) is var digits && digits.StartsWith("0x", StringComparison.Ordinal) ? digits[2..] : digits,
					_ => raw.Trim(),
				};
				void Letter(string key)
				{
					var (low, high) = (Math.Min(from, at), Math.Max(from, at));
					var next = text[..low] + key + text[high..];
					var fine = kind.Input switch { PanelInput.Hex => key == "\n" ? kind.Lines > 1 : key != "x" ? "0123456789ab".Contains(key) : next.StartsWith("0x", StringComparison.Ordinal) && !next[2..].Contains('x'), PanelInput.Number => "0123456789".Contains(key), _ => key != "\n" || kind.Lines > 1 };
					var most = kind.MaxLength;
					if (!fine || most > 0 && next.Length > text.Length && (kind.Input == PanelInput.Text ? next : Plain(next)).Length > most)
						return;
					before.Push((text, at));
					var tight = most > 0 && next.Length > text.Length && next.Length > most;
					var end = low + 1;
					(text, at) = tight ? (Plain(next), Math.Min(Plain(next).Length, kind.Input == PanelInput.Hex ? Plain(next[..end]).Length : next[..end].TrimStart().Length)) : (next, end);
					from = at;
				}
				for (var i = 0; i < 4000; i++)
				{
					var key = "0123456789abxxx<<<<>lrLRhez!\n"[random.Next(29)];
					switch (key)
					{
						case '<' or '>':
						{
							box.Erase(key == '>');
							var (low, high) = (Math.Min(from, at), Math.Max(from, at));
							if (low == high)
								(low, high) = key == '>' ? (low, Math.Min(text.Length, high + 1)) : (Math.Max(0, low - 1), high);
							if (low < high)
							{
								before.Push((text, at));
								(text, at, from) = (text[..low] + text[high..], low, low);
							}
							break;
						}
						case 'l' or 'r' or 'L' or 'R' or 'h' or 'e':
							at = key switch { 'h' => 0, 'e' => text.Length, 'l' or 'L' => Math.Max(0, at - 1), _ => Math.Min(text.Length, at + 1) };
							from = key is 'L' or 'R' ? from : at;
							(box.At, box.From) = (at, from);
							break;
						case 'z':
							box.Undo();
							if (before.TryPop(out var last))
								(text, at, from) = (last.Item1, last.Item2, last.Item2);
							break;
						case '!' when random.Next(3) == 0:
							desk.Drawer.Wait(100);
							desk.Drawer.Commit(kind.Id);
							var fit = Plain(text) is var plain && kind.Input == PanelInput.Hex && (plain.Contains('x') || plain.Length == 0 && text.Trim().Length > 0) ? committed : plain;
							told += value == fit ? 0 : 1;
							committed = fit;
							(text, at, from) = (fit, fit.Length, fit.Length);
							before.Clear();
							box.Settled();
							break;
						default:
							if (key is '!')
								break;
							box.Letter(key.ToString());
							Letter(key.ToString());
							break;
					}
					if (box.Text == text && box.At == at)
						continue;
					wrong++;
					if (first.Length == 0)
						first = $", first in {kind.Input} {kind.MaxLength} after {key}: \"{box.Text}\" {box.At}, not \"{text}\" {at}";
					(text, at, from) = (box.Text, box.At, box.From);
				}
				inside += box.Inside;
				beyond += box.Beyond;
			}
			line = $"32000 random keys in 8 entries: {inside} rewritten inside the change, {beyond} carets behind the end, {wrong} other texts or carets, {told} other committed values{first}";
			return line == "32000 random keys in 8 entries: 0 rewritten inside the change, 0 carets behind the end, 0 other texts or carets, 0 other committed values";
		}
		var keys = Keys();
		real = line;
		string Seventh(PanelNode node, string text, string key)
		{
			var desk = new Desk(() => [node with { Value = "" }]);
			var box = new Box(desk.Drawer, node);
			foreach (var letter in text)
				box.Letter(letter.ToString());
			box.Letter(key);
			var typed = $"{box.Text} {box.At}";
			box.Erase(false);
			return $"{typed} {box.Text}";
		}
		var seventh = $"{Seventh(address, "0x020242", "8")} | {Seventh(address with { Lines = 2 }, "02024284", "\n")}";
		check(keys && seventh == "0202428 7 020242 | 02024284 8 0202428" && !Planted("panel-entry-rewritten-inside", Keys), $"PN62 while a box is changing its own text the text is never replaced: a letter that needs the 0x or the blanks gone to fit is put in by the panel beforehand, with the caret behind it ({real}; {seventh}) (plant: the text is replaced inside the box's own change, and the check fails)");

		bool Faults()
		{
			var desk = new Desk(() => [address with { Value = "7" }]);
			var said = "";
			desk.Drawer.Log = text => said = text;
			desk.Drawer.Broken = true;
			var ended = desk.Drawer.Safely("h", () => desk.Drawer.Typed("h", "0x1f"));
			desk.Drawer.Broken = false;
			var next = desk.Drawer.Safely("h", () => desk.Drawer.Typed("h", "2f"));
			desk.Drawer.Commit("h");
			line = $"{ended} {next} {desk.Said}: {said}";
			return !ended && next && desk.Said == "h=2f" && said.StartsWith("the entry h could not take a key or a text (ArgumentOutOfRangeException: ", StringComparison.Ordinal);
		}
		var faults = Faults();
		real = line;
		check(faults && !Planted("panel-entry-unguarded", Faults), $"PN63 a fault while an entry takes a key or a text is said in the log and ends nothing, and the entry goes on ({real}) (plant: the fault goes through, and the check fails)");

		bool Blanks()
		{
			PanelNode count = new("n", PanelNodeKind.Entry) { Input = PanelInput.Number, MaxLength = 4 };
			string One(PanelNode node, string text, int from, int to, string added)
			{
				var (now, at) = PanelInputs.Pasted(node, text, from, to, added);
				var (low, high) = (Math.Min(from, to), Math.Max(from, to));
				var phone = PanelInputs.Shorter(node, text, text[..low] + added + text[high..]);
				return ($"{now} {at}" + (phone == (now, at) ? "" : $" phone {phone}")).Replace("\n", "/", StringComparison.Ordinal);
			}
			line = string.Join(" | ", One(count, "", 0, 0, " 12"), One(count with { MaxLength = 0 }, "57", 1, 1, "12\r\n"), One(count, "9", 0, 1, "1 2"), One(count, "", 0, 0, " 1 234 5"), One(count with { Lines = 2 }, "", 0, 0, "12\n"),
				One(address, "", 0, 0, "02 02 42"), One(url, "http://", 7, 7, " a.b\r\n"), One(url with { MaxLength = 12 }, "", 0, 0, "\thttp://a.b "), One(url, "", 0, 0, "http://a.b\nhttp://c.d"));
			return line == "12 2 | 5127 3 | 12 2 | 1234 4 | 12 2 | 020242 6 | http://a.b 10 | http://a.b 10 | http://a.b 10";
		}
		var blanks = Blanks();
		real = line;
		check(blanks && !Planted("panel-paste-blanks-kept", Blanks), $"PN64 blanks and line ends around or in a pasted number, and around a pasted address, are gone at once, as a pasted 0x is ({real}) (plant: they stay, and the check fails)");

		bool Ends()
		{
			PanelNode many = url with { MaxLength = 60, Lines = 3 };
			string One(PanelNode node, string text, int from, int to, string added) => PanelInputs.Pasted(node, text, from, to, added).Text.Replace("\n", "/", StringComparison.Ordinal);
			var (_, caret) = PanelInputs.Pasted(many, "", 0, 0, "a\r\nb");
			line = string.Join(" | ", One(many, "", 0, 0, "http://a.b\nhttp://c.d"), One(many, "x\ny", 1, 2, "\r\nz\r\n"), One(many with { Lines = 1 }, "", 0, 0, "http://a.b\nhttp://c.d"), One(address with { Lines = 3 }, "", 0, 0, "0202\r\n4284"), One(address, "", 0, 0, "0202\r\n4284"), caret);
			return line == "http://a.b/http://c.d | x/z/y | http://a.b http://c.d | 02024284 | 02024284 | 3";
		}
		var ends = Ends();
		real = line;
		check(ends && !Planted("panel-paste-lines-joined", Ends), $"PN56 lines pasted into an entry of more than one line stay lines, also when it has a longest length; in an entry of one line a blank takes the place of the line end ({real}) (plant: the lines are joined, and the check fails)");

		bool Points()
		{
			string One(PanelNode node, string keys)
			{
				var desk = new Desk(() => [node with { Value = "8" }]);
				var text = "";
				foreach (var key in keys.Select(k => k.ToString()).Where(k => PanelInputs.Takes(node, text, text.Length, text.Length, k)))
					desk.Drawer.Type(node.Id, text += key);
				desk.Drawer.Commit(node.Id);
				return $"{(desk.Said.Length == 0 ? "nothing" : desk.Said)}, shown {desk.Drawer.ViewOf(node.Id)!.Typed}";
			}
			PanelNode free = new("f", PanelNodeKind.Entry) { Input = PanelInput.Number };
			line = string.Join(" | ", One(number, "2.75"), One(number, "2.0"), One(number, "1,000"), One(number, "12"), One(free, "2.75"), One(free, "2,75"), One(free with { Step = 1 }, "2.75"), One(part, "2.75"));
			return line == "nothing, shown 8 | nothing, shown 8 | nothing, shown 8 | n=12, shown 12 | f=2.75, shown 2.75 | f=2.75, shown 2.75 | nothing, shown 8 | p=2.75, shown 2.75";
		}
		var points = Points();
		real = line;
		check(points && !Planted("panel-point-swallowed", Points) && PanelInputs.Nudge(number, "2.75", true) == "6", $"PN45 a number entry with only whole limits and a whole step takes whole numbers: a number typed with a point or a comma goes back and is never read without it; an entry without limits and step, or with a fraction in one of them, takes fractions ({real}) (plant: the point is swallowed while typing, and the check fails)");

		bool Minus()
		{
			string One(PanelNode node, string text, bool typed)
			{
				var desk = new Desk(() => [node with { Value = "8" }]);
				var now = "";
				foreach (var key in typed ? text.Select(c => c.ToString()) : [text])
					if (!typed || PanelInputs.Takes(node, now, now.Length, now.Length, key))
						desk.Drawer.Type(node.Id, now += key);
				desk.Drawer.Commit(node.Id);
				return desk.Drawer.ViewOf(node.Id)!.Typed;
			}
			PanelNode[] kinds = [number with { Min = 1 }, number with { Min = 0 }, number, part, part with { Min = 0.5 }, new("f", PanelNodeKind.Entry) { Input = PanelInput.Number }];
			line = string.Join(" | ", new[] { "-7", "7-7", "-" }.Select(text => string.Join(" ", kinds.Select(n => (One(n, text, true), One(n, text, false)) is var (typed, pasted) && typed == pasted ? typed : $"typed {typed} pasted {pasted}"))));
			return line == "1 0 -6 0 0.5 -7 | 8 8 8 8 8 8 | 8 8 8 8 8 8";
		}
		var minus = Minus();
		real = line;
		check(minus && !Planted("panel-minus-swallowed", Minus), $"PN53 a number with a minus sign means the same typed and pasted: it is brought to the least number the entry takes, and is never read without its sign ({real}) (plant: the sign is swallowed while typing, and the check fails)");

		static PanelNode[] Search(string value = "a", int? after = 200) => [new("find", PanelNodeKind.Entry) { Value = value, LiveAfter = after }, new("lines", PanelNodeKind.Entry) { Lines = 4 }];
		var quick = new Desk(() => Search());
		quick.Drawer.Type("find", "ab");
		quick.Drawer.Wait(150);
		quick.Drawer.Type("find", "abc");
		quick.Drawer.Wait(150);
		var soon = quick.Said;
		quick.Drawer.Wait(60);
		var sent = quick.Said;
		quick.Drawer.Type("find", "abcd");
		quick.Drawer.Commit("find");
		quick.Drawer.Wait(500);
		check(soon == "" && sent == "find~abc" && quick.Said == "find~abc, find=abcd", $"PN24 an entry that asks for live changes gives them once the typing has paused for its delay, and a commit replaces the change still waiting ({quick.Said})");

		bool Escaped()
		{
			var desk = new Desk(() => Search());
			desk.Drawer.Type("find", "ab");
			desk.Drawer.Wait(200);
			desk.Drawer.Type("find", "abc");
			var took = desk.Drawer.Cancel("find");
			desk.Drawer.Left("find");
			desk.Drawer.Wait(500);
			line = $"{desk.Said}; \"{desk.Drawer.ViewOf("find")!.Typed}\"";
			return took && !desk.Drawer.Cancel("find") && line == "find~ab, find~a; \"a\"";
		}
		var escaped = Escaped();
		real = line;
		check(escaped && !Planted("panel-escape-keeps", Escaped), $"PN25 Escape puts the committed text back, tells an add-on that saw a live change, and commits nothing ({real}) (plant: the typed text stays, and the check fails)");

		(string Shown, string Has, string Said) Back(string value, string first, string then, bool mirrors, string how, bool slow)
		{
			var (has, given) = (value, value);
			var desk = new Desk(() => [new("find", PanelNodeKind.Entry) { Value = given, LiveAfter = 200 }, new("go", PanelNodeKind.Button)]);
			desk.Does = a =>
			{
				if (a.Text is null)
					return;
				has = a.Text;
				if (mirrors || a.Kind == PanelActKind.Commit)
					given = a.Text;
			};
			var view = desk.Drawer.ViewOf("find")!;
			view.Focused = true;
			desk.Drawer.Type("find", first);
			desk.Drawer.Wait(200);
			desk.Surface.DrawNow();
			var gate = slow ? desk.Slow("find") : null;
			desk.Drawer.Type("find", then);
			desk.Drawer.NextAction();
			if (how != "tap")
			{
				view.Focused = false;
				desk.Drawer.Left("find");
			}
			if (how != "leave")
				desk.Drawer.Press("go");
			desk.Surface.DrawNow();
			gate?.SetResult();
			desk.Drawer.Wait(500);
			desk.Surface.DrawNow();
			return (view.Typed, has, desk.Said);
		}
		bool Deleted()
		{
			var told = new List<string>();
			var right = true;
			foreach (var (value, first, then) in new[] { ("", "green", ""), ("abc", "abcd", "abc"), ("7", "", "7") })
			foreach (var mirrors in new[] { true, false })
			foreach (var how in new[] { "leave", "click", "tap" })
			{
				var (shown, has, said) = Back(value, first, then, mirrors, how, false);
				right &= shown == value && has == value && said == $"find~{first}, find~{then}{(how == "leave" ? "" : ", go")}";
				if (mirrors && how != "leave")
					told.Add($"{said} \"{shown}\"");
			}
			line = string.Join(" | ", told);
			return right;
		}
		var deleted = Deleted();
		real = line;
		check(deleted && !Planted("panel-deleted-text-back", Deleted), $"PN65 text typed back to the committed one after a live change told something else is told too when the entry is left or a button is pressed, before the press, and the text that was taken away does not come back ({real}) (plant: it is not told, and the check fails)");

		string Emptied(bool running, string then, Action<Desk>? more = null)
		{
			var value = "";
			var desk = new Desk(() => [new("find", PanelNodeKind.Entry) { Value = value, LiveAfter = 200 }, new("go", PanelNodeKind.Button), new("stop", PanelNodeKind.Button) { Overlaps = true }]);
			desk.Does = a => value = a.Text ?? value;
			var first = running ? desk.Slow("find") : null;
			desk.Drawer.ViewOf("find")!.Focused = true;
			desk.Drawer.Type("find", "green");
			desk.Drawer.Wait(200);
			desk.Surface.DrawNow();
			var second = running ? null : desk.Slow("find");
			desk.Drawer.Type("find", "");
			desk.Drawer.NextAction();
			desk.Drawer.ViewOf("find")!.Focused = false;
			desk.Drawer.Left("find");
			if (then.Length > 0)
				desk.Drawer.Press(then);
			var early = desk.Said;
			desk.Gates.Remove("find");
			more?.Invoke(desk);
			first?.SetResult();
			second?.SetResult();
			desk.Drawer.Wait(500);
			return $"{early}; {desk.Said}";
		}
		bool Behind3()
		{
			line = string.Join(" | ", Emptied(false, "go"), Emptied(true, "go"), Emptied(false, "stop"), Emptied(true, "go", desk =>
			{
				desk.Drawer.NextAction();
				desk.Drawer.Type("find", "red");
				desk.Drawer.Wait(200);
			}), Emptied(false, "go", desk =>
			{
				desk.Drawer.NextAction();
				desk.Drawer.Press("stop");
			}), Emptied(false, "", desk =>
			{
				desk.Drawer.NextAction();
				desk.Drawer.Press("go");
			}));
			return line == "find~green, find~; find~green, find~, go | find~green; find~green, find~, go | find~green, find~, stop; find~green, find~, stop | find~green; find~green, find~, go, find~red | find~green, find~; find~green, find~, stop | find~green, find~; find~green, find~";
		}
		var behind3 = Behind3();
		real = line;
		check(behind3 && !Planted("panel-press-behind-deleted", Behind3), $"PN66 a press of the action that told such text waits for it when that takes long, or when the change before it still runs, and comes before what is typed later; a press with Overlaps does not wait and takes the waiting one away, and a press of a later action is dropped ({real}) (plant: the press is dropped, and the check fails)");

		bool Letters()
		{
			string One(PanelNode node, string keys)
			{
				var drawer = new FakeDrawer();
				drawer.Draw([node]);
				foreach (var key in keys)
					drawer.Type(node.Id, drawer.ViewOf(node.Id)!.Typed + key);
				return drawer.ViewOf(node.Id)!.Typed;
			}
			string Words(PanelNode node, string start, string keys, bool ends = false)
			{
				var drawer = new FakeDrawer();
				drawer.Draw([node with { Value = start }]);
				var (word, shown) = ("", 0);
				string Send(string sent, bool composing)
				{
					var text = drawer.ViewOf(node.Id)!.Typed;
					shown = Math.Min(shown, text.Length);
					var stays = drawer.Keys(node.Id, text, text.Length - shown, text.Length, sent, composing) ?? [];
					var kept = string.Concat(sent.Where((_, i) => stays[i]));
					drawer.Type(node.Id, text[..^shown] + kept);
					return kept;
				}
				foreach (var key in keys)
					shown = Send(word += key, true).Length;
				if (ends)
					Send(word, false);
				return drawer.ViewOf(node.Id)!.Typed;
			}
			var words = string.Join(" ", Words(address, "", "zg1hq2xk"), Words(address, "1F40", "zg1hq2xk"), Words(address, "", "0x1fg"), Words(address, "", "zg1hq2", true), Words(number, "", "1a2"), Words(url, "", "a.b"), Words(address with { Input = PanelInput.Text }, "", "zg1"));
			string Mid(string was, string now) => PanelInputs.Shorter(address, was, now) is var (text, caret) ? $"{text},{caret}" : "-";
			line = string.Join(" | ", One(address, "zg1hq2xk"), One(address, "0x1fg"), One(address, "0x0202428"), One(number, "1a2"), One(part, "2.7b5"), One(url, "a b"), One(url with { Input = PanelInput.Text }, "zg 1"), Mid("1F40", "1Fz40"), Mid("1F40", "1z0"), Mid("1F40", "1F"), Mid("1F40", "zz1F40"), words, string.Concat(PanelInputs.Keys(address, "", 0, 0, "zz1F", false).Select(s => s ? "y" : "n")));
			return line == "12 | 0x1f | 0202428 | 12 | 2.75 | ab | zg 1 | 1F40,2 | 1F40,3 | - | - | 12 1F4012 0x1f 12 12 a.b zg1 | yyyy";
		}
		var letters = Letters();
		real = line;
		check(letters && !Planted("panel-letter-kept", Letters) && !Planted("panel-word-kept", Letters), $"PN68 where the box takes every key, as on Android, a typed letter that cannot belong to the input is taken out again and the caret stays, also when the keyboard sends the whole word again with every key; 0x can be typed, and pasted text is judged when it is committed ({real}) (plants: the letter stays; the word sent again stays; both times the check fails)");

		bool Rests()
		{
			var desk = new Desk(() => Search());
			var gate = desk.Slow("find");
			desk.Drawer.Type("find", "ab");
			desk.Drawer.Wait(200);
			desk.Drawer.Type("find", "abc");
			desk.Drawer.Wait(200);
			var hold = desk.Surface.Hold();
			desk.Gates.Clear();
			gate.SetResult();
			var held = desk.Said;
			desk.Surface.Release(hold);
			line = $"{held}; {(desk.Deepest < 10 ? "at rest" : "without end")}";
			return line == "find~ab, find~abc; at rest";
		}
		var rested = Rests();
		real = line;
		check(rested && !Planted("panel-held-without-rest", Rests), $"PN67 text that waits is given while a pointer is down, also where the toolkit runs posted work at once, without the panel calling itself again and again ({real}) (plant: it calls itself without end, and the check fails)");

		var stepped = new Desk(() => [number with { Value = "8" }]);
		stepped.Drawer.Nudge("n", true);
		stepped.Drawer.Wait(300);
		stepped.Drawer.Nudge("n", true);
		stepped.Drawer.Wait(300);
		var pausing = stepped.Said;
		stepped.Drawer.Wait(200);
		var lines = new FakeDrawer();
		lines.Draw(Search());
		var short1 = lines.ViewOf("find");
		var tall1 = lines.ViewOf("lines");
		lines.Draw([Search()[0] with { MaxLength = 9 }, Search()[1] with { Lines = 0 }]);
		check(pausing == "" && stepped.Said == "n=16" && ReferenceEquals(short1, lines.ViewOf("find")) && !ReferenceEquals(tall1, lines.ViewOf("lines")), $"PN26 the step buttons commit once, after the last press ({stepped.Said}); an entry is made again only when it changes between one line and several");

		static PanelLine Row(int i, string note = "") => new("row:" + i, [new PanelCell("name " + i), new PanelCell(note) { Ink = PanelInk.Good }]);
		static string Touches(IReadOnlyList<PanelLine> from, IReadOnlyList<PanelLine> to)
		{
			var shown = new System.Collections.ObjectModel.ObservableCollection<PanelRow>(from.Select(r => new PanelRow(r)));
			var touched = 0;
			shown.CollectionChanged += (_, _) => touched++;
			PanelRows.Sync(shown, to, _ => touched++);
			return $"{touched}{(PanelRows.Same(shown.Select(r => r.Line).ToList(), to) ? "" : " and wrong")}";
		}
		var hundred = Enumerable.Range(0, 100).Select(i => Row(i)).ToList();
		bool FewTouches()
		{
			line = string.Join(", ",
				Touches(hundred, hundred.Select((_, i) => Row(i)).ToList()),
				Touches(hundred, hundred.Select((_, i) => Row(i, i == 40 ? "new" : "")).ToList()),
				Touches(hundred, [.. hundred.Skip(1), Row(100)]),
				Touches(hundred, [hundred[99], .. hundred.Take(99)]),
				Touches(hundred, []));
			return line == "0, 1, 2, 2, 100";
		}
		var few = FewTouches();
		real = line;
		check(few && !Planted("panel-rows-remade", FewTouches), $"PN27 a list or table changes only the rows that differ, so the scroll place and the chosen row stay: equal, one cell, a log moving on, one row moved, emptied = {real} changes (plant: all rows are made again, and the check fails)");

		var list = new PanelNode("list", PanelNodeKind.List) { Rows = [Row(1), Row(2)], Value = "row:2", Selectable = true, Lines = 6, Follow = true };
		var table = new PanelNode("table", PanelNodeKind.Table) { Columns = [new PanelColumn("Name") { Weight = 1 }, new PanelColumn("Note") { AtEnd = true }], Rows = [Row(1, "x")] };
		var printed = PanelTree.Print([list, table]);
		check(PanelTree.Same([list, table], [list with { Rows = [Row(1), Row(2)] }, table with { Columns = [new PanelColumn("Name") { Weight = 1 }, new PanelColumn("Note") { AtEnd = true }] }])
			&& !PanelTree.SameSelf(list, list with { Rows = [Row(1), Row(2, "y")] })
			&& PanelTree.Problem([list with { Rows = [Row(1), Row(1)] }]) == "the row id row:1 is used twice in list"
			&& PanelRows.Chosen(list) == 1 && PanelRows.Chosen(list with { Value = "row:9" }) == -1
			&& PanelRows.Limit(list) == 6 && PanelRows.Limit(list with { Lines = 0 }) == 0 && PanelRows.Limit(list with { Lines = 0, Rows = Enumerable.Range(0, 900).Select(i => Row(i)).ToList() }) == PanelRows.LongListLines
			&& PanelRows.Window(900, false, 200) == (0, 200) && PanelRows.Window(900, true, 200) == (700, 200)
			&& PanelRows.AtEnd(80, 20, 100) && !PanelRows.AtEnd(60, 20, 100)
			&& printed == "List list value \"row:2\" lines 6 follow choosable\n\trow row:1 \"name 1\" | \"\" Good\n\trow row:2 \"name 2\" | \"\" Good\nTable table\n\tcolumns Name weight 1 | Note end\n\trow row:1 \"name 1\" | \"x\" Good\n",
			"PN28 a list and a table are compared and printed with their columns, rows, cells and inks; a row id used twice is refused; a list keeps its height limit, and a very long one gets one by itself");

		string[] first3 = ["ash", "birch", "cedar"];
		string[] later4 = ["alder", "ash", "birch", "cedar"];
		static PanelNode[] Pick(IReadOnlyList<string> choices, int index, string? value = null, bool fills = false) => [new("tree", PanelNodeKind.Picker) { Choices = choices, Index = index, Value = value, FillOnOpen = fills }];
		bool Waits()
		{
			var said = new List<string>();
			var d = new FakeDrawer { Act = a => said.Add($"{a.Kind} {a.Index} {a.Text}") };
			d.Draw(Pick(first3, 1));
			var view = d.ViewOf("tree")!;
			d.Opened("tree");
			d.Draw(Pick(later4, 2));
			d.Draw(Pick(later4, 2));
			var open = $"{view.Items.Count} rows, {view.Filled} fill";
			d.Chose("tree", 2);
			d.Closed("tree");
			line = $"open: {open}; chosen: {string.Join(";", said)}; closed: {view.Items.Count} rows, row {view.Index}";
			return ReferenceEquals(view, d.ViewOf("tree")) && line == "open: 3 rows, 1 fill; chosen: Choose 3 cedar; closed: 4 rows, row 2";
		}
		var waits = Waits();
		real = line;
		check(waits && !Planted("panel-picker-refilled", Waits), $"PN29 an open picker keeps its rows while the choices change; a row chosen from it is given with its place in the new list, and the new list is shown once it closes ({real}) (plant: the open picker is filled again, and the check fails)");

		bool Late()
		{
			var given = new List<string>();
			void One(IReadOnlyList<string> after, bool fills)
			{
				var said = new List<string>();
				var d = new FakeDrawer { Act = a => said.Add($"{a.Kind} {a.Index} {a.Text}") };
				d.Draw(Pick(first3, 1, null, fills));
				d.Opened("tree");
				d.Draw(Pick(after, 0, null, fills));
				d.Draw(Pick(after, 0, null, fills));
				var from = d.ViewOf("tree")!.Items;
				d.Draw(Pick(after.Prepend("acacia").ToList(), 0, null, fills));
				d.Closed("tree");
				d.Chose("tree", from.ToList().IndexOf("cedar"), from);
				given.Add(string.Join(";", said));
			}
			One(later4, false);
			One(later4, true);
			One(["ash", "birch"], false);
			line = string.Join(" | ", given);
			return line == "Choose 4 cedar | Open -1 ;Choose 4 cedar | ";
		}
		var closedFirst = Late();
		real = line;
		check(closedFirst && !Planted("panel-choice-by-place", Late), $"PN39 a row chosen from a searched or filled picker is given by the list it stood in, also when the picker closes and shows its new choices before the row is told; a row that is gone gives nothing ({real}) (plant: the row's place is looked up in the new list, and the check fails)");

		bool InPlace()
		{
			var tickets = new List<string> { "two", "one" };
			var cells = new List<PanelCell> { new("old") };
			var rows = new List<PanelLine> { new("r1", cells) };
			var children = new List<PanelNode> { Text("in") };
			var given = new List<string>();
			foreach (var search in new[] { false, true })
			{
				var desk = new Desk(() => [new("pick", PanelNodeKind.Picker) { Choices = tickets, Search = search }, new("list", PanelNodeKind.List) { Rows = rows, Columns = [] }, new("group", PanelNodeKind.Group) { Children = children }]);
				desk.Does = a => given.Add($"{a.Index} {a.Text}");
				var view = desk.Drawer.ViewOf("pick")!;
				tickets.Insert(0, "three");
				cells[0] = new("new");
				rows.Add(new("r2", "more"));
				children.Add(Text("also"));
				var shown = desk.Surface.Last;
				given.Add($"{shown[0].Choices.Count} {shown[1].Rows.Count} {shown[1].Rows[0].Cells[0].Text} {shown[2].Children.Count}");
				desk.Surface.DrawNow();
				given.Add($"{view.Items.Count} rows, {desk.Surface.Last[1].Rows[0].Cells[0].Text}, {desk.Drawer.ViewOf("group")!.Children.Count}");
				desk.Drawer.Opened("pick");
				var from = view.Items;
				tickets.Insert(0, "four");
				desk.Surface.DrawNow();
				if (search)
					desk.Drawer.Closed("pick");
				desk.Drawer.Chose("pick", 2, search ? from : null);
				desk.Drawer.Closed("pick");
				given.Add($"{view.Items.Count} rows");
				(tickets, cells) = (["two", "one"], [new("old")]);
				(rows, children) = ([new("r1", cells)], [Text("in")]);
			}
			line = string.Join("; ", given);
			const string Right = "2 1 old 1; 3 rows, new, 2; 3 one; 4 rows";
			return line == $"{Right}; {Right}";
		}
		var inPlace = InPlace();
		real = line;
		check(inPlace && !Planted("panel-lists-shared", InPlace), $"PN49 an add-on may keep one list and change it in place: the choices, rows, cells and children that are drawn are copies, so every change is seen at the next draw, and the row chosen from a picker is the one that was shown, plain or searched ({real}) (plant: the add-on's own lists are used, and the check fails)");

		bool FromNone()
		{
			var said = new List<string>();
			foreach (var search in new[] { false, true })
			{
				var choices = new List<string>();
				var rows = new List<PanelLine>();
				var columns = new List<PanelColumn>();
				var children = new List<PanelNode>();
				var desk = new Desk(() => [new("pick", PanelNodeKind.Picker) { Choices = choices, Search = search }, new("table", PanelNodeKind.Table) { Rows = rows, Columns = columns }, new("group", PanelNodeKind.Group) { Children = children }]);
				var changes = desk.Drawer.Changes;
				choices.Add("first");
				rows.Add(new("r", "row"));
				children.Add(Text("in"));
				var last = desk.Surface.Last;
				said.Add($"{last[0].Choices.Count} {last[1].Rows.Count} {last[2].Children.Count}");
				desk.Surface.DrawNow();
				said.Add($"{desk.Drawer.ViewOf("pick")!.Items.Count} {desk.Drawer.ViewOf("group")!.Children.Count}, {desk.Drawer.Changes - changes} changes");
				changes = desk.Drawer.Changes;
				columns.Add(new("Name"));
				desk.Surface.DrawNow();
				said.Add($"{desk.Drawer.Changes - changes} change");
			}
			line = string.Join("; ", said);
			return line == "0 0 0; 1 1, 3 changes; 1 change; 0 0 0; 1 1, 3 changes; 1 change";
		}
		var fromNone = FromNone();
		real = line;
		check(fromNone && !Planted("panel-empty-shared", FromNone), $"PN55 a list that is empty when it is first described and is filled in place later is seen too: the choices, the rows, the columns and the children are drawn at the next draw ({real}) (plant: an empty list is not copied, and the check fails)");

		var filled = new List<string>();
		var filling = new FakeDrawer { Act = a => filled.Add(a.Kind.ToString()) };
		filling.Draw(Pick([], -1, "birch", true));
		var tree = filling.ViewOf("tree")!;
		filling.Opened("tree");
		filling.Draw(Pick([], -1, "birch", true));
		filling.Draw(Pick(first3, -1, "birch", true));
		var opened = $"{tree.Items.Count} rows, row {tree.Index}";
		filling.Draw(Pick(later4, -1, "birch", true));
		var stays = tree.Items.Count;
		filling.Closed("tree");
		check(filled.SequenceEqual(["Open"]) && opened == "3 rows, row 1" && stays == 3 && tree is { Index: 2, Items.Count: 4 }, $"PN30 a picker that fills when it opens asks once, shows the first answer while it is open and later ones after it closes ({opened}; after closing row {tree.Index} of {tree.Items.Count})");

		var none = Pick(first3, 1, "oak")[0];
		string[] twice2 = ["x", "same", "same"];
		check(PanelTree.Chosen(Pick(later4, 1, "birch")[0]) == 2 && PanelTree.Chosen(none) == -1 && PanelTree.Unlisted(none) == "oak" && PanelTree.Chosen(Pick(first3, 9)[0]) == -1
			&& PanelTree.Now(twice2, 2, ["same", "same", "x"]) == 1 && PanelTree.Now(first3, 0, ["oak"]) == -1
			&& PanelTree.Matching(["Old pine", "pine", "Pine cone", "épinette", "oak"], "pin").SequenceEqual([1, 2, 0, 3]) && PanelTree.Matching(first3, " ").Count == 3 && PanelTree.Matching(["red oak", "oak"], "oak red").SequenceEqual([0])
			&& PanelTree.Print(Pick(first3, 1)) == "Picker tree [ash | *birch | cedar]\n",
			"PN31 a picker's choice can be named by its text, so it is kept when the list changes and shown even when the list lacks it; the search finds every word anywhere, without regard to case or accents, and puts names that start with it first");

		PanelNode[] Group(bool on, bool fold = true) => [new("group", PanelNodeKind.Group) { Enabled = on, Children = [new("fold", PanelNodeKind.Fold) { On = true, Enabled = fold, Children = [new("deep", PanelNodeKind.Button) { Text = "Deep" }] }, new("name", PanelNodeKind.Entry)] }, new("free", PanelNodeKind.Button)];
		bool Grouped()
		{
			var on = true;
			var desk = new Desk(() => Group(on));
			var before = desk.Drawer.ViewOf("deep")!;
			desk.Drawer.Press("deep");
			on = false;
			desk.Surface.DrawNow();
			desk.Drawer.Press("deep");
			desk.Drawer.Press("free");
			var off = $"{desk.Drawer.ViewOf("deep")!.On} {desk.Drawer.ViewOf("name")!.On} {desk.Drawer.ViewOf("free")!.On}";
			on = true;
			desk.Surface.DrawNow();
			line = $"{desk.Said}; {off}; {desk.Drawer.ViewOf("deep")!.On}";
			return ReferenceEquals(before, desk.Drawer.ViewOf("deep")) && line == "deep, free; False False True; True";
		}
		var grouped = Grouped();
		real = line;
		check(grouped && !Planted("panel-group-ignored", Grouped) && !PanelTree.Usable(Group(true, false), "deep"), $"PN32 a disabled group, card or fold draws every control inside it disabled on every head, and their acts are refused; enabled again, the same controls come back ({real}) (plant: only the group itself is disabled, and the check fails)");

		check(PanelTree.Print([new("t", PanelNodeKind.Text) { Text = "x", Mono = true, MinWidth = 80, Size = PanelTextSize.Large }]) == "Text t \"x\" mono least 80\n"
			&& new[] { true, false }.All(phone => Enum.GetValues<PanelTextSize>().All(s => PanelLook.Points(PanelTextSize.Large, phone) >= PanelLook.Points(s, phone)) && PanelLook.Points(PanelTextSize.Large, phone) > PanelLook.Points(PanelTextSize.Title, phone)),
			"PN33 text can be monospaced, keep a least width and be one size larger than a title");

		PanelNode panes = new("panes", PanelNodeKind.Panes) { Children = [new("left", PanelNodeKind.Group) { MinWidth = 460, Children = [Text("in the left")] }, new("right", PanelNodeKind.Group) { Weight = 1, Children = [Text("in the right")] }] };
		bool Stacks() => PanelLook.Stacked(panes, 400) && PanelLook.Stacked(panes, 709) && !PanelLook.Stacked(panes, 710) && !PanelLook.Stacked(panes, 1200) && !PanelLook.Stacked(panes, 0);
		var paned = new FakeDrawer();
		paned.Draw([panes]);
		check(Stacks() && !Planted("panel-panes-squeezed", Stacks) && paned.Shape == "panes(left(in the left),right(in the right))" && PanelTree.Print([panes]).StartsWith("Panes panes\n\tGroup left least 460\n", StringComparison.Ordinal), "PN34 panes stand side by side while each has its least width, and one above the other on a narrow screen (plant: they never stack, and the check fails)");

		PanelNode[] Folded(bool open) => [Text("top"), new("fold", PanelNodeKind.Fold) { On = open, Children = [new("deep", PanelNodeKind.Heading) { Text = "Deep" }] }];
		bool Sought()
		{
			var open = true;
			var queue = new List<Action>();
			IPanelParts? held = null;
			var drawer = new FakeDrawer();
			var surface = new PanelSurface(Slot(new Provider((_, p) => { held = p; return new Screen(() => Folded(open), _ => Task.CompletedTask); })), "section", new PanelHead("desktop", new NoAsk(), queue.Add), drawer.Draw);
			var seen = new List<string>();
			surface.Reveal = id => seen.Add($"{id}{(drawer.ViewOf(id) is null ? "?" : "")}");
			void Run()
			{
				foreach (var work in queue.ToList())
				{
					queue.Remove(work);
					work();
				}
			}
			surface.DrawNow();
			held!.ScrollTo("deep");
			var early = seen.Count;
			Run();
			held.Changed();
			Run();
			open = false;
			held.ScrollTo("deep");
			Run();
			held.ScrollTo("nothing");
			Run();
			line = $"{early} before the draw; {string.Join(", ", seen)}";
			return line == "0 before the draw; deep, fold";
		}
		var sought = Sought();
		real = line;
		check(sought && !Planted("panel-scroll-hidden", Sought), $"PN35 a panel can ask for one of its nodes to be scrolled to: once, after the next draw, at the closed fold that hides it if there is one, and an unknown id does nothing ({real}) (plant: a node inside a closed fold is scrolled to, and the check fails)");

		static bool Plain() => Enum.GetValues<PanelTextSize>().All(size => new[] { true, false }.All(phone => PanelLook.Points(new PanelNode("h", PanelNodeKind.Heading) { Landmark = true, Size = size, Ink = PanelInk.Accent }, phone) is not (12 or 14)));
		PanelNode[] marked = [new("a", PanelNodeKind.Heading) { Text = "A", Landmark = true }, new("b", PanelNodeKind.Heading) { Text = "B" }, new("c", PanelNodeKind.Text) { Landmark = true }, new("fold", PanelNodeKind.Fold) { Children = [new("d", PanelNodeKind.Heading) { Text = "D", Landmark = true }] }];
		check(Plain() && !Planted("panel-landmark-as-header", Plain) && string.Join(",", PanelTree.Marks(marked).Select(n => n.Id)) == "a,d" && PanelTree.Print(marked[..1]) == "Heading a \"A\" landmark\n",
			"PN36 a heading can be marked as a landmark that a host's jump list and search may use; it is never drawn in the 12 or 14 points of an app's own section headers, on either head (plant: it keeps the size it asked for, and the check fails)");

		static IReadOnlyList<PanelNode> Any(Random random, int depth, ref int next)
		{
			var nodes = new List<PanelNode>();
			for (var i = random.Next(1, 5); i > 0; i--)
			{
				var kind = (PanelNodeKind) random.Next((int) PanelNodeKind.Fold + 1);
				nodes.Add(new("n" + next++, kind)
				{
					Text = random.Next(3) == 0 ? "" : "text \\ \n" + random.Next(100),
					Tip = random.Next(4) == 0 ? "a tip" : null,
					Ink = (PanelInk) random.Next(6),
					Size = (PanelTextSize) random.Next(4),
					Role = (PanelRole) random.Next(4),
					Bold = random.Next(2) == 0,
					Selectable = random.Next(2) == 0,
					Enabled = random.Next(3) > 0,
					Overlaps = random.Next(2) == 0,
					On = random.Next(2) == 0,
					Index = random.Next(-1, 4),
					Part = random.Next(3) == 0 ? random.NextDouble() : null,
					Value = random.Next(3) == 0 ? "a \n value" : null,
					Hint = random.Next(3) == 0 ? "a hint" : null,
					Revision = random.Next(3),
					Weight = random.Next(3),
					Choices = kind == PanelNodeKind.Picker ? ["one", "two", "th\\ree"] : [],
					Children = depth < 3 && random.Next(3) == 0 ? Any(random, depth + 1, ref next) : [],
				});
			}
			return nodes;
		}
		static string Printed(IReadOnlyList<PanelNode> tree)
		{
			var text = new System.Text.StringBuilder();
			Before(text, tree, 0);
			return text.ToString();
		}
		static List<IReadOnlyList<PanelNode>> Example(IPanelProvider provider, params PanelAct[] acts)
		{
			using var surface = PanelSurface.Of(provider, new PanelHead("desktop", new NoAsk(), work => work()), new FakeDrawer().Draw);
			surface.DrawNow();
			var seen = new List<IReadOnlyList<PanelNode>> { surface.Last };
			foreach (var act in acts)
			{
				surface.ActAsync(act).GetAwaiter().GetResult();
				seen.Add(surface.Last);
			}
			return seen;
		}
		var example = Example(new Is2lExamples.DescribedPanel.DescribedProvider(), new("on", PanelActKind.Toggle) { On = true }, new("size", PanelActKind.Choose) { Index = 2 }, new("draft", PanelActKind.Commit) { Text = "a \\ note" }, new("more", PanelActKind.Toggle) { On = true }, new("fail", PanelActKind.Press));
		var made = new Random(20261222);
		var trees = new List<IReadOnlyList<PanelNode>>(example);
		for (var i = 0; i < 2000; i++)
		{
			var next = 0;
			trees.Add(Any(made, 0, ref next));
		}
		bool Alike() => trees.All(t => PanelTree.Print(t) == Printed(t));
		check(Alike() && !Planted("panel-print-grown", Alike) && example.All(t => t.Count > 5) && example.Select(PanelTree.Print).Distinct().Count() == example.Count, $"PN37 a tree that uses only the kinds and properties of panel/1 prints exactly as it did before panel/1.1: {example.Count} states of the example and {trees.Count - example.Count} made-up trees, {trees.Sum(t => PanelTree.All(t).Count())} nodes (plant: a new property is printed when it is not set, and the check fails)");

		var every = Example(new Is2lExamples.DescribedPanel.EveryKindProvider(), new("place", PanelActKind.Open), new("allowed", PanelActKind.Toggle) { On = false }, new("table", PanelActKind.Choose) { Index = 1, Text = "Blue" }, new("live", PanelActKind.Commit) { Text = "word" }, new("take", PanelActKind.Press), new("start", PanelActKind.Press), new("stop", PanelActKind.Press), new("live", PanelActKind.Commit) { Text = "words" }, new("ticket", PanelActKind.Choose) { Index = 0, Text = "Ticket 19" });
		var missing = Enum.GetValues<PanelNodeKind>().Where(k => k <= PanelNodeKind.Panes).Except(every.SelectMany(PanelTree.All).Select(n => n.Kind)).Except([PanelNodeKind.Progress, PanelNodeKind.Fold]).ToList();
		check(missing.Count == 0 && every.All(t => t[0].Id == "title") && PanelTree.Find(every[^1], "table")!.Value == "Blue" && PanelTree.Find(every[^1], "take.text")!.Text == "Taken: word." && every.Any(t => PanelTree.Find(t, "run.text")!.Text == "Running with word.") && PanelTree.Find(every[^1], "run.text")!.Text == "Stopped." && PanelTree.Find(every[^1], "live.odd") is not null && PanelTree.Find(every[5], "live.odd") is null && PanelTree.Find(every[^1], "ticket")!.Value == "Ticket 19" && PanelTree.Marks(every[0]).Count >= 6 && !PanelTree.Usable(every[^1], "inside.press"), $"PN38 the example's second panel holds every kind the first one does not, and draws without a fault ({PanelTree.All(every[0]).Count()} nodes{(missing.Count > 0 ? "; missing " + string.Join(", ", missing) : "")})");

		static bool Still() => !PanelTree.WheelTurnsPicker(false) && PanelTree.WheelTurnsPicker(true);
		check(Still() && !Planted("panel-wheel-chooses", Still), "PN22 the mouse wheel over a closed picker is left to the panel behind it and never changes the choice; over an open one it moves the list (plant: the closed picker takes the wheel, and the check fails)");

		var live = new FakeDrawer();
		live.Draw(Form("1"));
		live.ViewOf("name")!.Focused = true;
		live.Draw(Form("2"));
		var kept = live.ViewOf("name")!.Typed;
		live.ViewOf("name")!.Focused = false;
		live.Left("name");
		var shown = live.ViewOf("name")!.Typed;
		check(kept == "1" && shown == "2" && live.TypedIn("name") == "2", $"PN21 a value that changed while the entry had the focus is shown when the focus leaves and nothing was typed ({kept}, then {shown})");
	}
}
