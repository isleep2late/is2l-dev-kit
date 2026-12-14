using System.Formats.Tar;
using System.IO.Compression;
using System.Text;
using Isleep2late.Plugins;
using IContainer = Isleep2late.Plugins.IContainer;

namespace Isleep2late.Files.Services.Documents;

public static class ContainerLimits
{
	public const long DesktopEntryCap = 4L << 30;

	public const long PhoneEntryCap = 512L << 20;

	public static bool ProofNoDepthCap;

	public static long EntryCap => DocumentOpenPolicy.IsPhone ? PhoneEntryCap : DesktopEntryCap;
}

public sealed class ZipContainer : IContainer
{
	public string Format => "zip";

	public bool CanRepack => true;

	public Task<IReadOnlyList<ContainerEntry>> ListAsync(IByteSource source, CancellationToken cancellationToken)
	{
		using var s = source.OpenRead();
		using var zip = new ZipArchive(s, ZipArchiveMode.Read);
		if (zip.Entries.Count > VirtualPath.MaxEntries)
			throw new DocumentRefusedException($"{source.Name} lists {zip.Entries.Count:N0} entries, over the {VirtualPath.MaxEntries:N0} cap.");
		IReadOnlyList<ContainerEntry> list = zip.Entries.Select(e => new ContainerEntry(e.FullName.Replace('\\', '/'), e.Length, e.FullName.EndsWith('/'))).ToList();
		return Task.FromResult(list);
	}

	public async Task<IByteSource?> OpenAsync(IByteSource source, string entry, CancellationToken cancellationToken)
	{
		await using var s = source.OpenRead();
		using var zip = new ZipArchive(s, ZipArchiveMode.Read);
		var e = zip.Entries.FirstOrDefault(x => x.FullName.Replace('\\', '/') == entry);
		if (e is null)
			return null;
		if (e.Length > ContainerLimits.EntryCap)
			throw new DocumentRefusedException($"{entry} is {e.Length:N0} bytes, over the {ContainerLimits.EntryCap:N0}-byte entry cap.");
		await using var es = e.Open();
		using var ms = new MemoryStream();
		await es.CopyToAsync(ms, cancellationToken);
		return new MemoryByteSource(System.IO.Path.GetFileName(entry), source.Path.Child(entry), ms.ToArray());
	}

	public async Task<bool> RepackAsync(IByteSource source, IReadOnlyDictionary<string, IByteSource> replaced, Stream destination, CancellationToken cancellationToken)
	{
		await using var s = source.OpenRead();
		using var input = new ZipArchive(s, ZipArchiveMode.Read);
		using (var output = new ZipArchive(destination, ZipArchiveMode.Create, leaveOpen: true))
		{
			foreach (var e in input.Entries)
			{
				var name = e.FullName.Replace('\\', '/');
				var o = output.CreateEntry(e.FullName, CompressionLevel.Optimal);
				o.LastWriteTime = e.LastWriteTime;
				await using var os = o.Open();
				if (replaced.TryGetValue(name, out var r))
				{
					await using var rs = r.OpenRead();
					await rs.CopyToAsync(os, cancellationToken);
				}
				else
				{
					await using var es = e.Open();
					await es.CopyToAsync(os, cancellationToken);
				}
			}
		}
		return true;
	}
}

public sealed class TarContainer : IContainer
{
	public string Format => "tar";

	public bool CanRepack => true;

	public async Task<IReadOnlyList<ContainerEntry>> ListAsync(IByteSource source, CancellationToken cancellationToken)
	{
		var list = new List<ContainerEntry>();
		await using var s = source.OpenRead();
		using var r = new TarReader(s);
		while (await r.GetNextEntryAsync(false, cancellationToken) is { } e)
		{
			if (list.Count >= VirtualPath.MaxEntries)
				throw new DocumentRefusedException($"{source.Name} has more than {VirtualPath.MaxEntries:N0} entries.");
			list.Add(new ContainerEntry(Clean(e.Name), e.Length, e.EntryType == TarEntryType.Directory));
		}
		return list;
	}

	private static string Clean(string n) => n.StartsWith("./", StringComparison.Ordinal) ? n[2..] : n;

	public async Task<IByteSource?> OpenAsync(IByteSource source, string entry, CancellationToken cancellationToken)
	{
		await using var s = source.OpenRead();
		using var r = new TarReader(s);
		while (await r.GetNextEntryAsync(false, cancellationToken) is { } e)
		{
			if (Clean(e.Name) != entry || e.DataStream is null)
				continue;
			if (e.Length > ContainerLimits.EntryCap)
				throw new DocumentRefusedException($"{entry} is over the entry cap.");
			using var ms = new MemoryStream();
			await e.DataStream.CopyToAsync(ms, cancellationToken);
			return new MemoryByteSource(System.IO.Path.GetFileName(entry), source.Path.Child(entry), ms.ToArray());
		}
		return null;
	}

	public async Task<bool> RepackAsync(IByteSource source, IReadOnlyDictionary<string, IByteSource> replaced, Stream destination, CancellationToken cancellationToken)
	{
		await using var s = source.OpenRead();
		using var r = new TarReader(s);
		await using var w = new TarWriter(destination, TarEntryFormat.Pax, leaveOpen: true);
		while (await r.GetNextEntryAsync(true, cancellationToken) is { } e)
		{
			if (replaced.TryGetValue(Clean(e.Name), out var rep))
			{
				var n = new PaxTarEntry(TarEntryType.RegularFile, e.Name) { Mode = e.Mode, ModificationTime = e.ModificationTime };
				using var ms = new MemoryStream(await rep.ReadAllAsync(ContainerLimits.EntryCap, cancellationToken));
				n.DataStream = ms;
				await w.WriteEntryAsync(n, cancellationToken);
			}
			else
				await w.WriteEntryAsync(e, cancellationToken);
		}
		return true;
	}
}

public sealed class GzipContainer : IContainer
{
	public string Format => "gzip";

	public bool CanRepack => true;

	public static string Inner(string name)
	{
		var l = name.ToLowerInvariant();
		if (l.EndsWith(".tgz", StringComparison.Ordinal))
			return name[..^4] + ".tar";
		return l.EndsWith(".gz", StringComparison.Ordinal) ? name[..^3] : name + ".out";
	}

	public Task<IReadOnlyList<ContainerEntry>> ListAsync(IByteSource source, CancellationToken cancellationToken) =>
		Task.FromResult<IReadOnlyList<ContainerEntry>>([new ContainerEntry(Inner(source.Name), -1, false)]);

	public async Task<IByteSource?> OpenAsync(IByteSource source, string entry, CancellationToken cancellationToken)
	{
		if (entry != Inner(source.Name))
			return null;
		await using var s = source.OpenRead();
		await using var gz = new GZipStream(s, CompressionMode.Decompress);
		using var ms = new MemoryStream();
		var buf = new byte[81920];
		int n;
		while ((n = await gz.ReadAsync(buf, cancellationToken)) > 0)
		{
			ms.Write(buf, 0, n);
			if (ms.Length > ContainerLimits.EntryCap)
				throw new DocumentRefusedException($"{source.Name} expands past the {ContainerLimits.EntryCap:N0}-byte entry cap.");
		}
		return new MemoryByteSource(entry, source.Path.Child(entry), ms.ToArray());
	}

	public async Task<bool> RepackAsync(IByteSource source, IReadOnlyDictionary<string, IByteSource> replaced, Stream destination, CancellationToken cancellationToken)
	{
		if (!replaced.TryGetValue(Inner(source.Name), out var r))
			return false;
		await using var gz = new GZipStream(destination, CompressionLevel.Optimal, leaveOpen: true);
		await using var rs = r.OpenRead();
		await rs.CopyToAsync(gz, cancellationToken);
		return true;
	}
}

public sealed class ArContainer : IContainer
{
	public string Format => "ar";

	public bool CanRepack => false;

	private static IEnumerable<(string Name, long Offset, long Length)> Walk(byte[] all)
	{
		if (all.Length < 8 || Encoding.ASCII.GetString(all, 0, 8) != "!<arch>\n")
			throw new InvalidDataException("not an ar archive");
		long pos = 8;
		var count = 0;
		while (pos + 60 <= all.Length)
		{
			var name = Encoding.ASCII.GetString(all, (int)pos, 16).Trim();
			if (!long.TryParse(Encoding.ASCII.GetString(all, (int)pos + 48, 10).Trim(), out var size) || size < 0 || pos + 60 + size > all.Length)
				throw new InvalidDataException("bad ar member header");
			if (++count > VirtualPath.MaxEntries)
				throw new DocumentRefusedException("ar archive is over the entry cap.");
			yield return (name.TrimEnd('/'), pos + 60, size);
			pos += 60 + size + (size & 1);
		}
	}

	public async Task<IReadOnlyList<ContainerEntry>> ListAsync(IByteSource source, CancellationToken cancellationToken)
	{
		var all = await source.ReadAllAsync(ContainerLimits.EntryCap, cancellationToken);
		return Walk(all).Select(m => new ContainerEntry(m.Name, m.Length, false)).ToList();
	}

	public async Task<IByteSource?> OpenAsync(IByteSource source, string entry, CancellationToken cancellationToken)
	{
		var all = await source.ReadAllAsync(ContainerLimits.EntryCap, cancellationToken);
		foreach (var m in Walk(all))
			if (m.Name == entry)
				return new MemoryByteSource(entry, source.Path.Child(entry), all.AsSpan((int)m.Offset, (int)m.Length).ToArray());
		return null;
	}

	public Task<bool> RepackAsync(IByteSource source, IReadOnlyDictionary<string, IByteSource> replaced, Stream destination, CancellationToken cancellationToken) => Task.FromResult(false);
}

public sealed class ContainerResolver(FileTypeRegistry registry)
{
	private readonly Dictionary<string, IContainer> containers = new(StringComparer.Ordinal)
	{
		["zip"] = new ZipContainer(),
		["apk"] = new ZipContainer(),
		["ipa"] = new ZipContainer(),
		["tar"] = new TarContainer(),
		["gzip"] = new GzipContainer(),
		["ar"] = new ArContainer(),
		["deb"] = new ArContainer(),
	};

	public bool Add(string formatId, IContainer container) => containers.TryAdd(formatId, container);

	public async Task<IContainer?> ContainerForAsync(IByteSource source, CancellationToken ct)
	{
		var m = await registry.ResolveAsync(source, ct);
		if (m is not null && containers.TryGetValue(m.Format.Id, out var c))
			return c;
		if (source.Name.EndsWith(".tar", StringComparison.OrdinalIgnoreCase))
			return containers["tar"];
		return null;
	}

	public async Task<IByteSource> OpenAsync(VirtualPath path, Func<string, IByteSource> root, CancellationToken ct)
	{
		if (path.Members.Count > VirtualPath.MaxDepth && !ContainerLimits.ProofNoDepthCap)
			throw new DocumentRefusedException($"{path} nests {path.Members.Count} containers deep; the cap is {VirtualPath.MaxDepth}.");
		var current = root(path.Root);
		foreach (var member in path.Members)
		{
			var c = await ContainerForAsync(current, ct) ?? throw new DocumentRefusedException($"{current.Name} is not a container this build can open.");
			current = await c.OpenAsync(current, member, ct) ?? throw new FileNotFoundException($"{member} is not inside {current.Name}.");
		}
		return current;
	}
}
