using System;
using Avalonia.Controls;
using Avalonia.Layout;
using Isleep2late.Plugins;

namespace Is2lExamples.HelloPanel;

public sealed class HelloPlugin : IIs2lPlugin
{
	public void Register(IPluginContext context)
	{
		context.AddPanel(new PanelSpec("hello", "Hello plug-in", () => Build(context)));
		context.Log($"registered on {context.Head}, frame {context.FrameVersion}, API {context.ApiVersion}");
	}

	private static Control Build(IPluginContext context)
	{
		var stack = new StackPanel { Spacing = 8, Margin = new Avalonia.Thickness(16) };
		stack.Children.Add(new TextBlock { Text = "Hello from a plug-in", FontSize = 18 });
		stack.Children.Add(new TextBlock { Text = $"This tab came from {context.PluginId}, loaded by frame {context.FrameVersion} (plug-in API {context.ApiVersion}) on the {context.Head} head.", TextWrapping = Avalonia.Media.TextWrapping.Wrap });
		stack.Children.Add(new TextBlock { Text = $"Its own files are in {context.PluginFolder}; it may write to {context.DataFolder}.", TextWrapping = Avalonia.Media.TextWrapping.Wrap });
		var answer = new TextBlock { Text = "Nothing is open in the host.", TextWrapping = Avalonia.Media.TextWrapping.Wrap };
		var button = new Button { Content = "Read what the host has open", HorizontalAlignment = HorizontalAlignment.Left };
		button.Click += async (_, _) =>
		{
			var opened = context.Game;
			if (opened is null)
			{
				answer.Text = "Nothing is open in the host.";
				return;
			}
			var bytes = await context.ReadMemoryAsync(0, 4);
			answer.Text = $"{opened.Title} ({opened.System}); first bytes: {(bytes is null ? "not readable" : Convert.ToHexString(bytes))}";
		};
		stack.Children.Add(button);
		stack.Children.Add(answer);
		return stack;
	}
}
