using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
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
		Start();
	}

	public DesktopPanelView(IPanelProvider only, PanelHead head)
	{
		drawer = new DesktopPanelDrawer(this);
		Surface = PanelSurface.Of(only, head, drawer.Draw);
		Start();
	}

	public PanelSurface Surface { get; }

	public Control? ViewOf(string id) => drawer.ViewOf(id);

	private void Start()
	{
		Spacing = 4;
		drawer.Act = act => _ = Surface.ActAsync(act, drawer.Action);
		AddHandler(PointerPressedEvent, (_, _) => drawer.NextAction(), RoutingStrategies.Tunnel, true);
		AddHandler(KeyDownEvent, (_, _) => drawer.NextAction(), RoutingStrategies.Tunnel, true);
		Surface.DrawNow();
	}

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

	public void Dispose() => Surface.Dispose();

	public static PanelHead HeadFor(Func<TopLevel?> top, Action<string> status, Func<Type, object?>? port = null, Func<string, bool>? has = null, Action<string>? log = null) =>
		new("desktop", new DesktopPanelAsk(top, status), work => Dispatcher.UIThread.Post(work)) { Port = port ?? (_ => null), Has = has ?? (_ => false), Log = log };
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

	private static double Points(PanelTextSize size) => size switch
	{
		PanelTextSize.Tiny => 9,
		PanelTextSize.Small => 10,
		PanelTextSize.Title => 13,
		_ => 11,
	};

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
		public readonly Button Head = new() { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left };
		public readonly StackPanel Inside = new() { Spacing = 3 };

		public FoldBox()
		{
			Spacing = 3;
			Children.Add(Head);
			Children.Add(Inside);
		}
	}

	private sealed class Field : TextBox
	{
		protected override Type StyleKeyOverride => typeof(TextBox);

		public PanelNode Node = null!;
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

	protected override Control Make(PanelNode node)
	{
		var id = node.Id;
		switch (node.Kind)
		{
			case PanelNodeKind.Group:
				return new StackPanel { Spacing = 3 };
			case PanelNodeKind.Card:
				return new Border { Background = Brush("#111A2C"), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 8), Child = new StackPanel { Spacing = 4 } };
			case PanelNodeKind.Row:
				return new Grid { ColumnSpacing = 6 };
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
				var button = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
				button.Click += (_, _) => Said(new PanelAct(id, PanelActKind.Press));
				return button;
			}
			case PanelNodeKind.Picker:
			{
				var picker = new Choice { HorizontalAlignment = HorizontalAlignment.Stretch };
				picker.SelectionChanged += (_, _) =>
				{
					if (picker.SelectedIndex >= 0)
						Said(new PanelAct(id, PanelActKind.Choose) { Index = picker.SelectedIndex, Text = picker.SelectedItem as string });
				};
				return picker;
			}
			case PanelNodeKind.Entry:
			{
				var field = new Field { Node = node, NewLine = "\n" };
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
						Typed(id, field.Text ?? "");
				};
				field.LostFocus += (_, _) => Left(id);
				field.AddHandler(InputElement.KeyDownEvent, (_, e) =>
				{
					switch (e.Key)
					{
						case Key.Enter when !field.AcceptsReturn || e.KeyModifiers.HasFlag(KeyModifiers.Control):
							Commit(id);
							e.Handled = field.AcceptsReturn;
							break;
						case Key.Escape:
							e.Handled = Cancel(id);
							break;
						case Key.Up or Key.Down when field.Node.Input == PanelInput.Number:
							Nudge(id, e.Key == Key.Up);
							e.Handled = true;
							break;
					}
				}, RoutingStrategies.Tunnel);
				field.AddHandler(InputElement.TextInputEvent, (_, e) => e.Handled = e.Text is { } typed && !PanelInputs.Allows(field.Node, typed), RoutingStrategies.Tunnel);
				return field;
			}
			case PanelNodeKind.Progress:
				return new ProgressBar { Minimum = 0, Maximum = 1, Height = 6 };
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
		text.FontSize = Points(node.Size);
		text.Foreground = Ink(node);
		text.FontWeight = node.Bold || node.Kind == PanelNodeKind.Heading ? FontWeight.Bold : FontWeight.Normal;
	}

	private static void Paint(Button button, PanelNode node, string text)
	{
		button.Content = text;
		button.FontSize = Points(node.Size);
		button.Background = Fills.GetValueOrDefault(node.Role, Fills[PanelRole.Plain]);
		button.Foreground = node.Role == PanelRole.Plain ? Ink(node) : Brushes.White;
		button.Padding = node.Size == PanelTextSize.Tiny ? new Thickness(7, 3) : new Thickness(8, 5);
	}

	protected override void Set(Control view, PanelNode node, PanelNode? was)
	{
		view.IsEnabled = node.Enabled;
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
				Write((TextBlock) box.Content!, node);
				box.IsChecked = node.On;
				break;
			case Button button:
				Paint(button, node, node.Text);
				break;
			case FoldBox fold:
				Paint(fold.Head, node, (node.On ? "▾ " : "▸ ") + node.Text);
				fold.Inside.IsVisible = node.On;
				break;
			case ComboBox picker:
				picker.FontSize = Points(node.Size);
				if (was is null || !was.Choices.SequenceEqual(node.Choices, StringComparer.Ordinal))
					picker.ItemsSource = node.Choices.ToList();
				picker.SelectedIndex = node.Index;
				break;
			case Field field:
				field.FontSize = Points(node.Size);
				field.PlaceholderText = node.Hint;
				field.Node = node;
				field.MaxLength = Math.Max(0, node.MaxLength);
				if (node.Lines > 1)
				{
					field.MinLines = node.Lines;
					field.MaxLines = node.Lines;
				}
				SetEntry(field, node, was, field.IsFocused);
				break;
			case ProgressBar bar:
				bar.IsIndeterminate = node.Part is null;
				bar.Value = Math.Clamp(node.Part ?? 0, 0, 1);
				break;
			case TextBlock text:
				Write(text, node);
				text.VerticalAlignment = VerticalAlignment.Center;
				break;
		}
	}

	protected override void Put(Control view, string text)
	{
		var field = (Field) view;
		field.Text = text;
		if (field.IsFocused)
			field.CaretIndex = text.Length;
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
		into.Children.Insert(index, child);
	}

	protected override void Remove(Control? parent, Control child) => Inside(parent).Children.Remove(child);

	protected override void Arrange(Control parent, PanelNode node)
	{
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
			list.Add(new Picked(file, (long?) (await file.GetBasicPropertiesAsync()).Size));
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

	public async Task<bool> Confirm(string title, string text, string yes, string no) => await Show(title, text, yes, no, null) is not null;

	public Task<string?> Prompt(string title, string text, string initial) => Show(title, text, "OK", "Cancel", initial);

	private async Task<string?> Show(string title, string text, string yes, string no, string? initial)
	{
		if (top() is not Window owner)
			return null;
		var window = new Window { Title = title, Width = 480, SizeToContent = SizeToContent.Height, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = new SolidColorBrush(Color.Parse("#0B1220")) };
		var body = new StackPanel { Spacing = 8, Margin = new Thickness(16) };
		body.Children.Add(new TextBlock { Text = text, FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.Parse("#EAF0FA")) });
		var box = initial is null ? null : new TextBox { Text = initial, FontSize = 13 };
		if (box is not null)
			body.Children.Add(box);
		var ok = new Button { Content = yes };
		ok.Click += (_, _) => window.Close(box?.Text ?? "");
		var cancel = new Button { Content = no };
		cancel.Click += (_, _) => window.Close(null);
		body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { ok, cancel } });
		window.Content = body;
		return await window.ShowDialog<string?>(owner);
	}
}
