using Isleep2late.Plugins;

namespace Isleep2late.Files.Services.Documents;

public sealed class PieceBuffer : IByteBuffer
{
	private readonly record struct Piece(bool Added, long Start, long Length);

	private readonly Func<long, Span<byte>, int> readOriginal;
	private readonly List<byte> added = [];
	private List<Piece> pieces;

	public PieceBuffer(byte[] original, bool fixedSize = false) : this(original.LongLength, (o, d) => ReadArray(original, o, d), fixedSize)
	{
	}

	public PieceBuffer(long originalLength, Func<long, Span<byte>, int> readOriginal, bool fixedSize = false)
	{
		this.readOriginal = readOriginal;
		FixedSize = fixedSize;
		pieces = originalLength > 0 ? [new Piece(false, 0, originalLength)] : [];
	}

	private static int ReadArray(byte[] a, long o, Span<byte> d)
	{
		var n = (int)Math.Max(0, Math.Min(d.Length, a.LongLength - o));
		a.AsSpan((int)o, n).CopyTo(d);
		return n;
	}

	public long Length => pieces.Sum(p => p.Length);

	public bool FixedSize { get; }

	public int PieceCount => pieces.Count;

	public int Read(long offset, Span<byte> destination)
	{
		var done = 0;
		long at = 0;
		foreach (var p in pieces)
		{
			if (done == destination.Length)
				break;
			var end = at + p.Length;
			if (offset + done < end)
			{
				var inner = offset + done - at;
				var n = (int)Math.Min(destination.Length - done, p.Length - inner);
				var slice = destination.Slice(done, n);
				if (p.Added)
					for (var i = 0; i < n; i++)
						slice[i] = added[(int)(p.Start + inner + i)];
				else
					readOriginal(p.Start + inner, slice);
				done += n;
			}
			at = end;
		}
		return done;
	}

	public byte[] ToArray()
	{
		var a = new byte[Length];
		Read(0, a);
		return a;
	}

	public void Write(long offset, ReadOnlySpan<byte> data)
	{
		if (offset < 0 || offset + data.Length > Length)
			throw new ArgumentOutOfRangeException(nameof(offset));
		Splice(offset, data.Length, data);
	}

	public void Insert(long offset, ReadOnlySpan<byte> data)
	{
		if (FixedSize)
			throw new InvalidOperationException("this buffer has a fixed size; insert is refused.");
		Splice(offset, 0, data);
	}

	public void Delete(long offset, long length)
	{
		if (FixedSize)
			throw new InvalidOperationException("this buffer has a fixed size; delete is refused.");
		Splice(offset, length, []);
	}

	private void Splice(long offset, long remove, ReadOnlySpan<byte> data)
	{
		if (offset < 0 || remove < 0 || offset + remove > Length)
			throw new ArgumentOutOfRangeException(nameof(offset));
		var left = new List<Piece>();
		var right = new List<Piece>();
		long at = 0;
		foreach (var p in pieces)
		{
			var end = at + p.Length;
			if (at < offset)
				left.Add(p with { Length = Math.Min(end, offset) - at });
			if (end > offset + remove)
			{
				var skip = Math.Max(0, offset + remove - at);
				right.Add(p with { Start = p.Start + skip, Length = p.Length - skip });
			}
			at = end;
		}
		if (data.Length > 0)
		{
			left.Add(new Piece(true, added.Count, data.Length));
			added.AddRange(data.ToArray());
		}
		left.AddRange(right);
		pieces = left;
	}
}
