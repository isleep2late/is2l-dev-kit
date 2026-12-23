using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;

namespace Isleep2late.Files.Services.Plugins;

public interface IPanelPictures
{
	byte[]? Find(string key);

	event Action<string>? Arrived;
}

public static class PanelPictures
{
	private static readonly byte[] PngMark = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

	private static readonly uint[] Sums = Table();

	private static uint[] Table()
	{
		var table = new uint[256];
		for (uint n = 0; n < 256; n++)
		{
			var c = n;
			for (var k = 0; k < 8; k++)
				c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
			table[n] = c;
		}
		return table;
	}

	private static uint Sum(ReadOnlySpan<byte> kind, ReadOnlySpan<byte> data)
	{
		var c = 0xFFFFFFFF;
		foreach (var b in kind)
			c = Sums[(c ^ b) & 0xFF] ^ (c >> 8);
		foreach (var b in data)
			c = Sums[(c ^ b) & 0xFF] ^ (c >> 8);
		return c ^ 0xFFFFFFFF;
	}

	private static void Chunk(Stream to, string kind, ReadOnlySpan<byte> data)
	{
		Span<byte> four = stackalloc byte[4];
		Span<byte> name = stackalloc byte[4];
		for (var i = 0; i < 4; i++)
			name[i] = (byte) kind[i];
		BinaryPrimitives.WriteUInt32BigEndian(four, (uint) data.Length);
		to.Write(four);
		to.Write(name);
		to.Write(data);
		BinaryPrimitives.WriteUInt32BigEndian(four, Sum(name, data));
		to.Write(four);
	}

	public static byte[] Png(int width, int height, ReadOnlySpan<byte> rgba)
	{
		if (width <= 0 || height <= 0 || width > 16384 || height > 16384)
			throw new ArgumentOutOfRangeException(nameof(width), $"a picture of {width} by {height} cannot be made");
		if (rgba.Length != width * height * 4)
			throw new ArgumentException($"a picture of {width} by {height} needs {width * height * 4} bytes, four for each dot, and {rgba.Length} were given", nameof(rgba));
		using var packed = new MemoryStream();
		using (var pack = new ZLibStream(packed, CompressionLevel.Optimal, true))
		{
			for (var y = 0; y < height; y++)
			{
				pack.WriteByte(0);
				pack.Write(rgba.Slice(y * width * 4, width * 4));
			}
		}
		Span<byte> head = stackalloc byte[13];
		BinaryPrimitives.WriteUInt32BigEndian(head, (uint) width);
		BinaryPrimitives.WriteUInt32BigEndian(head[4..], (uint) height);
		head[8] = 8;
		head[9] = 6;
		using var file = new MemoryStream();
		file.Write(PngMark);
		Chunk(file, "IHDR", head);
		Chunk(file, "IDAT", packed.GetBuffer().AsSpan(0, (int) packed.Length));
		Chunk(file, "IEND", []);
		return file.ToArray();
	}

	public static (int Width, int Height)? Size(ReadOnlySpan<byte> file)
	{
		if (PluginHost2.ProofPlant == "panel-picture-unsized")
			return null;
		if (file.Length >= 24 && file[..8].SequenceEqual(PngMark))
			return Whole(BinaryPrimitives.ReadUInt32BigEndian(file[16..]), BinaryPrimitives.ReadUInt32BigEndian(file[20..]));
		if (file.Length >= 10 && file[0] == 'G' && file[1] == 'I' && file[2] == 'F')
			return Whole(BinaryPrimitives.ReadUInt16LittleEndian(file[6..]), BinaryPrimitives.ReadUInt16LittleEndian(file[8..]));
		if (file.Length >= 26 && file[0] == 'B' && file[1] == 'M')
			return Whole((uint) Math.Abs(BinaryPrimitives.ReadInt32LittleEndian(file[18..])), (uint) Math.Abs(BinaryPrimitives.ReadInt32LittleEndian(file[22..])));
		if (file.Length >= 30 && file[..4].SequenceEqual("RIFF"u8) && file[8..12].SequenceEqual("WEBP"u8))
		{
			if (file[12..16].SequenceEqual("VP8X"u8))
				return Whole(1 + (uint) (file[24] | file[25] << 8 | file[26] << 16), 1 + (uint) (file[27] | file[28] << 8 | file[29] << 16));
			if (file[12..16].SequenceEqual("VP8L"u8) && file[20] == 0x2F)
			{
				var bits = BinaryPrimitives.ReadUInt32LittleEndian(file[21..]);
				return Whole(1 + (bits & 0x3FFF), 1 + (bits >> 14 & 0x3FFF));
			}
			if (file[12..16].SequenceEqual("VP8 "u8) && file[23] == 0x9D && file[24] == 0x01 && file[25] == 0x2A)
				return Whole((uint) BinaryPrimitives.ReadUInt16LittleEndian(file[26..]) & 0x3FFF, (uint) BinaryPrimitives.ReadUInt16LittleEndian(file[28..]) & 0x3FFF);
			return null;
		}
		if (file.Length < 4 || file[0] != 0xFF || file[1] != 0xD8)
			return null;
		for (var at = 2; at + 9 <= file.Length;)
		{
			if (file[at] != 0xFF)
				return null;
			var mark = file[at + 1];
			if (mark == 0xFF)
			{
				at++;
				continue;
			}
			if (mark is 0xD8 or 0x01 or >= 0xD0 and <= 0xD7)
			{
				at += 2;
				continue;
			}
			if (mark is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
				return Whole(BinaryPrimitives.ReadUInt16BigEndian(file[(at + 7)..]), BinaryPrimitives.ReadUInt16BigEndian(file[(at + 5)..]));
			at += 2 + BinaryPrimitives.ReadUInt16BigEndian(file[(at + 2)..]);
		}
		return null;
	}

	private static (int, int)? Whole(uint width, uint height) => width is > 0 and <= 65535 && height is > 0 and <= 65535 ? ((int) width, (int) height) : null;
}

public sealed class PanelPictureFiles(IReadOnlyList<string> folders, Action<Action>? run = null) : IPanelPictures
{
	public const int Largest = 8 * 1024 * 1024;

	public const int Most = 48;

	private readonly Dictionary<string, byte[]> held = new(StringComparer.Ordinal);
	private readonly Queue<string> order = new();
	private readonly HashSet<string> asked = new(StringComparer.Ordinal);

	public event Action<string>? Arrived;

	public int Reads { get; private set; }

	public static PanelPictureFiles? Of(LoadedPanel panel) => panel.Folders.Count == 0 ? null : new PanelPictureFiles(panel.Folders);

	public static string? PathOf(string folder, string key)
	{
		if (string.IsNullOrWhiteSpace(key) || key.Length > 240 || key.Contains('\\') || key.Contains(':') || key.StartsWith('/') || Array.Exists(key.Split('/'), part => part.Length == 0 || part is "." or ".."))
			return PluginHost2.ProofPlant == "panel-picture-outside" && !string.IsNullOrWhiteSpace(key) ? Path.GetFullPath(Path.Combine(folder, key)) : null;
		var root = Path.GetFullPath(folder);
		var full = Path.GetFullPath(Path.Combine(root, key.Replace('/', Path.DirectorySeparatorChar)));
		return full.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? full : null;
	}

	public byte[]? Find(string key)
	{
		lock (held)
		{
			if (held.TryGetValue(key, out var have))
				return have;
			if (!asked.Add(key))
				return null;
		}
		(run ?? (work => Task.Run(work)))(() => Load(key));
		return null;
	}

	private void Load(string key)
	{
		byte[]? bytes = null;
		try
		{
			foreach (var folder in folders)
			{
				if (PathOf(folder, key) is not { } path || new FileInfo(path) is not { Exists: true, Length: > 0 and <= Largest })
					continue;
				bytes = File.ReadAllBytes(path);
				break;
			}
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
		{
		}
		lock (held)
		{
			Reads++;
			asked.Remove(key);
			if (bytes is null)
				return;
			held[key] = bytes;
			order.Enqueue(key);
			while (order.Count > Most)
				held.Remove(order.Dequeue());
		}
		Arrived?.Invoke(key);
	}
}
