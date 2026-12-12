using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Isleep2late.Files.Services.HexTool;

namespace Isleep2late.Files.Desktop;

public sealed class HexEditorPanel : UserControl
{
	static readonly IBrush TextBrush = new SolidColorBrush(Color.Parse("#EAF0FA"));
	static readonly IBrush MutedBrush = new SolidColorBrush(Color.Parse("#93A1BC"));
	static readonly IBrush AccentBrush = new SolidColorBrush(Color.Parse("#E4572E"));
	static readonly IBrush PositiveBrush = new SolidColorBrush(Color.Parse("#2FA36B"));
	static readonly IBrush SurfaceBrush = new SolidColorBrush(Color.Parse("#151E30"));
	static readonly IBrush SurfaceAltBrush = new SolidColorBrush(Color.Parse("#1F2A40"));
	static readonly IBrush StrokeBrush = new SolidColorBrush(Color.Parse("#2A3650"));
	static readonly IBrush BaseBrush = new SolidColorBrush(Color.Parse("#0B1220"));
	static readonly IBrush CursorBrush = new SolidColorBrush(Color.Parse("#3B4F7A"));
	static readonly IBrush OtherCursorBrush = new SolidColorBrush(Color.Parse("#26324C"));
	static readonly FontFamily Mono = new("monospace");

	const int VisibleRows = 16;
	const int RowBytes = 16;
	const int MaxShown = 500;

	readonly HexSession session;

	readonly TextBlock heading = new() { FontSize = 13, FontWeight = FontWeight.Bold, Foreground = TextBrush, TextWrapping = TextWrapping.Wrap };
	readonly TextBlock status = new() { FontSize = 12, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap };
	readonly TextBox pathBox = Box("File or folder path, then Enter", 420);
	readonly TextBox gotoBox = Box("Go to offset (0x1A0, 416, +16)", 210);
	readonly TextBox keysBox = Box("Click a byte, then type here", 210);
	readonly TextBlock cursorText = new() { FontSize = 12, Foreground = TextBrush, TextWrapping = TextWrapping.Wrap };
	readonly Grid hexGrid = new();
	readonly ScrollBar hexScroll = new() { Orientation = Orientation.Vertical, Minimum = 0, SmallChange = 1, LargeChange = VisibleRows };
	readonly StackPanel inspector = new() { Spacing = 1 };
	readonly TextBlock tableText = new() { FontSize = 11, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap };
	readonly ComboBox typingBox = new() { MinWidth = 130, FontSize = 12 };
	readonly ListBox folderList = new() { Background = BaseBrush, Foreground = TextBrush, MaxHeight = 170, FontSize = 12, IsVisible = false };
	readonly TextBlock folderText = new() { FontSize = 11, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap, Text = "No folder is open." };

	readonly TextBox findBox = Box("Find: text, hex bytes (4D 5A ?? 00) or a regex", 430);
	readonly TextBox replaceBox = Box("Replace with (same kind as Find; empty removes)", 430);
	readonly ComboBox modeBox = new() { MinWidth = 90, FontSize = 12 };
	readonly ComboBox encodingBox = new() { MinWidth = 120, FontSize = 12 };
	readonly ComboBox scopeBox = new() { MinWidth = 150, FontSize = 12 };
	readonly CheckBox caseBox = Flag("Any case");
	readonly CheckBox regexTextBox = Flag("Regex on text");
	readonly CheckBox tableBox = Flag("Through the table");
	readonly CheckBox keepLengthBox = Flag("Same length only");
	readonly TextBox includeBox = Box("Include (*.bin;*.dat), empty = every file", 240);
	readonly TextBox excludeBox = Box("Exclude (*.log;old)", 200);
	readonly TextBlock searchText = new() { FontSize = 12, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap };
	readonly ListBox results = new() { Background = BaseBrush, Foreground = TextBrush, MinHeight = 80, MaxHeight = 190, FontFamily = Mono, FontSize = 12 };
	readonly StackPanel previewRows = new() { Spacing = 0 };
	readonly ScrollViewer previewScroll = new() { MaxHeight = 190, IsVisible = false };
	readonly Button saveBtn;
	readonly Button saveAsBtn;
	readonly Button undoBtn;
	readonly Button redoBtn;
	readonly Button modeBtn;
	readonly Button columnBtn;
	readonly Button closeBtn;
	readonly Button findBtn;
	readonly Button previewBtn;
	readonly Button applyBtn;
	readonly Button dropBtn;
	readonly Button stopBtn;

	readonly TextBlock[] rowOffsets = new TextBlock[VisibleRows];
	readonly Border[,] cells = new Border[VisibleRows, RowBytes];
	readonly TextBlock[,] cellText = new TextBlock[VisibleRows, RowBytes];
	readonly Border[,] chars = new Border[VisibleRows, RowBytes];
	readonly TextBlock[,] charText = new TextBlock[VisibleRows, RowBytes];

	IReadOnlyList<HexHitView> hits = [];
	HexReplacePlan? plan;
	CancellationTokenSource? cancel;
	bool syncing;
	bool busy;
	bool renderQueued;

	public HexEditorPanel(string workRoot)
	{
		session = new HexSession(HexSession.NewWorkFolder(workRoot)) { RowBytes = RowBytes };
		_ = Task.Run(() => HexSession.SweepWorkFolders(workRoot));

		var openBtn = Act("Open file…", true);
		openBtn.Click += async (_, _) => await PickFileAsync();
		var openFolderBtn = Act("Open folder…");
		openFolderBtn.Click += async (_, _) => await PickFolderAsync();
		saveBtn = Act("Save", true);
		saveBtn.Click += async (_, _) => await RunAsync(() => Task.Run(() => session.Save()));
		saveAsBtn = Act("Save as…");
		saveAsBtn.Click += async (_, _) => await SaveAsAsync();
		undoBtn = Act("Undo");
		undoBtn.Click += (_, _) => Edit(session.Undo);
		redoBtn = Act("Redo");
		redoBtn.Click += (_, _) => Edit(session.Redo);
		modeBtn = Act("Overwrite");
		modeBtn.Click += (_, _) =>
		{
			session.InsertMode = !session.InsertMode;
			Say(session.InsertMode ? "Insert: typed bytes push the rest of the file along." : "Overwrite: typed bytes replace the bytes under the cursor.");
		};
		columnBtn = Act("Typing: hex");
		columnBtn.Click += (_, _) =>
		{
			session.TextColumn = !session.TextColumn;
			Say(session.TextColumn ? "Typing goes into the text column, as text." : "Typing goes into the hex column, two digits a byte.");
		};
		closeBtn = Act("Close file");
		closeBtn.Click += (_, _) =>
		{
			if (busy || !ConfirmDiscard("close it", "close"))
				return;
			DropPlan();
			hits = [];
			results.ItemsSource = null;
			Say(session.Close());
		};
		pathBox.KeyDown += async (_, e) =>
		{
			if (e.Key != Key.Enter)
				return;
			e.Handled = true;
			await OpenPathAsync(pathBox.Text ?? "");
		};
		AutomationProperties.SetName(pathBox, "File or folder path");

		var openRow = new WrapPanel { Orientation = Orientation.Horizontal };
		foreach (var c in new Control[] { pathBox, openBtn, openFolderBtn, saveBtn, saveAsBtn, undoBtn, redoBtn, modeBtn, columnBtn, closeBtn })
			openRow.Children.Add(Spaced(c));
		var topStack = new StackPanel { Spacing = 4 };
		topStack.Children.Add(new TextBlock { Text = HexSession.Lead, FontSize = 12, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap });
		topStack.Children.Add(openRow);
		topStack.Children.Add(heading);
		topStack.Children.Add(status);
		var top = Card(topStack, new Thickness(0, 0, 0, 8));

		BuildHexGrid();
		var hexArea = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto"), HorizontalAlignment = HorizontalAlignment.Left };
		hexArea.Children.Add(hexGrid);
		Grid.SetColumn(hexScroll, 1);
		hexArea.Children.Add(hexScroll);
		hexArea.PointerWheelChanged += (_, e) =>
		{
			session.ScrollToRow(session.TopOffset / RowBytes - (long)Math.Round(e.Delta.Y * 3));
			ClampTop();
			RenderHex();
			e.Handled = true;
		};
		hexScroll.ValueChanged += (_, _) =>
		{
			if (syncing)
				return;
			session.ScrollToRow((long)Math.Round(hexScroll.Value));
			ClampTop();
			RenderHex();
		};
		gotoBox.KeyDown += (_, e) =>
		{
			if (e.Key != Key.Enter)
				return;
			e.Handled = true;
			var said = session.GoTo(gotoBox.Text ?? "");
			session.EnsureVisible(VisibleRows);
			Say(said);
		};
		AutomationProperties.SetName(gotoBox, "Go to offset");
		keysBox.AddHandler(KeyDownEvent, OnKeys, RoutingStrategies.Tunnel);
		keysBox.TextChanged += (_, _) => OnTyped();
		AutomationProperties.SetName(keysBox, "Type bytes at the cursor");

		var cursorRow = new WrapPanel { Orientation = Orientation.Horizontal };
		cursorRow.Children.Add(Spaced(gotoBox));
		cursorRow.Children.Add(Spaced(keysBox));
		var deleteBtn = Act("Delete byte");
		deleteBtn.Click += (_, _) => Edit(() => session.DeleteAtCursor());
		cursorRow.Children.Add(Spaced(deleteBtn));

		modeBox.ItemsSource = new[] { "Text", "Hex", "Regex" };
		modeBox.SelectedIndex = 0;
		encodingBox.ItemsSource = HexEncodings.All.Select(HexEncodings.Name).ToList();
		encodingBox.SelectedIndex = 1;
		scopeBox.ItemsSource = new[] { "In the open file", "In the folder" };
		scopeBox.SelectedIndex = 0;
		typingBox.ItemsSource = HexEncodings.All.Select(HexEncodings.Name).ToList();
		typingBox.SelectedIndex = 1;
		typingBox.SelectionChanged += (_, _) =>
		{
			if (typingBox.SelectedIndex >= 0)
				session.TypingEncoding = HexEncodings.All[typingBox.SelectedIndex];
		};
		scopeBox.SelectionChanged += (_, _) => RenderButtons();
		findBtn = Act("Find", true);
		findBtn.Click += async (_, _) => await FindAsync();
		findBox.KeyDown += async (_, e) =>
		{
			if (e.Key != Key.Enter)
				return;
			e.Handled = true;
			await FindAsync();
		};
		previewBtn = Act("Preview replace");
		previewBtn.Click += async (_, _) => await PreviewAsync();
		applyBtn = Act("Apply", true);
		applyBtn.IsVisible = false;
		applyBtn.Click += async (_, _) => await ApplyAsync();
		dropBtn = Act("Drop the preview");
		dropBtn.IsVisible = false;
		dropBtn.Click += (_, _) =>
		{
			DropPlan();
			Say("The preview was dropped. Nothing was written.");
		};
		stopBtn = Act("Stop");
		stopBtn.IsVisible = false;
		stopBtn.Click += (_, _) => cancel?.Cancel();
		results.SelectionChanged += (_, _) => OnResultPicked();
		AutomationProperties.SetName(findBox, "Find");
		AutomationProperties.SetName(replaceBox, "Replace with");
		AutomationProperties.SetName(includeBox, "Include files");
		AutomationProperties.SetName(excludeBox, "Exclude files");

		var findRow = new WrapPanel { Orientation = Orientation.Horizontal };
		foreach (var c in new Control[] { modeBox, encodingBox, scopeBox, findBtn, stopBtn })
			findRow.Children.Add(Spaced(c));
		var flagRow = new WrapPanel { Orientation = Orientation.Horizontal };
		foreach (var c in new Control[] { caseBox, regexTextBox, tableBox, includeBox, excludeBox })
			flagRow.Children.Add(Spaced(c));
		var replaceRow = new WrapPanel { Orientation = Orientation.Horizontal };
		foreach (var c in new Control[] { keepLengthBox, previewBtn, applyBtn, dropBtn })
			replaceRow.Children.Add(Spaced(c));
		previewScroll.Content = previewRows;

		var hexStack = new StackPanel { Spacing = 6 };
		hexStack.Children.Add(cursorRow);
		hexStack.Children.Add(cursorText);
		hexStack.Children.Add(hexArea);
		var left = Card(new ScrollViewer { Content = hexStack, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto }, new Thickness(0, 0, 8, 0));

		findBox.Width = double.NaN;
		replaceBox.Width = double.NaN;
		var searchStack = new StackPanel { Spacing = 6 };
		searchStack.Children.Add(Section("SEARCH AND REPLACE"));
		searchStack.Children.Add(new TextBlock { Text = HexSession.SearchHelp, FontSize = 11, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap });
		searchStack.Children.Add(findBox);
		searchStack.Children.Add(findRow);
		searchStack.Children.Add(flagRow);
		searchStack.Children.Add(new TextBlock { Text = HexSession.ReplaceHelp, FontSize = 11, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap });
		searchStack.Children.Add(replaceBox);
		searchStack.Children.Add(replaceRow);
		searchStack.Children.Add(searchText);
		searchStack.Children.Add(results);
		searchStack.Children.Add(previewScroll);

		var tableBtn = Act("Load a table (.tbl)…");
		tableBtn.Click += async (_, _) => await PickTableAsync();
		var tableOutBtn = Act("Take the table out");
		tableOutBtn.Click += (_, _) => Say(session.ClearTable());
		var tableRow = new WrapPanel { Orientation = Orientation.Horizontal };
		tableRow.Children.Add(Spaced(tableBtn));
		tableRow.Children.Add(Spaced(tableOutBtn));
		var typingRow = new WrapPanel { Orientation = Orientation.Horizontal };
		typingRow.Children.Add(Spaced(new TextBlock { Text = "Text typed as", FontSize = 11, Foreground = MutedBrush, VerticalAlignment = VerticalAlignment.Center }));
		typingRow.Children.Add(Spaced(typingBox));
		folderList.SelectionChanged += async (_, _) => await OnFolderFilePickedAsync();

		var decodeStack = new StackPanel { Spacing = 6 };
		decodeStack.Children.Add(Section("DECODER (BYTES AT THE CURSOR)"));
		decodeStack.Children.Add(inspector);
		decodeStack.Children.Add(searchStack);
		decodeStack.Children.Add(Section("TABLE"));
		decodeStack.Children.Add(new TextBlock { Text = "A table file has one line per code, like 80=A or 8140=ア; /FF marks an end and *FE a line break. With a table loaded, the decoder, the text column and \"Through the table\" searches use it.", FontSize = 11, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap });
		decodeStack.Children.Add(tableRow);
		decodeStack.Children.Add(tableText);
		decodeStack.Children.Add(typingRow);
		decodeStack.Children.Add(Section("FOLDER"));
		decodeStack.Children.Add(folderText);
		decodeStack.Children.Add(folderList);
		var right = Card(new ScrollViewer { Content = decodeStack, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 12, 0) }, new Thickness(0));

		var body = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
		body.ColumnDefinitions[1].MinWidth = 300;
		Grid.SetColumn(left, 0);
		Grid.SetColumn(right, 1);
		body.Children.Add(left);
		body.Children.Add(right);

		var dock = new DockPanel { LastChildFill = true };
		DockPanel.SetDock(top, Dock.Top);
		dock.Children.Add(top);
		dock.Children.Add(body);
		Content = dock;

		DetachedFromLogicalTree += (_, _) => cancel?.Cancel();
		Say(HexSession.OpenFirst);
	}

	public HexSession Session => session;

	static TextBox Box(string placeholder, double width) =>
		new() { PlaceholderText = placeholder, Width = width, FontSize = 12, Background = BaseBrush, Foreground = TextBrush };

	static CheckBox Flag(string text) =>
		new() { Foreground = TextBrush, Content = new TextBlock { Text = text, FontSize = 12 } };

	static Control Spaced(Control c)
	{
		c.Margin = new Thickness(0, 0, 8, 6);
		if (c is not TextBlock)
			c.VerticalAlignment = VerticalAlignment.Center;
		return c;
	}

	static TextBlock Section(string text) =>
		new() { Text = text, FontSize = 11, FontWeight = FontWeight.Bold, Foreground = AccentBrush, Margin = new Thickness(0, 6, 0, 0) };

	static Border Card(Control child, Thickness margin) =>
		new()
		{
			Background = SurfaceBrush, CornerRadius = new CornerRadius(12), Padding = new Thickness(14),
			BorderBrush = StrokeBrush, BorderThickness = new Thickness(1), Margin = margin, Child = child,
		};

	static Button Act(string text, bool positive = false) =>
		new()
		{
			Content = text, FontSize = 12, Height = 32, CornerRadius = new CornerRadius(8),
			Background = positive ? PositiveBrush : SurfaceAltBrush, Foreground = positive ? Brushes.White : TextBrush,
			HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
			Padding = new Thickness(12, 4),
		};

	void BuildHexGrid()
	{
		var columns = "96," + string.Join(",", Enumerable.Repeat("26", RowBytes)) + ",14," + string.Join(",", Enumerable.Repeat("10", RowBytes));
		hexGrid.ColumnDefinitions = new ColumnDefinitions(columns);
		hexGrid.RowDefinitions = new RowDefinitions(string.Join(",", Enumerable.Repeat("21", VisibleRows)));
		for (var r = 0; r < VisibleRows; r++)
		{
			var offset = new TextBlock { FontFamily = Mono, FontSize = 12, Foreground = MutedBrush, VerticalAlignment = VerticalAlignment.Center };
			Grid.SetRow(offset, r);
			hexGrid.Children.Add(offset);
			rowOffsets[r] = offset;
			for (var i = 0; i < RowBytes; i++)
			{
				var row = r;
				var col = i;
				(cells[r, i], cellText[r, i]) = Cell(r, i + 1, new Thickness(i % 4 == 0 && i > 0 ? 2 : 0, 1, 1, 1), () => Click(row, col, false));
				(chars[r, i], charText[r, i]) = Cell(r, RowBytes + 2 + i, new Thickness(0, 1, 0, 1), () => Click(row, col, true));
			}
		}
	}

	(Border, TextBlock) Cell(int row, int column, Thickness margin, Action click)
	{
		var text = new TextBlock { FontFamily = Mono, FontSize = 12, Foreground = TextBrush, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
		var cell = new Border { Background = Brushes.Transparent, CornerRadius = new CornerRadius(3), Margin = margin, Child = text, Cursor = new Cursor(StandardCursorType.Hand) };
		cell.PointerPressed += (_, e) =>
		{
			click();
			e.Handled = true;
		};
		Grid.SetRow(cell, row);
		Grid.SetColumn(cell, column);
		hexGrid.Children.Add(cell);
		return (cell, text);
	}

	void Click(int row, int column, bool text)
	{
		if (session.Document is null)
			return;
		var at = session.TopOffset + (long)row * RowBytes + column;
		if (at > session.Length)
			return;
		session.Discard.Disarm();
		session.SetCursor(at);
		session.TextColumn = text;
		keysBox.Focus();
		Render();
	}

	void ClampTop()
	{
		var max = Math.Max(0, session.RowCount - VisibleRows);
		if (session.TopOffset / RowBytes > max)
			session.ScrollToRow(max);
	}

	void OnKeys(object? sender, KeyEventArgs e)
	{
		if (session.Document is null || busy)
			return;
		session.Discard.Disarm();
		var control = e.KeyModifiers.HasFlag(KeyModifiers.Control);
		string? said = null;
		switch (e.Key)
		{
			case Key.Left: session.MoveCursor(-1); break;
			case Key.Right: session.MoveCursor(1); break;
			case Key.Up: session.MoveCursor(-RowBytes); break;
			case Key.Down: session.MoveCursor(RowBytes); break;
			case Key.PageUp: session.MoveCursor(-(long)RowBytes * VisibleRows); break;
			case Key.PageDown: session.MoveCursor((long)RowBytes * VisibleRows); break;
			case Key.Home: session.SetCursor(control ? 0 : session.Cursor / RowBytes * RowBytes); break;
			case Key.End: session.SetCursor(control ? session.Length : Math.Min(session.Length, session.Cursor / RowBytes * RowBytes + RowBytes - 1)); break;
			case Key.Delete: said = session.DeleteAtCursor(); break;
			case Key.Back: said = session.Backspace(); break;
			case Key.Insert: session.InsertMode = !session.InsertMode; break;
			case Key.Tab: session.TextColumn = !session.TextColumn; break;
			case Key.Z when control: said = session.Undo(); break;
			case Key.Y when control: said = session.Redo(); break;
			default: return;
		}
		e.Handled = true;
		session.EnsureVisible(VisibleRows);
		if (said is not null)
			Say(said);
		else
			Render();
	}

	void OnTyped()
	{
		if (syncing)
			return;
		var typed = keysBox.Text ?? "";
		if (typed.Length == 0)
			return;
		syncing = true;
		try
		{
			keysBox.Text = "";
		}
		finally
		{
			syncing = false;
		}
		if (session.Document is null || busy)
		{
			Say(busy ? HexSession.BusyEdit : HexSession.OpenFirst);
			return;
		}
		var said = "";
		if (session.TextColumn)
			said = session.TypeText(typed);
		else
		{
			foreach (var c in typed)
			{
				if (char.IsWhiteSpace(c))
					continue;
				said = session.TypeHexDigit(c);
			}
		}
		session.EnsureVisible(VisibleRows);
		Say(said);
	}

	bool ConfirmDiscard(string what, string action, string target = "")
	{
		if (session.Discard.Allows(session.Document, action, target))
			return true;
		Say($"This file has edits that are not saved. Press again to {what} and drop them, or Save first.", true);
		return false;
	}

	public bool MayCloseWindow()
	{
		if (busy)
		{
			Say("The hex editor is still working on a file; wait until it is done, then close the window.", true);
			return false;
		}
		return ConfirmDiscard("close the window", "close-window");
	}

	void Edit(Func<string> change)
	{
		if (busy)
		{
			Say(HexSession.BusyEdit);
			return;
		}
		Say(change());
	}

	void DropPlan()
	{
		plan = null;
		previewRows.Children.Clear();
		previewScroll.IsVisible = false;
		applyBtn.IsVisible = false;
		dropBtn.IsVisible = false;
		results.IsVisible = true;
	}

	void Say(string sentence, bool keepArmed = false)
	{
		if (!keepArmed)
			session.Discard.Disarm();
		status.Text = sentence;
		QueueRender();
	}

	void QueueRender()
	{
		if (renderQueued)
			return;
		renderQueued = true;
		Dispatcher.UIThread.Post(() =>
		{
			renderQueued = false;
			Render();
		});
	}

	async Task RunAsync(Func<Task<string>> action)
	{
		if (busy)
			return;
		busy = true;
		session.Discard.Disarm();
		RenderButtons();
		try
		{
			Say(await action());
		}
		catch (Exception ex) when (HexSession.Expected(ex))
		{
			Say($"That did not work: {ex.Message}");
		}
		finally
		{
			busy = false;
			QueueRender();
		}
	}

	public async Task OpenPathAsync(string path, bool confirmed = false)
	{
		path = path.Trim().Trim('"');
		if (path.Length == 0 || busy)
			return;
		if (Directory.Exists(path))
		{
			await RunAsync(() => Task.Run(() => session.OpenFolder(path)));
			RenderFolder();
			return;
		}
		if (!File.Exists(path))
		{
			Say($"{path} is not a file or a folder.");
			return;
		}
		if (!confirmed && !ConfirmDiscard("open that file", "open", path))
			return;
		DropPlan();
		hits = [];
		results.ItemsSource = null;
		await RunAsync(() => Task.Run(() => session.Open(path)));
	}

	async Task PickFileAsync()
	{
		if (TopLevel.GetTopLevel(this) is not { } top || busy)
			return;
		if (!ConfirmDiscard("pick another file", "pick"))
			return;
		var revision = session.Document?.Revision;
		var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Open a file in the hex editor", AllowMultiple = false });
		if (files.Count == 0)
			return;
		if (files[0].TryGetLocalPath() is not { } path)
		{
			Say("That file has no path on this computer.");
			return;
		}
		pathBox.Text = path;
		await OpenPathAsync(path, session.Document?.Revision == revision);
	}

	async Task PickFolderAsync()
	{
		if (TopLevel.GetTopLevel(this) is not { } top)
			return;
		var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Open a folder to search", AllowMultiple = false });
		if (folders.Count == 0 || folders[0].TryGetLocalPath() is not { } path)
			return;
		await OpenPathAsync(path);
	}

	async Task SaveAsAsync()
	{
		if (session.Document is not { } doc || TopLevel.GetTopLevel(this) is not { } top)
			return;
		var target = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { Title = "Save as", SuggestedFileName = doc.DisplayName });
		if (target?.TryGetLocalPath() is not { } path)
			return;
		await RunAsync(() => Task.Run(() => session.SaveAs(path)));
	}

	async Task PickTableAsync()
	{
		if (TopLevel.GetTopLevel(this) is not { } top)
			return;
		var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
		{
			Title = "Load a table file",
			AllowMultiple = false,
			FileTypeFilter = [new FilePickerFileType("Table files (*.tbl, *.txt)") { Patterns = ["*.tbl", "*.txt"] }, new FilePickerFileType("All files") { Patterns = ["*"] }],
		});
		if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path)
			return;
		Say(session.LoadTable(path));
	}

	async Task OnFolderFilePickedAsync()
	{
		if (syncing || folderList.SelectedIndex < 0 || folderList.SelectedIndex >= session.FolderFiles.Count)
			return;
		var path = session.FolderFiles[folderList.SelectedIndex].Path;
		pathBox.Text = path;
		await OpenPathAsync(path);
		if (!string.Equals(session.Document?.SourcePath, Path.GetFullPath(path), StringComparison.Ordinal))
			Unselect(folderList);
	}

	void Unselect(ListBox list)
	{
		syncing = true;
		try
		{
			list.SelectedIndex = -1;
		}
		finally
		{
			syncing = false;
		}
	}

	void RenderFolder()
	{
		syncing = true;
		try
		{
			folderList.ItemsSource = session.FolderFiles.Select(f => f.Relative).ToList();
			folderList.SelectedIndex = -1;
		}
		finally
		{
			syncing = false;
		}
		folderList.IsVisible = session.FolderFiles.Count > 0;
		folderText.Text = session.Folder is { } folder ? $"{folder}: pick a file to open it. Search \"In the folder\" reads every file under it." : "No folder is open.";
		if (session.Folder is not null)
			scopeBox.SelectedIndex = 1;
	}

	HexQuery Query()
	{
		var mode = modeBox.SelectedIndex switch { 1 => HexSearchMode.Hex, 2 => HexSearchMode.Regex, _ => HexSearchMode.Text };
		var query = new HexQuery(mode, findBox.Text ?? "")
		{
			Encoding = HexEncodings.All[Math.Max(0, encodingBox.SelectedIndex)],
			IgnoreCase = caseBox.IsChecked == true,
			RegexOnText = regexTextBox.IsChecked == true,
		};
		return session.WithTable(query, tableBox.IsChecked == true && mode == HexSearchMode.Text);
	}

	HexFolderOptions? Scope(out string? refusal)
	{
		refusal = null;
		if (scopeBox.SelectedIndex != 1)
			return null;
		if (session.Folder is not { } folder)
		{
			refusal = "Open a folder first (Open folder…, or type its path).";
			return null;
		}
		return new HexFolderOptions(folder) { Include = includeBox.Text ?? "", Exclude = excludeBox.Text ?? "" };
	}

	async Task SearchingAsync(Func<CancellationToken, Action<string, int>, string> work)
	{
		if (busy)
			return;
		busy = true;
		session.Discard.Disarm();
		cancel = new CancellationTokenSource();
		var token = cancel.Token;
		stopBtn.IsVisible = true;
		RenderButtons();
		var last = Environment.TickCount64;
		void Progress(string file, int done)
		{
			var now = Environment.TickCount64;
			if (now - last < 200)
				return;
			last = now;
			Dispatcher.UIThread.Post(() => searchText.Text = $"Reading {file} ({done} files done)…");
		}
		try
		{
			searchText.Text = "Searching…";
			searchText.Text = await Task.Run(() => work(token, Progress));
		}
		catch (Exception ex) when (HexSession.Expected(ex) || ex is OperationCanceledException)
		{
			searchText.Text = $"That did not work: {ex.Message}";
		}
		finally
		{
			busy = false;
			stopBtn.IsVisible = false;
			cancel.Dispose();
			cancel = null;
			QueueRender();
		}
	}

	async Task FindAsync()
	{
		var folder = Scope(out var refusal);
		if (refusal is not null)
		{
			searchText.Text = refusal;
			return;
		}
		DropPlan();
		var query = Query();
		HexFindOutcome? outcome = null;
		await SearchingAsync((token, progress) =>
		{
			outcome = session.Find(query, folder, token, progress);
			return outcome.Sentence;
		});
		if (outcome is null)
			return;
		hits = outcome.Hits;
		syncing = true;
		try
		{
			results.ItemsSource = hits.Take(MaxShown).Select(h => h.Line).ToList();
			results.SelectedIndex = -1;
		}
		finally
		{
			syncing = false;
		}
		if (hits.Count > MaxShown)
			searchText.Text += $" The first {MaxShown} are listed.";
	}

	async void OnResultPicked()
	{
		if (syncing || results.SelectedIndex < 0 || results.SelectedIndex >= hits.Count)
			return;
		var hit = hits[results.SelectedIndex];
		if (hit.Path is { } path && !string.Equals(session.Document?.SourcePath, path, StringComparison.Ordinal))
		{
			if (busy)
				return;
			if (!ConfirmDiscard("open the file of that match", "open", path))
			{
				Unselect(results);
				return;
			}
			pathBox.Text = path;
			await RunAsync(() => Task.Run(() => session.Open(path)));
		}
		if (session.Document is null)
			return;
		session.SetCursor(Math.Min(hit.Offset, session.Length));
		session.EnsureVisible(VisibleRows);
		Render();
	}

	async Task PreviewAsync()
	{
		var folder = Scope(out var refusal);
		if (refusal is not null)
		{
			searchText.Text = refusal;
			return;
		}
		DropPlan();
		var query = Query();
		var replacement = replaceBox.Text ?? "";
		var keep = keepLengthBox.IsChecked == true;
		HexReplacePlan? made = null;
		await SearchingAsync((token, progress) =>
		{
			made = session.PreviewReplace(query, replacement, keep, folder, out var sentence, token, progress);
			return sentence;
		});
		if (made is null)
			return;
		plan = made;
		previewRows.Children.Clear();
		foreach (var item in made.Items.Take(MaxShown))
		{
			var box = new CheckBox
			{
				IsChecked = item.Accepted, IsEnabled = item.Refused is null, Foreground = TextBrush, Padding = new Thickness(4, 0), MinHeight = 22,
				Content = new TextBlock { Text = item.Preview, FontFamily = Mono, FontSize = 12 },
			};
			box.IsCheckedChanged += (_, _) =>
			{
				item.Accepted = box.IsChecked == true;
				RenderButtons();
			};
			previewRows.Children.Add(box);
		}
		if (made.Items.Count > MaxShown)
			previewRows.Children.Add(new TextBlock { Text = $"…and {made.Items.Count - MaxShown} more; {made.Items.Skip(MaxShown).Count(i => i.Accepted)} of them are ticked.", FontSize = 11, Foreground = MutedBrush });
		results.IsVisible = false;
		previewScroll.IsVisible = true;
		applyBtn.IsVisible = true;
		dropBtn.IsVisible = true;
		RenderButtons();
	}

	async Task ApplyAsync()
	{
		if (plan is not { } confirmed)
			return;
		string? said = null;
		await SearchingAsync((_, _) =>
		{
			said = session.ApplyReplace(confirmed, true);
			return said;
		});
		DropPlan();
		hits = [];
		results.ItemsSource = null;
		if (said is not null)
			Say(said);
	}

	void RenderButtons()
	{
		var open = session.Document is not null;
		saveBtn.IsEnabled = open && !busy && session.Dirty && session.Document?.SourcePath is not null;
		saveAsBtn.IsEnabled = open && !busy;
		undoBtn.IsEnabled = open && !busy && session.Document!.CanUndo;
		redoBtn.IsEnabled = open && !busy && session.Document!.CanRedo;
		closeBtn.IsEnabled = open && !busy;
		modeBtn.Content = session.InsertMode ? "Insert" : "Overwrite";
		columnBtn.Content = session.TextColumn ? "Typing: text" : "Typing: hex";
		var folderScope = scopeBox.SelectedIndex == 1;
		findBtn.IsEnabled = !busy && (folderScope ? session.Folder is not null : open);
		previewBtn.IsEnabled = findBtn.IsEnabled;
		includeBox.IsEnabled = folderScope;
		excludeBox.IsEnabled = folderScope;
		tableBox.IsEnabled = session.Table is not null;
		if (plan is { } p)
		{
			applyBtn.Content = $"Apply {p.AcceptedCount} ticked";
			applyBtn.IsEnabled = !busy && p.AcceptedCount > 0;
		}
	}

	void RenderHex()
	{
		var total = session.RowCount;
		var max = Math.Max(0, total - VisibleRows);
		syncing = true;
		try
		{
			hexScroll.Maximum = max;
			hexScroll.ViewportSize = VisibleRows;
			hexScroll.Value = Math.Min(max, session.TopOffset / RowBytes);
			hexScroll.IsVisible = max > 0;
		}
		finally
		{
			syncing = false;
		}
		IReadOnlyList<HexRowView> rows;
		try
		{
			rows = session.Rows(VisibleRows);
		}
		catch (Exception ex) when (HexSession.Expected(ex))
		{
			rows = [];
			status.Text = $"The file could not be read: {ex.Message}";
		}
		for (var r = 0; r < VisibleRows; r++)
		{
			var row = r < rows.Count ? rows[r] : null;
			rowOffsets[r].Text = row is null ? "" : row.Offset.ToString("X8", CultureInfo.InvariantCulture);
			for (var i = 0; i < RowBytes; i++)
			{
				var has = row is not null && i < row.Bytes.Length;
				var at = row is not null && row.Offset + i == session.Cursor;
				cellText[r, i].Text = has ? row!.Bytes[i].ToString("X2", CultureInfo.InvariantCulture) : at && session.PendingNibble is null ? "··" : "";
				if (at && session.PendingNibble is { } n && !session.TextColumn)
					cellText[r, i].Text = n.ToString("X", CultureInfo.InvariantCulture) + "_";
				charText[r, i].Text = has ? HexEncodings.Cell(row!.Bytes[i]).ToString() : "";
				cells[r, i].Background = at ? (session.TextColumn ? OtherCursorBrush : CursorBrush) : Brushes.Transparent;
				chars[r, i].Background = at ? (session.TextColumn ? CursorBrush : OtherCursorBrush) : Brushes.Transparent;
			}
		}
	}

	void DecodeRow(string name, string first, string? second, IBrush brush)
	{
		var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("70,*,*") };
		grid.Children.Add(new TextBlock { Text = name, FontSize = 12, Foreground = MutedBrush });
		var a = new TextBlock { Text = first, FontSize = 12, FontFamily = Mono, Foreground = brush, TextTrimming = TextTrimming.CharacterEllipsis };
		Grid.SetColumn(a, 1);
		if (second is null)
			Grid.SetColumnSpan(a, 2);
		grid.Children.Add(a);
		if (second is not null)
		{
			var b = new TextBlock { Text = second, FontSize = 12, FontFamily = Mono, Foreground = brush, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(8, 0, 0, 0) };
			Grid.SetColumn(b, 2);
			grid.Children.Add(b);
		}
		inspector.Children.Add(grid);
	}

	void Render()
	{
		heading.Text = session.Heading;
		RenderHex();
		string line;
		IReadOnlyList<HexInspectRow> values;
		try
		{
			line = session.CursorLine;
			values = session.Inspect();
		}
		catch (Exception ex) when (HexSession.Expected(ex))
		{
			line = $"The file could not be read: {ex.Message}";
			values = [];
		}
		cursorText.Text = line;
		inspector.Children.Clear();
		if (values.Count == 0)
			inspector.Children.Add(new TextBlock { Text = "Open a file and click a byte to see it as numbers and text.", FontSize = 12, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap });
		if (values.Count > 1)
		{
			string V(string name) => HexInspector.Value(values, name) ?? "";
			DecodeRow("", "little endian", "big endian", MutedBrush);
			DecodeRow("8 bits", $"{V("uint8")} unsigned", $"{V("int8")} signed", TextBrush);
			foreach (var kind in new[] { "uint16", "int16", "uint32", "int32", "uint64", "int64", "float", "double" })
				DecodeRow(kind, V(kind + " LE"), V(kind + " BE"), TextBrush);
			DecodeRow("bits", V("bits"), null, TextBrush);
			foreach (var value in values.SkipWhile(v => v.Name != "bits").Skip(1))
				DecodeRow(value.Name, value.Value, null, TextBrush);
		}
		else if (values.Count == 1)
			DecodeRow(values[0].Name, values[0].Value, null, TextBrush);
		tableText.Text = session.Table is { } table ? $"Loaded: {table.Name}, {table.Count} entries." : "No table is loaded.";
		RenderButtons();
	}
}
