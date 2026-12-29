using System.Globalization;
using Isleep2late.Files.Services.Plugins;

namespace Isleep2late.Files.Views;

public static class KitNatives
{
	public const string Slider = "kit.slider";

	public static IPanelNatives Own { get; } = new PanelNatives().With(Slider, () =>
	{
		var value = new Label { Text = "50", WidthRequest = 34, TextColor = Ui.Text, HorizontalTextAlignment = TextAlignment.End, VerticalTextAlignment = TextAlignment.Center };
		var slider = new Slider { Minimum = 0, Maximum = 100, Value = 50, MinimumTrackColor = Ui.Accent, ThumbColor = Ui.Accent, VerticalOptions = LayoutOptions.Center };
		slider.ValueChanged += (_, e) => value.Text = ((int) Math.Round(e.NewValue)).ToString(CultureInfo.InvariantCulture);
		var grid = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 8 };
		grid.Add(slider, 0);
		grid.Add(value, 1);
		return grid;
	});
}
