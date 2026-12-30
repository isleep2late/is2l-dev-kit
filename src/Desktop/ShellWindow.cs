using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Isleep2late.Files.Services;
using Isleep2late.Files.Services.Documents;
using Isleep2late.Files.Services.HexTool;
using Isleep2late.Files.Services.MemoryTools;
using Isleep2late.Files.Services.Plugins;
using Isleep2late.Plugins;

namespace Isleep2late.Files.Desktop;

public sealed class ShellWindow : Window, IFrameShell
{
	public const string AddedMark = "\U0001F9E9  ";
	public const string NothingShown = "Every panel is hidden. Open Plug-ins and tick Shown on the ones you want.";
	public const string NothingFound = "No panel matches the search.";
	public const string SearchHint = "Find a panel";
	public const string TabsView = "Tabs of the main window";
	public const string OpenedFileKind = "file";

	private readonly PluginRegistry registry = PluginRegistry.Shared;
	private readonly TabControl tabs = new() { Margin = new Thickness(8, 4, 8, 0) };
	private readonly TextBlock status = EditorUi.Status();
	private readonly TextBlock empty = EditorUi.Caption(NothingShown);
	private readonly TextBox search = EditorUi.Box("", SearchHint);
	private readonly Dictionary<string, TabItem> tabOf = new(StringComparer.OrdinalIgnoreCase);
	private readonly HexEditorPanel hexEditor;
	private readonly DocumentService documents;
	private readonly FilesWorkbench filesBench;
	private FilesPanel? filesPanel;
	private MemoryPanel? memoryPanel;
	private PluginLoader? loader;

	public ShellWindow()
	{
		Title = $"{HostInfo.ProductName} {HostInfo.ProductVersion} (frame {FrameVersion.Value})";
		Width = 1180;
		Height = 820;
		MinWidth = 640;
		MinHeight = 420;
		EditorUi.KeepOnScreen(this);
		Background = EditorUi.Field;
		try
		{
			Icon = new WindowIcon(AssetLoader.Open(new Uri($"avares://{HostInfo.ExecutableName}/Assets/icon.png")));
		}
		catch (Exception ex) when (ex is FileNotFoundException or InvalidOperationException or ArgumentException)
		{
		}
		hexEditor = new HexEditorPanel(Path.Combine(AppPaths.AppDataDirectory, "hexeditor", "work"));
		Closed += (_, _) => hexEditor.Session.Dispose();
		var docRoot = Path.Combine(AppPaths.AppDataDirectory, "documents");
		documents = new DocumentService(docRoot);
		DocumentDialogs.Wire(documents, PickPathAsync, SavePathAsync);
		filesBench = new FilesWorkbench(documents, Path.Combine(docRoot, "work"));
		Closed += (_, _) =>
		{
			filesBench.CloseAll();
			memoryPanel?.Close();
		};
		LoadPlugins();
		Content = Layout();
		Apply();
		registry.Changed += OnRegistryChanged;
		var relay = PluginOpenRelay.Listen(registry.Store.Root, path => Dispatcher.UIThread.Invoke(() => OpenRelayedPlugin(path)));
		Closed += (_, _) =>
		{
			registry.Changed -= OnRegistryChanged;
			relay?.Dispose();
		};
		Dispatcher.UIThread.UnhandledException += OnPanelFailure;
		Closed += (_, _) => Dispatcher.UIThread.UnhandledException -= OnPanelFailure;
		Opened += (_, _) => PluginParts.Confirm();
		Opened += async (_, _) =>
		{
			if (loader is { } l && await PluginConsentWindow.AskPendingAsync(this, registry, l.Consent) is { } said)
				Say(said.Replace(Environment.NewLine, " "));
		};
		if (PluginCommand.OpenedFileMessage is { } openedLine)
			Dispatcher.UIThread.Post(() => PluginsWindow.Open(this, openedLine), DispatcherPriority.Background);
	}

	public Window Window => this;

	public IReadOnlyList<string> PluginLoadLog => loader?.Log ?? [];

	public IReadOnlyList<LoadedPanel> AddedPanels => loader?.Panels ?? [];

	public IReadOnlyList<PanelOrderView> PanelOrderViews() =>
		[new PanelOrderView(TabsView, () => FramePanelRows.Rows(registry, AddedPanels))];

	private void LoadPlugins()
	{
		try
		{
			loader = new PluginLoader(registry, new PluginHostServices
			{
				Game = OpenedFile,
				ReadMemory = ReadOpenedFile,
				Core = KitCores.For,
				Documents = () => documents,
				Consent = new PluginConsent(registry.Store.Root),
				ConfirmLaunch = (question, _) => PluginConsentWindow.ConfirmLaunchAsync(this, question),
			});
			loader.LoadAll();
			PluginScripts.Wire(registry);
		}
		catch (Exception ex)
		{
			Say($"Plug-ins did not load: {ex.GetType().Name}: {ex.Message}");
		}
	}

	private Task<string?> PickPathAsync(CancellationToken ct) => OnUi(async () =>
	{
		var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Open a file for a plug-in", AllowMultiple = false });
		return files.Count == 0 ? null : files[0].TryGetLocalPath();
	});

	private Task<string?> SavePathAsync(string suggested) => OnUi(async () =>
		(await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { Title = "Save as", SuggestedFileName = suggested }))?.TryGetLocalPath());

	private static Task<T> OnUi<T>(Func<Task<T>> act) =>
		Dispatcher.UIThread.CheckAccess() ? act() : Dispatcher.UIThread.InvokeAsync(act);

	private PluginGame? OpenedFile() =>
		hexEditor.Session.Document is { } doc ? new PluginGame(OpenedFileKind, doc.SourcePath ?? doc.DisplayName, "") : null;

	private Task<byte[]?> ReadOpenedFile(ulong address, int length)
	{
		byte[]? Read()
		{
			if (hexEditor.Session.Document is not { } doc || length <= 0 || length > 16 * 1024 * 1024 || address >= (ulong) doc.Length)
				return null;
			try
			{
				return doc.ReadBytes((long) address, (int) Math.Min(length, doc.Length - (long) address));
			}
			catch (Exception ex) when (HexSession.Expected(ex))
			{
				return null;
			}
		}
		return Task.FromResult(Dispatcher.UIThread.CheckAccess() ? Read() : Dispatcher.UIThread.Invoke(Read));
	}

	private ILiveMemory OpenFileMemory() => new DelegateMemory(
		KitCores.OpenFile,
		() => hexEditor.Session.Document is not null,
		() => hexEditor.Session.Document is { } doc ? [new MemoryRegion("File", 0, (ulong) doc.Length)] : [],
		(address, length, _) => ReadOpenedFile(address, length),
		(address, data, _) => Task.FromResult(WriteOpenedFile(address, data)));

	private bool WriteOpenedFile(ulong address, byte[] data)
	{
		bool Write()
		{
			if (hexEditor.Session.Document is not { } doc || address + (ulong) data.Length > (ulong) doc.Length)
				return false;
			try
			{
				doc.Overwrite((long) address, data);
				return true;
			}
			catch (Exception ex) when (HexSession.Expected(ex))
			{
				return false;
			}
		}
		return Dispatcher.UIThread.CheckAccess() ? Write() : Dispatcher.UIThread.Invoke(Write);
	}

	private async Task SendToHexAsync(string path)
	{
		if (tabOf.TryGetValue(FrameBuiltins.HexPanel, out var hex) && tabs.Items.Contains(hex))
			tabs.SelectedItem = hex;
		await hexEditor.OpenPathAsync(path);
	}

	public bool OpenInFiles(string path)
	{
		if (!tabOf.TryGetValue(FrameBuiltins.FilesPanel, out var tab) || !tabs.Items.Contains(tab) || filesPanel is null)
			return false;
		tabs.SelectedItem = tab;
		_ = filesPanel.OpenAsync(path);
		return true;
	}

	private Control BuiltinContent(FramePanel panel)
	{
		if (string.Equals(panel.Key, FrameBuiltins.HexPanel, StringComparison.OrdinalIgnoreCase))
			return hexEditor;
		if (string.Equals(panel.Key, FrameBuiltins.FilesPanel, StringComparison.OrdinalIgnoreCase))
			return filesPanel ??= new FilesPanel(filesBench, SendToHexAsync);
		if (string.Equals(panel.Key, FrameBuiltins.RePanel, StringComparison.OrdinalIgnoreCase))
			return new RePanel(Path.Combine(AppPaths.AppDataDirectory, "re", "notes"));
		if (string.Equals(panel.Key, FrameBuiltins.MemoryPanel, StringComparison.OrdinalIgnoreCase))
			return memoryPanel ??= new MemoryPanel(OpenFileMemory, SendToHexAsync);
		if (string.Equals(panel.Key, FrameBuiltins.ScriptsPanel, StringComparison.OrdinalIgnoreCase))
		{
			var box = EditorUi.Stack(8);
			box.Margin = new Thickness(16);
			box.Children.Add(EditorUi.Heading(FrameBuiltins.ScriptsTitle));
			box.Children.Add(EditorUi.Caption("Runs the script/1 scripts that installed plug-ins contribute under contributes.scripts, and takes typed commands (type help)."));
			box.Children.Add(EditorUi.Act("Open the script console", () => ScriptConsoleWindow.Open(this)));
			return box;
		}
		return Problem($"{panel.Title}: this build has no such tool.");
	}

	private Control Layout()
	{
		var title = new TextBlock { Text = HostInfo.ProductName, FontSize = 16, FontWeight = FontWeight.Bold, Foreground = EditorUi.Ink, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
		search.Width = 220;
		search.TextChanged += (_, _) => Apply();
		search.KeyDown += (_, e) =>
		{
			if (e.Key != Key.Enter)
				return;
			if (tabs.Items.OfType<TabItem>().FirstOrDefault(t => t.IsVisible) is { } first)
				tabs.SelectedItem = first;
			e.Handled = true;
		};
		var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right };
		buttons.Children.Add(EditorUi.ActAsync(PluginPanelActions.AddPanelButton, AddAsync, Say, EditorUi.Good));
		buttons.Children.Add(EditorUi.Act(PanelOrder.ArrangeButton, () => PanelOrderWindow.Open(this)));
		buttons.Children.Add(EditorUi.Act(AddedMark + FrameBuiltins.PluginsTitle, () => PluginsWindow.Open(this)));
		var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*"), Margin = new Thickness(12, 10, 12, 4) };
		bar.Children.Add(title);
		Grid.SetColumn(search, 1);
		bar.Children.Add(search);
		Grid.SetColumn(buttons, 2);
		bar.Children.Add(buttons);
		status.Margin = new Thickness(12, 4, 12, 8);
		empty.Margin = new Thickness(20, 16);
		var dock = new DockPanel();
		DockPanel.SetDock(bar, Dock.Top);
		DockPanel.SetDock(status, Dock.Bottom);
		DockPanel.SetDock(empty, Dock.Top);
		dock.Children.Add(bar);
		dock.Children.Add(status);
		dock.Children.Add(empty);
		dock.Children.Add(tabs);
		return dock;
	}

	private void OnRegistryChanged() => Dispatcher.UIThread.Post(Apply);

	private TabItem TabFor(FramePanel panel)
	{
		var cacheKey = (panel.Added is null ? "" : "+") + panel.Key;
		if (tabOf.TryGetValue(cacheKey, out var have))
			return have;
		var tab = new TabItem { Tag = panel.Key };
		if (panel.Added is { } added)
		{
			tab.Header = AddedMark + added.Spec.Title;
			tab.Content = new ScrollViewer { Content = Build(added) };
		}
		else
		{
			tab.Header = panel.Title;
			tab.Content = BuiltinContent(panel);
		}
		tabOf[cacheKey] = tab;
		return tab;
	}

	private Control Build(LoadedPanel panel)
	{
		try
		{
			var made = panel.Spec.Create();
			if (made is Is2l.Host.IPanelProvider described)
				return new Isleep2late.Render.DesktopPanelView(described, Isleep2late.Render.DesktopPanelView.HeadFor(() => this, Say, log: line => Say($"{panel.PluginName}: {line}"), pictures: PanelPictureFiles.Of(panel), secrets: PanelSecretMemory.For(panel.PluginId), natives: KitNatives.Own)) { Margin = new Thickness(16) };
			return made as Control ?? Problem($"{panel.PluginName}: the panel is not a desktop control.");
		}
		catch (Exception ex)
		{
			return Problem($"{panel.PluginName}: the panel failed to open ({ex.GetType().Name}: {ex.Message}).");
		}
	}

	private static TextBlock Problem(string text) =>
		new() { Text = text, Foreground = EditorUi.Amber, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16) };

	private void Apply()
	{
		var arranged = FramePanelRows.Arranged(registry, AddedPanels);
		var shown = arranged.Where(p => FramePanelRows.Shown(registry, p)).ToList();
		var found = FramePanelRows.Matching(shown, search.Text);
		var wanted = shown.Select(TabFor).ToList();
		var selected = tabs.SelectedItem as TabItem;
		if (!tabs.Items.OfType<TabItem>().SequenceEqual(wanted))
		{
			tabs.Items.Clear();
			foreach (var tab in wanted)
				tabs.Items.Add(tab);
		}
		foreach (var (panel, tab) in shown.Zip(wanted))
			tab.IsVisible = found.Contains(panel);
		var visible = wanted.Where(t => t.IsVisible).ToList();
		tabs.SelectedItem = selected is not null && visible.Contains(selected) ? selected : visible.FirstOrDefault();
		tabs.IsVisible = visible.Count > 0;
		empty.IsVisible = visible.Count == 0;
		empty.Text = shown.Count == 0 ? NothingShown : NothingFound;
	}

	private void Say(string line) => EditorUi.Say(status, line);

	private async Task AddAsync()
	{
		if (await PluginsWindow.PickAndInstallAsync(this, registry) is { } lines)
			Say(lines);
	}

	private string OpenRelayedPlugin(string path)
	{
		var line = PluginCommand.OpenInRunningApp(path);
		PluginsWindow.Open(this, line);
		return line;
	}

	private void OnPanelFailure(object? sender, DispatcherUnhandledExceptionEventArgs e)
	{
		e.Handled = true;
		Say($"A panel ran into a problem and the step was dropped: {e.Exception.GetType().Name}: {e.Exception.Message}");
	}

	protected override void OnClosing(WindowClosingEventArgs e)
	{
		if (!e.Cancel && !e.IsProgrammatic && e.CloseReason == WindowCloseReason.WindowClosing && !hexEditor.MayCloseWindow())
		{
			e.Cancel = true;
			if (tabOf.TryGetValue(FrameBuiltins.HexPanel, out var hex) && tabs.Items.Contains(hex))
				tabs.SelectedItem = hex;
			return;
		}
		base.OnClosing(e);
	}
}
