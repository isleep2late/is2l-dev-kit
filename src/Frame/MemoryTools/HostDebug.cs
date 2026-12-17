using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Isleep2late.Plugins;

namespace Isleep2late.Files.Services.MemoryTools;

public interface ICoreDebugBackend
{
	Task<VerbReply> BreakAsync(ulong address, string kind, CancellationToken token);
	Task<VerbReply> StepAsync(int count, CancellationToken token);
	Task<IReadOnlyDictionary<string, ulong>?> RegsAsync(CancellationToken token);
	Task<VerbReply> WatchAsync(ulong address, int length, string rw, CancellationToken token);
	event EventHandler<DebugHit>? Hit;
	event EventHandler? Stopped;
	event EventHandler? Resumed;
}

public static class CoreDebugBackends
{
	private static readonly Dictionary<string, Func<ICoreDebugBackend?>> registered = new(StringComparer.OrdinalIgnoreCase);

	public static void Register(string system, Func<ICoreDebugBackend?> factory)
	{
		lock (registered)
			registered[system] = factory;
	}

	public static ICoreDebugBackend? For(string system)
	{
		lock (registered)
			return registered.TryGetValue(system, out var f) ? f() : null;
	}
}

public sealed class HostDebugHook : IDebugHook, IDisposable
{
	private sealed record SoftWatch(ulong Address, int Length, byte[] Last);

	private readonly ILiveMemory memory;
	private readonly List<SoftWatch> softWatches = [];
	private ICoreDebugBackend? wired;

	public HostDebugHook(ILiveMemory memory) => this.memory = memory;

	public event EventHandler<DebugHit>? Hit;
	public event EventHandler? Stopped;
	public event EventHandler? Resumed;

	private ICoreDebugBackend? Backend()
	{
		var b = CoreDebugBackends.For(memory.System);
		if (!ReferenceEquals(b, wired))
		{
			if (wired is not null)
			{
				wired.Hit -= OnHit;
				wired.Stopped -= OnStopped;
				wired.Resumed -= OnResumed;
			}
			wired = b;
			if (b is not null)
			{
				b.Hit += OnHit;
				b.Stopped += OnStopped;
				b.Resumed += OnResumed;
			}
		}
		return b;
	}

	private void OnHit(object? s, DebugHit h) => Hit?.Invoke(this, h);
	private void OnStopped(object? s, EventArgs e) => Stopped?.Invoke(this, e);
	private void OnResumed(object? s, EventArgs e) => Resumed?.Invoke(this, e);

	public static VerbReply NoBackend(string system, string what) =>
		new(false, PluginApi.Unsupported, JsonSerializer.SerializeToElement(new Dictionary<string, object?>
		{
			["reason"] = $"not supported by this core: the {system} core in this build exports no {what}",
		}));

	public Task<VerbReply> BreakAsync(ulong address, string kind, CancellationToken cancellationToken) =>
		Backend() is { } b ? b.BreakAsync(address, kind, cancellationToken) : Task.FromResult(NoBackend(memory.System, "breakpoints"));

	public Task<VerbReply> StepAsync(int count, CancellationToken cancellationToken) =>
		Backend() is { } b ? b.StepAsync(count, cancellationToken) : Task.FromResult(NoBackend(memory.System, "single-step"));

	public Task<IReadOnlyDictionary<string, ulong>?> RegsAsync(CancellationToken cancellationToken) =>
		Backend() is { } b ? b.RegsAsync(cancellationToken) : Task.FromResult<IReadOnlyDictionary<string, ulong>?>(null);

	public async Task<VerbReply> WatchAsync(ulong address, int length, string rw, CancellationToken cancellationToken)
	{
		if (Backend() is { } b)
			return await b.WatchAsync(address, length, rw, cancellationToken).ConfigureAwait(false);
		if (rw is "clear" or "-")
		{
			int removed;
			lock (softWatches)
				removed = softWatches.RemoveAll(w => w.Address == address && w.Length == length);
			return removed > 0
				? new VerbReply(true, "ok", JsonSerializer.SerializeToElement(new Dictionary<string, object?> { ["address"] = address, ["len"] = length, ["rw"] = "clear" }))
				: new VerbReply(false, "not-found", null);
		}
		if (rw != "w")
			return NoBackend(memory.System, "read or execute watchpoints; only frame-polled write watches (rw w) work here");
		if (length is <= 0 or > 4096)
			return new VerbReply(false, "bad-args", null);
		var now = await memory.ReadAsync(address, length, cancellationToken).ConfigureAwait(false);
		if (now is null)
			return new VerbReply(false, "unmapped", null);
		lock (softWatches)
			softWatches.Add(new SoftWatch(address, length, now));
		return new VerbReply(true, "ok", JsonSerializer.SerializeToElement(new { mode = "frame-poll" }));
	}

	public void ClearSoftWatches()
	{
		lock (softWatches)
			softWatches.Clear();
	}

	public async Task PollAsync(CancellationToken token)
	{
		SoftWatch[] list;
		lock (softWatches)
			list = softWatches.ToArray();
		foreach (var w in list)
		{
			var now = await memory.ReadAsync(w.Address, w.Length, token).ConfigureAwait(false);
			if (now is null || now.AsSpan().SequenceEqual(w.Last))
				continue;
			var first = Enumerable.Range(0, now.Length).First(i => now[i] != w.Last[i]);
			now.CopyTo(w.Last, 0);
			Hit?.Invoke(this, new DebugHit(DebugHitKind.Watch, w.Address + (ulong) first, 0, new Dictionary<string, ulong>()));
		}
	}

	public Task<VerbReply> RouteAsync(string verb, JsonElement args, CancellationToken token) => RouteAsync(this, verb, args, token);

	public static async Task<VerbReply> RouteAsync(IDebugHook hook, string verb, JsonElement args, CancellationToken token)
	{
		var obj = args.ValueKind == JsonValueKind.Object;
		ulong Addr() => obj && args.TryGetProperty("addr", out var a) ? a.ValueKind == JsonValueKind.String && MemoryValues.TryParseAddress(a.GetString(), out var x) ? x : a.ValueKind == JsonValueKind.Number && a.TryGetUInt64(out var n) ? n : 0 : 0;
		string Str(string k, string d) => obj && args.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? d : d;
		int Int(string k, int d) => obj && args.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : d;
		switch (verb)
		{
			case DebugVerbs.Break:
				return await hook.BreakAsync(Addr(), Str("kind", "exec"), token).ConfigureAwait(false);
			case DebugVerbs.Step:
				return await hook.StepAsync(Int("count", 1), token).ConfigureAwait(false);
			case DebugVerbs.Regs:
				return await hook.RegsAsync(token).ConfigureAwait(false) is { } r
					? new VerbReply(true, "ok", JsonSerializer.SerializeToElement(r))
					: NoBackend(hook is HostDebugHook h ? h.memory.System : "running", "register read");
			case DebugVerbs.Watch:
				return await hook.WatchAsync(Addr(), Int("len", 1), Str("rw", "w"), token).ConfigureAwait(false);
			default:
				return VerbReply.NotSupported;
		}
	}

	public void Dispose()
	{
		if (wired is not null)
		{
			wired.Hit -= OnHit;
			wired.Stopped -= OnStopped;
			wired.Resumed -= OnResumed;
			wired = null;
		}
	}
}

public sealed class HostMemoryHook(ILiveMemory memory) : IMemoryHook
{
	public Task<byte[]?> ReadAsync(ulong address, int length, CancellationToken cancellationToken) => memory.ReadAsync(address, length, cancellationToken);

	public Task<bool> WriteAsync(ulong address, ReadOnlyMemory<byte> data, CancellationToken cancellationToken) => memory.WriteAsync(address, data.ToArray(), cancellationToken);
}
