using System.Security.Cryptography;
using Isleep2late.Files.Services.HexTool;
using Isleep2late.Plugins;

namespace Isleep2late.Files.Services.Documents;

public sealed class DocumentSaver(DocumentService service) : IDocumentSaver
{
	public static bool ProofNoBackup;

	public static bool ProofRepackSkipsGate;

	public Func<IDocument, Task<string?>>? AskSavePath { get; set; }

	public Func<IDocument, string, Task<string?>>? AskExportPath { get; set; }

	public Func<string, Task>? Written { get; set; }

	public string? LastBackup { get; private set; }

	public bool LastRepackUnsigned { get; private set; }

	public Task<SaveOutcome> SaveAsync(IDocument document, CancellationToken cancellationToken)
	{
		var d = (Document)document;
		if (d.Origin.Members.Count > 0)
			return RepackAsync(d, cancellationToken);
		if (!File.Exists(d.Origin.Root))
			return SaveAsAsync(d, cancellationToken);
		return WriteAsync(d, d.Origin.Root, backup: true, cancellationToken);
	}

	public async Task<SaveOutcome> SaveAsAsync(IDocument document, CancellationToken cancellationToken)
	{
		var d = (Document)document;
		var path = AskSavePath is null ? null : await AskSavePath(d);
		if (string.IsNullOrEmpty(path))
			return SaveOutcome.Cancelled;
		var outcome = await WriteAsync(d, path, backup: File.Exists(path), cancellationToken);
		if (outcome == SaveOutcome.Saved && Written is { } written)
			await written(path);
		return outcome;
	}

	public async Task<SaveOutcome> SaveToAsync(IDocument document, string path, CancellationToken ct) =>
		await WriteAsync((Document)document, path, File.Exists(path), ct);

	private async Task<SaveOutcome> WriteAsync(Document d, string path, bool backup, CancellationToken ct)
	{
		try
		{
			LastBackup = null;
			if (backup && !ProofNoBackup)
			{
				var bak = HexDocument.FirstFreeBackup(path);
				File.Copy(path, bak);
				LastBackup = bak;
			}
			var tmp = path + ".is2l-tmp";
			await File.WriteAllBytesAsync(tmp, d.ToArray(), ct);
			File.Move(tmp, path, true);
			d.MarkSaved();
			return SaveOutcome.Saved;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return SaveOutcome.Failed;
		}
	}

	public async Task<SaveOutcome> RepackAsync(IDocument child, CancellationToken cancellationToken)
	{
		var d = (Document)child;
		if (d.ParentDocument is not { } parent || d.Origin.Members.Count == 0)
			return SaveOutcome.Refused;
		var src = new MemoryByteSource(parent.DisplayName, parent.Origin, parent.ToArray());
		var container = await service.Containers.ContainerForAsync(src, cancellationToken);
		if (container is null || !container.CanRepack)
			return SaveOutcome.Refused;
		using var ms = new MemoryStream();
		var replaced = new Dictionary<string, IByteSource> { [d.Origin.Members[^1]] = new MemoryByteSource(d.DisplayName, d.ToArray()) };
		if (!await container.RepackAsync(src, replaced, ms, cancellationToken))
			return SaveOutcome.Refused;
		if (parent.ReadOnly && !ProofRepackSkipsGate)
			return SaveOutcome.Refused;
		if (parent.ReadOnly)
			parent.Gate.ConfirmEditing();
		parent.ReplaceAll(ms.ToArray(), "Repack " + d.DisplayName);
		LastRepackUnsigned = parent.FormatId is "apk" or "ipa";
		d.MarkSaved();
		return SaveOutcome.Saved;
	}

	public static bool ProofDiffFirstOnly;

	public Diff ComputeDiff(IDocument document)
	{
		var d = (Document)document;
		var original = service.OriginalBytes(d);
		var now = d.ToArray();
		var ranges = new List<DiffRange>();
		var common = Math.Min(original.Length, now.Length);
		var i = 0;
		while (i < common)
		{
			if (original[i] == now[i])
			{
				i++;
				continue;
			}
			var start = i;
			while (i < common && original[i] != now[i])
				i++;
			ranges.Add(new DiffRange(start, original.AsMemory(start, i - start), now.AsMemory(start, i - start)));
			if (ProofDiffFirstOnly)
				break;
		}
		if (original.Length != now.Length)
			ranges.Add(new DiffRange(common, original.AsMemory(common), now.AsMemory(common)));
		return new Diff(Hash(original), Hash(now), original.Length, now.Length, ranges);
	}

	private static string Hash(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();

	public async Task<SaveOutcome> ExportPatchAsync(IDocument document, string exporterId, CancellationToken cancellationToken)
	{
		var exporter = service.Exporters.FirstOrDefault(e => e.Id == exporterId);
		if (exporter is null || (exporter.Accepts != PatchExporter.AnyFormat && exporter.Accepts != document.FormatId))
			return SaveOutcome.Refused;
		var suggested = Path.GetFileNameWithoutExtension(FilesWorkbench.SafeName(document.DisplayName)) + "." + exporterId;
		var path = AskExportPath is not null ? await AskExportPath(document, suggested) : AskSavePath is not null ? await AskSavePath(document) : null;
		if (string.IsNullOrEmpty(path))
			return SaveOutcome.Cancelled;
		if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(document.Origin.Root), StringComparison.OrdinalIgnoreCase))
			return SaveOutcome.Refused;
		var tmp = path + ".is2l-tmp";
		try
		{
			LastBackup = null;
			await using (var fs = File.Create(tmp))
				await exporter.ExportAsync(ComputeDiff(document), document, fs, cancellationToken);
			if (File.Exists(path) && !ProofNoBackup)
			{
				var bak = HexDocument.FirstFreeBackup(path);
				File.Copy(path, bak);
				LastBackup = bak;
			}
			File.Move(tmp, path, true);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
		{
			return SaveOutcome.Failed;
		}
		finally
		{
			if (File.Exists(tmp))
				File.Delete(tmp);
		}
		if (Written is { } written)
			await written(path);
		return SaveOutcome.Saved;
	}
}
