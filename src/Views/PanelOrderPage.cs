using System.Collections.ObjectModel;
using Isleep2late.Files.Services.Plugins;

namespace Isleep2late.Files.Views;

public sealed class PanelOrderPage : ContentPage
{
	public const string PanelTitle = PanelOrder.ArrangeButton;

	public const string Lead = "Hold a row and drag it, or use the arrows. Favourites stay first. Hidden panels keep their place.";

	public const string Up = "▲";
	public const string Down = "▼";
	public const string Top = "⤒";
	public const string Bottom = "⤓";

	public sealed record Item(string Key, string Title, string Marks, Color Ink);

	private readonly PluginRegistry registry = PluginRegistry.Shared;
	private Func<IReadOnlyList<OrderRow>> natural;
	private readonly ObservableCollection<Item> items = [];
	private readonly CollectionView list;
	private readonly Label status = new() { FontSize = 12, TextColor = Ui.Accent, LineBreakMode = LineBreakMode.WordWrap, IsVisible = false };
	private List<string> shownKeys = [];
	private bool listening;

	public PanelOrderPage(IReadOnlyList<(string Name, Func<IReadOnlyList<OrderRow>> Rows)> views)
	{
		natural = views[0].Rows;
		Title = PanelTitle;
		BackgroundColor = Ui.Bg;
		list = new CollectionView
		{
			ItemsSource = items,
			SelectionMode = SelectionMode.None,
			CanReorderItems = true,
			ItemTemplate = new DataTemplate(BuildRow),
		};
		list.ReorderCompleted += (_, _) => Dropped();
		var top = new VerticalStackLayout { Spacing = 4, Padding = new Thickness(12, 8, 12, 4) };
		top.Add(Ui.SectionHeader(PanelTitle));
		top.Add(Ui.Caption(Lead));
		if (views.Count > 1)
		{
			var pick = new HorizontalStackLayout { Spacing = 6 };
			var picks = new List<Button>();
			foreach (var (name, rows) in views)
			{
				var button = Ui.Action(name, picks.Count == 0 ? Ui.Accent : Ui.SurfaceAlt);
				button.Clicked += (_, _) =>
				{
					natural = rows;
					foreach (var other in picks)
						other.BackgroundColor = ReferenceEquals(other, button) ? Ui.Accent : Ui.SurfaceAlt;
					Say("");
					Rebuild();
				};
				picks.Add(button);
				pick.Add(button);
			}
			top.Add(pick);
		}
		top.Add(status);
		var reset = Ui.Action(PanelOrder.ResetButton);
		reset.Clicked += Ui.Guard(() => ResetHereAsync(reset), Say, PanelOrder.ResetButton);
		var foot = new VerticalStackLayout { Padding = new Thickness(12, 4, 12, 8) };
		foot.Add(reset);
		var page = new Grid { RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto)] };
		page.Add(top, 0, 0);
		page.Add(list, 0, 1);
		page.Add(foot, 0, 2);
		Content = page;
	}

	private async Task ResetHereAsync(View anchor)
	{
		var done = false;
		await ResetAsync(anchor, registry, line =>
		{
			done = true;
			Say(line);
		});
		if (done)
			Rebuild();
	}

	private void Rebuild()
	{
		items.Clear();
		Render();
		if (items.Count > 0)
			list.ScrollTo(0, position: ScrollToPosition.Start, animate: false);
	}

	public static async Task ResetAsync(View anchor, PluginRegistry registry, Action<string> say)
	{
		var stars = registry.Favourites.Count;
		if (stars == 0)
		{
			if (registry.Order.Count > 0 && !await Ui.ConfirmAsync(anchor, PanelOrder.ResetButton, PanelOrder.ResetQuestion(0), PanelOrder.ResetButton, "Cancel"))
				return;
			say(registry.ResetOrder());
			return;
		}
		var picked = await Ui.ChooseInPlaceAsync(anchor, PanelOrder.ResetButton, PanelOrder.ResetQuestion(stars), "Cancel", PanelOrder.ResetButton, PanelOrder.ResetAllButton);
		if (picked == PanelOrder.ResetButton)
			say(registry.ResetOrder());
		else if (picked == PanelOrder.ResetAllButton)
			say(registry.ResetOrder(true));
	}

	private View BuildRow()
	{
		var title = new Label { FontSize = 14, LineBreakMode = LineBreakMode.TailTruncation, VerticalOptions = LayoutOptions.Center };
		title.SetBinding(Label.TextProperty, nameof(Item.Title));
		title.SetBinding(Label.TextColorProperty, nameof(Item.Ink));
		var marks = new Label { FontSize = 11, TextColor = Ui.Muted, VerticalOptions = LayoutOptions.Center };
		marks.SetBinding(Label.TextProperty, nameof(Item.Marks));
		var grid = new Grid
		{
			ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto)],
			ColumnSpacing = 4,
			Padding = new Thickness(12, 3),
			BackgroundColor = Ui.Bg,
		};
		grid.Add(title, 0);
		grid.Add(marks, 1);
		grid.Add(Arrow(Top, PanelOrder.MoveTop, OrderStep.Top), 2);
		grid.Add(Arrow(Up, PanelOrder.MoveUp, OrderStep.Up), 3);
		grid.Add(Arrow(Down, PanelOrder.MoveDown, OrderStep.Down), 4);
		grid.Add(Arrow(Bottom, PanelOrder.MoveBottom, OrderStep.Bottom), 5);
		return grid;
	}

	private Button Arrow(string glyph, string name, OrderStep step)
	{
		var button = Ui.Action(glyph, Ui.SurfaceAlt);
		button.WidthRequest = 44;
		button.Padding = new Thickness(0);
		SemanticProperties.SetDescription(button, name);
		button.Clicked += (sender, _) =>
		{
			if ((sender as BindableObject)?.BindingContext is not Item item)
				return;
			Say(registry.MoveRow(natural(), item.Key, step));
			Render();
			if (items.FirstOrDefault(i => i.Key == item.Key) is not { } moved)
				return;
			if (step is OrderStep.Up or OrderStep.Down)
				list.ScrollTo(moved, position: ScrollToPosition.MakeVisible, animate: false);
			else
				ShowMovedRow(moved, step == OrderStep.Top);
		};
		return button;
	}

	private void ShowMovedRow(Item moved, bool top)
	{
		var where = top ? ScrollToPosition.Start : ScrollToPosition.End;
		list.ScrollTo(moved, position: where, animate: false);
		Dispatcher.Dispatch(() =>
		{
			if (items.Contains(moved))
				list.ScrollTo(moved, position: where, animate: false);
		});
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		if (!listening)
		{
			listening = true;
			registry.Changed += OnChanged;
		}
		Render();
	}

	protected override void OnDisappearing()
	{
		if (listening)
		{
			listening = false;
			registry.Changed -= OnChanged;
		}
		base.OnDisappearing();
	}

	private void OnChanged() => MainThread.BeginInvokeOnMainThread(Render);

	private void Say(string text)
	{
		status.Text = text;
		status.IsVisible = text.Length > 0;
	}

	private void Render()
	{
		var rows = registry.ArrangedRows(natural());
		var keys = rows.Select(r => r.Key).ToList();
		Item Make(OrderRow row) => new(row.Key, row.Title, Marks(row), row.Shown ? Ui.Text : Ui.Muted);
		foreach (var edit in PanelOrder.Edits(items.Select(i => i.Key).ToList(), keys))
		{
			if (edit.Kind == PanelOrder.EditRemove)
				items.RemoveAt(edit.From);
			else if (edit.Kind == PanelOrder.EditInsert)
				items.Insert(edit.To, Make(rows[edit.To]));
			else
				items.Move(edit.From, edit.To);
		}
		for (var i = 0; i < rows.Count; i++)
		{
			var made = Make(rows[i]);
			if (items[i].Title != made.Title || items[i].Marks != made.Marks || !Equals(items[i].Ink, made.Ink))
				items[i] = made;
		}
		shownKeys = keys;
	}

	private string Marks(OrderRow row) =>
		(registry.IsFavourite(row.PluginId) ? PluginFavourites.Star + " " : "") + (row.Shown ? "" : PanelOrder.HiddenMark);

	private void Dropped()
	{
		var now = items.Select(i => i.Key).ToList();
		if (PanelOrder.Dragged(shownKeys, now) is not { } drag)
		{
			Dispatcher.Dispatch(Render);
			return;
		}
		Say(registry.MoveRowBefore(natural(), drag.Key, drag.Before));
		Dispatcher.Dispatch(Render);
	}
}
