using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Isleep2late.Files.Services.HexTool;

public sealed record HexRowView(long Offset, byte[] Bytes);

public sealed record HexHitView(string? Path, string Label, long Offset, int Length, string Context)
{
	public string Line => $"{Label}0x{Offset:X8}  {Context}";
}

public sealed record HexFindOutcome(IReadOnlyList<HexHitView> Hits, string Sentence);

public sealed class HexSession(string workFolder) : IDisposable
{
	public const string Title = "Hex Editor";
	public const string Lead = "Opens any file and shows its bytes. Edits stay in a working copy until Save; the first Save keeps the original as a .bak copy and says where it is.";
	public const string OpenFirst = "Open a file first.";
	public const string BusyEdit = "Wait until the running step is done; nothing was changed.";
	public const long TableLimit = 4L * 1024 * 1024;
	public const string SearchHelp = "Text is found in the chosen encoding; Hex takes bytes like 4D 5A ?? 00 (?? is any byte); Regex runs on the bytes (\\xHH for a byte), or on decoded text when \"regex on text\" is on.";
	public const string ReplaceHelp = "Replace shows a preview first. Untick the matches to leave alone; nothing is written until Apply.";
	public const int ContextBytes = 8;
	public const int MaxFolderList = 2000;

	private int? pendingNibble;
	private (HexDocument Document, int Revision)? saveOverArmed;

	public HexDocument? Document { get; private set; }

	public object? Origin { get; private set; }

	public HexDiscardGuard Discard { get; } = new();

	public HexTable? Table { get; private set; }

	public string? Folder { get; private set; }

	public IReadOnlyList<(string Path, string Relative)> FolderFiles { get; private set; } = [];

	public int RowBytes { get; set; } = 16;

	public long Cursor { get; private set; }

	public long TopOffset { get; private set; }

	public bool InsertMode { get; set; }

	public bool TextColumn { get; set; }

	public HexTextEncoding TypingEncoding { get; set; } = HexTextEncoding.Utf8;

	public int? PendingNibble => pendingNibble;

	public bool Dirty => Document?.Dirty == true;

	public long Length => Document?.Length ?? 0;

	public string Heading
	{
		get
		{
			if (Document is not { } doc)
				return "No file is open.";
			var where = doc.SourcePath ?? doc.DisplayName;
			return $"{where}  ·  {doc.Length.ToString("N0", CultureInfo.InvariantCulture)} bytes{(doc.Dirty ? "  ·  edited, not saved" : "")}";
		}
	}

	public string CursorLine
	{
		get
		{
			if (Document is not { } doc)
				return "";
			var at = Cursor >= doc.Length ? "end of file" : $"byte {doc.ReadBytes(Cursor, 1)[0]:X2}";
			var pending = pendingNibble is { } n ? $"  ·  typed {n:X}_ (one more digit)" : "";
			return $"Offset 0x{Cursor:X} ({Cursor.ToString("N0", CultureInfo.InvariantCulture)})  ·  {at}  ·  {(InsertMode ? "insert" : "overwrite")}  ·  typing in the {(TextColumn ? "text" : "hex")} column{pending}";
		}
	}

	private static string Explain(Exception ex) => ex is RegexMatchTimeoutException
		? "The regular expression took too long; make it simpler."
		: $"That did not work: {ex.Message}";

	public static bool Expected(Exception ex) =>
		ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or NotSupportedException or RegexMatchTimeoutException;

	private void Take(HexDocument doc, object? origin)
	{
		Document?.Dispose();
		Document = doc;
		Origin = origin;
		Cursor = 0;
		TopOffset = 0;
		pendingNibble = null;
		saveOverArmed = null;
		Discard.Disarm();
	}

	public string Open(string path)
	{
		try
		{
			Take(HexDocument.Open(path, workFolder), null);
			return $"Opened {Document!.DisplayName}: {Document.Length.ToString("N0", CultureInfo.InvariantCulture)} bytes. The file itself is not touched until Save.";
		}
		catch (Exception ex) when (Expected(ex))
		{
			return $"{Path.GetFileName(path)} could not be opened: {ex.Message}";
		}
	}

	public string Open(Stream input, string displayName, object? origin = null) => Open(() => input, displayName, origin);

	public string Open(Func<Stream> open, string displayName, object? origin = null)
	{
		try
		{
			using var input = open();
			Take(HexDocument.Open(input, displayName, workFolder), origin);
			return $"Opened {displayName}: {Document!.Length.ToString("N0", CultureInfo.InvariantCulture)} bytes. The file itself is not touched until Save.";
		}
		catch (Exception ex) when (Expected(ex))
		{
			return $"{displayName} could not be opened: {ex.Message}";
		}
	}

	public string OpenFolder(string path)
	{
		try
		{
			var skipped = new List<string>();
			var files = HexFolder.Files(new HexFolderOptions(path) { MaxFiles = MaxFolderList }, skipped).ToList();
			Folder = Path.GetFullPath(path);
			FolderFiles = files;
			var more = skipped.Any(s => s.StartsWith("more than", StringComparison.Ordinal));
			return $"Folder {Folder}: {(more ? "the first " : "")}{files.Count} file{(files.Count == 1 ? "" : "s")} listed. Search \"in the folder\" looks through every file under it.";
		}
		catch (Exception ex) when (Expected(ex))
		{
			return $"The folder could not be read: {ex.Message}";
		}
	}

	public string Close()
	{
		Document?.Dispose();
		Document = null;
		Origin = null;
		Cursor = 0;
		TopOffset = 0;
		pendingNibble = null;
		saveOverArmed = null;
		Discard.Disarm();
		return "Closed. Nothing was written.";
	}

	private static string Saved(HexSaveResult result) =>
		$"Saved {Path.GetFileName(result.Path)} ({result.Bytes.ToString("N0", CultureInfo.InvariantCulture)} bytes)."
		+ (result.LinkTarget is { } target ? $" {Path.GetFileName(result.Path)} is a link, so the file it points to, {target}, was written and the link was left as it is." : "")
		+ (result.BackupPath is { } bak ? $" The file as it was before is kept as {(result.LinkTarget is null ? Path.GetFileName(bak) : bak)}." : "");

	public string Save()
	{
		if (Document is not { } doc)
			return OpenFirst;
		if (doc.SourcePath is null)
			return "This file has no folder path; use Save as.";
		try
		{
			var over = saveOverArmed is { } armed && ReferenceEquals(armed.Document, doc) && armed.Revision == doc.Revision;
			saveOverArmed = null;
			return Saved(doc.Save(over));
		}
		catch (HexSourceChangedException ex)
		{
			saveOverArmed = (doc, doc.Revision);
			return $"Not saved: {ex.Message}";
		}
		catch (Exception ex) when (Expected(ex))
		{
			return $"Not saved: {ex.Message}";
		}
	}

	public string SaveAs(string path)
	{
		if (Document is not { } doc)
			return OpenFirst;
		try
		{
			return Saved(doc.SaveAs(path));
		}
		catch (Exception ex) when (Expected(ex))
		{
			return $"Not saved: {ex.Message}";
		}
	}

	public async Task<string> SaveThroughAsync(Func<HexSnapshot, Task> write, Func<Stream>? readBack, string backupFolder)
	{
		if (Document is not { } doc)
			return OpenFirst;
		HexSnapshot? taken = null;
		try
		{
			var backup = doc.PristineKept ? null : doc.KeepPristineCopy(backupFolder);
			var snapshot = taken = doc.Snapshot();
			await write(snapshot);
			if (readBack is not null)
			{
				var (bytes, hash) = await Task.Run(() =>
				{
					using var input = readBack();
					return HexDocument.Measure(input);
				});
				if (bytes != snapshot.Length || !string.Equals(hash, snapshot.Sha256, StringComparison.Ordinal))
				{
					taken = null;
					HexDocument.DropSnapshot(snapshot);
					var what = bytes == snapshot.Length ? "the same number of bytes with other content" : $"{bytes.ToString("N0", CultureInfo.InvariantCulture)} bytes";
					return $"Not saved as written: {snapshot.Length.ToString("N0", CultureInfo.InvariantCulture)} bytes were sent to {doc.DisplayName}, and reading it back gives {what}. The edits are still here, not saved; use Save as to keep them in another file."
						+ (backup is null ? "" : $" The file as it was before is kept as {backup}.");
				}
			}
			taken = null;
			var current = doc.AdoptSnapshot(snapshot);
			return $"Saved {doc.DisplayName} ({snapshot.Length.ToString("N0", CultureInfo.InvariantCulture)} bytes)."
				+ (backup is null ? "" : $" The file as it was before is kept as {backup}.")
				+ (current ? "" : " Edits made while it was being written are not in the file yet; press Save again.");
		}
		catch (Exception ex) when (Expected(ex))
		{
			return $"Not saved: {ex.Message}";
		}
		finally
		{
			if (taken is not null)
				HexDocument.DropSnapshot(taken);
		}
	}

	public IReadOnlyList<HexRowView> Rows(int visibleRows)
	{
		if (Document is not { } doc || visibleRows <= 0)
			return [];
		var window = doc.ReadBytes(TopOffset, RowBytes * visibleRows);
		var rows = new List<HexRowView>();
		for (var start = 0; start < window.Length; start += RowBytes)
			rows.Add(new HexRowView(TopOffset + start, window[start..Math.Min(window.Length, start + RowBytes)]));
		if (rows.Count < visibleRows && window.Length % RowBytes == 0 && TopOffset + window.Length == doc.Length)
			rows.Add(new HexRowView(doc.Length, []));
		return rows;
	}

	public long RowCount => Document is { } doc ? doc.Length / RowBytes + 1 : 0;

	public void ScrollToRow(long row)
	{
		row = Math.Clamp(row, 0, Math.Max(0, RowCount - 1));
		TopOffset = row * RowBytes;
	}

	public void EnsureVisible(int visibleRows)
	{
		if (Document is null || visibleRows <= 0)
			return;
		var row = Cursor / RowBytes;
		var top = TopOffset / RowBytes;
		if (row < top)
			top = row;
		else if (row >= top + visibleRows)
			top = row - visibleRows + 1;
		TopOffset = top * RowBytes;
	}

	public void SetCursor(long offset)
	{
		Cursor = Math.Clamp(offset, 0, Length);
		pendingNibble = null;
	}

	public void MoveCursor(long delta) => SetCursor(Cursor + delta);

	public static bool TryParseOffset(string text, long current, long length, out long offset)
	{
		offset = 0;
		var t = text.Trim().Replace("_", "", StringComparison.Ordinal).Replace(",", "", StringComparison.Ordinal);
		if (t.Length == 0)
			return false;
		var relative = t[0] is '+' or '-' ? t[0] : '\0';
		if (relative != '\0')
			t = t[1..].Trim();
		long value;
		if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase) || t.StartsWith('$'))
		{
			if (!long.TryParse(t.AsSpan(t[0] == '$' ? 1 : 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value))
				return false;
		}
		else if (t.EndsWith('h') || t.EndsWith('H'))
		{
			if (!long.TryParse(t.AsSpan(0, t.Length - 1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value))
				return false;
		}
		else if (!long.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out value))
		{
			if (!long.TryParse(t, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value))
				return false;
		}
		if (value < 0)
			return false;
		offset = relative switch { '+' => current + value, '-' => current - value, _ => value };
		return offset >= 0 && offset <= length;
	}

	public string GoTo(string text)
	{
		if (Document is not { } doc)
			return OpenFirst;
		if (!TryParseOffset(text, Cursor, doc.Length, out var offset))
			return $"\"{text.Trim()}\" is not an offset inside this file (0 to 0x{doc.Length:X}). Write 0x1A0, 1A0h, 416, +16 or -16.";
		SetCursor(offset);
		return $"At offset 0x{offset:X}.";
	}

	private string Write(ReadOnlySpan<byte> data)
	{
		if (Document is not { } doc)
			return OpenFirst;
		if (data.Length == 0)
			return "Nothing to write.";
		try
		{
			var at = Cursor;
			if (InsertMode)
				doc.Insert(at, data);
			else
				doc.Overwrite(at, data);
			SetCursor(at + data.Length);
			return $"{(InsertMode ? "Inserted" : "Wrote")} {data.Length} byte{(data.Length == 1 ? "" : "s")} at 0x{at:X}.";
		}
		catch (Exception ex) when (Expected(ex))
		{
			return Explain(ex);
		}
	}

	public string TypeHexDigit(char digit)
	{
		if (Document is null)
			return OpenFirst;
		if (!Uri.IsHexDigit(digit))
			return $"\"{digit}\" is not a hex digit.";
		var value = Convert.ToInt32(digit.ToString(), 16);
		if (pendingNibble is not { } high)
		{
			pendingNibble = value;
			return $"0x{Cursor:X}: {value:X}_ (type the second digit).";
		}
		pendingNibble = null;
		return Write([(byte)((high << 4) | value)]);
	}

	public string TypeText(string text)
	{
		if (Document is null)
			return OpenFirst;
		byte[] bytes;
		string? error;
		if (Table is { } table ? !table.TryEncode(text, out bytes, out error) : !HexEncodings.TryEncode(TypingEncoding, text, out bytes, out error))
			return error!;
		return Write(bytes);
	}

	public string WriteHex(string hex)
	{
		if (Document is null)
			return OpenFirst;
		return HexMatcher.TryParseHex(hex, false, out var bytes, out _, out var error) ? Write(bytes) : error!;
	}

	public string DeleteAtCursor(long count = 1)
	{
		if (Document is not { } doc)
			return OpenFirst;
		pendingNibble = null;
		count = Math.Min(count, doc.Length - Cursor);
		if (count <= 0)
			return "Nothing to delete at the end of the file.";
		var at = Cursor;
		doc.Delete(at, count);
		return $"Deleted {count} byte{(count == 1 ? "" : "s")} at 0x{at:X}.";
	}

	public string Backspace()
	{
		if (Document is null)
			return OpenFirst;
		if (pendingNibble is not null)
		{
			pendingNibble = null;
			return "Took the typed digit back.";
		}
		if (Cursor == 0)
			return "Nothing before the start of the file.";
		SetCursor(Cursor - 1);
		return DeleteAtCursor();
	}

	public string Undo()
	{
		if (Document is not { } doc)
			return OpenFirst;
		pendingNibble = null;
		if (!doc.Undo())
			return "Nothing to undo.";
		SetCursor(Cursor);
		return "Undid the last edit.";
	}

	public string Redo()
	{
		if (Document is not { } doc)
			return OpenFirst;
		pendingNibble = null;
		if (!doc.Redo())
			return "Nothing to redo.";
		SetCursor(Cursor);
		return "Did the edit again.";
	}

	public IReadOnlyList<HexInspectRow> Inspect() =>
		Document is { } doc ? HexInspector.Inspect(doc.ReadBytes(Cursor, HexInspector.Wanted), Table) : [];

	public string LoadTable(string path)
	{
		try
		{
			return TakeTable(HexTable.Load(path));
		}
		catch (Exception ex) when (Expected(ex))
		{
			return $"The table could not be read: {ex.Message}";
		}
	}

	public string LoadTable(string name, Func<Stream> open, long? knownLength = null)
	{
		static string TooLong(string name) => $"{name} is larger than {TableLimit / (1024 * 1024)} MB; a table file is a short text file, so it was not loaded.";
		if (knownLength > TableLimit)
			return TooLong(name);
		try
		{
			using var input = open();
			using var all = new MemoryStream();
			var buffer = new byte[81920];
			int read;
			while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
			{
				if (all.Length + read > TableLimit)
					return TooLong(name);
				all.Write(buffer, 0, read);
			}
			return TakeTable(HexTable.FromBytes(name, all.ToArray()));
		}
		catch (Exception ex) when (Expected(ex))
		{
			return $"The table could not be read: {ex.Message}";
		}
	}

	public string LoadTable(string name, string text) => TakeTable(HexTable.Parse(name, text));

	public string LoadTable(string name, byte[] bytes) => TakeTable(HexTable.FromBytes(name, bytes));

	private string TakeTable(HexTable table)
	{
		if (table.Count == 0)
			return $"{table.Name} has no lines like 41=A, so it was not loaded."
				+ (table.Problems.Count > 0 ? $" First problem: {table.Problems[0]}." : "");
		Table = table;
		return $"Table {table.Name}: {table.Count} entries."
			+ (table.Problems.Count > 0 ? $" {table.Problems.Count} line{(table.Problems.Count == 1 ? " was" : "s were")} left out ({table.Problems[0]})." : "");
	}

	public string ClearTable()
	{
		Table = null;
		return "The table was taken out.";
	}

	public static string Context(IHexSource source, long offset, int length)
	{
		var from = Math.Max(0, offset - ContextBytes);
		var shown = Math.Min(length, 32);
		var to = Math.Min(source.Length, offset + shown + ContextBytes);
		var buffer = new byte[(int)(to - from)];
		var read = source.Read(from, buffer);
		var hex = new StringBuilder();
		var text = new StringBuilder();
		for (var i = 0; i < read; i++)
		{
			var at = from + i;
			if (at == offset)
			{
				hex.Append('[');
				text.Append('[');
			}
			hex.Append(buffer[i].ToString("X2", CultureInfo.InvariantCulture));
			text.Append(HexEncodings.Cell(buffer[i]));
			if (at == offset + shown - 1)
			{
				hex.Append(length > shown ? "…]" : "]");
				text.Append(']');
			}
			hex.Append(' ');
		}
		return $"{hex.ToString().TrimEnd()}   {text}";
	}

	public HexQuery WithTable(HexQuery query, bool useTable) => useTable && Table is not null ? query with { Table = Table } : query with { Table = null };

	public HexFindOutcome Find(HexQuery query, HexFolderOptions? folder = null, CancellationToken cancel = default, Action<string, int>? progress = null)
	{
		if (HexMatcher.Compile(query with { Replacement = null }, out var error) is not { } matcher)
			return new([], error!);
		try
		{
			if (folder is not null)
			{
				var found = HexFolder.Search(folder, matcher, cancel, progress);
				var views = new List<HexHitView>();
				foreach (var file in found.Files)
				{
					using var source = new HexFileSource(file.Path);
					foreach (var hit in file.Hits)
						views.Add(new HexHitView(file.Path, file.RelativePath + "  ", hit.Offset, hit.Length, Context(source, hit.Offset, hit.Length)));
				}
				var sentence = $"{found.Hits} match{(found.Hits == 1 ? "" : "es")} of {matcher.Describe} in {found.Files.Count} of {found.FilesSearched} file{(found.FilesSearched == 1 ? "" : "s")} ({found.BytesSearched.ToString("N0", CultureInfo.InvariantCulture)} bytes)."
					+ (found.Truncated ? " The list was cut short; narrow the search to see the rest." : "")
					+ (found.Skipped.Count > 0 ? $" {found.Skipped.Count} left out: {found.Skipped[0]}." : "")
					+ HexFolder.OwnCopiesSentence(found.OwnCopies);
				return new(views, sentence);
			}
			if (Document is not { } doc)
				return new([], OpenFirst);
			var hits = new List<HexHitView>();
			var cut = false;
			foreach (var hit in matcher.Find(doc, cancel))
			{
				if (hits.Count >= HexReplacer.MaxItems)
				{
					cut = true;
					break;
				}
				hits.Add(new HexHitView(null, "", hit.Offset, hit.Length, Context(doc, hit.Offset, hit.Length)));
			}
			return new(hits, $"{hits.Count} match{(hits.Count == 1 ? "" : "es")} of {matcher.Describe} in {doc.DisplayName}." + (cut ? " The list was cut short." : ""));
		}
		catch (OperationCanceledException)
		{
			return new([], "The search was stopped.");
		}
		catch (Exception ex) when (Expected(ex))
		{
			return new([], Explain(ex));
		}
	}

	public HexReplacePlan? PreviewReplace(HexQuery query, string replacement, bool keepLength, HexFolderOptions? folder, out string sentence, CancellationToken cancel = default, Action<string, int>? progress = null)
	{
		if (HexMatcher.Compile(query with { Replacement = replacement }, out var error) is not { } matcher)
		{
			sentence = error!;
			return null;
		}
		try
		{
			HexReplacePlan plan;
			if (folder is not null)
				plan = HexReplacer.PreviewFolder(folder, matcher, keepLength, cancel, progress);
			else if (Document is { } doc)
				plan = HexReplacer.Preview(doc, matcher, keepLength, HexReplacer.MaxItems, cancel);
			else
			{
				sentence = OpenFirst;
				return null;
			}
			if (plan.Items.Count == 0)
			{
				sentence = $"No match of {matcher.Describe}; nothing to replace." + HexFolder.OwnCopiesSentence(plan.OwnCopies);
				return null;
			}
			var refused = plan.RefusedCount;
			var held = plan.Items.Count(i => !i.Accepted && i.Refused is null);
			sentence = $"Preview: {plan.Items.Count} replacement{(plan.Items.Count == 1 ? "" : "s")}. Nothing is written yet; untick the ones to leave alone, then Apply."
				+ (refused > 0 ? $" {refused} cannot be written as asked and {(refused == 1 ? "is" : "are")} left out ({plan.Items.First(i => i.Refused is not null).Refused})." : "")
				+ (held > 0 ? $" {held} would change the file's length and {(held == 1 ? "is" : "are")} left out (same length only)." : "")
				+ (plan.Truncated ? " Only the first ones are listed; apply, then preview again for the rest." : "")
				+ (plan.Skipped.Count > 0 ? $" {plan.Skipped.Count} left out: {plan.Skipped[0]}." : "")
				+ HexFolder.OwnCopiesSentence(plan.OwnCopies);
			return plan;
		}
		catch (OperationCanceledException)
		{
			sentence = "The preview was stopped.";
			return null;
		}
		catch (Exception ex) when (Expected(ex))
		{
			sentence = Explain(ex);
			return null;
		}
	}

	public string ApplyReplace(HexReplacePlan plan, bool confirmed)
	{
		if (!confirmed)
			return HexReplacePlan.NotConfirmed;
		if (plan.AcceptedCount == 0)
			return "No replacement is ticked; nothing was written.";
		try
		{
			plan.Confirm();
			var open = Document;
			var openTarget = open?.SourceTarget;
			bool IsOpen(string path) => openTarget is not null && string.Equals(HexPaths.Target(Path.GetFullPath(path)), openTarget, StringComparison.Ordinal);
			var report = HexReplacer.Apply(plan, path => open is { Dirty: true } && IsOpen(path)
				? $"{Path.GetFileName(path)} is open here with edits that are not saved; save it or drop the edits, then preview again."
				: null);
			if (plan.IsDocument)
			{
				SetCursor(Cursor);
				return $"Replaced {report.Replaced} match{(report.Replaced == 1 ? "" : "es")} in the working copy. Undo takes them all back; Save writes the file.";
			}
			var sentence = report.Sentence();
			if (open is { Dirty: false, SourcePath: { } source } && report.Files.Any(f => f.Refused is null && f.Replaced > 0 && IsOpen(f.Path)))
				sentence += Reload(source);
			return sentence;
		}
		catch (Exception ex) when (Expected(ex))
		{
			return ex.Message;
		}
	}

	private string Reload(string source)
	{
		var cursor = Cursor;
		var top = TopOffset;
		try
		{
			Take(HexDocument.Open(source, workFolder), null);
			SetCursor(cursor);
			TopOffset = Math.Min(top, Length / RowBytes * RowBytes);
			return $" {Path.GetFileName(source)} is open here and was read again from disk, so the editor shows the replaced bytes.";
		}
		catch (Exception ex) when (Expected(ex))
		{
			Close();
			return $" {Path.GetFileName(source)} was open here and could not be read again ({ex.Message}), so it was closed.";
		}
	}

	public void Dispose()
	{
		Document?.Dispose();
		Document = null;
		Origin = null;
		try
		{
			if (Directory.Exists(workFolder))
				Directory.Delete(workFolder, false);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
		}
	}

	public static string NewWorkFolder(string root) =>
		Path.Combine(root, Environment.ProcessId.ToString(CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N"));

	public static int SweepWorkFolders(string root)
	{
		var removed = 0;
		try
		{
			if (!Directory.Exists(root))
				return 0;
			foreach (var dir in Directory.EnumerateDirectories(root))
			{
				var name = Path.GetFileName(dir);
				var dash = name.IndexOf('-');
				if (dash <= 0 || !int.TryParse(name.AsSpan(0, dash), NumberStyles.None, CultureInfo.InvariantCulture, out var pid) || pid == Environment.ProcessId)
					continue;
				try
				{
					using var alive = System.Diagnostics.Process.GetProcessById(pid);
				}
				catch (ArgumentException)
				{
					Directory.Delete(dir, true);
					removed++;
				}
			}
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
		{
		}
		return removed;
	}
}
