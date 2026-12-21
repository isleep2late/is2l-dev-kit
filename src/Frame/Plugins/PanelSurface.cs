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
}

public sealed class PanelSurface : IDisposable
{
	public const string FaultId = "surface.fault";

	public const int SlowMilliseconds = 50;

	private readonly HostSlot<IPanelProvider> slot;
	private readonly PanelHead head;
	private readonly Action<IReadOnlyList<PanelNode>> draw;
	private readonly CancellationTokenSource ending = new();
	private IPanelProvider? provider;
	private IPanelScreen? screen;
	private int seenRevision = -1;
	private int queued;
	private int acting;
	private bool visible = true;
	private bool waiting;
	private bool saidSlow;
	private bool disposed;
	private string? trouble;
	private IReadOnlyList<PanelNode> last = [];

	public PanelSurface(HostSlot<IPanelProvider> slot, string surface, PanelHead head, Action<IReadOnlyList<PanelNode>> draw)
	{
		this.slot = slot;
		this.head = head;
		this.draw = draw;
		Name = surface;
	}

	public static PanelSurface Of(IPanelProvider only, PanelHead head, Action<IReadOnlyList<PanelNode>> draw) =>
		new(new HostSlot<IPanelProvider>(HostPanels.OwnSurface, SlotTrust.Trusted, null, only), HostPanels.OwnSurface, head, draw);

	public string Name { get; }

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
		}
	}

	public void Redraw()
	{
		if (disposed)
			return;
		if (!visible)
		{
			waiting = true;
			return;
		}
		if (Interlocked.Exchange(ref queued, 1) == 0)
			head.Post(() =>
			{
				Volatile.Write(ref queued, 0);
				DrawNow();
			});
	}

	public void DrawNow()
	{
		if (disposed)
			return;
		waiting = false;
		last = Look();
		draw(last);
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
				var tree = now.View();
				if (watch.ElapsedMilliseconds > SlowMilliseconds && !saidSlow)
				{
					saidSlow = true;
					head.Log?.Invoke($"{slot.Name} {Name}: the panel took {watch.ElapsedMilliseconds} ms to describe itself (more than {SlowMilliseconds} ms is slow)");
				}
				if (PanelTree.Problem(tree) is { } wrong)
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
			try
			{
				opened = next.Open(Name, new Parts(this));
			}
			catch (Exception ex) when (PluginHost2.ProofPlant != "slot-no-fallback")
			{
				head.Log?.Invoke($"{slot.Name} {Name}: {slot.Fault(next, ex)}");
				seenRevision = slot.Revision;
				if (ReferenceEquals(next, slot.BuiltIn))
				{
					Close();
					return Why(ex);
				}
				continue;
			}
			if (opened is null && PluginHost2.ProofPlant != "panel-null-blank")
				continue;
			Close();
			provider = next;
			screen = opened;
			trouble = null;
			if (screen is not null && Name != HostPanels.OwnSurface)
				head.Log?.Invoke($"{slot.Name} {Name}: drawn by {slot.By(next)}");
			return null;
		}
		Close();
		return null;
	}

	private void Close()
	{
		var old = screen;
		screen = null;
		provider = null;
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

	public async Task ActAsync(PanelAct act)
	{
		if (disposed || screen is not { } now || provider is not { } from)
			return;
		var node = PanelTree.Find(last, act.Id);
		if (node is { Enabled: false } || node is null || !node.Overlaps && Busy)
		{
			Redraw();
			return;
		}
		Interlocked.Increment(ref acting);
		trouble = null;
		try
		{
			await now.ActAsync(act, ending.Token);
		}
		catch (OperationCanceledException)
		{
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
		}
		finally
		{
			Interlocked.Decrement(ref acting);
			Redraw();
		}
	}

	public void Dispose()
	{
		if (disposed)
			return;
		disposed = true;
		ending.Cancel();
		Close();
	}

	private sealed class Parts(PanelSurface owner) : IPanelParts
	{
		public string Head => owner.head.Head;

		public IPanelAsk Ask => owner.head.Ask;

		public T? Port<T>() where T : class => owner.head.Port(typeof(T)) as T;

		public bool Has(string feature) => feature == HostPanels.Capability || owner.head.Has(feature);

		public void Changed() => owner.Redraw();
	}
}
