namespace Isleep2late.Files.Views;

public static partial class Ui
{
	public static (View Section, VerticalStackLayout Body) Fold(string title, bool open = true)
	{
		var body = new VerticalStackLayout { Spacing = 4, IsVisible = open };
		var header = new Button
		{
			Text = FoldTitle(title, open),
			FontSize = 12,
			FontAttributes = FontAttributes.Bold,
			TextColor = Accent,
			BackgroundColor = Colors.Transparent,
			HorizontalOptions = LayoutOptions.Fill,
			Padding = new Thickness(4, 0),
			HeightRequest = 40,
			Margin = new Thickness(0, 10, 0, 0),
		};
		header.Clicked += (_, _) =>
		{
			body.IsVisible = !body.IsVisible;
			header.Text = FoldTitle(title, body.IsVisible);
		};
		var card = Card(body);
		card.IsVisible = open;
		body.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == nameof(VisualElement.IsVisible))
				card.IsVisible = body.IsVisible;
		};
		var section = new VerticalStackLayout { Spacing = 2 };
		section.Add(header);
		section.Add(card);
		return (section, body);
	}

	private static string FoldTitle(string title, bool open) => (open ? "▾  " : "▸  ") + title.ToUpperInvariant();

	public static Label Note(string text, Color? color = null) => new()
	{
		Text = text,
		FontSize = 12,
		TextColor = color ?? Muted,
		Margin = new Thickness(4, 0),
		LineBreakMode = LineBreakMode.WordWrap,
	};

	public static Button Small(string text, Color? color = null) => new()
	{
		Text = text,
		FontSize = 12,
		HeightRequest = 36,
		CornerRadius = 8,
		Padding = new Thickness(10, 0),
		BackgroundColor = color ?? SurfaceAlt,
		TextColor = color is null ? Text : Colors.White,
	};
}
