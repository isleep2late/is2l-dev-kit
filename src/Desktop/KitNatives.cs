using System;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Isleep2late.Files.Services.Plugins;

namespace Isleep2late.Files.Desktop;

public static class KitNatives
{
	public const string Slider = "kit.slider";

	public static IPanelNatives Own { get; } = new PanelNatives().With(Slider, () =>
	{
		var value = new TextBlock { Text = "50", Width = 34, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right };
		var slider = new Slider { Minimum = 0, Maximum = 100, Value = 50, MinWidth = 160 };
		slider.PropertyChanged += (_, e) =>
		{
			if (e.Property == RangeBase.ValueProperty)
				value.Text = ((int) Math.Round(slider.Value)).ToString(CultureInfo.InvariantCulture);
		};
		var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
		grid.Children.Add(slider);
		Grid.SetColumn(value, 1);
		grid.Children.Add(value);
		return grid;
	});
}
