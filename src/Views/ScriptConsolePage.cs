using Isleep2late.Files.Services.Scripting;

namespace Isleep2late.Files.Views;

public sealed class ScriptConsolePage : ContentPage, IScriptUi
{
	public const string PanelTitle = "Script console";

	private readonly ScriptConsole console = ScriptConsole.Shared;
	private readonly Label output = new() { FontFamily = "monospace", FontSize = 11, LineBreakMode = LineBreakMode.CharacterWrap };
	private readonly ScrollView scroller;
	private readonly Entry input = new() { Placeholder = "help, read 0x0 64, find 4D5A, run <id>", ReturnType = ReturnType.Send };
	private readonly Picker scripts = new() { Title = "Installed scripts" };
	private IReadOnlyList<ScriptEntry> entries = [];
	private bool queued;

	public ScriptConsolePage()
	{
		Title = PanelTitle;
		BackgroundColor = Ui.Bg;
		output.TextColor = Ui.Text;
		input.TextColor = Ui.Text;
		input.PlaceholderColor = Ui.Muted;
		input.BackgroundColor = Ui.SurfaceAlt;
		scripts.TextColor = Ui.Text;
		input.Completed += (_, _) => Submit();
		var send = Ui.Action("Enter");
		send.Clicked += (_, _) => Submit();
		var run = Ui.Action("Run", Ui.Positive);
		run.Clicked += (_, _) =>
		{
			if (scripts.SelectedIndex >= 0 && scripts.SelectedIndex < entries.Count)
				_ = console.StartAsync(entries[scripts.SelectedIndex].Id);
		};
		var stop = Ui.Action("Stop");
		stop.Clicked += (_, _) =>
		{
			if (scripts.SelectedIndex >= 0 && scripts.SelectedIndex < entries.Count)
				console.Log("console", console.Stop(entries[scripts.SelectedIndex].Id));
		};
		var clear = Ui.Action("Clear");
		clear.Clicked += (_, _) => console.Clear();
		scroller = new ScrollView { Content = output };
		var buttons = new HorizontalStackLayout { Spacing = 6 };
		buttons.Add(run);
		buttons.Add(stop);
		buttons.Add(clear);
		var entryRow = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], ColumnSpacing = 6 };
		entryRow.Add(input, 0, 0);
		entryRow.Add(send, 1, 0);
		var page = new Grid
		{
			Padding = new Thickness(10),
			RowSpacing = 6,
			RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto)],
		};
		page.Add(scripts, 0, 0);
		page.Add(buttons, 0, 1);
		page.Add(scroller, 0, 2);
		page.Add(entryRow, 0, 3);
		Content = page;
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		console.Dialogs = this;
		console.Changed += Queue;
		Refresh();
	}

	protected override void OnDisappearing()
	{
		console.Changed -= Queue;
		if (console.Dialogs == this)
			console.Dialogs = null;
		base.OnDisappearing();
	}

	private void Submit()
	{
		var text = input.Text;
		input.Text = "";
		_ = console.SubmitAsync(text);
	}

	private void Queue()
	{
		if (queued)
			return;
		queued = true;
		Dispatcher.Dispatch(() =>
		{
			queued = false;
			Refresh();
		});
	}

	private void Refresh()
	{
		output.Text = string.Join('\n', console.Lines);
		var keep = scripts.SelectedIndex >= 0 && scripts.SelectedIndex < entries.Count ? entries[scripts.SelectedIndex].Id : null;
		entries = console.Scripts();
		scripts.ItemsSource = entries.Select(e => $"{e.Title} ({e.Source})").ToList();
		var at = entries.ToList().FindIndex(e => e.Id == keep);
		scripts.SelectedIndex = at >= 0 ? at : entries.Count > 0 ? 0 : -1;
		_ = scroller.ScrollToAsync(output, ScrollToPosition.End, false);
	}

	public void Log(string scriptId, string line) => console.Log(scriptId, line);

	public Task<string?> PromptAsync(string title, string message, string? initial, CancellationToken cancellationToken) =>
		MainThread.InvokeOnMainThreadAsync(() => DisplayPromptAsync(title, message, "OK", "Cancel", initialValue: initial ?? ""));

	public Task<bool> ConfirmAsync(string title, string message, CancellationToken cancellationToken) =>
		MainThread.InvokeOnMainThreadAsync(() => DisplayAlert(title, message, "OK", "Cancel"));

	public Task<int> ChooseAsync(string title, IReadOnlyList<string> options, CancellationToken cancellationToken) =>
		MainThread.InvokeOnMainThreadAsync(async () =>
		{
			var picked = await DisplayActionSheet(title, "Cancel", null, options.ToArray());
			return picked is null ? -1 : options.ToList().IndexOf(picked);
		});
}
