using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Isleep2late.Files.Services.Documents;

namespace Isleep2late.Files.Desktop;

public sealed class FilesPanel : UserControl
{
	static readonly IBrush TextBrush = new SolidColorBrush(Color.Parse("#EAF0FA"));
	static readonly IBrush MutedBrush = new SolidColorBrush(Color.Parse("#93A1BC"));
	static readonly IBrush BaseBrush = new SolidColorBrush(Color.Parse("#0B1220"));

	readonly FilesWorkbench bench;
	readonly Func<string, Task> sendToHex;
	readonly TextBox pathBox = new() { Watermark = "File path (or zip/apk/ipa/deb/tar path), then Enter", MinWidth = 420 };
	readonly TextBlock status = new() { Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap, FontSize = 12 };
	readonly TextBlock where = new() { Foreground = TextBrush, TextWrapping = TextWrapping.Wrap, FontSize = 13, FontWeight = FontWeight.Bold };
	readonly ListBox entries = new() { Background = BaseBrush, Foreground = TextBrush, MaxHeight = 320, FontSize = 12 };
	readonly ListBox notes = new() { Background = BaseBrush, Foreground = TextBrush, MaxHeight = 160, FontSize = 12 };
	readonly TextBox noteOffset = new() { Watermark = "Offset (0x1A0)", MinWidth = 120 };
	readonly TextBox noteText = new() { Watermark = "Note", MinWidth = 300 };
	HexHandOff? handOff;
	bool busy;


	public FilesPanel(FilesWorkbench bench, Func<string, Task> sendToHex)
	{
		this.bench = bench;
		this.sendToHex = sendToHex;
		pathBox.KeyDown += async (_, e) =>
		{
			if (e.Key == Avalonia.Input.Key.Enter)
				await Run(ct => bench.OpenAsync(pathBox.Text ?? "", ct));
		};
		entries.DoubleTapped += async (_, _) =>
		{
			if (entries.SelectedItem is WorkbenchEntry { Directory: false } e)
				await Run(ct => bench.OpenEntryAsync(e.Path, ct));
		};
		entries.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<WorkbenchEntry>((e, _) => new TextBlock { Text = e is null ? "" : e.Directory ? e.Path : $"{e.Path}    {e.Length:N0} bytes" });
		notes.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<Isleep2late.Plugins.Annotation>((a, _) => new TextBlock { Text = a is null ? "" : $"0x{a.Start:X}  {a.Text}", TextWrapping = TextWrapping.Wrap });

		var root = new StackPanel { Spacing = 8 };
		root.Children.Add(new TextBlock { Text = FilesWorkbench.Title, Foreground = TextBrush, FontSize = 16, FontWeight = FontWeight.Bold });
		root.Children.Add(new TextBlock { Text = FilesWorkbench.Lead, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap, FontSize = 12 });
		root.Children.Add(Row(pathBox, Btn("Pick a file…", PickAsync)));
		root.Children.Add(where);
		root.Children.Add(Row(
			Btn("Open selected", ct => entries.SelectedItem is WorkbenchEntry { Directory: false } e ? bench.OpenEntryAsync(e.Path, ct) : Task.FromResult("Pick a file in the list first.")),
			Btn("Up", bench.UpAsync),
			Btn("Discard edits / close", _ => Task.FromResult(bench.Discard())),
			Btn("Confirm editing", _ => Task.FromResult(bench.ConfirmEditing()))));
		root.Children.Add(entries);
		root.Children.Add(Row(
			Btn("Edit in Hex Editor", SendToHexAsync),
			Btn("Take back Hex Editor edits", TakeBackAsync),
			Btn("Save / Repack", bench.SaveAsync),
			Btn("Save as…", SaveAsAsync),
			Btn(Isleep2late.Files.Services.Documents.DevKit.DevKitTools.Title, OpenDevToolsAsync)));
		root.Children.Add(new TextBlock { Text = "Notes (kept by file hash)", Foreground = TextBrush, FontSize = 13 });
		root.Children.Add(notes);
		root.Children.Add(Row(noteOffset, noteText, Btn("Add note", _ => Task.FromResult(bench.AddNote(noteOffset.Text ?? "", noteText.Text ?? ""))), Btn("Export notes", ct => bench.ExportNotesAsync(null, ct))));
		root.Children.Add(status);
		Content = new ScrollViewer { Content = root };
		Render();
	}

	public Task OpenAsync(string path) => Run(ct => bench.OpenAsync(path, ct));

	static StackPanel Row(params Control[] items)
	{
		var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
		foreach (var i in items)
			p.Children.Add(i);
		return p;
	}

	Button Btn(string text, Func<CancellationToken, Task<string>> act)
	{
		var b = new Button { Content = text, FontSize = 12 };
		b.Click += async (_, _) => await Run(act);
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
		if (TopLevel.GetTopLevel(this) is not { } top)
			return "No window.";
		var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Open any file", AllowMultiple = false });
		if (files.Count == 0)
			return "Nothing picked.";
		if (files[0].TryGetLocalPath() is not { } path)
			return "That file has no path on this computer.";
		pathBox.Text = path;
		return await bench.OpenAsync(path, ct);
	}

	Task<string> OpenDevToolsAsync(CancellationToken ct)
	{
		var path = bench.Current is null ? null : bench.StageForHex().WorkPath;
		var window = new DevToolsWindow(path);
		if (TopLevel.GetTopLevel(this) is Window owner)
			window.Show(owner);
		else
			window.Show();
		return Task.FromResult(path is null ? "Dev tools opened; pick a file there." : $"Dev tools opened on {Path.GetFileName(path)}.");
	}

	async Task<string> SaveAsAsync(CancellationToken ct)
	{
		if (bench.Current is not { } d || TopLevel.GetTopLevel(this) is not { } top)
			return "Open a file first.";
		var target = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { Title = "Save as", SuggestedFileName = FilesWorkbench.SafeName(d.DisplayName) });
		return target?.TryGetLocalPath() is { } path ? await bench.SaveAsAsync(path, ct) : "Not saved.";
	}

	async Task<string> SendToHexAsync(CancellationToken ct)
	{
		handOff = bench.StageForHex();
		await sendToHex(handOff.WorkPath);
		return $"{handOff.Document.DisplayName} is open in the Hex Editor as a work copy. Edit and save it there, then press Take back Hex Editor edits.";
	}

	Task<string> TakeBackAsync(CancellationToken ct) =>
		handOff is null ? Task.FromResult("Send a file to the Hex Editor first.") : bench.TakeBackFromHexAsync(handOff, ct);
}
