using System;
using System.Collections.Generic;
using System.Linq;

namespace Isleep2late.Files.Services.Plugins;

public sealed record FramePanel(string Key, string? PluginId, string Title, LoadedPanel? Added)
{
	public PanelSeat? Seat { get; init; }

	public bool Placed => Seat?.Placed ?? false;
}

public static class FramePanelRows
{
	public const string CommandLineScope = "The command line moves a panel among the tabs of the main window: the built-in tools first, then the added panels in the order the plug-ins load. --plugins-report prints every panel id on its \"place\" lines.";

	public static IReadOnlyList<FramePanel> Natural(PluginRegistry registry, IReadOnlyList<LoadedPanel> panels)
	{
		var seated = panels.Select(p => (Panel: p, Seat: PanelPlacement.Seat(registry, p, panels))).ToList();
		var list = new List<FramePanel>();
		foreach (var builtin in BuiltinPlugins.All.Where(b => b is { Kind: PluginKind.Panel, Core: false }))
		{
			if (builtin.DesktopOnly && registry.Head != Isleep2late.Plugins.PluginApi.HeadDesktop)
				continue;
			var takers = seated.Where(s => ReferenceEquals(s.Seat.Takes, builtin)).ToList();
			if (takers.Count > 0)
			{
				foreach (var (p, seat) in takers)
					list.Add(new FramePanel(seat.Key, seat.StarId, p.Spec.Title, p) { Seat = seat });
				continue;
			}
			foreach (var panel in builtin.Panels)
				list.Add(new FramePanel(panel, builtin.Id, builtin.Name, null));
		}
		foreach (var (p, seat) in seated.Where(s => s.Seat.Takes is null))
		{
			var at = seat.Wanted is { } place ? PanelPlacement.Insert(list, f => f.Seat?.Takes?.Id ?? f.PluginId, place) : -1;
			if (at < 0)
				list.Add(new FramePanel(seat.Key, p.PluginId, p.Spec.Title, p) { Seat = seat with { Wanted = null } });
			else
				list.Insert(at, new FramePanel(seat.Key, p.PluginId, p.Spec.Title, p) { Seat = seat });
		}
		return list;
	}

	public static bool Shown(PluginRegistry registry, FramePanel panel) =>
		panel.Added is null ? registry.IsPanelShown(panel.Key)
		: panel.Seat is { } seat ? PanelPlacement.Shown(registry, panel.Added, seat)
		: registry.IsShown(panel.Added.PluginId);

	public static IReadOnlyList<OrderRow> Rows(PluginRegistry registry, IReadOnlyList<LoadedPanel> panels) =>
		Natural(registry, panels).Select(p => new OrderRow(p.Key, p.PluginId, Shown(registry, p), p.Title) { Placed = p.Placed }).ToList();

	public static IReadOnlyList<FramePanel> Arranged(PluginRegistry registry, IReadOnlyList<LoadedPanel> panels) =>
		registry.Arranged(Natural(registry, panels), p => p.Key, p => p.PluginId, p => p.Placed);

	public static IReadOnlyList<FramePanel> Matching(IReadOnlyList<FramePanel> panels, string? filter)
	{
		var text = filter?.Trim() ?? "";
		return text.Length == 0
			? panels
			: panels.Where(p => p.Title.Contains(text, StringComparison.OrdinalIgnoreCase) || p.Key.Contains(text, StringComparison.OrdinalIgnoreCase)
				|| (p.PluginId?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();
	}
}
