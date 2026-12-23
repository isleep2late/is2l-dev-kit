using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Is2l.Host;
using Isleep2late.Files.Services.Plugins;

namespace Isleep2late.Files.FrameProof;

internal static partial class PanelProof
{
	private static string Earlier(IReadOnlyList<PanelNode> tree)
	{
		var text = new StringBuilder();
		Earlier(text, tree, 0);
		return text.ToString();
	}

	private static void Earlier(StringBuilder text, IReadOnlyList<PanelNode> tree, int depth)
	{
		static string Number(double value) => value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
		static string Line(string text) => text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);
		foreach (var n in tree)
		{
			text.Append('\t', depth).Append(n.Kind).Append(' ').Append(n.Id);
			if (n.Text.Length > 0)
				text.Append(" \"").Append(Line(n.Text)).Append('"');
			if (n.Kind is PanelNodeKind.Switch or PanelNodeKind.Check or PanelNodeKind.Fold)
				text.Append(n.On ? " on" : " off");
			if (n.Kind == PanelNodeKind.Picker)
				text.Append(" [").Append(string.Join(" | ", n.Choices.Select((c, i) => (i == n.Index ? "*" : "") + Line(c)))).Append(']');
			if (n.Value is { } value)
				text.Append(" value \"").Append(Line(value)).Append('"');
			if (n.Part is { } part)
				text.Append(" part ").Append(part.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
			if (!n.Enabled)
				text.Append(" disabled");
			if (n.Ink != PanelInk.Text)
				text.Append(' ').Append(n.Ink);
			if (n.Role != PanelRole.Plain)
				text.Append(' ').Append(n.Role);
			if (n.Tip is { } tip)
				text.Append(" tip \"").Append(Line(tip)).Append('"');
			if (n.Landmark)
				text.Append(" landmark");
			if (n.Mono)
				text.Append(" mono");
			if (n.MinWidth > 0)
				text.Append(" least ").Append(Number(n.MinWidth));
			if (n.Input != PanelInput.Text)
				text.Append(' ').Append(n.Input);
			if (n.Min is { } min)
				text.Append(" min ").Append(Number(min));
			if (n.Max is { } max)
				text.Append(" max ").Append(Number(max));
			if (n.Step is { } step)
				text.Append(" step ").Append(Number(step));
			if (n.MaxLength > 0)
				text.Append(" length ").Append(n.MaxLength);
			if (n.Lines > 0)
				text.Append(" lines ").Append(n.Lines);
			if (n.LiveAfter is { } live)
				text.Append(" live ").Append(live);
			if (n.Search)
				text.Append(" search");
			if (n.FillOnOpen)
				text.Append(" fills");
			if (n.Follow)
				text.Append(" follow");
			if (PanelRows.Has(n.Kind) && n.Selectable)
				text.Append(" choosable");
			text.Append('\n');
			if (n.Columns.Count > 0)
				text.Append('\t', depth + 1).Append("columns ").Append(string.Join(" | ", n.Columns.Select(c => Line(c.Text) + (c.Weight > 0 ? " weight " + Number(c.Weight) : "") + (c.AtEnd ? " end" : "")))).Append('\n');
			foreach (var row in n.Rows)
				text.Append('\t', depth + 1).Append("row ").Append(row.Id).Append(' ').Append(string.Join(" | ", row.Cells.Select(c => "\"" + Line(c.Text) + "\"" + (c.Ink == PanelInk.Text ? "" : " " + c.Ink) + (c.Bold ? " bold" : "")))).Append('\n');
			if (n.Children.Count > 0)
				Earlier(text, n.Children, depth + 1);
		}
	}

	private static List<PanelNode> Grown(Random random, int depth, ref int next)
	{
		var nodes = new List<PanelNode>();
		var count = random.Next(1, 5);
		for (var i = 0; i < count; i++)
		{
			var kind = (PanelNodeKind) random.Next((int) PanelNodeKind.Panes + 1);
			var rows = PanelRows.Has(kind) ? Enumerable.Range(0, random.Next(4)).Select(r => new PanelLine("r" + r, [new PanelCell("cell \\ \n" + r) { Ink = (PanelInk) random.Next(6), Bold = random.Next(2) == 0 }, new PanelCell("b")])).ToList() : [];
			nodes.Add(new("n" + next++, kind)
			{
				Text = random.Next(3) == 0 ? "" : "text \\ \n" + random.Next(100),
				Tip = random.Next(4) == 0 ? "a tip" : null,
				Ink = (PanelInk) random.Next(6),
				Size = (PanelTextSize) random.Next(5),
				Role = (PanelRole) random.Next(4),
				Bold = random.Next(2) == 0,
				Selectable = random.Next(2) == 0,
				Enabled = random.Next(3) > 0,
				Overlaps = random.Next(2) == 0,
				On = random.Next(2) == 0,
				Index = random.Next(-1, 4),
				Part = random.Next(3) == 0 ? random.NextDouble() : null,
				Value = random.Next(3) == 0 ? "a \n value" : null,
				Hint = random.Next(3) == 0 ? "a hint" : null,
				Revision = random.Next(3),
				Weight = random.Next(3),
				Landmark = random.Next(4) == 0,
				Mono = random.Next(4) == 0,
				MinWidth = random.Next(4) == 0 ? random.Next(1, 400) + 0.5 : 0,
				Input = (PanelInput) random.Next(4),
				MaxLength = random.Next(4) == 0 ? random.Next(1, 40) : 0,
				Min = random.Next(4) == 0 ? random.Next(-9, 9) : null,
				Max = random.Next(4) == 0 ? random.Next(10, 99) + 0.25 : null,
				Step = random.Next(4) == 0 ? 0.5 : null,
				Lines = random.Next(4) == 0 ? random.Next(1, 9) : 0,
				LiveAfter = random.Next(4) == 0 ? random.Next(0, 900) : null,
				Search = random.Next(4) == 0,
				FillOnOpen = random.Next(4) == 0,
				Follow = random.Next(4) == 0,
				Rows = rows,
				Columns = kind == PanelNodeKind.Table ? [new PanelColumn("A \\ col") { Weight = random.Next(3), AtEnd = random.Next(2) == 0 }, new PanelColumn("B")] : [],
				Choices = kind == PanelNodeKind.Picker ? ["one", "two", "th\\ree"] : [],
				Children = depth < 3 && random.Next(3) == 0 ? Grown(random, depth + 1, ref next) : [],
			});
		}
		return nodes;
	}
}
