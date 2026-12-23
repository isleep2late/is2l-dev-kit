using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Isleep2late.Files.Services.Plugins;

public enum OrderStep
{
	Up,
	Down,
	Top,
	Bottom,
}

public sealed record OrderRow(string Key, string? PluginId, bool Shown, string Title)
{
	public bool Placed { get; init; }
}

public sealed record OrderResult(bool Ok, IReadOnlyList<string> Order, IReadOnlyList<string> Favourites, string Message);

public static class PanelOrder
{
	public const string Key = "order";
	public const string ArrangeButton = "Arrange panels";
	public const string ResetButton = "Reset order";
	public const string MoveUp = "Move up";
	public const string MoveDown = "Move down";
	public const string MoveTop = "Move to top";
	public const string MoveBottom = "Move to bottom";
	public const string Handle = "⠿";
	public const string HiddenMark = "(hidden)";
	public const string ResetAllButton = "Reset order and un-star all";
	public const string ResetPlainQuestion = "Put every panel back in the " + HostInfo.DefaultOrderName + " order? Hidden panels stay hidden.";
	public const string ResetDoneAll = "The order is back to the " + HostInfo.DefaultOrderName + " layout and no panel is starred.";

	public static string ResetQuestion(int favourites) => favourites == 0
		? ResetPlainQuestion
		: $"Put every panel back in the {HostInfo.DefaultOrderName} order? Hidden panels stay hidden. {favourites} favourite{(favourites == 1 ? "" : "s")} will still lead; \"{ResetAllButton}\" also takes the star{(favourites == 1 ? "" : "s")} away, which gives exactly the {HostInfo.DefaultOrderName} layout.";

	public static readonly IReadOnlyList<string> ReservedIds = ["tab", "paneltab", "section", "fold"];

	public static bool ReservedId(string? id) => id is not null && ReservedIds.Any(r => string.Equals(r, id, StringComparison.OrdinalIgnoreCase));

	public static string ReservedIdMessage(string id) => $"the id \"{id}\" is kept for the frame's own panel order (tab, paneltab, section and fold are); pick another id";

	public static bool AddedLater(string key)
	{
		if (key.StartsWith(ListTabPrefix, StringComparison.OrdinalIgnoreCase) || key.StartsWith(SectionPrefix, StringComparison.OrdinalIgnoreCase) || key.StartsWith(FoldPrefix, StringComparison.OrdinalIgnoreCase))
			return false;
		var rest = key.StartsWith(TabPrefix, StringComparison.OrdinalIgnoreCase) ? key[TabPrefix.Length..] : key;
		return rest.Contains(':');
	}
	public const string TabPrefix = "tab:";
	public const string ListTabPrefix = "paneltab:";
	public const string SectionPrefix = "section:";
	public const string FoldPrefix = "fold:";

	public static IReadOnlyList<string> ReadIds(JsonElement root, string key)
	{
		var list = new List<string>();
		if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(key, out var arr) || arr.ValueKind != JsonValueKind.Array)
			return list;
		foreach (var s in arr.EnumerateArray())
		{
			if (s.ValueKind == JsonValueKind.String && s.GetString() is { Length: > 0 } v && !PluginFavourites.Has(list, v))
				list.Add(v);
		}
		return list;
	}

	public static IReadOnlyList<string> Read(JsonElement root) => ReadIds(root, Key);

	public static string PanelKey(string pluginId, string specId) => pluginId + ":" + specId;

	public static string StepName(OrderStep step) => step switch
	{
		OrderStep.Up => MoveUp,
		OrderStep.Down => MoveDown,
		OrderStep.Top => MoveTop,
		_ => MoveBottom,
	};

	public static bool TryStep(string? word, out OrderStep step)
	{
		step = OrderStep.Up;
		switch (word?.Trim().ToLowerInvariant())
		{
			case "up":
				return true;
			case "down":
				step = OrderStep.Down;
				return true;
			case "top":
				step = OrderStep.Top;
				return true;
			case "bottom":
				step = OrderStep.Bottom;
				return true;
			default:
				return false;
		}
	}

	public static IReadOnlyList<T> Arrange<T>(IReadOnlyList<T> natural, Func<T, string?> keyOf, IReadOnlyList<string> saved, Func<T, bool>? placed = null)
	{
		if (saved.Count == 0)
			return natural;
		var rank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		foreach (var k in saved)
		{
			if (!string.IsNullOrEmpty(k) && !rank.ContainsKey(k))
				rank[k] = rank.Count;
		}
		var keys = natural.Select(keyOf).ToList();
		bool Later(int i) => AddedLater(keys[i]!) && !(placed?.Invoke(natural[i]) ?? false);
		if (!keys.Any(k => k is not null && rank.ContainsKey(k)))
			return natural;
		var slots = Enumerable.Range(0, natural.Count).Where(i => keys[i] is not null).ToList();
		var filled = slots.Where(i => rank.ContainsKey(keys[i]!)).OrderBy(i => rank[keys[i]!]).ThenBy(i => i).ToList();
		var before = -1;
		foreach (var i in slots)
		{
			if (rank.ContainsKey(keys[i]!))
				before = i;
			else if (!Later(i))
			{
				filled.Insert(before < 0 ? 0 : filled.IndexOf(before) + 1, i);
				before = i;
			}
		}
		filled.AddRange(slots.Where(i => !rank.ContainsKey(keys[i]!) && Later(i)));
		var result = natural.ToList();
		var same = true;
		for (var n = 0; n < slots.Count; n++)
		{
			result[slots[n]] = natural[filled[n]];
			same &= slots[n] == filled[n];
		}
		return same ? natural : result;
	}

	public static IReadOnlyList<T> Apply<T>(IReadOnlyList<T> natural, Func<T, string?> keyOf, Func<T, string?> pluginOf, IReadOnlyList<string> saved, IReadOnlyList<string> favourites, Func<T, bool>? placed = null)
	{
		var arranged = Arrange(natural, keyOf, saved, placed);
		return favourites.Count == 0 ? arranged : PluginFavourites.Order(arranged, pluginOf, favourites);
	}

	public static IReadOnlyList<T> ApplyPlaced<T>(IReadOnlyList<T> natural, Func<T, string?> keyOf, Func<T, string?> pluginOf, IReadOnlyList<string> saved, IReadOnlyList<string> favourites, int at) where T : class
	{
		var arranged = Arrange(natural, keyOf, saved);
		return favourites.Count == 0 ? arranged : PluginFavourites.Placed(arranged, pluginOf, favourites, at);
	}

	public static IReadOnlyList<string> Forget(IReadOnlyList<string> saved, Func<string, bool> gone) =>
		saved.Any(gone) ? saved.Where(k => !gone(k)).ToList() : saved;

	public static IReadOnlyList<OrderRow> Shown(IReadOnlyList<OrderRow> natural, IReadOnlyList<string> saved, IReadOnlyList<string> favourites) =>
		Apply(Distinct(natural), r => r.Key, r => r.PluginId, saved, favourites, r => r.Placed);

	public static string NotFavourite(string title) => $"{title} is not a favourite, so it stays below the favourites. Star it to move it up there.";

	public static string IsFavourite(string title) => $"{title} is a favourite, and favourites stay first. Un-star it to move it lower.";

	public static string ResetDone(int favourites) => favourites == 0
		? "The order is back to the " + HostInfo.DefaultOrderName + " layout."
		: $"The order is back to the {HostInfo.DefaultOrderName} layout. {favourites} favourite{(favourites == 1 ? "" : "s")} still lead{(favourites == 1 ? "s" : "")}; un-star {(favourites == 1 ? "it" : "them")} for the plain layout.";

	public const string ResetNothing = "The panels are already in the " + HostInfo.DefaultOrderName + " order.";

	private static List<OrderRow> Distinct(IReadOnlyList<OrderRow> natural)
	{
		var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		return natural.Where(r => seen.Add(r.Key)).ToList();
	}

	private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

	public static OrderResult Move(IReadOnlyList<OrderRow> natural, IReadOnlyList<string> saved, IReadOnlyList<string> favourites, string key, OrderStep step)
	{
		var rows = Distinct(natural);
		var arranged = Arrange(rows, r => r.Key, saved, r => r.Placed).ToList();
		var shownOrder = favourites.Count == 0 ? arranged : PluginFavourites.Order(arranged, r => r.PluginId, favourites);
		var row = rows.FirstOrDefault(r => Same(r.Key, key));
		if (row is null)
			return new OrderResult(false, saved, favourites, $"{key} is not a panel in this list.");
		bool Fav(OrderRow r) => PluginFavourites.IndexOf(favourites, r.PluginId) >= 0;
		var seen = shownOrder.Where(r => r.Shown || ReferenceEquals(r, row)).ToList();
		var at = seen.IndexOf(row);
		var fav = Fav(row);
		var first = fav ? 0 : seen.FindIndex(r => !Fav(r));
		var last = fav ? seen.FindLastIndex(Fav) : seen.Count - 1;
		var up = step is OrderStep.Up or OrderStep.Top;
		if (up && at == first)
			return new OrderResult(false, saved, favourites, at == 0 ? $"{row.Title} is already first." : NotFavourite(row.Title));
		if (!up && at == last)
			return new OrderResult(false, saved, favourites, at == seen.Count - 1 ? $"{row.Title} is already last." : IsFavourite(row.Title));
		var nextFavourites = favourites;
		var other = step switch
		{
			OrderStep.Up => seen[at - 1],
			OrderStep.Down => seen[at + 1],
			OrderStep.Top => seen[first],
			_ => seen[last],
		};
		var crossed = fav && !Same(other.PluginId, row.PluginId);
		if (crossed)
			nextFavourites = Ranked(favourites, rows, row.PluginId!, other.PluginId!, !up);
		if (!crossed || step is OrderStep.Top or OrderStep.Bottom)
			Permute(arranged, row, r => fav ? Same(r.PluginId, row.PluginId) : !Fav(r), (count, now) => step switch
			{
				OrderStep.Up => now - 1,
				OrderStep.Down => now + 1,
				OrderStep.Top => 0,
				_ => count - 1,
			});
		var together = crossed && rows.Count(r => Same(r.PluginId, row.PluginId)) > 1
			? " The other panels of its plug-in moved with it: a favourite plug-in's panels stay together."
			: "";
		var message = step switch
		{
			OrderStep.Up => $"{row.Title} moved up.",
			OrderStep.Down => $"{row.Title} moved down.",
			OrderStep.Top => first == 0 ? $"{row.Title} is now first." : $"{row.Title} is now first after the favourites.",
			_ => last == seen.Count - 1 ? $"{row.Title} is now last." : $"{row.Title} is now the last favourite.",
		};
		return new OrderResult(true, Merge(saved, rows, arranged), nextFavourites, message + together);
	}

	public static OrderResult MoveBefore(IReadOnlyList<OrderRow> natural, IReadOnlyList<string> saved, IReadOnlyList<string> favourites, string key, string? beforeKey)
	{
		var rows = Distinct(natural);
		var arranged = Arrange(rows, r => r.Key, saved, r => r.Placed).ToList();
		var shownOrder = (favourites.Count == 0 ? arranged : PluginFavourites.Order(arranged, r => r.PluginId, favourites)).ToList();
		var row = rows.FirstOrDefault(r => Same(r.Key, key));
		if (row is null)
			return new OrderResult(false, saved, favourites, $"{key} is not a panel in this list.");
		var before = beforeKey is null ? null : rows.FirstOrDefault(r => Same(r.Key, beforeKey));
		if (beforeKey is not null && before is null)
			return new OrderResult(false, saved, favourites, $"{beforeKey} is not a panel in this list.");
		var there = new OrderResult(false, saved, favourites, $"{row.Title} is already there.");
		if (ReferenceEquals(before, row))
			return there;
		bool Fav(OrderRow r) => PluginFavourites.IndexOf(favourites, r.PluginId) >= 0;
		var fav = Fav(row);
		var firstBelow = shownOrder.FirstOrDefault(r => !Fav(r));
		if (!fav && before is not null && Fav(before))
			return new OrderResult(false, saved, favourites, NotFavourite(row.Title));
		if (fav && !ReferenceEquals(before, firstBelow) && (before is null || !Fav(before)))
			return new OrderResult(false, saved, favourites, IsFavourite(row.Title));
		var nextFavourites = favourites;
		var was = arranged.ToList();
		if (!fav)
			Place(arranged, row, before, r => !Fav(r));
		else if (before is not null && Same(before.PluginId, row.PluginId))
			Place(arranged, row, before, r => Same(r.PluginId, row.PluginId));
		else if (before is not null && Fav(before))
			nextFavourites = Ranked(favourites, rows, row.PluginId!, before.PluginId!, false);
		else
		{
			var lastFavourite = shownOrder.Last(Fav);
			if (!Same(lastFavourite.PluginId, row.PluginId))
				nextFavourites = Ranked(favourites, rows, row.PluginId!, lastFavourite.PluginId!, true);
			Place(arranged, row, null, r => Same(r.PluginId, row.PluginId));
		}
		if (arranged.SequenceEqual(was) && nextFavourites.SequenceEqual(favourites))
			return there;
		return new OrderResult(true, Merge(saved, rows, arranged), nextFavourites, $"{row.Title} moved.");
	}

	private static void Permute(List<OrderRow> arranged, OrderRow row, Func<OrderRow, bool> sameClass, Func<int, int, int> target)
	{
		var places = Enumerable.Range(0, arranged.Count).Where(i => sameClass(arranged[i]) && (arranged[i].Shown || ReferenceEquals(arranged[i], row))).ToList();
		var line = places.Select(i => arranged[i]).ToList();
		var now = line.IndexOf(row);
		if (now < 0)
			return;
		var to = Math.Clamp(target(line.Count, now), 0, line.Count - 1);
		line.RemoveAt(now);
		line.Insert(to, row);
		for (var n = 0; n < places.Count; n++)
			arranged[places[n]] = line[n];
	}

	private static void Place(List<OrderRow> arranged, OrderRow row, OrderRow? before, Func<OrderRow, bool> sameClass)
	{
		var places = Enumerable.Range(0, arranged.Count).Where(i => sameClass(arranged[i]) && (arranged[i].Shown || ReferenceEquals(arranged[i], row) || ReferenceEquals(arranged[i], before))).ToList();
		var line = places.Select(i => arranged[i]).ToList();
		if (!line.Remove(row))
			return;
		var to = before is null ? -1 : line.IndexOf(before);
		line.Insert(to < 0 ? line.Count : to, row);
		for (var n = 0; n < places.Count; n++)
			arranged[places[n]] = line[n];
	}

	private static IReadOnlyList<string> Ranked(IReadOnlyList<string> favourites, IReadOnlyList<OrderRow> rows, string plugin, string other, bool after)
	{
		var places = Enumerable.Range(0, favourites.Count)
			.Where(i => Same(favourites[i], plugin) || Same(favourites[i], other) || rows.Any(r => r.Shown && Same(r.PluginId, favourites[i]))).ToList();
		var line = places.Select(i => favourites[i]).ToList();
		var own = line.FindIndex(f => Same(f, plugin));
		if (own < 0)
			return favourites;
		var name = line[own];
		line.RemoveAt(own);
		var at = line.FindIndex(f => Same(f, other));
		line.Insert(at < 0 ? line.Count : after ? at + 1 : at, name);
		var result = favourites.ToList();
		for (var n = 0; n < places.Count; n++)
			result[places[n]] = line[n];
		return result;
	}

	public readonly record struct ListEdit(char Kind, int From, int To);

	public const char EditMove = 'M';
	public const char EditInsert = 'I';
	public const char EditRemove = 'R';

	public static IReadOnlyList<ListEdit> Edits(IReadOnlyList<string> shown, IReadOnlyList<string> wanted)
	{
		var edits = new List<ListEdit>();
		if (shown.SequenceEqual(wanted))
			return edits;
		if (Dragged(shown, wanted) is { } one)
		{
			var from = shown.ToList().IndexOf(one.Key);
			var to = wanted.ToList().IndexOf(one.Key);
			edits.Add(new ListEdit(EditMove, from, to));
			return edits;
		}
		var keep = new HashSet<string>(wanted, StringComparer.Ordinal);
		var work = shown.ToList();
		for (var i = work.Count - 1; i >= 0; i--)
		{
			if (keep.Contains(work[i]))
				continue;
			edits.Add(new ListEdit(EditRemove, i, i));
			work.RemoveAt(i);
		}
		for (var i = 0; i < wanted.Count; i++)
		{
			if (i < work.Count && work[i] == wanted[i])
				continue;
			var at = work.IndexOf(wanted[i], Math.Min(i, work.Count));
			if (at < 0)
			{
				edits.Add(new ListEdit(EditInsert, i, i));
				work.Insert(i, wanted[i]);
				continue;
			}
			edits.Add(new ListEdit(EditMove, at, i));
			work.RemoveAt(at);
			work.Insert(i, wanted[i]);
		}
		while (work.Count > wanted.Count)
		{
			edits.Add(new ListEdit(EditRemove, work.Count - 1, work.Count - 1));
			work.RemoveAt(work.Count - 1);
		}
		return edits;
	}

	public static List<string> Edited(IReadOnlyList<string> shown, IReadOnlyList<string> wanted)
	{
		var work = shown.ToList();
		foreach (var e in Edits(shown, wanted))
		{
			if (e.Kind == EditRemove)
				work.RemoveAt(e.From);
			else if (e.Kind == EditInsert)
				work.Insert(e.To, wanted[e.To]);
			else
			{
				var moved = work[e.From];
				work.RemoveAt(e.From);
				work.Insert(e.To, moved);
			}
		}
		return work;
	}

	public static (string Key, string? Before)? Dragged(IReadOnlyList<string> before, IReadOnlyList<string> after)
	{
		if (before.Count != after.Count || before.SequenceEqual(after))
			return null;
		var first = 0;
		while (before[first] == after[first])
			first++;
		var last = before.Count - 1;
		while (before[last] == after[last])
			last--;
		string? Next(int at) => at + 1 < after.Count ? after[at + 1] : null;
		if (before.Skip(first + 1).Take(last - first).SequenceEqual(after.Skip(first).Take(last - first)) && before[first] == after[last])
			return (after[last], Next(last));
		if (before.Skip(first).Take(last - first).SequenceEqual(after.Skip(first + 1).Take(last - first)) && before[last] == after[first])
			return (after[first], Next(first));
		return null;
	}

	public static IReadOnlyList<string> Merge(IReadOnlyList<string> saved, IReadOnlyList<OrderRow> natural, IReadOnlyList<OrderRow> arranged)
	{
		var mine = new HashSet<string>(natural.Select(r => r.Key), StringComparer.OrdinalIgnoreCase);
		var next = arranged.Select(r => r.Key).SequenceEqual(natural.Select(r => r.Key)) ? [] : arranged.Select(r => r.Key).ToList();
		var others = new List<(string? After, string Key)>();
		string? after = null;
		foreach (var k in saved)
		{
			if (mine.Contains(k))
				after = k;
			else
				others.Add((after, k));
		}
		if (next.Count == 0)
			return others.Select(o => o.Key).ToList();
		var result = others.Where(o => o.After is null).Select(o => o.Key).ToList();
		foreach (var k in next)
		{
			result.Add(k);
			result.AddRange(others.Where(o => o.After is not null && Same(o.After, k)).Select(o => o.Key));
		}
		return result;
	}
}

public sealed partial class PluginRegistry
{
	public IReadOnlyList<string> Order => state.Order;

	public IReadOnlyList<T> Arranged<T>(IReadOnlyList<T> natural, Func<T, string?> keyOf, Func<T, string?> pluginOf, Func<T, bool>? placed = null) =>
		PanelOrder.Apply(natural, keyOf, pluginOf, state.Order, state.Favourites, placed);

	public IReadOnlyList<T> ArrangedPlaced<T>(IReadOnlyList<T> natural, Func<T, string?> keyOf, Func<T, string?> pluginOf, int at) where T : class =>
		PanelOrder.ApplyPlaced(natural, keyOf, pluginOf, state.Order, state.Favourites, at);

	public IReadOnlyList<OrderRow> ArrangedRows(IReadOnlyList<OrderRow> rows) => PanelOrder.Shown(rows, state.Order, state.Favourites);

	public string MoveRow(IReadOnlyList<OrderRow> rows, string key, OrderStep step) =>
		SaveOrder(PanelOrder.Move(rows, state.Order, state.Favourites, key, step));

	public string MoveRowBefore(IReadOnlyList<OrderRow> rows, string key, string? beforeKey) =>
		SaveOrder(PanelOrder.MoveBefore(rows, state.Order, state.Favourites, key, beforeKey));

	private string SaveOrder(OrderResult result)
	{
		if (!result.Ok)
			return result.Message;
		var next = state with { Order = result.Order, Favourites = result.Favourites };
		if (store.SaveState(next) is { } failed)
			return failed;
		state = next;
		Changed?.Invoke();
		return result.Message;
	}

	public string ResetOrder(bool unstar = false)
	{
		var stars = unstar ? 0 : state.Favourites.Count;
		if (state.Order.Count == 0 && stars == state.Favourites.Count)
			return stars == 0 ? PanelOrder.ResetNothing : PanelOrder.ResetDone(stars);
		var next = unstar ? state with { Order = [], Favourites = [] } : state with { Order = [] };
		var had = state.Favourites.Count;
		if (store.SaveState(next) is { } failed)
			return failed;
		state = next;
		Changed?.Invoke();
		return unstar && had > 0 ? PanelOrder.ResetDoneAll : PanelOrder.ResetDone(stars);
	}

	private bool ForgetOrder(string id)
	{
		if (state.Order.Count == 0 || PanelOrder.ReservedId(id) || Rows().Any(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase)))
			return false;
		var own = id + ":";
		var kept = PanelOrder.Forget(state.Order, k => k.StartsWith(own, StringComparison.OrdinalIgnoreCase) || k.StartsWith(PanelOrder.TabPrefix + own, StringComparison.OrdinalIgnoreCase));
		if (kept.Count == state.Order.Count)
			return false;
		var next = state with { Order = kept };
		if (store.SaveState(next) is not null)
			return false;
		state = next;
		Changed?.Invoke();
		return true;
	}
}
