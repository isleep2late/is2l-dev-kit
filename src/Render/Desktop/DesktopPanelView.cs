using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Is2l.Host;
using Isleep2late.Files.Services.Plugins;

namespace Isleep2late.Render;

public sealed class DesktopPanelView : StackPanel, IDisposable
{
	private readonly DesktopPanelDrawer drawer;

	public DesktopPanelView(HostSlot<IPanelProvider> slot, string surface, PanelHead head)
	{
		drawer = new DesktopPanelDrawer(this);
		Surface = new PanelSurface(slot, surface, head, drawer.Draw);
		Start(head);
	}

	public DesktopPanelView(IPanelProvider only, PanelHead head)
	{
		drawer = new DesktopPanelDrawer(this);
		Surface = PanelSurface.Of(only, head, drawer.Draw);
		Start(head);
	}

	public DesktopPanelView(PanelOpening opening, PanelHead head)
	{
		drawer = new DesktopPanelDrawer(this);
		Surface = PanelSurface.Of(opening, head, drawer.Draw);
		Start(head);
	}

	public PanelSurface Surface { get; }

	public const string MarkClass = "panel-landmark";

	public static bool IsMark(Control view) => view.Classes.Contains(MarkClass);

	public Control? ViewOf(string id) => drawer.ViewOf(id);

	private IPanelPictures? pictures;

	private void OnArrived(string key) => Dispatcher.UIThread.Post(() => drawer.Arrived(key));

	private void Start(PanelHead head)
	{
		Spacing = 4;
		drawer.Act = act =>
		{
			if (act.Kind == PanelActKind.Down)
				Surface.Release(Surface.Held);
			_ = Surface.ActAsync(act, drawer.Action);
		};
		drawer.Keeps = Surface.Keeps;
		drawer.Log = line => Surface.Log(line);
		drawer.Pictures = pictures = head.Pictures;
		drawer.Secrets = head.Secrets;
		drawer.Natives = head.Natives;
		if (pictures is not null)
			pictures.Arrived += OnArrived;
		AddHandler(PointerPressedEvent, (_, _) =>
		{
			drawer.NextAction();
			var hold = Surface.Hold();
			DispatcherTimer.RunOnce(() => Surface.Release(hold), TimeSpan.FromMilliseconds(PanelSurface.LongestHold));
		}, RoutingStrategies.Tunnel, true);
		AddHandler(PointerReleasedEvent, (_, _) =>
		{
			var hold = Surface.Held;
			Dispatcher.UIThread.Post(() => Surface.Release(hold));
		}, RoutingStrategies.Tunnel, true);
		AddHandler(KeyDownEvent, (_, _) => drawer.NextAction(), RoutingStrategies.Tunnel, true);
		Surface.Reveal = Reveal;
		Surface.OnScreen = false;
		Surface.DrawNow();
	}

	public void Reveal(string id) => Dispatcher.UIThread.Post(() =>
	{
		if (drawer.ViewOf(id) is not { } view)
			return;
		Visual inner = view;
		foreach (var scroll in view.GetVisualAncestors().OfType<ScrollViewer>())
		{
			if (inner.TranslatePoint(default, scroll) is { } at && PanelLook.Reveal(at.Y + scroll.Offset.Y, inner.Bounds.Height, scroll.Offset.Y, scroll.Viewport.Height) is { } to)
				scroll.Offset = scroll.Offset.WithY(to);
			inner = scroll;
		}
	}, DispatcherPriority.Background);

	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		Surface.Visible = true;
	}

	protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnDetachedFromVisualTree(e);
		Surface.Visible = false;
	}

	public void Dispose()
	{
		if (pictures is not null)
			pictures.Arrived -= OnArrived;
		Surface.Dispose();
	}

	public static PanelHead HeadFor(Func<TopLevel?> top, Action<string> status, Func<Type, object?>? port = null, Func<string, bool>? has = null, Action<string>? log = null, IPanelPictures? pictures = null, IPanelSecrets? secrets = null, IPanelNatives? natives = null) =>
		new("desktop", new DesktopPanelAsk(top, status), work => Dispatcher.UIThread.Post(work))
		{
			Port = port ?? (_ => null),
			Has = has ?? (_ => false),
			Log = log,
			Pictures = pictures,
			Secrets = secrets,
			Natives = natives,
			Open = opening => OpenWindow(top, opening, inner => HeadFor(inner, status, port, has, log, pictures, secrets, natives)),
		};

	public static Task<string?> OpenWindow(Func<TopLevel?> top, PanelOpening opening, Func<Func<TopLevel?>, PanelHead> head)
	{
		if (!Dispatcher.UIThread.CheckAccess())
			return Dispatcher.UIThread.InvokeAsync(() => OpenWindow(top, opening, head));
		Window? window = null;
		var view = new DesktopPanelView(opening, head(() => window)) { Margin = new Thickness(16) };
		if (view.Surface.Provider is null && view.Surface.Last.Count == 0)
		{
			view.Surface.Log("the add-on has nothing to show there, so no window was opened");
			view.Dispose();
			return view.Surface.Result;
		}
		window = new Window
		{
			Title = opening.Title,
			Width = 640,
			Height = 520,
			MinWidth = 320,
			MinHeight = 200,
			WindowStartupLocation = WindowStartupLocation.CenterOwner,
			Background = new SolidColorBrush(Color.Parse("#0B1220")),
			Content = new ScrollViewer { Content = view },
		};
		var sure = false;
		var asking = false;
		void Shut()
		{
			sure = true;
			window.Close();
		}
		view.Surface.Shut = Shut;
		var ended = opening.Ending.Register(() => Dispatcher.UIThread.Post(Shut));
		window.Closing += async (_, e) =>
		{
			if (sure || e.CloseReason is WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown)
				return;
			if (asking)
			{
				e.Cancel = true;
				return;
			}
			var may = view.Surface.MayCloseAsync();
			if (may.IsCompletedSuccessfully && may.Result)
				return;
			e.Cancel = true;
			asking = true;
			try
			{
				if (await may)
					Shut();
			}
			finally
			{
				asking = false;
			}
		};
		window.Closed += (_, _) =>
		{
			ended.Dispose();
			view.Dispose();
		};
		if (top() is Window owner)
			window.Show(owner);
		else
			window.Show();
		return view.Surface.Result;
	}
}

public sealed class DesktopPanelDrawer(Panel root) : PanelDrawer<Control>
{
	private static readonly Dictionary<PanelInk, IBrush> Inks = new()
	{
		[PanelInk.Text] = Brush("#EAF0FA"),
		[PanelInk.Dim] = Brush("#93A1BC"),
		[PanelInk.Head] = Brush("#5E6E8C"),
		[PanelInk.Accent] = Brush("#E4572E"),
		[PanelInk.Good] = Brush("#7FD1AE"),
		[PanelInk.Warn] = Brush("#E4B02E"),
	};

	private static readonly Dictionary<PanelRole, IBrush> Fills = new()
	{
		[PanelRole.Plain] = Brush("#1F2A40"),
		[PanelRole.Primary] = Brush("#E4572E"),
		[PanelRole.Positive] = Brush("#2FA36B"),
		[PanelRole.Danger] = Brush("#7A2E2E"),
	};

	private static IBrush Brush(string color) => new SolidColorBrush(Color.Parse(color)).ToImmutable();

	private static IBrush Ink(PanelNode node) => Inks.GetValueOrDefault(node.Ink, Inks[PanelInk.Text]);

	private static double Points(PanelTextSize size) => PanelLook.Points(size, false);

	private static readonly string[] FixedNames = ["Consolas", "Menlo", "DejaVu Sans Mono", "Liberation Mono", "Noto Sans Mono", "Ubuntu Mono", "Courier New"];

	private static readonly FontFamily Fixed = new(FixedNames.FirstOrDefault(name => FontManager.Current.SystemFonts.Any(have => string.Equals(have.Name, name, StringComparison.OrdinalIgnoreCase))) ?? "monospace");

	private static readonly FuncDataTemplate<string> Words = new((text, _) => new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });

	private static readonly FuncDataTemplate<string> CentredWords = new((text, _) => new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center });

	private static void Face(TemplatedControl control, bool mono)
	{
		if (mono)
			control.FontFamily = Fixed;
		else
			control.ClearValue(TemplatedControl.FontFamilyProperty);
	}

	private sealed class SwitchRow : Grid
	{
		public readonly TextBlock Label = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
		public readonly ToggleSwitch Toggle = new() { OnContent = "On", OffContent = "Off", FontSize = 10, VerticalAlignment = VerticalAlignment.Center };

		public SwitchRow()
		{
			ColumnDefinitions = new ColumnDefinitions("*,Auto");
			ColumnSpacing = 8;
			SetColumn(Toggle, 1);
			Children.Add(Label);
			Children.Add(Toggle);
		}
	}

	private sealed class FoldBox : StackPanel
	{
		public readonly Button Head = new() { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, ContentTemplate = Words };
		public readonly StackPanel Inside = new() { Spacing = 3 };

		public FoldBox()
		{
			Spacing = 3;
			Children.Add(Head);
			Children.Add(Inside);
		}
	}

	private sealed class Field(Func<Action, bool> safely) : TextBox
	{
		protected override Type StyleKeyOverride => typeof(TextBox);

		public PanelNode Node = null!;

		public void Show(string text, int caret)
		{
			SelectAll();
			SelectedText = text;
			CaretIndex = caret;
		}

		public bool Takes(string typed)
		{
			var (text, from, to) = (Text ?? "", SelectionStart, SelectionEnd);
			if (!PanelInputs.Takes(Node, text, from, to, typed))
				return false;
			if (!PanelInputs.TooLong(Node, text, from, to, typed))
				return true;
			var (next, caret) = PanelInputs.Pasted(Node, text, from, to, typed);
			Show(next, caret);
			return false;
		}

		public void Safely(RoutedEventArgs e, Action work)
		{
			if (safely(work))
				return;
			e.Handled = true;
			safely(() => Show(Text ?? "", (Text ?? "").Length));
		}

		private TextPresenter? words;

		private void Settle()
		{
			if (SelectionStart != SelectionEnd || words is not { PreeditText: null or "" })
				return;
			CaretIndex = SelectionEnd;
			words.MoveCaretToTextPosition(SelectionEnd);
		}

		protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
		{
			base.OnApplyTemplate(e);
			words = e.NameScope.Find<TextPresenter>("PART_TextPresenter");
		}

		protected override void OnKeyDown(KeyEventArgs e) => Safely(e, () =>
		{
			if (e.Key is Key.Home or Key.End && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
				SelectionStart = SelectionEnd;
			if (e.Key is Key.Home or Key.End or Key.Left or Key.Right or Key.Back or Key.Delete)
				Settle();
			base.OnKeyDown(e);
		});

		protected override void OnTextInput(TextInputEventArgs e) => Safely(e, () =>
		{
			Settle();
			base.OnTextInput(e);
		});
	}

	private Control Steps(string id)
	{
		var steps = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
		foreach (var up in new[] { true, false })
		{
			var step = new RepeatButton { Content = up ? "▴" : "▾", FontSize = 8, Padding = new Thickness(5, 0), MinHeight = 0, MinWidth = 0, Focusable = false, Background = Brushes.Transparent };
			step.Click += (_, _) => Nudge(id, up);
			steps.Children.Add(step);
		}
		return steps;
	}

	private sealed class Choice : ComboBox
	{
		protected override Type StyleKeyOverride => typeof(ComboBox);

		protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
		{
			if (PanelTree.WheelTurnsPicker(IsDropDownOpen))
				base.OnPointerWheelChanged(e);
		}
	}

	private sealed class HoldButton(Func<bool> down, Action up) : Button
	{
		private bool held;

		protected override Type StyleKeyOverride => typeof(Button);

		private void Down()
		{
			if (!held && IsEffectivelyEnabled)
				held = down();
		}

		private void Up()
		{
			if (!held)
				return;
			held = false;
			up();
		}

		protected override void OnPointerPressed(PointerPressedEventArgs e)
		{
			base.OnPointerPressed(e);
			if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
				return;
			e.Pointer.Capture(this);
			Down();
		}

		protected override void OnPointerReleased(PointerReleasedEventArgs e)
		{
			base.OnPointerReleased(e);
			if (e.InitialPressMouseButton == MouseButton.Left)
				Up();
		}

		protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
		{
			base.OnPointerCaptureLost(e);
			Up();
		}

		protected override void OnKeyDown(KeyEventArgs e)
		{
			base.OnKeyDown(e);
			if (e.Key is Key.Space or Key.Enter)
				Down();
		}

		protected override void OnKeyUp(KeyEventArgs e)
		{
			base.OnKeyUp(e);
			if (e.Key is Key.Space or Key.Enter)
				Up();
		}

		protected override void OnLostFocus(FocusChangedEventArgs e)
		{
			base.OnLostFocus(e);
			Up();
		}

		protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
		{
			base.OnDetachedFromVisualTree(e);
			Up();
		}

		protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
		{
			base.OnPropertyChanged(change);
			if (change.Property == IsEffectivelyEnabledProperty && !IsEffectivelyEnabled)
				Up();
		}
	}

	private sealed class NativeBox : Decorator
	{
		public readonly TextBlock Words = new() { TextWrapping = TextWrapping.Wrap };
		public bool Own;
	}

	private sealed class SecretBox : Grid
	{
		public readonly TextBox Box = new() { PasswordChar = '\u2022', IsUndoEnabled = false };
		public readonly Button Forget = new() { Content = "Clear", Padding = new Thickness(8, 5), VerticalAlignment = VerticalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center, Background = Fills[PanelRole.Plain] };

		public SecretBox()
		{
			ColumnDefinitions = new ColumnDefinitions("*,Auto");
			ColumnSpacing = 6;
			SetColumn(Forget, 1);
			Children.Add(Box);
			Children.Add(Forget);
		}
	}

	private sealed class PictureBox : Panel
	{
		private readonly Image shown = new() { Stretch = Stretch.Uniform };
		private readonly TextBlock alt = new() { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 10, Foreground = Inks[PanelInk.Dim], Margin = new Thickness(4) };
		private Bitmap? bitmap;
		private Size wanted;

		public PictureBox()
		{
			HorizontalAlignment = HorizontalAlignment.Left;
			VerticalAlignment = VerticalAlignment.Center;
			Children.Add(shown);
			Children.Add(alt);
		}

		public string? Take(byte[]? pixels)
		{
			var old = bitmap;
			bitmap = null;
			string? fault = null;
			if (pixels is not null)
			{
				try
				{
					using var file = new MemoryStream(pixels);
					bitmap = new Bitmap(file);
				}
				catch (Exception ex)
				{
					fault = ex.GetType().Name;
				}
			}
			shown.Source = bitmap;
			old?.Dispose();
			return fault;
		}

		public void Lay(PanelNode node)
		{
			var (wide, high) = bitmap is null ? (0, 0) : (bitmap.PixelSize.Width, bitmap.PixelSize.Height);
			var (width, height) = PanelLook.Picture(node, wide, high);
			wanted = new Size(width, height);
			alt.Text = node.Text;
			alt.IsVisible = bitmap is null && node.Text.Length > 0;
			shown.IsVisible = bitmap is not null;
			Background = bitmap is null && width > 0 && height > 0 ? Brush("#111A2C") : null;
			RenderOptions.SetBitmapInterpolationMode(shown, PanelLook.Sharp(width, wide) ? BitmapInterpolationMode.None : BitmapInterpolationMode.HighQuality);
			Avalonia.Automation.AutomationProperties.SetName(this, node.Text);
			InvalidateMeasure();
		}

		protected override Size MeasureOverride(Size available)
		{
			if (wanted.Width <= 0 || wanted.Height <= 0)
			{
				alt.Measure(available);
				return alt.IsVisible ? alt.DesiredSize : default;
			}
			var size = available.Width < wanted.Width ? new Size(available.Width, wanted.Height * available.Width / wanted.Width) : wanted;
			shown.Measure(size);
			alt.Measure(size);
			return size;
		}
	}

	private sealed class PanesBox : Grid
	{
		private ScrollViewer? around;
		private PanelNode node = new("", PanelNodeKind.Panes);
		private bool? stacked;

		public PanesBox() => (ColumnSpacing, RowSpacing) = (PanelLook.PaneGap, PanelLook.PaneGap);

		public void Lay(PanelNode next)
		{
			node = next;
			stacked = null;
			InvalidateMeasure();
		}

		protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
		{
			base.OnAttachedToVisualTree(e);
			around = this.GetVisualAncestors().OfType<ScrollViewer>().LastOrDefault();
			if (around is not null)
				around.PropertyChanged += OnAround;
			stacked = null;
			InvalidateMeasure();
		}

		protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
		{
			base.OnDetachedFromVisualTree(e);
			if (around is not null)
				around.PropertyChanged -= OnAround;
			around = null;
		}

		private void OnAround(object? sender, AvaloniaPropertyChangedEventArgs e)
		{
			if (e.Property == ScrollViewer.ViewportProperty)
				Bound();
		}

		private void Bound()
		{
			var most = stacked == false && around is { Viewport.Height: > 0 and var tall } ? Math.Max(PanelLook.ShortestPane, tall - 24) : double.PositiveInfinity;
			foreach (var pane in Children)
				pane.MaxHeight = most;
		}

		protected override Size MeasureOverride(Size constraint)
		{
			var stack = !double.IsInfinity(constraint.Width) && PanelLook.Stacked(node, constraint.Width);
			if (stack != stacked)
			{
				stacked = stack;
				ColumnDefinitions.Clear();
				RowDefinitions.Clear();
				for (var i = 0; i < Children.Count && i < node.Children.Count; i++)
				{
					if (stack)
						RowDefinitions.Add(new RowDefinition(GridLength.Auto));
					else
						ColumnDefinitions.Add(node.Children[i] is { Weight: > 0 } wide ? new ColumnDefinition(wide.Weight, GridUnitType.Star) { MinWidth = PanelLook.Least(wide) } : new ColumnDefinition(PanelLook.Least(node.Children[i]), GridUnitType.Pixel));
					SetColumn(Children[i], stack ? 0 : i);
					SetRow(Children[i], stack ? i : 0);
					((ScrollViewer) Children[i]).VerticalScrollBarVisibility = stack ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
				}
				Bound();
			}
			return base.MeasureOverride(constraint);
		}
	}

	private sealed record Found(IReadOnlyList<string> From, int Index, string Text);

	private sealed class FindBox : Grid
	{
		private readonly TextBox query = new() { PlaceholderText = "Search", Margin = new Thickness(0, 0, 0, 4) };
		private readonly TextBlock none = new() { Margin = new Thickness(7, 6), Foreground = Inks[PanelInk.Dim], TextWrapping = TextWrapping.Wrap };
		private readonly ListBox list = new() { Background = Brushes.Transparent, MaxHeight = 320, Focusable = true, ItemTemplate = new FuncDataTemplate<Found>((f, _) => new TextBlock { Text = f?.Text, TextWrapping = TextWrapping.Wrap }) };
		private readonly TextBlock words = new() { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
		private readonly Button head = new() { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(10, 6), Background = Brush("#1F2A40") };
		private readonly Popup popup;
		private readonly Action<int, IReadOnlyList<string>> chose;
		private IReadOnlyList<string> choices = [];
		private string? hint;
		private bool search;

		public FindBox(Action opened, Action closed, Action<int, IReadOnlyList<string>> chose)
		{
			this.chose = chose;
			var arrow = new TextBlock { Text = "▾", Foreground = Inks[PanelInk.Dim], VerticalAlignment = VerticalAlignment.Center };
			var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
			SetColumn(arrow, 1);
			line.Children.Add(words);
			line.Children.Add(arrow);
			head.Content = line;
			list.Styles.Add(new Style(s => s.OfType<ListBoxItem>()) { Setters = { new Setter(TemplatedControl.PaddingProperty, new Thickness(7, 4)), new Setter(MinHeightProperty, 0.0) } });
			var body = new DockPanel();
			DockPanel.SetDock(query, Dock.Top);
			DockPanel.SetDock(none, Dock.Top);
			body.Children.Add(query);
			body.Children.Add(none);
			body.Children.Add(list);
			popup = new Popup
			{
				PlacementTarget = head,
				Placement = PlacementMode.BottomEdgeAlignedLeft,
				IsLightDismissEnabled = true,
				Child = new Border { Background = Brush("#151E30"), BorderBrush = Brush("#2A3650"), BorderThickness = new Thickness(1), Padding = new Thickness(6), Child = body },
			};
			Children.Add(head);
			Children.Add(popup);
			head.Click += (_, _) => popup.IsOpen = !popup.IsOpen;
			popup.Opened += (_, _) =>
			{
				((Border) popup.Child).Width = Math.Max(220, Bounds.Width);
				query.Text = "";
				opened();
				Narrow();
				Dispatcher.UIThread.Post(() => (search ? query : (Control) list).Focus(), DispatcherPriority.Loaded);
			};
			popup.Closed += (_, _) => closed();
			query.PropertyChanged += (_, e) =>
			{
				if (e.Property == TextBox.TextProperty)
					Narrow();
			};
			body.AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
			list.AddHandler(TappedEvent, (_, e) =>
			{
				if (e.Source is Visual at && at.FindAncestorOfType<ListBoxItem>(true) is { DataContext: Found found })
					Take(found);
			}, RoutingStrategies.Bubble, true);
		}

		private void OnKey(object? sender, KeyEventArgs e)
		{
			var count = list.ItemCount;
			switch (e.Key)
			{
				case Key.Down or Key.Up when count > 0:
					list.SelectedIndex = Math.Clamp(list.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, count - 1);
					list.ScrollIntoView(list.SelectedIndex);
					e.Handled = true;
					break;
				case Key.Enter:
					if ((list.SelectedItem ?? (count > 0 ? list.Items[0] : null)) is Found found)
						Take(found);
					e.Handled = true;
					break;
				case Key.Escape:
					popup.IsOpen = false;
					head.Focus();
					e.Handled = true;
					break;
			}
		}

		private void Take(Found found)
		{
			popup.IsOpen = false;
			head.Focus();
			chose(found.Index, found.From);
		}

		private void Narrow()
		{
			var found = PanelTree.Matching(choices, search ? query.Text ?? "" : "").Select(i => new Found(choices, i, choices[i])).ToList();
			list.ItemsSource = found;
			list.SelectedIndex = found.Count > 0 && !string.IsNullOrWhiteSpace(query.Text) ? 0 : found.FindIndex(f => f.Text == words.Text);
			if (list.SelectedIndex > 0)
				list.ScrollIntoView(list.SelectedIndex);
			none.IsVisible = found.Count == 0;
			none.Text = choices.Count == 0 ? hint ?? "Nothing to choose from yet." : "Nothing matches.";
		}

		public void Show(PanelNode node)
		{
			choices = node.Choices;
			hint = node.Hint;
			search = node.Search;
			query.IsVisible = search;
			var chosen = PanelTree.Chosen(node);
			words.Text = chosen >= 0 ? choices[chosen] : PanelTree.Unlisted(node) ?? "";
			words.Foreground = chosen >= 0 || !string.IsNullOrEmpty(node.Value) ? Ink(node) : Inks[PanelInk.Dim];
			words.FontSize = query.FontSize = none.FontSize = Points(node.Size);
			list.SetValue(TextElement.FontSizeProperty, Points(node.Size));
			if (popup.IsOpen)
				Narrow();
		}
	}

	private sealed class RowsBox : Border
	{
		private const double Gap = 12;

		private readonly Grid head = new() { ColumnSpacing = Gap, Margin = new Thickness(7, 3, 7, 3) };
		private readonly TextBlock none = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(7, 4), Foreground = Inks[PanelInk.Dim] };
		private readonly ObservableCollection<PanelRow> rows = [];
		private readonly ScrollViewer across;
		private PanelNode node = new("", PanelNodeKind.List);
		private double[] widths = [];
		private bool pinned = true;
		private bool scrolling;
		private bool own;

		public readonly ListBox List;

		public RowsBox()
		{
			BorderBrush = Brush("#1F2A40");
			BorderThickness = new Thickness(1);
			CornerRadius = new CornerRadius(6);
			ClipToBounds = true;
			List = new ListBox { ItemsSource = rows, Background = Brushes.Transparent, SelectionMode = SelectionMode.Single, AutoScrollToSelectedItem = false, ItemTemplate = new FuncDataTemplate<PanelRow>((row, _) => row is null ? null : RowOf(row)) };
			List.Styles.Add(new Style(s => s.OfType<ListBoxItem>()) { Setters = { new Setter(TemplatedControl.PaddingProperty, new Thickness(7, 2)), new Setter(MinHeightProperty, 0.0) } });
			List.Styles.Add(new Style(s => s.OfType<ListBox>().Class("still").Descendant().OfType<ListBoxItem>()) { Setters = { new Setter(IsHitTestVisibleProperty, false), new Setter(FocusableProperty, false) } });
			var body = new DockPanel();
			DockPanel.SetDock(head, Dock.Top);
			DockPanel.SetDock(none, Dock.Top);
			body.Children.Add(head);
			body.Children.Add(none);
			body.Children.Add(List);
			across = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = body };
			Child = across;
			List.AddHandler(ScrollViewer.ScrollChangedEvent, (_, e) =>
			{
				if (scrolling || List.Scroll is not { } now)
					return;
				if (pinned && e.OffsetDelta.Y >= 0 && (e.ExtentDelta.Y != 0 || e.ViewportDelta != default) && !PanelRows.AtEnd(now.Offset.Y, now.Viewport.Height, now.Extent.Height))
					Settle(false);
				else
					pinned = PanelRows.AtEnd(now.Offset.Y, now.Viewport.Height, now.Extent.Height);
			});
			List.Loaded += (_, _) => Settle(true);
			AddHandler(RequestBringIntoViewEvent, (_, e) => e.Handled |= own);
		}

		private bool Table => node.Kind == PanelNodeKind.Table;

		private TextBlock Cell(PanelCell cell, int column, bool heading)
		{
			var block = Blank(cell, column, heading);
			if (node.Mono)
				block.FontFamily = Fixed;
			return block;
		}

		private TextBlock Blank(PanelCell cell, int column, bool heading) => new()
		{
			Text = cell.Text,
			FontSize = Points(node.Size),
			FontWeight = cell.Bold || heading ? FontWeight.Bold : FontWeight.Normal,
			Foreground = Inks.GetValueOrDefault(cell.Ink, Inks[PanelInk.Text]),
			TextWrapping = Table ? TextWrapping.NoWrap : TextWrapping.Wrap,
			TextTrimming = Table ? TextTrimming.CharacterEllipsis : TextTrimming.None,
			TextAlignment = Table && column < node.Columns.Count && node.Columns[column].AtEnd ? TextAlignment.Right : TextAlignment.Left,
			VerticalAlignment = VerticalAlignment.Center,
		};

		private Grid RowOf(PanelRow row)
		{
			var grid = new Grid { ColumnSpacing = Gap };
			row.View = grid;
			Write(row);
			return grid;
		}

		private void Write(PanelRow row)
		{
			if (row.View is not Grid grid)
				return;
			grid.Children.Clear();
			for (var i = 0; i < row.Line.Cells.Count; i++)
			{
				var cell = Cell(row.Line.Cells[i], i, false);
				Grid.SetColumn(cell, i);
				grid.Children.Add(cell);
			}
			Lay(grid, row.Line.Cells.Count);
		}

		private void Lay(Grid grid, int cells)
		{
			grid.ColumnDefinitions.Clear();
			for (var i = 0; i < (Table ? Math.Max(cells, node.Columns.Count) : cells); i++)
				grid.ColumnDefinitions.Add(new ColumnDefinition(
					!Table ? i == 0 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto
					: i < node.Columns.Count && node.Columns[i].Weight is > 0 and var weight ? new GridLength(weight, GridUnitType.Star)
					: i < widths.Length ? new GridLength(widths[i]) : GridLength.Auto));
		}

		private void Measure(bool afresh)
		{
			if (!Table)
				return;
			var count = Math.Max(node.Columns.Count, node.Rows.Count == 0 ? 0 : node.Rows.Max(r => r.Cells.Count));
			var next = new double[count];
			for (var i = 0; i < count; i++)
			{
				next[i] = !afresh && i < widths.Length ? widths[i] : 0;
				foreach (var text in PanelRows.Longest(node, i, 3).Append(i < node.Columns.Count ? node.Columns[i].Text : ""))
				{
					var probe = Cell(new PanelCell(text) { Bold = true }, i, true);
					probe.Measure(Size.Infinity);
					next[i] = Math.Max(next[i], Math.Ceiling(probe.DesiredSize.Width) + 1);
				}
			}
			if (next.SequenceEqual(widths) && !afresh)
				return;
			widths = next;
			Lay(head, node.Columns.Count);
			foreach (var item in List.GetRealizedContainers().OfType<ListBoxItem>())
				if (item.Presenter?.Child is Grid grid)
					Lay(grid, grid.Children.Count);
		}

		public void Show(PanelNode next, PanelNode? was)
		{
			node = next;
			var sized = was is null || was.Size != next.Size || was.Mono != next.Mono || !was.Columns.SequenceEqual(next.Columns);
			if (sized)
			{
				head.Children.Clear();
				for (var i = 0; i < next.Columns.Count; i++)
				{
					var cell = Cell(new PanelCell(next.Columns[i].Text) { Ink = PanelInk.Dim }, i, true);
					Grid.SetColumn(cell, i);
					head.Children.Add(cell);
				}
				head.IsVisible = Table && next.Columns.Any(c => c.Text.Length > 0);
				across.HorizontalScrollBarVisibility = Table && !next.Columns.Any(c => c.Weight > 0) ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
				none.FontSize = Points(next.Size);
				if (was is not null)
					rows.Clear();
			}
			Measure(sized);
			none.Text = next.Hint;
			none.IsVisible = next.Rows.Count == 0 && !string.IsNullOrEmpty(next.Hint);
			List.Classes.Set("still", !next.Selectable);
			List.MaxHeight = PanelRows.Limit(next) is > 0 and var lines ? lines * (Math.Ceiling(Points(next.Size) * 1.22) + 4) + 2 : double.PositiveInfinity;
			var chosen = PanelRows.Chosen(next);
			var moved = was is null || PanelRows.Chosen(was) != chosen;
			PanelRows.Sync(rows, next.Rows, Write);
			List.SelectedIndex = next.Selectable ? chosen : -1;
			Settle(moved);
		}

		private void Settle(bool moved)
		{
			var to = node.Follow && pinned ? rows.Count - 1 : moved ? PanelRows.Chosen(node) : -1;
			if (to < 0 || scrolling)
				return;
			scrolling = true;
			Dispatcher.UIThread.Post(() =>
			{
				scrolling = false;
				if (to >= rows.Count)
					return;
				own = true;
				List.ScrollIntoView(node.Follow && pinned ? rows.Count - 1 : to);
				own = false;
			}, DispatcherPriority.Loaded);
		}
	}

	protected override Control Make(PanelNode node)
	{
		var id = node.Id;
		switch (node.Kind)
		{
			case PanelNodeKind.Group when PanelLook.Framed(node):
				return new Border { BorderBrush = FrameEdge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(14), Child = new StackPanel { Spacing = 3 } };
			case PanelNodeKind.Group:
				return new StackPanel { Spacing = 3 };
			case PanelNodeKind.Card:
				return new Border { Background = Brush("#111A2C"), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 8), Child = new StackPanel { Spacing = 4 } };
			case PanelNodeKind.Row:
				return new Grid { ColumnSpacing = 6 };
			case PanelNodeKind.Panes:
				return new PanesBox();
			case PanelNodeKind.Wrap:
				return new WrapPanel { Orientation = Orientation.Horizontal };
			case PanelNodeKind.Switch:
			{
				var row = new SwitchRow();
				row.Toggle.IsCheckedChanged += (_, _) => Said(new PanelAct(id, PanelActKind.Toggle) { On = row.Toggle.IsChecked == true });
				return row;
			}
			case PanelNodeKind.Check:
			{
				var box = new CheckBox { Content = new TextBlock { TextWrapping = TextWrapping.Wrap } };
				box.IsCheckedChanged += (_, _) => Said(new PanelAct(id, PanelActKind.Toggle) { On = box.IsChecked == true });
				return box;
			}
			case PanelNodeKind.Button:
			{
				var button = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, ContentTemplate = CentredWords };
				button.Click += (_, _) => Said(new PanelAct(id, PanelActKind.Press));
				return button;
			}
			case PanelNodeKind.Picker:
			{
				if (PanelTree.Finds(node))
					return new FindBox(() => Opened(id), () => Closed(id), (index, from) => Chose(id, index, from));
				var picker = new Choice { HorizontalAlignment = HorizontalAlignment.Stretch };
				picker.DropDownOpened += (_, _) => Opened(id);
				picker.DropDownClosed += (_, _) => Closed(id);
				picker.SelectionChanged += (_, _) =>
				{
					if (picker.SelectedIndex >= 0)
						Chose(id, picker.SelectedIndex);
				};
				return picker;
			}
			case PanelNodeKind.Entry:
			{
				var field = new Field(work => Safely(id, work)) { Node = node, NewLine = "\n" };
				if (node.Lines > 1)
				{
					field.AcceptsReturn = true;
					field.TextWrapping = TextWrapping.Wrap;
				}
				else if (node.Step is not null)
				{
					field.InnerRightContent = Steps(id);
				}
				field.PropertyChanged += (_, e) =>
				{
					if (e.Property == TextBox.TextProperty)
						Safely(id, () => Typed(id, field.Text ?? "", true));
				};
				field.LostFocus += (_, _) => Safely(id, () => Left(id));
				field.AddHandler(InputElement.KeyDownEvent, (_, e) => field.Safely(e, () =>
				{
					switch (e.Key)
					{
						case Key.Enter when !field.AcceptsReturn || e.KeyModifiers.HasFlag(KeyModifiers.Control):
							Commit(id);
							e.Handled = field.AcceptsReturn;
							break;
						case Key.Enter:
							e.Handled = !field.Takes(field.NewLine);
							break;
						case Key.Escape:
							e.Handled = Cancel(id);
							break;
						case Key.Up or Key.Down when field.Node.Input == PanelInput.Number:
							Nudge(id, e.Key == Key.Up);
							e.Handled = true;
							break;
					}
				}), RoutingStrategies.Tunnel);
				field.PastingFromClipboard += async (_, e) =>
				{
					if (field.Node.Input == PanelInput.Text || field.Node is { Input: PanelInput.Url, Lines: > 1, MaxLength: <= 0 } || TopLevel.GetTopLevel(field)?.Clipboard is not { } clipboard)
						return;
					e.Handled = true;
					string? added;
					try
					{
						added = await clipboard.TryGetTextAsync();
					}
					catch (Exception)
					{
						return;
					}
					if (string.IsNullOrEmpty(added))
						return;
					field.Safely(e, () =>
					{
						var (text, caret) = PanelInputs.Pasted(field.Node, field.Text ?? "", field.SelectionStart, field.SelectionEnd, added);
						field.Show(text, caret);
					});
				};
				field.AddHandler(InputElement.TextInputEvent, (_, e) => field.Safely(e, () => e.Handled = e.Text is { } typed && !field.Takes(typed)), RoutingStrategies.Tunnel);
				return field;
			}
			case PanelNodeKind.List or PanelNodeKind.Table:
			{
				var rows = new RowsBox();
				rows.List.SelectionChanged += (_, _) =>
				{
					if (rows.List is { SelectedIndex: >= 0 and var at, SelectedItem: PanelRow row })
						Said(new PanelAct(id, PanelActKind.Choose) { Index = at, Text = row.Line.Id });
				};
				return rows;
			}
			case PanelNodeKind.Progress:
				return new ProgressBar { Minimum = 0, Maximum = 1, Height = 6 };
			case PanelNodeKind.Picture:
				return new PictureBox();
			case PanelNodeKind.Native:
				return new NativeBox();
			case PanelNodeKind.Hold:
				return new HoldButton(() => Pressed(id), () => Released(id)) { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, ContentTemplate = CentredWords };
			case PanelNodeKind.Secret:
			{
				var secret = new SecretBox();
				secret.Box.LostFocus += (_, _) => Keep(id);
				secret.Box.AddHandler(InputElement.KeyDownEvent, (_, e) =>
				{
					if (e.Key == Key.Enter)
					{
						Keep(id);
						e.Handled = true;
					}
					else if (e.Key == Key.Escape && !string.IsNullOrEmpty(secret.Box.Text))
					{
						secret.Box.Text = "";
						e.Handled = true;
					}
				}, RoutingStrategies.Tunnel);
				secret.Forget.Click += (_, _) => Clear(id);
				return secret;
			}
			case PanelNodeKind.Fold:
			{
				var fold = new FoldBox();
				fold.Head.Click += (_, _) => Said(new PanelAct(id, PanelActKind.Toggle) { On = !fold.Inside.IsVisible });
				return fold;
			}
			default:
				return node.Selectable ? new SelectableTextBlock { TextWrapping = TextWrapping.Wrap } : new TextBlock { TextWrapping = TextWrapping.Wrap };
		}
	}

	private static void Write(TextBlock text, PanelNode node)
	{
		text.Text = node.Text;
		text.FontSize = PanelLook.Points(node, false);
		text.Classes.Set(DesktopPanelView.MarkClass, PanelLook.Marked(node));
		text.Foreground = Ink(node);
		text.FontWeight = node.Bold || node.Kind == PanelNodeKind.Heading ? FontWeight.Bold : FontWeight.Normal;
		if (node.Mono)
			text.FontFamily = Fixed;
		else
			text.ClearValue(TextBlock.FontFamilyProperty);
	}

	private static readonly Dictionary<PanelTone, (IBrush Fill, IBrush Edge)> Tones = Enum.GetValues<PanelTone>().Where(t => PanelLook.Tone(t) is not null).ToDictionary(t => t, t => (Brush(PanelLook.Tone(t)!.Value.Fill), Brush(PanelLook.Tone(t)!.Value.Edge)));

	private static readonly IBrush CardFill = Brush("#111A2C");

	private static readonly IBrush FrameEdge = Brush("#2A3650");

	private static readonly IBrush ChosenFill = Brush("#1F2A40");

	private static void Paint(Button button, PanelNode node, string text)
	{
		var points = Points(node.Size);
		if (PanelLook.Under(node) is { } under)
		{
			if (button.Content is not StackPanel { Children: [TextBlock title, TextBlock second] })
			{
				title = new TextBlock { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
				second = new TextBlock { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, FontWeight = FontWeight.Normal, Opacity = 0.72 };
				button.ContentTemplate = null;
				button.Content = new StackPanel { Children = { title, second } };
			}
			title.Text = text;
			second.Text = under;
			second.FontSize = Math.Max(8, points - 2);
		}
		else
		{
			if (button.Content is StackPanel)
				button.ContentTemplate = CentredWords;
			button.Content = text;
		}
		Face(button, node.Mono);
		button.FontSize = points;
		button.Background = Fills.GetValueOrDefault(node.Role, Fills[PanelRole.Plain]);
		button.Foreground = node.Role == PanelRole.Plain ? Ink(node) : Brushes.White;
		var (across, down) = node.Size == PanelTextSize.Tiny ? (7, 3) : (8, 5);
		if (node.Chosen)
		{
			button.BorderBrush = Inks[PanelInk.Accent];
			button.BorderThickness = new Thickness(2);
			foreach (var key in PanelLook.MarkKeys)
				button.Resources[key] = Inks[PanelInk.Accent];
			button.Padding = new Thickness(across - 1, down - 1);
		}
		else
		{
			button.ClearValue(TemplatedControl.BorderBrushProperty);
			button.ClearValue(TemplatedControl.BorderThicknessProperty);
			foreach (var key in PanelLook.MarkKeys)
				button.Resources.Remove(key);
			button.Padding = new Thickness(across, down);
		}
	}

	protected override void Set(Control view, PanelNode node, PanelNode? was)
	{
		view.IsEnabled = node.Enabled;
		if (node.MinWidth > 0 && view.Parent is not ScrollViewer { Parent: PanesBox })
			view.MinWidth = node.MinWidth;
		else if (was is { MinWidth: > 0 })
			view.ClearValue(Layoutable.MinWidthProperty);
		ToolTip.SetTip(view, node.Tip);
		ToolTip.SetShowOnDisabled(view, node.Tip is not null);
		switch (view)
		{
			case SwitchRow row:
				Write(row.Label, node);
				row.Toggle.Foreground = Ink(node);
				row.Toggle.IsChecked = node.On;
				break;
			case CheckBox box:
				var words = (TextBlock) box.Content!;
				Write(words, node);
				if (PanelLook.Greyed(node))
					words.ClearValue(TextBlock.ForegroundProperty);
				box.IsChecked = node.On;
				break;
			case Button button:
				Paint(button, node, node.Text);
				break;
			case FoldBox fold:
				Paint(fold.Head, node, (node.On ? "▾ " : "▸ ") + node.Text);
				fold.Inside.IsVisible = node.On;
				break;
			case FindBox:
				SetPicker(view, node, was);
				break;
			case ComboBox picker:
				picker.FontSize = Points(node.Size);
				SetPicker(view, node, was);
				break;
			case Field field:
				field.FontSize = Points(node.Size);
				field.PlaceholderText = node.Hint;
				Face(field, node.Mono);
				field.Node = node;
				field.MaxLength = PanelInputs.BoxLimit(node);
				if (node.Lines > 1)
				{
					field.MinLines = node.Lines;
					field.MaxLines = node.Lines;
				}
				SetEntry(field, node, was, field.IsFocused);
				break;
			case RowsBox rows:
				rows.Show(node, was);
				break;
			case PictureBox:
				SetPicture(view, node, was);
				break;
			case NativeBox place:
				if (was is null)
				{
					var made = Native(view, node);
					place.Own = made is Control { Parent: null } own && own.GetVisualParent() is null;
					place.Child = place.Own ? (Control) made! : place.Words;
					if (made is not null && !place.Own)
						Log?.Invoke($"this app's own control {node.Value} is not a control that can be put in the panel, or it is already in use");
				}
				if (!place.Own)
					Write(place.Words, node);
				place.Width = node.Width > 0 ? node.Width : double.NaN;
				place.Height = node.Height > 0 ? node.Height : double.NaN;
				break;
			case SecretBox:
				SetSecret(view, node, was);
				break;
			case ProgressBar bar:
				bar.IsIndeterminate = node.Part is null;
				bar.Value = Math.Clamp(node.Part ?? 0, 0, 1);
				break;
			case TextBlock text:
				Write(text, node);
				text.VerticalAlignment = VerticalAlignment.Center;
				break;
			case Border card when node.Kind == PanelNodeKind.Card:
				if (Tones.TryGetValue(node.Tone, out var tone))
					(card.Background, card.BorderBrush, card.BorderThickness, card.Padding) = (tone.Fill, tone.Edge, new Thickness(1), new Thickness(9, 7));
				else
					(card.Background, card.BorderBrush, card.BorderThickness, card.Padding) = (CardFill, null, default, new Thickness(10, 8));
				break;
			case Grid row when node.Kind == PanelNodeKind.Row:
				row.Background = node.Chosen ? ChosenFill : null;
				break;
		}
	}

	protected override void Unplaced(Control view)
	{
		if (view is NativeBox { Own: true } place)
			place.Child = null;
	}

	protected override void Secret(Control view, PanelNode node, bool held)
	{
		if (view is not SecretBox secret)
			return;
		secret.Box.FontSize = secret.Forget.FontSize = Points(node.Size);
		secret.Box.IsEnabled = KeepsSecrets;
		secret.Box.PlaceholderText = !KeepsSecrets ? "This app cannot keep it." : held ? "Set. Type here to replace it." : node.Hint ?? "Not set";
		secret.Forget.IsVisible = held;
		Avalonia.Automation.AutomationProperties.SetName(secret.Box, node.Text);
	}

	protected override string? Take(Control view)
	{
		if (view is not SecretBox secret)
			return null;
		var text = secret.Box.Text;
		secret.Box.Text = "";
		return text;
	}

	protected override void Pictured(Control view, PanelNode node, byte[]? pixels, bool fresh)
	{
		if (view is not PictureBox box)
			return;
		if (fresh && (box.Take(pixels) ?? (pixels is null || PanelPictures.Size(pixels) is not null ? null : "the size cannot be read")) is { } fault)
			Log?.Invoke($"the picture {node.Value} cannot be shown ({fault})");
		box.Lay(node);
	}

	protected override void Fill(Control view, PanelNode node)
	{
		if (view is FindBox find)
		{
			find.Show(node);
			return;
		}
		var picker = (ComboBox) view;
		picker.PlaceholderText = PanelTree.Unlisted(node);
		if (picker.ItemsSource is not List<string> had || !had.SequenceEqual(node.Choices, StringComparer.Ordinal))
			picker.ItemsSource = node.Choices.ToList();
		picker.SelectedIndex = PanelTree.Chosen(node);
	}

	protected override void Put(Control view, string text)
	{
		var field = (Field) view;
		field.Text = text;
		if (field.IsFocused)
			field.CaretIndex = field.SelectionStart = field.SelectionEnd = text.Length;
	}

	protected override void Put(Control view, string text, int caret)
	{
		var field = (Field) view;
		field.Text = text;
		field.CaretIndex = field.SelectionStart = field.SelectionEnd = caret;
	}

	protected override void After(int milliseconds, Action work) => DispatcherTimer.RunOnce(work, TimeSpan.FromMilliseconds(milliseconds));

	private Panel Inside(Control? parent) => parent switch
	{
		null => root,
		Border card => (Panel) card.Child!,
		FoldBox fold => fold.Inside,
		Panel panel => panel,
		_ => throw new InvalidOperationException($"a {parent.GetType().Name} has no children"),
	};

	protected override void Insert(Control? parent, int index, Control child)
	{
		var into = Inside(parent);
		if (into is WrapPanel)
			child.Margin = new Thickness(0, 0, 6, 4);
		if (into is PanesBox)
		{
			child.ClearValue(Layoutable.MinWidthProperty);
			child = new ScrollViewer { Content = child, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
		}
		into.Children.Insert(index, child);
	}

	protected override void Remove(Control? parent, Control child)
	{
		var from = Inside(parent);
		if (from is PanesBox && child.Parent is ScrollViewer pane)
		{
			pane.Content = null;
			child = pane;
		}
		from.Children.Remove(child);
	}

	protected override void Arrange(Control parent, PanelNode node)
	{
		if (parent is PanesBox panes)
			panes.Lay(node);
		if (parent is not Grid grid || node.Kind != PanelNodeKind.Row)
			return;
		grid.ColumnDefinitions.Clear();
		for (var i = 0; i < node.Children.Count; i++)
		{
			var weight = node.Children[i].Weight;
			grid.ColumnDefinitions.Add(new ColumnDefinition(weight > 0 ? new GridLength(weight, GridUnitType.Star) : GridLength.Auto));
			Grid.SetColumn(grid.Children[i], i);
		}
	}
}

public sealed class DesktopPanelAsk(Func<TopLevel?> top, Action<string> status) : IPanelAsk
{
	private sealed class Picked(IStorageFile file, long? length) : IPanelFile
	{
		public string Name => file.Name;

		public long? Length => length;

		public async Task<Stream> OpenAsync(CancellationToken token)
		{
			token.ThrowIfCancellationRequested();
			return await file.OpenReadAsync();
		}
	}

	public async Task<IReadOnlyList<IPanelFile>> PickFiles(string title, IReadOnlyList<string> patterns, bool many)
	{
		if (top() is not { } window)
			return [];
		var options = new FilePickerOpenOptions { Title = title, AllowMultiple = many };
		if (patterns.Count > 0)
			options.FileTypeFilter = [new FilePickerFileType(string.Join(", ", patterns)) { Patterns = [.. patterns] }, new FilePickerFileType("All files") { Patterns = ["*"] }];
		var list = new List<IPanelFile>();
		foreach (var file in await window.StorageProvider.OpenFilePickerAsync(options))
			list.Add(file.TryGetLocalPath() is { Length: > 0 } path ? new PanelDiskFile(path, Status) : new Picked(file, (long?) (await file.GetBasicPropertiesAsync()).Size));
		return list;
	}

	public async Task<string?> PickFolder(string title)
	{
		if (top() is not { } window)
			return null;
		var folders = await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
		return folders.Count == 0 ? null : folders[0].TryGetLocalPath();
	}

	public void Status(string line)
	{
		if (Dispatcher.UIThread.CheckAccess())
			status(line);
		else
			Dispatcher.UIThread.Post(() => status(line));
	}

	private sealed record Answer(int Choice, string Text);

	public async Task<bool> Confirm(string title, string text, string yes, string no) => (await Show(title, text, [yes, no], null)).Choice == 0;

	public async Task<string?> Prompt(string title, string text, string initial) => await Show(title, text, ["OK", "Cancel"], initial) is { Choice: 0 } answer ? answer.Text : null;

	public async Task<int> Choose(string title, string text, IReadOnlyList<string> options) => (await Show(title, text, options, null)).Choice;

	public Task Tell(string title, string text) => Show(title, text, ["OK"], null);

	public async Task<bool> Copy(string text)
	{
		if (top()?.Clipboard is not { } clipboard)
			return false;
		await clipboard.SetTextAsync(text);
		return true;
	}

	public async Task<string?> SaveFile(string title, string name, Func<Stream, CancellationToken, Task> write)
	{
		if (top() is not { } window)
			return null;
		var suggested = PanelAsks.FileName(name);
		var ending = Path.GetExtension(suggested);
		var options = new FilePickerSaveOptions { Title = title, SuggestedFileName = suggested, ShowOverwritePrompt = true };
		if (ending.Length > 1)
		{
			options.DefaultExtension = ending[1..];
			options.FileTypeChoices = [new FilePickerFileType("*" + ending) { Patterns = ["*" + ending] }, new FilePickerFileType("All files") { Patterns = ["*"] }];
		}
		if (await window.StorageProvider.SaveFilePickerAsync(options) is not { } file)
			return null;
		if (file.TryGetLocalPath() is { Length: > 0 } path)
			return await PanelFiles.Replace(path, write, CancellationToken.None, Status) ? path : null;
		await using (var stream = await file.OpenWriteAsync())
			await write(stream, CancellationToken.None);
		return file.Name;
	}

	public async Task<bool> OpenLink(string address) => PanelAsks.Link(address) is { } link && top() is { } window && await window.Launcher.LaunchUriAsync(link);

	public async Task<bool> OpenFolder(string path) => PanelAsks.Folder(path) is { } folder && top() is { } window && await window.Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(folder));

	private async Task<Answer> Show(string title, string text, IReadOnlyList<string> options, string? initial)
	{
		if (top() is not Window owner)
			return new Answer(HostPanels.Closed, "");
		var window = new Window { Title = title, Width = 480, SizeToContent = SizeToContent.Height, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = new SolidColorBrush(Color.Parse("#0B1220")) };
		var body = new StackPanel { Spacing = 8, Margin = new Thickness(16) };
		body.Children.Add(new ScrollViewer { MaxHeight = 420, Content = new TextBlock { Text = text, FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.Parse("#EAF0FA")) } });
		var box = initial is null ? null : new TextBox { Text = initial, FontSize = 13 };
		if (box is not null)
			body.Children.Add(box);
		var buttons = new WrapPanel { Orientation = Orientation.Horizontal };
		for (var i = 0; i < options.Count; i++)
		{
			var choice = i;
			var button = new Button { Content = options[i], Margin = new Thickness(0, 0, 8, 6) };
			button.Click += (_, _) => window.Close(new Answer(choice, box?.Text ?? ""));
			buttons.Children.Add(button);
		}
		body.Children.Add(buttons);
		window.Content = body;
		window.KeyDown += (_, e) =>
		{
			if (e.Key != Key.Escape)
				return;
			e.Handled = true;
			window.Close(null);
		};
		return await window.ShowDialog<Answer?>(owner) ?? new Answer(HostPanels.Closed, "");
	}
}
