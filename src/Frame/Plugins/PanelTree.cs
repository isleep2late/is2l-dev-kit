using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Is2l.Host;

namespace Isleep2late.Files.Services.Plugins;

public static class PanelTree
{
	public const int Deepest = 32;

	private static IEnumerable<(PanelNode Node, int Depth)> Walk(IEnumerable<PanelNode> tree, Func<PanelNode, bool>? into = null)
	{
		var met = new HashSet<object>(ReferenceEqualityComparer.Instance) { tree };
		var open = new Stack<IEnumerator<PanelNode>>([tree.GetEnumerator()]);
		while (open.TryPeek(out var level))
		{
			if (!level.MoveNext())
			{
				open.Pop();
				continue;
			}
			var node = level.Current;
			yield return (node, open.Count - 1);
			if (open.Count < Deepest && node.Children.Count > 0 && into?.Invoke(node) != false && met.Add(node.Children))
				open.Push(node.Children.GetEnumerator());
		}
	}

	private static List<PanelNode> PathTo(IEnumerable<PanelNode> tree, string id)
	{
		var path = new List<PanelNode>();
		foreach (var (node, depth) in Walk(tree))
		{
			path.RemoveRange(depth, path.Count - depth);
			path.Add(node);
			if (node.Id == id)
				return path;
		}
		return [];
	}

	public static IEnumerable<PanelNode> All(IEnumerable<PanelNode> tree) => Walk(tree).Select(at => at.Node);

	private sealed class Taking
	{
		private readonly HashSet<string> ids = new(StringComparer.Ordinal);
		private readonly Dictionary<object, Array> copies = new(ReferenceEqualityComparer.Instance);

		public string? Problem { get; private set; }

		public PanelNode[] Nodes(IReadOnlyList<PanelNode> from, int depth)
		{
			var taken = new List<PanelNode>();
			foreach (var node in from)
			{
				Problem ??= Wrong(node, depth);
				if (Problem is not null)
					break;
				if (depth <= Deepest)
					taken.Add(Own(node, depth));
			}
			return taken.ToArray();
		}

		private string? Wrong(PanelNode node, int depth) =>
			PluginHost2.ProofPlant == "panel-tree-unchecked" ? null
			: string.IsNullOrWhiteSpace(node.Id) ? $"a {node.Kind} node (\"{node.Text}\") has no id"
			: !ids.Add(node.Id) ? $"the id {node.Id} is used twice"
			: depth > Deepest ? $"{node.Id} is more than {Deepest} levels deep"
			: Endless(node) is { } size ? $"the {size} of {node.Id} is no number a view can have"
			: null;

		private static string? Endless(PanelNode node) =>
			PluginHost2.ProofPlant == "panel-size-unchecked" ? null
			: !double.IsFinite(node.Width) ? "width"
			: !double.IsFinite(node.Height) ? "height"
			: !double.IsFinite(node.MinWidth) ? "least width"
			: !double.IsFinite(node.Weight) ? "weight"
			: null;

		private PanelNode Own(PanelNode node, int depth)
		{
			if (PluginHost2.ProofPlant == "panel-empty-shared" ? node.Children.Count + node.Choices.Count + node.Rows.Count + node.Columns.Count == 0 : None(node.Children) && None(node.Choices) && None(node.Rows) && None(node.Columns))
				return node;
			var own = node with { Choices = Copy(node.Choices), Columns = Copy(node.Columns), Rows = Copy(node.Rows, row => row with { Cells = row.Cells.ToArray() }) };
			Problem ??= PanelRows.Problem(own);
			if (own.Columns.Any(c => !double.IsFinite(c.Weight)) && PluginHost2.ProofPlant != "panel-size-unchecked")
				Problem ??= $"the weight of a column of {node.Id} is no number a view can have";
			return own with { Children = Nodes(node.Children, depth + 1) };
		}

		private static bool None<T>(IReadOnlyList<T> list) => list is T[] { Length: 0 };

		private IReadOnlyList<T> Copy<T>(IReadOnlyList<T> from, Func<T, T>? each = null)
		{
			if (from.Count == 0)
				return [];
			if (!copies.TryGetValue(from, out var copy))
				copies[from] = copy = (each is null ? from : from.Select(each)).ToArray();
			return (T[]) copy;
		}
	}

	public static IReadOnlyList<PanelNode> Taken(IReadOnlyList<PanelNode> tree, out string? problem)
	{
		var taking = new Taking();
		var taken = taking.Nodes(tree, 1);
		problem = taking.Problem;
		return PluginHost2.ProofPlant == "panel-lists-shared" ? tree : taken;
	}

	public static IReadOnlyList<PanelNode> Taken(IReadOnlyList<PanelNode> tree) => Taken(tree, out _);

	public static string? Problem(IReadOnlyList<PanelNode> tree)
	{
		Taken(tree, out var problem);
		return problem;
	}

	public static IReadOnlyList<PanelNode> Marks(IEnumerable<PanelNode> tree) => Walk(tree, n => !PanelLook.Marked(n)).Select(at => at.Node).Where(PanelLook.Marked).ToList();

	public static string? Shown(IEnumerable<PanelNode> tree, string id) =>
		PathTo(tree, id) is { Count: > 0 } path ? path.SkipLast(1).FirstOrDefault(n => n is { Kind: PanelNodeKind.Fold, On: false } && PluginHost2.ProofPlant != "panel-scroll-hidden")?.Id ?? id : null;

	public static bool Usable(IEnumerable<PanelNode> tree, string id) =>
		PathTo(tree, id) is { Count: > 0 } path && (PluginHost2.ProofPlant == "panel-group-ignored" ? path[^1].Enabled : path.All(n => n.Enabled));

	public static bool Typed(PanelActKind kind) => kind is PanelActKind.Commit or PanelActKind.Edit;

	public static bool SameView(PanelNode a, PanelNode b) =>
		a.Kind == b.Kind && Finds(a) == Finds(b) && (a.Kind != PanelNodeKind.Text || a.Selectable == b.Selectable) && (a.Kind != PanelNodeKind.Entry || a.Lines > 1 == b.Lines > 1 && a.Step is null == b.Step is null)
		&& PanelLook.Framed(a) == PanelLook.Framed(b)
		&& (a.Kind != PanelNodeKind.Native || a.Value == b.Value || PluginHost2.ProofPlant == "panel-native-kept");

	public static bool Finds(PanelNode node) => node.Kind == PanelNodeKind.Picker && (node.Search || node.FillOnOpen);

	public static int Chosen(PanelNode picker)
	{
		if (picker.Value is not { } text)
			return picker.Index < picker.Choices.Count ? picker.Index : -1;
		if (picker.Index >= 0 && picker.Index < picker.Choices.Count && picker.Choices[picker.Index] == text)
			return picker.Index;
		for (var i = 0; i < picker.Choices.Count; i++)
			if (picker.Choices[i] == text)
				return i;
		return -1;
	}

	public static string? Unlisted(PanelNode picker) => Chosen(picker) < 0 && !string.IsNullOrEmpty(picker.Value) ? picker.Value : picker.Hint;

	public static int Now(IReadOnlyList<string> shown, int index, IReadOnlyList<string> now)
	{
		if (index < 0 || index >= shown.Count)
			return -1;
		if (ReferenceEquals(shown, now) || index < now.Count && now[index] == shown[index])
			return index;
		var before = 0;
		for (var i = 0; i < index; i++)
			if (shown[i] == shown[index])
				before++;
		var last = -1;
		for (var i = 0; i < now.Count && before >= 0; i++)
			if (now[i] == shown[index])
			{
				last = i;
				before--;
			}
		return last;
	}

	public static PanelAct? Placed(PanelAct act, PanelNode was, PanelNode now)
	{
		if (act.Kind != PanelActKind.Choose || PluginHost2.ProofPlant == "panel-row-old-place")
			return act;
		if (PanelRows.Has(now.Kind))
			return act.Text is null ? act : PanelRows.At(now, act.Text) is >= 0 and var row ? act with { Index = row } : null;
		if (was.Kind != now.Kind || act.Index < 0 || act.Index >= was.Choices.Count || SameChoices(was, now))
			return act;
		return Now(was.Choices, act.Index, now.Choices) is >= 0 and var choice ? act with { Index = choice, Text = now.Choices[choice] } : null;
	}

	public static IReadOnlyList<int> Matching(IReadOnlyList<string> choices, string query)
	{
		const System.Globalization.CompareOptions Loose = System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace;
		var compare = System.Globalization.CultureInfo.InvariantCulture.CompareInfo;
		var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		var all = Enumerable.Range(0, choices.Count);
		return words.Length == 0 ? all.ToList() : all.Where(i => words.All(w => compare.IndexOf(choices[i], w, Loose) >= 0)).OrderBy(i => compare.IsPrefix(choices[i], query.Trim(), Loose) ? 0 : 1).ToList();
	}

	public static bool WheelTurnsPicker(bool open) => open || PluginHost2.ProofPlant == "panel-wheel-chooses";

	public static PanelNode? Find(IEnumerable<PanelNode> tree, string id) => All(tree).FirstOrDefault(n => n.Id == id);

	public static bool SameSelf(PanelNode a, PanelNode b) =>
		ReferenceEquals(a, b) || (a with { Children = b.Children, Choices = b.Choices, Rows = b.Rows, Columns = b.Columns }) == b && SameChoices(a, b) && PanelRows.Same(a.Rows, b.Rows) && a.Columns.SequenceEqual(b.Columns);

	public static bool SameChoices(PanelNode a, PanelNode b) => ReferenceEquals(a.Choices, b.Choices) || a.Choices.SequenceEqual(b.Choices, StringComparer.Ordinal);

	public static bool Same(IReadOnlyList<PanelNode> a, IReadOnlyList<PanelNode> b)
	{
		if (ReferenceEquals(a, b))
			return true;
		using var first = Walk(a).GetEnumerator();
		using var second = Walk(b).GetEnumerator();
		while (first.MoveNext())
			if (!second.MoveNext() || first.Current.Depth != second.Current.Depth || !SameSelf(first.Current.Node, second.Current.Node))
				return false;
		return !second.MoveNext();
	}

	public static string Print(IReadOnlyList<PanelNode> tree)
	{
		var text = new StringBuilder();
		foreach (var (n, depth) in Walk(tree))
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
			Grown(text, n);
			text.Append('\n');
			Rows(text, n, depth + 1);
		}
		return text.ToString();
	}

	private static string Number(double value) => value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);

	private static void Grown(StringBuilder text, PanelNode n)
	{
		if (n.Landmark)
			text.Append(" landmark");
		if (n.Mono || PluginHost2.ProofPlant == "panel-print-grown")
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
		if (n.Width > 0 || PluginHost2.ProofPlant == "panel-print-wider")
			text.Append(" wide ").Append(Number(n.Width));
		if (n.Height > 0)
			text.Append(" high ").Append(Number(n.Height));
		if (n.Tone != PanelTone.Plain)
			text.Append(" tone ").Append(n.Tone);
		if (n.Chosen)
			text.Append(" chosen");
		if (n.Framed)
			text.Append(" framed");
		if (n.Subtitle is { } under)
			text.Append(" under \"").Append(Line(under)).Append('"');
	}

	private static void Rows(StringBuilder text, PanelNode n, int depth)
	{
		if (n.Columns.Count > 0)
			text.Append('\t', depth).Append("columns ").Append(string.Join(" | ", n.Columns.Select(c => Line(c.Text) + (c.Weight > 0 ? " weight " + Number(c.Weight) : "") + (c.AtEnd ? " end" : "")))).Append('\n');
		foreach (var row in n.Rows)
			text.Append('\t', depth).Append("row ").Append(row.Id).Append(' ').Append(string.Join(" | ", row.Cells.Select(c => "\"" + Line(c.Text) + "\"" + (c.Ink == PanelInk.Text ? "" : " " + c.Ink) + (c.Bold ? " bold" : "")))).Append('\n');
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

	private sealed class Typing
	{
		public PanelNode Node = null!;
		public string Text = "";
		public string Committed = "";
		public string? Edited;
		public int Turn;
		public bool Missed;
		public bool Owed;
	}

	private sealed class Picking
	{
		public PanelNode Node = null!;
		public IReadOnlyList<string> Shown = [];
		public bool Open;
		public bool Asked;
		public bool Waits;
	}

	private readonly List<Held> roots = [];
	private readonly Dictionary<string, Picking> picking = new(StringComparer.Ordinal);
	private readonly Dictionary<string, Typing> typing = new(StringComparer.Ordinal);
	private long leftAt = long.MinValue / 2;
	private readonly Dictionary<string, Held> byId = new(StringComparer.Ordinal);
	private readonly Dictionary<string, (string Key, byte[]? Pixels)> pictured = new(StringComparer.Ordinal);
	private readonly HashSet<string> sought = new(StringComparer.Ordinal);
	private readonly Dictionary<string, (string Name, bool Held)> secret = new(StringComparer.Ordinal);
	private readonly HashSet<string> pressed = new(StringComparer.Ordinal);
	private readonly List<string> lifted = [];
	private readonly Dictionary<TView, (string Name, object Control)> native = new(ReferenceEqualityComparer.Instance);
	private int drawing;
	private int setting;

	public Action<PanelAct>? Act { get; set; }

	public Func<PanelNode, bool>? Keeps { get; set; }

	public Action<string>? Log { get; set; }

	public bool Safely(string id, Action work)
	{
		try
		{
			work();
			return true;
		}
		catch (Exception ex) when (PluginHost2.ProofPlant != "panel-entry-unguarded")
		{
			Log?.Invoke($"the entry {id} could not take a key or a text ({ex.GetType().Name}: {PluginStore.Reason(ex.Message)})");
			return false;
		}
	}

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

	protected virtual void Put(TView view, string text)
	{
	}

	protected virtual void Put(TView view, string text, int caret) => Put(view, text);

	protected virtual void Fill(TView view, PanelNode node)
	{
	}

	protected virtual void Pictured(TView view, PanelNode node, byte[]? pixels, bool fresh)
	{
	}

	public IPanelPictures? Pictures { get; set; }

	private byte[]? Pixels(string key, bool again = false)
	{
		if (key.Length == 0 || Pictures is not { } from)
			return null;
		try
		{
			return from.Find(key);
		}
		catch (Exception ex)
		{
			if (!again)
				Log?.Invoke($"the picture {key} could not be found ({ex.GetType().Name}: {PluginStore.Reason(ex.Message)})");
			return null;
		}
	}

	protected void SetPicture(TView view, PanelNode node, PanelNode? was)
	{
		var key = node.Value ?? "";
		var pixels = Pixels(key);
		var fresh = was is null || !pictured.TryGetValue(node.Id, out var had) || had.Key != key || !ReferenceEquals(had.Pixels, pixels);
		pictured[node.Id] = (key, pixels);
		sought.Add(node.Id);
		Pictured(view, node, pixels, fresh);
	}

	public void Arrived(string key)
	{
		if (PluginHost2.ProofPlant == "panel-picture-stale")
			return;
		foreach (var (id, had) in pictured.Where(p => p.Value.Key == key).ToList())
		{
			if (!byId.TryGetValue(id, out var held) || Pixels(key) is var pixels && ReferenceEquals(pixels, had.Pixels))
				continue;
			pictured[id] = (key, pixels);
			Changes++;
			Pictured(held.View, held.Node, pixels, true);
		}
	}

	protected virtual void Secret(TView view, PanelNode node, bool held)
	{
	}

	protected virtual string? Take(TView view) => null;

	public IPanelSecrets? Secrets { get; set; }

	public bool KeepsSecrets => Secrets is not null;

	protected void SetSecret(TView view, PanelNode node, PanelNode? was)
	{
		var name = PanelSecrets.NameOf(node);
		var held = PanelSecrets.Has(Secrets, name, Log);
		secret[node.Id] = (name, held);
		Secret(view, node, held);
	}

	public void Keep(string id)
	{
		if (Setting || !secret.ContainsKey(id) || ViewOf(id) is not { } view || Take(view) is not { Length: > 0 } text)
			return;
		Kept(id, text);
	}

	public void Clear(string id)
	{
		if (Setting || !secret.ContainsKey(id))
			return;
		if (ViewOf(id) is { } view)
			Take(view);
		Kept(id, null);
	}

	private void Kept(string id, string? text)
	{
		var name = secret[id].Name;
		if (Secrets is not { } store)
			return;
		try
		{
			store.Set(name, text);
		}
		catch (Exception ex)
		{
			Log?.Invoke($"the secret {name} could not be {(text is null ? "cleared" : "kept")} ({ex.GetType().Name})");
			return;
		}
		if (PluginHost2.ProofPlant == "panel-secret-logged")
			Log?.Invoke($"the secret {name} is {text}");
		var held = PanelSecrets.Has(store, name, Log);
		secret[id] = (name, held);
		if (byId.TryGetValue(id, out var now))
		{
			setting++;
			try
			{
				Secret(now.View, now.Node, held);
			}
			finally
			{
				setting--;
			}
		}
		Said(new PanelAct(id, PanelActKind.Commit) { On = held, Text = PluginHost2.ProofPlant == "panel-secret-told" ? text : null });
	}

	private void KeepAll()
	{
		foreach (var id in secret.Keys.ToList())
			Keep(id);
	}

	private void Seen()
	{
		if (PluginHost2.ProofPlant != "panel-picture-once")
			foreach (var (id, had) in pictured.Where(p => p.Value.Pixels is null && p.Value.Key.Length > 0 && !sought.Contains(p.Key)).ToList())
			{
				if (!byId.TryGetValue(id, out var now) || Pixels(had.Key, true) is not { } pixels)
					continue;
				pictured[id] = (had.Key, pixels);
				Changes++;
				Pictured(now.View, now.Node, pixels, true);
			}
		sought.Clear();
		foreach (var (id, was) in secret.ToList())
		{
			if (!byId.TryGetValue(id, out var now) || PanelSecrets.Has(Secrets, was.Name, Log) is var held && held == was.Held)
				continue;
			secret[id] = (was.Name, held);
			Changes++;
			Secret(now.View, now.Node, held);
		}
	}

	protected void SetPicker(TView view, PanelNode node, PanelNode? was)
	{
		if (!picking.TryGetValue(node.Id, out var picker) || was is null)
			picking[node.Id] = picker = new Picking();
		picker.Node = node;
		if (picker.Open && PluginHost2.ProofPlant != "panel-picker-refilled")
		{
			if (!picker.Asked || PanelTree.SameChoices(was!, node))
			{
				picker.Waits = true;
				return;
			}
			picker.Asked = false;
		}
		Show(view, picker);
	}

	private void Show(TView view, Picking picker)
	{
		picker.Waits = false;
		picker.Shown = picker.Node.Choices;
		setting++;
		try
		{
			Fill(view, picker.Node);
		}
		finally
		{
			setting--;
		}
	}

	public void Opened(string id)
	{
		if (!picking.TryGetValue(id, out var picker) || picker.Open)
			return;
		picker.Open = true;
		if (!picker.Node.FillOnOpen)
			return;
		picker.Asked = true;
		Said(new PanelAct(id, PanelActKind.Open));
	}

	public void Closed(string id)
	{
		if (!picking.TryGetValue(id, out var picker) || !picker.Open)
			return;
		picker.Open = picker.Asked = false;
		if (picker.Waits && ViewOf(id) is { } view)
			Show(view, picker);
	}

	public void Chose(string id, int index, IReadOnlyList<string>? from = null)
	{
		if (Setting || !picking.TryGetValue(id, out var picker))
			return;
		var now = PanelTree.Now(PluginHost2.ProofPlant == "panel-choice-by-place" ? picker.Shown : from ?? picker.Shown, index, picker.Node.Choices);
		if (now >= 0)
			Said(new PanelAct(id, PanelActKind.Choose) { Index = now, Text = picker.Node.Choices[now] });
		else if (picker.Open)
			picker.Waits = true;
		else if (ViewOf(id) is { } view)
			Show(view, picker);
	}

	protected virtual void After(int milliseconds, Action work)
	{
	}

	protected virtual long Now => Environment.TickCount64;

	public int Action { get; private set; } = 1;

	public void NextAction() => Action++;

	public void Begin(int within)
	{
		if (Now - leftAt > within)
			NextAction();
	}

	protected void SetEntry(TView view, PanelNode node, PanelNode? was, bool focused)
	{
		if (!typing.TryGetValue(node.Id, out var entry) || was is null)
			typing[node.Id] = entry = new Typing();
		entry.Node = node;
		if (was is not null && was.Revision == node.Revision && was.Value != node.Value && Keeps?.Invoke(node) == true)
			return;
		if (was is null || was.Revision != node.Revision || !focused && (was.Value != node.Value || entry.Missed && entry.Text == entry.Committed))
			Give(view, entry);
		else if (was.Value != node.Value)
			entry.Missed = true;
	}

	private void Give(TView view, Typing entry)
	{
		entry.Committed = entry.Node.Value ?? "";
		entry.Missed = entry.Owed = false;
		entry.Edited = null;
		entry.Turn++;
		Write(view, entry, entry.Committed);
	}

	private void Write(TView? view, Typing entry, string text, int caret = -1)
	{
		entry.Text = text;
		if (view is null)
			return;
		setting++;
		try
		{
			if (caret < 0)
				Put(view, text);
			else
				Put(view, text, caret);
		}
		finally
		{
			setting--;
		}
	}

	public string? TypedIn(string id) => typing.TryGetValue(id, out var entry) ? entry.Text : null;

	public bool[]? Keys(string id, string text, int from, int to, string keys, bool composing) =>
		Setting || !typing.TryGetValue(id, out var entry) ? null : PanelInputs.Keys(entry.Node, text, from, to, keys, composing);

	public void Typed(string id, string text, bool placed = false)
	{
		if (Setting || !typing.TryGetValue(id, out var entry) || entry.Text == text)
			return;
		if ((!placed || PluginHost2.ProofPlant == "panel-entry-rewritten-inside") && PanelInputs.Shorter(entry.Node, entry.Text, text) is var (shorter, caret))
		{
			var before = entry.Text;
			Write(ViewOf(id), entry, shorter, caret);
			if (shorter == before)
				return;
		}
		else
		{
			entry.Text = text;
		}
		entry.Turn++;
		if (entry.Node.LiveAfter is { } wait)
			Then(id, entry, Math.Max(wait, PanelInputs.LeastDelay), () => Edit(id, entry));
	}

	private void Then(string id, Typing entry, int milliseconds, Action work)
	{
		var turn = ++entry.Turn;
		After(milliseconds, () =>
		{
			if (entry.Turn == turn && typing.TryGetValue(id, out var now) && ReferenceEquals(now, entry))
				work();
		});
	}

	private void Edit(string id, Typing entry)
	{
		if (entry.Text == (entry.Edited ?? entry.Committed) || PanelInputs.Fit(entry.Node, entry.Text) != entry.Text)
			return;
		entry.Edited = entry.Text;
		Said(new PanelAct(id, PanelActKind.Edit) { Text = entry.Text });
	}

	public bool Cancel(string id)
	{
		if (Setting || !typing.TryGetValue(id, out var entry) || entry.Text == entry.Committed && entry.Edited is null)
			return false;
		entry.Turn++;
		if (PluginHost2.ProofPlant != "panel-escape-keeps")
			Write(ViewOf(id), entry, entry.Committed);
		Edit(id, entry);
		entry.Edited = null;
		return true;
	}

	public void Nudge(string id, bool up)
	{
		if (Setting || !typing.TryGetValue(id, out var entry) || PanelInputs.Nudge(entry.Node, entry.Text, up) is var next && next == entry.Text)
			return;
		Write(ViewOf(id), entry, next);
		Then(id, entry, PanelInputs.NudgeDelay, () => Commit(id));
	}

	public void Commit(string id)
	{
		if (!typing.TryGetValue(id, out var entry) || entry.Text == entry.Committed && entry.Edited is null)
			return;
		if (Setting)
		{
			entry.Owed = true;
			return;
		}
		entry.Owed = false;
		if (PanelInputs.Fit(entry.Node, entry.Text) is not { } fit)
		{
			Cancel(id);
			return;
		}
		if (fit != entry.Text)
			Write(ViewOf(id), entry, fit);
		if (entry.Text == entry.Committed)
		{
			Edit(id, entry);
			entry.Edited = null;
			return;
		}
		entry.Turn++;
		entry.Edited = null;
		entry.Missed = false;
		entry.Committed = entry.Text;
		Said(new PanelAct(id, PanelActKind.Commit) { Text = entry.Text });
	}

	public void Left(string id)
	{
		if (!typing.TryGetValue(id, out var entry))
			return;
		if (Unsaid(entry))
		{
			leftAt = Now;
			Commit(id);
		}
		else if (entry.Missed && ViewOf(id) is { } view)
		{
			Give(view, entry);
		}
	}

	private void CommitAll()
	{
		foreach (var id in typing.Where(t => Unsaid(t.Value)).Select(t => t.Key).ToList())
			Commit(id);
	}

	private static bool Unsaid(Typing entry) => entry.Text != entry.Committed || entry.Edited is not null && PluginHost2.ProofPlant != "panel-deleted-text-back";

	public static bool HasChildren(PanelNodeKind kind) => kind is PanelNodeKind.Group or PanelNodeKind.Card or PanelNodeKind.Row or PanelNodeKind.Wrap or PanelNodeKind.Fold or PanelNodeKind.Panes;

	public static bool Known(PanelNodeKind kind) => Enum.IsDefined(kind);

	public TView? ViewOf(string id) => byId.TryGetValue(id, out var held) ? held.View : null;

	public void Touch(string id)
	{
		if (byId.TryGetValue(id, out var held))
			held.Touched = true;
	}

	protected virtual long Stamp => System.Diagnostics.Stopwatch.GetTimestamp();

	public IPanelNatives? Natives { get; set; }

	protected object? Native(TView view, PanelNode node)
	{
		if (Natives is not { } natives || node.Value is not { Length: > 0 } name)
			return null;
		try
		{
			if (!natives.Has(name) || natives.Make(name) is not { } made)
				return null;
			native[view] = (name, made);
			return made;
		}
		catch (Exception ex)
		{
			Log?.Invoke($"this app's own control {name} could not be made ({ex.GetType().Name}: {PluginStore.Reason(ex.Message)})");
			return null;
		}
	}

	protected virtual void Unplaced(TView view)
	{
	}

	private void Returned(TView view)
	{
		if (!native.Remove(view, out var gone))
			return;
		try
		{
			Unplaced(view);
			Natives?.Release(gone.Name, gone.Control);
		}
		catch (Exception ex)
		{
			Log?.Invoke($"this app's own control {gone.Name} failed when it was taken out ({ex.GetType().Name}: {PluginStore.Reason(ex.Message)})");
		}
	}

	public bool Pressed(string id)
	{
		if (Setting || !byId.ContainsKey(id) || !pressed.Add(id))
			return false;
		Said(new PanelAct(id, PanelActKind.Down));
		return true;
	}

	public void Released(string id)
	{
		if (!pressed.Remove(id))
			return;
		if (drawing > 0)
			lifted.Add(id);
		else
			Lifted(id);
	}

	private void Lifted(string id) => Act?.Invoke(new PanelAct(id, PanelActKind.Up) { At = PluginHost2.ProofPlant == "panel-act-untimed" ? 0 : Stamp });

	public void Said(PanelAct act)
	{
		if (Setting && PluginHost2.ProofPlant != "panel-self-firing")
			return;
		if (act.At == 0 && PluginHost2.ProofPlant != "panel-act-untimed")
			act = act with { At = Stamp };
		if (!PanelTree.Typed(act.Kind) && PluginHost2.ProofPlant != "panel-entry-late")
		{
			CommitAll();
			KeepAll();
		}
		Touch(act.Id);
		Act?.Invoke(act);
	}

	public void Draw(IReadOnlyList<PanelNode> tree)
	{
		setting++;
		drawing++;
		try
		{
			if (PluginHost2.ProofPlant == "panel-rebuild-all")
				Update(null, null, roots, [], 1);
			Update(null, null, roots, tree, 1);
			Seen();
		}
		finally
		{
			setting--;
			drawing--;
		}
		if (drawing == 0 && lifted.Count > 0)
		{
			var gone = lifted.ToList();
			lifted.Clear();
			foreach (var id in gone)
				Lifted(id);
		}
		if (Setting)
			return;
		foreach (var id in typing.Where(t => t.Value.Owed).Select(t => t.Key).ToList())
			Commit(id);
	}

	private bool Update(TView? parent, PanelNode? parentNode, List<Held> held, IReadOnlyList<PanelNode> want, int depth)
	{
		if (depth > PanelTree.Deepest && want.Count > 0)
			throw new InvalidOperationException($"{want[0].Id} is more than {PanelTree.Deepest} levels deep");
		var moved = false;
		if (parentNode is { Enabled: false } && PluginHost2.ProofPlant != "panel-group-ignored")
			want = want.Select(n => n.Enabled ? n with { Enabled = false } : n).ToList();
		var wanted = want.ToDictionary(n => n.Id, StringComparer.Ordinal);
		for (var i = held.Count - 1; i >= 0; i--)
		{
			var h = held[i];
			if (wanted.TryGetValue(h.Node.Id, out var next) && PanelTree.SameView(next, h.Node))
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
				if (HasChildren(node.Kind) && Update(made.View, node, made.Children, node.Children, depth + 1))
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
				moved |= was.Weight != node.Weight || was.MinWidth != node.MinWidth;
			}
			if (HasChildren(node.Kind) && Update(had.View, node, had.Children, node.Children, depth + 1))
				Arrange(had.View, node);
		}
		return moved;
	}

	private void Forget(Held held)
	{
		if (byId.TryGetValue(held.Node.Id, out var now) && ReferenceEquals(now, held))
		{
			byId.Remove(held.Node.Id);
			typing.Remove(held.Node.Id);
			picking.Remove(held.Node.Id);
			pictured.Remove(held.Node.Id);
			secret.Remove(held.Node.Id);
			Released(held.Node.Id);
		}
		Returned(held.View);
		foreach (var child in held.Children)
			Forget(child);
	}
}
