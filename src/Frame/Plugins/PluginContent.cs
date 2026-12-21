using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Isleep2late.Files.Services.Plugins;

public static partial class PluginContent
{
	public const string PanelScriptPrefix = "plug-in:";

	public static IEnumerable<(string Path, string Text)> AutoScripts(PluginRegistry registry, IEnumerable<LoadedAutoMode>? loaded = null)
	{
		foreach (var plugin in registry.Active(PluginKind.AutoPilot))
		{
			foreach (var file in plugin.Manifest.Files.Where(f => f.Path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && !f.Path.StartsWith("data/", StringComparison.Ordinal)))
			{
				var path = plugin.FilePath(file.Path);
				if (File.Exists(path))
					yield return (path, File.ReadAllText(path));
			}
		}
		foreach (var mode in (loaded ?? []).Where(m => registry.IsSetShown(m.PluginId)))
			yield return ($"{PanelScriptPrefix}{mode.PluginId}/{mode.Spec.Id}.json", mode.Spec.Script);
	}

	public static string? ReplacementFolder(PluginRegistry registry, string builtinId, string subFolder, string requiredFile)
	{
		var candidates = registry.Active(PluginKind.Data)
			.Where(p => string.Equals(p.Manifest.Replaces, builtinId, StringComparison.OrdinalIgnoreCase))
			.OrderByDescending(p => PluginVersion.Parse(p.Manifest.Version));
		foreach (var plugin in candidates)
		{
			var dir = plugin.FilePath(subFolder);
			if (File.Exists(Path.Combine(dir, requiredFile)))
				return dir;
		}
		return null;
	}
}
