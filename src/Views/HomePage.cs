using Isleep2late.Files.Services;
using Isleep2late.Files.Services.Plugins;

namespace Isleep2late.Files.Views;

public sealed class HomePage : ContentPage
{
	public const string AddedMark = "\U0001F9E9  ";
	public const string SearchHint = "Find a panel";
	public const string NothingShown = "Every panel is hidden. Open Plug-ins and switch on the ones you want.";
	public const string NothingFound = "No panel matches the search.";
	public const string AllPanels = "All panels";
	public const string PanelsHeading = "Panels";
	public const string FrameHeading = "Frame";

	private readonly PluginRegistry registry = PluginRegistry.Shared;
	private readonly VerticalStackLayout panels = new() { Spacing = 6 };
	private readonly Label status = new() { FontSize = 12, TextColor = Ui.Accent, LineBreakMode = LineBreakMode.WordWrap, IsVisible = false };
	private readonly Label empty = Ui.Caption(NothingShown);
	private readonly Entry search = new() { Placeholder = SearchHint, TextColor = Ui.Text, PlaceholderColor = Ui.Muted, BackgroundColor = Ui.SurfaceAlt, ReturnType = ReturnType.Search };
	private bool listening;

	public HomePage()
	{
		Title = HostInfo.ProductName;
		BackgroundColor = Ui.Bg;
		search.TextChanged += (_, _) => Render();
		search.Completed += Ui.Guard(OpenFirstAsync, Say, SearchHint);
		var add = Ui.Action(PluginPanelActions.AddPanelButton, Ui.Positive);
		add.Clicked += Ui.Guard(AddAsync, Say, PluginPanelActions.AddPanelButton);
		var arrange = Ui.Action(PanelOrder.ArrangeButton);
		arrange.Clicked += Ui.Guard(() => Navigation.PushAsync(new PanelOrderPage(ArrangeViews())), Say, PanelOrder.ArrangeButton);
		var plugins = Ui.Action(AddedMark + FrameBuiltins.PluginsTitle);
		plugins.Clicked += Ui.Guard(() => Navigation.PushAsync(new PluginsPage()), Say, FrameBuiltins.PluginsTitle);
		var body = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(12) };
		body.Add(Ui.SectionHeader(PanelsHeading));
		body.Add(empty);
		body.Add(panels);
		body.Add(Ui.SectionHeader(FrameHeading));
		body.Add(add);
		body.Add(arrange);
		body.Add(plugins);
		body.Add(Ui.Caption($"{HostInfo.ProductName} {HostInfo.ProductVersion} (frame {FrameVersion.Value}). {HostInfo.About}"));
		var pinned = new VerticalStackLayout { Spacing = 4, Padding = new Thickness(12, 8, 12, 4) };
		pinned.Add(search);
		pinned.Add(status);
		var page = new Grid { RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star)] };
		page.Add(pinned, 0, 0);
		page.Add(new ScrollView { Content = body }, 0, 1);
		Content = page;
	}

	public static IReadOnlyList<OrderRow> ArrangeRows() => FramePanelRows.Rows(PluginRegistry.Shared, FramePhone.Panels);

	public static IReadOnlyList<(string Name, Func<IReadOnlyList<OrderRow>> Rows)> ArrangeViews() => [(AllPanels, ArrangeRows)];

	protected override void OnAppearing()
	{
		base.OnAppearing();
		if (!listening)
		{
			listening = true;
			registry.Changed += OnChanged;
			FramePhone.Said += OnSaid;
		}
		if (FramePhone.TakeLastLine() is { Length: > 0 } line)
			Say(line);
		Render();
	}

	protected override void OnDisappearing()
	{
		if (listening)
		{
			listening = false;
			registry.Changed -= OnChanged;
			FramePhone.Said -= OnSaid;
		}
		base.OnDisappearing();
	}

	private void OnChanged() => MainThread.BeginInvokeOnMainThread(Render);

	private void OnSaid(string line) => MainThread.BeginInvokeOnMainThread(() => Say(FramePhone.TakeLastLine() is { Length: > 0 } taken ? taken : line));

	private void Say(string text)
	{
		status.Text = text;
		status.IsVisible = text.Length > 0;
	}

	private IReadOnlyList<FramePanel> Found(out int shownCount)
	{
		var shown = FramePanelRows.Arranged(registry, FramePhone.Panels).Where(p => FramePanelRows.Shown(registry, p)).ToList();
		shownCount = shown.Count;
		return FramePanelRows.Matching(shown, search.Text);
	}

	private void Render()
	{
		var found = Found(out var shownCount);
		panels.Clear();
		foreach (var panel in found)
		{
			var button = Ui.Action(panel.Added is null ? panel.Title : AddedMark + panel.Title, Ui.SurfaceAlt);
			button.Clicked += Ui.Guard(() => OpenAsync(panel), Say, panel.Title);
			panels.Add(button);
		}
		empty.IsVisible = found.Count == 0;
		empty.Text = shownCount == 0 ? NothingShown : NothingFound;
	}

	private Task OpenFirstAsync() =>
		Found(out _) is { Count: > 0 } found ? OpenAsync(found[0]) : Task.CompletedTask;

	private Task OpenAsync(FramePanel panel)
	{
		if (panel.Added is { } added)
			return Navigation.PushAsync(PanelPage(added, Navigation));
		if (string.Equals(panel.Key, FrameBuiltins.HexPanel, StringComparison.OrdinalIgnoreCase))
			return Navigation.PushAsync(new HexEditorPage());
		if (string.Equals(panel.Key, FrameBuiltins.FilesPanel, StringComparison.OrdinalIgnoreCase))
			return Navigation.PushAsync(new FilesPage());
		if (string.Equals(panel.Key, FrameBuiltins.RePanel, StringComparison.OrdinalIgnoreCase))
			return Navigation.PushAsync(new RePage());
		if (string.Equals(panel.Key, FrameBuiltins.MemoryPanel, StringComparison.OrdinalIgnoreCase))
			return Navigation.PushAsync(new MemoryToolsPage());
		if (string.Equals(panel.Key, FrameBuiltins.ScriptsPanel, StringComparison.OrdinalIgnoreCase))
			return Navigation.PushAsync(new ScriptConsolePage());
		Say($"{panel.Title}: this build has no such tool.");
		return Task.CompletedTask;
	}

	private static ContentPage PanelPage(LoadedPanel panel, INavigation navigation)
	{
		View content;
		try
		{
			var made = panel.Spec.Create();
			content = made is Is2l.Host.IPanelProvider described ? PhonePanelAsk.ViewOf(panel, described) : made as View ?? Problem($"{panel.PluginName}: the panel is not a phone view.");
		}
		catch (Exception ex)
		{
			content = Problem($"{panel.PluginName}: the panel failed to open ({ex.GetType().Name}: {ex.Message}).");
		}
		var page = new ContentPage { Title = panel.Spec.Title, BackgroundColor = Ui.Bg, Content = new ScrollView { Content = content } };
		if (content is Isleep2late.Render.PhonePanelView drawn)
		{
			void Left() => page.Dispatcher.Dispatch(() =>
			{
				if (!navigation.NavigationStack.Contains(page))
					drawn.Dispose();
			});
			page.Disappearing += (_, _) => Left();
			page.NavigatedFrom += (_, _) => Left();
			page.Unloaded += (_, _) => Left();
		}
		return page;
	}

	private static Label Problem(string text) =>
		new() { Text = text, TextColor = Ui.Accent, LineBreakMode = LineBreakMode.WordWrap, Margin = new Thickness(16) };

	private async Task AddAsync()
	{
		if (await PluginsPage.PickAndInstallAsync(Say) is { } line)
			Say(line);
	}
}
