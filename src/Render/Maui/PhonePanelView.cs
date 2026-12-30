using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.IO;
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
		Start(head);
	}

	public PhonePanelView(IPanelProvider only, PanelHead head)
	{
		drawer = new PhonePanelDrawer(this);
		Surface = PanelSurface.Of(only, head, drawer.Draw);
		Start(head);
	}

	public PhonePanelView(PanelOpening opening, PanelHead head)
	{
		drawer = new PhonePanelDrawer(this);
		Surface = PanelSurface.Of(opening, head, drawer.Draw);
		Start(head);
	}

	public PanelSurface Surface { get; }

	public static readonly BindableProperty MarkProperty = BindableProperty.CreateAttached("Mark", typeof(bool), typeof(PhonePanelView), false);

	public static bool IsMark(BindableObject view) => (bool) view.GetValue(MarkProperty);

	public View? ViewOf(string id) => drawer.ViewOf(id);

	private const int AfterUp = 60;

	private IPanelPictures? pictures;

	private void OnArrived(string key) => Dispatcher.Dispatch(() => drawer.Arrived(key));

	private void Start(PanelHead head)
	{
		Spacing = 6;
		drawer.Act = act => _ = Surface.ActAsync(act, drawer.Action);
		drawer.Keeps = Surface.Keeps;
		drawer.Log = line => Surface.Log(line);
		drawer.Pictures = pictures = head.Pictures;
		drawer.Secrets = head.Secrets;
		drawer.Natives = head.Natives;
		if (pictures is not null)
			pictures.Arrived += OnArrived;
		drawer.Down = () =>
		{
			var hold = Surface.Hold();
			Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(PanelSurface.LongestHold), () => Surface.Release(hold));
		};
		drawer.Up = () =>
		{
			var hold = Surface.Held;
			Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(AfterUp), () => Surface.Release(hold));
		};
		Loaded += (_, _) => Attached(true);
		Unloaded += (_, _) => Attached(false);
		Surface.Reveal = Reveal;
		Surface.OnScreen = false;
		Surface.DrawNow();
	}

	private Page? under;
	private Window? within;
	private bool attached;
	private bool covered;
	private bool away;
	private bool? seen;

	private void Attached(bool now)
	{
		if (under is not null)
		{
			under.Appearing -= Uncovered;
			under.Disappearing -= Covered;
		}
		if (within is not null)
		{
			within.Stopped -= Left;
			within.Resumed -= Back;
			within.Activated -= Back;
		}
		under = null;
		within = null;
		attached = now;
		covered = away = false;
		if (now)
		{
			for (var at = Parent; at is not null && under is null; at = at.Parent)
				under = at as Page;
			within = Window;
			if (under is not null)
			{
				under.Appearing += Uncovered;
				under.Disappearing += Covered;
			}
			if (within is not null)
			{
				within.Stopped += Left;
				within.Resumed += Back;
				within.Activated += Back;
			}
		}
		Settle();
	}

	private void Covered(object? sender, EventArgs e)
	{
		covered = true;
		Settle();
	}

	private void Uncovered(object? sender, EventArgs e)
	{
		covered = false;
		Settle();
	}

	private void Left(object? sender, EventArgs e)
	{
		away = true;
		Settle();
	}

	private void Back(object? sender, EventArgs e)
	{
		away = false;
		Settle();
	}

	private void Settle()
	{
		var now = attached && !covered && !away;
		if (seen == now)
			return;
		seen = now;
		Surface.Visible = now;
	}

	public void Reveal(string id) => Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(80), () =>
	{
		if (drawer.ViewOf(id) is not { } target)
			return;
		VisualElement inner = target;
		var top = target.Y;
		for (var at = target.Parent; at is not null; at = at.Parent)
			if (at is ScrollView { Orientation: ScrollOrientation.Vertical or ScrollOrientation.Both } scroll)
			{
				if (PanelLook.Reveal(top, inner.Height, scroll.ScrollY, scroll.Height) is { } to)
					_ = scroll.ScrollToAsync(scroll.ScrollX, to, true);
				inner = scroll;
				top = scroll.Y;
			}
			else if (at is VisualElement around)
			{
				top += around.Y;
			}
	});

	public void Dispose()
	{
		if (pictures is not null)
			pictures.Arrived -= OnArrived;
		Surface.Dispose();
	}

	public static void Post(Action work) => MainThread.BeginInvokeOnMainThread(work);

	private sealed class OpenedPage : ContentPage
	{
		public Action? Back;

		protected override bool OnBackButtonPressed()
		{
			if (Back is null)
				return base.OnBackButtonPressed();
			Back();
			return true;
		}
	}

	public static Task<string?> OpenPage(PanelOpening opening, PanelHead head) => MainThread.InvokeOnMainThreadAsync(async () =>
	{
		if (Application.Current?.Windows.FirstOrDefault()?.Page is not { } root)
			return null;
		var navigation = root.Navigation;
		var view = new PhonePanelView(opening, head) { Padding = 16 };
		if (view.Surface.Provider is null && view.Surface.Last.Count == 0)
		{
			view.Surface.Log("the add-on has nothing to show there, so no page was opened");
			view.Dispose();
			return null;
		}
		var page = new OpenedPage { Title = opening.Title, BackgroundColor = Ui.Bg, Content = new ScrollView { Content = view } };
		var gone = false;
		var asking = false;
		async Task Leave()
		{
			if (gone)
				return;
			gone = true;
			try
			{
				if (navigation.NavigationStack.Count > 0 && ReferenceEquals(navigation.NavigationStack[^1], page))
					await navigation.PopAsync();
				else if (navigation.NavigationStack.Contains(page))
					navigation.RemovePage(page);
			}
			catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
			{
			}
			view.Dispose();
		}
		async void Asked()
		{
			if (asking || gone)
				return;
			asking = true;
			try
			{
				if (await view.Surface.MayCloseAsync())
					await Leave();
			}
			finally
			{
				asking = false;
			}
		}
		page.Back = Asked;
		Shell.SetBackButtonBehavior(page, new BackButtonBehavior { Command = new Command(Asked) });
		var end = new PanelPageEnd(() => _ = Leave());
		view.Surface.Shut = end.End;
		using var ended = opening.Ending.Register(() => MainThread.BeginInvokeOnMainThread(end.End));
		page.Disappearing += (_, _) => page.Dispatcher.Dispatch(() =>
		{
			if (gone || navigation.NavigationStack.Contains(page))
				return;
			gone = true;
			view.Dispose();
		});
		await navigation.PushAsync(page);
		end.Opened();
		return await view.Surface.Result;
	});
}

public sealed class PhonePanelDrawer(Layout root) : PanelDrawer<View>
{
	private static readonly Color Warn = Color.FromArgb("#E4B02E");

	private static Color Ink(PanelNode node) => Ink(node.Ink);

	private static Color Ink(PanelInk ink) => ink switch
	{
		PanelInk.Dim or PanelInk.Head => Ui.Muted,
		PanelInk.Accent => Ui.Accent,
		PanelInk.Good => Ui.Positive,
		PanelInk.Warn => Warn,
		_ => Ui.Text,
	};

	private static double Points(PanelTextSize size) => PanelLook.Points(size, true);

	private static string? Face(PanelNode node) => !node.Mono ? null : DeviceInfo.Platform == DevicePlatform.Android ? "monospace" : "Menlo";

	private static void MayBeSelected(Label label)
	{
#if ANDROID
		if (label.Handler?.PlatformView is not Android.Widget.TextView words)
			return;
		words.SetTextIsSelectable(true);
		void Scrolled(object? sender, EventArgs e) => words.Post(() =>
		{
			if (words.IsFocused && !words.GetGlobalVisibleRect(new Android.Graphics.Rect()))
				words.ClearFocus();
		});
		Android.Views.ViewTreeObserver? seen = null;
		words.FocusChange += (_, e) =>
		{
			if (seen is { IsAlive: true })
				seen.ScrollChanged -= Scrolled;
			seen = e.HasFocus ? words.ViewTreeObserver : null;
			if (seen is { IsAlive: true })
				seen.ScrollChanged += Scrolled;
		};
#endif
	}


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

#if ANDROID
	private sealed class KeysFilter(Func<string, int, int, string, bool, bool[]?> stays) : Java.Lang.Object, Android.Text.IInputFilter
	{
		public Java.Lang.ICharSequence? FilterFormatted(Java.Lang.ICharSequence? source, int start, int end, Android.Text.ISpanned? dest, int dstart, int dend)
		{
			if (source is null || end <= start)
				return null;
			var keys = source.ToString()![start..end];
			var composing = source is Android.Text.ISpannable spans && Android.Views.InputMethods.BaseInputConnection.GetComposingSpanStart(spans) >= 0;
			if (stays(dest?.ToString() ?? "", dstart, dend, keys, composing) is not { } kept || kept.All(k => k))
				return null;
			var left = new Android.Text.SpannableStringBuilder(source, start, end);
			for (var i = kept.Length - 1; i >= 0; i--)
				if (!kept[i])
					left.Delete(i, i + 1);
			return left;
		}
	}
#endif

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
			if (field.Handler?.PlatformView is Android.Widget.TextView words)
				words.SetFilters([.. words.GetFilters() ?? [], new KeysFilter((text, from, to, keys, composing) => Keys(id, text, from, to, keys, composing))]);
		};
#endif
	}

	private InputView? writing;

	private const int TouchDown = 150;

	private const int WholeTap = 700;

	public Action? Down { get; set; }

	public Action? Up { get; set; }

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
		button.Pressed += (_, _) =>
		{
			Begin(TouchDown);
			Down?.Invoke();
		};
		button.Released += (_, _) => Up?.Invoke();
		button.Clicked += (_, _) =>
		{
			Said(act());
			NextAction();
		};
	}

	private sealed class ProgressLine : Grid
	{
		private readonly ProgressBar bar = new() { ProgressColor = Ui.Accent };
		private readonly BoxView runner = new() { Color = Ui.Accent, HeightRequest = 4, CornerRadius = 2, HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Center, IsVisible = false };
		private bool running;

		public ProgressLine()
		{
			IsClippedToBounds = true;
			Add(bar);
			Add(runner);
			Loaded += (_, _) => Run();
			Unloaded += (_, _) => this.AbortAnimation("run");
			SizeChanged += (_, _) => Run();
		}

		public void Show(double? part)
		{
			bar.Progress = Math.Clamp(part ?? 0, 0, 1);
			if (running == part is null)
				return;
			running = part is null;
			runner.IsVisible = running;
			Run();
		}

		private void Run()
		{
			this.AbortAnimation("run");
			if (!running || Width <= 0 || !IsLoaded)
				return;
			var wide = Math.Max(24, Width * 0.3);
			runner.WidthRequest = wide;
			new Animation(at => runner.TranslationX = at, -wide, Width).Commit(this, "run", 16, 1400, Easing.SinInOut, null, () => running && IsLoaded);
		}
	}

	private static void Kept(Button button)
	{
#if ANDROID
		if (button.Handler?.PlatformView is Android.Views.View { Parent: { } around })
			around.RequestDisallowInterceptTouchEvent(true);
#endif
	}

	private static readonly BindableProperty UnderProperty = BindableProperty.CreateAttached("Under", typeof(string), typeof(PhonePanelDrawer), null);

	private static void Titled(Button button)
	{
#if ANDROID
		if (button.GetValue(UnderProperty) is not string under || button.Handler?.PlatformView is not Android.Widget.TextView words || button.Text is not { } all || all.Length <= under.Length)
			return;
		var both = new Android.Text.SpannableString(all);
		var from = all.Length - under.Length;
		both.SetSpan(new Android.Text.Style.RelativeSizeSpan(0.82f), from, all.Length, Android.Text.SpanTypes.ExclusiveExclusive);
		var ink = new Android.Graphics.Color(words.CurrentTextColor);
		both.SetSpan(new Android.Text.Style.ForegroundColorSpan(Android.Graphics.Color.Argb(184, ink.R, ink.G, ink.B)), from, all.Length, Android.Text.SpanTypes.ExclusiveExclusive);
		words.SetText(both, Android.Widget.TextView.BufferType.Spannable);
#endif
	}

	private sealed class NativeBox : ContentView
	{
		public readonly Label Words = new() { LineBreakMode = LineBreakMode.WordWrap };
		public bool Own;
	}

	private sealed class SecretLine : Grid
	{
		public readonly Entry Box = new() { IsPassword = true, IsSpellCheckEnabled = false, IsTextPredictionEnabled = false, TextColor = Ui.Text, BackgroundColor = Ui.Surface, PlaceholderColor = Ui.Muted };
		public readonly Button Forget = Ui.Action("Clear");

		public SecretLine()
		{
			ColumnSpacing = 6;
			ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)];
			this.Add(Box, 0);
			this.Add(Forget, 1);
		}
	}

	private sealed class PictureBox : Layout, Microsoft.Maui.Layouts.ILayoutManager
	{
		private const int Longest = 2048;

		private readonly Image shown = new() { Aspect = Aspect.AspectFit };
		private readonly Label alt = new() { TextColor = Ui.Muted, FontSize = 12, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center, LineBreakMode = LineBreakMode.WordWrap, Margin = new Thickness(4) };
		private (int Width, int Height)? natural;
		private (double Width, double Height) wanted;
		private bool sharp;
#if ANDROID
		private Android.Graphics.Bitmap? dots;
#endif

		public PictureBox()
		{
			HorizontalOptions = LayoutOptions.Start;
			VerticalOptions = LayoutOptions.Center;
			Add(shown);
			Add(alt);
#if ANDROID
			shown.HandlerChanged += (_, _) => Paint();
#endif
		}

		protected override Microsoft.Maui.Layouts.ILayoutManager CreateLayoutManager() => this;

		Size Microsoft.Maui.Layouts.ILayoutManager.Measure(double widthConstraint, double heightConstraint)
		{
			Size? place = null;
			if (wanted is { Width: > 0, Height: > 0 })
			{
				var scale = widthConstraint > 0 && widthConstraint < wanted.Width ? widthConstraint / wanted.Width : 1;
				place = new Size(wanted.Width * scale, wanted.Height * scale);
			}
			var (wide, high) = (0d, 0d);
			foreach (var child in this)
			{
				if (child.Visibility == Visibility.Collapsed)
					continue;
				var asked = place is { } room ? child.Measure(room.Width, room.Height) : child.Measure(widthConstraint, heightConstraint);
				(wide, high) = (Math.Max(wide, asked.Width), Math.Max(high, asked.Height));
			}
			return place ?? new Size(wide, high);
		}

		Size Microsoft.Maui.Layouts.ILayoutManager.ArrangeChildren(Rect bounds)
		{
			foreach (var child in this)
				if (child.Visibility != Visibility.Collapsed)
					child.Arrange(bounds);
			return bounds.Size;
		}

#if ANDROID
		private static Android.Graphics.Bitmap? Read(byte[] pixels, (int Width, int Height) size)
		{
			var sample = 1;
			while (Math.Max(size.Width, size.Height) / sample > Longest)
				sample *= 2;
			try
			{
				return Android.Graphics.BitmapFactory.DecodeByteArray(pixels, 0, pixels.Length, new Android.Graphics.BitmapFactory.Options { InScaled = false, InSampleSize = sample });
			}
			catch (Exception ex) when (ex is Java.Lang.Throwable or ArgumentException)
			{
				return null;
			}
		}

		private void Paint()
		{
			if (shown.Handler?.PlatformView is not Android.Widget.ImageView place)
				return;
			if (dots is null)
			{
				place.SetImageDrawable(null);
				return;
			}
			var drawn = new Android.Graphics.Drawables.BitmapDrawable(place.Resources, dots);
			drawn.SetFilterBitmap(!sharp);
			drawn.SetAntiAlias(!sharp);
			place.SetImageDrawable(drawn);
		}
#endif

		private void Sharpen()
		{
#if ANDROID
			if (shown.Handler?.PlatformView is Android.Widget.ImageView { Drawable: Android.Graphics.Drawables.BitmapDrawable drawn })
			{
				drawn.SetFilterBitmap(!sharp);
				drawn.SetAntiAlias(!sharp);
			}
#endif
		}

		public bool Take(byte[]? pixels)
		{
			natural = pixels is null ? null : PanelPictures.Size(pixels);
#if ANDROID
			var before = dots;
			dots = natural is { } size ? Read(pixels!, size) : null;
			if (dots is null)
				natural = null;
			Paint();
			before?.Dispose();
#else
			shown.Source = natural is null ? null : ImageSource.FromStream(() => new MemoryStream(pixels!));
#endif
			return pixels is null || natural is not null;
		}

		public void Lay(PanelNode node)
		{
			var next = PanelLook.Picture(node, natural?.Width ?? 0, natural?.Height ?? 0);
			var hard = natural is { } size && PanelLook.Sharp(next.Width, size.Width);
			if (hard != sharp)
			{
				sharp = hard;
				Sharpen();
			}
			alt.Text = node.Text;
			alt.IsVisible = natural is null && node.Text.Length > 0;
			shown.IsVisible = natural is not null;
			BackgroundColor = natural is null && next is { Width: > 0, Height: > 0 } ? Ui.Surface : null;
			SemanticProperties.SetDescription(this, node.Text.Length > 0 ? node.Text : null);
			if (next == wanted)
				return;
			wanted = next;
			InvalidateMeasure();
		}
	}

	private sealed class PanesBox : Grid
	{
		private ScrollView? around;
		private PanelNode node = new("", PanelNodeKind.Panes);
		private bool? stacked;

		public PanesBox()
		{
			ColumnSpacing = RowSpacing = PanelLook.PaneGap;
			SizeChanged += (_, _) => Settle();
			Loaded += (_, _) =>
			{
				ScrollView? outer = null;
				for (Element? at = Parent; at is not null; at = at.Parent)
					if (at is ScrollView scroll)
						outer = scroll;
				if (ReferenceEquals(outer, around))
					return;
				if (around is not null)
					around.SizeChanged -= OnAround;
				around = outer;
				if (around is not null)
					around.SizeChanged += OnAround;
				Bound();
			};
		}

		private void OnAround(object? sender, EventArgs e) => Bound();

		public void Lay(PanelNode next)
		{
			node = next;
			stacked = null;
			Settle();
		}

		private void Bound() => MaximumHeightRequest = stacked == false && around is { Height: > 0 and var tall } ? Math.Max(PanelLook.ShortestPane, tall - 24) : double.PositiveInfinity;

		private void Settle()
		{
			var stack = Width <= 0 || PanelLook.Stacked(node, Width);
			if (stack == stacked)
				return;
			stacked = stack;
			ColumnDefinitions.Clear();
			RowDefinitions.Clear();
			for (var i = 0; i < Children.Count && i < node.Children.Count; i++)
			{
				if (stack)
					RowDefinitions.Add(new RowDefinition(GridLength.Auto));
				else
					ColumnDefinitions.Add(new ColumnDefinition(node.Children[i] is { Weight: > 0 } wide ? new GridLength(wide.Weight, GridUnitType.Star) : new GridLength(PanelLook.Least(node.Children[i]))));
				this.SetColumn(Children[i], stack ? 0 : i);
				this.SetRow(Children[i], stack ? i : 0);
			}
			Bound();
		}
	}

	private sealed class FindBox : VerticalStackLayout
	{
		private const int Most = 100;

		private readonly Button head = Ui.Action("");
		private readonly Entry query = new() { Placeholder = "Search", TextColor = Ui.Text, PlaceholderColor = Ui.Muted, BackgroundColor = Ui.Surface };
		private readonly VerticalStackLayout lines = [];
		private readonly Label note = new() { TextColor = Ui.Muted, LineBreakMode = LineBreakMode.WordWrap, Margin = new Thickness(10, 6) };
		private readonly Border box;
		private readonly Action opened;
		private readonly Action closed;
		private readonly Action<int, IReadOnlyList<string>> chose;
		private PanelNode node = new("", PanelNodeKind.Picker);
		private int turn;

		public FindBox(Action opened, Action closed, Action<int, IReadOnlyList<string>> chose)
		{
			this.opened = opened;
			this.closed = closed;
			this.chose = chose;
			Spacing = 4;
			box = new Border
			{
				IsVisible = false,
				Stroke = Ui.Stroke,
				BackgroundColor = Ui.Surface,
				StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
				Padding = 6,
				Content = new VerticalStackLayout { Children = { query, new ScrollView { Content = lines, MaximumHeightRequest = 280 }, note } },
			};
			Add(head);
			Add(box);
			head.Clicked += (_, _) => Open(!box.IsVisible);
			query.TextChanged += (_, _) =>
			{
				var now = ++turn;
				Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(150), () =>
				{
					if (now == turn && box.IsVisible)
						Narrow();
				});
			};
		}

		private void Open(bool open)
		{
			if (box.IsVisible == open)
				return;
			box.IsVisible = open;
			if (!open)
			{
				_ = query.HideSoftInputAsync(default);
				query.Unfocus();
				lines.Clear();
				closed();
				return;
			}
			query.Text = "";
			opened();
			Narrow();
		}

		private void Narrow()
		{
			var found = PanelTree.Matching(node.Choices, node.Search ? query.Text ?? "" : "");
			var chosen = PanelTree.Chosen(node);
			var from = node.Choices;
			lines.Clear();
			foreach (var index in found.Take(Most))
			{
				var row = new Label { Text = from[index], FontSize = Points(node.Size), TextColor = Ui.Text, BackgroundColor = index == chosen ? Ui.SurfaceAlt : Colors.Transparent, Padding = new Thickness(10, 9), LineBreakMode = LineBreakMode.WordWrap };
				var tap = new TapGestureRecognizer();
				tap.Tapped += (_, _) =>
				{
					Open(false);
					chose(index, from);
				};
				row.GestureRecognizers.Add(tap);
				lines.Add(row);
			}
			note.Text = node.Choices.Count == 0 ? node.Hint ?? "Nothing to choose from yet." : found.Count == 0 ? "Nothing matches." : $"{found.Count - Most} more. Type more letters to find them.";
			note.IsVisible = found.Count == 0 || found.Count > Most;
		}

		public void Show(PanelNode next)
		{
			node = next;
			query.IsVisible = next.Search;
			query.FontSize = note.FontSize = Points(next.Size);
			var chosen = PanelTree.Chosen(next);
			head.Text = (chosen >= 0 ? next.Choices[chosen] : PanelTree.Unlisted(next) ?? next.Text) + "  ▾";
			Ui.Enable(head, next.Enabled);
			if (box.IsVisible)
				Narrow();
		}
	}

	private sealed class RowsBox : Border
	{
		private const double Gap = 12;

		private readonly Grid head = new() { ColumnSpacing = Gap, Padding = new Thickness(10, 6) };
		private readonly Label none = new() { TextColor = Ui.Muted, LineBreakMode = LineBreakMode.WordWrap, Margin = new Thickness(10, 6) };
		private readonly VerticalStackLayout lines = [];
		private readonly ScrollView down;
		private readonly ScrollView across;
		private readonly Button more = Ui.Action("");
		private readonly ObservableCollection<PanelRow> rows = [];
		private readonly Action<int, PanelLine> choose;
		private PanelNode node = new("", PanelNodeKind.List);
		private double[] widths = [];
		private int most = PanelRows.LongList;

		public RowsBox(Action<int, PanelLine> choose)
		{
			this.choose = choose;
			Stroke = Ui.Stroke;
			BackgroundColor = Colors.Transparent;
			StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 };
			down = new ScrollView { Content = lines };
			across = new ScrollView { Orientation = ScrollOrientation.Neither, Content = new VerticalStackLayout { Children = { head, none, down } } };
			more.Clicked += (_, _) =>
			{
				most += PanelRows.LongList;
				Fill();
			};
			Content = new VerticalStackLayout { Children = { across, more } };
			rows.CollectionChanged += (_, e) =>
			{
				if (e.Action == NotifyCollectionChangedAction.Reset)
					lines.Clear();
				if (e.OldItems is not null)
					lines.RemoveAt(e.OldStartingIndex);
				if (e.NewItems is not null)
					lines.Insert(e.NewStartingIndex, RowOf((PanelRow) e.NewItems[0]!));
			};
			down.Loaded += (_, _) => ToEnd(true);
		}

		private bool Table => node.Kind == PanelNodeKind.Table;

		private Label Cell(PanelCell cell, int column, bool heading) => new()
		{
			Text = cell.Text,
			FontSize = Points(node.Size),
			FontFamily = Face(node),
			TextColor = Ink(cell.Ink),
			FontAttributes = cell.Bold || heading ? FontAttributes.Bold : FontAttributes.None,
			LineBreakMode = Table ? LineBreakMode.TailTruncation : LineBreakMode.WordWrap,
			MaxLines = Table ? 1 : -1,
			HorizontalTextAlignment = Table && column < node.Columns.Count && node.Columns[column].AtEnd ? TextAlignment.End : TextAlignment.Start,
			VerticalTextAlignment = TextAlignment.Center,
		};

		private Grid RowOf(PanelRow row)
		{
			var grid = new Grid { ColumnSpacing = Gap, Padding = new Thickness(10, node.Selectable ? 9 : 3), BackgroundColor = Fill(row.Line) };
			row.View = grid;
			Write(row);
			if (node.Selectable)
			{
				var tap = new TapGestureRecognizer();
				tap.Tapped += (_, _) =>
				{
					for (var i = 0; node.Enabled && i < node.Rows.Count; i++)
						if (node.Rows[i].Id == row.Line.Id)
						{
							choose(i, node.Rows[i]);
							return;
						}
				};
				grid.GestureRecognizers.Add(tap);
			}
			return grid;
		}

		private void Write(PanelRow row)
		{
			if (row.View is not Grid grid)
				return;
			grid.Clear();
			for (var i = 0; i < row.Line.Cells.Count; i++)
				grid.Add(Cell(row.Line.Cells[i], i, false), i);
			Lay(grid, row.Line.Cells.Count);
		}

		private Color Fill(PanelLine row) => node.Selectable && row.Id == node.Value ? Ui.SurfaceAlt : Colors.Transparent;

		private void Lay(Grid grid, int cells)
		{
			grid.ColumnDefinitions.Clear();
			for (var i = 0; i < (Table ? Math.Max(cells, node.Columns.Count) : cells); i++)
				grid.ColumnDefinitions.Add(new ColumnDefinition(
					!Table ? i == 0 ? GridLength.Star : GridLength.Auto
					: i < node.Columns.Count && node.Columns[i].Weight is > 0 and var weight ? new GridLength(weight, GridUnitType.Star)
					: i < widths.Length ? new GridLength(widths[i]) : GridLength.Auto));
		}

		private void Measure(bool afresh)
		{
			if (!Table)
				return;
			var next = new double[Math.Max(node.Columns.Count, node.Rows.Count == 0 ? 0 : node.Rows.Max(r => r.Cells.Count))];
			for (var i = 0; i < next.Length; i++)
			{
				var longest = PanelRows.Longest(node, i, 1).Append(i < node.Columns.Count ? node.Columns[i].Text : "").Max(t => t.Length);
				next[i] = Math.Max(!afresh && i < widths.Length ? widths[i] : 0, Math.Ceiling(longest * Points(node.Size) * 0.62) + 4);
			}
			if (next.SequenceEqual(widths) && !afresh)
				return;
			widths = next;
			Lay(head, node.Columns.Count);
			foreach (var grid in lines.Children.OfType<Grid>())
				Lay(grid, grid.Children.Count);
		}

		public void Show(PanelNode next, PanelNode? was)
		{
			node = next;
			var sized = was is null || was.Size != next.Size || was.Mono != next.Mono || was.Selectable != next.Selectable || !was.Columns.SequenceEqual(next.Columns);
			if (sized)
			{
				rows.Clear();
				head.Clear();
				for (var i = 0; i < next.Columns.Count; i++)
					head.Add(Cell(new PanelCell(next.Columns[i].Text) { Ink = PanelInk.Dim }, i, true), i);
				head.IsVisible = Table && next.Columns.Any(c => c.Text.Length > 0);
				across.Orientation = Table && !next.Columns.Any(c => c.Weight > 0) ? ScrollOrientation.Horizontal : ScrollOrientation.Neither;
				none.FontSize = Points(next.Size);
			}
			Measure(sized);
			none.Text = next.Hint;
			none.IsVisible = next.Rows.Count == 0 && !string.IsNullOrEmpty(next.Hint);
			var limit = PanelRows.Limit(next);
			down.MaximumHeightRequest = limit > 0 ? limit * (Points(next.Size) * 1.35 + (next.Selectable ? 18 : 6)) : double.PositiveInfinity;
			Fill();
			Opacity = next.Enabled ? 1 : 0.5;
		}

		private void Fill()
		{
			var end = node.Follow && PanelRows.AtEnd(down.ScrollY, down.Height, lines.Height);
			var (first, count) = PanelRows.Window(node.Rows.Count, node.Follow, most);
			PanelRows.Sync(rows, count == node.Rows.Count ? node.Rows : node.Rows.Skip(first).Take(count).ToList(), Write);
			foreach (var row in rows)
				if (row.View is Grid grid)
					grid.BackgroundColor = Fill(row.Line);
			more.IsVisible = count < node.Rows.Count;
			more.Text = $"{node.Rows.Count - count} more";
			ToEnd(end);
		}

		private void ToEnd(bool end)
		{
			if (node.Follow && end)
				Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(60), () => _ = down.ScrollToAsync(0, Math.Max(0, lines.Height - down.Height), false));
		}
	}

	protected override View Make(PanelNode node)
	{
		var id = node.Id;
		switch (node.Kind)
		{
			case PanelNodeKind.Group when PanelLook.Framed(node):
			{
				var frame = Ui.Card(new VerticalStackLayout { Spacing = 6 });
				frame.BackgroundColor = Colors.Transparent;
				return frame;
			}
			case PanelNodeKind.Group:
				return new VerticalStackLayout { Spacing = 6 };
			case PanelNodeKind.Card:
				return Ui.Card(new VerticalStackLayout { Spacing = 6 });
			case PanelNodeKind.Row:
				return new Grid { ColumnSpacing = 6 };
			case PanelNodeKind.Panes:
				return new PanesBox();
			case PanelNodeKind.Wrap:
			{
				var flow = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
				flow.SizeChanged += (_, _) =>
				{
					foreach (var child in flow.Children.OfType<View>())
						child.MaximumWidthRequest = Room(flow);
				};
				return flow;
			}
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
				button.HandlerChanged += (_, _) => Titled(button);
				return button;
			}
			case PanelNodeKind.Picker:
			{
				void Chosen(int index, IReadOnlyList<string>? from)
				{
					if (Setting)
						return;
					Begin(WholeTap);
					Chose(id, index, from);
					NextAction();
				}
				if (PanelTree.Finds(node))
					return new FindBox(() =>
					{
						writing?.Unfocus();
						Opened(id);
					}, () => Closed(id), Chosen);
				var picker = new Picker { TextColor = Ui.Text, BackgroundColor = Ui.SurfaceAlt };
				picker.PropertyChanged += (_, e) =>
				{
					if (e.PropertyName != Picker.IsOpenProperty.PropertyName)
						return;
					if (picker.IsOpen)
						Opened(id);
					else
						Closed(id);
				};
				picker.SelectedIndexChanged += (_, _) =>
				{
					if (picker.SelectedIndex >= 0)
						Chosen(picker.SelectedIndex, null);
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
				field.TextChanged += (_, e) => Safely(id, () => Typed(id, e.NewTextValue ?? ""));
				if (one is not null)
					one.Completed += (_, _) =>
					{
						NextAction();
						Safely(id, () => Commit(id));
						NextAction();
					};
				field.Focused += (_, _) => writing = field;
				field.Unfocused += (_, _) =>
				{
					if (writing == field)
						writing = null;
					Safely(id, () => Left(id));
				};
				Escapes(field, id);
				return one is not null && node.Step is not null ? new StepLine(one, up => Nudge(id, up)) : field;
			}
			case PanelNodeKind.List or PanelNodeKind.Table:
				return new RowsBox((index, row) => Tapped(new PanelAct(id, PanelActKind.Choose) { Index = index, Text = row.Id }, WholeTap));
			case PanelNodeKind.Progress:
				return new ProgressLine();
			case PanelNodeKind.Picture:
				return new PictureBox();
			case PanelNodeKind.Native:
				return new NativeBox();
			case PanelNodeKind.Hold:
			{
				var button = Ui.Action(node.Text);
				button.Pressed += (_, _) =>
				{
					if (Setting)
						return;
					Begin(TouchDown);
					if (Pressed(id))
						Kept(button);
					NextAction();
				};
				button.Released += (_, _) => Released(id);
				button.Unloaded += (_, _) => Released(id);
				button.PropertyChanged += (_, e) =>
				{
					if (e.PropertyName == VisualElement.IsEnabledProperty.PropertyName && !button.IsEnabled)
						Released(id);
				};
				button.HandlerChanged += (_, _) => Titled(button);
				return button;
			}
			case PanelNodeKind.Secret:
			{
				var secret = new SecretLine();
				secret.Box.Completed += (_, _) =>
				{
					NextAction();
					Keep(id);
					NextAction();
				};
				secret.Box.Focused += (_, _) => writing = secret.Box;
				secret.Box.Unfocused += (_, _) =>
				{
					if (writing == secret.Box)
						writing = null;
					Keep(id);
				};
				secret.Forget.Clicked += (_, _) =>
				{
					if (Setting)
						return;
					Begin(WholeTap);
					Clear(id);
					NextAction();
				};
				return secret;
			}
			case PanelNodeKind.Fold:
			{
				var fold = new FoldBox();
				Pressable(fold.Head, () => new PanelAct(id, PanelActKind.Toggle) { On = !fold.Inside.IsVisible });
				return fold;
			}
			default:
			{
				var label = new Label { LineBreakMode = LineBreakMode.WordWrap };
				if (node.Selectable)
					label.HandlerChanged += (_, _) => MayBeSelected(label);
				return label;
			}
		}
	}

	private static void Write(Label label, PanelNode node)
	{
		label.SetValue(PhonePanelView.MarkProperty, PanelLook.Marked(node));
		if (node is { Kind: PanelNodeKind.Heading, Ink: PanelInk.Head, Landmark: false })
		{
			label.Text = node.Text.ToUpperInvariant();
			label.FontSize = 12;
			label.TextColor = Ui.Accent;
			label.FontAttributes = FontAttributes.Bold;
			label.Margin = new Thickness(4, 18, 4, 2);
			return;
		}
		label.Text = node.Text;
		label.FontFamily = Face(node);
		label.FontSize = PanelLook.Points(node, true);
		label.TextColor = Ink(node);
		label.FontAttributes = node.Bold || node.Kind == PanelNodeKind.Heading ? FontAttributes.Bold : FontAttributes.None;
		if (node is { Kind: PanelNodeKind.Text, Size: PanelTextSize.Tiny })
			label.Margin = new Thickness(4, 0, 4, 6);
	}

	private static void Middle(Label label)
	{
		label.VerticalOptions = LayoutOptions.Center;
		label.Margin = new Thickness(label.Margin.Left, 0, label.Margin.Right, 0);
	}

	private static void Paint(Button button, PanelNode node, string text)
	{
		var small = node.Size is PanelTextSize.Tiny or PanelTextSize.Small;
		var under = PanelLook.Under(node);
		button.SetValue(UnderProperty, under);
		button.Text = under is null ? text : text + "\n" + under;
		button.BorderColor = node.Chosen ? Ui.Accent : Colors.Transparent;
		button.BorderWidth = node.Chosen ? 2 : 0;
		button.FontSize = small ? 12 : 14;
		button.FontFamily = Face(node);
		button.LineBreakMode = LineBreakMode.WordWrap;
		button.HeightRequest = -1;
		button.MinimumHeightRequest = small ? 34 : 44;
		button.Padding = new Thickness(small ? 10 : 14, small ? 4 : 8);
		Ui.Enable(button, node.Enabled, Fill(node.Role));
		Titled(button);
	}

	protected override void Set(View view, PanelNode node, PanelNode? was)
	{
		if (was?.Tip != node.Tip)
			SemanticProperties.SetHint(view, node.Tip);
		if ((node.MinWidth > 0 || was is { MinWidth: > 0 }) && view.Parent is not ScrollView { Parent: PanesBox })
			view.MinimumWidthRequest = node.MinWidth > 0 ? node.MinWidth : -1;
		if (TypedIn(view) is { } field)
		{
			view.IsEnabled = node.Enabled;
			field.FontSize = Points(node.Size);
			field.FontFamily = Face(node);
			field.Placeholder = node.Hint;
			field.Keyboard = KeysOf(node.Input);
			field.MaxLength = PanelInputs.BoxLimit(node) is > 0 and var most ? most : int.MaxValue;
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
				SetPicker(view, node, was);
				break;
			case FindBox:
				SetPicker(view, node, was);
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
					place.Own = made is View { Parent: null };
					place.Content = place.Own ? (View) made! : place.Words;
					if (made is not null && !place.Own)
						Log?.Invoke($"this app's own control {node.Value} is not a view that can be put in the panel, or it is already in use");
				}
				if (!place.Own)
					Write(place.Words, node);
				place.WidthRequest = node.Width > 0 ? node.Width : -1;
				place.HeightRequest = node.Height > 0 ? node.Height : -1;
				break;
			case SecretLine:
				SetSecret(view, node, was);
				break;
			case ProgressLine line:
				line.Show(node.Part);
				break;
			case Label label:
				Write(label, node);
				if (label.Parent is Grid)
					Middle(label);
				break;
			case Border card when node.Kind == PanelNodeKind.Card:
				(card.BackgroundColor, card.Stroke) = PanelLook.Tone(node.Tone) is var (fill, edge) ? (Color.FromArgb(fill), Color.FromArgb(edge)) : (Ui.Surface, Ui.Stroke);
				break;
			case Grid row when node.Kind == PanelNodeKind.Row:
				row.BackgroundColor = node.Chosen ? Ui.SurfaceAlt : null;
				break;
		}
	}

	protected override void Unplaced(View view)
	{
		if (view is NativeBox { Own: true } place)
			place.Content = null;
	}

	protected override void Secret(View view, PanelNode node, bool held)
	{
		if (view is not SecretLine secret)
			return;
		secret.Box.FontSize = Points(node.Size);
		secret.Box.IsEnabled = node.Enabled && KeepsSecrets;
		secret.Box.Placeholder = !KeepsSecrets ? "This app cannot keep it." : held ? "Set. Type here to replace it." : node.Hint ?? "Not set";
		secret.Forget.IsVisible = held;
		Ui.Enable(secret.Forget, node.Enabled, null);
#if ANDROID
		SemanticProperties.SetDescription(secret, node.Text.Length > 0 ? node.Text : null);
#else
		SemanticProperties.SetDescription(secret.Box, node.Text.Length > 0 ? node.Text : null);
#endif
	}

	protected override string? Take(View view)
	{
		if (view is not SecretLine secret)
			return null;
		var text = secret.Box.Text;
		secret.Box.Text = "";
		return text;
	}

	protected override void Pictured(View view, PanelNode node, byte[]? pixels, bool fresh)
	{
		if (view is not PictureBox box)
			return;
		if (fresh && !box.Take(pixels))
			Log?.Invoke($"the picture {node.Value} cannot be shown (the size cannot be read)");
		box.Lay(node);
	}

	protected override void Fill(View view, PanelNode node)
	{
		if (view is FindBox find)
		{
			find.Show(node);
			return;
		}
		var picker = (Picker) view;
		picker.Title = PanelTree.Unlisted(node) ?? node.Text;
		if (picker.ItemsSource is not List<string> had || !had.SequenceEqual(node.Choices, StringComparer.Ordinal))
			picker.ItemsSource = node.Choices.ToList();
		picker.SelectedIndex = PanelTree.Chosen(node);
	}

	protected override void Put(View view, string text) => TypedIn(view)!.Text = text;

	protected override void Put(View view, string text, int caret)
	{
		var field = TypedIn(view)!;
		field.Text = text;
		field.CursorPosition = caret;
	}

	protected override void After(int milliseconds, Action work) => root.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(milliseconds), work);

	private static double Room(FlexLayout flow) => flow.Width > 0 ? flow.Width : double.PositiveInfinity;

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
		if (into is FlexLayout flow)
		{
			child.Margin = new Thickness(0, 0, 6, 6);
			child.MaximumWidthRequest = Room(flow);
			FlexLayout.SetShrink(child, 0);
		}
		if (into is PanesBox)
		{
			child.MinimumWidthRequest = -1;
			child = new ScrollView { Content = child };
		}
		into.Insert(index, child);
	}

	protected override void Remove(View? parent, View child)
	{
		var from = Inside(parent);
		if (from is PanesBox && child.Parent is ScrollView pane)
		{
			pane.Content = null;
			child = pane;
		}
		from.Remove(child);
	}

	protected override void Arrange(View parent, PanelNode node)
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
			grid.SetColumn(grid.Children[i], i);
			if (grid.Children[i] is Label label)
				Middle(label);
		}
	}
}
