using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Isleep2late.Files.Services;

namespace Isleep2late.Files.Desktop;

internal sealed class EditorDialog : Window
{
	private EditorDialog(string title, double width)
	{
		Title = title;
		Width = width;
		SizeToContent = SizeToContent.Height;
		MaxHeight = 760;
		CanResize = false;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		Background = EditorUi.Field;
	}

	public static async Task<bool> ConfirmAsync(Window owner, string title, string body, string yes, string no = "Cancel") =>
		await ChooseAsync(owner, title, body, [yes, no]) == 0;

	public static async Task AlertAsync(Window owner, string title, string body) =>
		await ChooseAsync(owner, title, body, ["OK"]);

	public static async Task<int> ChooseAsync(Window owner, string title, string body, IReadOnlyList<string> options)
	{
		var dialog = new EditorDialog(title, 600);
		var stack = new StackPanel { Spacing = 10, Margin = new Thickness(16) };
		stack.Children.Add(new TextBlock { Text = title, FontSize = 12, FontWeight = FontWeight.Bold, Foreground = EditorUi.Header, TextWrapping = TextWrapping.Wrap });
		if (!string.IsNullOrWhiteSpace(body))
			stack.Children.Add(new ScrollViewer
			{
				MaxHeight = 520,
				Content = new SelectableTextBlock { Text = body, FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = EditorUi.Ink },
			});
		var row = new Grid { ColumnSpacing = 6 };
		for (var i = 0; i < options.Count; i++)
		{
			row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
			var index = i;
			var button = new Button
			{
				Content = new TextBlock { Text = options[i], TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center },
				Background = i == 0 ? EditorUi.Header : EditorUi.Key,
				Foreground = i == 0 ? Brushes.White : EditorUi.Ink,
				HorizontalAlignment = HorizontalAlignment.Stretch,
				HorizontalContentAlignment = HorizontalAlignment.Center,
			};
			button.Click += (_, _) => dialog.Close((int?) index);
			Grid.SetColumn(button, i);
			row.Children.Add(button);
		}
		stack.Children.Add(row);
		dialog.Content = stack;
		var picked = await dialog.ShowDialog<int?>(owner);
		return picked ?? -1;
	}

	public static async Task<string?> PromptAsync(Window owner, string title, string body, string? initial)
	{
		var dialog = new EditorDialog(title, 480);
		var stack = new StackPanel { Spacing = 10, Margin = new Thickness(16) };
		stack.Children.Add(new TextBlock { Text = title, FontSize = 12, FontWeight = FontWeight.Bold, Foreground = EditorUi.Header, TextWrapping = TextWrapping.Wrap });
		if (!string.IsNullOrWhiteSpace(body))
			stack.Children.Add(EditorUi.Caption(body));
		var box = EditorUi.Box(initial);
		stack.Children.Add(box);
		var ok = new Button { Content = "OK", Background = EditorUi.Header, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
		var cancel = new Button { Content = "Cancel", Background = EditorUi.Key, Foreground = EditorUi.Ink, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
		ok.Click += (_, _) => dialog.Close(box.Text ?? string.Empty);
		cancel.Click += (_, _) => dialog.Close(null);
		box.KeyDown += (_, e) =>
		{
			if (e.Key == Key.Enter)
				dialog.Close(box.Text ?? string.Empty);
		};
		var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 6 };
		Grid.SetColumn(cancel, 1);
		row.Children.Add(ok);
		row.Children.Add(cancel);
		stack.Children.Add(row);
		dialog.Content = stack;
		dialog.Opened += (_, _) => box.Focus();
		return await dialog.ShowDialog<string?>(owner);
	}
}
