using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Isleep2late.Files.Services;
using Isleep2late.Files.Services.Plugins;

namespace Isleep2late.Files.Desktop;

public sealed class PluginsWindow : Window
{
	public const string Title_ = "Plug-ins";

	private static PluginsWindow? shown;

	private readonly IFrameShell owner;
	private readonly PluginRegistry registry;
	private readonly StackPanel root = new() { Spacing = 8, Margin = new Thickness(16) };
	private readonly TextBlock status = EditorUi.Status();
	private string filter = "";

	private PluginsWindow(IFrameShell owner, PluginRegistry registry)
	{
		this.owner = owner;
		this.registry = registry;
		EditorUi.Frame(this, owner.Window, $"{Title_} (frame {FrameVersion.Value})", 820, 820);
		Content = EditorUi.Scroll(root);
		registry.Changed += OnChanged;
		Closed += (_, _) => registry.Changed -= OnChanged;
		Activated += (_, _) => registry.Refresh();
		Render();
	}

	private void OnChanged() => Avalonia.Threading.Dispatcher.UIThread.Post(Render);

	public static void Open(IFrameShell owner) => Open(owner, null);

	public static void Open(IFrameShell owner, string? message)
	{
		PluginRegistry.Shared.Refresh();
		if (shown is { IsVisible: true } existing)
		{
			existing.Activate();
			if (message is not null)
				EditorUi.Say(existing.status, message);
			return;
		}
		var window = new PluginsWindow(owner, PluginRegistry.Shared);
		if (message is not null)
			EditorUi.Say(window.status, message);
		shown = window;
		window.Closed += (_, _) =>
		{
			if (ReferenceEquals(shown, window))
				shown = null;
		};
		window.Show(owner.Window);
	}

	private void Render()
	{
		root.Children.Clear();
		root.Children.Add(EditorUi.Section("PLUG-INS"));
		root.Children.Add(EditorUi.Caption(
			HostInfo.About + " Hidden plug-ins come back with Show. " +
			"Star a plug-in and its panels are listed first, in the order you starred them. " +
			PanelOrder.ArrangeButton + " moves single panels along the tab row; " + PanelOrder.ResetButton + " puts the built-in order back. " +
			"An added plug-in can be updated from a newer " + PluginStore.Extension + " file or from the plug-in index, and removed; a built-in can be hidden, not removed."));
		var search = EditorUi.Box(filter, "Filter plug-ins");
		search.TextChanged += (_, _) =>
		{
			filter = search.Text ?? "";
			RenderRows();
		};
		root.Children.Add(EditorUi.Buttons(
			EditorUi.ActAsync("+ Add plug-in (.is2lplug)", AddAsync, line => EditorUi.Say(status, line), EditorUi.Good),
			EditorUi.Act("Show all", () => EditorUi.Say(status, registry.ShowAll())),
			EditorUi.Act(PanelOrder.ArrangeButton, () => PanelOrderWindow.Open(owner)),
			EditorUi.ActAsync(PanelOrder.ResetButton, () => PanelOrderWindow.ResetAsync(this, registry, line => EditorUi.Say(status, line)), line => EditorUi.Say(status, line)),
			EditorUi.Act("Open plug-in folder", () => EditorUi.Say(status, $"Plug-ins live in {System.IO.Path.Combine(registry.Store.RootPath, PluginStore.InstalledFolder)}."))));
		root.Children.Add(status);
		var onlySigned = EditorUi.Flag("Only signed plug-ins (signed by a key this app trusts)", registry.Store.OnlySigned);
		onlySigned.IsCheckedChanged += (_, _) =>
		{
			var want = onlySigned.IsChecked == true;
			if (want == registry.Store.OnlySigned)
				return;
			EditorUi.Say(status, registry.Store.SetOnlySigned(want));
			if (registry.Store.OnlySigned != want)
				onlySigned.IsChecked = !want;
		};
		root.Children.Add(onlySigned);
		var address = EditorUi.Box(Updater.Address, "Plug-in index (https:// address)");
		root.Children.Add(address);
		root.Children.Add(EditorUi.Buttons(
			EditorUi.Act("Use", () => EditorUi.Say(status, Updater.SetAddress(address.Text))),
			EditorUi.ActAsync(PluginUpdates.CheckButton, CheckAsync, line => EditorUi.Say(status, line))));
		root.Children.Add(offers);
		root.Children.Add(search);
		root.Children.Add(rows);
		RenderRows();
	}

	private readonly StackPanel rows = new() { Spacing = 6 };
	private readonly StackPanel offers = new() { Spacing = 6 };
	private PluginUpdates Updater => updatesInstance ??= new PluginUpdates(registry);
	private PluginUpdates? updatesInstance;

	private async Task CheckAsync()
	{
		offers.Children.Clear();
		var (found, message) = await Updater.CheckAsync();
		EditorUi.Say(status, message);
		foreach (var offer in found)
		{
			var e = offer.Entry;
			var text = EditorUi.Stack(2);
			text.Children.Add(EditorUi.Line(offer.InstalledVersion is null ? $"{e.Name}  new: the index offers {e.Version}" : $"{e.Name}  installed {offer.InstalledVersion}, the index offers {e.Version}"));
			text.Children.Add(EditorUi.Caption($"{e.Summary} {e.Size / 1024} KiB from {e.Url}".Trim()));
			var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
			grid.Children.Add(text);
			var install = EditorUi.ActAsync(offer.InstalledVersion is null ? "Install" : "Update", async () =>
			{
				var (_, line) = await Updater.InstallAsync(e);
				EditorUi.Say(status, line);
			}, line => EditorUi.Say(status, line), EditorUi.Good);
			Grid.SetColumn(install, 1);
			grid.Children.Add(install);
			offers.Children.Add(EditorUi.Card(grid));
		}
	}

	private void RenderRows()
	{
		registry.RefreshTrust();
		rows.Children.Clear();
		var all = registry.Rows().Where(r => filter.Length == 0
			|| r.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) || r.Id.Contains(filter, StringComparison.OrdinalIgnoreCase)
			|| r.Summary.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
		var starred = registry.Ordered(all, r => r.Id).Where(r => registry.IsFavourite(r.Id)).ToList();
		if (starred.Count > 0)
		{
			rows.Children.Add(EditorUi.Heading(PluginFavourites.Heading));
			foreach (var row in starred)
				rows.Children.Add(Row(row));
		}
		foreach (var group in all.Where(r => !registry.IsFavourite(r.Id)).GroupBy(r => r.Group))
		{
			rows.Children.Add(EditorUi.Heading(group.Key));
			foreach (var row in group)
				rows.Children.Add(Row(row));
		}
		if (filter.Length == 0 && !all.Any(r => r.Group == PluginSeeds.Group))
		{
			rows.Children.Add(EditorUi.Heading(PluginSeeds.Group));
			rows.Children.Add(EditorUi.Caption(PluginSeeds.EmptyNote));
		}
		if (filter.Length == 0 && PluginSetAside.List(registry.Store) is { Count: > 0 } setAside)
		{
			rows.Children.Add(EditorUi.Heading(PluginSetAside.Group));
			rows.Children.Add(EditorUi.Caption(PluginSetAside.Note));
			foreach (var entry in setAside)
			{
				var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
				grid.Children.Add(EditorUi.Line(PluginSetAside.Line(entry)));
				var restore = EditorUi.Act("Restore", () =>
				{
					EditorUi.Say(status, PluginSetAside.Restore(registry.Store, entry.Key).Message);
					RenderRows();
				});
				Grid.SetColumn(restore, 1);
				grid.Children.Add(restore);
				rows.Children.Add(EditorUi.Card(grid));
			}
		}
		foreach (var problem in registry.Problems)
			rows.Children.Add(EditorUi.Caption("Not loaded: " + problem));
		foreach (var line in PluginParts.Messages.Concat(PluginSeeds.Messages).Concat(owner.PluginLoadLog))
			rows.Children.Add(EditorUi.Caption(line));
	}

	private Control Row(PluginRow row)
	{
		var text = EditorUi.Stack(2);
		text.Children.Add(EditorUi.Line($"{row.Name}  {row.Version}  [{row.Source}]"));
		text.Children.Add(EditorUi.Caption(row.Summary));
		if (PluginPanelActions.RowNote(row) is { Length: > 0 } note)
			text.Children.Add(EditorUi.Caption(note));
		var buttons = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 330 };
		var favourite = registry.IsFavourite(row.Id);
		var star = EditorUi.Act(favourite ? PluginFavourites.Star : PluginFavourites.NoStar, () => EditorUi.Say(status, registry.SetFavourite(row.Id, !favourite)));
		ToolTip.SetTip(star, favourite ? "Favourite: listed first. Press to put it back in its usual place." : "Make this a favourite: it is listed first.");
		buttons.Children.Add(star);
		if (row.CanHide)
		{
			var flag = EditorUi.Flag("Shown", row.Shown);
			flag.Margin = new Thickness(0, 0, 10, 0);
			flag.IsCheckedChanged += (_, _) =>
			{
				var want = flag.IsChecked == true;
				if (want == registry.IsSetShown(row.Id))
					return;
				var line = registry.SetShown(row.Id, want);
				var changed = registry.IsSetShown(row.Id) == want;
				EditorUi.Say(status, changed ? line + RestartNote(row, want) : line);
				if (!changed)
					flag.IsChecked = !want;
			};
			buttons.Children.Add(flag);
		}
		else
			buttons.Children.Add(EditorUi.Caption(PluginPanelActions.FixedLabel(row)));
		if (row.Installed is { } installed)
		{
			buttons.Children.Add(EditorUi.ActAsync(PluginPanelActions.UpdateFromFileButton, () => UpdateFromFileAsync(installed), line => EditorUi.Say(status, line)));
			if (Updater.Address.Length > 0)
				buttons.Children.Add(EditorUi.ActAsync(PluginPanelActions.UpdateFromIndexButton, async () =>
					EditorUi.Say(status, (await PluginPanelActions.UpdateFromIndexAsync(registry, Updater, installed.Manifest.Id)).Message), line => EditorUi.Say(status, line)));
			if (row.CanRemove)
				buttons.Children.Add(EditorUi.Act(row.Source == PluginRow.SourceReplaced ? "Back to built-in" : "Remove",
					() => EditorUi.Say(status, PluginPanelActions.Remove(registry, row.Id).Message)));
		}
		var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
		grid.Children.Add(text);
		Grid.SetColumn(buttons, 1);
		grid.Children.Add(buttons);
		return EditorUi.Card(grid);
	}

	public const string ShownAtNextStart = " Restart the app for this to take effect.";
	public const string HiddenNow = " Its tabs are gone now; its code stops running at the next start.";

	private string RestartNote(PluginRow row, bool want)
	{
		if (row.Kind == PluginKind.Part)
			return ShownAtNextStart;
		if (row.Source != PluginRow.SourceInstalled || row.Kind != PluginKind.Panel)
			return "";
		var loaded = owner.AddedPanels.Any(p => string.Equals(p.PluginId, row.Id, StringComparison.OrdinalIgnoreCase));
		return want ? loaded ? "" : ShownAtNextStart : loaded ? HiddenNow : "";
	}

	public static FilePickerFileType[] PackageFilter =>
	[
		new FilePickerFileType("Panels and plug-ins (*" + PluginStore.Extension + ")") { Patterns = ["*" + PluginStore.Extension, "*" + PluginStore.Extension.ToUpperInvariant()], MimeTypes = [PluginPanelActions.MimeType] },
		new FilePickerFileType("Zip files (*.zip)") { Patterns = ["*.zip"] },
		new FilePickerFileType("All files") { Patterns = ["*"] },
	];

	public static async Task<string?> PickAndInstallAsync(Window window, PluginRegistry registry)
	{
		var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
		{
			Title = "Add a panel or plug-in (" + PluginStore.Extension + ")",
			AllowMultiple = true,
			FileTypeFilter = PackageFilter,
		});
		var lines = files.Select(f => f.TryGetLocalPath()).Where(p => p is not null).Select(p => registry.InstallFile(p!).Message).ToList();
		return lines.Count > 0 ? string.Join(Environment.NewLine, lines) : null;
	}

	private async Task AddAsync()
	{
		if (await PickAndInstallAsync(this, registry) is { } lines)
			EditorUi.Say(status, lines);
	}

	private async Task UpdateFromFileAsync(InstalledPlugin installed)
	{
		var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
		{
			Title = $"Update {installed.Manifest.Name} {installed.Manifest.Version} from a newer {PluginStore.Extension} file",
			AllowMultiple = false,
			FileTypeFilter = PackageFilter,
		});
		if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
			EditorUi.Say(status, PluginPanelActions.UpdateFromFile(registry, installed.Manifest.Id, path).Message);
	}
}
