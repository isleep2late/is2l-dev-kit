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

	public static bool IsPackageName(string? name) =>
		name is not null && name.EndsWith(PluginStore.Extension, StringComparison.OrdinalIgnoreCase);

	public static string? OpenedFile(string[] args) =>
		args.Length == 1 && !args[0].StartsWith('-') && IsPackageName(args[0]) ? args[0] : null;

	public static string RowNote(PluginRow row) =>
		row.Core && row.Installed is null ? FrameNote
		: row.Installed is null ? BuiltInNote
		: row.Source == PluginRow.SourceReplaced ? "Replaced by an added plug-in: Back to built-in removes the replacement, the built-in copy stays."
		: "";

	public static InstalledPlugin? InstalledCopy(PluginRegistry registry, string id) =>
		registry.Store.Newest().FirstOrDefault(p => string.Equals(p.Manifest.Id, id, StringComparison.OrdinalIgnoreCase));

	public static string? UpdateRefusal(PluginManifest have, PluginManifest offered)
	{
		if (!string.Equals(have.Id, offered.Id, StringComparison.OrdinalIgnoreCase))
			return $"the file is {offered.Name} ({offered.Id}) {offered.Version}, not {have.Name} ({have.Id})";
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
			var versions = seen is null ? "" : Versions(have.Manifest.Name, have.Manifest.Version, seen.Version, "the file") + " ";
			return ok && seen is not null
				? (true, $"{versions}Updated to {seen.Version}.{PluginStore.Restart(seen)}")
				: (false, versions + message.Replace("was not installed", "was not updated", StringComparison.Ordinal));
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return (false, $"The plug-in was not updated: {ex.Message}. Nothing was changed.");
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
		return (ok, ok ? $"{versions} Updated to {offer.Entry.Version}." : $"{versions} {line.Replace("was not installed", "was not updated", StringComparison.Ordinal)}");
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
