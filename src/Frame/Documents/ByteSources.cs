using Isleep2late.Plugins;

namespace Isleep2late.Files.Services.Documents;

public sealed class FileByteSource : IByteSource
{
	public FileByteSource(string path)
	{
		FullPath = System.IO.Path.GetFullPath(path);
		Path = new VirtualPath(FullPath, []);
		Length = new FileInfo(FullPath).Length;
	}

	public string FullPath { get; }

	public string Name => System.IO.Path.GetFileName(FullPath);

	public VirtualPath Path { get; }

	public long Length { get; }

	public Stream OpenRead() => new FileStream(FullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

	public async ValueTask<int> ReadAtAsync(long offset, Memory<byte> buffer, CancellationToken cancellationToken)
	{
		await using var s = OpenRead();
		s.Position = offset;
		var total = 0;
		while (total < buffer.Length)
		{
			var n = await s.ReadAsync(buffer[total..], cancellationToken);
			if (n == 0)
				break;
			total += n;
		}
		return total;
	}
}

public sealed class MemoryByteSource(string name, VirtualPath path, byte[] data) : IByteSource
{
	public MemoryByteSource(string name, byte[] data) : this(name, new VirtualPath(name, []), data)
	{
	}

	public byte[] Data { get; } = data;

	public string Name { get; } = name;

	public VirtualPath Path { get; } = path;

	public long Length => Data.LongLength;

	public Stream OpenRead() => new MemoryStream(Data, writable: false);

	public ValueTask<int> ReadAtAsync(long offset, Memory<byte> buffer, CancellationToken cancellationToken)
	{
		if (offset >= Data.LongLength)
			return ValueTask.FromResult(0);
		var n = (int)Math.Min(buffer.Length, Data.LongLength - offset);
		Data.AsMemory((int)offset, n).CopyTo(buffer);
		return ValueTask.FromResult(n);
	}
}

public static class ByteSourceExtensions
{
	public static async Task<byte[]> ReadAllAsync(this IByteSource source, long cap, CancellationToken ct)
	{
		if (source is MemoryByteSource m)
			return m.Data;
		if (source.Length > cap)
			throw new DocumentRefusedException($"{source.Name} is {source.Length:N0} bytes, over the {cap:N0}-byte cap for this step.");
		await using var s = source.OpenRead();
		using var ms = new MemoryStream();
		await s.CopyToAsync(ms, ct);
		return ms.ToArray();
	}

	public static async Task<byte[]> HeadAsync(this IByteSource source, int count, CancellationToken ct)
	{
		var buf = new byte[(int)Math.Min(count, source.Length)];
		var n = await source.ReadAtAsync(0, buf, ct);
		return n == buf.Length ? buf : buf[..n];
	}
}

public sealed class DocumentRefusedException(string message) : Exception(message);
