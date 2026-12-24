using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Isleep2late.Plugins;

namespace Isleep2late.Files.Services.Plugins;

public sealed record CompiledInAddon(string Id, string Name, string Version, Func<IReadOnlyList<IIs2lPlugin>> Create)
{
	public string Summary { get; init; } = "";
}

public static class PluginCompiledIn
{
	public const string Source = "built into this app";
	public const string FolderName = "compiled-in";
	public const string CodeNote = "Built into this app: its program code is part of the app.";
	public const string TurnedOff = " Turned off: it stopped the app while it loaded last time. Switch it on here to try again.";

	private static readonly object gate = new();
	private static readonly List<CompiledInAddon> addons = [];

	public static IReadOnlyList<CompiledInAddon> All
	{
		get
		{
			lock (gate)
				return addons.ToArray();
		}
	}

	public static CompiledInAddon? Find(string? id)
	{
		if (id is null)
			return null;
		lock (gate)
			return addons.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase));
	}

	public static void Add(CompiledInAddon addon)
	{
		ArgumentNullException.ThrowIfNull(addon);
		ArgumentNullException.ThrowIfNull(addon.Create);
		if (!PluginManifest.IdOk(addon.Id) || PanelOrder.ReservedId(addon.Id))
			throw new ArgumentException($"\"{addon.Id}\" is not a plug-in id", nameof(addon));
		if (string.IsNullOrWhiteSpace(addon.Name))
			throw new ArgumentException($"the add-on {addon.Id} has no name", nameof(addon));
		if (!PluginVersion.Exact(addon.Version))
			throw new ArgumentException($"the version \"{addon.Version}\" of the add-on {addon.Id} is not a number like 1.2.3 (digits and dots only)", nameof(addon));
		if (BuiltinPlugins.Find(addon.Id) is not null)
			throw new ArgumentException($"{addon.Id} is a built-in plug-in's id", nameof(addon));
		lock (gate)
		{
			if (addons.Any(a => string.Equals(a.Id, addon.Id, StringComparison.OrdinalIgnoreCase)))
				throw new ArgumentException($"the add-on {addon.Id} is already built into this app", nameof(addon));
			addons.Add(addon);
		}
	}

	public static void ClearForTests()
	{
		lock (gate)
			addons.Clear();
	}

	public static bool Stands(string id) => PluginHost2.ProofPlant != "compiled-in-unbound" && Find(id) is not null;

	public static PluginManifest Manifest(CompiledInAddon addon, string head) =>
		new(addon.Id, addon.Name.Trim(), addon.Version, PluginKind.Panel, PluginApi.Version, PluginApi.FrozenFrame, [head], null, new Dictionary<string, string>(), null, null, "", addon.Summary, [])
		{
			SchemaVersion = 2,
			Requires = [Is2l.Host.HostContract.Capability],
		};

	public static string Bound(string packageVersion) =>
		$"its manifest and data come from the package {packageVersion} in the plug-in folder, and the program code in that package is not run";
}

public sealed partial class PluginRegistry
{
	public InstalledPlugin? PackageOf(string id) =>
		installed.FirstOrDefault(p => string.Equals(p.Manifest.Id, id, StringComparison.OrdinalIgnoreCase));

	public bool CompiledInShown(string id)
	{
		if (!IsShown(id))
			return false;
		var package = PackageOf(id);
		return package?.Manifest.Replaces is not { } row || !ReferenceEquals(ChosenReplacement(row), package) || IsShown(row);
	}

	private IReadOnlyList<PluginRow> WithCompiledIn(List<PluginRow> rows)
	{
		foreach (var addon in PluginCompiledIn.All)
		{
			var package = PackageOf(addon.Id);
			var replaced = package is null ? -1 : rows.FindIndex(r => r.Builtin is not null && ReferenceEquals(r.Installed, package));
			if (replaced >= 0)
			{
				rows[replaced] = rows[replaced] with { Version = addon.Version, Source = PluginCompiledIn.Source, Summary = $"{rows[replaced].Summary} {PluginCompiledIn.CodeNote}" };
				continue;
			}
			rows.RemoveAll(r => r.Builtin is null && string.Equals(r.Id, addon.Id, StringComparison.OrdinalIgnoreCase));
			var note = package is null ? PluginCompiledIn.CodeNote : $"{PluginCompiledIn.CodeNote} Its manifest and data come from the package {package.Manifest.Version} in the plug-in folder. {package.Signature.Text}";
			var summary = $"{package?.Manifest.Summary ?? addon.Summary} {note}{(state.Disabled.Contains(addon.Id) ? PluginCompiledIn.TurnedOff : "")}".Trim();
			rows.Add(new PluginRow(addon.Id, package?.Manifest.Name ?? addon.Name.Trim(), PluginKind.Panel, PluginSeeds.Group, addon.Version, PluginCompiledIn.Source, false,
				!state.Hidden.Contains(addon.Id), !state.Disabled.Contains(addon.Id), summary, null, package));
		}
		return rows;
	}
}

public sealed partial class PluginLoader
{
	private void LoadCompiledIn(string? marker)
	{
		foreach (var addon in PluginCompiledIn.All)
		{
			if (!registry.CompiledInShown(addon.Id))
				continue;
			var guarded = marker is not null && Guard(marker, addon.Id);
			LoadCompiledIn(addon);
			if (guarded)
				Guard(marker!, null);
		}
	}

	private void LoadCompiledIn(CompiledInAddon addon)
	{
		var package = PluginCompiledIn.Stands(addon.Id) ? registry.PackageOf(addon.Id) : null;
		var label = $"{package?.Manifest.Name ?? addon.Name.Trim()} {addon.Version}";
		try
		{
			var plugin = package ?? Unpackaged(addon);
			var dataFolder = Path.Combine(registry.Store.Root, PluginStore.DataFolder, addon.Id);
			Directory.CreateDirectory(dataFolder);
			var context = new Context(this, plugin, dataFolder);
			try
			{
				foreach (var instance in addon.Create())
				{
					instance.Register(context);
					if (instance is Is2l.Host.IHostAware aware)
						AttachHost(aware, plugin);
				}
			}
			finally
			{
				context.Close();
			}
			panels.AddRange(context.Panels);
			modes.AddRange(context.Modes);
			if (context.Panels.Count > 0)
				registry.MarkPanelLive(addon.Id);
			AddLog(package is null ? $"{label}: {PluginCompiledIn.Source}" : $"{label}: {PluginCompiledIn.Source}; {PluginCompiledIn.Bound(package.Manifest.Version)}");
		}
		catch (Exception ex)
		{
			AddLog($"{label}: {PluginCompiledIn.Source}, but it failed while it registered and was skipped ({ex.GetType().Name}: {PluginStore.Reason(ex.Message)})");
		}
	}

	private InstalledPlugin Unpackaged(CompiledInAddon addon)
	{
		var folder = Path.Combine(registry.Store.Root, PluginCompiledIn.FolderName, addon.Id);
		Directory.CreateDirectory(folder);
		return new InstalledPlugin(PluginCompiledIn.Manifest(addon, registry.Head), folder) { Seeded = true };
	}
}
