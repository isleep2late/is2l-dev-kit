using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Isleep2late.Files.Services.Plugins;

public enum SlotTrust
{
	Trusted,
	Release,
}

public sealed record SlotOwner(string Id, string Name, string Version, bool Seeded, bool TrustedSigned, bool ReleaseSigned, IReadOnlyCollection<string> Granted)
{
	public static SlotOwner Of(InstalledPlugin plugin, IReadOnlyCollection<string> granted) =>
		new(plugin.Manifest.Id, plugin.Manifest.Name, plugin.Manifest.Version, plugin.Seeded, plugin.Signature.Trusted, PluginSeeds.ReleaseSigned(plugin.Signature), granted);

	public bool Passes(SlotTrust trust) => trust switch
	{
		SlotTrust.Release => Seeded || ReleaseSigned,
		_ => Seeded || TrustedSigned,
	};

	public string TrustText => Seeded ? "it comes with the app" : ReleaseSigned ? "it is signed with the release key" : TrustedSigned ? "it is signed by a key this app trusts" : "it is not signed by a key this app trusts";
}

public abstract class HostSlot
{
	internal HostSlot(string name, SlotTrust trust, string? permission)
	{
		Name = name;
		Trust = trust;
		Permission = permission;
	}

	public string Name { get; }

	public SlotTrust Trust { get; }

	public string? Permission { get; }

	public abstract Type Contract { get; }

	internal abstract IDisposable Add(SlotOwner owner, object provider);

	internal abstract bool FilledBy(string ownerId);

	public string? Refusal(SlotOwner owner)
	{
		if (PluginHost2.ProofPlant == "slot-trust-open")
			return null;
		if (!owner.Passes(Trust))
			return $"{owner.Name} may not fill the slot {Name}: it is open to add-ons that come with the app{(Trust == SlotTrust.Release ? " or are signed with the release key" : " or are signed by a key this app trusts")}, and {owner.TrustText}";
		if (Permission is { } p && !owner.Granted.Contains(p, StringComparer.Ordinal))
			return $"{owner.Name} may not fill the slot {Name}: it needs the permission {p}, which it does not have";
		return null;
	}
}

public sealed class HostSlot<T> : HostSlot where T : class
{
	private sealed record Filler(SlotOwner Owner, T Provider, long Order)
	{
		public string? Fault { get; set; }
	}

	private readonly object gate = new();
	private readonly List<Filler> fillers = [];
	private readonly List<string> log = [];
	private long order;
	private int revision;
	private string? builtInFault;

	internal HostSlot(string name, SlotTrust trust, string? permission, T? builtIn) : base(name, trust, permission) => BuiltIn = builtIn;

	public T? BuiltIn { get; }

	public override Type Contract => typeof(T);

	public int Revision => Volatile.Read(ref revision);

	public IReadOnlyList<string> Log
	{
		get
		{
			lock (gate)
				return log.ToList();
		}
	}

	public IReadOnlyList<(string Id, string Version, bool Seeded, string? Fault)> Fillers
	{
		get
		{
			lock (gate)
				return Ordered().Select(f => (f.Owner.Id, f.Owner.Version, f.Owner.Seeded, f.Fault)).ToList();
		}
	}

	private IEnumerable<Filler> Ordered() => fillers.OrderBy(f => f.Owner.Seeded ? 1 : 0).ThenByDescending(f => f.Order);

	internal override IDisposable Add(SlotOwner owner, object provider)
	{
		if (provider is not T typed)
			throw new ArgumentException($"the slot {Name} takes a {typeof(T).FullName}, not a {provider.GetType().FullName}", nameof(provider));
		var filler = new Filler(owner, typed, Interlocked.Increment(ref order));
		lock (gate)
		{
			fillers.Add(filler);
			revision++;
			log.Add($"{owner.Name} {owner.Version} fills {Name}");
		}
		return new Release(this, filler);
	}

	private sealed class Release(HostSlot<T> slot, Filler filler) : IDisposable
	{
		private int done;

		public void Dispose()
		{
			if (Interlocked.Exchange(ref done, 1) != 0)
				return;
			lock (slot.gate)
			{
				slot.fillers.Remove(filler);
				slot.revision++;
			}
		}
	}

	internal override bool FilledBy(string ownerId)
	{
		lock (gate)
			return fillers.Any(f => f.Fault is null && string.Equals(f.Owner.Id, ownerId, StringComparison.OrdinalIgnoreCase));
	}

	public T? Current
	{
		get
		{
			lock (gate)
				return Ordered().FirstOrDefault(f => f.Fault is null)?.Provider ?? BuiltIn;
		}
	}

	public TResult Call<TResult>(Func<T, TResult> call, TResult none)
	{
		while (true)
		{
			Filler? next;
			lock (gate)
				next = Ordered().FirstOrDefault(f => f.Fault is null);
			if (next is null)
				break;
			try
			{
				return call(next.Provider);
			}
			catch (Exception ex) when (PluginHost2.ProofPlant != "slot-no-fallback")
			{
				lock (gate)
					FaultLocked(next, ex);
			}
		}
		return BuiltIn is { } b ? call(b) : none;
	}

	private string FaultLocked(Filler filler, Exception ex)
	{
		filler.Fault = $"{ex.GetType().Name}: {PluginStore.Reason(ex.Message)}";
		revision++;
		var after = Ordered().FirstOrDefault(f => f.Fault is null);
		var line = $"{filler.Owner.Name} {filler.Owner.Version} failed in {Name} ({filler.Fault}); {(after is not null ? $"{after.Owner.Name} {after.Owner.Version}{(after.Owner.Seeded ? ", the copy that comes with the app," : "")} is used" : BuiltIn is not null ? "the built-in one is used" : "the slot is empty now")} until the app starts again";
		log.Add(line);
		return line;
	}

	public IReadOnlyList<T> Each()
	{
		lock (gate)
		{
			var all = Ordered().Where(f => f.Fault is null).Select(f => f.Provider).ToList();
			if (BuiltIn is { } own)
				all.Add(own);
			return all;
		}
	}

	public string By(T provider)
	{
		lock (gate)
			return fillers.FirstOrDefault(f => ReferenceEquals(f.Provider, provider)) is { Owner: { } owner } ? $"{owner.Name} {owner.Version}" : "the built-in one";
	}

	public string Fault(T provider, Exception ex)
	{
		lock (gate)
		{
			if (fillers.FirstOrDefault(f => ReferenceEquals(f.Provider, provider)) is { } filler)
				return filler.Fault is null ? FaultLocked(filler, ex) : filler.Fault;
			builtInFault = $"the built-in one failed in {Name} ({ex.GetType().Name}: {PluginStore.Reason(ex.Message)})";
			log.Add(builtInFault);
			return builtInFault;
		}
	}

	public string? BuiltInFault
	{
		get
		{
			lock (gate)
				return builtInFault;
		}
	}

	public void Call(Action<T> call) => Call(p => { call(p); return true; }, false);
}

public static class PluginSlots
{
	private static readonly object gate = new();
	private static readonly Dictionary<string, HostSlot> slots = new(StringComparer.Ordinal);

	public static HostSlot<T> Define<T>(string name, SlotTrust trust, T? builtIn = null, string? permission = null) where T : class
	{
		lock (gate)
		{
			if (slots.TryGetValue(name, out var had))
				return had as HostSlot<T> ?? throw new InvalidOperationException($"the slot {name} already takes a {had.Contract.FullName}");
			var slot = new HostSlot<T>(name, trust, permission, builtIn);
			slots[name] = slot;
			return slot;
		}
	}

	public static HostSlot? Find(string name)
	{
		lock (gate)
			return slots.GetValueOrDefault(name);
	}

	public static IReadOnlyList<string> Names
	{
		get
		{
			lock (gate)
				return slots.Keys.Order(StringComparer.Ordinal).ToList();
		}
	}

	public static bool Fills(string ownerId)
	{
		if (PluginHost2.ProofPlant == "host-drawn-not-live")
			return false;
		List<HostSlot> all;
		lock (gate)
			all = slots.Values.ToList();
		return all.Any(s => s.FilledBy(ownerId));
	}

	public static void ClearForTests()
	{
		lock (gate)
			slots.Clear();
	}

	public static IDisposable Fill(SlotOwner owner, string name, object provider)
	{
		var slot = Find(name) ?? throw new ArgumentException($"there is no slot {name} in {HostInfo.ProductName}; it has {(Names.Count == 0 ? "none" : string.Join(", ", Names))}", nameof(name));
		if (slot.Refusal(owner) is { } why)
			throw new UnauthorizedAccessException(why);
		return slot.Add(owner, provider);
	}
}

internal sealed class OwnerSlots(SlotOwner owner) : Is2l.Host.IHostSlots
{
	public IReadOnlyList<string> Names => PluginSlots.Names;

	public IDisposable Fill<T>(string slot, T provider) where T : class
	{
		ArgumentNullException.ThrowIfNull(provider);
		return PluginSlots.Fill(owner, slot, provider);
	}
}
