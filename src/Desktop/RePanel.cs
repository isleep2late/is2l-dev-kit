using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Isleep2late.Files.Services.Re;

namespace Isleep2late.Files.Desktop;

public sealed class RePanel : UserControl
{
	static readonly IBrush TextBrush = new SolidColorBrush(Color.Parse("#EAF0FA"));
	static readonly IBrush MutedBrush = new SolidColorBrush(Color.Parse("#93A1BC"));
	static readonly IBrush BaseBrush = new SolidColorBrush(Color.Parse("#0B1220"));
	static readonly FontFamily Mono = new("monospace");

	readonly ReWorkbench bench;
	readonly TextBlock status = new() { FontSize = 12, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap };
	readonly TextBox pathBox = new() { Watermark = "Executable, library or package path (ELF, EXE/DLL, Mach-O, DEX/APK), then Enter", MinWidth = 420 };
	readonly TextBox filterBox = new() { Watermark = "Filter functions", MinWidth = 180 };
	readonly TextBox gotoBox = new() { Watermark = "Go to address (hex)", MinWidth = 160 };
	readonly TextBox noteBox = new() { Watermark = "Note at this address", MinWidth = 260 };
	readonly TextBox renameBox = new() { Watermark = "Rename function", MinWidth = 180 };
	readonly TextBox patchBox = new() { Watermark = "New bytes in hex at this address", MinWidth = 220 };
	readonly ComboBox langBox = new() { MinWidth = 200 };
	readonly ListBox functions = new() { Background = BaseBrush, Foreground = TextBrush, FontFamily = Mono, FontSize = 12, MinHeight = 380 };
	readonly TextBox disasm = Code();
	readonly TextBox decomp = Code();
	readonly TextBox xrefs = Code();
	readonly TextBox strings = Code();
	readonly TextBox symbols = Code();
	readonly TextBox classes = Code();
	readonly TextBox hits = Code();
	readonly TextBox searchBox = new() { Watermark = "Search text, or hex bytes with ?? wildcards", MinWidth = 260 };
	readonly CheckBox bytesBox = new() { Content = "Bytes", FontSize = 12 };
	readonly CheckBox caseBox = new() { Content = "Match case", FontSize = 12 };
	readonly TextBox viewFilter = new() { Watermark = "Filter strings, symbols, classes", MinWidth = 200 };
	readonly TextBox secondsBox = new() { Watermark = "Decompile seconds", MinWidth = 120 };
	readonly TextBox megabytesBox = new() { Watermark = "Decompile MB", MinWidth = 100 };
	readonly ProgressBar progress = new() { Minimum = 0, Maximum = 1, Height = 4, IsVisible = false };

	static TextBox Code() => new() { IsReadOnly = true, AcceptsReturn = true, FontFamily = Mono, FontSize = 12, Background = BaseBrush, Foreground = TextBrush, TextWrapping = TextWrapping.NoWrap, MinHeight = 380 };

	static Button Btn(string text, Func<Task> click)
	{
		var b = new Button { Content = text, FontSize = 12 };
		b.Click += async (_, _) => await click();
		return b;
	}

	public RePanel(string notesDir)
	{
		bench = new ReWorkbench(notesDir);
		foreach (var l in bench.Pack) langBox.Items.Add(l.Id);
		pathBox.KeyDown += async (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) await OpenPath(pathBox.Text ?? ""); };
		gotoBox.KeyDown += async (_, e) => { if (e.Key == Avalonia.Input.Key.Enter && ReProject.TryParseAddress(gotoBox.Text ?? "", out var a)) await Show(a); };
		filterBox.TextChanged += (_, _) => FillFunctions();
		functions.SelectionChanged += async (_, _) => { if (functions.SelectedItem is ListBoxItem { Tag: ulong a }) await Show(a); };
		langBox.SelectionChanged += async (_, _) => { if (langBox.SelectedItem is string id && bench.Project?.Language?.Id != id) { status.Text = await bench.SetLanguageAsync(id); FillFunctions(); await Show(bench.Cursor); } };

		var tabs = new TabControl();
		tabs.Items.Add(new TabItem { Header = "Disassembly", Content = disasm });
		tabs.Items.Add(new TabItem { Header = "Decompile", Content = decomp });
		tabs.Items.Add(new TabItem { Header = "References", Content = xrefs });
		tabs.Items.Add(new TabItem { Header = "Strings", Content = strings });
		tabs.Items.Add(new TabItem { Header = "Imports/Exports", Content = symbols });
		tabs.Items.Add(new TabItem { Header = "Classes", Content = classes });
		tabs.Items.Add(new TabItem { Header = "Search", Content = hits });
		viewFilter.TextChanged += (_, _) => FillViews();
		searchBox.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) { hits.Text = bench.Search(searchBox.Text ?? "", bytesBox.IsChecked == true, caseBox.IsChecked == true); tabs.SelectedIndex = 6; } };
		hits.DoubleTapped += async (_, _) => { if (LineAddress(hits) is { } a) await Show(a); };
		strings.DoubleTapped += async (_, _) => { if (LineAddress(strings) is { } a) await Show(a); };
		symbols.DoubleTapped += async (_, _) => { if (LineAddress(symbols) is { } a) await Show(a); };
		xrefs.DoubleTapped += async (_, _) => { if (LineAddress(xrefs) is { } a) await Show(a); };

		var top = new WrapPanel { Orientation = Orientation.Horizontal };
		top.Children.Add(pathBox);
		top.Children.Add(Btn("Open…", Browse));
		top.Children.Add(langBox);
		top.Children.Add(gotoBox);
		top.Children.Add(Btn("Cancel", () => { bench.Cancel(); return Task.CompletedTask; }));
		top.Children.Add(searchBox);
		top.Children.Add(bytesBox);
		top.Children.Add(caseBox);
		top.Children.Add(viewFilter);

		var edit = new WrapPanel { Orientation = Orientation.Horizontal };
		edit.Children.Add(noteBox);
		edit.Children.Add(Btn("Save note", async () => { bench.SetNote(noteBox.Text ?? ""); await Show(bench.Cursor); }));
		edit.Children.Add(renameBox);
		edit.Children.Add(Btn("Rename", async () => { bench.Rename(renameBox.Text ?? ""); FillFunctions(); await Show(bench.Cursor); }));
		edit.Children.Add(patchBox);
		edit.Children.Add(Btn("Write bytes", async () => { status.Text = bench.Patch(patchBox.Text ?? ""); await Show(bench.Cursor); }));
		edit.Children.Add(Btn("Export IPS…", () => Export(false)));
		edit.Children.Add(Btn("Export BPS…", () => Export(true)));
		edit.Children.Add(Btn("Export listing…", ExportListing));
		edit.Children.Add(Btn("Analyse again", async () => { progress.IsVisible = true; status.Text = await bench.ReanalyzeAsync(new Progress<double>(v => Dispatcher.UIThread.Post(() => progress.Value = v))); progress.IsVisible = false; FillFunctions(); FillViews(); }));
		edit.Children.Add(Btn("Decode as THUMB", () => { status.Text = bench.SetThumbAtCursor(true); return Task.CompletedTask; }));
		edit.Children.Add(Btn("Decode as ARM", () => { status.Text = bench.SetThumbAtCursor(false); return Task.CompletedTask; }));
		edit.Children.Add(secondsBox);
		edit.Children.Add(megabytesBox);
		edit.Children.Add(Btn("Set decompile limits", () => { status.Text = bench.SetLimits(secondsBox.Text ?? "", megabytesBox.Text ?? ""); return Task.CompletedTask; }));
		edit.Children.Add(Btn("Install Ghidra…", InstallGhidra));

		var body = new Grid { ColumnDefinitions = new ColumnDefinitions("280,*") };
		var left = new StackPanel { Spacing = 4 };
		left.Children.Add(filterBox);
		left.Children.Add(functions);
		body.Children.Add(left);
		Grid.SetColumn(tabs, 1);
		body.Children.Add(tabs);

		var root = new StackPanel { Spacing = 6 };
		root.Children.Add(new TextBlock { Text = ReWorkbench.Title, FontSize = 13, FontWeight = FontWeight.Bold, Foreground = TextBrush });
		root.Children.Add(top);
		root.Children.Add(progress);
		root.Children.Add(status);
		root.Children.Add(body);
		root.Children.Add(edit);
		Content = new ScrollViewer { Content = root };
		status.Text = bench.Unavailable ?? "Open a file to list its functions.";
		DetachedFromVisualTree += (_, _) => bench.Dispose();
	}

	async Task Browse()
	{
		var top = TopLevel.GetTopLevel(this);
		if (top is null) return;
		var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false, Title = "Open a binary" });
		if (files.FirstOrDefault()?.TryGetLocalPath() is { } p) { pathBox.Text = p; await OpenPath(p); }
	}

	async Task OpenPath(string path)
	{
		progress.IsVisible = true;
		status.Text = "Analysing…";
		var prog = new Progress<double>(v => Dispatcher.UIThread.Post(() => progress.Value = v));
		status.Text = await bench.OpenAsync(path.Trim(), prog);
		progress.IsVisible = false;
		if (bench.Project?.Language is { } l) langBox.SelectedItem = l.Id;
		FillFunctions();
		FillViews();
		secondsBox.Text = bench.Project is { } p ? (p.DecompileLimits.TimeoutMs / 1000).ToString() : "";
		megabytesBox.Text = bench.Project is { } q ? q.DecompileLimits.MaxMemoryMb.ToString() : "";
		await Show(bench.Cursor);
	}

	void FillViews()
	{
		var f = viewFilter.Text ?? "";
		strings.Text = bench.StringsText(f);
		symbols.Text = bench.SymbolsText(f);
		classes.Text = bench.ClassesText(f);
	}

	static ulong? LineAddress(TextBox box)
	{
		var text = box.Text ?? "";
		var caret = Math.Clamp(box.CaretIndex, 0, text.Length);
		var start = text.LastIndexOf('\n', Math.Max(0, caret - 1)) + 1;
		var end = text.IndexOf('\n', caret);
		var line = text[start..(end < 0 ? text.Length : end)].Trim();
		var word = line.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
		return word.Length >= 4 && ReProject.TryParseAddress(word, out var a) ? a : null;
	}

	async Task ExportListing()
	{
		var top = TopLevel.GetTopLevel(this);
		if (top is null || bench.Project is null) return;
		var name = System.IO.Path.GetFileNameWithoutExtension(bench.Project.FilePath) + ".listing.txt";
		var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { SuggestedFileName = name, Title = "Save annotated listing" });
		if (file?.TryGetLocalPath() is not { } p) return;
		progress.IsVisible = true;
		status.Text = "Writing listing…";
		status.Text = await bench.ExportListingAsync(p, new Progress<double>(v => Dispatcher.UIThread.Post(() => progress.Value = v)));
		progress.IsVisible = false;
	}

	void FillFunctions()
	{
		functions.Items.Clear();
		foreach (var (a, t) in bench.FunctionRows(filterBox.Text ?? ""))
			functions.Items.Add(new ListBoxItem { Content = t, Tag = a });
	}

	async Task Show(ulong address)
	{
		bench.Goto(address);
		gotoBox.Text = address.ToString("x");
		noteBox.Text = bench.NoteAtCursor();
		renameBox.Text = bench.NameAtCursor();
		disasm.Text = await bench.DisassemblyTextAsync(200);
		xrefs.Text = bench.XrefText();
		decomp.Text = "Decompiling…";
		decomp.Text = await bench.DecompileTextAsync();
	}

	async Task Export(bool bps)
	{
		var top = TopLevel.GetTopLevel(this);
		if (top is null || bench.Project is null) return;
		var name = System.IO.Path.GetFileNameWithoutExtension(bench.Project.FilePath) + (bps ? ".bps" : ".ips");
		var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { SuggestedFileName = name, Title = "Save patch" });
		if (file?.TryGetLocalPath() is { } p) status.Text = await bench.ExportPatchAsync(p, bps);
	}

	async Task InstallGhidra()
	{
		if (bench.DetectGhidra() is { } found)
		{
			status.Text = $"Ghidra {found.Version} is already installed in {found.Folder}." + (bench.DetectJava() is { } jr ? $" Java {(jr.Major > 0 ? jr.Major.ToString() : "(unknown version)")} in {jr.Home}." : $" No Java {GhidraBridge.JavaMajorNeeded}+ runtime was found; install a JDK or set JAVA_HOME before opening Ghidra.");
			return;
		}
		var plan = bench.GhidraPlan();
		var window = new Window { Title = "Install Ghidra", Width = 520, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner };
		var yes = false;
		var panel = new StackPanel { Margin = new Avalonia.Thickness(14), Spacing = 10 };
		panel.Children.Add(new TextBlock { Text = plan.Question, TextWrapping = TextWrapping.Wrap });
		foreach (var d in plan.Downloads)
			panel.Children.Add(new TextBlock { Text = $"{d.Name}: {d.Bytes / 1048576.0:N0} MB, SHA-256 {d.Sha256}\n{d.Url}", FontSize = 11, TextWrapping = TextWrapping.Wrap, Foreground = MutedBrush });
		var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
		var ok = new Button { Content = "Install" };
		var no = new Button { Content = "Not now" };
		ok.Click += (_, _) => { yes = true; window.Close(); };
		no.Click += (_, _) => window.Close();
		row.Children.Add(no);
		row.Children.Add(ok);
		panel.Children.Add(row);
		window.Content = panel;
		if (TopLevel.GetTopLevel(this) is Window owner) await window.ShowDialog(owner); else return;
		if (!yes) { status.Text = "Ghidra was not downloaded."; return; }
		progress.IsVisible = true;
		status.Text = "Downloading Ghidra…";
		status.Text = await bench.InstallGhidraAsync(plan, yes, new Progress<double>(v => Dispatcher.UIThread.Post(() => progress.Value = v)));
		progress.IsVisible = false;
	}
}
