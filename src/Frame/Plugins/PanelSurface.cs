using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Is2l.Host;

namespace Isleep2late.Files.Services.Plugins;

public sealed class PanelHead(string head, IPanelAsk ask, Action<Action> post)
{
	public string Head { get; } = head;

	public IPanelAsk Ask { get; } = ask;

	public Action<Action> Post { get; } = post;

	public Func<Type, object?> Port { get; init; } = _ => null;

	public Func<string, bool> Has { get; init; } = _ => false;

	public Action<string>? Log { get; init; }

	public Func<PanelOpening, Task<string?>>? Open { get; init; }

	public IPanelPictures? Pictures { get; init; }

	public IPanelSecrets? Secrets { get; init; }

	public IPanelNatives? Natives { get; init; }
}

public sealed record PanelOpening(IPanelProvider Provider, string Surface, string Title, string? Argument, CancellationToken Ending);

public sealed class PanelSurface : IDisposable
{
	public const string FaultId = "surface.fault";

	public const int SlowMilliseconds = 50;

	public const int LongestHold = 2000;

	private readonly HostSlot<IPanelProvider> slot;
	private readonly PanelHead head;
	private readonly Action<IReadOnlyList<PanelNode>> draw;
	private readonly CancellationTokenSource ending = new();
	private IPanelProvider? provider;
	private IPanelProvider? shownBy;
	private IPanelScreen? screen;
	private int holds;
	private int seenRevision = -1;
	private int queued;
	private int acting;
	private bool visible = true;
	private bool waiting;
	private bool saidSlow;
	private bool disposed;
	private readonly Dictionary<string, Late> late = new(StringComparer.Ordinal);
	private int committing;
	private int commits;
	private int committed;
	private int failed;
	private int told;
	private int edits;
	private PanelAct? press;
	private PanelNode? pressNode;
	private int pressAction;
	private readonly Dictionary<string, int> telling = new(StringComparer.Ordinal);
	private string? trouble;
	private string? sought;
	private IReadOnlyList<PanelNode> last = [];
	private IReadOnlyList<PanelNode> shown = [];
	private readonly TaskCompletionSource<string?> result = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private string? given;
	private Parts? seated;
	private bool onScreen = true;
	private bool toldShown;
	private readonly HashSet<string> downs = new(StringComparer.Ordinal);
	private readonly List<PanelAct> ups = [];
	private (PanelAct Down, PanelAct Up)? early;

	private sealed record Late(PanelAct Act, int Action, int Revision, string? Value, bool Told);

	public PanelSurface(HostSlot<IPanelProvider> slot, string surface, PanelHead head, Action<IReadOnlyList<PanelNode>> draw)
	{
		this.slot = slot;
		this.head = head;
		this.draw = draw;
		Name = surface;
	}

	public static PanelSurface Of(IPanelProvider only, PanelHead head, Action<IReadOnlyList<PanelNode>> draw) =>
		new(new HostSlot<IPanelProvider>(HostPanels.OwnSurface, SlotTrust.Trusted, null, only), HostPanels.OwnSurface, head, draw);

	public static PanelSurface Of(PanelOpening opening, PanelHead head, Action<IReadOnlyList<PanelNode>> draw) =>
		new(new HostSlot<IPanelProvider>(HostPanels.OwnSurface, SlotTrust.Trusted, null, opening.Provider), opening.Surface, head, draw) { Argument = opening.Argument, Opened = true };

	public string Name { get; }

	public string? Argument { get; private init; }

	public bool Opened { get; private init; }

	public Task<string?> Result => result.Task;

	public Action? Shut { get; set; }

	public bool OnScreen
	{
		get => onScreen;
		set
		{
			onScreen = value;
			Tell();
		}
	}

	private void Tell()
	{
		if (disposed || screen is not { } now || toldShown == onScreen)
			return;
		toldShown = onScreen;
		Told(now, onScreen);
	}

	private void Told(IPanelScreen now, bool shown)
	{
		if (!shown && PluginHost2.ProofPlant == "panel-hidden-untold")
			return;
		try
		{
			now.Shown(shown);
		}
		catch (Exception ex)
		{
			head.Log?.Invoke($"{slot.Name} {Name}: the panel failed when it was told that it is {(shown ? "shown" : "hidden")} ({Why(ex)})");
		}
	}

	public async Task<bool> MayCloseAsync()
	{
		if (disposed || screen is not { } now || PluginHost2.ProofPlant == "panel-close-unguarded")
			return true;
		try
		{
			return await now.MayClose(ending.Token);
		}
		catch (OperationCanceledException)
		{
			return true;
		}
		catch (Exception ex)
		{
			head.Log?.Invoke($"{slot.Name} {Name}: the panel failed when it was asked whether it may close ({Why(ex)}), so it closes");
			return true;
		}
	}

	private Task<string?> OpenFrom(Parts parts, IPanelProvider from, string surface, string title, string? argument)
	{
		if (disposed || parts.Ended)
			return Task.FromResult<string?>(null);
		if (head.Open is not { } open)
		{
			head.Log?.Invoke($"{slot.Name} {Name}: {surface} was not opened, because this app has no window or page of its own for a panel");
			return Task.FromResult<string?>(null);
		}
		try
		{
			return open(new PanelOpening(from, surface, title, argument, parts.Ending));
		}
		catch (Exception ex)
		{
			head.Log?.Invoke($"{slot.Name} {Name}: {surface} could not be opened ({Why(ex)})");
			return Task.FromResult<string?>(null);
		}
	}

	private void CloseFrom(Parts parts, string? with)
	{
		if (disposed || parts.Ended || Shut is not { } shut)
			return;
		given = with;
		head.Post(shut);
	}

	public Action<string>? Reveal { get; set; }

	public void ScrollTo(string id)
	{
		sought = id;
		Redraw();
	}

	public void Log(string line) => head.Log?.Invoke($"{slot.Name} {Name}: {line}");

	public IPanelProvider? Provider => provider;

	public IReadOnlyList<PanelNode> Last => last;

	public int Views { get; private set; }

	public bool Busy => Volatile.Read(ref acting) > 0;

	public bool Visible
	{
		get => visible;
		set
		{
			visible = value;
			if (value && waiting)
				Redraw();
			if (!value)
				Lift(_ => true);
			OnScreen = value;
		}
	}

	public int Held { get; private set; }

	public int Hold() => Held = PluginHost2.ProofPlant == "panel-moved-under-pointer" ? 0 : ++holds;

	public void Release(int hold)
	{
		if (hold == 0 || hold != Held)
			return;
		Held = 0;
		if (waiting)
			Redraw();
	}

	private bool Behind => Volatile.Read(ref queued) != 0 || waiting && Held != 0;

	public void Redraw()
	{
		if (disposed)
			return;
		if (!visible || Held != 0)
		{
			waiting = true;
			return;
		}
		if (Interlocked.Exchange(ref queued, 1) == 0)
			head.Post(() =>
			{
				Volatile.Write(ref queued, 0);
				if (Held == 0)
					DrawNow();
				else
					waiting = true;
			});
	}

	public void DrawNow() => DrawNow(true);

	private void DrawNow(bool follows)
	{
		if (disposed)
			return;
		waiting = false;
		last = Look();
		if (Held != 0)
			waiting = true;
		else
			Draw();
		if (follows && (late.Count > 0 || ups.Count > 0) && !Busy)
			head.Post(() => _ = FollowAsync());
	}

	private void Draw()
	{
		(shown, shownBy) = (last, provider);
		draw(last);
		if (downs.Count > 0)
			Lift(id => PanelTree.Find(last, id) is not { Kind: PanelNodeKind.Hold } || !PanelTree.Usable(last, id) || PanelTree.Shown(last, id) != id);
		if (Interlocked.Exchange(ref sought, null) is { } id && PanelTree.Shown(last, id) is { } seen)
			Reveal?.Invoke(seen);
	}

	private IReadOnlyList<PanelNode> Look()
	{
		while (true)
		{
			string? builtInFault = null;
			if (screen is null || slot.Revision != seenRevision)
				builtInFault = Seat();
			if (screen is not { } now)
				return builtInFault is null ? [] : [Reason($"This panel could not be drawn ({builtInFault}). The rest of the app is not affected.")];
			try
			{
				var watch = Stopwatch.StartNew();
				Views++;
				var tree = PanelTree.Taken(now.View(), out var wrong);
				if (watch.ElapsedMilliseconds > SlowMilliseconds && !saidSlow)
				{
					saidSlow = true;
					head.Log?.Invoke($"{slot.Name} {Name}: the panel took {watch.ElapsedMilliseconds} ms to describe itself (more than {SlowMilliseconds} ms is slow)");
				}
				if (wrong is null && tree.Any(n => n.Id == FaultId) && PluginHost2.ProofPlant != "panel-fault-id-taken")
					wrong = $"the id {FaultId} is the app's own";
				if (wrong is not null)
					throw new InvalidOperationException($"the panel described itself wrongly: {wrong}");
				return trouble is null ? tree : [Reason(trouble), .. tree];
			}
			catch (Exception ex) when (PluginHost2.ProofPlant != "panel-builtin-unguarded" || !ReferenceEquals(provider, slot.BuiltIn))
			{
				if (Drop(ex) is { } why)
					return [Reason($"This panel could not be drawn ({why}). The rest of the app is not affected.")];
			}
		}
	}

	private static PanelNode Reason(string line) => new(FaultId, PanelNodeKind.Text) { Text = line, Ink = PanelInk.Warn, Size = PanelTextSize.Small };

	private static string Why(Exception ex) => $"{ex.GetType().Name}: {PluginStore.Reason(ex.Message)}";

	private string? Drop(Exception ex)
	{
		var failed = provider;
		Close();
		if (failed is null)
			return Why(ex);
		head.Log?.Invoke($"{slot.Name} {Name}: {slot.Fault(failed, ex)}");
		if (!ReferenceEquals(failed, slot.BuiltIn))
			return null;
		seenRevision = slot.Revision;
		return Why(ex);
	}

	private string? Seat()
	{
		seenRevision = slot.Revision;
		foreach (var next in slot.Each())
		{
			if (screen is not null && ReferenceEquals(next, provider))
				return null;
			IPanelScreen? opened;
			var parts = new Parts(this, next);
			try
			{
				opened = next.Open(Name, parts);
			}
			catch (Exception ex) when (PluginHost2.ProofPlant != "slot-no-fallback")
			{
				parts.End();
				head.Log?.Invoke($"{slot.Name} {Name}: {slot.Fault(next, ex)}");
				seenRevision = slot.Revision;
				if (ReferenceEquals(next, slot.BuiltIn))
				{
					Close();
					return Why(ex);
				}
				continue;
			}
			if (opened is null)
				parts.End();
			if (opened is null && PluginHost2.ProofPlant != "panel-null-blank")
				continue;
			Close();
			provider = next;
			screen = opened;
			seated = opened is null ? null : parts;
			trouble = null;
			if (screen is not null && Name != HostPanels.OwnSurface && !Opened)
				head.Log?.Invoke($"{slot.Name} {Name}: drawn by {slot.By(next)}");
			Tell();
			return null;
		}
		Close();
		return null;
	}

	private void Lift(Func<string, bool> which)
	{
		foreach (var id in downs.Where(which).ToList())
			_ = UpAsync(new PanelAct(id, PanelActKind.Up) { At = Stopwatch.GetTimestamp() });
	}

	private async Task UpAsync(PanelAct act)
	{
		if (press is { Kind: PanelActKind.Down } waits && waits.Id == act.Id)
		{
			early = (waits, act);
			return;
		}
		if (!downs.Contains(act.Id) || PluginHost2.ProofPlant == "panel-hold-stuck")
			return;
		if (Busy && PanelTree.Find(last, act.Id) is not { Overlaps: true } && PluginHost2.ProofPlant != "panel-hold-early")
		{
			if (!ups.Exists(u => u.Id == act.Id))
				ups.Add(act);
			return;
		}
		downs.Remove(act.Id);
		ups.RemoveAll(u => u.Id == act.Id);
		await RunAsync(act);
		await FollowAsync();
	}

	private void LastUps(IPanelScreen? old)
	{
		var owed = downs.ToList();
		downs.Clear();
		ups.Clear();
		early = null;
		if (old is null || PluginHost2.ProofPlant == "panel-hold-stuck")
			return;
		foreach (var id in owed)
		{
			try
			{
				var told = old.ActAsync(new PanelAct(id, PanelActKind.Up) { At = Stopwatch.GetTimestamp() }, CancellationToken.None);
				if (!told.IsCompleted)
					told.ContinueWith(t => head.Log?.Invoke($"{slot.Name} {Name}: Up {id} failed ({Why(t.Exception!.GetBaseException())})"), TaskContinuationOptions.OnlyOnFaulted);
				else if (told.Exception is { } fault)
					head.Log?.Invoke($"{slot.Name} {Name}: Up {id} failed ({Why(fault.GetBaseException())})");
			}
			catch (Exception ex)
			{
				head.Log?.Invoke($"{slot.Name} {Name}: Up {id} failed ({Why(ex)})");
			}
		}
	}

	private void Close()
	{
		var old = screen;
		var parts = seated;
		LastUps(old);
		screen = null;
		provider = null;
		seated = null;
		late.Clear();
		press = null;
		sought = null;
		parts?.End();
		if (toldShown && old is not null)
			Told(old, false);
		toldShown = false;
		try
		{
			old?.Dispose();
		}
		catch (Exception ex)
		{
			head.Log?.Invoke($"{slot.Name} {Name}: the panel failed while closing ({Why(ex)})");
		}
	}

	public static bool Binding(Exception ex) =>
		ex is TypeLoadException or MissingMemberException or BadImageFormatException or FileLoadException or InvalidProgramException
		|| ex is TypeInitializationException { InnerException: { } inner } && Binding(inner)
		|| ex is FileNotFoundException { FileName: { } file } && file.Contains(", Version=", StringComparison.Ordinal);

	public Task ActAsync(PanelAct act) => ActAsync(act, 0);

	public Task ActAsync(PanelAct act, int action) => ActAsync(act, action, false);

	private async Task ActAsync(PanelAct act, int action, bool waited, PanelNode? from = null)
	{
		if (disposed || screen is null || provider is null)
			return;
		if (act.Kind == PanelActKind.Up)
		{
			await UpAsync(act);
			return;
		}
		var typed = PanelTree.Typed(act.Kind);
		var kept = typed || act.Kind == PanelActKind.Open;
		if (!typed && action != 0 && action == failed)
		{
			Redraw();
			return;
		}
		var was = from ?? PanelTree.Find(shown, act.Id);
		if (!typed && Behind && (action != 0 && action == committed || Held != 0))
			DrawNow();
		if (!ReferenceEquals(provider, shownBy) || PanelTree.Find(last, act.Id) is not { } node)
		{
			Redraw();
			return;
		}
		if (was is not null && PanelTree.Placed(act, was, node) is var placed)
		{
			if (placed is null)
			{
				Redraw();
				return;
			}
			(act, was) = (placed, node);
		}
		var usable = PanelTree.Usable(last, act.Id);
		if (kept)
		{
			if (!waited)
				Settled(act);
		}
		else if (usable && press is null && action != 0 && Follows(action, node) && PluginHost2.ProofPlant != "panel-press-lost"
			|| PluginHost2.ProofPlant == "panel-press-queued" && Busy && !node.Overlaps)
		{
			(press, pressAction, pressNode) = (act, action, was);
			foreach (var (key, own) in late.Where(l => Own(l.Value)).ToList())
			{
				late.Remove(key);
				late["pressed " + key] = own;
			}
			return;
		}
		var later = kept && !waited && press is not null && action > pressAction && PluginHost2.ProofPlant != "panel-press-after-later";
		if (!usable || later || !node.Overlaps && Busy)
		{
			if (kept)
				late[Key(act)] = new Late(act, action, node.Revision, node.Value, telling.ContainsKey(act.Id));
			Redraw();
			return;
		}
		var commit = act.Kind == PanelActKind.Commit && action != 0;
		if (commit)
		{
			commits = committing == action ? commits + 1 : 1;
			committing = action;
		}
		if (act.Kind == PanelActKind.Edit)
			told = Math.Max(told, action);
		if (!kept && press is { } waits && !Outlasts(waits, act) && PluginHost2.ProofPlant != "panel-press-after-later")
			press = null;
		if (act.Kind == PanelActKind.Down)
			downs.Add(act.Id);
		var run = RunAsync(act);
		if (!kept && late.Count > 0 && !run.IsCompleted)
			head.Post(() => _ = FollowAsync());
		var done = await run;
		if (early is { } owed && ReferenceEquals(owed.Down, act))
		{
			early = null;
			await UpAsync(owed.Up);
		}
		if (commit)
		{
			if (committing == action && --commits == 0)
				committing = 0;
			if (done)
				committed = Math.Max(committed, action);
			else
				failed = Math.Max(failed, action);
			if (!done && action == pressAction)
				press = null;
		}
		await FollowAsync();
	}

	private static string Key(PanelAct act) => act.Kind + " " + act.Id;

	private bool Follows(int action, PanelNode node)
	{
		var own = action == committing;
		if (node.Overlaps)
			return own;
		if (Volatile.Read(ref acting) != edits + (own ? commits : 0))
			return false;
		return own || edits > 0 && (action == committed && PluginHost2.ProofPlant != "panel-press-behind-told"
			|| PluginHost2.ProofPlant != "panel-press-behind-live" && late.Values.Any(l => l.Act.Kind == PanelActKind.Commit && l.Action == action)
			|| PluginHost2.ProofPlant != "panel-press-behind-deleted" && (action == told || late.Values.Any(l => l.Act.Kind == PanelActKind.Edit && l.Action == action)));
	}

	private bool Outlasts(PanelAct waits, PanelAct given) =>
		waits.Id != given.Id && PluginHost2.ProofPlant != "panel-stop-dropped" && PanelTree.Find(last, waits.Id) is { Overlaps: true };

	private bool Own(Late waiting) => press is not null && PanelTree.Typed(waiting.Act.Kind) && waiting.Action == pressAction;

	private static bool Stale(Late waiting, PanelNode? node) =>
		node is null || node.Revision != waiting.Revision || node.Value != waiting.Value && (!waiting.Told || PluginHost2.ProofPlant == "panel-answer-replaces");

	public bool Keeps(PanelNode node) => late.Values.Any(l => l.Act.Kind == PanelActKind.Commit && l.Act.Id == node.Id && !Stale(l, node));

	private void Tells(PanelAct act)
	{
		telling[act.Id] = telling.GetValueOrDefault(act.Id) + 1;
		if (PanelTree.Find(last, act.Id) is not { } node)
			return;
		foreach (var (key, waiting) in late.Where(l => l.Value.Act.Id == act.Id && !Stale(l.Value, node)).ToList())
			late[key] = waiting with { Value = node.Value, Told = true };
	}

	private void Settled(PanelAct act)
	{
		late.Remove(Key(act));
		if (act.Kind == PanelActKind.Commit)
			late.Remove(PanelActKind.Edit + " " + act.Id);
	}

	private async Task FollowAsync()
	{
		if (disposed || late.Count == 0 && press is null && ups.Count == 0)
			return;
		if (ups.Count > 0 && !Busy)
		{
			var up = ups[0];
			ups.RemoveAt(0);
			if (downs.Remove(up.Id))
			{
				await RunAsync(up);
				await FollowAsync();
				return;
			}
		}
		if (Behind)
			DrawNow(PluginHost2.ProofPlant == "panel-held-without-rest");
		foreach (var (key, waiting) in late.Where(l => Stale(l.Value, PanelTree.Find(last, l.Value.Act.Id))).ToList())
		{
			late.Remove(key);
			if (Own(waiting))
				press = null;
		}
		foreach (var (key, waiting) in late.Where(l => press is null || l.Value.Action <= pressAction).OrderBy(l => l.Value.Act.Kind != PanelActKind.Commit).ThenBy(l => l.Value.Action).ToList())
		{
			if (!PanelTree.Usable(last, waiting.Act.Id))
			{
				if (Own(waiting))
					press = null;
				continue;
			}
			if (Busy && PanelTree.Find(last, waiting.Act.Id) is not { Overlaps: true })
				continue;
			late.Remove(key);
			await ActAsync(waiting.Act, waiting.Action, true);
			return;
		}
		if (press is not { } next || committing == pressAction || Busy && PanelTree.Find(last, next.Id) is not { Overlaps: true })
			return;
		press = null;
		await ActAsync(next, 0, false, pressNode);
	}

	private async Task<bool> RunAsync(PanelAct act)
	{
		if (screen is not { } now || provider is not { } from)
			return false;
		Interlocked.Increment(ref acting);
		if (act.Kind == PanelActKind.Edit)
			edits++;
		if (PanelTree.Typed(act.Kind))
			Tells(act);
		trouble = null;
		try
		{
			await now.ActAsync(act, ending.Token);
			return true;
		}
		catch (OperationCanceledException)
		{
			return false;
		}
		catch (Exception ex)
		{
			if (PluginHost2.ProofPlant == "panel-act-retried")
				await now.ActAsync(act, ending.Token);
			trouble = $"That did not finish ({Why(ex)}). Nothing is tried again by itself.";
			head.Log?.Invoke($"{slot.Name} {Name}: {act.Kind} {act.Id} failed ({Why(ex)})");
			if (Binding(ex) && ReferenceEquals(from, provider) && !ReferenceEquals(from, slot.BuiltIn))
			{
				var said = trouble;
				Drop(ex);
				_ = Seat();
				trouble = said;
			}
			return false;
		}
		finally
		{
			Interlocked.Decrement(ref acting);
			if (act.Kind == PanelActKind.Edit)
				edits--;
			if (telling.GetValueOrDefault(act.Id) > 1)
				telling[act.Id]--;
			else if (PanelTree.Typed(act.Kind))
				telling.Remove(act.Id);
			Redraw();
		}
	}

	public void Dispose()
	{
		if (disposed)
			return;
		disposed = true;
		LastUps(screen);
		ending.Cancel();
		Close();
		result.TrySetResult(given);
	}

	private sealed class Parts(PanelSurface owner, IPanelProvider from) : IPanelParts
	{
		private readonly CancellationTokenSource ending = new();

		public CancellationToken Ending => ending.Token;

		public bool Ended => ending.IsCancellationRequested;

		public void End()
		{
			try
			{
				ending.Cancel();
			}
			catch (AggregateException ex)
			{
				owner.head.Log?.Invoke($"{owner.slot.Name} {owner.Name}: a window or page of the panel failed while closing ({Why(ex.InnerException ?? ex)})");
			}
		}

		public string Head => owner.head.Head;

		public IPanelAsk Ask => owner.head.Ask;

		public T? Port<T>() where T : class => owner.head.Port(typeof(T)) as T;

		public bool Has(string feature) => feature is HostPanels.Capability or HostPanels.Later or HostPanels.Wider || owner.head.Has(feature);

		public void Changed() => owner.Redraw();

		public void ScrollTo(string id) => owner.ScrollTo(id);

		public string? Argument => owner.Argument;

		public Task<string?> Open(string surface, string title, string? argument) => owner.OpenFrom(this, from, surface, title, argument);

		public void Close(string? result) => owner.CloseFrom(this, result);

		public bool HasSecret(string name) => PanelSecrets.Has(owner.head.Secrets, name, owner.head.Log);

		public bool HasNative(string name) => PanelNatives.Has(owner.head.Natives, name, owner.head.Log);
	}
}
