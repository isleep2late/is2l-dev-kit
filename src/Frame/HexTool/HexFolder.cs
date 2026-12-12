using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Isleep2late.Files.Services.HexTool;

public sealed record HexFolderOptions(string Root)
{
	public string Include { get; init; } = "";

	public string Exclude { get; init; } = "";

	public bool Recursive { get; init; } = true;

	public int MaxHitsPerFile { get; init; } = 1000;

	public int MaxHitsTotal { get; init; } = 10000;

	public int MaxFiles { get; init; } = 200000;
}

public sealed record HexFileHits(string Path, string RelativePath, IReadOnlyList<HexMatch> Hits, bool Truncated);

public sealed record HexFolderResult(IReadOnlyList<HexFileHits> Files, int FilesSearched, long BytesSearched, int Hits, bool Truncated, IReadOnlyList<string> Skipped, int OwnCopies = 0);

public sealed class HexGlob
{
	private readonly List<(Regex Regex, bool WholePath)> patterns = [];

	public HexGlob(string list)
	{
		foreach (var raw in list.Split(new[] { ';', ',', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
		{
			var pattern = raw.Replace('\\', '/').TrimStart('/');
			if (pattern.StartsWith("./", StringComparison.Ordinal))
				pattern = pattern[2..];
			if (pattern.Length == 0)
				continue;
			patterns.Add((new Regex(ToRegex(pattern), RegexOptions.CultureInvariant | RegexOptions.IgnoreCase), pattern.Contains('/')));
		}
	}

	public bool IsEmpty => patterns.Count == 0;

	private static string ToRegex(string pattern)
	{
		var sb = new StringBuilder("^");
		for (var i = 0; i < pattern.Length; i++)
		{
			var c = pattern[i];
			if (c == '*' && i + 1 < pattern.Length && pattern[i + 1] == '*')
			{
				i++;
				if (i + 1 < pattern.Length && pattern[i + 1] == '/')
				{
					i++;
					sb.Append("(?:.*/)?");
				}
				else
					sb.Append(".*");
			}
			else if (c == '*')
				sb.Append("[^/]*");
			else if (c == '?')
				sb.Append("[^/]");
			else
				sb.Append(Regex.Escape(c.ToString()));
		}
		return sb.Append('$').ToString();
	}

	public bool MatchesFile(string relativePath)
	{
		var name = relativePath[(relativePath.LastIndexOf('/') + 1)..];
		return patterns.Any(p => p.Regex.IsMatch(p.WholePath ? relativePath : name));
	}

	public bool MatchesAnyPart(string relativePath)
	{
		foreach (var (regex, wholePath) in patterns)
		{
			if (wholePath)
			{
				if (regex.IsMatch(relativePath))
					return true;
				continue;
			}
			foreach (var part in relativePath.Split('/'))
			{
				if (regex.IsMatch(part))
					return true;
			}
		}
		return false;
	}
}

public static class HexFolder
{
	private static readonly Regex OwnCopy = new(@"(?:\.bak(?:\.[0-9]+)?|\.tmp-[0-9a-f]{32})$", RegexOptions.CultureInvariant);

	public static bool IsOwnCopy(string name) => OwnCopy.IsMatch(name);

	public static string OwnCopiesSentence(int count) =>
		count == 0 ? "" : $" {count} backup or unfinished cop{(count == 1 ? "y" : "ies")} this tool made (.bak, .bak.N, .tmp-) {(count == 1 ? "was" : "were")} left out; a folder search never reads or rewrites them.";

	public static IEnumerable<(string Path, string Relative)> Files(HexFolderOptions options, List<string> skipped, CancellationToken cancel = default, List<string>? ownCopies = null)
	{
		var include = new HexGlob(options.Include);
		var exclude = new HexGlob(options.Exclude);
		var root = Path.GetFullPath(options.Root);
		var stack = new Stack<(string Dir, string Relative)>();
		stack.Push((root, ""));
		var listed = 0;
		while (stack.Count > 0)
		{
			cancel.ThrowIfCancellationRequested();
			var (dir, rel) = stack.Pop();
			List<string> files;
			List<string> dirs;
			try
			{
				files = Directory.EnumerateFiles(dir).OrderBy(f => f, StringComparer.Ordinal).ToList();
				dirs = options.Recursive ? Directory.EnumerateDirectories(dir).OrderByDescending(d => d, StringComparer.Ordinal).ToList() : [];
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				skipped.Add($"{(rel.Length == 0 ? "." : rel)}: the folder could not be read ({ex.Message})");
				continue;
			}
			foreach (var file in files)
			{
				var relative = rel.Length == 0 ? Path.GetFileName(file) : rel + "/" + Path.GetFileName(file);
				if (!include.IsEmpty && !include.MatchesFile(relative))
					continue;
				if (exclude.MatchesAnyPart(relative))
					continue;
				if (IsOwnCopy(Path.GetFileName(file)))
				{
					ownCopies?.Add(relative);
					continue;
				}
				if (HexPaths.IsLink(file))
				{
					skipped.Add($"{relative}: a link to another file, not followed");
					continue;
				}
				if (++listed > options.MaxFiles)
				{
					skipped.Add($"more than {options.MaxFiles} files; the rest were left out");
					yield break;
				}
				yield return (file, relative);
			}
			foreach (var sub in dirs)
			{
				var relative = rel.Length == 0 ? Path.GetFileName(sub) : rel + "/" + Path.GetFileName(sub);
				if (exclude.MatchesAnyPart(relative))
					continue;
				FileAttributes attributes;
				try
				{
					attributes = File.GetAttributes(sub);
				}
				catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
				{
					skipped.Add($"{relative}: the folder could not be read ({ex.Message})");
					continue;
				}
				if ((attributes & FileAttributes.ReparsePoint) != 0)
				{
					skipped.Add($"{relative}: a link to another folder, not followed");
					continue;
				}
				stack.Push((sub, relative));
			}
		}
	}

	public static HexFolderResult Search(HexFolderOptions options, HexMatcher matcher, CancellationToken cancel = default, Action<string, int>? progress = null)
	{
		var skipped = new List<string>();
		var results = new List<HexFileHits>();
		var searched = 0;
		long bytes = 0;
		var total = 0;
		var truncated = false;
		var ownCopies = new List<string>();
		foreach (var (path, relative) in Files(options, skipped, cancel, ownCopies))
		{
			cancel.ThrowIfCancellationRequested();
			progress?.Invoke(relative, searched);
			var hits = new List<HexMatch>();
			var cut = false;
			try
			{
				if (!HexPaths.IsPlainFile(path))
				{
					skipped.Add($"{relative}: a pipe, a socket or a device, not read");
					continue;
				}
				using var source = new HexFileSource(path);
				foreach (var hit in matcher.Find(source, cancel))
				{
					if (hits.Count >= options.MaxHitsPerFile || total + hits.Count >= options.MaxHitsTotal)
					{
						cut = true;
						break;
					}
					hits.Add(hit);
				}
				bytes += source.Length;
				searched++;
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				skipped.Add($"{relative}: could not be read ({ex.Message})");
				continue;
			}
			catch (RegexMatchTimeoutException)
			{
				skipped.Add($"{relative}: the regular expression took too long on this file");
				continue;
			}
			if (hits.Count > 0)
				results.Add(new HexFileHits(path, relative, hits, cut));
			total += hits.Count;
			truncated |= cut;
			if (total >= options.MaxHitsTotal)
			{
				truncated = true;
				break;
			}
		}
		return new HexFolderResult(results, searched, bytes, total, truncated, skipped, ownCopies.Count);
	}
}
