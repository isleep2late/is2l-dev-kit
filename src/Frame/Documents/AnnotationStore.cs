using System.Text.Json;
using Isleep2late.Plugins;

namespace Isleep2late.Files.Services.Documents;

public sealed class AnnotationStore(string folder)
{
	public const string ExportSuffix = ".is2l-notes.json";

	public static bool ProofKeyByName;

	private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

	public string Folder { get; } = folder;

	public string PathFor(string key) => System.IO.Path.Combine(Folder, key + ".json");

	public static string KeyFor(Document d) => ProofKeyByName ? d.DisplayName : d.OriginalSha256;

	public IAnnotations For(Document d) => new DocAnnotations(this, d);

	public List<Annotation> Load(string key)
	{
		var p = PathFor(key);
		if (!File.Exists(p))
			return [];
		try
		{
			return JsonSerializer.Deserialize<List<Annotation>>(File.ReadAllText(p), Json) ?? [];
		}
		catch (JsonException)
		{
			return [];
		}
	}

	public void SaveList(string key, List<Annotation> items)
	{
		Directory.CreateDirectory(Folder);
		var p = PathFor(key);
		var tmp = p + ".tmp";
		File.WriteAllText(tmp, JsonSerializer.Serialize(items, Json));
		File.Move(tmp, p, true);
	}

	public static string? ExportPath(Document d)
	{
		var root = d.Origin.Root;
		if (!File.Exists(root))
			return null;
		var tail = d.Origin.Members.Count == 0 ? "" : "." + string.Join(".", d.Origin.Members.Select(m => System.IO.Path.GetFileName(m)));
		return root + tail + ExportSuffix;
	}

	private sealed class DocAnnotations(AnnotationStore store, Document d) : IAnnotations
	{
		private string Key => KeyFor(d);

		public IReadOnlyList<Annotation> Query(AnnotationKind? kind, long start, long length) =>
			store.Load(Key).Where(a => (kind is null || a.Kind == kind) && a.Start < start + length && a.Start + Math.Max(1, a.Length) > start).OrderBy(a => a.Start).ToList();

		public void Add(IEnumerable<Annotation> items)
		{
			var list = store.Load(Key);
			var add = items.ToList();
			list.AddRange(add);
			store.SaveList(Key, list);
			foreach (var k in add.Select(a => a.Kind).Distinct())
				d.RaiseAnnotations(k);
		}

		public int Remove(string source, AnnotationKind? kind)
		{
			var list = store.Load(Key);
			var n = list.RemoveAll(a => a.Source == source && (kind is null || a.Kind == kind));
			if (n > 0)
				store.SaveList(Key, list);
			return n;
		}

		public async Task ExportNextToFileAsync(CancellationToken cancellationToken)
		{
			var p = ExportPath(d) ?? throw new DocumentRefusedException("This file has no folder to export notes next to; export with Save As.");
			await File.WriteAllTextAsync(p, JsonSerializer.Serialize(store.Load(Key), Json), cancellationToken);
		}
	}
}
