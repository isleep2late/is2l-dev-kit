using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Isleep2late.Files.Services.Plugins;

public static class PluginFavourites
{
	public const string Key = "favourites";
	public const string Star = "★";
	public const string NoStar = "☆";
	public const string Heading = "★ Favourites (listed first)";

	public static IReadOnlyList<string> Read(JsonElement root) => PanelOrder.ReadIds(root, Key);

	public static bool Has(IReadOnlyList<string> favourites, string? id) =>
		id is not null && favourites.Any(f => string.Equals(f, id, StringComparison.OrdinalIgnoreCase));

	public static int IndexOf(IReadOnlyList<string> favourites, string? id)
	{
		if (id is null)
			return -1;
		for (var i = 0; i < favourites.Count; i++)
		{
			if (string.Equals(favourites[i], id, StringComparison.OrdinalIgnoreCase))
				return i;
		}
		return -1;
	}

	public static IReadOnlyList<string> With(IReadOnlyList<string> favourites, string id, bool on)
	{
		var list = favourites.Where(f => !string.Equals(f, id, StringComparison.OrdinalIgnoreCase)).ToList();
		if (!on)
			return list;
		if (Has(favourites, id))
			return favourites.ToList();
		list.Add(id);
		return list;
	}

	public static IReadOnlyList<T> Order<T>(IEnumerable<T> items, Func<T, string?> pluginOf, IReadOnlyList<string> favourites)
	{
		var all = items.ToList();
		if (favourites.Count == 0)
			return all;
		var first = all.Select((item, at) => (item, at, rank: IndexOf(favourites, pluginOf(item))))
			.Where(x => x.rank >= 0).OrderBy(x => x.rank).ThenBy(x => x.at).Select(x => x.item).ToList();
		if (first.Count == 0)
			return all;
		first.AddRange(all.Where(item => IndexOf(favourites, pluginOf(item)) < 0));
		return first;
	}

	public static List<T> Reconcile<T>(IReadOnlyList<T> natural, IReadOnlyList<T> current)
	{
		var result = natural.Where(current.Contains).ToList();
		for (var i = 0; i < current.Count; i++)
		{
			if (result.Contains(current[i]))
				continue;
			var after = -1;
			for (var j = i - 1; j >= 0 && after < 0; j--)
				after = result.IndexOf(current[j]);
			result.Insert(after + 1, current[i]);
		}
		return result;
	}

	public static IReadOnlyList<(T Item, int Index)> Moves<T>(IReadOnlyList<T> current, IReadOnlyList<T> wanted) where T : class
	{
		if (current.Count != wanted.Count)
			return [];
		var at = new int[current.Count];
		for (var i = 0; i < current.Count; i++)
		{
			at[i] = -1;
			for (var j = 0; j < wanted.Count && at[i] < 0; j++)
			{
				if (ReferenceEquals(wanted[j], current[i]))
					at[i] = j;
			}
			if (at[i] < 0)
				return [];
		}
		var length = new int[current.Count];
		var before = new int[current.Count];
		var last = -1;
		for (var i = 0; i < current.Count; i++)
		{
			length[i] = 1;
			before[i] = -1;
			for (var j = 0; j < i; j++)
			{
				if (at[j] < at[i] && length[j] + 1 > length[i])
				{
					length[i] = length[j] + 1;
					before[i] = j;
				}
			}
			if (last < 0 || length[i] > length[last])
				last = i;
		}
		var kept = new HashSet<int>();
		for (var i = last; i >= 0; i = before[i])
			kept.Add(i);
		return Enumerable.Range(0, current.Count).Where(i => !kept.Contains(i)).Select(i => (current[i], at[i])).OrderBy(m => m.Item2).ToList();
	}

	public static IReadOnlyList<T> Placed<T>(IReadOnlyList<T> natural, Func<T, string?> pluginOf, IReadOnlyList<string> favourites, int at) where T : class
	{
		var moved = Order(natural.Where(x => IndexOf(favourites, pluginOf(x)) >= 0), pluginOf, favourites);
		if (moved.Count == 0)
			return natural;
		var anchor = at >= 0 && at < natural.Count ? natural[at] : null;
		while (anchor is not null && moved.Contains(anchor))
		{
			at++;
			anchor = at < natural.Count ? natural[at] : null;
		}
		var rest = natural.Where(x => !moved.Contains(x)).ToList();
		var index = anchor is null ? rest.Count : rest.IndexOf(anchor);
		rest.InsertRange(index < 0 ? rest.Count : index, moved);
		return rest;
	}
}

public sealed partial class PluginRegistry
{
	public IReadOnlyList<string> Favourites => state.Favourites;

	public bool IsFavourite(string? id) => PluginFavourites.Has(state.Favourites, id);

	public IReadOnlyList<T> Ordered<T>(IEnumerable<T> items, Func<T, string?> pluginOf) =>
		PluginFavourites.Order(items, pluginOf, state.Favourites);

	public string SetFavourite(string id, bool on)
	{
		var row = Rows().FirstOrDefault(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase));
		if (row is null)
			return !on && ForgetFavourite(id) ? $"{id} is no longer a favourite." : $"{id} is not a plug-in in this list.";
		if (on == IsFavourite(row.Id))
			return on ? $"{row.Name} is already a favourite." : $"{row.Name} is not a favourite.";
		var next = state with { Favourites = PluginFavourites.With(state.Favourites, row.Id, on) };
		if (store.SavePluginState(next) is { } failed)
			return failed;
		state = next;
		Changed?.Invoke();
		return on
			? $"{row.Name} is a favourite: it is listed first, after the favourites starred before it."
			: $"{row.Name} is no longer a favourite; it is back in its usual place.";
	}

	private bool ForgetFavourite(string id)
	{
		if (!IsFavourite(id) || Rows().Any(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase)))
			return false;
		var next = state with { Favourites = PluginFavourites.With(state.Favourites, id, false) };
		if (store.SavePluginState(next) is not null)
			return false;
		state = next;
		Changed?.Invoke();
		return true;
	}

	private static string Fingerprint(PluginState state, IReadOnlyList<InstalledPlugin> installed) =>
		string.Join("\n", installed.Select(p => $"{p.Manifest.Id}|{p.Manifest.Version}|{p.Folder}|{p.Signature.Text}"))
		+ "\nhidden " + string.Join(",", state.Hidden.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
		+ "\ndisabled " + string.Join(",", state.Disabled.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
		+ "\nfavourites " + string.Join(",", state.Favourites)
		+ "\norder " + string.Join(",", state.Order);

	private string trustSeen = "";

	internal static bool ProofTrustReadOnce;

	public string? TrustProblem { get; private set; }

	public bool RefreshTrust()
	{
		var now = PluginSignature.TrustStamp(store.Root);
		if (now == trustSeen || ProofTrustReadOnce)
			return false;
		trustSeen = now;
		try
		{
			installed = store.Newest();
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.Text.Json.JsonException or FormatException)
		{
			TrustProblem = ex.Message;
			return false;
		}
		TrustProblem = null;
		Changed?.Invoke();
		return true;
	}

	public bool Refresh()
	{
		var nextState = store.LoadPluginState();
		var nextInstalled = store.Newest();
		if (Fingerprint(state, installed) == Fingerprint(nextState, nextInstalled))
			return false;
		state = nextState;
		installed = nextInstalled;
		Changed?.Invoke();
		return true;
	}
}
