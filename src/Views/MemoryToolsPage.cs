using System.Text;
using Isleep2late.Files.Services;
using Isleep2late.Files.Services.MemoryTools;

namespace Isleep2late.Files.Views;

public sealed class MemoryToolsPage : ContentPage
{
	readonly ILiveMemory live = FramePhone.OpenFileMemory();
	readonly MemorySession session;
	readonly HostDebugHook debug;
	readonly Label status = Ui.Caption(MemorySession.NotRunning);
	readonly Picker typePicker = new() { Title = "Size", ItemsSource = Enum.GetValues<MemoryValueType>().Select(MemoryValues.Label).ToList(), SelectedIndex = 0 };
	readonly Picker regionPicker = new() { Title = "Region" };
	readonly Entry valueBox = new() { Placeholder = "Value (12, 0x1F, 1.5)" };
	readonly Entry addressBox = new() { Placeholder = "Address (0x1000)" };
	readonly Label hitsText = new() { FontSize = 11, FontFamily = "monospace", TextColor = Ui.Text };
	readonly Label hexText = new() { FontSize = 11, FontFamily = "monospace", TextColor = Ui.Text };
	readonly VerticalStackLayout watchList = new() { Spacing = 4 };
	IDispatcherTimer? tick;
	CancellationTokenSource? running;
	string? lastSnapshot;

	public MemoryToolsPage()
	{
		Title = "Memory";
		BackgroundColor = Ui.Bg;
		session = new MemorySession(live);
		debug = new HostDebugHook(live);
		debug.Hit += (_, h) => MainThread.BeginInvokeOnMainThread(() => status.Text = $"Watchpoint hit at 0x{h.Address:X}.");
		var root = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(12) };
		root.Add(Ui.SectionHeader("Memory of the file open in the Hex Editor"));
		root.Add(status);
		root.Add(typePicker);
		root.Add(regionPicker);
		root.Add(valueBox);
		root.Add(Row(Scan("Exact", MemorySearchMode.Exact), Scan("Changed", MemorySearchMode.Changed), Scan("Same", MemorySearchMode.Unchanged)));
		root.Add(Row(Scan("Greater", MemorySearchMode.Greater), Scan("Less", MemorySearchMode.Less), Act("New", () => { session.Reset(); ShowHits(); return Task.CompletedTask; })));
		root.Add(Ui.Card(hitsText));
		root.Add(addressBox);
		root.Add(Row(Act("Read", ReadAsync), Act("Write", WriteAsync), Act("Watch", () => { AddWatch(); return Task.CompletedTask; })));
		root.Add(Row(Act("Hex", HexAsync), Act("Watchpoint", WatchpointAsync), Act("Breakpoint", BreakAsync), Act("Write back", WriteBackAsync)));
		root.Add(Ui.Card(hexText));
		root.Add(Ui.SectionHeader("Watch list"));
		root.Add(watchList);
		root.Add(Row(Act("Export", ExportAsync), Act("Pointers", PointerAsync), Act("Other app", () => { status.Text = MemorySession.RefuseExternalAttach(true); return Task.CompletedTask; })));
		Content = new ScrollView { Content = root };
	}

	MemoryValueType Type => (MemoryValueType) Math.Max(0, typePicker.SelectedIndex);

	static HorizontalStackLayout Row(params View[] views)
	{
		var row = new HorizontalStackLayout { Spacing = 6 };
		foreach (var v in views)
			row.Add(v);
		return row;
	}

	Button Act(string text, Func<Task> click)
	{
		var b = Ui.Action(text);
		b.Clicked += async (_, _) =>
		{
			try
			{
				await click();
			}
			catch (Exception ex)
			{
				status.Text = $"{text}: {ex.Message}";
			}
		};
		return b;
	}

	Button Scan(string text, MemorySearchMode mode) => Act(text, async () =>
	{
		RefreshRegions();
		session.Type = Type;
		session.Region = regionPicker.SelectedIndex >= 0 && regionPicker.SelectedIndex < live.Regions.Count ? live.Regions[regionPicker.SelectedIndex] : null;
		running?.Cancel();
		running = new CancellationTokenSource();
		status.Text = "Searching...";
		var value = valueBox.Text;
		status.Text = await Task.Run(() => session.ScanAsync(mode, value, running.Token));
		ShowHits();
	});

	void RefreshRegions()
	{
		var names = live.Regions.Select(r => $"{r.Name} 0x{r.Start:X}").ToList();
		if (regionPicker.ItemsSource is IList<string> old && old.SequenceEqual(names))
			return;
		regionPicker.ItemsSource = names;
		regionPicker.SelectedIndex = names.Count > 0 ? 0 : -1;
	}

	void ShowHits()
	{
		hitsText.Text = session.Searching
			? $"{session.HitCount:N0} matches\n" + string.Join("\n", session.Hits.Take(100).Select(h => $"{h.Address:X8} {MemoryValues.Format(h.Value, session.Type)}"))
			: "No search yet.";
		if (session.HitCount is > 0 and <= 20)
			addressBox.Text = $"0x{session.Hits[0].Address:X}";
	}

	bool Address(out ulong a)
	{
		if (MemoryValues.TryParseAddress(addressBox.Text, out a))
			return true;
		status.Text = "Type an address in hex.";
		return false;
	}

	async Task ReadAsync()
	{
		if (!Address(out var a))
			return;
		var v = await session.ReadValueAsync(a, Type, CancellationToken.None);
		status.Text = v is { } x ? $"0x{a:X} = {MemoryValues.Format(x, Type)}" : MemorySession.NotRunning;
	}

	async Task WriteAsync()
	{
		if (!Address(out var a))
			return;
		if (!MemoryValues.TryParse(valueBox.Text, Type, out var v))
		{
			status.Text = $"Type a {MemoryValues.Label(Type)} value.";
			return;
		}
		status.Text = await session.WriteValueAsync(a, Type, v, CancellationToken.None) ? $"Wrote at 0x{a:X}." : "The core did not take the write.";
	}

	void AddWatch()
	{
		if (!Address(out var a))
			return;
		session.AddWatch(a, Type);
		RenderWatches();
	}

	void RenderWatches()
	{
		watchList.Clear();
		foreach (var w in session.Watches)
		{
			var label = new Label { TextColor = Ui.Text, FontSize = 12, BindingContext = w, Text = Line(w) };
			var freeze = new Switch { IsToggled = w.Frozen };
			freeze.Toggled += (_, e) => session.SetFrozen(w, e.Value, e.Value && MemoryValues.TryParse(valueBox.Text, w.Type, out var fv) ? fv : null);
			var remove = Ui.Action("X");
			remove.Clicked += (_, _) => { session.RemoveWatch(w); RenderWatches(); };
			watchList.Add(Row(label, freeze, remove));
		}
	}

	static string Line(MemoryWatch w) => $"{w.Name} {MemoryValues.Label(w.Type)} = {MemoryValues.Format(w.Value, w.Type)}";

	async Task HexAsync()
	{
		if (!Address(out var a))
			return;
		var path = await session.SnapshotAsync(a, 128, Path.Combine(AppPaths.AppDataDirectory, "memory", "snapshots"), CancellationToken.None);
		var bytes = path is null ? null : await File.ReadAllBytesAsync(path);
		if (path is null || bytes is null)
		{
			status.Text = MemorySession.NotRunning;
			return;
		}
		lastSnapshot = path;
		var sb = new StringBuilder();
		for (var i = 0; i < bytes.Length; i += 8)
			sb.Append($"{a + (ulong) i:X8} ").AppendLine(Convert.ToHexString(bytes, i, Math.Min(8, bytes.Length - i)));
		hexText.Text = sb.ToString();
		status.Text = $"Snapshot saved to {path}. Edit it in the Hex Editor panel, then tap Write back to send the changed bytes back to memory.";
	}

	async Task WriteBackAsync()
	{
		if (lastSnapshot is not { } path)
		{
			status.Text = MemorySession.NotASnapshot;
			return;
		}
		var (_, message) = await MemorySession.CommitSnapshotAsync(path, null, CancellationToken.None);
		status.Text = message;
	}

	async Task WatchpointAsync()
	{
		if (!Address(out var a))
			return;
		var r = await debug.WatchAsync(a, MemoryValues.Size(Type), "w", CancellationToken.None);
		status.Text = r.Ok ? $"Watchpoint on 0x{a:X}." : $"Watchpoint: {r.Status}.";
	}

	async Task BreakAsync()
	{
		if (!Address(out var a))
			return;
		var r = await debug.BreakAsync(a, "exec", CancellationToken.None);
		status.Text = r.Ok ? $"Breakpoint on 0x{a:X}." : $"This core does not expose breakpoints ({r.Status}).";
	}

	async Task ExportAsync()
	{
		if (session.Watches.Count == 0)
		{
			status.Text = "Add a watch first.";
			return;
		}
		var dir = Path.Combine(AppPaths.AppDataDirectory, "memory", "exports");
		Directory.CreateDirectory(dir);
		var stem = Path.Combine(dir, $"watches-{DateTime.Now:yyyyMMdd-HHmmss}");
		await File.WriteAllTextAsync(stem + ".watch.json", session.ExportWatchJson(live.System));
		await File.WriteAllTextAsync(stem + ".txt", session.ExportRawCodes());
		status.Text = $"Saved {stem}.watch.json and .txt.";
	}

	async Task PointerAsync()
	{
		if (!Address(out var a))
			return;
		running?.Cancel();
		running = new CancellationTokenSource();
		var found = await Task.Run(() => session.PointerScanAsync(a, 0x1000, live.Regions.Any(r => r.Start + r.Length > uint.MaxValue) ? 8 : 4, running.Token));
		hexText.Text = string.Join("\n", found.Take(100).Select(p => $"[{p.Base:X8}]+0x{p.Offset:X}"));
		status.Text = $"{found.Count} pointer candidates.";
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		RefreshRegions();
		tick ??= Dispatcher.CreateTimer();
		tick.Interval = TimeSpan.FromMilliseconds(250);
		tick.Tick -= OnTick;
		tick.Tick += OnTick;
		tick.Start();
	}

	protected override void OnDisappearing()
	{
		tick?.Stop();
		base.OnDisappearing();
	}

	async void OnTick(object? s, EventArgs e)
	{
		if (session.Watches.Count == 0)
			return;
		try
		{
			await session.RefreshWatchesAsync(CancellationToken.None);
			await debug.PollAsync(CancellationToken.None);
		}
		catch
		{
			return;
		}
		foreach (var row in watchList.Children.OfType<HorizontalStackLayout>())
			if (row.Children.FirstOrDefault() is Label { BindingContext: MemoryWatch w } l)
				l.Text = Line(w);
	}
}
