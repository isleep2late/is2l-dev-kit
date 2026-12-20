using System;
using System.Collections.Generic;
using System.Linq;

namespace Isleep2late.Files.Services.Plugins;

public sealed record BuiltinPlugin(
	string Id,
	string Name,
	PluginKind Kind,
	string Group,
	bool Core,
	IReadOnlyList<string> DesktopTabs,
	IReadOnlyList<string> DesktopSections,
	IReadOnlyList<string> AndroidFolds,
	IReadOnlyList<string> Panels,
	string Summary)
{
	public string? PartAssembly { get; init; }

	public bool DesktopOnly { get; init; }

	public string? AutoMode { get; init; }
}

public static class BuiltinPlugins
{
	public const string GroupFrame = "Frame";
	public const string GroupPlay = HostInfo.PlayGroup;
	public const string GroupTools = HostInfo.ToolsGroup;
	public const string GroupAuto = HostInfo.AutoPilotGroup;
	public const string GroupParts = "Parts";
	public const string GroupData = "Content";

	private static IReadOnlyList<BuiltinPlugin>? replaced;

	public static IReadOnlyList<BuiltinPlugin> All => replaced ?? FrameBuiltins.Rows;

	public static void UseForTests(IReadOnlyList<BuiltinPlugin>? rows) => replaced = rows;

	public static BuiltinPlugin Frame(string id, string name, string[] tabs, string[] panels, string summary) =>
		new(id, name, PluginKind.Panel, GroupFrame, true, tabs, [], [], panels, summary);

	public static BuiltinPlugin Frame(string id, string name, string[] tabs, string[] sections, string[] folds, string[] panels, string summary) =>
		new(id, name, PluginKind.Panel, GroupFrame, true, tabs, sections, folds, panels, summary);

	public static BuiltinPlugin Play(string id, string name, string[] sections, string[] folds, string[] panels, string summary) =>
		new(id, name, PluginKind.Panel, GroupPlay, false, [], sections, folds, panels, summary);

	public static BuiltinPlugin Tool(string id, string name, string[] tabs, string[] panels, string summary) =>
		new(id, name, PluginKind.Panel, GroupTools, false, tabs, [], [], panels, summary);

	public static BuiltinPlugin Mode(string id, string name, string mode, string summary) =>
		new(id, name, PluginKind.AutoPilot, GroupAuto, false, [], [], [], [], summary) { AutoMode = mode };

	public static BuiltinPlugin Part(string id, string name, string assembly, bool core, string summary) =>
		new(id, name, PluginKind.Part, GroupParts, core, [], [], [], [], summary) { PartAssembly = assembly };

	public static BuiltinPlugin Content(string id, string name, string summary) =>
		new(id, name, PluginKind.Data, GroupData, false, [], [], [], [], summary);

	public static BuiltinPlugin? Find(string? id) =>
		id is null ? null : All.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

	public static BuiltinPlugin? ForAutoMode(string mode) =>
		All.FirstOrDefault(p => string.Equals(p.AutoMode, mode, StringComparison.OrdinalIgnoreCase));

	public static BuiltinPlugin? ForPanel(string panelId) =>
		All.FirstOrDefault(p => p.Panels.Any(x => string.Equals(x, panelId, StringComparison.OrdinalIgnoreCase)));

	public static string SectionKey(string text) =>
		new(text.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

	public static BuiltinPlugin? ForDesktopSection(string header)
	{
		var key = SectionKey(header);
		return key.Length == 0 ? null : All.FirstOrDefault(p => p.DesktopSections.Any(s => SectionKey(s) == key));
	}

	public static BuiltinPlugin? ForAndroidFold(string fold) =>
		All.FirstOrDefault(p => p.AndroidFolds.Any(f => string.Equals(f, fold, StringComparison.OrdinalIgnoreCase)));

	public static BuiltinPlugin? ForDesktopTab(string header)
	{
		var key = SectionKey(header);
		return key.Length == 0 ? null : All.FirstOrDefault(p => p.DesktopTabs.Any(t => SectionKey(t) == key));
	}
}
