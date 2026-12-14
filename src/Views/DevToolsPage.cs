using Isleep2late.Files.Services.Documents.DevKit;

namespace Isleep2late.Files.Views;

public sealed class DevToolsPage : ContentPage
{
	string? path;
	IReadOnlyList<DevView> views = [];
	DevView? shown;
	readonly Label where = new() { FontAttributes = FontAttributes.Bold, FontSize = 14 };
	readonly Label status = new() { FontSize = 12, TextColor = Colors.Gray };
	readonly Picker viewPicker = new() { Title = "View" };
	readonly Editor body = new() { FontFamily = "monospace", FontSize = 12, HeightRequest = 420, AutoSize = EditorAutoSizeOption.Disabled };
	readonly Entry findBox = new() { Placeholder = "Manifest string or int attribute", WidthRequest = 220 };
	readonly Entry replaceBox = new() { Placeholder = "Replace with", WidthRequest = 220 };
	readonly Picker formatPicker = new() { Title = "Patch format", ItemsSource = new[] { "Compare only", "IPS", "UPS", "BPS" }, SelectedIndex = 3 };
	bool busy;

	public DevToolsPage(string? path)
	{
		this.path = path;
		Title = DevKitTools.Title;
		viewPicker.SelectedIndexChanged += (_, _) => Show(viewPicker.SelectedIndex);
		var stack = new VerticalStackLayout { Padding = 12, Spacing = 8 };
		stack.Add(new Label { Text = "IS2L Dev Kit: " + DevKitTools.Title, FontSize = 18, FontAttributes = FontAttributes.Bold });
		stack.Add(new Label { Text = DevKitTools.Lead, FontSize = 12 });
		stack.Add(Wrap(Btn("Pick a file", PickAsync), Btn("Zipalign copy", () => Task.Run(() => path is null ? "Pick a file first." : DevKitTools.ZipAlignFile(path)))));
		stack.Add(where);
		stack.Add(viewPicker);
		stack.Add(body);
		stack.Add(Wrap(findBox, replaceBox));
		stack.Add(Wrap(Btn("Save edited copy", SaveAsync)));
		stack.Add(new Label { Text = "Compare and patch", FontSize = 14 });
		stack.Add(Wrap(formatPicker, Btn("Compare with another file", CompareAsync), Btn("Apply IPS/BPS/UPS patch", ApplyAsync)));
		stack.Add(status);
		Content = new ScrollView { Content = stack };
		if (path is not null)
			_ = Run(() => Task.Run(() => Load(path)));
	}

	string Load(string p)
	{
		path = p;
		views = DevKitTools.Inspect(p);
		MainThread.BeginInvokeOnMainThread(() =>
		{
			where.Text = Path.GetFileName(p);
			viewPicker.ItemsSource = views.Select(v => v.Title).ToList();
			viewPicker.SelectedIndex = views.Count > 0 ? 0 : -1;
			Show(viewPicker.SelectedIndex);
		});
		return views.Count == 0 ? "No dev view for this file; use the Hex Editor." : $"{views.Count} view(s).";
	}

	void Show(int i)
	{
		shown = i >= 0 && i < views.Count ? views[i] : null;
		body.Text = shown?.Body ?? "";
		body.IsReadOnly = shown is not { Editable: true } || shown.Kind == DevViewKind.AndroidManifest;
		findBox.IsVisible = replaceBox.IsVisible = shown?.Kind == DevViewKind.AndroidManifest;
	}

	Task<string> SaveAsync() => path is null || shown is null
		? Task.FromResult("Pick a file first.")
		: Task.Run(() => DevKitTools.SaveEdited(path, shown, body.Text ?? "", findBox.Text, replaceBox.Text));

	async Task<string> PickAsync()
	{
		var p = await PickPathAsync("Open a file for Dev tools");
		return p is null ? "Nothing picked." : await Task.Run(() => Load(p));
	}

	async Task<string> CompareAsync()
	{
		if (path is null)
			return "Pick the first (original) file first.";
		var other = await PickPathAsync("Pick the changed file");
		if (other is null)
			return "Nothing picked.";
		MadePatchFormat? f = formatPicker.SelectedIndex switch { 1 => MadePatchFormat.Ips, 2 => MadePatchFormat.Ups, 3 => MadePatchFormat.Bps, _ => null };
		var a = path;
		return await Task.Run(() => DevKitTools.Compare(a, other, f));
	}

	async Task<string> ApplyAsync()
	{
		if (path is null)
			return "Pick the file to patch first.";
		var patch = await PickPathAsync("Pick an IPS, BPS or UPS patch");
		if (patch is null)
			return "Nothing picked.";
		var target = path;
		return await Task.Run(() => DevKitTools.Apply(patch, target));
	}

	static async Task<string?> PickPathAsync(string title)
	{
		var picked = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = title });
		if (picked is null)
			return null;
		if (!string.IsNullOrEmpty(picked.FullPath) && File.Exists(picked.FullPath))
			return picked.FullPath;
		var folder = Path.Combine(FileSystem.CacheDirectory, "devtools", Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(folder);
		var dest = Path.Combine(folder, Services.Documents.FilesWorkbench.SafeName(picked.FileName));
		await using var src = await picked.OpenReadAsync();
		await using var dst = File.Create(dest);
		await src.CopyToAsync(dst);
		return dest;
	}

	static FlexLayout Wrap(params View[] items)
	{
		var f = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
		foreach (var v in items)
		{
			v.Margin = new Thickness(0, 0, 6, 6);
			f.Add(v);
		}
		return f;
	}

	Button Btn(string text, Func<Task<string>> act)
	{
		var b = new Button { Text = text, FontSize = 12 };
		b.Clicked += async (_, _) => await Run(act);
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
