using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Isleep2late.Files.Services.Documents.DevKit;

namespace Isleep2late.Files.Desktop;

public sealed class DevToolsWindow : Window
{
	static readonly IBrush TextBrush = new SolidColorBrush(Color.Parse("#EAF0FA"));
	static readonly IBrush MutedBrush = new SolidColorBrush(Color.Parse("#93A1BC"));
	static readonly IBrush BaseBrush = new SolidColorBrush(Color.Parse("#0B1220"));

	string? path;
	IReadOnlyList<DevView> views = [];
	DevView? shown;
	readonly TextBlock where = new() { Foreground = TextBrush, FontSize = 13, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap };
	readonly TextBlock status = new() { Foreground = MutedBrush, FontSize = 12, TextWrapping = TextWrapping.Wrap };
	readonly ComboBox viewPicker = new() { MinWidth = 260, PlaceholderText = "View" };
	readonly TextBox body = new() { FontFamily = new FontFamily("monospace"), FontSize = 12, AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.NoWrap, Height = 420, Background = BaseBrush, Foreground = TextBrush };
	readonly TextBox findBox = new() { Watermark = "Manifest string or int attribute", MinWidth = 240 };
	readonly TextBox replaceBox = new() { Watermark = "Replace with", MinWidth = 240 };
	readonly ComboBox formatPicker = new() { ItemsSource = new[] { "Compare only", "IPS", "UPS", "BPS" }, SelectedIndex = 3, MinWidth = 140 };
	readonly StackPanel manifestRow;
	bool busy;

	public DevToolsWindow() : this(null)
	{
	}

	public DevToolsWindow(string? path)
	{
		Title = "IS2L Dev Kit: " + DevKitTools.Title;
		Width = 900;
		Height = 760;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		Background = Brush.Parse("#101726");
		viewPicker.SelectionChanged += (_, _) => Show(viewPicker.SelectedIndex);
		manifestRow = Row(findBox, replaceBox);
		var root = new StackPanel { Spacing = 8, Margin = new Avalonia.Thickness(14) };
		root.Children.Add(new TextBlock { Text = Title, Foreground = TextBrush, FontSize = 16, FontWeight = FontWeight.Bold });
		root.Children.Add(new TextBlock { Text = DevKitTools.Lead, Foreground = MutedBrush, FontSize = 12, TextWrapping = TextWrapping.Wrap });
		root.Children.Add(Row(Btn("Pick a file…", PickAsync), Btn("Zipalign copy", () => Task.Run(() => this.path is { } p ? DevKitTools.ZipAlignFile(p) : "Pick a file first."))));
		root.Children.Add(where);
		root.Children.Add(viewPicker);
		root.Children.Add(body);
		root.Children.Add(manifestRow);
		root.Children.Add(Row(Btn("Save edited copy", SaveAsync)));
		root.Children.Add(new TextBlock { Text = "Compare and patch", Foreground = TextBrush, FontSize = 13 });
		root.Children.Add(Row(formatPicker, Btn("Compare with another file…", CompareAsync), Btn("Apply IPS/BPS/UPS patch…", ApplyAsync)));
		root.Children.Add(status);
		Content = new ScrollViewer { Content = root };
		Show(-1);
		if (path is not null)
			_ = Run(() => Task.Run(() => Load(path)));
	}

	string Load(string p)
	{
		var found = DevKitTools.Inspect(p);
		Avalonia.Threading.Dispatcher.UIThread.Post(() =>
		{
			path = p;
			views = found;
			where.Text = Path.GetFileName(p);
			viewPicker.ItemsSource = views.Select(v => v.Title).ToList();
			viewPicker.SelectedIndex = views.Count > 0 ? 0 : -1;
			Show(viewPicker.SelectedIndex);
		});
		return found.Count == 0 ? "No dev view for this file; use the Hex Editor." : $"{found.Count} view(s).";
	}

	void Show(int i)
	{
		shown = i >= 0 && i < views.Count ? views[i] : null;
		body.Text = shown?.Body ?? "";
		body.IsReadOnly = shown is not { Editable: true } || shown.Kind == DevViewKind.AndroidManifest;
		manifestRow.IsVisible = shown?.Kind == DevViewKind.AndroidManifest;
	}

	Task<string> SaveAsync()
	{
		if (path is not { } p || shown is not { } v)
			return Task.FromResult("Pick a file first.");
		var text = body.Text ?? "";
		var find = findBox.Text;
		var repl = replaceBox.Text;
		return Task.Run(() => DevKitTools.SaveEdited(p, v, text, find, repl));
	}

	async Task<string> PickAsync()
	{
		var p = await PickPathAsync("Open a file for Dev tools");
		return p is null ? "Nothing picked." : await Task.Run(() => Load(p));
	}

	async Task<string> CompareAsync()
	{
		if (path is not { } a)
			return "Pick the first (original) file first.";
		var other = await PickPathAsync("Pick the changed file");
		if (other is null)
			return "Nothing picked.";
		MadePatchFormat? f = formatPicker.SelectedIndex switch { 1 => MadePatchFormat.Ips, 2 => MadePatchFormat.Ups, 3 => MadePatchFormat.Bps, _ => null };
		return await Task.Run(() => DevKitTools.Compare(a, other, f));
	}

	async Task<string> ApplyAsync()
	{
		if (path is not { } target)
			return "Pick the file to patch first.";
		var patch = await PickPathAsync("Pick an IPS, BPS or UPS patch");
		if (patch is null)
			return "Nothing picked.";
		return await Task.Run(() => DevKitTools.Apply(patch, target));
	}

	async Task<string?> PickPathAsync(string title)
	{
		var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, AllowMultiple = false });
		return files.Count == 0 ? null : files[0].TryGetLocalPath();
	}

	static StackPanel Row(params Control[] items)
	{
		var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
		foreach (var i in items)
			p.Children.Add(i);
		return p;
	}

	Button Btn(string text, Func<Task<string>> act)
	{
		var b = new Button { Content = text, FontSize = 12 };
		b.Click += async (_, _) => await Run(act);
		return b;
	}

	async Task Run(Func<Task<string>> act)
	{
		if (busy)
			return;
		busy = true;
		try
		{
			status.Text = await act();
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or FormatException or System.Xml.XmlException or System.Text.Json.JsonException or ArgumentException or IndexOutOfRangeException)
		{
			status.Text = $"That did not work: {ex.Message}";
		}
		finally
		{
			busy = false;
		}
	}
}
