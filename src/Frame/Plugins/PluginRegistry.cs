using System;
using System.Collections.Generic;
using System.Linq;

namespace Isleep2late.Files.Services.Plugins;

public sealed record PluginRow(
	string Id,
	string Name,
	PluginKind Kind,
	string Group,
	string Version,
	string Source,
	bool Core,
	bool Shown,
	bool Enabled,
	string Summary,
	BuiltinPlugin? Builtin,
	InstalledPlugin? Installed)
{
	public const string SourceBuiltIn = "built-in";
	public const string SourceInstalled = "installed";
	public const string SourceReplaced = "replaced by a plug-in";

	public bool CanHide => !Core && !FixedContent;

	public bool FixedContent => !Core && Shown && Installed is null && Builtin is { Kind: PluginKind.Data };

	public bool CanRemove => Installed is { Seeded: false };
}

public sealed partial class PluginRegistry
{
	private readonly PluginStore store;
	private PluginState state;
	private IReadOnlyList<InstalledPlugin> installed;
	private string? loadProblem;
	private readonly HashSet<string> livePanels = new(StringComparer.OrdinalIgnoreCase);

	public PluginRegistry(PluginStore store, string head)
	{
		this.store = store;
		Head = head;
		store.Head = head;
		state = PluginState.Empty;
		installed = [];
		Load();
		store.LoadedAtStart = new HashSet<string>(installed.Select(p => p.Manifest.Id), StringComparer.OrdinalIgnoreCase);
	}

	private void Load()
	{
		try
		{
			loadProblem = null;
			state = store.LoadState();
			installed = store.Newest();
			trustSeen = PluginSignature.TrustStamp(store.Root);
		}
		catch (Exception ex)
		{
			state = PluginState.Empty;
			installed = [];
			loadProblem = $"the plug-in folder could not be read ({ex.GetType().Name}: {PluginStore.Reason(ex.Message)}); only the built-in plug-ins are in use";
		}
	}

	public void MarkPanelLive(string pluginId)
	{
		lock (livePanels)
			livePanels.Add(pluginId);
	}

	private bool PanelLive(string pluginId)
	{
		lock (livePanels)
			return livePanels.Contains(pluginId);
	}

	public static PluginRegistry Shared { get; private set; } = new(new PluginStore(), CurrentHead);

	public static string CurrentHead => HeadFor(Platform.HostPlatform.Os);

	public static string HeadFor(Platform.HostOs os) => os switch
	{
		Platform.HostOs.IOS when PluginHost2.ProofPlant != "dk-ios-as-android" => Isleep2late.Plugins.PluginApi.HeadIos,
		Platform.HostOs.IOS or Platform.HostOs.Android => Isleep2late.Plugins.PluginApi.HeadAndroid,
		_ => Isleep2late.Plugins.PluginApi.HeadDesktop,
	};

	public static void UseForTests(PluginRegistry registry) => Shared = registry;

	public string Head { get; }

	public PluginStore Store => store;

	public event Action? Changed;

	public IReadOnlyList<string> Problems
	{
		get
		{
			var list = new List<string>();
			if (loadProblem is not null)
				list.Add(loadProblem);
			list.AddRange(store.ProblemsNow());
			list.AddRange(PluginParts.Problems);
			return list;
		}
	}

	public void AfterSeeding()
	{
		Load();
		store.LoadedAtStart = new HashSet<string>(installed.Select(p => p.Manifest.Id), StringComparer.OrdinalIgnoreCase);
		Changed?.Invoke();
	}

	public void Reload()
	{
		Load();
		Changed?.Invoke();
	}

	public IReadOnlyList<PluginRow> Rows()
	{
		var rows = new List<PluginRow>();
		foreach (var b in BuiltinPlugins.All)
		{
			if (b.DesktopOnly && Head != Isleep2late.Plugins.PluginApi.HeadDesktop)
				continue;
			var replacement = ChosenReplacement(b.Id);
			rows.Add(new PluginRow(b.Id, b.Name, b.Kind, b.Group,
				replacement?.Manifest.Version ?? BuiltinVersion(b),
				replacement is null ? PluginRow.SourceBuiltIn : PluginSeeds.Bundled(replacement.Manifest.Id) is not null ? PluginSeeds.Source(replacement) : PluginRow.SourceReplaced,
				b.Core, b.Core || !state.Hidden.Contains(b.Id), b.Core || !state.Disabled.Contains(b.Id),
				replacement is null ? b.Summary : $"{b.Summary} Replaced by {replacement.Manifest.Name} {replacement.Manifest.Version}. {replacement.Signature.Text}{(b.Kind == PluginKind.Part && !PluginParts.BuiltinPartsShipped ? PluginParts.NotYetLive : "")}{(b.Kind == PluginKind.Panel && !ReplacedOut(b) && IsShown(b.Id) && IsShown(replacement.Manifest.Id) && !PluginSlots.Fills(replacement.Manifest.Id) ? PanelNotYetLive : "")}{(b.Kind == PluginKind.Part ? PluginParts.SetAside(replacement.Manifest.Id, replacement.Manifest.Version) : "")}",
				b, replacement));
		}
		foreach (var p in installed.Where(p => p.Manifest.Replaces is null || !ReferenceEquals(ChosenReplacement(p.Manifest.Replaces), p)))
		{
			var m = p.Manifest;
			var group = PluginSeeds.Bundled(m.Id) is not null ? PluginSeeds.Group : m.Kind switch
			{
				PluginKind.AutoPilot => BuiltinPlugins.GroupAuto,
				PluginKind.Part => BuiltinPlugins.GroupParts,
				PluginKind.Data => BuiltinPlugins.GroupData,
				_ => "Added panels",
			};
			var summary = !m.RunsOn(Head) ? $"{m.Summary} (not for this device: {string.Join(", ", m.Heads)})"
				: m.Replaces is { } rep ? $"{m.Summary} Not used: {ChosenReplacement(rep)?.Manifest.Name ?? rep} is the newer replacement of {BuiltinPlugins.Find(rep)?.Name ?? rep}."
				: m.Summary;
			summary = $"{summary} {p.Signature.Text}{(state.Disabled.Contains(m.Id) ? TurnedOff : "")}{(m.Kind == PluginKind.Part ? PluginParts.SetAside(m.Id, m.Version) : "")}";
			rows.Add(new PluginRow(m.Id, m.Name, m.Kind, group, m.Version, PluginSeeds.Source(p), false,
				!state.Hidden.Contains(m.Id), !state.Disabled.Contains(m.Id) && m.RunsOn(Head), summary, null, p));
		}
		return WithCompiledIn(rows);
	}

	public const string PanelNotYetLive = " The built-in panel stays until the replacement has loaded: restart the app.";

	private InstalledPlugin? ChosenReplacement(string builtinId) =>
		installed.Where(p => string.Equals(p.Manifest.Replaces, builtinId, StringComparison.OrdinalIgnoreCase) && p.Manifest.RunsOn(Head))
			.OrderBy(p => p.Seeded && PluginHost2.ProofPlant != "seed-outranks-user")
			.ThenByDescending(p => p.Signature.Trusted)
			.ThenByDescending(p => PluginVersion.Parse(p.Manifest.Version))
			.ThenBy(p => p.Manifest.Id, StringComparer.OrdinalIgnoreCase)
			.FirstOrDefault();

	private bool Hidden(string id) => state.Hidden.Contains(id) || state.Disabled.Contains(id);

	public bool ReplacedOut(BuiltinPlugin b)
	{
		if (b.Core || b.Kind is not (PluginKind.Panel or PluginKind.AutoPilot) || Hidden(b.Id))
			return false;
		if (ChosenReplacement(b.Id) is not { } r || Hidden(r.Manifest.Id))
			return false;
		return b.Kind == PluginKind.AutoPilot || PanelLive(r.Manifest.Id);
	}

	private bool Offered(BuiltinPlugin p) => IsShown(p.Id) && !ReplacedOut(p);

	public bool IsBuiltinOffered(string id) => BuiltinPlugins.Find(id) is not { } p || Offered(p);

	public static string BuiltinVersion(BuiltinPlugin b)
	{
		if (b.PartAssembly is { } asm)
		{
			var loaded = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == asm);
			if (loaded?.GetName().Version is { } v)
				return v.ToString(3);
		}
		return HostInfo.ProductVersion;
	}

	public bool IsShown(string id) =>
		BuiltinPlugins.Find(id) is { Core: true } || (!state.Hidden.Contains(id) && !state.Disabled.Contains(id));

	public bool IsPanelShown(string panelId) =>
		BuiltinPlugins.ForPanel(panelId) is not { } p || (Offered(p) && (!p.DesktopOnly || Head == Isleep2late.Plugins.PluginApi.HeadDesktop));

	public bool IsDesktopSectionShown(string header) => BuiltinPlugins.ForDesktopSection(header) is not { } p || Offered(p);

	public bool IsDesktopTabShown(string header) => BuiltinPlugins.ForDesktopTab(header) is not { } p || Offered(p);

	public bool IsAndroidFoldShown(string fold) => BuiltinPlugins.ForAndroidFold(fold) is not { } p || Offered(p);

	public bool IsAutoModeShown(string mode) => BuiltinPlugins.ForAutoMode(mode) is not { } p || Offered(p);

	public bool IsSetShown(string id) => BuiltinPlugins.Find(id) is { Core: true } || !Hidden(id);

	public string SetShown(string id, bool shown)
	{
		if (BuiltinPlugins.Find(id) is { Core: true } core)
			return $"{core.Name} is part of the frame and is always shown.";
		if (!shown && BuiltinPlugins.Find(id) is { Kind: PluginKind.Data } content && ChosenReplacement(content.Id) is null)
			return $"{content.Name} is content with nothing on screen to hide; it stays in use.";
		var hidden = new HashSet<string>(state.Hidden, StringComparer.OrdinalIgnoreCase);
		var disabled = new HashSet<string>(state.Disabled, StringComparer.OrdinalIgnoreCase);
		if (shown)
		{
			hidden.Remove(id);
			disabled.Remove(id);
			PluginParts.Forgive(store, id);
		}
		else
			hidden.Add(id);
		var next = state with { Hidden = hidden, Disabled = disabled };
		var failed = store.SaveState(next);
		if (failed is not null)
			return failed;
		state = next;
		Changed?.Invoke();
		var name = Rows().FirstOrDefault(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase))?.Name ?? id;
		return shown ? $"{name} is shown." : $"{name} is hidden. Turn it back on here at any time.";
	}

	public string? TurnOff(string id)
	{
		if (BuiltinPlugins.Find(id) is not null)
			return null;
		var disabled = new HashSet<string>(state.Disabled, StringComparer.OrdinalIgnoreCase) { id };
		var next = new PluginState(state.Hidden, disabled);
		if (store.SaveState(next) is { } failed)
			return $"{id}: it stopped the app while it loaded last time, but turning it off could not be saved ({PluginStore.Reason(failed)})";
		state = next;
		Changed?.Invoke();
		return null;
	}

	public const string TurnedOff = " Turned off: it stopped the app while it loaded last time. Switch it on here to try again, or remove it.";

	public string ShowAll()
	{
		var next = PluginState.Empty with { Favourites = state.Favourites, Order = state.Order };
		if (store.SaveState(next) is { } failed)
			return failed;
		state = next;
		Changed?.Invoke();
		return "Every plug-in is shown again.";
	}

	public IReadOnlyList<InstalledPlugin> Active(PluginKind kind) =>
		installed.Where(p => p.Manifest.Kind == kind && p.Manifest.RunsOn(Head)
			&& !state.Disabled.Contains(p.Manifest.Id) && !state.Hidden.Contains(p.Manifest.Id)
			&& (p.Manifest.Replaces is null
				|| (!state.Disabled.Contains(p.Manifest.Replaces) && !state.Hidden.Contains(p.Manifest.Replaces) && ReferenceEquals(ChosenReplacement(p.Manifest.Replaces), p)))).ToList();

	public (bool Ok, string Message) InstallFile(string path)
	{
		var (ok, message, _) = store.InstallFile(path);
		if (ok)
			Reload();
		return (ok, message);
	}

	public (bool Ok, string Message) Remove(string id)
	{
		var result = store.Remove(id);
		if (!result.Ok)
			return result;
		state = store.LoadState();
		installed = store.Newest();
		var forgotOrder = ForgetOrder(id);
		if (!ForgetFavourite(id) && !forgotOrder)
			Changed?.Invoke();
		return result;
	}
}
