using System;
using System.Collections.Generic;
using System.Linq;
using Is2l.Host;

namespace Isleep2late.Files.Services.Plugins;

public sealed class PanelRow(PanelLine line)
{
	public PanelLine Line { get; internal set; } = line;

	public object? View { get; set; }
}

public static class PanelRows
{
	public const int LongList = 200;

	public const int LongListLines = 20;

	public static bool Has(PanelNodeKind kind) => kind is PanelNodeKind.List or PanelNodeKind.Table;

	public static bool Same(PanelLine a, PanelLine b) => ReferenceEquals(a, b) || a.Id == b.Id && a.Cells.SequenceEqual(b.Cells);

	public static bool Same(IReadOnlyList<PanelLine> a, IReadOnlyList<PanelLine> b) => ReferenceEquals(a, b) || a.Count == b.Count && a.Zip(b).All(p => Same(p.First, p.Second));

	public static string? Problem(PanelNode node)
	{
		var seen = new HashSet<string>(StringComparer.Ordinal);
		foreach (var row in node.Rows)
		{
			if (string.IsNullOrWhiteSpace(row.Id))
				return $"a row of {node.Id} has no id";
			if (!seen.Add(row.Id))
				return $"the row id {row.Id} is used twice in {node.Id}";
		}
		return null;
	}

	public static int Limit(PanelNode node) => node.Lines > 0 ? node.Lines : node.Rows.Count > LongList ? LongListLines : 0;

	public static int Chosen(PanelNode node) => At(node, node.Value);

	public static int At(PanelNode node, string? row)
	{
		if (row is { } id)
			for (var i = 0; i < node.Rows.Count; i++)
				if (node.Rows[i].Id == id)
					return i;
		return -1;
	}

	public static bool AtEnd(double offset, double viewport, double extent) => offset + viewport >= extent - 4;

	public static (int First, int Count) Window(int rows, bool follow, int most) => rows <= most ? (0, rows) : follow ? (rows - most, most) : (0, most);

	public static IReadOnlyList<string> Longest(PanelNode node, int column, int most) =>
		node.Rows.Where(r => column < r.Cells.Count).Select(r => r.Cells[column].Text).Distinct(StringComparer.Ordinal).OrderByDescending(t => t.Length).Take(most).ToList();

	public static void Sync(IList<PanelRow> shown, IReadOnlyList<PanelLine> want, Action<PanelRow> changed)
	{
		if (PluginHost2.ProofPlant == "panel-rows-remade")
			shown.Clear();
		var wanted = want.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
		for (var i = shown.Count - 1; i >= 0; i--)
			if (!wanted.Contains(shown[i].Line.Id))
				shown.RemoveAt(i);
		for (var i = 0; i < want.Count; i++)
		{
			if (i < shown.Count && shown[i].Line.Id == want[i].Id)
			{
				Change(shown[i], want[i], changed);
				continue;
			}
			PanelRow? had = null;
			for (var at = i + 1; at < shown.Count && had is null; at++)
			{
				if (shown[at].Line.Id != want[i].Id)
					continue;
				had = shown[at];
				shown.RemoveAt(at);
			}
			shown.Insert(i, had ?? new PanelRow(want[i]));
			Change(shown[i], want[i], changed);
		}
	}

	private static void Change(PanelRow row, PanelLine line, Action<PanelRow> changed)
	{
		if (Same(row.Line, line))
			return;
		row.Line = line;
		changed(row);
	}
}
