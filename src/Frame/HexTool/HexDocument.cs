using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32.SafeHandles;

namespace Isleep2late.Files.Services.HexTool;

public interface IHexSource
{
	long Length { get; }

	int Read(long offset, Span<byte> buffer);
}

public readonly record struct HexEdit(long Offset, long Length, byte[] Data);

public sealed record HexSaveResult(string Path, string? BackupPath, long Bytes, string? LinkTarget = null);

public sealed record HexSnapshot(string Path, long Length, int Revision, string Sha256);

public sealed class HexFileSource : IHexSource, IDisposable
{
	private readonly SafeFileHandle handle;

	public HexFileSource(string path)
	{
		handle = HexPaths.OpenRead(path);
		Length = RandomAccess.GetLength(handle);
	}

	public long Length { get; }

	public int Read(long offset, Span<byte> buffer) => HexDocument.ReadFully(handle, offset, buffer);

	public void Dispose() => handle.Dispose();
}

public sealed class HexDocument : IHexSource, IDisposable
{
	private readonly record struct Piece(bool Added, long Start, long Length);

	private sealed record Change(long Offset, long NewLength, List<Piece> OldPieces);

	private readonly record struct Stamp(long Length, DateTime Written);

	private readonly object gate = new();
	private readonly string workFolder;
	private readonly HashSet<string> backedUp = new(StringComparer.Ordinal);
	private readonly Stack<Change> undo = new();
	private readonly Stack<Change> redo = new();
	private List<Piece> pieces = [];
	private long[] ends = [];
	private bool indexStale = true;
	private SafeFileHandle work;
	private byte[] added = new byte[4096];
	private int addedLength;
	private long length;
	private bool pristineKept;
	private bool disposed;
	private string? sourceTarget;
	private Stamp? sourceStamp;

	private HexDocument(string workFolder, string workPath, string displayName, string? sourcePath, string? sourceTarget, Stamp? sourceStamp)
	{
		this.workFolder = workFolder;
		this.sourceTarget = sourceTarget;
		this.sourceStamp = sourceStamp;
		WorkPath = workPath;
		DisplayName = displayName;
		SourcePath = sourcePath;
		work = File.OpenHandle(workPath, FileMode.Open, FileAccess.Read, FileShare.Read);
		length = RandomAccess.GetLength(work);
		if (length > 0)
			pieces.Add(new Piece(false, 0, length));
	}

	public string DisplayName { get; private set; }

	public string? SourcePath { get; private set; }

	public string? SourceTarget => sourceTarget;

	public string WorkPath { get; private set; }

	public bool Dirty { get; private set; }

	public int Revision { get; private set; }

	public int PieceCount
	{
		get
		{
			lock (gate)
				return pieces.Count;
		}
	}

	public long Length
	{
		get
		{
			lock (gate)
				return length;
		}
	}

	public bool CanUndo
	{
		get
		{
			lock (gate)
				return undo.Count > 0;
		}
	}

	public bool CanRedo
	{
		get
		{
			lock (gate)
				return redo.Count > 0;
		}
	}

	public static string NewWorkPath(string workFolder)
	{
		Directory.CreateDirectory(workFolder);
		return Path.Combine(workFolder, Guid.NewGuid().ToString("N") + ".work");
	}

	public static HexDocument Open(string path, string workFolder)
	{
		var full = Path.GetFullPath(path);
		var target = HexPaths.Target(full);
		if (!HexPaths.IsPlainFile(target))
			throw new IOException(HexPaths.NotAFile(full) + ".");
		var stamp = StampOf(target);
		var workPath = NewWorkPath(workFolder);
		try
		{
			File.Copy(target, workPath, true);
			File.SetAttributes(workPath, FileAttributes.Normal);
			return new HexDocument(workFolder, workPath, Path.GetFileName(full), full, target, stamp);
		}
		catch
		{
			TryDelete(workPath);
			throw;
		}
	}

	public static HexDocument Open(Stream input, string displayName, string workFolder)
	{
		var workPath = NewWorkPath(workFolder);
		try
		{
			using (var output = new FileStream(workPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
				input.CopyTo(output);
			return new HexDocument(workFolder, workPath, displayName, null, null, null);
		}
		catch
		{
			TryDelete(workPath);
			throw;
		}
	}

	private static Stamp? StampOf(string path)
	{
		var info = new FileInfo(path);
		return info.Exists ? new Stamp(info.Length, info.LastWriteTimeUtc) : null;
	}

	public bool SourceChangedOnDisk
	{
		get
		{
			lock (gate)
				return sourceTarget is { } target && sourceStamp is { } was && StampOf(target) is { } now && now != was;
		}
	}

	internal static int ReadFully(SafeFileHandle handle, long offset, Span<byte> buffer)
	{
		var total = 0;
		while (total < buffer.Length)
		{
			var read = RandomAccess.Read(handle, buffer[total..], offset + total);
			if (read <= 0)
				break;
			total += read;
		}
		return total;
	}

	private void Index()
	{
		if (!indexStale)
			return;
		if (ends.Length != pieces.Count)
			ends = new long[pieces.Count];
		long sum = 0;
		for (var i = 0; i < pieces.Count; i++)
		{
			sum += pieces[i].Length;
			ends[i] = sum;
		}
		indexStale = false;
	}

	private int Locate(long offset)
	{
		Index();
		int lo = 0, hi = pieces.Count;
		while (lo < hi)
		{
			var mid = (lo + hi) >>> 1;
			if (ends[mid] <= offset)
				lo = mid + 1;
			else
				hi = mid;
		}
		return lo;
	}

	private int SplitAt(long offset)
	{
		if (offset >= length)
			return pieces.Count;
		var i = Locate(offset);
		var start = ends[i] - pieces[i].Length;
		if (start == offset)
			return i;
		var piece = pieces[i];
		var head = offset - start;
		pieces[i] = piece with { Length = head };
		pieces.Insert(i + 1, new Piece(piece.Added, piece.Start + head, piece.Length - head));
		indexStale = true;
		return i + 1;
	}

	private List<Piece> Splice(long offset, long remove, List<Piece> insert, long insertLength)
	{
		var first = SplitAt(offset);
		var last = SplitAt(offset + remove);
		var removed = pieces.GetRange(first, last - first);
		pieces.RemoveRange(first, last - first);
		pieces.InsertRange(first, insert);
		length += insertLength - remove;
		indexStale = true;
		return removed;
	}

	private Piece Append(ReadOnlySpan<byte> data)
	{
		var need = (long)addedLength + data.Length;
		if (need > Array.MaxLength)
			throw new InvalidOperationException("Too many bytes were typed or pasted without saving; save the file and go on.");
		if (need > added.Length)
			Array.Resize(ref added, (int)Math.Min(Array.MaxLength, Math.Max(need, added.Length * 2L)));
		data.CopyTo(added.AsSpan(addedLength));
		var piece = new Piece(true, addedLength, data.Length);
		addedLength += data.Length;
		return piece;
	}

	private static long Total(List<Piece> list)
	{
		long sum = 0;
		foreach (var p in list)
			sum += p.Length;
		return sum;
	}

	private void Changed()
	{
		Dirty = true;
		Revision++;
	}

	public void Replace(long offset, long remove, ReadOnlySpan<byte> data)
	{
		lock (gate)
		{
			ObjectDisposedException.ThrowIf(disposed, this);
			if (offset < 0 || remove < 0 || offset > length || offset + remove > length)
				throw new ArgumentOutOfRangeException(nameof(offset));
			if (remove == 0 && data.Length == 0)
				return;
			var insert = new List<Piece>();
			if (data.Length > 0)
				insert.Add(Append(data));
			var removed = Splice(offset, remove, insert, data.Length);
			undo.Push(new Change(offset, data.Length, removed));
			redo.Clear();
			Changed();
		}
	}

	public void Insert(long offset, ReadOnlySpan<byte> data) => Replace(offset, 0, data);

	public void Delete(long offset, long count) => Replace(offset, count, []);

	public void Overwrite(long offset, ReadOnlySpan<byte> data)
	{
		lock (gate)
		{
			if (offset < 0 || offset > length)
				throw new ArgumentOutOfRangeException(nameof(offset));
			Replace(offset, Math.Min(data.Length, length - offset), data);
		}
	}

	public void ReplaceMany(IReadOnlyList<HexEdit> edits)
	{
		lock (gate)
		{
			ObjectDisposedException.ThrowIf(disposed, this);
			if (edits.Count == 0)
				return;
			long at = 0;
			foreach (var e in edits)
			{
				if (e.Offset < at || e.Length < 0 || e.Offset + e.Length > length)
					throw new ArgumentException("The edits must be in order, apart from each other and inside the file.", nameof(edits));
				at = e.Offset + e.Length;
			}
			Index();
			var old = pieces;
			var oldEnds = ends;
			var next = new List<Piece>(old.Count + edits.Count * 2);
			var index = 0;
			long cursor = 0;
			long total = 0;
			void Copy(long to)
			{
				while (cursor < to)
				{
					while (oldEnds[index] <= cursor)
						index++;
					var piece = old[index];
					var start = oldEnds[index] - piece.Length;
					var skip = cursor - start;
					var take = Math.Min(piece.Length - skip, to - cursor);
					next.Add(new Piece(piece.Added, piece.Start + skip, take));
					cursor += take;
					total += take;
				}
			}
			foreach (var e in edits)
			{
				Copy(e.Offset);
				if (e.Data.Length > 0)
				{
					next.Add(Append(e.Data));
					total += e.Data.Length;
				}
				cursor = e.Offset + e.Length;
			}
			Copy(length);
			pieces = next;
			ends = [];
			indexStale = true;
			length = total;
			undo.Push(new Change(0, total, old));
			redo.Clear();
			Changed();
		}
	}

	private bool Revert(Stack<Change> from, Stack<Change> to)
	{
		lock (gate)
		{
			ObjectDisposedException.ThrowIf(disposed, this);
			if (from.Count == 0)
				return false;
			var change = from.Pop();
			var oldLength = Total(change.OldPieces);
			var removed = Splice(change.Offset, change.NewLength, change.OldPieces, oldLength);
			to.Push(new Change(change.Offset, oldLength, removed));
			Changed();
			return true;
		}
	}

	public bool Undo() => Revert(undo, redo);

	public bool Redo() => Revert(redo, undo);

	public int Read(long offset, Span<byte> buffer)
	{
		lock (gate)
		{
			ObjectDisposedException.ThrowIf(disposed, this);
			if (offset < 0 || offset >= length || buffer.Length == 0)
				return 0;
			var want = (int)Math.Min(buffer.Length, length - offset);
			var done = 0;
			var i = Locate(offset);
			while (done < want)
			{
				var piece = pieces[i];
				var start = ends[i] - piece.Length;
				var skip = offset + done - start;
				var take = (int)Math.Min(piece.Length - skip, want - done);
				var target = buffer.Slice(done, take);
				if (piece.Added)
					added.AsSpan((int)(piece.Start + skip), take).CopyTo(target);
				else if (ReadFully(work, piece.Start + skip, target) != take)
					throw new IOException($"The working copy {WorkPath} is shorter than it was when it was opened.");
				done += take;
				i++;
			}
			return done;
		}
	}

	public byte[] ReadBytes(long offset, int count)
	{
		var buffer = new byte[count];
		var read = Read(offset, buffer);
		return read == count ? buffer : buffer[..read];
	}

	public void WriteTo(Stream output)
	{
		lock (gate)
		{
			var buffer = new byte[1 << 20];
			long at = 0;
			while (true)
			{
				var read = Read(at, buffer);
				if (read == 0)
					break;
				output.Write(buffer, 0, read);
				at += read;
			}
		}
	}

	public static (long Length, string Sha256) Measure(Stream input)
	{
		using var sha = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
		var buffer = new byte[1 << 20];
		long total = 0;
		int read;
		while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
		{
			sha.AppendData(buffer, 0, read);
			total += read;
		}
		return (total, Convert.ToHexString(sha.GetHashAndReset()));
	}

	public HexSnapshot Snapshot()
	{
		lock (gate)
		{
			ObjectDisposedException.ThrowIf(disposed, this);
			var flat = Flatten();
			try
			{
				using var input = new FileStream(flat, FileMode.Open, FileAccess.Read, FileShare.Read);
				var (bytes, hash) = Measure(input);
				return new HexSnapshot(flat, bytes, Revision, hash);
			}
			catch
			{
				TryDelete(flat);
				throw;
			}
		}
	}

	public bool AdoptSnapshot(HexSnapshot snapshot)
	{
		lock (gate)
		{
			ObjectDisposedException.ThrowIf(disposed, this);
			if (snapshot.Revision != Revision || snapshot.Length != length)
			{
				TryDelete(snapshot.Path);
				return false;
			}
			Adopt(snapshot.Path);
			return true;
		}
	}

	public static void DropSnapshot(HexSnapshot snapshot) => TryDelete(snapshot.Path);

	public static string FirstFreeBackup(string path)
	{
		var candidate = path + ".bak";
		for (var n = 1; File.Exists(candidate) || Directory.Exists(candidate); n++)
			candidate = path + ".bak." + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
		return candidate;
	}

	public HexSaveResult Save(bool overChanged = false) =>
		SourcePath is { } path ? SaveAs(path, overChanged) : throw new InvalidOperationException("This file has no folder path; use Save as.");

	public HexSaveResult SaveAs(string path, bool overChanged = false)
	{
		lock (gate)
		{
			ObjectDisposedException.ThrowIf(disposed, this);
			var asked = Path.GetFullPath(path);
			var full = HexPaths.Target(asked);
			if (HexPaths.IsReadOnly(full))
				throw new InvalidOperationException(HexPaths.ReadOnly(asked));
			if (string.Equals(full, sourceTarget, StringComparison.Ordinal) && sourceStamp is { } was && StampOf(full) is { } now && now != was)
			{
				if (!overChanged)
					throw new HexSourceChangedException($"{Path.GetFileName(asked)} was changed on disk by something else after it was opened here (it is {now.Length.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} bytes now, {was.Length.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} when it was read). Nothing was written. Press Save again to write over it (what is on disk now is kept as a .bak first), or use Save as.");
				backedUp.Remove(full);
			}
			var flat = Flatten();
			string? backup = null;
			var temp = full + ".tmp-" + Guid.NewGuid().ToString("N");
			try
			{
				if (File.Exists(full) && !backedUp.Contains(full))
				{
					backup = FirstFreeBackup(full);
					File.Copy(full, backup, false);
				}
				File.Copy(flat, temp, true);
				if (!OperatingSystem.IsWindows() && File.Exists(full))
					File.SetUnixFileMode(temp, File.GetUnixFileMode(full));
				File.Move(temp, full, true);
			}
			catch
			{
				TryDelete(temp);
				TryDelete(flat);
				throw;
			}
			backedUp.Add(full);
			Adopt(flat);
			SourcePath = asked;
			sourceTarget = full;
			sourceStamp = StampOf(full);
			DisplayName = Path.GetFileName(asked);
			return new HexSaveResult(asked, backup, length, string.Equals(asked, full, StringComparison.Ordinal) ? null : full);
		}
	}

	public string KeepPristineCopy(string folder)
	{
		lock (gate)
		{
			ObjectDisposedException.ThrowIf(disposed, this);
			Directory.CreateDirectory(folder);
			var name = string.Join("_", DisplayName.Split(Path.GetInvalidFileNameChars()));
			var backup = FirstFreeBackup(Path.Combine(folder, name.Length == 0 ? "file" : name));
			File.Copy(WorkPath, backup, false);
			pristineKept = true;
			return backup;
		}
	}

	public bool PristineKept => pristineKept;

	private string Flatten()
	{
		var flat = NewWorkPath(workFolder);
		try
		{
			using var output = new FileStream(flat, FileMode.CreateNew, FileAccess.Write, FileShare.None);
			WriteTo(output);
		}
		catch
		{
			TryDelete(flat);
			throw;
		}
		return flat;
	}

	private void Adopt(string flat)
	{
		var old = WorkPath;
		var next = File.OpenHandle(flat, FileMode.Open, FileAccess.Read, FileShare.Read);
		work.Dispose();
		work = next;
		WorkPath = flat;
		TryDelete(old);
		pieces = length > 0 ? [new Piece(false, 0, length)] : [];
		ends = [];
		indexStale = true;
		added = new byte[4096];
		addedLength = 0;
		undo.Clear();
		redo.Clear();
		Dirty = false;
		Revision++;
	}

	private static void TryDelete(string path)
	{
		try
		{
			File.Delete(path);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
		}
	}

	public void Dispose()
	{
		lock (gate)
		{
			if (disposed)
				return;
			disposed = true;
			work.Dispose();
			TryDelete(WorkPath);
		}
	}
}
