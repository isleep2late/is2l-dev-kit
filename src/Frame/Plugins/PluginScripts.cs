using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Isleep2late.Files.Services.Scripting;

namespace Isleep2late.Files.Services.Plugins;

public static class PluginScripts
{
	public static readonly IReadOnlyList<PluginKind> Hosts = [PluginKind.Data, PluginKind.Part, PluginKind.Panel, PluginKind.AutoPilot];

	public static IEnumerable<ScriptEntry> Entries(PluginRegistry registry)
	{
		var consent = new PluginConsent(registry.Store.Root);
		foreach (var kind in Hosts)
		{
			foreach (var plugin in registry.Active(kind))
			{
				if (!plugin.Manifest.Contributes.TryGetValue(Isleep2late.Plugins.Contributes.Scripts, out var list))
					continue;
				foreach (var item in list.EnumerateArray())
				{
					var entry = Entry(plugin, item, consent.Granted(plugin.Manifest));
					if (entry is not null)
						yield return entry;
				}
			}
		}
	}

	public static ScriptEntry? Entry(InstalledPlugin plugin, JsonElement item, IReadOnlyCollection<string> granted)
	{
		string? path = item.ValueKind == JsonValueKind.String ? item.GetString()
			: item.ValueKind == JsonValueKind.Object && item.TryGetProperty("path", out var p) ? p.GetString() : null;
		if (string.IsNullOrWhiteSpace(path) || path.Contains("..", StringComparison.Ordinal) || Path.IsPathRooted(path))
			return null;
		if (!plugin.Manifest.Files.Any(f => f.Path == path) && plugin.Manifest.Files.Count > 0)
			return null;
		var full = plugin.FilePath(path);
		if (!File.Exists(full))
			return null;
		var id = item.ValueKind == JsonValueKind.Object && item.TryGetProperty("id", out var i) ? i.GetString() : null;
		var title = item.ValueKind == JsonValueKind.Object && item.TryGetProperty("title", out var t) ? t.GetString() : null;
		id ??= plugin.Manifest.Id + "." + Path.GetFileNameWithoutExtension(path);
		var allowed = plugin.Manifest.Permissions.Where(p => ScriptGrantable.Contains(p) && granted.Contains(p)).ToList();
		return new ScriptEntry(id, title ?? id, plugin.Manifest.Id, full, allowed);
	}

	public static readonly IReadOnlyList<string> ScriptGrantable =
	[
		Isleep2late.Plugins.Permissions.DocumentsRead,
		Isleep2late.Plugins.Permissions.DocumentsWrite,
		Isleep2late.Plugins.Permissions.MemoryRead,
		Isleep2late.Plugins.Permissions.MemoryWrite,
		Isleep2late.Plugins.Permissions.InputInject,
		Isleep2late.Plugins.Permissions.ViewControl,
		Isleep2late.Plugins.Permissions.Debug,
	];

	public static void Wire(PluginRegistry registry) => ScriptConsole.Shared.Catalog = () => Entries(registry);
}
