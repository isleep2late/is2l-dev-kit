using Isleep2late.Plugins;

namespace Isleep2late.Files.Services.Documents;

public sealed class DocumentService : IDocuments
{
	public const long InMemoryLimit = 64L << 20;

	private readonly List<IDocument> open = [];
	private readonly Dictionary<string, IDocumentView> views = new(StringComparer.Ordinal);
	private readonly Dictionary<string, byte[]> originals = new(StringComparer.Ordinal);

	public DocumentService(string dataFolder)
	{
		Registry = new FileTypeRegistry();
		Containers = new ContainerResolver(Registry);
		Annotations = new AnnotationStore(Path.Combine(dataFolder, "annotations"));
		Saver = new DocumentSaver(this);
	}

	public FileTypeRegistry Registry { get; }

	IFileTypeRegistry IDocuments.Registry => Registry;

	public ContainerResolver Containers { get; }

	public AnnotationStore Annotations { get; }

	public DocumentSaver Saver { get; }

	IDocumentSaver IDocuments.Saver => Saver;

	public static bool ProofNoExporters;

	public List<IExporter> Exporters { get; } = ProofNoExporters ? [] : [.. PatchExporter.BuiltIn];

	public Func<CancellationToken, Task<IByteSource?>>? Picker { get; set; }

	public IReadOnlyList<IDocument> Open => open;

	public IReadOnlyDictionary<string, IDocumentView> Views => views;

	public (IDocument Document, string View)? LastSent { get; private set; }

	public event EventHandler<IDocument>? Opened;

	public bool AddView(IDocumentView view) => views.TryAdd(view.Id, view);

	public IReadOnlyList<IDocumentView> ViewsFor(string formatId) =>
		views.Values.Where(v => v.Consumes.Contains(formatId) || v.Consumes.Contains("*")).ToList();

	public byte[] OriginalBytes(Document d) => originals.TryGetValue(d.Id, out var b) ? b : d.Source is MemoryByteSource m ? m.Data : File.ReadAllBytes(d.Origin.Root);

	public Task<IDocument?> OpenAsync(IByteSource source, CancellationToken cancellationToken) => OpenAsync(source, null, null, cancellationToken);

	public async Task<IDocument?> OpenAsync(IByteSource source, string? mime, Document? parent, CancellationToken cancellationToken)
	{
		var match = await Registry.ResolveAsync(source, mime, cancellationToken);
		var formatId = match?.Format.Id ?? BuiltInFormats.Raw;
		var writable = source is MemoryByteSource || IsWritable(source);
		var gate = DocumentOpenPolicy.Gate(formatId, source.Length, writable);
		IByteBuffer buffer;
		if (source.Length <= InMemoryLimit || source is MemoryByteSource)
		{
			var data = await source.ReadAllAsync(long.MaxValue, cancellationToken);
			buffer = new PieceBuffer(data);
			var d0 = new Document(source, formatId, buffer, Annotations, gate, parent);
			originals[d0.Id] = data;
			return Track(d0);
		}
		var fs = source.OpenRead();
		var gateLock = new object();
		buffer = new PieceBuffer(source.Length, (o, dst) =>
		{
			lock (gateLock)
			{
				fs.Position = o;
				return fs.ReadAtLeast(dst, dst.Length, false);
			}
		});
		return Track(new Document(source, formatId, buffer, Annotations, gate, parent));
	}

	private static bool IsWritable(IByteSource s)
	{
		if (s is not FileByteSource f)
			return false;
		try
		{
			return !new FileInfo(f.FullPath).IsReadOnly;
		}
		catch (IOException)
		{
			return false;
		}
	}

	private Document Track(Document d)
	{
		open.Add(d);
		Opened?.Invoke(this, d);
		return d;
	}

	public async Task<IDocument?> OpenPathAsync(string path, CancellationToken ct)
	{
		var vp = VirtualPath.Parse(path);
		if (vp.Members.Count == 0)
			return await OpenAsync(new FileByteSource(vp.Root), ct);
		var parentPath = new VirtualPath(vp.Root, vp.Members.Take(vp.Members.Count - 1).ToList());
		var parent = (Document?)await OpenPathAsync(parentPath.ToString(), ct);
		return await OpenChildAsync(parent!, vp.Members[^1], ct);
	}

	public async Task<Document?> OpenChildAsync(Document parent, string member, CancellationToken ct)
	{
		if (parent.Origin.Members.Count >= VirtualPath.MaxDepth && !ContainerLimits.ProofNoDepthCap)
			throw new DocumentRefusedException($"Containers nest at most {VirtualPath.MaxDepth} deep.");
		var src = new MemoryByteSource(parent.DisplayName, parent.Origin, parent.ToArray());
		var c = await Containers.ContainerForAsync(src, ct) ?? throw new DocumentRefusedException($"{parent.DisplayName} is not a container this build can open.");
		var child = await c.OpenAsync(src, member, ct);
		return child is null ? null : (Document?)await OpenAsync(child, null, parent, ct);
	}

	public async Task<IDocument?> PickAsync(CancellationToken cancellationToken)
	{
		if (Picker is null)
			return null;
		var s = await Picker(cancellationToken);
		return s is null ? null : await OpenAsync(s, cancellationToken);
	}

	public void SendTo(IDocument document, string viewId)
	{
		if (!views.TryGetValue(viewId, out var v))
			throw new DocumentRefusedException($"No view named {viewId} is installed.");
		if (!v.Consumes.Contains(document.FormatId) && !v.Consumes.Contains("*"))
			throw new DocumentRefusedException($"{viewId} does not open {document.FormatId} documents.");
		v.Create(document);
		LastSent = (document, viewId);
	}

	public bool Close(IDocument d) => open.Remove(d) | originals.Remove(d.Id);
}
