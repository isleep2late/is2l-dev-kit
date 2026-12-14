using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Isleep2late.Files.Services.Scripting;

namespace Isleep2late.Files.Desktop;

public sealed class ScriptConsoleWindow : Window, IScriptUi
{
	private static ScriptConsoleWindow? shown;

	private readonly ScriptConsole console = ScriptConsole.Shared;
	private readonly TextBox output = new()
	{
		IsReadOnly = true,
		AcceptsReturn = true,
		TextWrapping = TextWrapping.NoWrap,
		FontFamily = new FontFamily("monospace"),
		FontSize = 12,
	};
	private readonly TextBox input = new() { Watermark = "help, read 0x0 64, find 4D5A, mem 0xD347 16, run <id>, or a JSON step", FontFamily = new FontFamily("monospace") };
	private readonly ComboBox scripts = new() { MinWidth = 240 };
	private bool queued;

	private ScriptConsoleWindow()
	{
		Title = "Script console (script/1)";
		Width = 820;
		Height = 560;
		var run = new Button { Content = "Run" };
		var stop = new Button { Content = "Stop" };
		var clear = new Button { Content = "Clear" };
		var send = new Button { Content = "Enter" };
		run.Click += (_, _) => { if (scripts.SelectedItem is ScriptEntry e) _ = console.StartAsync(e.Id); };
		stop.Click += (_, _) => { if (scripts.SelectedItem is ScriptEntry e) console.Log("console", console.Stop(e.Id)); };
		clear.Click += (_, _) => console.Clear();
		send.Click += (_, _) => Submit();
		input.KeyDown += (_, e) =>
		{
			if (e.Key == Key.Enter)
			{
				e.Handled = true;
				Submit();
			}
		};
		scripts.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<ScriptEntry>((e, _) => new TextBlock { Text = e is null ? "" : $"{e.Title}  ({e.Source})" });
		var top = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { scripts, run, stop, clear } };
		var bottom = new DockPanel { Children = { send, input } };
		DockPanel.SetDock(send, Dock.Right);
		var root = new DockPanel { Margin = new Thickness(10) };
		DockPanel.SetDock(top, Dock.Top);
		DockPanel.SetDock(bottom, Dock.Bottom);
		root.Children.Add(top);
		root.Children.Add(bottom);
		root.Children.Add(output);
		Content = root;
		console.Dialogs = this;
		console.Changed += Queue;
		Closed += (_, _) =>
		{
			console.Changed -= Queue;
			if (console.Dialogs == this)
				console.Dialogs = null;
			shown = null;
		};
		Refresh();
	}

	public static void Open(Window owner)
	{
		if (shown is not null)
		{
			shown.Activate();
			return;
		}
		shown = new ScriptConsoleWindow();
		shown.Show(owner);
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
		Dispatcher.UIThread.Post(() =>
		{
			queued = false;
			Refresh();
		});
	}

	private void Refresh()
	{
		output.Text = string.Join('\n', console.Lines);
		output.CaretIndex = output.Text.Length;
		var keep = (scripts.SelectedItem as ScriptEntry)?.Id;
		var list = console.Scripts();
		scripts.ItemsSource = list;
		scripts.SelectedItem = list.FirstOrDefault(s => s.Id == keep) ?? list.FirstOrDefault();
	}

	public void Log(string scriptId, string line) => console.Log(scriptId, line);

	public Task<string?> PromptAsync(string title, string message, string? initial, CancellationToken cancellationToken) =>
		Dispatcher.UIThread.InvokeAsync(async () =>
		{
			var box = new TextBox { Text = initial ?? "" };
			string? result = null;
			var dialog = Dialog(title, message, box, () => result = box.Text);
			await dialog.ShowDialog(this);
			return result;
		});

	public Task<bool> ConfirmAsync(string title, string message, CancellationToken cancellationToken) =>
		Dispatcher.UIThread.InvokeAsync(async () =>
		{
			var ok = false;
			await Dialog(title, message, null, () => ok = true).ShowDialog(this);
			return ok;
		});

	public Task<int> ChooseAsync(string title, IReadOnlyList<string> options, CancellationToken cancellationToken) =>
		Dispatcher.UIThread.InvokeAsync(async () =>
		{
			var list = new ListBox { ItemsSource = options, MaxHeight = 300 };
			var picked = -1;
			await Dialog(title, "", list, () => picked = list.SelectedIndex).ShowDialog(this);
			return picked;
		});

	private static Window Dialog(string title, string message, Control? body, Action accept)
	{
		var window = new Window { Title = title, Width = 420, SizeToContent = SizeToContent.Height, CanResize = false };
		var ok = new Button { Content = "OK", IsDefault = true };
		var cancel = new Button { Content = "Cancel", IsCancel = true };
		ok.Click += (_, _) => { accept(); window.Close(); };
		cancel.Click += (_, _) => window.Close();
		var panel = new StackPanel { Margin = new Thickness(14), Spacing = 8 };
		if (message.Length > 0)
			panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
		if (body is not null)
			panel.Children.Add(body);
		panel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, cancel } });
		window.Content = panel;
		return window;
	}
}
