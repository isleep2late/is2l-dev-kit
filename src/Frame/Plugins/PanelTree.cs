using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Is2l.Host;

namespace Isleep2late.Files.Services.Plugins;

public static class PanelTree
{
	public static IEnumerable<PanelNode> All(IEnumerable<PanelNode> tree) => tree.SelectMany(n => All(n.Children).Prepend(n));

	public static PanelNode? Find(IEnumerable<PanelNode> tree, string id) => All(tree).FirstOrDefault(n => n.Id == id);

	public static string? Problem(IReadOnlyList<PanelNode> tree)
	{
		var seen = new HashSet<string>(StringComparer.Ordinal);
		foreach (var node in All(tree))
		{
			if (string.IsNullOrWhiteSpace(node.Id))
				return $"a {node.Kind} node (\"{node.Text}\") has no id";
			if (!seen.Add(node.Id))
				return $"the id {node.Id} is used twice";
		}
		return null;
	}

	public static bool SameSelf(PanelNode a, PanelNode b) =>
		ReferenceEquals(a, b) || (a with { Children = b.Children, Choices = b.Choices }) == b && a.Choices.SequenceEqual(b.Choices, StringComparer.Ordinal);

	public static bool Same(IReadOnlyList<PanelNode> a, IReadOnlyList<PanelNode> b) =>
		ReferenceEquals(a, b) || a.Count == b.Count && a.Zip(b).All(p => SameSelf(p.First, p.Second) && Same(p.First.Children, p.Second.Children));

	public static string Print(IReadOnlyList<PanelNode> tree)
	{
		var text = new StringBuilder();
		Print(text, tree, 0);
		return text.ToString();
	}

	private static void Print(StringBuilder text, IReadOnlyList<PanelNode> tree, int depth)
	{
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
			text.Append('\n');
			Print(text, n.Children, depth + 1);
		}
	}

	private static string Line(string text) => text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);
}

public abstract class PanelDrawer<TView> where TView : class
{
	private sealed class Held(PanelNode node, TView view)
	{
		public PanelNode Node = node;
		public readonly TView View = view;
		public readonly List<Held> Children = [];
		public bool Touched;
	}

	private readonly List<Held> roots = [];
	private readonly Dictionary<string, Held> byId = new(StringComparer.Ordinal);
	private int setting;

	public Action<PanelAct>? Act { get; set; }

	public bool Setting => setting > 0;

	public int Made { get; private set; }

	public int Changes { get; private set; }

	protected abstract TView Make(PanelNode node);

	protected abstract void Set(TView view, PanelNode node, PanelNode? was);

	protected abstract void Insert(TView? parent, int index, TView child);

	protected abstract void Remove(TView? parent, TView child);

	protected virtual void Arrange(TView parent, PanelNode node)
	{
	}

	public static bool HasChildren(PanelNodeKind kind) => kind is PanelNodeKind.Group or PanelNodeKind.Card or PanelNodeKind.Row or PanelNodeKind.Wrap or PanelNodeKind.Fold;

	public static bool Known(PanelNodeKind kind) => Enum.IsDefined(kind);

	public TView? ViewOf(string id) => byId.TryGetValue(id, out var held) ? held.View : null;

	public void Touch(string id)
	{
		if (byId.TryGetValue(id, out var held))
			held.Touched = true;
	}

	public void Said(PanelAct act)
	{
		if (Setting && PluginHost2.ProofPlant != "panel-self-firing")
			return;
		Touch(act.Id);
		Act?.Invoke(act);
	}

	public void Draw(IReadOnlyList<PanelNode> tree)
	{
		setting++;
		try
		{
			if (PluginHost2.ProofPlant == "panel-rebuild-all")
				Update(null, null, roots, []);
			Update(null, null, roots, tree);
		}
		finally
		{
			setting--;
		}
	}

	private bool Update(TView? parent, PanelNode? parentNode, List<Held> held, IReadOnlyList<PanelNode> want)
	{
		var moved = false;
		var wanted = want.ToDictionary(n => n.Id, StringComparer.Ordinal);
		for (var i = held.Count - 1; i >= 0; i--)
		{
			var h = held[i];
			if (wanted.TryGetValue(h.Node.Id, out var next) && next.Kind == h.Node.Kind)
				continue;
			Remove(parent, h.View);
			held.RemoveAt(i);
			Forget(h);
			Changes++;
			moved = true;
		}
		for (var i = 0; i < want.Count; i++)
		{
			var node = want[i];
			var at = held.FindIndex(i, h => h.Node.Id == node.Id);
			if (at < 0)
			{
				var made = new Held(node, Make(node));
				Made++;
				Changes++;
				byId[node.Id] = made;
				Set(made.View, node, null);
				if (HasChildren(node.Kind) && Update(made.View, node, made.Children, node.Children))
					Arrange(made.View, node);
				held.Insert(i, made);
				Insert(parent, i, made.View);
				moved = true;
				continue;
			}
			var had = held[at];
			if (at != i)
			{
				Remove(parent, had.View);
				Insert(parent, i, had.View);
				held.RemoveAt(at);
				held.Insert(i, had);
				Changes++;
				moved = true;
			}
			var was = had.Node;
			had.Node = node;
			if (had.Touched || !PanelTree.SameSelf(was, node))
			{
				had.Touched = false;
				Set(had.View, node, was);
				Changes++;
				moved |= was.Weight != node.Weight;
			}
			if (HasChildren(node.Kind) && Update(had.View, node, had.Children, node.Children))
				Arrange(had.View, node);
		}
		return moved;
	}

	private void Forget(Held held)
	{
		if (byId.TryGetValue(held.Node.Id, out var now) && ReferenceEquals(now, held))
			byId.Remove(held.Node.Id);
		foreach (var child in held.Children)
			Forget(child);
	}
}
