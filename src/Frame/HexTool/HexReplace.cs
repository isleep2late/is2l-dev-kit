using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Isleep2late.Files.Services.HexTool;

public sealed class HexReplaceItem(string? path, string label, long offset, byte[] old, byte[] replacement, string? refused = null)
{
	private bool accepted = true;

	public string? Path { get; } = path;

	public string Label { get; } = label;

	public long Offset { get; } = offset;

	public byte[] Old { get; } = old;

	public byte[] New { get; } = replacement;

	public string? Refused { get; } = refused;

	public bool Accepted
	{
		get => accepted && Refused is null;
		set => accepted = value;
	}

	public string Preview =>
		$"{Label}0x{Offset:X8}  {HexMatcher.FormatHex(Old)}  ->  {(New.Length == 0 ? "(removed)" : HexMatcher.FormatHex(New))}{(Refused is null ? "" : $"  (left out: {Refused})")}";
}

public sealed record HexReplaceFileReport(string Path, int Replaced, string? BackupPath, string? Refused);

public sealed record HexReplaceReport(int Replaced, IReadOnlyList<HexReplaceFileReport> Files)
{
	public string Sentence()
	{
		var refused = Files.Where(f => f.Refused is not null).ToList();
		var written = Files.Where(f => f.Refused is null && f.Replaced > 0).ToList();
		var text = $"Replaced {Replaced} match{(Replaced == 1 ? "" : "es")} in {written.Count} file{(written.Count == 1 ? "" : "s")}.";
		if (written.Count > 0 && written.All(f => f.BackupPath is not null))
			text += $" The original of each is kept beside it ({System.IO.Path.GetFileName(written[0].BackupPath)}{(written.Count > 1 ? ", ..." : "")}).";
		if (refused.Count > 0)
			text += $" {refused.Count} file{(refused.Count == 1 ? " was" : "s were")} left alone: {refused[0].Refused}";
		return text;
	}
}

public sealed class HexReplacePlan
{
	public const string NotConfirmed = "Nothing was written: the replacements have not been confirmed in the preview.";
	public const string AlreadyApplied = "Nothing was written: this preview has been applied already; preview again.";
	public const string Stale = "Nothing was written: the file changed after the preview was made; preview again.";

	internal HexReplacePlan(IReadOnlyList<HexReplaceItem> items, bool truncated, int revision, HexDocument? document, bool keepLength, IReadOnlyList<string> skipped, int ownCopies = 0)
	{
		OwnCopies = ownCopies;
		Items = items;
		Truncated = truncated;
		Revision = revision;
		Document = document;
		KeepLength = keepLength;
		Skipped = skipped;
	}

	public IReadOnlyList<HexReplaceItem> Items { get; }

	public bool Truncated { get; }

	public bool KeepLength { get; }

	public IReadOnlyList<string> Skipped { get; }

	public int OwnCopies { get; }

	public int RefusedCount => Items.Count(i => i.Refused is not null);

	internal int Revision { get; }

	internal HexDocument? Document { get; }

	public bool IsDocument => Document is not null;

	public bool Confirmed { get; private set; }

	public bool Applied { get; internal set; }

	public int AcceptedCount => Items.Count(i => i.Accepted);

	public void AcceptAll(bool accepted)
	{
		foreach (var item in Items)
			item.Accepted = accepted;
	}

	public void Confirm() => Confirmed = true;
}

public static class HexReplacer
{
	public const int MaxItems = 10000;

	private static byte[] ReadExact(IHexSource source, long offset, int length)
	{
		var buffer = new byte[length];
		var read = source.Read(offset, buffer);
		return read == length ? buffer : buffer[..read];
	}

	public static HexReplacePlan Preview(HexDocument document, HexMatcher matcher, bool keepLength = false, int maxItems = MaxItems, CancellationToken cancel = default)
	{
		var items = new List<HexReplaceItem>();
		var truncated = false;
		var revision = document.Revision;
		foreach (var hit in matcher.Find(document, cancel))
		{
			if (hit.Replacement is null)
				throw new InvalidOperationException("The search was made without a replacement.");
			if (items.Count >= maxItems)
			{
				truncated = true;
				break;
			}
			var item = new HexReplaceItem(null, "", hit.Offset, ReadExact(document, hit.Offset, hit.Length), hit.Replacement, hit.Refused);
			if (keepLength && item.New.Length != item.Old.Length)
				item.Accepted = false;
			items.Add(item);
		}
		return new HexReplacePlan(items, truncated, revision, document, keepLength, []);
	}

	public static HexReplacePlan PreviewFolder(HexFolderOptions options, HexMatcher matcher, bool keepLength = false, CancellationToken cancel = default, Action<string, int>? progress = null)
	{
		var found = HexFolder.Search(options with { MaxHitsTotal = Math.Min(options.MaxHitsTotal, MaxItems) }, matcher, cancel, progress);
		var items = new List<HexReplaceItem>();
		var skipped = new List<string>(found.Skipped);
		foreach (var file in found.Files)
		{
			try
			{
				using var source = new HexFileSource(file.Path);
				foreach (var hit in file.Hits)
				{
					if (hit.Replacement is null)
						throw new InvalidOperationException("The search was made without a replacement.");
					var item = new HexReplaceItem(file.Path, file.RelativePath + "  ", hit.Offset, ReadExact(source, hit.Offset, hit.Length), hit.Replacement, hit.Refused);
					if (keepLength && item.New.Length != item.Old.Length)
						item.Accepted = false;
					items.Add(item);
				}
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				skipped.Add($"{file.RelativePath}: could not be read ({ex.Message})");
			}
		}
		return new HexReplacePlan(items, found.Truncated, 0, null, keepLength, skipped, found.OwnCopies);
	}

	public static HexReplaceReport Apply(HexReplacePlan plan, Func<string, string?>? refuse = null)
	{
		if (!plan.Confirmed)
			throw new InvalidOperationException(HexReplacePlan.NotConfirmed);
		if (plan.Applied)
			throw new InvalidOperationException(HexReplacePlan.AlreadyApplied);
		var accepted = plan.Items.Where(i => i.Accepted && (!plan.KeepLength || i.New.Length == i.Old.Length)).ToList();
		if (plan.Document is { } document)
		{
			if (document.Revision != plan.Revision)
				throw new InvalidOperationException(HexReplacePlan.Stale);
			foreach (var item in accepted)
			{
				if (!ReadExact(document, item.Offset, item.Old.Length).AsSpan().SequenceEqual(item.Old))
					throw new InvalidOperationException(HexReplacePlan.Stale);
			}
			document.ReplaceMany(accepted.OrderBy(i => i.Offset).Select(i => new HexEdit(i.Offset, i.Old.Length, i.New)).ToList());
			plan.Applied = true;
			return new HexReplaceReport(accepted.Count, []);
		}
		var reports = new List<HexReplaceFileReport>();
		var total = 0;
		foreach (var group in accepted.GroupBy(i => i.Path!, StringComparer.Ordinal))
		{
			var report = refuse?.Invoke(group.Key) is { } why
				? new HexReplaceFileReport(group.Key, 0, null, why)
				: ApplyFile(group.Key, group.OrderBy(i => i.Offset).ToList());
			reports.Add(report);
			if (report.Refused is null)
				total += report.Replaced;
		}
		plan.Applied = true;
		return new HexReplaceReport(total, reports);
	}

	private static HexReplaceFileReport ApplyFile(string path, List<HexReplaceItem> items)
	{
		var name = System.IO.Path.GetFileName(path);
		if (HexFolder.IsOwnCopy(name))
			return new HexReplaceFileReport(path, 0, null, $"{name} is a backup or unfinished copy this tool made; a folder replace never rewrites those.");
		if (HexPaths.IsLink(path))
			return new HexReplaceFileReport(path, 0, null, $"{name} is a link to another file; a folder replace does not follow links.");
		if (HexPaths.IsReadOnly(path))
			return new HexReplaceFileReport(path, 0, null, HexPaths.ReadOnly(path));
		var temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
		try
		{
			using (var source = new HexFileSource(path))
			{
				long at = 0;
				foreach (var item in items)
				{
					if (item.Offset < at || !ReadExact(source, item.Offset, item.Old.Length).AsSpan().SequenceEqual(item.Old))
						return new HexReplaceFileReport(path, 0, null, $"{System.IO.Path.GetFileName(path)} changed after the preview was made; preview again.");
					at = item.Offset + item.Old.Length;
				}
				using var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
				var buffer = new byte[1 << 20];
				at = 0;
				void Copy(long to)
				{
					while (at < to)
					{
						var read = source.Read(at, buffer.AsSpan(0, (int)Math.Min(buffer.Length, to - at)));
						if (read <= 0)
							throw new IOException($"{path} became shorter while it was being read.");
						output.Write(buffer, 0, read);
						at += read;
					}
				}
				foreach (var item in items)
				{
					Copy(item.Offset);
					output.Write(item.New);
					at = item.Offset + item.Old.Length;
				}
				Copy(source.Length);
			}
			var backup = HexDocument.FirstFreeBackup(path);
			File.Copy(path, backup, false);
			if (!OperatingSystem.IsWindows())
				File.SetUnixFileMode(temp, File.GetUnixFileMode(path));
			File.Move(temp, path, true);
			return new HexReplaceFileReport(path, items.Count, backup, null);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			try
			{
				File.Delete(temp);
			}
			catch (Exception inner) when (inner is IOException or UnauthorizedAccessException)
			{
			}
			return new HexReplaceFileReport(path, 0, null, $"{System.IO.Path.GetFileName(path)} could not be written ({ex.Message}).");
		}
	}
}
