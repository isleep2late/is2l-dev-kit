using System.Globalization;
using Isleep2late.Files.Services;
using Isleep2late.Files.Services.HexTool;

namespace Isleep2late.Files.Views;

public sealed class HexEditorPage : ContentPage
{
	const int PageRows = 16;
	const int RowBytes = 8;
	const int MaxShown = 100;

	static readonly Color CursorFill = Color.FromArgb("#3B4F7A");

	readonly IHexFiles files;
	readonly HexSession session;
	readonly VerticalStackLayout root = new() { Spacing = 8, Padding = new Thickness(12) };
	readonly Label heading = new() { FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = Ui.Text, LineBreakMode = LineBreakMode.WordWrap };
	readonly Label status = new() { FontSize = 12, TextColor = Ui.Muted, LineBreakMode = LineBreakMode.WordWrap };
	readonly Label cursorText = new() { FontSize = 12, TextColor = Ui.Text, LineBreakMode = LineBreakMode.WordWrap };
	readonly Label pageLabel = new() { FontSize = 11, TextColor = Ui.Muted, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center };
	readonly Label searchText = new() { FontSize = 12, TextColor = Ui.Muted, LineBreakMode = LineBreakMode.WordWrap };
	readonly Label tableText = new() { FontSize = 11, TextColor = Ui.Muted, LineBreakMode = LineBreakMode.WordWrap };
	readonly Entry gotoBox = Field("Go to offset (0x1A0, 416, +16)");
	readonly Entry bytesBox = Field("Bytes in hex (4D 5A 00), or text");
	readonly Entry findBox = Field("Find: text, hex (4D 5A ?? 00) or a regex");
	readonly Entry replaceBox = Field("Replace with (same kind; empty removes)");
	readonly Grid hexGrid = new() { ColumnSpacing = 0, RowSpacing = 0 };
	readonly VerticalStackLayout inspector = new() { Spacing = 1 };
	readonly VerticalStackLayout results = new() { Spacing = 4 };
	readonly VerticalStackLayout previewRows = new() { Spacing = 2 };
	readonly Label[] rowOffsets = new Label[PageRows];
	readonly Label[] rowText = new Label[PageRows];
	readonly Label[,] cells = new Label[PageRows, RowBytes];
	readonly Button saveBtn;
	readonly Button saveAsBtn;
	readonly Button undoBtn;
	readonly Button redoBtn;
	readonly Button closeBtn;
	readonly Button modeBtn;
	readonly Button encodingBtn;
	readonly Button applyBtn;
	readonly Button dropBtn;
	readonly Switch insertSwitch;
	readonly Switch caseSwitch;
	readonly Switch regexTextSwitch;
	readonly Switch tableSwitch;
	readonly Switch keepLengthSwitch;

	static HexSession? shared;

	public static HexSession? OpenSession => shared;

	HexSearchMode mode = HexSearchMode.Text;
	HexTextEncoding encoding = HexTextEncoding.Utf8;
	IReadOnlyList<HexHitView> hits = [];
	HexReplacePlan? plan;
	bool busy;
	bool renderQueued;

	static IHexFiles PlatformFiles() =>
#if ANDROID
		new Platforms.Android.AndroidHexFiles();
#elif IOS
		new Platforms.iOS.iOSHexFiles();
#else
		throw new PlatformNotSupportedException("The hex editor page runs on Android and iOS.");
#endif

	static HexSession NewSession()
	{
		var work = Path.Combine(FileSystem.CacheDirectory, "hexeditor", "work");
		_ = Task.Run(() => HexSession.SweepWorkFolders(work));
		return new HexSession(HexSession.NewWorkFolder(work)) { RowBytes = RowBytes };
	}

	public HexEditorPage() : this(PlatformFiles())
	{
	}

	public HexEditorPage(IHexFiles files)
	{
		this.files = files;
		session = shared ??= NewSession();
		Title = HexSession.Title;
		BackgroundColor = Ui.Bg;

		root.Add(Ui.SectionHeader(HexSession.Title));
		root.Add(Ui.Caption(HexSession.Lead));

		var openBtn = Ui.Action("Open a file…", Ui.Positive);
		openBtn.Clicked += Ui.Guard(OpenFileAsync, Say, "Open a file");
		saveBtn = Ui.Action("Save", Ui.Positive);
		saveBtn.Clicked += Ui.Guard(SaveAsync, Say, "Save the file");
		saveAsBtn = Ui.Action("Save as…");
		saveAsBtn.Clicked += Ui.Guard(SaveAsAsync, Say, "Save as");
		undoBtn = Ui.Action("Undo");
		undoBtn.Clicked += (_, _) => Edit(session.Undo);
		redoBtn = Ui.Action("Redo");
		redoBtn.Clicked += (_, _) => Edit(session.Redo);
		closeBtn = Ui.Action("Close the file");
		closeBtn.Clicked += Ui.Guard(CloseAsync, Say, "Close the file");
		var top = new VerticalStackLayout { Spacing = 6 };
		top.Add(openBtn);
		top.Add(Pair(saveBtn, saveAsBtn));
		top.Add(Pair(undoBtn, redoBtn));
		top.Add(closeBtn);
		top.Add(heading);
		top.Add(status);
		root.Add(Ui.Card(top));

		var prev = Ui.Small("◀ Previous");
		prev.Clicked += (_, _) => Page(-1);
		var next = Ui.Small("Next ▶");
		next.Clicked += (_, _) => Page(1);
		var nav = new Grid { ColumnSpacing = 6, ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)] };
		nav.Add(prev, 0);
		nav.Add(pageLabel, 1);
		nav.Add(next, 2);
		var goBtn = Ui.Small("Go");
		goBtn.Clicked += (_, _) => GoTo();
		gotoBox.Completed += (_, _) => GoTo();
		var gotoRow = new Grid { ColumnSpacing = 6, ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)] };
		gotoRow.Add(gotoBox, 0);
		gotoRow.Add(goBtn, 1);
		BuildHexGrid();
		Grid insertRow;
		(insertRow, insertSwitch) = Ui.SwitchRow("Insert (off: overwrite)", false);
		insertSwitch.Toggled += (_, e) =>
		{
			session.InsertMode = e.Value;
			QueueRender();
		};
		var writeHexBtn = Ui.Small("Write as hex");
		writeHexBtn.Clicked += (_, _) => Edit(() => session.WriteHex(bytesBox.Text ?? ""));
		var writeTextBtn = Ui.Small("Write as text");
		writeTextBtn.Clicked += (_, _) => Edit(() => session.TypeText(bytesBox.Text ?? ""));
		var deleteBtn = Ui.Small("Delete byte");
		deleteBtn.Clicked += (_, _) => Edit(() => session.DeleteAtCursor());
		var writeRow = new Grid { ColumnSpacing = 6, ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star), new(GridLength.Star)] };
		writeRow.Add(writeHexBtn, 0);
		writeRow.Add(writeTextBtn, 1);
		writeRow.Add(deleteBtn, 2);
		var (hexSection, hexBody) = Ui.Fold("Bytes");
		hexBody.Add(nav);
		hexBody.Add(gotoRow);
		hexBody.Add(new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = hexGrid });
		hexBody.Add(cursorText);
		hexBody.Add(bytesBox);
		hexBody.Add(writeRow);
		hexBody.Add(insertRow);
		root.Add(hexSection);

		var tableBtn = Ui.Small("Load a table (.tbl)…");
		tableBtn.Clicked += Ui.Guard(LoadTableAsync, Say, "Load a table");
		var tableOutBtn = Ui.Small("Take the table out");
		tableOutBtn.Clicked += (_, _) => Say(session.ClearTable());
		var (decodeSection, decodeBody) = Ui.Fold("Decoder (bytes at the cursor)");
		decodeBody.Add(inspector);
		decodeBody.Add(Ui.Caption("A table file has one line per code, like 80=A; /FF marks an end and *FE a line break."));
		decodeBody.Add(Pair(tableBtn, tableOutBtn));
		decodeBody.Add(tableText);
		root.Add(decodeSection);

		modeBtn = Ui.Small("Text");
		modeBtn.Clicked += Ui.Guard(PickModeAsync, Say, "Pick what to find");
		encodingBtn = Ui.Small(HexEncodings.Name(encoding));
		encodingBtn.Clicked += Ui.Guard(PickEncodingAsync, Say, "Pick the encoding");
		var findBtn = Ui.Action("Find", Ui.Positive);
		findBtn.Clicked += Ui.Guard(FindAsync, Say, "Find");
		findBox.Completed += Ui.Guard(FindAsync, Say, "Find");
		Grid caseRow, regexRow, tableRow, keepRow;
		(caseRow, caseSwitch) = Ui.SwitchRow("Any case", false);
		(regexRow, regexTextSwitch) = Ui.SwitchRow("Regex on text (not on bytes)", false);
		(tableRow, tableSwitch) = Ui.SwitchRow("Through the table", false);
		(keepRow, keepLengthSwitch) = Ui.SwitchRow("Same length only", false);
		var previewBtn = Ui.Action("Preview replace");
		previewBtn.Clicked += Ui.Guard(PreviewAsync, Say, "Preview the replace");
		applyBtn = Ui.Action("Apply", Ui.Positive);
		applyBtn.IsVisible = false;
		applyBtn.Clicked += Ui.Guard(ApplyAsync, Say, "Apply the replace");
		dropBtn = Ui.Action("Drop the preview");
		dropBtn.IsVisible = false;
		dropBtn.Clicked += (_, _) =>
		{
			DropPlan();
			Say("The preview was dropped. Nothing was written.");
		};
		var (searchSection, searchBody) = Ui.Fold("Search and replace");
		searchBody.Add(Ui.Caption(HexSession.SearchHelp));
		searchBody.Add(findBox);
		searchBody.Add(Pair(modeBtn, encodingBtn));
		searchBody.Add(caseRow);
		searchBody.Add(regexRow);
		searchBody.Add(tableRow);
		searchBody.Add(findBtn);
		searchBody.Add(Ui.Caption(HexSession.ReplaceHelp));
		searchBody.Add(replaceBox);
		searchBody.Add(keepRow);
		searchBody.Add(previewBtn);
		searchBody.Add(applyBtn);
		searchBody.Add(dropBtn);
		searchBody.Add(searchText);
		searchBody.Add(results);
		searchBody.Add(previewRows);
		root.Add(searchSection);

		Content = new ScrollView { Content = root };
		Say(session.Document is null ? HexSession.OpenFirst : "The file is still open from before.");
	}

	static Entry Field(string placeholder) => new()
	{
		FontSize = 13, FontFamily = "monospace", TextColor = Ui.Text, BackgroundColor = Ui.SurfaceAlt, HeightRequest = 42,
		Placeholder = placeholder, PlaceholderColor = Ui.Muted, IsSpellCheckEnabled = false, IsTextPredictionEnabled = false,
	};

	static Grid Pair(View left, View right)
	{
		var grid = new Grid { ColumnSpacing = 6, ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)] };
		grid.Add(left, 0);
		grid.Add(right, 1);
		return grid;
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		QueueRender();
	}

	void BuildHexGrid()
	{
		var columns = new ColumnDefinitionCollection { new ColumnDefinition(new GridLength(78)) };
		for (var i = 0; i < RowBytes; i++)
			columns.Add(new ColumnDefinition(new GridLength(i % 4 == 3 ? 31 : 27)));
		columns.Add(new ColumnDefinition(new GridLength(90)));
		hexGrid.ColumnDefinitions = columns;
		var rows = new RowDefinitionCollection();
		for (var r = 0; r < PageRows; r++)
			rows.Add(new RowDefinition(new GridLength(28)));
		hexGrid.RowDefinitions = rows;
		for (var r = 0; r < PageRows; r++)
		{
			rowOffsets[r] = new Label { FontFamily = "monospace", FontSize = 11, TextColor = Ui.Muted, VerticalTextAlignment = TextAlignment.Center };
			hexGrid.Add(rowOffsets[r], 0, r);
			for (var i = 0; i < RowBytes; i++)
			{
				var cell = new Label
				{
					FontFamily = "monospace", FontSize = 13, TextColor = Ui.Text,
					HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center,
					Margin = new Thickness(0, 1, i % 4 == 3 ? 4 : 0, 1),
				};
				var row = r;
				var col = i;
				var tap = new TapGestureRecognizer();
				tap.Tapped += (_, _) =>
				{
					var at = session.TopOffset + (long)row * RowBytes + col;
					if (session.Document is null || at > session.Length)
						return;
					session.SetCursor(at);
					QueueRender();
				};
				cell.GestureRecognizers.Add(tap);
				hexGrid.Add(cell, i + 1, r);
				cells[r, i] = cell;
			}
			rowText[r] = new Label { FontFamily = "monospace", FontSize = 11, TextColor = Ui.Muted, VerticalTextAlignment = TextAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
			hexGrid.Add(rowText[r], RowBytes + 1, r);
		}
	}

	void Say(string sentence)
	{
		status.Text = sentence;
		QueueRender();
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

	void QueueRender()
	{
		if (renderQueued)
			return;
		renderQueued = true;
		Dispatcher.Dispatch(() =>
		{
			renderQueued = false;
			Render();
		});
	}

	async Task BusyAsync(Func<Task<string>> work)
	{
		if (busy)
			return;
		busy = true;
		Render();
		try
		{
			Say(await work());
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

	async Task<bool> ConfirmDiscardAsync(string what) =>
		!session.Dirty || await Ui.ConfirmAsync(root, "Edits not saved", $"This file has edits that are not saved. They are dropped if you {what}.", "Drop the edits", "Cancel");

	async Task OpenFileAsync()
	{
		if (busy || !await ConfirmDiscardAsync("open another file"))
			return;
		if (await files.PickAsync() is not { } file)
			return;
		if (busy)
			return;
		DropPlan();
		ClearHits();
		await BusyAsync(() => Task.Run(() => session.Open(() => files.OpenRead(file), file.Name, file)));
	}

	public async Task OpenPathAsync(string path)
	{
		if (busy || !await ConfirmDiscardAsync("open another file"))
			return;
		DropPlan();
		ClearHits();
		await BusyAsync(() => Task.Run(() => session.Open(path)));
	}

	async Task CloseAsync()
	{
		if (busy || !await ConfirmDiscardAsync("close it"))
			return;
		DropPlan();
		ClearHits();
		Say(session.Close());
	}

	async Task SaveAsync()
	{
		if (busy)
			return;
		if (session.Document is null)
		{
			Say(HexSession.OpenFirst);
			return;
		}
		if (session.Origin is not HexPickedFile handle)
		{
			Say("This file cannot be written back where it came from; use Save as.");
			return;
		}
		var backups = Path.Combine(AppPaths.UserFilesDirectory, "hexeditor", "backups");
		await BusyAsync(() => session.SaveThroughAsync(
			snapshot => Task.Run(() => files.WriteExact(handle, snapshot.Path)),
			() => files.OpenRead(handle),
			backups));
	}

	async Task SaveAsAsync()
	{
		if (busy)
			return;
		if (session.Document is not { } doc)
		{
			Say(HexSession.OpenFirst);
			return;
		}
		var folder = Path.Combine(FileSystem.CacheDirectory, "hexeditor", "export");
		var name = string.Join("_", doc.DisplayName.Split(Path.GetInvalidFileNameChars()));
		var path = Path.Combine(folder, name.Length == 0 ? "file.bin" : name);
		await BusyAsync(async () =>
		{
			await Task.Run(() =>
			{
				Directory.CreateDirectory(folder);
				using var output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
				doc.WriteTo(output);
			});
			try
			{
				var where = await files.ExportAsync(path, Path.GetFileName(path));
				return where is null ? "Save as was cancelled. Nothing was written." : $"Saved a copy as {where}. The open file is still the first one; its edits are not saved there yet.";
			}
			finally
			{
				File.Delete(path);
			}
		});
	}

	async Task LoadTableAsync()
	{
		if (busy || await files.PickAsync() is not { } file)
			return;
		await BusyAsync(() => Task.Run(() => session.LoadTable(file.Name, () => files.OpenRead(file), file.Length)));
	}

	void Page(int direction)
	{
		session.ScrollToRow(session.TopOffset / RowBytes + (long)direction * PageRows);
		QueueRender();
	}

	void GoTo()
	{
		var said = session.GoTo(gotoBox.Text ?? "");
		session.EnsureVisible(PageRows);
		Say(said);
	}

	async Task PickModeAsync()
	{
		var pick = await Ui.ChooseAsync(root, "Find", null, "Cancel", "Text", "Hex", "Regex");
		mode = pick switch { "Hex" => HexSearchMode.Hex, "Regex" => HexSearchMode.Regex, "Text" => HexSearchMode.Text, _ => mode };
		modeBtn.Text = mode.ToString();
	}

	async Task PickEncodingAsync()
	{
		var names = HexEncodings.All.Select(HexEncodings.Name).ToArray();
		var pick = await Ui.ChooseAsync(root, "Encoding", null, "Cancel", names);
		var index = Array.IndexOf(names, pick);
		if (index < 0)
			return;
		encoding = HexEncodings.All[index];
		session.TypingEncoding = encoding;
		encodingBtn.Text = names[index];
	}

	HexQuery Query()
	{
		var query = new HexQuery(mode, findBox.Text ?? "") { Encoding = encoding, IgnoreCase = caseSwitch.IsToggled, RegexOnText = regexTextSwitch.IsToggled };
		return session.WithTable(query, tableSwitch.IsToggled && mode == HexSearchMode.Text);
	}

	void ClearHits()
	{
		hits = [];
		results.Clear();
		searchText.Text = "";
	}

	void DropPlan()
	{
		plan = null;
		previewRows.Clear();
		applyBtn.IsVisible = false;
		dropBtn.IsVisible = false;
	}

	async Task FindAsync()
	{
		if (busy)
			return;
		DropPlan();
		var query = Query();
		HexFindOutcome? outcome = null;
		await BusyAsync(async () =>
		{
			outcome = await Task.Run(() => session.Find(query));
			return outcome.Sentence;
		});
		if (outcome is null)
			return;
		hits = outcome.Hits;
		results.Clear();
		searchText.Text = outcome.Sentence + (hits.Count > MaxShown ? $" The first {MaxShown} are listed." : "");
		foreach (var hit in hits.Take(MaxShown))
		{
			var button = new Button
			{
				Text = hit.Line, FontSize = 11, FontFamily = "monospace", Padding = new Thickness(6, 0), HeightRequest = 34, CornerRadius = 8,
				BackgroundColor = Ui.SurfaceAlt, TextColor = Ui.Text, LineBreakMode = LineBreakMode.TailTruncation, HorizontalOptions = LayoutOptions.Fill,
			};
			button.Clicked += (_, _) =>
			{
				session.SetCursor(Math.Min(hit.Offset, session.Length));
				session.EnsureVisible(PageRows);
				Say($"At the match at 0x{hit.Offset:X}.");
			};
			results.Add(button);
		}
	}

	async Task PreviewAsync()
	{
		if (busy)
			return;
		DropPlan();
		ClearHits();
		var query = Query();
		var replacement = replaceBox.Text ?? "";
		var keep = keepLengthSwitch.IsToggled;
		HexReplacePlan? made = null;
		var sentence = "";
		await BusyAsync(async () =>
		{
			made = await Task.Run(() => session.PreviewReplace(query, replacement, keep, null, out sentence));
			return sentence;
		});
		searchText.Text = sentence;
		if (made is null)
			return;
		plan = made;
		foreach (var item in made.Items.Take(MaxShown))
		{
			var row = new Grid { ColumnSpacing = 6, ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star)] };
			var toggle = new Switch { IsToggled = item.Accepted, IsEnabled = item.Refused is null, VerticalOptions = LayoutOptions.Center };
			toggle.Toggled += (_, e) =>
			{
				item.Accepted = e.Value;
				RenderButtons();
			};
			row.Add(toggle, 0);
			row.Add(new Label { Text = item.Preview, FontSize = 11, FontFamily = "monospace", TextColor = Ui.Text, LineBreakMode = LineBreakMode.CharacterWrap, VerticalTextAlignment = TextAlignment.Center }, 1);
			previewRows.Add(row);
		}
		if (made.Items.Count > MaxShown)
			previewRows.Add(Ui.Caption($"…and {made.Items.Count - MaxShown} more; {made.Items.Skip(MaxShown).Count(i => i.Accepted)} of them are switched on."));
		applyBtn.IsVisible = true;
		dropBtn.IsVisible = true;
		RenderButtons();
	}

	async Task ApplyAsync()
	{
		if (busy || plan is not { } confirmed)
			return;
		if (!await Ui.ConfirmAsync(root, "Apply the replace", $"{confirmed.AcceptedCount} match{(confirmed.AcceptedCount == 1 ? "" : "es")} will be replaced in the working copy. Undo takes them back; the file is written only by Save.", "Apply", "Cancel"))
			return;
		await BusyAsync(() => Task.Run(() => session.ApplyReplace(confirmed, true)));
		DropPlan();
		ClearHits();
	}

	void RenderButtons()
	{
		var open = session.Document is not null;
		Ui.Enable(saveBtn, open && !busy && session.Dirty && session.Origin is HexPickedFile, Ui.Positive);
		Ui.Enable(saveAsBtn, open && !busy);
		Ui.Enable(undoBtn, open && !busy && session.Document!.CanUndo);
		Ui.Enable(redoBtn, open && !busy && session.Document!.CanRedo);
		Ui.Enable(closeBtn, open && !busy);
		if (plan is { } p)
		{
			applyBtn.Text = $"Apply {p.AcceptedCount} switched on";
			Ui.Enable(applyBtn, !busy && p.AcceptedCount > 0, Ui.Positive);
		}
	}

	void Render()
	{
		heading.Text = session.Heading;
		IReadOnlyList<HexRowView> rows;
		IReadOnlyList<HexInspectRow> values;
		string line;
		try
		{
			rows = session.Rows(PageRows);
			values = session.Inspect();
			line = session.CursorLine;
		}
		catch (Exception ex) when (HexSession.Expected(ex))
		{
			rows = [];
			values = [];
			line = $"The file could not be read: {ex.Message}";
		}
		for (var r = 0; r < PageRows; r++)
		{
			var row = r < rows.Count ? rows[r] : null;
			rowOffsets[r].Text = row is null ? "" : row.Offset.ToString("X8", CultureInfo.InvariantCulture);
			rowText[r].Text = row is null ? "" : new string(row.Bytes.Select(HexEncodings.Cell).ToArray());
			for (var i = 0; i < RowBytes; i++)
			{
				var has = row is not null && i < row.Bytes.Length;
				var at = row is not null && row.Offset + i == session.Cursor;
				cells[r, i].Text = has ? row!.Bytes[i].ToString("X2", CultureInfo.InvariantCulture) : at ? "··" : "";
				cells[r, i].BackgroundColor = at ? CursorFill : Colors.Transparent;
			}
		}
		var first = session.TopOffset;
		pageLabel.Text = session.Document is null ? "" : $"0x{first:X} to 0x{Math.Min(session.Length, first + (long)PageRows * RowBytes):X} of 0x{session.Length:X}";
		cursorText.Text = line;
		inspector.Clear();
		if (values.Count == 0)
			inspector.Add(Ui.Caption("Open a file and tap a byte to see it as numbers and text."));
		foreach (var value in values)
		{
			var grid = new Grid { ColumnSpacing = 8, ColumnDefinitions = [new(new GridLength(96)), new(GridLength.Star)] };
			grid.Add(new Label { Text = value.Name, FontSize = 12, TextColor = Ui.Muted }, 0);
			grid.Add(new Label { Text = value.Value, FontSize = 12, FontFamily = "monospace", TextColor = Ui.Text, LineBreakMode = LineBreakMode.TailTruncation }, 1);
			inspector.Add(grid);
		}
		tableText.Text = session.Table is { } table ? $"Loaded: {table.Name}, {table.Count} entries." : "No table is loaded.";
		RenderButtons();
	}
}
