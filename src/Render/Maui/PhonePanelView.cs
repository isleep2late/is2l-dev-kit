using System;
using System.Collections.Generic;
using System.Linq;
using Is2l.Host;
using Isleep2late.Files.Services.Plugins;
using Isleep2late.Files.Views;

namespace Isleep2late.Render;

public sealed class PhonePanelView : VerticalStackLayout, IDisposable
{
	private readonly PhonePanelDrawer drawer;

	public PhonePanelView(HostSlot<IPanelProvider> slot, string surface, PanelHead head)
	{
		drawer = new PhonePanelDrawer(this);
		Surface = new PanelSurface(slot, surface, head, drawer.Draw);
		Start();
	}

	public PhonePanelView(IPanelProvider only, PanelHead head)
	{
		drawer = new PhonePanelDrawer(this);
		Surface = PanelSurface.Of(only, head, drawer.Draw);
		Start();
	}

	public PanelSurface Surface { get; }

	public View? ViewOf(string id) => drawer.ViewOf(id);

	private void Start()
	{
		Spacing = 6;
		drawer.Act = act => _ = Surface.ActAsync(act, drawer.Action);
		Loaded += (_, _) => Surface.Visible = true;
		Unloaded += (_, _) => Surface.Visible = false;
		Surface.DrawNow();
	}

	public void Dispose() => Surface.Dispose();

	public static void Post(Action work) => MainThread.BeginInvokeOnMainThread(work);
}

public sealed class PhonePanelDrawer(Layout root) : PanelDrawer<View>
{
	private static readonly Color Warn = Color.FromArgb("#E4B02E");

	private static Color Ink(PanelNode node) => node.Ink switch
	{
		PanelInk.Dim or PanelInk.Head => Ui.Muted,
		PanelInk.Accent => Ui.Accent,
		PanelInk.Good => Ui.Positive,
		PanelInk.Warn => Warn,
		_ => Ui.Text,
	};

	private static double Points(PanelTextSize size) => size switch
	{
		PanelTextSize.Tiny => 11,
		PanelTextSize.Small => 12,
		PanelTextSize.Title => 18,
		_ => 14,
	};

	private static Color? Fill(PanelRole role) => role switch
	{
		PanelRole.Primary or PanelRole.Danger => Ui.Accent,
		PanelRole.Positive => Ui.Positive,
		_ => null,
	};

	private sealed class SwitchLine : Grid
	{
		public readonly Label Words = new() { VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.WordWrap };
		public readonly Microsoft.Maui.Controls.Switch Toggle = new() { VerticalOptions = LayoutOptions.Center };

		public SwitchLine()
		{
			ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)];
			Margin = new Thickness(0, 3);
			this.Add(Words, 0);
			this.Add(Toggle, 1);
		}
	}

	private sealed class CheckLine : Grid
	{
		public readonly CheckBox Box = new() { Color = Ui.Accent };
		public readonly Label Words = new() { VerticalTextAlignment = TextAlignment.Center, LineBreakMode = LineBreakMode.WordWrap };

		public CheckLine()
		{
			ColumnSpacing = 6;
			ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star)];
			this.Add(Box, 0);
			this.Add(Words, 1);
		}
	}

	private sealed class FoldBox : VerticalStackLayout
	{
		public readonly Button Head = Ui.Action("");
		public readonly VerticalStackLayout Inside = new() { Spacing = 6 };

		public FoldBox()
		{
			Spacing = 6;
			Add(Head);
			Add(Inside);
		}
	}

	private sealed class Field : Entry;

	private sealed class LongField : Editor;

	private sealed class StepLine : Grid
	{
		public readonly Field Field;

		public StepLine(Field field, Action<bool> nudge)
		{
			Field = field;
			ColumnSpacing = 4;
			ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto)];
			this.Add(field, 0);
			foreach (var up in new[] { false, true })
			{
				var step = Ui.Action(up ? "+" : "−");
				step.Padding = new Thickness(14, 0);
				step.Clicked += (_, _) => nudge(up);
				this.Add(step, up ? 2 : 1);
			}
		}
	}

	private static InputView? TypedIn(View view) => view switch
	{
		StepLine line => line.Field,
		InputView input => input,
		_ => null,
	};

	private static Keyboard KeysOf(PanelInput input) => input switch
	{
		PanelInput.Number => Keyboard.Numeric,
		PanelInput.Hex => Keyboard.Plain,
		PanelInput.Url => Keyboard.Url,
		_ => Keyboard.Default,
	};

	private void Escapes(InputView field, string id)
	{
#if ANDROID
		field.HandlerChanged += (_, _) =>
		{
			if (field.Handler?.PlatformView is Android.Views.View box)
				box.KeyPress += (_, e) => e.Handled = e.KeyCode == Android.Views.Keycode.Escape && e.Event?.Action == Android.Views.KeyEventActions.Down && Cancel(id);
		};
#endif
	}

	private const int TouchDown = 150;

	private const int WholeTap = 700;

	private void Tapped(PanelAct act, int within)
	{
		if (Setting)
			return;
		Begin(within);
		Said(act);
		NextAction();
	}

	private void Pressable(Button button, Func<PanelAct> act)
	{
		button.Pressed += (_, _) => Begin(TouchDown);
		button.Clicked += (_, _) =>
		{
			Said(act());
			NextAction();
		};
	}

	protected override View Make(PanelNode node)
	{
		var id = node.Id;
		switch (node.Kind)
		{
			case PanelNodeKind.Group:
				return new VerticalStackLayout { Spacing = 6 };
			case PanelNodeKind.Card:
				return Ui.Card(new VerticalStackLayout { Spacing = 6 });
			case PanelNodeKind.Row:
				return new Grid { ColumnSpacing = 6 };
			case PanelNodeKind.Wrap:
				return new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
			case PanelNodeKind.Switch:
			{
				var row = new SwitchLine();
				row.Toggle.OnColor = Ui.Accent;
				row.Toggle.Toggled += (_, e) => Tapped(new PanelAct(id, PanelActKind.Toggle) { On = e.Value }, WholeTap);
				return row;
			}
			case PanelNodeKind.Check:
			{
				var row = new CheckLine();
				row.Box.CheckedChanged += (_, e) => Tapped(new PanelAct(id, PanelActKind.Toggle) { On = e.Value }, WholeTap);
				return row;
			}
			case PanelNodeKind.Button:
			{
				var button = Ui.Action(node.Text);
				Pressable(button, () => new PanelAct(id, PanelActKind.Press));
				return button;
			}
			case PanelNodeKind.Picker:
			{
				var picker = new Picker { TextColor = Ui.Text, BackgroundColor = Ui.SurfaceAlt };
				picker.SelectedIndexChanged += (_, _) =>
				{
					if (picker.SelectedIndex >= 0)
						Tapped(new PanelAct(id, PanelActKind.Choose) { Index = picker.SelectedIndex, Text = picker.SelectedItem as string }, WholeTap);
				};
				return picker;
			}
			case PanelNodeKind.Entry:
			{
				var one = node.Lines > 1 ? null : new Field();
				InputView field = one ?? (InputView) new LongField { AutoSize = EditorAutoSizeOption.Disabled };
				field.TextColor = Ui.Text;
				field.BackgroundColor = Ui.Surface;
				field.PlaceholderColor = Ui.Muted;
				field.TextChanged += (_, e) => Typed(id, e.NewTextValue ?? "");
				if (one is not null)
					one.Completed += (_, _) =>
					{
						NextAction();
						Commit(id);
						NextAction();
					};
				field.Unfocused += (_, _) => Left(id);
				Escapes(field, id);
				return one is not null && node.Step is not null ? new StepLine(one, up => Nudge(id, up)) : field;
			}
			case PanelNodeKind.Progress:
				return new ProgressBar { ProgressColor = Ui.Accent };
			case PanelNodeKind.Fold:
			{
				var fold = new FoldBox();
				Pressable(fold.Head, () => new PanelAct(id, PanelActKind.Toggle) { On = !fold.Inside.IsVisible });
				return fold;
			}
			default:
				return new Label { LineBreakMode = LineBreakMode.WordWrap };
		}
	}

	private static void Write(Label label, PanelNode node)
	{
		if (node is { Kind: PanelNodeKind.Heading, Ink: PanelInk.Head })
		{
			label.Text = node.Text.ToUpperInvariant();
			label.FontSize = 12;
			label.TextColor = Ui.Accent;
			label.FontAttributes = FontAttributes.Bold;
			label.Margin = new Thickness(4, 18, 4, 2);
			return;
		}
		label.Text = node.Text;
		label.FontSize = Points(node.Size);
		label.TextColor = Ink(node);
		label.FontAttributes = node.Bold || node.Kind == PanelNodeKind.Heading ? FontAttributes.Bold : FontAttributes.None;
		if (node is { Kind: PanelNodeKind.Text, Size: PanelTextSize.Tiny })
			label.Margin = new Thickness(4, 0, 4, 6);
	}

	private static void Paint(Button button, PanelNode node, string text)
	{
		var small = node.Size is PanelTextSize.Tiny or PanelTextSize.Small;
		button.Text = text;
		button.FontSize = small ? 12 : 14;
		button.HeightRequest = small ? 34 : 44;
		if (small)
			button.Padding = new Thickness(10, 0);
		Ui.Enable(button, node.Enabled, Fill(node.Role));
	}

	protected override void Set(View view, PanelNode node, PanelNode? was)
	{
		if (was?.Tip != node.Tip)
			SemanticProperties.SetHint(view, node.Tip);
		if (TypedIn(view) is { } field)
		{
			view.IsEnabled = node.Enabled;
			field.FontSize = Points(node.Size);
			field.Placeholder = node.Hint;
			field.Keyboard = KeysOf(node.Input);
			field.MaxLength = node.MaxLength > 0 ? node.MaxLength : int.MaxValue;
			if (node.Lines > 1)
				field.HeightRequest = 20 + node.Lines * Points(node.Size) * 1.45;
			SetEntry(view, node, was, field.IsFocused);
			return;
		}
		switch (view)
		{
			case SwitchLine row:
				Write(row.Words, node);
				row.Words.Margin = default;
				row.Toggle.IsEnabled = node.Enabled;
				row.Toggle.IsToggled = node.On;
				break;
			case CheckLine row:
				Write(row.Words, node);
				row.Words.Margin = default;
				row.Box.IsEnabled = node.Enabled;
				row.Box.IsChecked = node.On;
				break;
			case Button button:
				Paint(button, node, node.Text);
				break;
			case FoldBox fold:
				Paint(fold.Head, node, (node.On ? "▾ " : "▸ ") + node.Text);
				fold.Inside.IsVisible = node.On;
				break;
			case Picker picker:
				picker.IsEnabled = node.Enabled;
				picker.FontSize = Points(node.Size);
				picker.Title = node.Text;
				if (was is null || !was.Choices.SequenceEqual(node.Choices, StringComparer.Ordinal))
					picker.ItemsSource = node.Choices.ToList();
				picker.SelectedIndex = node.Index;
				break;
			case ProgressBar bar:
				bar.Progress = Math.Clamp(node.Part ?? 0, 0, 1);
				break;
			case Label label:
				Write(label, node);
				break;
		}
	}

	protected override void Put(View view, string text) => TypedIn(view)!.Text = text;

	protected override void After(int milliseconds, Action work) => root.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(milliseconds), work);

	private Layout Inside(View? parent) => parent switch
	{
		null => root,
		Border card => (Layout) card.Content!,
		FoldBox fold => fold.Inside,
		Layout layout => layout,
		_ => throw new InvalidOperationException($"a {parent.GetType().Name} has no children"),
	};

	protected override void Insert(View? parent, int index, View child)
	{
		var into = Inside(parent);
		if (into is FlexLayout)
			child.Margin = new Thickness(0, 0, 6, 6);
		into.Insert(index, child);
	}

	protected override void Remove(View? parent, View child) => Inside(parent).Remove(child);

	protected override void Arrange(View parent, PanelNode node)
	{
		if (parent is not Grid grid || node.Kind != PanelNodeKind.Row)
			return;
		grid.ColumnDefinitions.Clear();
		for (var i = 0; i < node.Children.Count; i++)
		{
			var weight = node.Children[i].Weight;
			grid.ColumnDefinitions.Add(new ColumnDefinition(weight > 0 ? new GridLength(weight, GridUnitType.Star) : GridLength.Auto));
			grid.SetColumn(grid.Children[i], i);
		}
	}
}
