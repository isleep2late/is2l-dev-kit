using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Isleep2late.Files.Services;
using Isleep2late.Files.Services.Plugins;

namespace Isleep2late.Files.Desktop;

public sealed record PanelOrderView(string Name, Func<IReadOnlyList<OrderRow>> Rows);

public sealed class PanelOrderWindow : Window
{
	public const string Title_ = PanelOrder.ArrangeButton;
	public const string Lead = "Drag a row by its handle, or pick a row and use the buttons. Favourites stay first. Hidden panels keep their place.";
	public const string Keys = "Keys: Alt+Up and Alt+Down move the picked row one place, Alt+Home and Alt+End move it to the top or the bottom.";
	public const string PickFirst = "Pick a row first.";

	private static readonly IBrush Picked = new SolidColorBrush(Color.Parse("#24406E"));
	private static readonly IBrush DropLine = new SolidColorBrush(Color.Parse("#E4B02E"));
	private static PanelOrderWindow? shown;

	private readonly IFrameShell owner;
	private readonly PluginRegistry registry;
	private readonly IReadOnlyList<PanelOrderView> views;
	private readonly StackPanel list = new() { Spacing = 2 };
	private readonly ScrollViewer scroller;
	private readonly DispatcherTimer edgeTimer = new() { Interval = TimeSpan.FromMilliseconds(30) };
	private double dragY;

	public const double EdgeBand = 30;
	public const double EdgeStep = 14;
	private readonly TextBlock status = EditorUi.Status();
	private readonly List<(OrderRow Row, Border Card)> cards = [];
	private int view;
	private string? picked;
	private string? dragging;
	private string? dropBefore;
	private bool dropAtEnd;

	private PanelOrderWindow(IFrameShell owner, PluginRegistry registry, IReadOnlyList<PanelOrderView> views)
	{
		this.owner = owner;
		this.registry = registry;
		this.views = views;
		EditorUi.Frame(this, owner.Window, Title_, 560, 780);
		var top = new StackPanel { Spacing = 6, Margin = new Thickness(16, 16, 16, 6) };
		top.Children.Add(EditorUi.Section("ARRANGE PANELS"));
		top.Children.Add(EditorUi.Caption(Lead));
		if (views.Count > 1)
		{
			var pick = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, Background = EditorUi.Field, Foreground = EditorUi.Ink };
			foreach (var v in views)
				pick.Items.Add(v.Name);
			pick.SelectedIndex = 0;
			pick.SelectionChanged += (_, _) =>
			{
				view = Math.Max(0, pick.SelectedIndex);
				picked = null;
				Render();
			};
			top.Children.Add(pick);
		}
		var bottom = new StackPanel { Spacing = 4, Margin = new Thickness(16, 6, 16, 16) };
		bottom.Children.Add(EditorUi.Buttons(
			EditorUi.Act(PanelOrder.MoveUp, () => Step(OrderStep.Up)),
			EditorUi.Act(PanelOrder.MoveDown, () => Step(OrderStep.Down)),
			EditorUi.Act(PanelOrder.MoveTop, () => Step(OrderStep.Top)),
			EditorUi.Act(PanelOrder.MoveBottom, () => Step(OrderStep.Bottom)),
			EditorUi.ActAsync(PanelOrder.ResetButton, () => ResetAsync(this, registry, line => EditorUi.Say(status, line)), line => EditorUi.Say(status, line))));
		bottom.Children.Add(status);
		bottom.Children.Add(EditorUi.Caption(Keys));
		var dock = new DockPanel();
		DockPanel.SetDock(top, Dock.Top);
		DockPanel.SetDock(bottom, Dock.Bottom);
		dock.Children.Add(top);
		dock.Children.Add(bottom);
		scroller = new ScrollViewer { Content = list, Margin = new Thickness(16, 0), VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
		dock.Children.Add(scroller);
		edgeTimer.Tick += (_, _) => EdgeScroll();
		Content = dock;
		registry.Changed += OnChanged;
		Closed += (_, _) =>
		{
			registry.Changed -= OnChanged;
			edgeTimer.Stop();
		};
		AddHandler(KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
		Render();
	}

	private void OnChanged() => Dispatcher.UIThread.Post(Render);

	public static void Open(IFrameShell owner)
	{
		if (shown is { IsVisible: true } existing)
		{
			existing.Activate();
			return;
		}
		var window = new PanelOrderWindow(owner, PluginRegistry.Shared, owner.PanelOrderViews());
		shown = window;
		window.Closed += (_, _) =>
		{
			if (ReferenceEquals(shown, window))
				shown = null;
		};
		window.Show(owner.Window);
	}

	public static async Task ResetAsync(Window window, PluginRegistry registry, Action<string> say)
	{
		var stars = registry.Favourites.Count;
		if (stars == 0)
		{
			if (registry.Order.Count > 0 && !await EditorDialog.ConfirmAsync(window, PanelOrder.ResetButton, PanelOrder.ResetQuestion(0), PanelOrder.ResetButton))
				return;
			say(registry.ResetOrder());
			return;
		}
		var picked = await EditorDialog.ChooseAsync(window, PanelOrder.ResetButton, PanelOrder.ResetQuestion(stars), [PanelOrder.ResetButton, PanelOrder.ResetAllButton, "Cancel"]);
		if (picked == 0)
			say(registry.ResetOrder());
		else if (picked == 1)
			say(registry.ResetOrder(true));
	}

	private IReadOnlyList<OrderRow> Natural() => views[view].Rows();

	private void Step(OrderStep step)
	{
		if (picked is null)
		{
			EditorUi.Say(status, PickFirst);
			return;
		}
		EditorUi.Say(status, registry.MoveRow(Natural(), picked, step));
		Render();
	}

	private void OnKey(object? sender, KeyEventArgs e)
	{
		if (!e.KeyModifiers.HasFlag(KeyModifiers.Alt))
			return;
		OrderStep? step = e.Key switch
		{
			Key.Up => OrderStep.Up,
			Key.Down => OrderStep.Down,
			Key.Home => OrderStep.Top,
			Key.End => OrderStep.Bottom,
			_ => null,
		};
		if (step is not { } s)
			return;
		e.Handled = true;
		Step(s);
	}

	private void Render()
	{
		var keep = scroller.Offset;
		Dispatcher.UIThread.Post(() =>
		{
			scroller.Offset = new Vector(keep.X, Math.Clamp(keep.Y, 0, Math.Max(0, scroller.Extent.Height - scroller.Viewport.Height)));
			if (dragging is null && cards.Find(c => string.Equals(c.Row.Key, picked, StringComparison.OrdinalIgnoreCase)).Card is { } card)
				card.BringIntoView();
		}, DispatcherPriority.Loaded);
		list.Children.Clear();
		cards.Clear();
		foreach (var row in registry.ArrangedRows(Natural()))
		{
			var handle = new TextBlock { Text = PanelOrder.Handle, FontSize = 18, Foreground = EditorUi.Muted, Padding = new Thickness(6, 2, 10, 2), Cursor = new Cursor(StandardCursorType.SizeNorthSouth), VerticalAlignment = VerticalAlignment.Center };
			var title = new TextBlock { Text = row.Title, Foreground = row.Shown ? EditorUi.Ink : EditorUi.Muted, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
			var marks = new TextBlock
			{
				Text = (registry.IsFavourite(row.PluginId) ? PluginFavourites.Star + " " : "") + (row.Shown ? "" : PanelOrder.HiddenMark),
				Foreground = EditorUi.Muted,
				FontSize = 12,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(8, 0, 6, 0),
			};
			var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
			grid.Children.Add(handle);
			Grid.SetColumn(title, 1);
			grid.Children.Add(title);
			Grid.SetColumn(marks, 2);
			grid.Children.Add(marks);
			var card = new Border
			{
				Child = grid,
				Background = string.Equals(row.Key, picked, StringComparison.OrdinalIgnoreCase) ? Picked : EditorUi.CardFill,
				BorderBrush = Brushes.Transparent,
				BorderThickness = new Thickness(0, 2),
				CornerRadius = new CornerRadius(4),
				Padding = new Thickness(2, 3),
			};
			var key = row.Key;
			card.PointerPressed += (_, _) => Pick(key);
			handle.PointerPressed += (_, e) =>
			{
				Pick(key);
				dragging = key;
				dragY = e.GetPosition(scroller).Y;
				edgeTimer.Start();
				e.Pointer.Capture(handle);
				e.Handled = true;
			};
			handle.PointerMoved += (_, e) =>
			{
				if (dragging != key)
					return;
				dragY = e.GetPosition(scroller).Y;
				ShowDrop(e.GetPosition(list).Y);
			};
			handle.PointerReleased += (_, e) =>
			{
				if (dragging != key)
					return;
				Drop();
				e.Pointer.Capture(null);
			};
			handle.PointerCaptureLost += (_, _) =>
			{
				if (dragging != key)
					return;
				dragging = null;
				edgeTimer.Stop();
				ClearDrop();
			};
			cards.Add((row, card));
			list.Children.Add(card);
		}
	}

	public static double EdgeMove(double y, double height) =>
		y < EdgeBand ? -EdgeStep : y > height - EdgeBand ? EdgeStep : 0;

	private void EdgeScroll()
	{
		if (dragging is null)
		{
			edgeTimer.Stop();
			return;
		}
		var by = EdgeMove(dragY, scroller.Bounds.Height);
		if (by == 0)
			return;
		var max = Math.Max(0, scroller.Extent.Height - scroller.Viewport.Height);
		var next = Math.Clamp(scroller.Offset.Y + by, 0, max);
		if (next == scroller.Offset.Y)
			return;
		scroller.Offset = new Vector(scroller.Offset.X, next);
		ShowDrop(dragY + next);
	}

	private void Pick(string key)
	{
		picked = key;
		foreach (var (row, card) in cards)
			card.Background = string.Equals(row.Key, picked, StringComparison.OrdinalIgnoreCase) ? Picked : EditorUi.CardFill;
	}

	private void ClearDrop()
	{
		foreach (var (_, card) in cards)
			card.BorderBrush = Brushes.Transparent;
	}

	private void ShowDrop(double y)
	{
		ClearDrop();
		dropBefore = null;
		dropAtEnd = true;
		foreach (var (row, card) in cards)
		{
			if (y >= card.Bounds.Y + card.Bounds.Height / 2)
				continue;
			dropBefore = row.Key;
			dropAtEnd = false;
			card.BorderBrush = new LinearGradientBrush
			{
				StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
				EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
				GradientStops = [new GradientStop(((ISolidColorBrush) DropLine).Color, 0), new GradientStop(((ISolidColorBrush) DropLine).Color, 0.5), new GradientStop(Colors.Transparent, 0.5), new GradientStop(Colors.Transparent, 1)],
			};
			return;
		}
		if (cards.Count > 0)
			cards[^1].Card.BorderBrush = new LinearGradientBrush
			{
				StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
				EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
				GradientStops = [new GradientStop(Colors.Transparent, 0), new GradientStop(Colors.Transparent, 0.5), new GradientStop(((ISolidColorBrush) DropLine).Color, 0.5), new GradientStop(((ISolidColorBrush) DropLine).Color, 1)],
			};
	}

	private void Drop()
	{
		var key = dragging;
		dragging = null;
		edgeTimer.Stop();
		ClearDrop();
		if (key is null || (dropBefore is null && !dropAtEnd))
			return;
		var before = dropBefore;
		dropBefore = null;
		dropAtEnd = false;
		EditorUi.Say(status, registry.MoveRowBefore(Natural(), key, before));
		Render();
	}
}
