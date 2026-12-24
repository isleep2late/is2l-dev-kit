using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Isleep2late.Files.Desktop;

internal static class EditorUi
{
	public static readonly IBrush Ink = new SolidColorBrush(Color.Parse("#EAF0FA"));
	public static readonly IBrush Muted = new SolidColorBrush(Color.Parse("#93A1BC"));
	public static readonly IBrush Header = new SolidColorBrush(Color.Parse("#E4572E"));
	public static readonly IBrush Good = new SolidColorBrush(Color.Parse("#2FA36B"));
	public static readonly IBrush Amber = new SolidColorBrush(Color.Parse("#E4B02E"));
	public static readonly IBrush Key = new SolidColorBrush(Color.Parse("#1F2A40"));
	public static readonly IBrush CardFill = new SolidColorBrush(Color.Parse("#111A2C"));
	public static readonly IBrush Field = new SolidColorBrush(Color.Parse("#0B1220"));

	public static void Frame(Window window, Window? owner, string title, double width, double height)
	{
		window.Title = $"{Isleep2late.Files.Services.HostInfo.ProductName} - {title}";
		if (owner is not null)
			window.Icon = owner.Icon;
		window.Width = width;
		window.Height = height;
		window.Background = Field;
		window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
		KeepOnScreen(window);
	}

	public static void KeepOnScreen(Window window)
	{
		window.Opened += (_, _) =>
		{
			if (window.WindowState != WindowState.Normal || window.Screens.ScreenFromWindow(window) is not { } screen)
				return;
			var scale = screen.Scaling > 0 ? screen.Scaling : 1;
			var area = screen.WorkingArea;
			var client = window.ClientSize;
			var frame = window.FrameSize ?? client;
			var extraWidth = Math.Max(0, frame.Width - client.Width);
			var extraHeight = Math.Max(0, frame.Height - client.Height);
			var width = Math.Min(client.Width, area.Width / scale - extraWidth);
			var height = Math.Min(client.Height, area.Height / scale - extraHeight);
			if (width >= client.Width && height >= client.Height && !OperatingSystem.IsWindows())
				return;
			if (width < client.Width)
				window.Width = Math.Max(window.MinWidth, width);
			if (height < client.Height)
				window.Height = Math.Max(window.MinHeight, height);
			var x = Math.Max(area.X, Math.Min(window.Position.X, area.Right - (int)Math.Ceiling((width + extraWidth) * scale)));
			var y = Math.Max(area.Y, Math.Min(window.Position.Y, area.Bottom - (int)Math.Ceiling((height + extraHeight) * scale)));
			if (x != window.Position.X || y != window.Position.Y)
				window.Position = new PixelPoint(x, y);
		};
	}

	public static TextBlock Section(string text) => new()
	{
		Text = text.ToUpperInvariant(),
		FontSize = 12,
		FontWeight = FontWeight.Bold,
		Foreground = Header,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0, 12, 0, 2),
	};

	public static TextBlock Heading(string text) => new()
	{
		Text = text,
		FontSize = 18,
		FontWeight = FontWeight.Bold,
		Foreground = Ink,
		TextWrapping = TextWrapping.Wrap,
	};

	public static TextBlock Caption(string text) => new()
	{
		Text = text,
		FontSize = 12,
		Foreground = Muted,
		TextWrapping = TextWrapping.Wrap,
	};

	public static TextBlock Line(string text) => new()
	{
		Text = text,
		FontSize = 13,
		Foreground = Ink,
		TextWrapping = TextWrapping.Wrap,
	};

	public static TextBlock Status() => new()
	{
		FontSize = 12,
		FontWeight = FontWeight.Bold,
		Foreground = Amber,
		TextWrapping = TextWrapping.Wrap,
		IsVisible = false,
	};

	public static void Say(TextBlock status, string? text)
	{
		status.Text = text ?? string.Empty;
		status.IsVisible = !string.IsNullOrWhiteSpace(text);
	}

	public static Border Card(Control child) => new()
	{
		Background = CardFill,
		CornerRadius = new CornerRadius(8),
		Padding = new Thickness(10),
		Margin = new Thickness(0, 2, 0, 2),
		Child = child,
	};

	public static StackPanel Stack(double spacing = 4) => new() { Spacing = spacing };

	public static Button Act(string text, Action click, IBrush? fill = null)
	{
		var button = new Button
		{
			Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap },
			Background = fill ?? Key,
			Foreground = fill is null ? Ink : Brushes.White,
			Padding = new Thickness(12, 6),
			Margin = new Thickness(0, 2, 6, 2),
			HorizontalAlignment = HorizontalAlignment.Left,
			CornerRadius = new CornerRadius(6),
		};
		button.Click += (_, _) => click();
		return button;
	}

	public static Button ActAsync(string text, Func<Task> click, Action<string> fail, IBrush? fill = null)
	{
		var button = Act(text, () => { }, fill);
		button.Click += async (_, _) =>
		{
			button.IsEnabled = false;
			try
			{
				await click();
			}
			catch (Exception ex)
			{
				fail($"{text} did not work: {ex.Message}");
			}
			finally
			{
				button.IsEnabled = true;
			}
		};
		return button;
	}

	public static WrapPanel Buttons(params Control[] buttons)
	{
		var panel = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
		foreach (var button in buttons)
			panel.Children.Add(button);
		return panel;
	}

	public static Grid Row(string label, Control editor)
	{
		var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("180,*"), Margin = new Thickness(0, 2, 0, 2) };
		var text = new TextBlock
		{
			Text = label,
			FontSize = 13,
			Foreground = Ink,
			VerticalAlignment = VerticalAlignment.Center,
			TextWrapping = TextWrapping.Wrap,
		};
		Grid.SetColumn(text, 0);
		Grid.SetColumn(editor, 1);
		grid.Children.Add(text);
		grid.Children.Add(editor);
		return grid;
	}

	public static Grid ReadOnlyRow(string label, string value) => Row(label, new SelectableTextBlock
	{
		Text = value,
		FontSize = 13,
		Foreground = Muted,
		VerticalAlignment = VerticalAlignment.Center,
		TextWrapping = TextWrapping.Wrap,
	});

	public static TextBox Box(string? text, string? hint = null, int maxLength = 0) => new()
	{
		Text = text ?? string.Empty,
		PlaceholderText = hint,
		Background = Field,
		Foreground = Ink,
		MinWidth = 140,
		MaxLength = maxLength,
		HorizontalAlignment = HorizontalAlignment.Stretch,
	};

	public static TextBox Area(string? text, string? hint = null) => new()
	{
		Text = text ?? string.Empty,
		PlaceholderText = hint,
		AcceptsReturn = true,
		TextWrapping = TextWrapping.Wrap,
		MinHeight = 140,
		Background = Field,
		Foreground = Ink,
		FontFamily = new FontFamily("monospace"),
	};

	public static Button PickButton(string shown) => new()
	{
		Content = new TextBlock { Text = shown, TextWrapping = TextWrapping.Wrap },
		HorizontalAlignment = HorizontalAlignment.Stretch,
		HorizontalContentAlignment = HorizontalAlignment.Left,
		Background = Key,
		Foreground = Ink,
		Padding = new Thickness(10, 5),
	};

	public static void SetShown(Button button, string shown) =>
		button.Content = new TextBlock { Text = shown, TextWrapping = TextWrapping.Wrap };

	public static CheckBox Flag(string label, bool on) => new()
	{
		Content = new TextBlock { Text = label, Foreground = Ink, TextWrapping = TextWrapping.Wrap },
		IsChecked = on,
	};

	public static ScrollViewer Scroll(Control content) => new()
	{
		Content = content,
		HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
	};
}
