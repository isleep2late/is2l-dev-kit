using System.Security.Cryptography;
using Isleep2late.Plugins;

namespace Isleep2late.Files.Services.Documents;

public sealed record EditOp(long Offset, byte[] Removed, byte[] Inserted);

public sealed class UndoStack : IUndoStack
{
	public static bool ProofDropRedo;

	private readonly Action<EditOp, bool> apply;
	private readonly List<(string Name, List<EditOp> Ops)> undo = [];
	private readonly List<(string Name, List<EditOp> Ops)> redo = [];
	private (string Name, List<EditOp> Ops)? open;
	private int depth;

	public UndoStack(Action<EditOp, bool> apply) => this.apply = apply;

	public bool CanUndo => undo.Count > 0;

	public bool CanRedo => redo.Count > 0;

	public string? UndoName => undo.Count > 0 ? undo[^1].Name : null;

	public int Count => undo.Count;

	public IDisposable Begin(string name)
	{
		if (depth++ == 0)
			open = (name, []);
		return new Closer(this);
	}

	private sealed class Closer(UndoStack s) : IDisposable
	{
		private bool done;

		public void Dispose()
		{
			if (done)
				return;
			done = true;
			if (--s.depth == 0 && s.open is { } t)
			{
				s.open = null;
				if (t.Ops.Count > 0)
					s.Push(t);
			}
		}
	}

	private void Push((string, List<EditOp>) t)
	{
		undo.Add(t);
		redo.Clear();
	}

	public void Record(EditOp op, string name)
	{
		if (open is { } t)
			t.Ops.Add(op);
		else
			Push((name, [op]));
	}

	public void Undo()
	{
		if (undo.Count == 0)
			return;
		var t = undo[^1];
		undo.RemoveAt(undo.Count - 1);
		for (var i = t.Ops.Count - 1; i >= 0; i--)
			apply(t.Ops[i], true);
		if (!ProofDropRedo)
			redo.Add(t);
	}

	public void Redo()
	{
		if (redo.Count == 0)
			return;
		var t = redo[^1];
		redo.RemoveAt(redo.Count - 1);
		foreach (var op in t.Ops)
			apply(op, false);
		undo.Add(t);
	}
}

public sealed class Document : IDocument
{
	private readonly IByteBuffer inner;
	private readonly TrackedBuffer tracked;
	private readonly UndoStack undo;
	private ByteRange selection = new(0, 0);
	private string? sha;
	private int savedRevision;

	public Document(IByteSource source, string formatId, IByteBuffer buffer, AnnotationStore annotations, OpenGate gate, Document? parent = null)
	{
		Source = source;
		Origin = source.Path;
		DisplayName = source.Name;
		FormatId = formatId;
		inner = buffer;
		Gate = gate;
		Parent = parent;
		Id = Guid.NewGuid().ToString("N");
		undo = new UndoStack(Apply);
		tracked = new TrackedBuffer(this);
		OriginalSha256 = Sha256;
		Store = annotations;
		Annotations = annotations.For(this);
	}

	public IByteSource Source { get; }

	public string Id { get; }

	public string DisplayName { get; }

	public VirtualPath Origin { get; }

	public string FormatId { get; }

	public OpenGate Gate { get; }

	public bool ReadOnly => Gate.ReadOnly;

	public string OriginalSha256 { get; }

	public string Sha256
	{
		get
		{
			if (sha is null)
			{
				var all = new byte[inner.Length];
				inner.Read(0, all);
				sha = Convert.ToHexString(SHA256.HashData(all)).ToLowerInvariant();
			}
			return sha;
		}
	}

	public IByteBuffer Bytes => tracked;

	public IByteBuffer Raw => inner;

	public IUndoStack Undo => undo;

	public AnnotationStore Store { get; }

	public IAnnotations Annotations { get; }

	public IDocument? Parent { get; }

	public Document? ParentDocument => Parent as Document;

	public int Revision { get; private set; }

	public bool Dirty => Revision != savedRevision;

	public ByteRange Selection
	{
		get => selection;
		set => selection = value;
	}

	public event EventHandler<ByteRange>? Changed;

	public event EventHandler<AnnotationKind>? AnnotationsChanged;

	internal void RaiseAnnotations(AnnotationKind k) => AnnotationsChanged?.Invoke(this, k);

	public void MarkSaved() => savedRevision = Revision;

	public byte[] ToArray()
	{
		var a = new byte[inner.Length];
		inner.Read(0, a);
		return a;
	}

	private void Apply(EditOp op, bool reverse)
	{
		var remove = reverse ? op.Inserted : op.Removed;
		var insert = reverse ? op.Removed : op.Inserted;
		Splice(op.Offset, remove.Length, insert);
	}

	private void Splice(long offset, long remove, ReadOnlySpan<byte> insert)
	{
		if (remove == insert.Length)
			inner.Write(offset, insert);
		else
		{
			if (remove > 0)
				inner.Delete(offset, remove);
			if (insert.Length > 0)
				inner.Insert(offset, insert);
		}
		sha = null;
		Revision++;
		Changed?.Invoke(this, new ByteRange(offset, Math.Max(remove, insert.Length)));
	}

	internal void Edit(long offset, long remove, ReadOnlySpan<byte> insert, string name)
	{
		if (ReadOnly)
			throw new DocumentRefusedException(Gate.Why ?? "this document is read-only.");
		var removed = new byte[remove];
		inner.Read(offset, removed);
		var op = new EditOp(offset, removed, insert.ToArray());
		Splice(offset, remove, insert);
		undo.Record(op, name);
	}

	public void ReplaceAll(byte[] data, string name) => Edit(0, inner.Length, data, name);

	private sealed class TrackedBuffer(Document d) : IByteBuffer
	{
		public long Length => d.inner.Length;

		public bool FixedSize => d.inner.FixedSize;

		public int Read(long offset, Span<byte> destination) => d.inner.Read(offset, destination);

		public void Write(long offset, ReadOnlySpan<byte> data) => d.Edit(offset, data.Length, data, "Overwrite");

		public void Insert(long offset, ReadOnlySpan<byte> data)
		{
			if (FixedSize)
				throw new InvalidOperationException("fixed size");
			d.Edit(offset, 0, data, "Insert");
		}

		public void Delete(long offset, long length)
		{
			if (FixedSize)
				throw new InvalidOperationException("fixed size");
			d.Edit(offset, length, [], "Delete");
		}
	}
}
