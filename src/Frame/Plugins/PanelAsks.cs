using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using Is2l.Host;

namespace Isleep2late.Files.Services.Plugins;

public static class PanelAsks
{
	public static bool Fits(string name, IReadOnlyList<string> patterns) =>
		PluginHost2.ProofPlant == "panel-pick-unfiltered" || patterns.Count == 0 || patterns.Any(p => FileSystemName.MatchesSimpleExpression(p.Trim(), Path.GetFileName(name), true));

	public static IReadOnlyList<string> Endings(IReadOnlyList<string> patterns)
	{
		var ends = new List<string>();
		foreach (var pattern in patterns.Select(p => p.Trim()))
		{
			if (pattern.Length < 3 || !pattern.StartsWith("*.", StringComparison.Ordinal) || pattern.AsSpan(2).IndexOfAny('*', '?', '.') >= 0)
				return [];
			if (!ends.Contains(pattern[1..], StringComparer.OrdinalIgnoreCase))
				ends.Add(pattern[1..]);
		}
		return ends;
	}

	public static IReadOnlyList<T> Taken<T>(IReadOnlyList<T> picked, Func<T, string> name, IReadOnlyList<string> patterns, bool many, out string? left)
	{
		var fit = picked.Where(p => Fits(name(p), patterns)).ToList();
		var others = picked.Where(p => !Fits(name(p), patterns)).Select(name).ToList();
		left = others.Count == 0 ? null : $"{string.Join(", ", others)} {(others.Count == 1 ? "is" : "are")} not of the kind asked for ({string.Join(", ", patterns)}) and {(others.Count == 1 ? "was" : "were")} left out.";
		return many || fit.Count <= 1 || PluginHost2.ProofPlant == "panel-pick-unfiltered" ? fit : fit.Take(1).ToList();
	}

	public static Uri? Link(string? address)
	{
		if (!Uri.TryCreate(address?.Trim(), UriKind.Absolute, out var link))
			return null;
		if (PluginHost2.ProofPlant == "panel-link-any")
			return link;
		return (link.Scheme == Uri.UriSchemeHttps || link.Scheme == Uri.UriSchemeHttp) && link.Host.Length > 0 ? link : null;
	}

	public static string? Folder(string? path)
	{
		if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
			return null;
		try
		{
			var full = Path.GetFullPath(path);
			return Directory.Exists(full) ? full : null;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
		{
			return null;
		}
	}

	public static string FileName(string? name)
	{
		var leaf = Path.GetFileName((name ?? "").Replace('\\', '/').TrimEnd('/'));
		foreach (var c in Path.GetInvalidFileNameChars())
			leaf = leaf.Replace(c, '_');
		leaf = leaf.Trim().TrimStart('.');
		return leaf.Length == 0 ? "file" : leaf;
	}

	public static int Chosen(IReadOnlyList<string> options, string? picked)
	{
		for (var i = 0; picked is not null && i < options.Count; i++)
			if (options[i] == picked)
				return i;
		return HostPanels.Closed;
	}
}
