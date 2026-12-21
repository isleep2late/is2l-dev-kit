using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Isleep2late.Files.Services.Plugins;

public sealed record SetAsideEntry(string Key, string Id, string Name, string Version, string Kind, string Reason, string When, string Folder);

public static class PluginSetAside
{
	public const string FolderName = "set-aside";
	public const string EntryFile = "entry.json";
	public const string PluginFolder = "plugin";
	public const string Group = "Set aside";
	public const string Note = "Plug-ins the app moved out of the way instead of deleting them. Restore puts one back; it is used after the next start.";
	public const string KindSameVersion = "same-version-as-bundled";
	public const string KindCrashed = "crashed";
	public const string KindUntrustedUpdate = "update-not-trusted";

	public static string Root(PluginStore store) => Path.Combine(store.Root, FolderName);

	private sealed record Saved(string Id, string Name, string Version, string Kind, string Reason, string When);

	public static (bool Ok, string Message, SetAsideEntry? Entry) Put(PluginStore store, InstalledPlugin plugin, string kind, string reason)
	{
		var m = plugin.Manifest;
		var key = $"{m.Id}-{m.Version}-{Guid.NewGuid().ToString("N")[..8]}";
		var dir = Path.Combine(Root(store), key);
		try
		{
			Directory.CreateDirectory(dir);
			Directory.Move(plugin.Folder, Path.Combine(dir, PluginFolder));
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			TryDelete(dir);
			return (false, $"{m.Name} {m.Version} could not be set aside ({PluginStore.Reason(ex.Message)})", null);
		}
		var saved = new Saved(m.Id, m.Name, m.Version, kind, reason, DateTimeOffset.UtcNow.ToString("yyyy-MM-dd HH:mm 'UTC'"));
		try
		{
			File.WriteAllText(Path.Combine(dir, EntryFile), JsonSerializer.Serialize(saved), new UTF8Encoding(false));
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
		}
		var idDir = Path.GetDirectoryName(plugin.Folder);
		try
		{
			if (idDir is not null && Directory.Exists(idDir) && !Directory.EnumerateFileSystemEntries(idDir).Any())
				Directory.Delete(idDir);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
		}
		return (true, $"{m.Name} {m.Version} was set aside ({reason})", Entry(key, dir, saved));
	}

	private static SetAsideEntry Entry(string key, string dir, Saved s) => new(key, s.Id, s.Name, s.Version, s.Kind, s.Reason, s.When, Path.Combine(dir, PluginFolder));

	public static IReadOnlyList<SetAsideEntry> List(PluginStore store)
	{
		var list = new List<SetAsideEntry>();
		try
		{
			var root = Root(store);
			if (!Directory.Exists(root))
				return list;
			foreach (var dir in Directory.EnumerateDirectories(root).Order(StringComparer.Ordinal))
			{
				if (!Directory.Exists(Path.Combine(dir, PluginFolder)))
					continue;
				Saved? saved = null;
				try
				{
					saved = JsonSerializer.Deserialize<Saved>(File.ReadAllText(Path.Combine(dir, EntryFile)));
				}
				catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
				{
				}
				if (saved is null)
				{
					var (manifest, _) = ReadManifest(Path.Combine(dir, PluginFolder));
					saved = new Saved(manifest?.Id ?? Path.GetFileName(dir), manifest?.Name ?? Path.GetFileName(dir), manifest?.Version ?? "?", "", "no record of why", "");
				}
				list.Add(Entry(Path.GetFileName(dir), dir, saved));
			}
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
		}
		return list;
	}

	public static string Line(SetAsideEntry e) => $"{e.Name} {e.Version} ({e.Id}): {e.Reason}{(e.When.Length > 0 ? ", " + e.When : "")}";

	private static (PluginManifest? Manifest, byte[]? Bytes) ReadManifest(string folder)
	{
		try
		{
			var bytes = File.ReadAllBytes(Path.Combine(folder, PluginManifest.FileName));
			return (PluginManifest.Parse(Encoding.UTF8.GetString(bytes)).Manifest, bytes);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return (null, null);
		}
	}

	public static (bool Ok, string Message) Restore(PluginStore store, string key)
	{
		var entry = List(store).FirstOrDefault(e => e.Key == key);
		if (entry is null || key.Contains('/') || key.Contains('\\') || key.StartsWith('.'))
			return (false, $"nothing is set aside under {key}");
		var (manifest, bytes) = ReadManifest(entry.Folder);
		if (manifest is null || bytes is null)
			return (false, $"{entry.Name} {entry.Version} cannot be restored: its plugin.json cannot be read");
		var target = Path.Combine(store.InstalledRoot, manifest.Id, manifest.Version);
		var occupant = store.Installed().FirstOrDefault(p => string.Equals(p.Manifest.Id, manifest.Id, StringComparison.OrdinalIgnoreCase) && p.Manifest.Version == manifest.Version);
		string? aside = null;
		if (occupant is not null)
		{
			if (!occupant.Seeded)
				return (false, $"{manifest.Name} {manifest.Version} cannot be restored: that version is installed; remove it first");
			aside = Path.Combine(store.Root, ".restore-aside-" + Guid.NewGuid().ToString("N")[..8]);
			try
			{
				Directory.Move(occupant.Folder, aside);
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				return (false, $"{manifest.Name} {manifest.Version} cannot be restored: the bundled copy could not be moved ({PluginStore.Reason(ex.Message)})");
			}
		}
		try
		{
			Directory.CreateDirectory(Path.Combine(store.InstalledRoot, manifest.Id));
			Directory.Move(entry.Folder, target);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			if (aside is not null)
				TryMove(aside, occupant!.Folder);
			return (false, $"{manifest.Name} {manifest.Version} could not be restored ({PluginStore.Reason(ex.Message)})");
		}
		if (aside is not null)
		{
			TryDelete(aside);
			PluginSeeds.Keep(store, manifest.Id, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)));
		}
		TryDelete(Path.GetDirectoryName(entry.Folder)!);
		return (true, $"{manifest.Name} {manifest.Version} is back{(aside is not null ? " in place of the bundled copy of the same version, which the app no longer puts over it" : "")}.{PluginStore.RestartSentence}");
	}

	private static void TryDelete(string dir)
	{
		try
		{
			if (Directory.Exists(dir))
				Directory.Delete(dir, true);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
		}
	}

	private static void TryMove(string from, string to)
	{
		try
		{
			Directory.Move(from, to);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
		}
	}
}
