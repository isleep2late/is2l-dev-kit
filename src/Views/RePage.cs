using Isleep2late.Files.Services;
using Isleep2late.Files.Services.Re;

namespace Isleep2late.Files.Views;

public sealed class RePage : ContentPage
{
	readonly ReWorkbench bench = new(Path.Combine(AppPaths.UserFilesDirectory, "re", "notes"));
	readonly Label status = new() { FontSize = 12, TextColor = Ui.Muted, LineBreakMode = LineBreakMode.WordWrap };
	readonly Entry filterBox = Field("Filter functions");
	readonly Entry gotoBox = Field("Go to address (hex)");
	readonly Entry noteBox = Field("Note at this address");
	readonly Entry patchBox = Field("New bytes in hex at this address");
	readonly Entry renameBox = Field("Name at this address");
	readonly Entry searchBox = Field("Search text, or hex bytes with ?? wildcards");
	readonly Entry viewFilter = Field("Filter strings, symbols, classes");
	readonly Entry secondsBox = Field("Decompile seconds");
	readonly Entry megabytesBox = Field("Decompile MB");
	readonly CheckBox bytesBox = new();
	readonly CheckBox caseBox = new();
	readonly Picker langPicker = new() { Title = "Processor", TextColor = Ui.Text };
	readonly VerticalStackLayout functionRows = new() { Spacing = 2 };
	readonly Label code = new() { FontFamily = "monospace", FontSize = 11, TextColor = Ui.Text, LineBreakMode = LineBreakMode.NoWrap };
	readonly ProgressBar progress = new() { IsVisible = false };
	string view = "disasm";

	static Entry Field(string placeholder) => new() { Placeholder = placeholder, FontSize = 13, TextColor = Ui.Text, PlaceholderColor = Ui.Muted, BackgroundColor = Ui.SurfaceAlt };

	static Button Btn(string text, Func<Task> click)
	{
		var b = new Button { Text = text, FontSize = 13, HeightRequest = 44, BackgroundColor = Ui.SurfaceAlt, TextColor = Ui.Text, CornerRadius = 10 };
		b.Clicked += async (_, _) => await click();
		return b;
	}

	static FlexLayout Row(params View[] views)
	{
		var f = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, JustifyContent = Microsoft.Maui.Layouts.FlexJustify.Start };
		foreach (var v in views) { v.Margin = new Thickness(0, 0, 6, 6); f.Children.Add(v); }
		return f;
	}

	public RePage()
	{
		Title = "Dev Kit Decompiler";
		BackgroundColor = Ui.Bg;
		foreach (var l in bench.Pack) langPicker.Items.Add(l.Id);
		langPicker.SelectedIndexChanged += async (_, _) =>
		{
			if (langPicker.SelectedIndex < 0 || bench.Project is null) return;
			var id = langPicker.Items[langPicker.SelectedIndex];
			if (bench.Project.Language?.Id == id) return;
			status.Text = await bench.SetLanguageAsync(id);
			Fill();
			await Show(bench.Cursor);
		};
		filterBox.TextChanged += (_, _) => Fill();
		gotoBox.Completed += async (_, _) => { if (ReProject.TryParseAddress(gotoBox.Text ?? "", out var a)) await Show(a); };
		searchBox.Completed += async (_, _) => await Switch("search");
		viewFilter.Completed += async (_, _) => await Show(bench.Cursor);
		var root = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(12) };
		root.Add(new Label { Text = ReWorkbench.Title, FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = Ui.Text, LineBreakMode = LineBreakMode.WordWrap });
		root.Add(Row(Btn("Open file", Pick), Btn("Cancel", () => { bench.Cancel(); return Task.CompletedTask; })));
		root.Add(langPicker);
		root.Add(progress);
		root.Add(status);
		root.Add(filterBox);
		root.Add(new ScrollView { Content = functionRows, HeightRequest = 220 });
		root.Add(gotoBox);
		root.Add(Row(Btn("Disassembly", () => Switch("disasm")), Btn("Decompile", () => Switch("decomp")), Btn("References", () => Switch("xrefs")), Btn("Strings", () => Switch("strings")), Btn("Imports/Exports", () => Switch("symbols")), Btn("Classes", () => Switch("classes"))));
		root.Add(searchBox);
		root.Add(Row(bytesBox, new Label { Text = "Bytes", TextColor = Ui.Text, VerticalOptions = LayoutOptions.Center }, caseBox, new Label { Text = "Match case", TextColor = Ui.Text, VerticalOptions = LayoutOptions.Center }, Btn("Search", () => Switch("search"))));
		root.Add(viewFilter);
		root.Add(Row(Btn("Previous match", () => Hop(-1)), Btn("Next match", () => Hop(1))));
		root.Add(new ScrollView { Orientation = ScrollOrientation.Both, Content = code, HeightRequest = 420 });
		root.Add(noteBox);
		root.Add(Row(Btn("Save note", async () => { bench.SetNote(noteBox.Text ?? ""); await Show(bench.Cursor); })));
		root.Add(renameBox);
		root.Add(Row(Btn("Rename", async () => { bench.Rename(renameBox.Text ?? ""); Fill(); await Show(bench.Cursor); }), Btn("Decode as THUMB", () => { status.Text = bench.SetThumbAtCursor(true); return Task.CompletedTask; }), Btn("Decode as ARM", () => { status.Text = bench.SetThumbAtCursor(false); return Task.CompletedTask; }), Btn("Analyse again", Reanalyze)));
		root.Add(Row(secondsBox, megabytesBox, Btn("Set decompile limits", () => { status.Text = bench.SetLimits(secondsBox.Text ?? "", megabytesBox.Text ?? ""); return Task.CompletedTask; })));
		root.Add(Row(Btn("Save annotated listing", ExportListing)));
		root.Add(patchBox);
		root.Add(Row(Btn("Write bytes", async () => { status.Text = bench.Patch(patchBox.Text ?? ""); await Show(bench.Cursor); }), Btn("Save IPS", () => Export(false)), Btn("Save BPS", () => Export(true))));
		root.Add(new Label { Text = "Ghidra itself runs on a computer; the desktop app has the Install Ghidra button.", FontSize = 11, TextColor = Ui.Muted, LineBreakMode = LineBreakMode.WordWrap });
		Content = new ScrollView { Content = root };
		status.Text = bench.Unavailable ?? "Open a file to list its functions.";
	}

	async Task Pick()
	{
		FileResult? file;
		try { file = await FilePicker.Default.PickAsync(); }
		catch (Exception e) when (e is PermissionException or InvalidOperationException) { status.Text = e.Message; return; }
		if (file is null) return;
		var dir = Path.Combine(FileSystem.CacheDirectory, "re", "open");
		Directory.CreateDirectory(dir);
		var local = Path.Combine(dir, Path.GetFileName(file.FileName));
		await using (var src = await file.OpenReadAsync())
		await using (var dst = File.Create(local))
			await src.CopyToAsync(dst);
		progress.IsVisible = true;
		status.Text = "Analysing…";
		status.Text = await bench.OpenAsync(local, new Progress<double>(v => MainThread.BeginInvokeOnMainThread(() => progress.Progress = v)));
		progress.IsVisible = false;
		if (bench.Project?.Language is { } l) langPicker.SelectedIndex = langPicker.Items.IndexOf(l.Id);
		Fill();
		secondsBox.Text = bench.Project is { } p ? (p.DecompileLimits.TimeoutMs / 1000).ToString() : "";
		megabytesBox.Text = bench.Project is { } q ? q.DecompileLimits.MaxMemoryMb.ToString() : "";
		await Show(bench.Cursor);
	}

	int hit = -1;

	async Task Hop(int delta)
	{
		var list = bench.LastHits;
		if (list.Count == 0) return;
		hit = ((hit + delta) % list.Count + list.Count) % list.Count;
		view = "disasm";
		await Show(list[hit].Address);
	}

	async Task Reanalyze()
	{
		progress.IsVisible = true;
		status.Text = await bench.ReanalyzeAsync(new Progress<double>(v => MainThread.BeginInvokeOnMainThread(() => progress.Progress = v)));
		progress.IsVisible = false;
		Fill();
	}

	async Task ExportListing()
	{
		if (bench.Project is null) return;
		var dir = Path.Combine(AppPaths.UserFilesDirectory, "re", "listings");
		Directory.CreateDirectory(dir);
		var p = Path.Combine(dir, Path.GetFileNameWithoutExtension(bench.Project.FilePath) + ".listing.txt");
		progress.IsVisible = true;
		status.Text = await bench.ExportListingAsync(p, new Progress<double>(v => MainThread.BeginInvokeOnMainThread(() => progress.Progress = v)));
		progress.IsVisible = false;
	}

	void Fill()
	{
		functionRows.Clear();
		foreach (var (a, t) in bench.FunctionRows(filterBox.Text ?? "").Take(400))
		{
			var b = new Button { Text = t, FontFamily = "monospace", FontSize = 12, HeightRequest = 40, BackgroundColor = Ui.Surface, TextColor = Ui.Text, HorizontalOptions = LayoutOptions.Fill };
			var addr = a;
			b.Clicked += async (_, _) => await Show(addr);
			functionRows.Add(b);
		}
	}

	Task Switch(string v)
	{
		view = v;
		return Show(bench.Cursor);
	}

	async Task Show(ulong address)
	{
		bench.Goto(address);
		gotoBox.Text = address.ToString("x");
		noteBox.Text = bench.NoteAtCursor();
		renameBox.Text = bench.NameAtCursor();
		var f = viewFilter.Text ?? "";
		code.Text = view switch
		{
			"strings" => bench.StringsText(f),
			"symbols" => bench.SymbolsText(f),
			"classes" => bench.ClassesText(f),
			"search" => SearchNow(),
			"decomp" => await bench.DecompileTextAsync(),
			"xrefs" => bench.XrefText(),
			_ => await bench.DisassemblyTextAsync(120)
		};
	}

	string SearchNow()
	{
		hit = -1;
		return bench.Search(searchBox.Text ?? "", bytesBox.IsChecked, caseBox.IsChecked);
	}

	async Task Export(bool bps)
	{
		if (bench.Project is null) return;
		var dir = Path.Combine(AppPaths.UserFilesDirectory, "re", "patches");
		Directory.CreateDirectory(dir);
		var p = Path.Combine(dir, Path.GetFileNameWithoutExtension(bench.Project.FilePath) + (bps ? ".bps" : ".ips"));
		status.Text = await bench.ExportPatchAsync(p, bps);
	}

	protected override void OnDisappearing()
	{
		base.OnDisappearing();
		bench.Cancel();
	}
}
