using Isleep2late.Files.Services.Documents.DevKit;
using Isleep2late.Files.Services;
using Isleep2late.Files.Services.Documents;

namespace Isleep2late.Files.Views;

public sealed class FilesPage : ContentPage
{
	static FilesWorkbench? shared;

	public static FilesWorkbench Shared
	{
		get
		{
			if (shared is null)
			{
				var root = Path.Combine(AppPaths.AppDataDirectory, "documents");
				var service = new DocumentService(root);
				DocumentDialogs.Wire(service, PickPathAsync, SavePathAsync, ShareAsync);
				shared = new FilesWorkbench(service, Path.Combine(root, "work"));
			}
			return shared;
		}
	}

	public static FilesPage? Shown { get; private set; }

	readonly FilesWorkbench bench;
	readonly Label where = new() { FontAttributes = FontAttributes.Bold, FontSize = 14 };
	readonly Label status = new() { FontSize = 12, TextColor = Colors.Gray };
	readonly CollectionView entries = new() { SelectionMode = SelectionMode.Single, HeightRequest = 320 };
	readonly CollectionView notes = new() { HeightRequest = 160 };
	readonly Entry noteOffset = new() { Placeholder = "Offset (0x1A0)", WidthRequest = 130 };
	readonly Entry noteText = new() { Placeholder = "Note", HorizontalOptions = LayoutOptions.Fill };
	HexHandOff? handOff;
	bool busy;

	public FilesPage() : this(Shared)
	{
	}

	public FilesPage(FilesWorkbench bench)
	{
		this.bench = bench;
		Title = "Files";
		entries.ItemTemplate = new DataTemplate(() =>
		{
			var l = new Label { Padding = new Thickness(4, 8), FontSize = 13 };
			l.SetBinding(Label.TextProperty, new Binding(".", converter: new EntryText()));
			return l;
		});
		notes.ItemTemplate = new DataTemplate(() =>
		{
			var l = new Label { FontSize = 12 };
			l.SetBinding(Label.TextProperty, new Binding(".", converter: new NoteText()));
			return l;
		});
		entries.SelectionChanged += async (_, e) =>
		{
			if (e.CurrentSelection.FirstOrDefault() is WorkbenchEntry { Directory: false } w)
				await Run(ct => bench.OpenEntryAsync(w.Path, ct));
		};
		var stack = new VerticalStackLayout { Padding = 12, Spacing = 8 };
		stack.Add(new Label { Text = FilesWorkbench.Title, FontSize = 18, FontAttributes = FontAttributes.Bold });
		stack.Add(new Label { Text = FilesWorkbench.Lead, FontSize = 12 });
		stack.Add(Wrap(Btn("Pick a file", PickAsync), Btn("Up", bench.UpAsync), Btn("Confirm editing", _ => Task.FromResult(bench.ConfirmEditing())), Btn("Discard / close", _ => Task.FromResult(bench.Discard()))));
		stack.Add(where);
		stack.Add(entries);
		stack.Add(Wrap(Btn("Edit in Hex Editor", SendToHexAsync), Btn("Take back Hex edits", TakeBackAsync), Btn("Save / Repack", bench.SaveAsync), Btn("Save as", SaveAsAsync), Btn(DevKitTools.Title, OpenDevToolsAsync)));
		stack.Add(new Label { Text = "Notes (kept by file hash)", FontSize = 14 });
		stack.Add(notes);
		stack.Add(Wrap(noteOffset, noteText));
		stack.Add(Wrap(Btn("Add note", _ => Task.FromResult(bench.AddNote(noteOffset.Text ?? "", noteText.Text ?? ""))), Btn("Export notes", ct => bench.ExportNotesAsync(null, ct))));
		stack.Add(status);
		Content = new ScrollView { Content = stack };
		Render();
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		Shown = this;
		Render();
	}

	protected override void OnDisappearing()
	{
		base.OnDisappearing();
		if (Shown == this)
			Shown = null;
	}

	public Task OpenAsync(string path) => Run(ct => bench.OpenAsync(path, ct));

	public static Task OpenIncomingAsync(IReadOnlyList<string> paths) => MainThread.InvokeOnMainThreadAsync(async () =>
	{
		if (paths.Count == 0)
			return;
		var page = Shown;
		if (page is null && Shell.Current is { } shell)
		{
			page = new FilesPage();
			await shell.Navigation.PushAsync(page);
		}
		if (page is not null)
			await page.OpenAsync(paths[0]);
	});

	static FlexLayout Wrap(params View[] views)
	{
		var f = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
		foreach (var v in views)
		{
			v.Margin = new Thickness(0, 0, 6, 6);
			f.Add(v);
		}
		return f;
	}

	Button Btn(string text, Func<CancellationToken, Task<string>> act)
	{
		var b = new Button { Text = text, FontSize = 12 };
		b.Clicked += async (_, _) => await Run(act);
		return b;
	}

	async Task Run(Func<CancellationToken, Task<string>> act)
	{
		if (busy)
			return;
		busy = true;
		try
		{
			status.Text = await act(CancellationToken.None);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DocumentRefusedException or InvalidDataException or InvalidOperationException)
		{
			status.Text = ex.Message;
		}
		finally
		{
			busy = false;
			Render();
		}
	}

	void Render()
	{
		where.Text = bench.Describe();
		entries.ItemsSource = bench.Entries.ToList();
		entries.IsVisible = bench.IsContainer;
		notes.ItemsSource = bench.Notes().ToList();
	}

	async Task<string> PickAsync(CancellationToken ct)
	{
		var picked = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Open any file" });
		if (picked is null)
			return "Nothing picked.";
		return await bench.OpenAsync(await LocalPathAsync(picked, bench.WorkFolder, ct), ct);
	}

	static async Task<string> LocalPathAsync(FileResult picked, string workFolder, CancellationToken ct)
	{
		var path = picked.FullPath;
		if (string.IsNullOrEmpty(path) || !File.Exists(path))
		{
			Directory.CreateDirectory(workFolder);
			path = Path.Combine(workFolder, FilesWorkbench.SafeName(picked.FileName));
			await using var src = await picked.OpenReadAsync();
			await using var dst = File.Create(path);
			await src.CopyToAsync(dst, ct);
		}
		return path;
	}

	static string ExportPath(string name)
	{
		var folder = Path.Combine(AppPaths.UserFilesDirectory, "files", "exports");
		Directory.CreateDirectory(folder);
		return Path.Combine(folder, FilesWorkbench.SafeName(name.Trim()));
	}

	const string SaveAsQuestion = "File name for the copy (kept in the app's Files exports folder, then offered to share):";

	static Task<string?> PickPathAsync(CancellationToken ct) => MainThread.InvokeOnMainThreadAsync(async () =>
	{
		var picked = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Open a file for a plug-in" });
		return picked is null ? null : await LocalPathAsync(picked, Shared.WorkFolder, ct);
	});

	static Task<string?> SavePathAsync(string suggested) => MainThread.InvokeOnMainThreadAsync(async () =>
	{
		if ((Shell.Current?.CurrentPage ?? Application.Current?.Windows.FirstOrDefault()?.Page) is not { } page)
			return null;
		var name = await page.DisplayPromptAsync("Save as", SaveAsQuestion, "Save", "Cancel", initialValue: suggested);
		return string.IsNullOrWhiteSpace(name) ? null : ExportPath(name);
	});

	static Task ShareAsync(string path) => MainThread.InvokeOnMainThreadAsync(async () =>
	{
		try
		{
			await Share.Default.RequestAsync(new ShareFileRequest { Title = "Save as", File = new ShareFile(path) });
		}
		catch (Exception ex) when (ex is InvalidOperationException or FeatureNotSupportedException)
		{
		}
	});

	async Task<string> SendToHexAsync(CancellationToken ct)
	{
		handOff = bench.StageForHex();
		var page = new HexEditorPage();
		await Navigation.PushAsync(page);
		await page.OpenPathAsync(handOff.WorkPath);
		return $"The work copy is open in the Hex Editor ({handOff.WorkPath}). Edit, press Save there, then come back and press Take back Hex edits.";
	}

	async Task<string> SaveAsAsync(CancellationToken ct)
	{
		var name = await DisplayPromptAsync("Save as", SaveAsQuestion, "Save", "Cancel", initialValue: Path.GetFileName(bench.Current?.DisplayName ?? "file.bin"));
		if (string.IsNullOrWhiteSpace(name))
			return "Save as was cancelled. Nothing was written.";
		var path = ExportPath(name);
		var said = await bench.SaveAsAsync(path, ct);
		if (File.Exists(path))
			await Share.Default.RequestAsync(new ShareFileRequest { Title = "Save as", File = new ShareFile(path) });
		return said;
	}

	async Task<string> OpenDevToolsAsync(CancellationToken ct)
	{
		var path = bench.Current is null ? null : bench.StageForHex().WorkPath;
		var page = new DevToolsPage(path);
		await Navigation.PushAsync(page);
		return path is null ? "Dev tools opened; pick a file there." : $"Dev tools opened on {Path.GetFileName(path)}.";
	}

	Task<string> TakeBackAsync(CancellationToken ct) =>
		handOff is null ? Task.FromResult("Send a file to the Hex Editor first.") : bench.TakeBackFromHexAsync(handOff, ct);

	sealed class EntryText : IValueConverter
	{
		public object? Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
			value is WorkbenchEntry e ? e.Directory ? e.Path : $"{e.Path}    {e.Length:N0} bytes" : "";

		public object? ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => null;
	}

	sealed class NoteText : IValueConverter
	{
		public object? Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
			value is Isleep2late.Plugins.Annotation a ? $"0x{a.Start:X}  {a.Text}" : "";

		public object? ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => null;
	}
}
