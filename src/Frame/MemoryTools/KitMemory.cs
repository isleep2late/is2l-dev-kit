using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Isleep2late.Plugins;

namespace Isleep2late.Files.Services.MemoryTools;

public sealed class DelegateMemory(
	string system,
	Func<bool> running,
	Func<IReadOnlyList<MemoryRegion>> regions,
	Func<ulong, int, CancellationToken, Task<byte[]?>> read,
	Func<ulong, byte[], CancellationToken, Task<bool>> write,
	bool bigEndian = false) : ILiveMemory
{
	public string System => system;

	public bool Running => running();

	public bool BigEndian => bigEndian;

	public IReadOnlyList<MemoryRegion> Regions => regions();

	public Task<byte[]?> ReadAsync(ulong address, int length, CancellationToken token) =>
		length <= 0 ? Task.FromResult<byte[]?>(null) : read(address, length, token);

	public Task<bool> WriteAsync(ulong address, byte[] data, CancellationToken token) =>
		data.Length == 0 ? Task.FromResult(false) : write(address, data, token);
}

public sealed class CoreAccessMemory(string system, Func<ICoreAccess?> core) : ILiveMemory
{
	private readonly List<MemoryRegion> custom = [];

	public string System => system;

	public bool Running => core() is not null;

	public bool BigEndian { get; set; }

	public IReadOnlyList<MemoryRegion> Regions => custom.ToArray();

	public void AddRegion(string name, ulong start, ulong length) => custom.Add(new MemoryRegion(name, start, length));

	public void ClearRegions() => custom.Clear();

	public async Task<byte[]?> ReadAsync(ulong address, int length, CancellationToken token)
	{
		if (core() is not { } c || length <= 0)
			return null;
		try
		{
			return await c.Memory.ReadAsync(address, length, token).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or ArgumentException)
		{
			return null;
		}
	}

	public async Task<bool> WriteAsync(ulong address, byte[] data, CancellationToken token)
	{
		if (core() is not { } c || data.Length == 0)
			return false;
		try
		{
			return await c.Memory.WriteAsync(address, data, token).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or ArgumentException)
		{
			return false;
		}
	}
}

public static class KitCores
{
	public const string OpenFile = "Open file (Hex Editor)";

	private static readonly Dictionary<string, Func<ICoreAccess?>> cores = new(StringComparer.OrdinalIgnoreCase);
	private static readonly object gate = new();

	public static event Action? Changed;

	public static void Register(string system, Func<ICoreAccess?> factory)
	{
		lock (gate)
			cores[system] = factory;
		Changed?.Invoke();
	}

	public static void Unregister(string system)
	{
		bool removed;
		lock (gate)
			removed = cores.Remove(system);
		if (removed)
			Changed?.Invoke();
	}

	public static IReadOnlyList<string> Systems
	{
		get
		{
			lock (gate)
				return cores.Keys.Order(StringComparer.OrdinalIgnoreCase).ToArray();
		}
	}

	public static ICoreAccess? For(string system)
	{
		Func<ICoreAccess?>? factory;
		lock (gate)
			cores.TryGetValue(system, out factory);
		try
		{
			return factory?.Invoke();
		}
		catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
		{
			return null;
		}
	}
}
