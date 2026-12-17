using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Isleep2late.Plugins;

namespace Isleep2late.Files.Services.Plugins;

public sealed class ReadOnlyDocuments : IDocuments
{
	public const string Refusal = "permission documents.write not granted";

	private readonly IDocuments inner;
	private readonly ConditionalWeakTable<IDocument, ReadOnlyDocument> wrapped = new();
	private readonly Relays<IDocument> opened = new();

	public ReadOnlyDocuments(IDocuments inner)
	{
		this.inner = inner ?? throw new ArgumentNullException(nameof(inner));
		Saver = new RefusingSaver(this);
	}

	public static ReadOnlyDocuments Reuse(ReadOnlyDocuments? held, IDocuments inner) =>
		held is not null && ReferenceEquals(held.inner, inner) ? held : new ReadOnlyDocuments(inner);

	public IDocuments Inner => inner;

	public int RelayCount => opened.Count;

	internal IDocument? Wrap(IDocument? document) =>
		document switch
		{
			null => null,
			ReadOnlyDocument already => already,
			_ => wrapped.GetValue(document, d => new ReadOnlyDocument(this, d)),
		};

	internal static IDocument Unwrap(IDocument document) => document is ReadOnlyDocument r ? r.Inner : document;

	public IFileTypeRegistry Registry => inner.Registry;

	public IReadOnlyList<IDocument> Open => inner.Open.Select(d => Wrap(d)!).ToList();

	public async Task<IDocument?> OpenAsync(IByteSource source, CancellationToken cancellationToken) =>
		Wrap(await inner.OpenAsync(source, cancellationToken).ConfigureAwait(false));

	public async Task<IDocument?> PickAsync(CancellationToken cancellationToken) =>
		Wrap(await inner.PickAsync(cancellationToken).ConfigureAwait(false));

	public void SendTo(IDocument document, string viewId) => inner.SendTo(Unwrap(document), viewId);

	public IDocumentSaver Saver { get; }

	public event EventHandler<IDocument>? Opened
	{
		add
		{
			if (value is not null)
				inner.Opened += opened.Add(value, (_, d) => value(this, Wrap(d)!));
		}
		remove
		{
			if (value is not null && opened.Take(value) is { } relay)
				inner.Opened -= relay;
		}
	}

	internal sealed class Relays<T>
	{
		private readonly Dictionary<EventHandler<T>, List<EventHandler<T>>> map = new();

		public int Count
		{
			get
			{
				lock (map)
					return map.Values.Sum(l => l.Count);
			}
		}

		public EventHandler<T> Add(EventHandler<T> handler, EventHandler<T> relay)
		{
			lock (map)
			{
				if (!map.TryGetValue(handler, out var list))
					map[handler] = list = [];
				list.Add(relay);
			}
			return relay;
		}

		public EventHandler<T>? Take(EventHandler<T> handler)
		{
			lock (map)
			{
				if (!map.TryGetValue(handler, out var list) || list.Count == 0)
					return null;
				var last = list[^1];
				list.RemoveAt(list.Count - 1);
				if (list.Count == 0)
					map.Remove(handler);
				return last;
			}
		}
	}

	private sealed class RefusingSaver(ReadOnlyDocuments owner) : IDocumentSaver
	{
		public Task<SaveOutcome> SaveAsync(IDocument document, CancellationToken cancellationToken) => Task.FromResult(SaveOutcome.Refused);

		public Task<SaveOutcome> SaveAsAsync(IDocument document, CancellationToken cancellationToken) => Task.FromResult(SaveOutcome.Refused);

		public Task<SaveOutcome> RepackAsync(IDocument child, CancellationToken cancellationToken) => Task.FromResult(SaveOutcome.Refused);

		public Diff ComputeDiff(IDocument document) => owner.inner.Saver.ComputeDiff(Unwrap(document));

		public Task<SaveOutcome> ExportPatchAsync(IDocument document, string exporterId, CancellationToken cancellationToken) => Task.FromResult(SaveOutcome.Refused);
	}

	private sealed class ReadOnlyDocument : IDocument
	{
		private readonly ReadOnlyDocuments owner;
		private readonly Relays<ByteRange> changed = new();
		private readonly Relays<AnnotationKind> annotationsChanged = new();

		public ReadOnlyDocument(ReadOnlyDocuments owner, IDocument inner)
		{
			this.owner = owner;
			Inner = inner;
		}

		public IDocument Inner { get; }

		public string Id => Inner.Id;

		public string DisplayName => Inner.DisplayName;

		public VirtualPath Origin => Inner.Origin;

		public string FormatId => Inner.FormatId;

		public bool ReadOnly => true;

		public string Sha256 => Inner.Sha256;

		public IByteBuffer Bytes => new ReadOnlyBuffer(Inner.Bytes);

		public IUndoStack Undo => new RefusingUndo(Inner.Undo);

		public IAnnotations Annotations => new NoExportAnnotations(Inner.Annotations);

		public IDocument? Parent => owner.Wrap(Inner.Parent);

		public ByteRange Selection
		{
			get => Inner.Selection;
			set => Inner.Selection = value;
		}

		public event EventHandler<ByteRange>? Changed
		{
			add
			{
				if (value is not null)
					Inner.Changed += changed.Add(value, (_, r) => value(this, r));
			}
			remove
			{
				if (value is not null && changed.Take(value) is { } relay)
					Inner.Changed -= relay;
			}
		}

		public event EventHandler<AnnotationKind>? AnnotationsChanged
		{
			add
			{
				if (value is not null)
					Inner.AnnotationsChanged += annotationsChanged.Add(value, (_, k) => value(this, k));
			}
			remove
			{
				if (value is not null && annotationsChanged.Take(value) is { } relay)
					Inner.AnnotationsChanged -= relay;
			}
		}
	}

	private sealed class ReadOnlyBuffer(IByteBuffer inner) : IByteBuffer
	{
		public long Length => inner.Length;

		public bool FixedSize => true;

		public int Read(long offset, Span<byte> destination) => inner.Read(offset, destination);

		public void Write(long offset, ReadOnlySpan<byte> data) => throw new UnauthorizedAccessException(Refusal);

		public void Insert(long offset, ReadOnlySpan<byte> data) => throw new UnauthorizedAccessException(Refusal);

		public void Delete(long offset, long length) => throw new UnauthorizedAccessException(Refusal);
	}

	private sealed class RefusingUndo(IUndoStack inner) : IUndoStack
	{
		public IDisposable Begin(string name) => throw new UnauthorizedAccessException(Refusal);

		public bool CanUndo => inner.CanUndo;

		public bool CanRedo => inner.CanRedo;

		public string? UndoName => inner.UndoName;

		public void Undo() => throw new UnauthorizedAccessException(Refusal);

		public void Redo() => throw new UnauthorizedAccessException(Refusal);
	}

	private sealed class NoExportAnnotations(IAnnotations inner) : IAnnotations
	{
		public IReadOnlyList<Annotation> Query(AnnotationKind? kind, long start, long length) => inner.Query(kind, start, length);

		public void Add(IEnumerable<Annotation> items) => inner.Add(items);

		public int Remove(string source, AnnotationKind? kind) => inner.Remove(source, kind);

		public Task ExportNextToFileAsync(CancellationToken cancellationToken) => Task.FromException(new UnauthorizedAccessException(Refusal));
	}
}
