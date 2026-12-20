using Isleep2late.Plugins;

namespace Isleep2late.Files.Services.Documents;

public sealed record WorkbenchEntry(string Path, long Length, bool Directory);

public sealed record HexHandOff(Document Document, string WorkPath, string StartSha256);

public sealed class FilesWorkbench
{
	public const string Title = "Files (open any file)";

	public const string Lead = "Open any file or app package, browse inside zip, apk, ipa, deb, tar and gz without unpacking, edit bytes in the Hex Editor, then save or repack. Programs and big files on phones open read-only until you confirm editing. Notes stay in app storage keyed by the file's SHA-256.";

	public static bool ProofCommitSkipsGate;

	public static bool ProofHandOffInPlace;

	public static bool ProofKeepsWorkCopies;

	private readonly Stack<Document> trail = new();
	private readonly List<(Document? Owner, string Path, bool Folder)> copies = [];

	public FilesWorkbench(DocumentService service, string workFolder)
	{
		Service = service;
		WorkFolder = workFolder;
	}

	public DocumentService Service { get; }

	public string WorkFolder { get; }

	public Document? Root => trail.Count == 0 ? null : trail.Last();

	public Document? Current => trail.Count == 0 ? null : trail.Peek();

	public IReadOnlyList<Document> Trail => trail.Reverse().ToList();

	public IReadOnlyList<WorkbenchEntry> Entries { get; private set; } = [];

	public bool IsContainer { get; private set; }

	public bool CanRepackCurrent { get; private set; }

	public string Describe()
	{
		if (Current is not { } d)
			return "No file is open.";
		var where = string.Join(" > ", Trail.Select(t => t.DisplayName));
		var state = d.ReadOnly ? "read-only: " + d.Gate.Why : d.Dirty ? "edited, not saved" : "saved";
		return $"{where} | {d.FormatId} | {d.Bytes.Length:N0} bytes | {state}";
	}

	public async Task<string> OpenAsync(string path, CancellationToken ct)
	{
		path = path.Trim().Trim('"');
		if (path.Length == 0)
			return "Type or pick a file first.";
		if (!File.Exists(VirtualPath.Parse(path).Root))
			return $"{path} is not a file.";
		try
		{
			if (await Service.OpenPathAsync(path, ct) is not Document d)
				return $"{path} could not be opened.";
			CloseAll();
			for (var p = d; p is not null; p = p.ParentDocument)
				trail.Push(p);
			var ordered = trail.ToList();
			trail.Clear();
			foreach (var p in ordered)
				trail.Push(p);
			await RefreshAsync(ct);
			return Describe();
		}
		catch (DocumentRefusedException ex)
		{
			return ex.Message;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
		{
			return $"{Path.GetFileName(path)} could not be read: {ex.Message}";
		}
	}

	public async Task<string> OpenEntryAsync(string member, CancellationToken ct)
	{
		if (Current is not { } parent)
			return "Open a file first.";
		try
		{
			if (await Service.OpenChildAsync(parent, member, ct) is not { } child)
				return $"{member} is not inside {parent.DisplayName}.";
			trail.Push(child);
			await RefreshAsync(ct);
			return Describe();
		}
		catch (DocumentRefusedException ex)
		{
			return ex.Message;
		}
		catch (Exception ex) when (ex is IOException or InvalidDataException)
		{
			return $"{member} could not be read: {ex.Message}";
		}
	}

	public async Task<string> UpAsync(CancellationToken ct)
	{
		if (trail.Count <= 1)
			return "This is the top file.";
		var child = trail.Peek();
		if (child.Dirty)
			return $"{child.DisplayName} has edits that are not repacked; repack or discard them first.";
		Service.Close(trail.Pop());
		DropCopies(child);
		await RefreshAsync(ct);
		return Describe();
	}

	public string Discard()
	{
		if (trail.Count <= 1)
		{
			CloseAll();
			Entries = [];
			IsContainer = false;
			return "Closed.";
		}
		var closed = trail.Pop();
		Service.Close(closed);
		DropCopies(closed);
		return Describe();
	}

	public void CloseAll()
	{
		while (trail.Count > 0)
			Service.Close(trail.Pop());
		DropCopies(null);
	}

	public void Adopt(string folder)
	{
		if (Root is { } root)
			copies.Add((root, folder, true));
		else if (!ProofKeepsWorkCopies)
			Remove(folder, true);
	}

	public IReadOnlyList<string> WorkCopies => copies.Select(c => c.Path).ToList();

	private void DropCopies(Document? owner)
	{
		if (ProofKeepsWorkCopies)
			return;
		foreach (var copy in copies.Where(c => owner is null || ReferenceEquals(c.Owner, owner)).ToList())
		{
			Remove(copy.Path, copy.Folder);
			copies.Remove(copy);
		}
	}

	private static void Remove(string path, bool folder)
	{
		try
		{
			if (folder && Directory.Exists(path))
				Directory.Delete(path, true);
			else if (!folder && File.Exists(path))
				File.Delete(path);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			System.Diagnostics.Debug.WriteLine("is2l.files work copy " + ex.Message);
		}
	}

	private async Task RefreshAsync(CancellationToken ct)
	{
		Entries = [];
		IsContainer = false;
		CanRepackCurrent = false;
		if (Current is not { } d)
			return;
		var src = new MemoryByteSource(d.DisplayName, d.Origin, d.ToArray());
		if (await Service.Containers.ContainerForAsync(src, ct) is { } c)
		{
			IsContainer = true;
			Entries = (await c.ListAsync(src, ct)).Select(e => new WorkbenchEntry(e.Path, e.Length, e.Directory)).OrderBy(e => e.Path, StringComparer.Ordinal).ToList();
		}
		if (d.ParentDocument is { } parent)
		{
			var psrc = new MemoryByteSource(parent.DisplayName, parent.Origin, parent.ToArray());
			CanRepackCurrent = await Service.Containers.ContainerForAsync(psrc, ct) is { CanRepack: true };
		}
	}

	public string ConfirmEditing()
	{
		if (Current is not { } d)
			return "Open a file first.";
		if (!d.ReadOnly)
			return $"{d.DisplayName} is already editable.";
		return d.Gate.ConfirmEditing() ? $"Editing {d.DisplayName} is confirmed for this session." : $"{d.DisplayName} {d.Gate.Why}";
	}

	public HexHandOff StageForHex()
	{
		if (Current is not { } d)
			throw new DocumentRefusedException("Open a file first.");
		if (ProofHandOffInPlace && d.Origin.Members.Count == 0 && File.Exists(d.Origin.Root))
			return new HexHandOff(d, d.Origin.Root, d.Sha256);
		var folder = Path.Combine(WorkFolder, Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(folder);
		var name = SafeName(d.DisplayName);
		var path = Path.Combine(folder, name);
		File.WriteAllBytes(path, d.ToArray());
		copies.Add((d, folder, true));
		return new HexHandOff(d, path, d.Sha256);
	}

	public static string SafeName(string name)
	{
		var leaf = Path.GetFileName(name.Replace('\\', '/').TrimEnd('/'));
		foreach (var c in Path.GetInvalidFileNameChars())
			leaf = leaf.Replace(c, '_');
		leaf = leaf.Trim().TrimStart('.');
		return leaf.Length == 0 ? "member.bin" : leaf;
	}

	public async Task<string> TakeBackFromHexAsync(HexHandOff handOff, CancellationToken ct)
	{
		var d = handOff.Document;
		if (!ReferenceEquals(d, Current))
			return $"{d.DisplayName} is no longer the open file; open it again and send it to the Hex Editor again.";
		if (!File.Exists(handOff.WorkPath))
			return "The Hex Editor copy is gone; send the file to the Hex Editor again.";
		var data = await File.ReadAllBytesAsync(handOff.WorkPath, ct);
		if (d.Sha256 != handOff.StartSha256)
			return $"{d.DisplayName} changed here after it went to the Hex Editor; send it again.";
		if (Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data)).Equals(handOff.StartSha256, StringComparison.OrdinalIgnoreCase))
			return "The Hex Editor copy has no changes. Save it in the Hex Editor first.";
		if (d.ReadOnly && !ProofCommitSkipsGate)
			return $"{d.DisplayName} is read-only: {d.Gate.Why} Confirm editing, then take the edits back.";
		d.ReplaceAll(data, "Hex Editor edits");
		return $"{d.DisplayName} now holds the Hex Editor edits ({data.Length:N0} bytes). " + (d.ParentDocument is null ? "Save to write the file." : "Repack to put it back into " + d.ParentDocument.DisplayName + ".");
	}

	public async Task<string> SaveAsync(CancellationToken ct)
	{
		if (Current is not { } d)
			return "Open a file first.";
		if (d.ParentDocument is not null)
			return await RepackAsync(ct);
		if (!d.Dirty)
			return $"{d.DisplayName} has no unsaved edits.";
		if (d.ReadOnly)
			return $"{d.DisplayName} is read-only: {d.Gate.Why} Use Save as to write a copy.";
		var outcome = await Service.Saver.SaveAsync(d, ct);
		return outcome == SaveOutcome.Saved ? $"Saved {d.DisplayName}" + (Service.Saver.LastBackup is { } bak ? $"; the original is kept as {Path.GetFileName(bak)}." : ".") : $"Save {outcome.ToString().ToLowerInvariant()}.";
	}

	public async Task<string> SaveAsAsync(string path, CancellationToken ct)
	{
		if (Current is not { } d)
			return "Open a file first.";
		path = path.Trim().Trim('"');
		if (path.Length == 0)
			return "Choose where to save first.";
		var full = Path.GetFullPath(path);
		if (Root is { } root && File.Exists(root.Origin.Root) && string.Equals(Path.GetFullPath(root.Origin.Root), full, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) && root.ReadOnly)
			return $"{root.DisplayName} is read-only: {root.Gate.Why} Save as a different file.";
		var outcome = await Service.Saver.SaveToAsync(d, full, ct);
		return outcome == SaveOutcome.Saved ? $"Wrote {full}." : $"Save as {outcome.ToString().ToLowerInvariant()}.";
	}

	public async Task<string> RepackAsync(CancellationToken ct)
	{
		if (Current is not { } d || d.ParentDocument is not { } parent)
			return "Repack works on a file opened from inside a container.";
		if (!d.Dirty)
			return $"{d.DisplayName} has no edits to repack.";
		if (!CanRepackCurrent)
			return $"{parent.DisplayName} ({parent.FormatId}) cannot be repacked by this build; save the member as a separate file instead.";
		var outcome = await Service.Saver.RepackAsync(d, ct);
		if (outcome != SaveOutcome.Saved)
			return parent.ReadOnly ? $"{parent.DisplayName} is read-only: {parent.Gate.Why} Go up, confirm editing it, then repack." : $"Repack {outcome.ToString().ToLowerInvariant()}.";
		var tail = Service.Saver.LastRepackUnsigned ? " The package signature no longer matches; re-sign it before installing." : "";
		if (parent.FormatId == "apk")
		{
			try
			{
				var stripped = DevKit.ApkV1Signature.Strip(parent.ToArray(), out var removed);
				if (removed > 0)
				{
					parent.ReplaceAll(stripped, "Strip v1 signature");
					tail = " " + DevKit.ApkV1Signature.Sentence(removed);
				}
			}
			catch (InvalidDataException)
			{
			}
		}
		return $"Repacked {d.DisplayName} into {parent.DisplayName}; go up and save {parent.DisplayName} to write it.{tail}";
	}

	public IReadOnlyList<Annotation> Notes()
	{
		if (Current is not { } d)
			return [];
		return d.Annotations.Query(null, 0, long.MaxValue).Where(a => a.Kind is AnnotationKind.Comment or AnnotationKind.Bookmark).ToList();
	}

	public string AddNote(string offsetText, string text)
	{
		if (Current is not { } d)
			return "Open a file first.";
		text = text.Trim();
		if (text.Length == 0)
			return "Type the note first.";
		if (!TryOffset(offsetText, out var offset) || offset < 0 || offset > d.Bytes.Length)
			return $"{offsetText} is not an offset inside {d.DisplayName}.";
		d.Annotations.Add([new Annotation(AnnotationKind.Comment, offset, 1, text, "user")]);
		return $"Noted 0x{offset:X} in {d.DisplayName}.";
	}

	public async Task<string> ExportNotesAsync(string? path, CancellationToken ct)
	{
		if (Current is not { } d)
			return "Open a file first.";
		if (string.IsNullOrWhiteSpace(path))
		{
			try
			{
				await d.Annotations.ExportNextToFileAsync(ct);
				return $"Notes written to {AnnotationStore.ExportPath(d)}.";
			}
			catch (DocumentRefusedException ex)
			{
				return ex.Message;
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				return $"Notes could not be written next to the file ({ex.Message}); choose another place.";
			}
		}
		var list = d.Store.Load(AnnotationStore.KeyFor(d));
		await File.WriteAllTextAsync(path, System.Text.Json.JsonSerializer.Serialize(list, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }), ct);
		return $"Notes written to {path}.";
	}

	public static bool TryOffset(string text, out long offset)
	{
		text = text.Trim();
		if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
			return long.TryParse(text[2..], System.Globalization.NumberStyles.HexNumber, null, out offset);
		return long.TryParse(text, out offset);
	}
}
