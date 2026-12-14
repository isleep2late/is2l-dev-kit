using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Isleep2late.Plugins;

public sealed record VirtualPath(string Root, IReadOnlyList<string> Members)
{
	public const char Separator = '!';

	public const int MaxDepth = 4;

	public const int MaxEntries = 50000;

	public override string ToString() => Members.Count == 0 ? Root : Root + "!/" + string.Join("!/", Members);

	public static VirtualPath Parse(string text)
	{
		var parts = text.Split("!/");
		return new VirtualPath(parts[0], parts[1..]);
	}

	public VirtualPath Child(string member) => new(Root, [.. Members, member]);
}

public interface IByteSource
{
	string Name { get; }

	VirtualPath Path { get; }

	long Length { get; }

	Stream OpenRead();

	ValueTask<int> ReadAtAsync(long offset, Memory<byte> buffer, CancellationToken cancellationToken);
}

public sealed record MagicRule(long Offset, string Hex);

public sealed record FormatSpec(string Id, string Name, IReadOnlyList<string> Extensions, IReadOnlyList<string> Mime, IReadOnlyList<MagicRule> Magic, bool Container, int Priority);

public sealed record OpenerSpec(string Format, string Role, string Entry);

public sealed record FormatMatch(FormatSpec Format, string Reason, IReadOnlyList<OpenerSpec> Openers);

public interface IFileTypeRegistry
{
	IReadOnlyList<FormatSpec> Formats { get; }

	Task<FormatMatch?> ResolveAsync(IByteSource source, CancellationToken cancellationToken);
}

public interface IByteBuffer
{
	long Length { get; }

	bool FixedSize { get; }

	int Read(long offset, Span<byte> destination);

	void Write(long offset, ReadOnlySpan<byte> data);

	void Insert(long offset, ReadOnlySpan<byte> data);

	void Delete(long offset, long length);
}

public enum AnnotationKind { Symbol, Section, CodeRegion, Xref, Comment, Bookmark, Type, Function, Structure }

public sealed record Annotation(AnnotationKind Kind, long Start, long Length, string Text, string Source)
{
	public long? Target { get; init; }

	public IReadOnlyDictionary<string, JsonElement> Extensions { get; init; } = new Dictionary<string, JsonElement>();
}

public interface IAnnotations
{
	IReadOnlyList<Annotation> Query(AnnotationKind? kind, long start, long length);

	void Add(IEnumerable<Annotation> items);

	int Remove(string source, AnnotationKind? kind);

	Task ExportNextToFileAsync(CancellationToken cancellationToken);
}

public interface IUndoStack
{
	IDisposable Begin(string name);

	bool CanUndo { get; }

	bool CanRedo { get; }

	string? UndoName { get; }

	void Undo();

	void Redo();
}

public sealed record ByteRange(long Start, long Length);

public interface IDocument
{
	string Id { get; }

	string DisplayName { get; }

	VirtualPath Origin { get; }

	string FormatId { get; }

	bool ReadOnly { get; }

	string Sha256 { get; }

	IByteBuffer Bytes { get; }

	IUndoStack Undo { get; }

	IAnnotations Annotations { get; }

	IDocument? Parent { get; }

	ByteRange Selection { get; set; }

	event EventHandler<ByteRange>? Changed;

	event EventHandler<AnnotationKind>? AnnotationsChanged;
}

public interface IDocuments
{
	IFileTypeRegistry Registry { get; }

	IReadOnlyList<IDocument> Open { get; }

	Task<IDocument?> OpenAsync(IByteSource source, CancellationToken cancellationToken);

	Task<IDocument?> PickAsync(CancellationToken cancellationToken);

	void SendTo(IDocument document, string viewId);

	IDocumentSaver Saver { get; }

	event EventHandler<IDocument>? Opened;
}

public sealed record DiffRange(long Offset, ReadOnlyMemory<byte> Original, ReadOnlyMemory<byte> New);

public sealed record Diff(string OriginalSha256, string NewSha256, long OriginalLength, long NewLength, IReadOnlyList<DiffRange> Ranges);

public enum SaveOutcome { Saved, Cancelled, Refused, Failed }

public interface IDocumentSaver
{
	Task<SaveOutcome> SaveAsync(IDocument document, CancellationToken cancellationToken);

	Task<SaveOutcome> SaveAsAsync(IDocument document, CancellationToken cancellationToken);

	Task<SaveOutcome> RepackAsync(IDocument child, CancellationToken cancellationToken);

	Diff ComputeDiff(IDocument document);

	Task<SaveOutcome> ExportPatchAsync(IDocument document, string exporterId, CancellationToken cancellationToken);
}

public interface IDocumentView
{
	string Id { get; }

	IReadOnlyList<string> Consumes { get; }

	object Create(IDocument document);
}

public sealed record AnalyzerBudget(TimeSpan Time, long MaxMemoryBytes);

public interface IAnalyzer
{
	string Format { get; }

	IReadOnlyList<string> Produces { get; }

	Task<IReadOnlyList<Annotation>> AnalyzeAsync(IDocument document, AnalyzerBudget budget, IProgress<double>? progress, CancellationToken cancellationToken);
}

public sealed record ContainerEntry(string Path, long Length, bool Directory);

public interface IContainer
{
	string Format { get; }

	bool CanRepack { get; }

	Task<IReadOnlyList<ContainerEntry>> ListAsync(IByteSource source, CancellationToken cancellationToken);

	Task<IByteSource?> OpenAsync(IByteSource source, string entry, CancellationToken cancellationToken);

	Task<bool> RepackAsync(IByteSource source, IReadOnlyDictionary<string, IByteSource> replaced, Stream destination, CancellationToken cancellationToken);
}

public interface IExporter
{
	string Id { get; }

	string Accepts { get; }

	Task ExportAsync(Diff diff, IDocument document, Stream destination, CancellationToken cancellationToken);
}

public interface IExternalTool
{
	string Id { get; }

	string Name { get; }

	Task<IReadOnlyList<Annotation>> RunAsync(IDocument document, IProcessLauncher launcher, CancellationToken cancellationToken);
}

public interface IDisassemblerHost
{
	IRe Re { get; }
}
