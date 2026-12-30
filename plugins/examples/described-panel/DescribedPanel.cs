using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Is2l.Host;
using Isleep2late.Plugins;

namespace Is2lExamples.DescribedPanel;

public sealed class DescribedPanelPlugin : IIs2lPlugin
{
	public void Register(IPluginContext context)
	{
		context.AddPanel(new PanelSpec("described", "Described panel", () => new DescribedProvider()));
		if (context.Has("panel/1.1"))
			AddEveryKind(context);
		if (context.Has("panel/1.2"))
			AddWider(context);
	}

	private static void AddWider(IPluginContext context)
	{
		var wider = new WiderProvider(context.DataFolder);
		context.AddPanel(new PanelSpec("described.wider", "What panel/1.2 adds", () => wider));
	}

	private static void AddEveryKind(IPluginContext context) =>
		context.AddPanel(new PanelSpec("described.kinds", "Every kind of node", () => new EveryKindProvider()));
}

public sealed class DescribedProvider : IPanelProvider
{
	public int Contract => HostPanels.Contract;

	public IPanelScreen? Open(string surface, IPanelParts parts) => surface == HostPanels.OwnSurface ? new DescribedScreen(parts) : null;
}

public sealed class DescribedScreen(IPanelParts parts) : IPanelScreen
{
	private static readonly string[] Sizes = ["Small", "Middle", "Large"];

	private readonly List<string> notes = [];
	private bool on;
	private bool open;
	private int size = 1;
	private int drafts;
	private double? part;

	public IReadOnlyList<PanelNode> View()
	{
		var tree = new List<PanelNode>
		{
			new("title", PanelNodeKind.Heading) { Text = "Described panel", Size = PanelTextSize.Title },
			new("about", PanelNodeKind.Text) { Text = $"The add-on describes this panel and the {parts.Head} app draws it.", Ink = PanelInk.Dim, Size = PanelTextSize.Body },
			new("on", PanelNodeKind.Switch) { Text = "A switch", On = on, Size = PanelTextSize.Body },
			new("size", PanelNodeKind.Picker) { Text = "A size", Choices = Sizes, Index = size, Size = PanelTextSize.Body },
			new("said", PanelNodeKind.Text) { Text = $"The switch is {(on ? "on" : "off")} and the size is {Sizes[size]}.", Size = PanelTextSize.Body },
			new("add", PanelNodeKind.Row)
			{
				Children =
				[
					new("draft", PanelNodeKind.Entry) { Hint = "Type a note and press Enter", Value = "", Revision = drafts, Size = PanelTextSize.Body, Weight = 1 },
					new("pick", PanelNodeKind.Button) { Text = "Name a file", Tip = "Adds the name of a file you pick", Size = PanelTextSize.Body },
				],
			},
		};
		for (var i = 0; i < notes.Count; i++)
			tree.Add(new("note:" + i, PanelNodeKind.Text) { Text = notes[i], Size = PanelTextSize.Body, Selectable = true });
		if (part is { } p)
			tree.Add(new("work", PanelNodeKind.Progress) { Part = p });
		tree.Add(new("buttons", PanelNodeKind.Wrap)
		{
			Children =
			[
				new("count", PanelNodeKind.Button) { Text = "Count to ten", Role = PanelRole.Positive, Enabled = part is null, Size = PanelTextSize.Body },
				new("clear", PanelNodeKind.Button) { Text = "Clear the notes", Enabled = notes.Count > 0, Size = PanelTextSize.Body },
				new("fail", PanelNodeKind.Button) { Text = "Fail on purpose", Role = PanelRole.Danger, Size = PanelTextSize.Body },
			],
		});
		tree.Add(new("more", PanelNodeKind.Fold)
		{
			Text = "What happens when it fails",
			On = open,
			Size = PanelTextSize.Body,
			Children = [new("more.text", PanelNodeKind.Text) { Text = "The reason is shown in this panel, nothing is repeated, and the app keeps running.", Ink = PanelInk.Dim, Size = PanelTextSize.Body }],
		});
		return tree;
	}

	public async Task ActAsync(PanelAct act, CancellationToken token)
	{
		switch (act.Id)
		{
			case "on":
				on = act.On;
				break;
			case "size" when act.Index >= 0 && act.Index < Sizes.Length:
				size = act.Index;
				break;
			case "draft" when !string.IsNullOrWhiteSpace(act.Text):
				notes.Add(act.Text.Trim());
				drafts++;
				break;
			case "pick":
				notes.AddRange((await parts.Ask.PickFiles("Pick a file to name", [], false)).Select(f => f.Name));
				break;
			case "count":
				try
				{
					for (var i = 0; i <= 10; i++)
					{
						part = i / 10.0;
						parts.Changed();
						await Task.Delay(100, token);
					}
				}
				finally
				{
					part = null;
				}
				break;
			case "clear":
				notes.Clear();
				break;
			case "fail":
				throw new InvalidOperationException("the example was asked to fail");
			case "more":
				open = act.On;
				break;
		}
	}

	public void Dispose()
	{
	}
}
