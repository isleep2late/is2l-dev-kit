using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Threading;

namespace Isleep2late.Files.Services.Plugins;

public static class PluginQuarantine
{
	public const string CrashFile = "crashed";

	private static readonly ConditionalWeakTable<AssemblyLoadContext, InstalledPlugin> owners = new();
	private static readonly object gate = new();
	private static string? watched;
	private static bool hooked;

	internal static void Own(AssemblyLoadContext context, InstalledPlugin plugin) => owners.AddOrUpdate(context, plugin);

	public static InstalledPlugin? OwnerOf(Assembly? assembly) =>
		assembly is not null && AssemblyLoadContext.GetLoadContext(assembly) is { } context && owners.TryGetValue(context, out var plugin) ? plugin : null;

	public static InstalledPlugin? Blame(Exception? ex)
	{
		for (var e = ex; e is not null; e = e.InnerException)
		{
			foreach (var frame in new StackTrace(e, false).GetFrames())
				if (OwnerOf(frame.GetMethod()?.DeclaringType?.Assembly) is { } plugin)
					return plugin;
			if (e is AggregateException agg)
				foreach (var inner in agg.InnerExceptions)
					if (Blame(inner) is { } p)
						return p;
		}
		return null;
	}

	public static void Watch(string storeRoot)
	{
		lock (gate)
		{
			watched = storeRoot;
			if (hooked)
				return;
			hooked = true;
		}
		AppDomain.CurrentDomain.UnhandledException += (_, e) => Record(e.ExceptionObject as Exception);
	}

	public static string? Record(Exception? ex, string? root = null)
	{
		if (PluginHost2.ProofPlant == "quarantine-off")
			return null;
		root ??= Volatile.Read(ref watched);
		if (root is null || Blame(ex) is not { } plugin)
			return null;
		try
		{
			var text = $"{plugin.Manifest.Id}\n{plugin.Manifest.Version}\n{ex!.GetType().Name}: {PluginStore.Reason(ex.Message).Replace('\n', ' ')}\n";
			File.WriteAllText(Path.Combine(root, CrashFile), text);
			return plugin.Manifest.Id;
		}
		catch (Exception io) when (io is IOException or UnauthorizedAccessException)
		{
			return null;
		}
	}

	public static IReadOnlyList<string> AtStart(PluginRegistry registry)
	{
		var lines = new List<string>();
		if (PluginHost2.ProofPlant == "quarantine-off")
			return lines;
		var path = Path.Combine(registry.Store.Root, CrashFile);
		string[] parts;
		try
		{
			if (!File.Exists(path))
				return lines;
			parts = File.ReadAllText(path).Split('\n');
			File.Delete(path);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			lines.Add($"the record of a plug-in that stopped the app could not be read ({PluginStore.Reason(ex.Message)})");
			return lines;
		}
		if (parts.Length < 2 || !PluginManifest.IdOk(parts[0]))
			return lines;
		var (id, version, why) = (parts[0], parts[1], parts.Length > 2 ? parts[2] : "");
		var plugin = registry.Store.Installed().FirstOrDefault(p => string.Equals(p.Manifest.Id, id, StringComparison.OrdinalIgnoreCase) && p.Manifest.Version == version);
		if (plugin is null)
			return lines;
		if (plugin.Seeded)
		{
			lines.Add(registry.TurnOff(id) ?? $"{plugin.Manifest.Name} {version}: it stopped the app after it loaded last time ({why}), so it is turned off. It came with the app; switch it on in Plug-ins to try again.");
			return lines;
		}
		var (ok, message, _) = PluginSetAside.Put(registry.Store, plugin, PluginSetAside.KindCrashed, $"it stopped the app after it loaded ({why})");
		lines.Add(ok ? $"{message}. It is listed under {PluginSetAside.Group} in Plug-ins, where Restore puts it back." : message);
		if (ok)
			registry.Reload();
		return lines;
	}
}
