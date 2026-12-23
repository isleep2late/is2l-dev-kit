using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Isleep2late.Files.Services.Plugins;

public sealed record PanelPlace(string After);

public sealed record PanelSeat(string Key, string StarId, BuiltinPlugin? Takes, PanelPlace? Wanted)
{
	public IReadOnlyList<string> DesktopTabs => Takes?.DesktopTabs ?? [];

	public IReadOnlyList<string> DesktopSections => Takes?.DesktopSections ?? [];

	public IReadOnlyList<string> AndroidFolds => Takes?.AndroidFolds ?? [];

	public bool Placed => Takes is not null || Wanted is not null;
}

public static class PanelPlacement
{
	public const string Capability = "view/1.1";

	public const string ExtensionKey = "view.place";

	public const string AfterKey = "after";

	public static PanelPlace? Wanted(PluginManifest? manifest)
	{
		if (manifest is null || PluginHost2.ProofPlant == "place-ignore-wanted" || !manifest.Extensions.TryGetValue(ExtensionKey, out var place) || place.ValueKind != JsonValueKind.Object)
			return null;
		return place.TryGetProperty(AfterKey, out var v) && v.ValueKind == JsonValueKind.String && v.GetString()!.Trim() is { } after && PluginManifest.IdOk(after)
			? new PanelPlace(after)
			: null;
	}

	public static PanelSeat Seat(PluginRegistry registry, LoadedPanel panel, IReadOnlyList<LoadedPanel> all)
	{
		var own = PanelOrder.PanelKey(panel.PluginId, panel.Spec.Id);
		var takes = PluginHost2.ProofPlant == "place-no-take" ? null : registry.TakenBy(panel.PluginId);
		if (takes is null)
			return new PanelSeat(own, panel.PluginId, null, Wanted(registry.ManifestOf(panel.PluginId)));
		var index = all.Where(p => string.Equals(p.PluginId, panel.PluginId, StringComparison.OrdinalIgnoreCase)).ToList().IndexOf(panel);
		var key = index >= 0 && index < takes.Panels.Count ? takes.Panels[index] : own;
		return new PanelSeat(key, PluginHost2.ProofPlant == "place-no-star" ? panel.PluginId : takes.Id, takes, null);
	}

	public static bool Shown(PluginRegistry registry, LoadedPanel panel, PanelSeat seat) =>
		registry.IsShown(panel.PluginId) && (seat.Takes is null || PluginHost2.ProofPlant == "place-hidden-shows" || registry.IsShown(seat.Takes.Id));

	public static int Insert<T>(IReadOnlyList<T> list, Func<T, string?> rowOf, PanelPlace place)
	{
		for (var i = list.Count - 1; i >= 0; i--)
		{
			if (string.Equals(rowOf(list[i]), place.After, StringComparison.OrdinalIgnoreCase))
				return i + 1;
		}
		return -1;
	}
}

public sealed partial class PluginRegistry
{
	public BuiltinPlugin? TakenBy(string pluginId)
	{
		foreach (var b in BuiltinPlugins.All)
		{
			if (b.Core || b.Kind != PluginKind.Panel || (b.DesktopOnly && Head != Isleep2late.Plugins.PluginApi.HeadDesktop))
				continue;
			if (ChosenReplacement(b.Id) is { } r && string.Equals(r.Manifest.Id, pluginId, StringComparison.OrdinalIgnoreCase))
				return b;
		}
		return null;
	}

	public PluginManifest? ManifestOf(string pluginId) =>
		installed.FirstOrDefault(p => string.Equals(p.Manifest.Id, pluginId, StringComparison.OrdinalIgnoreCase))?.Manifest;
}
