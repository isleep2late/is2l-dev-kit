using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Isleep2late.Files.Services.MemoryTools;

public sealed record MemoryRegion(string Name, ulong Start, ulong Length);

public sealed record MemoryHit(ulong Address, double Value, double Previous);

public sealed class MemoryWatch
{
	public string Name { get; set; } = "";
	public ulong Address { get; init; }
	public MemoryValueType Type { get; init; }
	public double Value { get; set; }
	public bool Frozen { get; set; }
	public double FrozenValue { get; set; }
}

public sealed record PointerPath(ulong Base, long Offset);

public interface ILiveMemory
{
	string System { get; }
	bool Running { get; }
	bool BigEndian { get; }
	IReadOnlyList<MemoryRegion> Regions { get; }
	Task<byte[]?> ReadAsync(ulong address, int length, CancellationToken token);
	Task<bool> WriteAsync(ulong address, byte[] data, CancellationToken token);
}

public sealed class MemorySession : IDisposable
{
	public const int Chunk = 0x4000;
	public const int MaxHits = 2_000_000;
	public const int ShownHits = 500;
	public const string NotRunning = "Open a file in the Hex Editor or connect a core plug-in first: the Memory panel reads one of those.";
	public const string ExternalRefusal = "Attaching to another program's memory is not offered. The Memory panel reads only the file open in the Hex Editor or a core plug-in running inside the Dev Kit; on phones attaching to other apps is not permitted at all.";

	private readonly ILiveMemory memory;
	private List<MemoryHit>? hits;
	private readonly List<MemoryWatch> watches = [];
	private readonly object gate = new();
	private CancellationTokenSource? freezeLoop;

	public MemorySession(ILiveMemory memory) => this.memory = memory;

	public MemoryValueType Type { get; set; } = MemoryValueType.U8;
	public MemoryRegion? Region { get; set; }
	public bool Aligned { get; set; } = true;
	public IReadOnlyList<MemoryHit> Hits => (IReadOnlyList<MemoryHit>?) hits ?? [];
	public int HitCount => hits?.Count ?? 0;
	public bool Searching => hits is not null;
	public string System => memory.System;
	public IReadOnlyList<MemoryRegion> Regions => memory.Regions;

	public IReadOnlyList<MemoryWatch> Watches
	{
		get { lock (gate) return watches.ToArray(); }
	}

	public static string RefuseExternalAttach(bool phone) => phone
		? ExternalRefusal
		: ExternalRefusal + " On the desktop use a native debugger for other programs.";

	public void Reset() => hits = null;

	public async Task<string> ScanAsync(MemorySearchMode mode, string? valueText, CancellationToken token)
	{
		if (!memory.Running)
			return NotRunning;
		var target = double.NaN;
		if (mode == MemorySearchMode.Exact && !MemoryValues.TryParse(valueText, Type, out target))
			return $"Type a {MemoryValues.Label(Type)} value for an exact search.";
		if (mode is MemorySearchMode.Greater or MemorySearchMode.Less && !string.IsNullOrWhiteSpace(valueText) && !MemoryValues.TryParse(valueText, Type, out target))
			return $"That is not a {MemoryValues.Label(Type)} value.";
		if (hits is null)
			return await FirstScanAsync(mode, target, token).ConfigureAwait(false);
		return await NextScanAsync(mode, target, token).ConfigureAwait(false);
	}

	private async Task<string> FirstScanAsync(MemorySearchMode mode, double target, CancellationToken token)
	{
		var region = Region ?? memory.Regions.FirstOrDefault();
		if (region is null)
			return "This core lists no memory regions to search.";
		if (mode is MemorySearchMode.Changed or MemorySearchMode.Unchanged or MemorySearchMode.Increased or MemorySearchMode.Decreased)
			mode = MemorySearchMode.Unknown;
		if (mode is MemorySearchMode.Greater or MemorySearchMode.Less && double.IsNaN(target))
			mode = MemorySearchMode.Unknown;
		var size = MemoryValues.Size(Type);
		var step = Aligned ? size : 1;
		var found = new List<MemoryHit>();
		for (ulong at = 0; at < region.Length; at += Chunk)
		{
			token.ThrowIfCancellationRequested();
			var len = (int) Math.Min((ulong) Chunk + (ulong) size - 1, region.Length - at);
			var bytes = await memory.ReadAsync(region.Start + at, len, token).ConfigureAwait(false);
			if (bytes is null)
				continue;
			for (var i = 0; i + size <= bytes.Length && (ulong) i < Chunk; i += step)
			{
				var v = MemoryValues.Decode(bytes.AsSpan(i, size), Type, memory.BigEndian);
				if (!MemoryValues.Matches(mode, v, double.NaN, target, false))
					continue;
				found.Add(new MemoryHit(region.Start + at + (ulong) i, v, v));
				if (found.Count >= MaxHits)
				{
					hits = found;
					return $"Stopped at {MaxHits:N0} matches; narrow with a next search.";
				}
			}
		}
		hits = found;
		return $"{found.Count:N0} matches in {region.Name}.";
	}

	private async Task<string> NextScanAsync(MemorySearchMode mode, double target, CancellationToken token)
	{
		var size = MemoryValues.Size(Type);
		var kept = new List<MemoryHit>();
		var list = hits!;
		var i = 0;
		while (i < list.Count)
		{
			token.ThrowIfCancellationRequested();
			var start = list[i].Address;
			var j = i;
			while (j + 1 < list.Count && list[j + 1].Address - start + (ulong) size <= Chunk)
				j++;
			var len = (int) (list[j].Address - start) + size;
			var bytes = await memory.ReadAsync(start, len, token).ConfigureAwait(false);
			if (bytes is not null)
				for (var k = i; k <= j; k++)
				{
					var off = (int) (list[k].Address - start);
					var v = MemoryValues.Decode(bytes.AsSpan(off, size), Type, memory.BigEndian);
					if (MemoryValues.Matches(mode, v, list[k].Value, target, true))
						kept.Add(new MemoryHit(list[k].Address, v, list[k].Value));
				}
			i = j + 1;
		}
		hits = kept;
		return $"{kept.Count:N0} matches left.";
	}

	public async Task<double?> ReadValueAsync(ulong address, MemoryValueType type, CancellationToken token)
	{
		var bytes = await memory.ReadAsync(address, MemoryValues.Size(type), token).ConfigureAwait(false);
		return bytes is { } b && b.Length >= MemoryValues.Size(type) ? MemoryValues.Decode(b, type, memory.BigEndian) : null;
	}

	public Task<bool> WriteValueAsync(ulong address, MemoryValueType type, double value, CancellationToken token) =>
		memory.WriteAsync(address, MemoryValues.Encode(value, type, memory.BigEndian), token);

	public Task<byte[]?> ReadBytesAsync(ulong address, int length, CancellationToken token) => memory.ReadAsync(address, length, token);

	public Task<bool> WriteBytesAsync(ulong address, byte[] data, CancellationToken token) => memory.WriteAsync(address, data, token);

	public MemoryWatch AddWatch(ulong address, MemoryValueType type, string? name = null)
	{
		var w = new MemoryWatch { Address = address, Type = type, Name = name ?? $"0x{address:X}" };
		lock (gate)
			watches.Add(w);
		return w;
	}

	public void RemoveWatch(MemoryWatch watch)
	{
		lock (gate)
			watches.Remove(watch);
	}

	public void SetFrozen(MemoryWatch watch, bool frozen, double? value = null)
	{
		watch.FrozenValue = value ?? watch.Value;
		watch.Frozen = frozen;
		if (frozen)
			StartFreezeLoop();
	}

	public async Task RefreshWatchesAsync(CancellationToken token)
	{
		foreach (var w in Watches)
			if (await ReadValueAsync(w.Address, w.Type, token).ConfigureAwait(false) is { } v)
				w.Value = v;
	}

	private void StartFreezeLoop()
	{
		if (freezeLoop is not null)
			return;
		var cts = freezeLoop = new CancellationTokenSource();
		_ = Task.Run(async () =>
		{
			while (!cts.IsCancellationRequested)
			{
				try
				{
					if (memory.Running)
						foreach (var w in Watches.Where(x => x.Frozen))
							await WriteValueAsync(w.Address, w.Type, w.FrozenValue, cts.Token).ConfigureAwait(false);
					await Task.Delay(16, cts.Token).ConfigureAwait(false);
				}
				catch (OperationCanceledException)
				{
					break;
				}
				catch
				{
				}
			}
		});
	}

	public async Task<IReadOnlyList<PointerPath>> PointerScanAsync(ulong target, int maxOffset, int pointerSize, CancellationToken token, int limit = 1000)
	{
		var found = new List<PointerPath>();
		if (!memory.Running || pointerSize is not (4 or 8))
			return found;
		foreach (var region in memory.Regions)
			for (ulong at = 0; at < region.Length && found.Count < limit; at += Chunk)
			{
				token.ThrowIfCancellationRequested();
				var len = (int) Math.Min(Chunk, region.Length - at);
				var bytes = await memory.ReadAsync(region.Start + at, len, token).ConfigureAwait(false);
				if (bytes is null)
					continue;
				for (var i = 0; i + pointerSize <= bytes.Length && found.Count < limit; i += pointerSize)
				{
					var p = pointerSize == 4
						? (ulong) (memory.BigEndian ? global::System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(i)) : BitConverter.ToUInt32(bytes, i))
						: memory.BigEndian ? global::System.Buffers.Binary.BinaryPrimitives.ReadUInt64BigEndian(bytes.AsSpan(i)) : BitConverter.ToUInt64(bytes, i);
					if (p <= target && target - p <= (ulong) maxOffset)
						found.Add(new PointerPath(region.Start + at + (ulong) i, (long) (target - p)));
				}
			}
		return found;
	}

	public async Task<IReadOnlyList<PointerPath>> PointerRescanAsync(IReadOnlyList<PointerPath> paths, ulong newTarget, int pointerSize, CancellationToken token)
	{
		var kept = new List<PointerPath>();
		foreach (var path in paths)
		{
			var b = await memory.ReadAsync(path.Base, pointerSize, token).ConfigureAwait(false);
			if (b is null || b.Length < pointerSize)
				continue;
			var p = pointerSize == 4 ? (ulong) (memory.BigEndian ? global::System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(b) : BitConverter.ToUInt32(b)) : memory.BigEndian ? global::System.Buffers.Binary.BinaryPrimitives.ReadUInt64BigEndian(b) : BitConverter.ToUInt64(b);
			if (p + (ulong) path.Offset == newTarget)
				kept.Add(path);
		}
		return kept;
	}

	public string ExportWatchJson(string? subject)
	{
		var entries = Watches.Select(w => new Dictionary<string, object>
		{
			["name"] = w.Name,
			["address"] = $"0x{w.Address:X}",
			["size"] = MemoryValues.Size(w.Type),
			["type"] = w.Type.ToString().ToLowerInvariant(),
			["value"] = Convert.ToBase64String(MemoryValues.Encode(w.Frozen ? w.FrozenValue : w.Value, w.Type, memory.BigEndian)),
			["display"] = MemoryValues.Format(w.Frozen ? w.FrozenValue : w.Value, w.Type),
			["freeze"] = w.Frozen,
		}).ToList();
		var doc = new Dictionary<string, object?>
		{
			["dataType"] = "memory-watch",
			["format"] = "is2l-memory-watch/1",
			["system"] = memory.System,
			["subject"] = subject,
			["bigEndian"] = memory.BigEndian,
			["entries"] = entries,
		};
		return JsonSerializer.Serialize(doc, new JsonSerializerOptions { WriteIndented = true });
	}

	public string ExportRawCodes()
	{
		var sb = new StringBuilder();
		foreach (var w in Watches)
		{
			var bytes = MemoryValues.Encode(w.Frozen ? w.FrozenValue : w.Value, w.Type, memory.BigEndian);
			sb.Append('[').Append(w.Name).AppendLine("]");
			sb.Append(w.Address.ToString("X8", CultureInfo.InvariantCulture)).Append(' ').AppendLine(Convert.ToHexString(bytes));
		}
		return sb.ToString();
	}

	private sealed record LiveSnapshot(ILiveMemory Memory, string System, ulong Address, byte[] Original);

	private static readonly Dictionary<string, LiveSnapshot> snapshots = new(StringComparer.Ordinal);

	public const string NotASnapshot = "This file is not a live memory snapshot; open an address in the Hex Editor from the Memory panel first.";

	public static event Action<string>? SnapshotCreated;

	public static string SnapshotName(string system, ulong address, int length) =>
		$"{system.Replace('/', '-').Replace(' ', '-')}-{address:X8}-{length:X}.bin";

	public async Task<string?> SnapshotAsync(ulong address, int length, string folder, CancellationToken token)
	{
		var bytes = await memory.ReadAsync(address, length, token).ConfigureAwait(false);
		if (bytes is null || bytes.Length == 0)
			return null;
		global::System.IO.Directory.CreateDirectory(folder);
		var path = global::System.IO.Path.GetFullPath(global::System.IO.Path.Combine(folder, SnapshotName(memory.System, address, bytes.Length)));
		await global::System.IO.File.WriteAllBytesAsync(path, bytes, token).ConfigureAwait(false);
		lock (snapshots)
			snapshots[path] = new LiveSnapshot(memory, memory.System, address, (byte[]) bytes.Clone());
		SnapshotCreated?.Invoke(path);
		return path;
	}

	public static bool IsLiveSnapshot(string path)
	{
		lock (snapshots)
			return snapshots.ContainsKey(global::System.IO.Path.GetFullPath(path));
	}

	public static ulong? SnapshotAddress(string path)
	{
		lock (snapshots)
			return snapshots.TryGetValue(global::System.IO.Path.GetFullPath(path), out var s) ? s.Address : null;
	}

	public static void ForgetSnapshot(string path)
	{
		lock (snapshots)
			snapshots.Remove(global::System.IO.Path.GetFullPath(path));
	}

	public static async Task<(bool Ok, string Message)> CommitSnapshotAsync(string path, byte[]? edited, CancellationToken token)
	{
		var full = global::System.IO.Path.GetFullPath(path);
		LiveSnapshot? snap;
		lock (snapshots)
			snapshots.TryGetValue(full, out snap);
		if (snap is null)
			return (false, NotASnapshot);
		if (!snap.Memory.Running)
			return (false, NotRunning);
		if (!string.Equals(snap.Memory.System, snap.System, StringComparison.Ordinal))
			return (false, $"The snapshot was taken on {snap.System}; the running core is {snap.Memory.System}.");
		byte[] now;
		try
		{
			now = edited ?? await global::System.IO.File.ReadAllBytesAsync(full, token).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is global::System.IO.IOException or UnauthorizedAccessException)
		{
			return (false, $"The snapshot file could not be read: {ex.Message}");
		}
		if (now.Length != snap.Original.Length)
			return (false, $"The snapshot is {snap.Original.Length} bytes; the edit is {now.Length} bytes. Only same-size edits can go back into memory.");
		var written = 0;
		var runs = 0;
		var i = 0;
		while (i < now.Length)
		{
			if (now[i] == snap.Original[i])
			{
				i++;
				continue;
			}
			var start = i;
			while (i < now.Length && now[i] != snap.Original[i])
				i++;
			var run = now[start..i];
			if (!await snap.Memory.WriteAsync(snap.Address + (ulong) start, run, token).ConfigureAwait(false))
				return (false, $"Writing 0x{snap.Address + (ulong) start:X} ({run.Length} bytes) was refused; {written} bytes in {runs} runs were written before it.");
			Array.Copy(run, 0, snap.Original, start, run.Length);
			written += run.Length;
			runs++;
		}
		return (true, written == 0 ? "No bytes changed." : $"Wrote {written} bytes in {runs} runs to 0x{snap.Address:X}.");
	}

	public void Dispose()
	{
		freezeLoop?.Cancel();
		freezeLoop = null;
	}
}
