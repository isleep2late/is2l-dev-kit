using Isleep2late.Files.Services;
using Isleep2late.Files.Services.Plugins;

namespace Isleep2late.Files.Views;

public sealed class PluginsPage : ContentPage
{
	public const string Route = "plugins";

	public const string PanelTitle = "Plug-ins";

#if IOS
	public const string PhonePanelNote = "On iPhone and iPad, a panel or another plug-in that carries program code is stored and listed here, but it is not loaded: this app does not run code from a plug-in file. Only plug-ins that carry data are meant to be added here.";
#else
	public const string PhonePanelNote = "On a phone, a panel plug-in is a .NET MAUI view. It runs inside this app with this app's rights and can use only the system features the app itself uses. A panel that stops the app while it loads is turned off at the next start.";
#endif

	private readonly PluginRegistry registry = PluginRegistry.Shared;
	private readonly VerticalStackLayout rows = new() { Spacing = 6 };
	private readonly VerticalStackLayout offers = new() { Spacing = 6 };
	private readonly PluginUpdates updates = new(PluginRegistry.Shared);
	private readonly Label status = new() { FontSize = 12, TextColor = Ui.Accent, LineBreakMode = LineBreakMode.WordWrap, IsVisible = false };
	private readonly Entry filterBox = new() { Placeholder = "Filter plug-ins", TextColor = Ui.Text, PlaceholderColor = Ui.Muted, BackgroundColor = Ui.SurfaceAlt };

	public PluginsPage()
	{
		Title = PanelTitle;
		BackgroundColor = Ui.Bg;
		var add = Ui.Action("+ Add plug-in (.is2lplug)", Ui.Positive);
		add.Clicked += Ui.Guard(AddAsync, Say, "Add plug-in");
		var showAll = Ui.Action("Show all");
		showAll.Clicked += (_, _) => Say(registry.ShowAll());
		filterBox.TextChanged += (_, _) => Render();
		var top = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(12) };
		top.Add(Ui.SectionHeader("Plug-ins"));
		top.Add(Ui.Caption($"{HostInfo.About} Hidden plug-ins come back with Show. Star a plug-in and its panels are listed first, in the order you starred them. {PanelOrder.ArrangeButton} moves single panels up and down in the panel list; {PanelOrder.ResetButton} puts the built-in order back. An added plug-in can be updated from a newer {PluginStore.Extension} file or from the plug-in index, and removed; a built-in can be hidden, not removed."));
		top.Add(Ui.Caption(PhonePanelNote));
		top.Add(add);
		top.Add(showAll);
		var arrange = Ui.Action(PanelOrder.ArrangeButton);
		arrange.Clicked += Ui.Guard(() => Navigation.PushAsync(new PanelOrderPage(HomePage.ArrangeViews())), Say, PanelOrder.ArrangeButton);
		top.Add(arrange);
		var resetOrder = Ui.Action(PanelOrder.ResetButton);
		resetOrder.Clicked += Ui.Guard(() => PanelOrderPage.ResetAsync(resetOrder, registry, Say), Say, PanelOrder.ResetButton);
		top.Add(resetOrder);
		var onlySigned = new Switch { IsToggled = registry.Store.OnlySigned, OnColor = Ui.Positive };
		onlySigned.Toggled += (_, e) =>
		{
			if (e.Value == registry.Store.OnlySigned)
				return;
			Say(registry.Store.SetOnlySigned(e.Value));
			if (registry.Store.OnlySigned != e.Value)
				onlySigned.IsToggled = !e.Value;
		};
		var onlyRow = new HorizontalStackLayout { Spacing = 8 };
		onlyRow.Add(onlySigned);
		onlyRow.Add(new Label { Text = "Only signed plug-ins (signed by a key this app trusts)", TextColor = Ui.Text, VerticalOptions = LayoutOptions.Center });
		top.Add(onlyRow);
		var address = new Entry { Text = updates.Address, Placeholder = "Plug-in index (https:// address)", TextColor = Ui.Text, PlaceholderColor = Ui.Muted, BackgroundColor = Ui.SurfaceAlt };
		var use = Ui.Action("Use this index");
		use.Clicked += (_, _) => Say(updates.SetAddress(address.Text));
		var check = Ui.Action(PluginUpdates.CheckButton);
		check.Clicked += Ui.Guard(CheckAsync, Say, PluginUpdates.CheckButton);
		top.Add(address);
		top.Add(use);
		top.Add(check);
		top.Add(offers);
		top.Add(rows);
		var pinned = new VerticalStackLayout { Spacing = 4, Padding = new Thickness(12, 8, 12, 4) };
		pinned.Add(filterBox);
		pinned.Add(status);
		var page = new Grid { RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star)] };
		page.Add(pinned, 0, 0);
		page.Add(new ScrollView { Content = top }, 0, 1);
		Content = page;
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		registry.Changed += OnChanged;
		Render();
		_ = AskOnAppearAsync();
	}

	private async Task AskOnAppearAsync()
	{
		if (await AskPendingAsync(registry) is { } line)
			Say(line);
	}

	protected override void OnDisappearing()
	{
		registry.Changed -= OnChanged;
		base.OnDisappearing();
	}

	private void OnChanged() => MainThread.BeginInvokeOnMainThread(Render);

	private void Say(string text)
	{
		status.Text = text;
		status.IsVisible = text.Length > 0;
	}

	private void Render()
	{
		registry.RefreshTrust();
		rows.Clear();
		var filter = filterBox.Text ?? "";
		var all = registry.Rows().Where(r => filter.Length == 0
			|| r.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) || r.Summary.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
		var starred = registry.Ordered(all, r => r.Id).Where(r => registry.IsFavourite(r.Id)).ToList();
		if (starred.Count > 0)
		{
			rows.Add(Ui.SectionHeader(PluginFavourites.Heading));
			foreach (var row in starred)
				rows.Add(Row(row));
		}
		foreach (var group in all.Where(r => !registry.IsFavourite(r.Id)).GroupBy(r => r.Group))
		{
			rows.Add(Ui.SectionHeader(group.Key));
			foreach (var row in group)
				rows.Add(Row(row));
		}
		if (filter.Length == 0 && !all.Any(r => r.Group == PluginSeeds.Group))
		{
			rows.Add(Ui.SectionHeader(PluginSeeds.Group));
			rows.Add(Ui.Caption(PluginSeeds.EmptyNote));
		}
		if (filter.Length == 0 && PluginSetAside.List(registry.Store) is { Count: > 0 } setAside)
		{
			rows.Add(Ui.SectionHeader(PluginSetAside.Group));
			rows.Add(Ui.Caption(PluginSetAside.Note));
			foreach (var entry in setAside)
			{
				var grid = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 8 };
				grid.Add(new Label { Text = PluginSetAside.Line(entry), FontSize = 14, TextColor = Ui.Text, LineBreakMode = LineBreakMode.WordWrap });
				var restore = Ui.Action("Restore");
				restore.Clicked += (_, _) =>
				{
					Say(PluginSetAside.Restore(registry.Store, entry.Key).Message);
					Render();
				};
				grid.Add(restore, 1, 0);
				rows.Add(grid);
			}
		}
		foreach (var problem in registry.Problems)
			rows.Add(Ui.Caption("Not loaded: " + problem));
		foreach (var line in PluginParts.Messages.Concat(PluginSeeds.Messages).Concat(FramePhone.Log))
			rows.Add(Ui.Caption(line));
	}

	private View Row(PluginRow row)
	{
		var text = new VerticalStackLayout { Spacing = 2 };
		text.Add(new Label { Text = $"{row.Name}  {row.Version}  [{row.Source}]", FontSize = 14, TextColor = Ui.Text, LineBreakMode = LineBreakMode.WordWrap });
		text.Add(Ui.Caption(row.Summary));
		if (PluginPanelActions.RowNote(row) is { Length: > 0 } note)
			text.Add(Ui.Caption(note));
		var grid = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 8 };
		grid.Add(text, 0);
		var right = new VerticalStackLayout { Spacing = 4, VerticalOptions = LayoutOptions.Center };
		var favourite = registry.IsFavourite(row.Id);
		var star = Ui.Action(favourite ? PluginFavourites.Star + " Favourite" : PluginFavourites.NoStar + " Favourite", favourite ? Ui.Positive : null);
		star.Clicked += (_, _) => Say(registry.SetFavourite(row.Id, !favourite));
		right.Add(star);
		if (row.CanHide)
		{
			var toggle = new Switch { IsToggled = row.Shown, OnColor = Ui.Positive };
			toggle.Toggled += (_, e) =>
			{
				if (e.Value == registry.IsSetShown(row.Id))
					return;
				var line = registry.SetShown(row.Id, e.Value);
				if (registry.IsSetShown(row.Id) != e.Value)
				{
					Say(line);
					toggle.IsToggled = !e.Value;
					return;
				}
				var waits = e.Value && row.Source == PluginRow.SourceInstalled && row.Kind == PluginKind.Panel && FramePhone.Panels.All(p => !string.Equals(p.PluginId, row.Id, StringComparison.OrdinalIgnoreCase));
				Say(waits || row.Kind == PluginKind.Part ? line + " Restart the app for this to take effect." : line);
			};
			right.Add(toggle);
		}
		else
			right.Add(Ui.Caption(PluginPanelActions.FixedLabel(row)));
		if (row.Installed is { } installed)
		{
			var updateFile = Ui.Action(PluginPanelActions.UpdateFromFileButton);
			updateFile.Clicked += Ui.Guard(async () =>
			{
				if (await PickToTempAsync($"Update {installed.Manifest.Name} {installed.Manifest.Version} ({PluginStore.Extension})", async path =>
				{
					var result = await Task.Run(() => PluginPanelActions.UpdateFromFile(registry, installed.Manifest.Id, path, false));
					if (result.Ok)
						registry.Reload();
					return result.Message;
				}, Say) is { } line)
					Say(line);
			}, Say, PluginPanelActions.UpdateFromFileButton);
			right.Add(updateFile);
			if (updates.Address.Length > 0)
			{
				var updateIndex = Ui.Action(PluginPanelActions.UpdateFromIndexButton);
				updateIndex.Clicked += Ui.Guard(async () => Say((await PluginPanelActions.UpdateFromIndexAsync(registry, updates, installed.Manifest.Id)).Message), Say, PluginPanelActions.UpdateFromIndexButton);
				right.Add(updateIndex);
			}
			if (row.CanRemove)
			{
				var remove = Ui.Action(row.Source == PluginRow.SourceReplaced ? "Back to built-in" : "Remove");
				remove.Clicked += (_, _) => Say(PluginPanelActions.Remove(registry, row.Id).Message);
				right.Add(remove);
			}
		}
		grid.Add(right, 1);
		return Ui.Card(grid);
	}

	public static FilePickerFileType PackageTypes { get; } = new(new Dictionary<DevicePlatform, IEnumerable<string>>
	{
		[DevicePlatform.Android] = [PluginPanelActions.MimeType, "application/zip", "application/x-zip-compressed", "application/octet-stream", "*/*"],
		[DevicePlatform.iOS] = ["public.data"],
		[DevicePlatform.MacCatalyst] = ["public.data"],
		[DevicePlatform.WinUI] = [PluginStore.Extension, ".zip"],
	});

	public static Task<string?> PickAndInstallAsync(Action<string>? busy = null) =>
		PickToTempAsync("Add a panel or plug-in (" + PluginStore.Extension + ")", async path =>
		{
			var registry = PluginRegistry.Shared;
			var result = await Task.Run(() => registry.Store.InstallFile(path));
			if (result.Ok)
				registry.Reload();
			var asked = await AskPendingAsync(registry);
			return asked is null ? result.Message : result.Message + Environment.NewLine + asked;
		}, busy);

	public static async Task<string?> AskPendingAsync(PluginRegistry registry)
	{
		var page = Shell.Current?.CurrentPage ?? Application.Current?.Windows.FirstOrDefault()?.Page;
		if (page is null)
			return null;
		var consent = new PluginConsent(registry.Store.Root);
		var lines = new List<string>();
		foreach (var p in consent.Pending(registry.Store.Installed()))
		{
			var request = PluginConsent.Request(p.Manifest, p.Signature, registry.Head);
			var allowed = await MainThread.InvokeOnMainThreadAsync(() => page.DisplayAlert("Plug-in permissions", string.Join(Environment.NewLine, PluginConsent.Lines(request)), PluginConsent.ApproveButton, PluginConsent.DeclineButton));
			var withheld = new HashSet<string>(StringComparer.Ordinal);
			if (allowed)
			{
				foreach (var item in request.Items.Where(i => i.CanWithhold && request.Items.Count > 1))
				{
					if (!await MainThread.InvokeOnMainThreadAsync(() => page.DisplayAlert(p.Manifest.Name, $"Allow {item.Text}?", "Yes", "No")))
						withheld.Add(item.Permission);
				}
			}
			var answer = allowed ? new ConsentAnswer(true, withheld) : ConsentAnswer.No;
			if (consent.Record(p.Manifest, answer) is { } failed)
				lines.Add(failed);
			lines.Add(allowed ? $"{p.Manifest.Name}: permissions allowed.{PluginStore.RestartSentence}" : $"{p.Manifest.Name}: permissions not allowed; it runs without them.");
		}
		return lines.Count == 0 ? null : string.Join(Environment.NewLine, lines);
	}

	private async Task AddAsync()
	{
		if (await PickAndInstallAsync(Say) is { } line)
			Say(line);
	}

	private static async Task<string?> PickToTempAsync(string title, Func<string, Task<string>> use, Action<string>? busy = null)
	{
		var picked = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = title, FileTypes = PackageTypes });
		if (picked is null)
			return null;
		var temp = Path.Combine(FileSystem.CacheDirectory, "plugin-" + Guid.NewGuid().ToString("N")[..8] + PluginStore.Extension);
		try
		{
			await using (var stream = await picked.OpenReadAsync())
			await using (var copy = File.Create(temp))
				await stream.CopyToAsync(copy);
			busy?.Invoke("Installing the plug-in...");
			var line = await use(temp);
			return PluginPanelActions.IsPackageName(picked.FileName) || !line.Contains("not a plug-in package", StringComparison.Ordinal)
				? line
				: $"{line} The file picked is {picked.FileName}; a panel file is named *{PluginStore.Extension}.";
		}
		finally
		{
			try
			{
				File.Delete(temp);
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
			}
		}
	}

	private async Task CheckAsync()
	{
		offers.Clear();
		var (found, message) = await updates.CheckAsync();
		Say(message);
		foreach (var offer in found)
		{
			var e = offer.Entry;
			var text = new VerticalStackLayout { Spacing = 2 };
			text.Add(new Label { Text = offer.InstalledVersion is null ? $"{e.Name}  new: the index offers {e.Version}" : $"{e.Name}  installed {offer.InstalledVersion}, the index offers {e.Version}", FontSize = 14, TextColor = Ui.Text, LineBreakMode = LineBreakMode.WordWrap });
			text.Add(Ui.Caption($"{e.Summary} {e.Size / 1024} KiB from {e.Url}".Trim()));
			var install = Ui.Action(offer.InstalledVersion is null ? "Install" : "Update", Ui.Positive);
			install.Clicked += Ui.Guard(async () => Say((await updates.InstallAsync(e)).Message), Say, e.Name);
			text.Add(install);
			offers.Add(Ui.Card(text));
		}
	}
}
