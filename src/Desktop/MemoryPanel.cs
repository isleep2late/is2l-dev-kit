using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Isleep2late.Files.Services;
using Isleep2late.Files.Services.MemoryTools;

namespace Isleep2late.Files.Desktop;

public sealed class MemoryPanel : UserControl
{
	public const string PanelTitle = "Memory";

	private readonly Func<ILiveMemory> openFile;
	private readonly Func<string, Task> openInHex;
	private readonly TextBlock status = EditorUi.Status();
	private readonly ComboBox sourceBox = new() { MinWidth = 220 };
	private readonly ComboBox typeBox = new() { ItemsSource = Enum.GetValues<MemoryValueType>().Select(MemoryValues.Label).ToArray(), SelectedIndex = 0, MinWidth = 90 };
	private readonly ComboBox regionBox = new() { MinWidth = 180 };
	private readonly TextBox valueBox = new() { Watermark = "Value (12, 0x1F, 1.5)", Width = 160 };
	private readonly TextBox addressBox = new() { Watermark = "Address (0x1000)", Width = 160 };
	private readonly TextBox lengthBox = new() { Watermark = "Length", Text = "256", Width = 80 };
	private readonly TextBox regionStartBox = new() { Watermark = "Region start", Width = 140 };
	private readonly TextBox regionLengthBox = new() { Watermark = "Region length", Width = 140 };
	private readonly TextBlock hitsText = EditorUi.Line("");
	private readonly StackPanel watchList = EditorUi.Stack();
	private readonly TextBlock pointerText = EditorUi.Line("");
	private readonly CheckBox alignedBox = new() { Content = "Aligned", IsChecked = true };
	private readonly CheckBox bigEndianBox = new() { Content = "Big-endian core", IsChecked = false };
	private readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromMilliseconds(250) };
	private ILiveMemory live;
	private MemorySession session;
	private HostDebugHook debug;
	private CancellationTokenSource? running;

	public MemoryPanel(Func<ILiveMemory> openFile, Func<string, Task> openInHex)
	{
		this.openFile = openFile;
		this.openInHex = openInHex;
		live = openFile();
		session = new MemorySession(live);
		debug = NewDebug(live);
		var root = EditorUi.Stack(8);
		root.Margin = new Thickness(16);
		root.Children.Add(EditorUi.Heading("Memory: search, watch, freeze"));
		root.Children.Add(EditorUi.Caption("Reads and writes the file open in the Hex Editor, or the memory of a core plug-in you installed. The Dev Kit ships no cores; the core list stays empty until a core host registers one."));
		root.Children.Add(status);
		root.Children.Add(EditorUi.Section("Source"));
		root.Children.Add(EditorUi.Buttons(sourceBox, bigEndianBox, EditorUi.Act("Refresh", RefreshSources)));
		root.Children.Add(EditorUi.Buttons(regionStartBox, regionLengthBox, EditorUi.Act("Add region", AddRegion)));
		root.Children.Add(EditorUi.Section("Search"));
		root.Children.Add(EditorUi.Buttons(typeBox, regionBox, alignedBox, valueBox));
		root.Children.Add(EditorUi.Buttons(
			Scan("Exact", MemorySearchMode.Exact),
			Scan("Changed", MemorySearchMode.Changed),
			Scan("Unchanged", MemorySearchMode.Unchanged),
			Scan("Greater", MemorySearchMode.Greater),
			Scan("Less", MemorySearchMode.Less),
			Scan("Unknown (first)", MemorySearchMode.Unknown),
			EditorUi.Act("New search", () => { session.Reset(); ShowHits(); EditorUi.Say(status, "Search cleared."); })));
		root.Children.Add(EditorUi.Card(hitsText));
		root.Children.Add(EditorUi.Section("Address"));
		root.Children.Add(EditorUi.Buttons(addressBox, lengthBox,
			EditorUi.ActAsync("Read", ReadAsync, Fail),
			EditorUi.ActAsync("Write value", WriteAsync, Fail),
			EditorUi.Act("Watch", AddWatch),
			EditorUi.ActAsync("Snapshot to Hex Editor", HexAsync, Fail),
			EditorUi.ActAsync("Watchpoint (writes)", WatchpointAsync, Fail),
			EditorUi.ActAsync("Breakpoint", BreakAsync, Fail)));
		root.Children.Add(EditorUi.Section("Watch list"));
		root.Children.Add(watchList);
		root.Children.Add(EditorUi.Buttons(
			EditorUi.ActAsync("Export watch list", ExportAsync, Fail),
			EditorUi.ActAsync("Pointer scan for address", PointerAsync, Fail),
			EditorUi.Act("Attach to another program", () => EditorUi.Say(status, MemorySession.RefuseExternalAttach(false)))));
		root.Children.Add(EditorUi.Card(pointerText));
		Content = EditorUi.Scroll(root);
		RefreshSources();
		sourceBox.SelectionChanged += (_, _) => SwitchSource();
		KitCores.Changed += OnCoresChanged;
		tick.Tick += async (_, _) => await TickAsync();
		AttachedToVisualTree += (_, _) => tick.Start();
		DetachedFromVisualTree += (_, _) =>
		{
			tick.Stop();
			running?.Cancel();
		};
	}

	public void Close()
	{
		KitCores.Changed -= OnCoresChanged;
		tick.Stop();
		running?.Cancel();
		session.Dispose();
		debug.Dispose();
	}

	private static HostDebugHook NewDebug(ILiveMemory memory) => new(memory);

	private void OnCoresChanged() => Dispatcher.UIThread.Post(RefreshSources);

	private MemoryValueType Type => (MemoryValueType) Math.Max(0, typeBox.SelectedIndex);

	private void Fail(string why) => EditorUi.Say(status, why);

	private void RefreshSources()
	{
		var keep = sourceBox.SelectedItem as string;
		var items = new List<string> { KitCores.OpenFile };
		items.AddRange(KitCores.Systems);
		sourceBox.ItemsSource = items;
		sourceBox.SelectedItem = keep is not null && items.Contains(keep) ? keep : items[0];
		RefreshRegions();
	}

	private void SwitchSource()
	{
		var name = sourceBox.SelectedItem as string ?? KitCores.OpenFile;
		if (name == live.System || (name == KitCores.OpenFile && live is DelegateMemory))
			return;
		running?.Cancel();
		session.Dispose();
		debug.Dispose();
		live = name == KitCores.OpenFile ? openFile() : new CoreAccessMemory(name, () => KitCores.For(name)) { BigEndian = bigEndianBox.IsChecked == true };
		session = new MemorySession(live);
		debug = NewDebug(live);
		RenderWatches();
		ShowHits();
		RefreshRegions();
		EditorUi.Say(status, $"Source: {name}.");
	}

	private void AddRegion()
	{
		if (!MemoryValues.TryParseAddress(regionStartBox.Text, out var start) || !MemoryValues.TryParseAddress(regionLengthBox.Text, out var length) || length == 0)
		{
			EditorUi.Say(status, "Type a region start and length in hex.");
			return;
		}
		if (live is not CoreAccessMemory core)
		{
			EditorUi.Say(status, "The open file has one region, the whole file; regions are for core sources.");
			return;
		}
		core.AddRegion($"0x{start:X}+0x{length:X}", start, length);
		RefreshRegions();
	}

	private void RefreshRegions()
	{
		regionBox.ItemsSource = live.Regions.Select(r => $"{r.Name} 0x{r.Start:X}").ToArray();
		regionBox.SelectedIndex = live.Regions.Count > 0 ? 0 : -1;
	}

	private Button Scan(string label, MemorySearchMode mode) => EditorUi.ActAsync(label, async () =>
	{
		RefreshRegions();
		session.Type = Type;
		session.Aligned = alignedBox.IsChecked == true;
		session.Region = regionBox.SelectedIndex >= 0 && regionBox.SelectedIndex < live.Regions.Count ? live.Regions[regionBox.SelectedIndex] : null;
		running?.Cancel();
		running = new CancellationTokenSource();
		EditorUi.Say(status, "Searching...");
		var token = running.Token;
		var said = await Task.Run(() => session.ScanAsync(mode, valueBox.Text, token));
		EditorUi.Say(status, said);
		ShowHits();
	}, Fail);

	private void ShowHits()
	{
		var shown = session.Hits.Take(MemorySession.ShownHits).Select(h => $"0x{h.Address:X8}  {MemoryValues.Format(h.Value, session.Type)}  (was {MemoryValues.Format(h.Previous, session.Type)})");
		hitsText.Text = session.Searching ? $"{session.HitCount:N0} matches\n{string.Join("\n", shown)}" : "No search yet.";
		if (session.HitCount is > 0 and <= 20 && session.Hits[0] is { } first)
			addressBox.Text = $"0x{first.Address:X}";
	}

	private bool Address(out ulong address)
	{
		if (MemoryValues.TryParseAddress(addressBox.Text, out address))
			return true;
		EditorUi.Say(status, "Type an address in hex.");
		return false;
	}

	private async Task ReadAsync()
	{
		if (!Address(out var a))
			return;
		var v = await session.ReadValueAsync(a, Type, CancellationToken.None);
		EditorUi.Say(status, v is { } x ? $"0x{a:X} = {MemoryValues.Format(x, Type)}" : MemorySession.NotRunning);
	}

	private async Task WriteAsync()
	{
		if (!Address(out var a))
			return;
		if (!MemoryValues.TryParse(valueBox.Text, Type, out var v))
		{
			EditorUi.Say(status, $"Type a {MemoryValues.Label(Type)} value.");
			return;
		}
		var ok = await session.WriteValueAsync(a, Type, v, CancellationToken.None);
		EditorUi.Say(status, ok ? $"Wrote {MemoryValues.Format(v, Type)} at 0x{a:X}." : "The source did not take the write.");
	}

	private void AddWatch()
	{
		if (!Address(out var a))
			return;
		session.AddWatch(a, Type);
		RenderWatches();
	}

	private void RenderWatches()
	{
		watchList.Children.Clear();
		foreach (var w in session.Watches)
		{
			var freeze = new CheckBox { Content = "Freeze", IsChecked = w.Frozen };
			freeze.IsCheckedChanged += (_, _) => session.SetFrozen(w, freeze.IsChecked == true, MemoryValues.TryParse(valueBox.Text, w.Type, out var fv) && freeze.IsChecked == true ? fv : null);
			var name = new TextBox { Text = w.Name, Width = 160 };
			name.LostFocus += (_, _) => w.Name = name.Text ?? w.Name;
			var value = new TextBlock { Text = $"0x{w.Address:X8} {MemoryValues.Label(w.Type)} = {MemoryValues.Format(w.Value, w.Type)}", Foreground = EditorUi.Ink, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, Tag = w };
			watchList.Children.Add(EditorUi.Buttons(name, value, freeze, EditorUi.Act("Remove", () => { session.RemoveWatch(w); RenderWatches(); })));
		}
	}

	private async Task TickAsync()
	{
		if (session.Watches.Count == 0)
			return;
		await session.RefreshWatchesAsync(CancellationToken.None);
		await debug.PollAsync(CancellationToken.None);
		foreach (var row in watchList.Children.OfType<WrapPanel>())
			foreach (var t in row.Children.OfType<TextBlock>())
				if (t.Tag is MemoryWatch w)
					t.Text = $"0x{w.Address:X8} {MemoryValues.Label(w.Type)} = {MemoryValues.Format(w.Value, w.Type)}";
	}

	private async Task HexAsync()
	{
		if (!Address(out var a))
			return;
		var len = int.TryParse(lengthBox.Text, out var l) ? Math.Clamp(l, 1, 1 << 20) : 256;
		var bytes = await session.ReadBytesAsync(a, len, CancellationToken.None);
		if (bytes is null)
		{
			EditorUi.Say(status, MemorySession.NotRunning);
			return;
		}
		var dir = Path.Combine(AppPaths.AppDataDirectory, "memory", "snapshots");
		Directory.CreateDirectory(dir);
		var stem = string.Concat(live.System.Select(c => char.IsLetterOrDigit(c) ? c : '-'));
		var path = Path.Combine(dir, $"{stem}-{a:X8}-{len:X}.bin");
		await File.WriteAllBytesAsync(path, bytes);
		await openInHex(path);
		EditorUi.Say(status, $"Snapshot of 0x{a:X} ({len} bytes) is open in the Hex Editor; edits there change the snapshot file, not the source.");
	}

	private async Task WatchpointAsync()
	{
		if (!Address(out var a))
			return;
		var r = await debug.WatchAsync(a, MemoryValues.Size(Type), "w", CancellationToken.None);
		if (r.Ok && session.Watches.All(w => w.Address != a))
		{
			session.AddWatch(a, Type, $"watchpoint 0x{a:X}");
			RenderWatches();
		}
		EditorUi.Say(status, r.Ok ? $"Watchpoint set on 0x{a:X} (checked on every refresh)." : $"Watchpoint: {r.Status}.");
	}

	private async Task BreakAsync()
	{
		if (!Address(out var a))
			return;
		var r = await debug.BreakAsync(a, "exec", CancellationToken.None);
		EditorUi.Say(status, r.Ok ? $"Breakpoint set on 0x{a:X}." : $"This source does not expose breakpoints ({r.Status}).");
	}

	private async Task ExportAsync()
	{
		if (session.Watches.Count == 0)
		{
			EditorUi.Say(status, "Add a watch first.");
			return;
		}
		var dir = Path.Combine(AppPaths.AppDataDirectory, "memory", "exports");
		Directory.CreateDirectory(dir);
		var stem = Path.Combine(dir, $"watches-{DateTime.Now:yyyyMMdd-HHmmss}");
		await File.WriteAllTextAsync(stem + ".watch.json", session.ExportWatchJson(live.System));
		await File.WriteAllTextAsync(stem + ".txt", session.ExportRawCodes());
		EditorUi.Say(status, $"Saved {stem}.watch.json and .txt.");
	}

	private async Task PointerAsync()
	{
		if (!Address(out var a))
			return;
		var size = live.Regions.Any(r => r.Start + r.Length > uint.MaxValue) ? 8 : 4;
		running?.Cancel();
		running = new CancellationTokenSource();
		EditorUi.Say(status, "Scanning for pointers...");
		var token = running.Token;
		var found = await Task.Run(() => session.PointerScanAsync(a, 0x1000, size, token));
		pointerText.Text = found.Count == 0 ? "No pointers found within 0x1000 of that address." : string.Join("\n", found.Take(200).Select(p => $"[0x{p.Base:X8}] + 0x{p.Offset:X}"));
		EditorUi.Say(status, $"{found.Count} pointer candidates.");
	}
}
