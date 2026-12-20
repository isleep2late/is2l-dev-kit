using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Isleep2late.Files.Services.Plugins;

public static class PluginPanelActions
{
	public const string AddPanelButton = "+ Add panel (.is2lplug)";
	public const string UpdateFromFileButton = "Update from file";
	public const string UpdateFromIndexButton = "Update from index";
	public const string MimeType = "application/x-is2lplug";
	public const string BuiltInNote = "Built-in: it can be hidden, but not removed.";
	public const string FrameNote = "Part of the frame: it cannot be hidden or removed.";
	public const string ContentNote = "Built-in content: it has nothing on screen to hide and cannot be removed; an added plug-in can replace it.";
	public const string FrameLabel = "frame";
	public const string ContentLabel = "content";

	public static string FixedLabel(PluginRow row) => row.FixedContent ? ContentLabel : FrameLabel;

	public static bool IsPackageName(string? name) =>
		name is not null && name.EndsWith(PluginStore.Extension, StringComparison.OrdinalIgnoreCase);

	internal static bool ProofPickerCopyKept;

	public static string? PickerCopy(string? cacheDir, string? fullPath)
	{
		if (ProofPickerCopyKept || string.IsNullOrEmpty(cacheDir) || string.IsNullOrEmpty(fullPath))
			return null;
		try
		{
			var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(cacheDir));
			var full = Path.GetFullPath(fullPath);
			return full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) && full.Length > root.Length + 1 ? full : null;
		}
		catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
		{
			return null;
		}
	}

	internal static bool ProofSweepOff;

	public static int SweepPickerCopies(string? cacheDir)
	{
		if (ProofSweepOff || string.IsNullOrEmpty(cacheDir) || !Directory.Exists(cacheDir))
			return 0;
		var gone = 0;
		try
		{
			foreach (var hash in Directory.EnumerateDirectories(cacheDir))
			{
				if (!IsHexName(Path.GetFileName(hash)))
					continue;
				foreach (var guid in Directory.EnumerateDirectories(hash))
				{
					if (!IsHexName(Path.GetFileName(guid)))
						continue;
					foreach (var f in Directory.EnumerateFiles(guid))
						if (IsPackageName(f))
						{
							File.Delete(f);
							gone++;
						}
					if (!Directory.EnumerateFileSystemEntries(guid).Any())
						Directory.Delete(guid);
				}
				if (!Directory.EnumerateFileSystemEntries(hash).Any())
					Directory.Delete(hash);
			}
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
		}
		return gone;
	}

	private static bool IsHexName(string name) => name.Length == 32 && name.All(Uri.IsHexDigit);

	public static bool DropPickerCopy(string? cacheDir, string? fullPath)
	{
		if (PickerCopy(cacheDir, fullPath) is not { } copy)
			return false;
		try
		{
			if (!File.Exists(copy))
				return false;
			File.Delete(copy);
			var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(cacheDir!));
			var folder = Path.GetDirectoryName(copy);
			if (folder is not null && folder.Length > root.Length && !Directory.EnumerateFileSystemEntries(folder).Any())
				Directory.Delete(folder);
			return true;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return false;
		}
	}

	public static string? OpenedFile(string[] args) =>
		args.Length == 1 && !args[0].StartsWith('-') && IsPackageName(args[0]) ? args[0] : null;

	public static string RowNote(PluginRow row) =>
		row.Core && row.Installed is null ? FrameNote
		: row.FixedContent ? ContentNote
		: row.Installed is null ? BuiltInNote
		: row.Source == PluginRow.SourceReplaced ? "Replaced by an added plug-in: Back to built-in removes the replacement, the built-in copy stays."
		: "";

	public static InstalledPlugin? InstalledCopy(PluginRegistry registry, string id) =>
		registry.Store.Newest().FirstOrDefault(p => string.Equals(p.Manifest.Id, id, StringComparison.OrdinalIgnoreCase));

	public static bool SamePlugin(PluginManifest have, PluginManifest offered) => string.Equals(have.Id, offered.Id, StringComparison.OrdinalIgnoreCase);

	public static string? UpdateRefusal(PluginManifest have, PluginManifest offered)
	{
		if (!SamePlugin(have, offered))
			return $"the file is a different plug-in, {offered.Name} ({offered.Id}) {offered.Version}, not {have.Name} ({have.Id})";
		if (PluginVersion.Compare(offered.Version, have.Version) <= 0)
			return $"the file offers version {offered.Version} and version {have.Version} is installed, so it is not an update";
		return null;
	}

	public static string Versions(string name, string installed, string offered, string from) =>
		$"{name}: installed {installed}, {from} offers {offered}.";

	public static (bool Ok, string Message) UpdateFromFile(PluginRegistry registry, string id, string path, bool reload = true)
	{
		if (InstalledCopy(registry, id) is not { } have)
			return (false, NotAdded(id));
		try
		{
			using var stream = File.OpenRead(path);
			PluginManifest? seen = null;
			var (ok, message, _) = registry.Store.Install(stream, m =>
			{
				seen = m;
				return UpdateRefusal(have.Manifest, m);
			});
			if (ok && reload)
				registry.Reload();
			var versions = seen is null || !SamePlugin(have.Manifest, seen) ? "" : Versions(have.Manifest.Name, have.Manifest.Version, seen.Version, "the file") + " ";
			return ok && seen is not null
				? (true, $"{versions}Updated to {seen.Version}.{registry.Store.RestartNote(seen)}")
				: (false, versions + PluginStore.AsUpdate(message));
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return (false, PluginStore.NotUpdated(ex.Message));
		}
	}

	public static async Task<(bool Ok, string Message)> UpdateFromIndexAsync(PluginRegistry registry, PluginUpdates updates, string id, CancellationToken ct = default)
	{
		if (InstalledCopy(registry, id) is not { } have)
			return (false, NotAdded(id));
		if (updates.Address.Length == 0)
			return (false, PluginUpdates.NoAddress);
		var (offers, message) = await updates.CheckAsync(ct).ConfigureAwait(false);
		var offer = offers.FirstOrDefault(o => o.InstalledVersion is not null && string.Equals(o.Entry.Id, have.Manifest.Id, StringComparison.OrdinalIgnoreCase));
		if (offer is null)
			return (false, message.StartsWith("The plug-in index could not be read", StringComparison.Ordinal)
				? message
				: $"{have.Manifest.Name}: installed {have.Manifest.Version}; the index lists nothing newer.");
		var versions = Versions(have.Manifest.Name, have.Manifest.Version, offer.Entry.Version, "the index");
		var (ok, line) = await updates.InstallAsync(offer.Entry, ct).ConfigureAwait(false);
		return (ok, ok ? $"{versions} Updated to {offer.Entry.Version}." : $"{versions} {PluginStore.AsUpdate(line)}");
	}

	private static string NotAdded(string id) =>
		BuiltinPlugins.Find(id) is { } builtin
			? $"{builtin.Name} is built into the app: it updates with the app, or through an added plug-in that replaces it."
			: $"{id} is not installed.";

	public static (bool Ok, string Message) Remove(PluginRegistry registry, string id)
	{
		var row = registry.Rows().FirstOrDefault(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase));
		if (row is { Installed: { } replacement, Builtin: not null })
			return registry.Remove(replacement.Manifest.Id);
		if (BuiltinPlugins.Find(id) is { } builtin)
			return (false, builtin.Core
				? $"{builtin.Name} is part of the frame: it cannot be hidden or removed."
				: $"{builtin.Name} is built into the app: it can be hidden, but not removed.");
		return registry.Remove(row?.Id ?? id);
	}
}
