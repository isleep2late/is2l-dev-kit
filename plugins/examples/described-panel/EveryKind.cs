using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Is2l.Host;

namespace Is2lExamples.DescribedPanel;

public sealed class EveryKindProvider : IPanelProvider
{
	public int Contract => HostPanels.Contract;

	public IPanelScreen? Open(string surface, IPanelParts parts) => surface == HostPanels.OwnSurface ? new EveryKindScreen(parts) : null;
}

public sealed class EveryKindScreen : IPanelScreen
{
	private static readonly string[] Colors = ["Amber", "Blue", "Coral", "Dark green", "Green", "Light blue", "Olive", "Pink", "Red", "Violet"];

	private readonly IPanelParts parts;
	private readonly Timer clock;
	private readonly DateTime since = DateTime.UtcNow;
	private readonly List<string> log = ["The page was opened."];
	private readonly List<string> names = [];
	private IReadOnlyList<string> found = [];
	private string? place = "Harbour";
	private string color = "Green";
	private string address = "1F40";
	private string link = "https://example.org/";
	private string story = "";
	private string live = "";
	private string? taken;
	private string? ticket;
	private readonly List<string> tickets = [];
	private int printed;
	private string runs = "";
	private string drafted = "";
	private string? row;
	private double amount = 5;
	private int revision;
	private int layout;
	private int ticks;
	private bool allowed = true;
	private bool follow = true;
	private bool refresh = true;
	private bool late;

	public EveryKindScreen(IPanelParts parts)
	{
		this.parts = parts;
		clock = new Timer(_ =>
		{
			if (!refresh)
				return;
			ticks++;
			parts.Changed();
		}, null, 250, 250);
	}

	private static PanelNode Mark(string id, string text) => new(id, PanelNodeKind.Heading) { Text = text, Landmark = true, Size = PanelTextSize.Title };

	private static PanelNode Say(string id, string text) => new(id, PanelNodeKind.Text) { Text = text, Ink = PanelInk.Dim, Size = PanelTextSize.Body };

	private IReadOnlyList<string> Tickets()
	{
		for (; printed < ticks / 8 + 20; printed++)
			tickets.Insert(0, "Ticket " + printed);
		if (tickets.Count > 20)
			tickets.RemoveRange(20, tickets.Count - 20);
		return tickets;
	}

	public IReadOnlyList<PanelNode> View() =>
	[
		new("title", PanelNodeKind.Heading) { Text = "Every kind of node", Size = PanelTextSize.Large },
		Say("clock", $"Refreshed {ticks} times, {(DateTime.UtcNow - since).TotalSeconds.ToString("0", CultureInfo.InvariantCulture)} seconds open."),
		new("jumps", PanelNodeKind.Wrap)
		{
			Children =
			[
				new("refresh", PanelNodeKind.Check) { Text = "Refresh four times a second", On = refresh, Size = PanelTextSize.Body },
				new("to.rows", PanelNodeKind.Button) { Text = "Go to the table", Size = PanelTextSize.Body, MinWidth = 140 },
				new("to.end", PanelNodeKind.Button) { Text = "Go to the end", Size = PanelTextSize.Body, MinWidth = 140 },
			],
		},
		new("panes", PanelNodeKind.Panes)
		{
			Children =
			[
				new("left", PanelNodeKind.Card) { MinWidth = 380, Children = Fields() },
				new("right", PanelNodeKind.Card) { Weight = 1, MinWidth = 320, Children = Lists() },
			],
		},
		Mark("end", "The end"),
		Say("end.text", "This is the last line of the page."),
	];

	private IReadOnlyList<PanelNode> Fields() =>
	[
		Mark("entries", "Entries"),
		new("name.row", PanelNodeKind.Row)
		{
			Children =
			[
				new("name", PanelNodeKind.Entry) { Hint = "A name, at most 24 letters", Value = "", Revision = revision, MaxLength = 24, Size = PanelTextSize.Body, Weight = 1 },
				new("add", PanelNodeKind.Button) { Text = "Add", Role = PanelRole.Positive, Size = PanelTextSize.Body },
			],
		},
		Say("names", names.Count == 0 ? "No names yet." : $"{names.Count} names, the last is {names[^1]}."),
		new("amount", PanelNodeKind.Entry) { Input = PanelInput.Number, Min = 0, Max = 99, Step = 1, Value = amount.ToString(CultureInfo.InvariantCulture), Size = PanelTextSize.Body },
		new("address", PanelNodeKind.Entry) { Input = PanelInput.Hex, MaxLength = 8, Mono = true, Value = address, Size = PanelTextSize.Body },
		new("link", PanelNodeKind.Entry) { Input = PanelInput.Url, Value = link, Size = PanelTextSize.Body },
		new("live", PanelNodeKind.Entry) { Hint = "Told while you type", LiveAfter = 300, Value = "", Size = PanelTextSize.Body },
		Say("live.text", live.Length == 0 ? "Nothing typed." : $"{live.Length} letters so far."),
		new("late", PanelNodeKind.Check) { Text = "Answer to typing a second late", On = late, Size = PanelTextSize.Body },
		.. live.Length % 2 == 1 ? [Say("live.odd", "This line is only here while the number of letters is odd.")] : Array.Empty<PanelNode>(),
		new("take", PanelNodeKind.Button) { Text = "Take what is typed", Size = PanelTextSize.Body },
		new("run", PanelNodeKind.Wrap)
		{
			Children =
			[
				new("start", PanelNodeKind.Button) { Text = "Start with it", Role = PanelRole.Positive, Size = PanelTextSize.Body },
				new("stop", PanelNodeKind.Button) { Text = "Stop", Overlaps = true, Size = PanelTextSize.Body },
			],
		},
		Say("run.text", runs.Length == 0 ? "Stopped." : $"Running with {runs}."),
		Say("take.text", taken is null ? "Nothing taken." : $"Taken: {taken}."),
		new("story", PanelNodeKind.Entry) { Hint = "Several lines", Lines = 4, Value = story, Size = PanelTextSize.Body },
		Mark("pickers", "Pickers"),
		new("layout", PanelNodeKind.Picker) { Text = "A layout", Choices = ["Plain", "Wide", "Tall"], Index = layout, Size = PanelTextSize.Body },
		new("color", PanelNodeKind.Picker) { Text = "A colour", Choices = Colors, Value = color, Search = true, Size = PanelTextSize.Body },
		new("ticket", PanelNodeKind.Picker) { Text = "A ticket, a new one every two seconds", Choices = Tickets(), Value = ticket, Search = true, Hint = "A ticket", Size = PanelTextSize.Body },
		new("place", PanelNodeKind.Picker) { Text = "A place", Choices = found, Value = place, FillOnOpen = true, Hint = "Looking for places…", Size = PanelTextSize.Body },
		Mark("group", "A group that can be disabled"),
		new("allowed", PanelNodeKind.Switch) { Text = "Allow the controls below", On = allowed, Size = PanelTextSize.Body },
		new("inside", PanelNodeKind.Group)
		{
			Enabled = allowed,
			Children =
			[
				new("inside.entry", PanelNodeKind.Entry) { Hint = "Inside the group", Size = PanelTextSize.Body },
				new("inside.press", PanelNodeKind.Button) { Text = "A button with so many words that they need more than one line on a narrow screen, and are all shown", Size = PanelTextSize.Body },
			],
		},
	];

	private IReadOnlyList<PanelNode> Lists() =>
	[
		Mark("rows", "A table"),
		new("table", PanelNodeKind.Table)
		{
			Text = "A table of ten colours",
			Selectable = true,
			Value = row,
			Lines = 6,
			Size = PanelTextSize.Body,
			Columns = [new("Colour") { Weight = 2 }, new("Letters") { AtEnd = true }, new("State") { Weight = 1 }],
			Rows = Colors.Select((c, i) => new PanelLine(c, [new PanelCell(c) { Bold = c == color }, new PanelCell(c.Length.ToString(CultureInfo.InvariantCulture)) { Ink = PanelInk.Dim }, i % 3 == ticks / 4 % 3 ? new PanelCell("busy") { Ink = PanelInk.Warn } : new PanelCell("ready") { Ink = PanelInk.Good }])).ToList(),
		},
		Say("table.text", row is null ? "Choose a row." : $"{row} is chosen."),
		Mark("log", "A list that follows its end"),
		new("lines", PanelNodeKind.List) { Text = "The log", Hint = "Nothing yet.", Follow = follow, Lines = 8, Mono = true, Size = PanelTextSize.Small, Rows = log.Select((line, i) => new PanelLine("log" + i, line)).ToList() },
		new("follow", PanelNodeKind.Check) { Text = "Follow the end", On = follow, Size = PanelTextSize.Body },
		Mark("texts", "Text"),
		new("mono", PanelNodeKind.Text) { Text = "0000  49 53 32 4C\n0004  00 01 02 03", Mono = true, Selectable = true, Size = PanelTextSize.Body },
		Say("mono.text", "The two lines above can be selected and copied."),
	];

	private void Note(string line)
	{
		log.Add($"{log.Count:000} {line}");
		if (log.Count > 400)
			log.RemoveRange(0, 100);
	}

	public async Task ActAsync(PanelAct act, CancellationToken token)
	{
		switch (act.Id)
		{
			case "name":
				drafted = act.Text ?? "";
				break;
			case "add" when drafted.Trim() is { Length: > 0 } name:
				names.Add(name);
				Note("added " + name);
				drafted = "";
				revision++;
				break;
			case "amount" when double.TryParse(act.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var next):
				amount = next;
				break;
			case "address":
				address = act.Text ?? "";
				break;
			case "link":
				link = act.Text ?? "";
				break;
			case "live":
				if (act.Kind == PanelActKind.Edit && late)
					await Task.Delay(1000, token);
				live = act.Text ?? "";
				break;
			case "late":
				late = act.On;
				break;
			case "take":
				taken = live;
				break;
			case "start":
				runs = live.Length == 0 ? "nothing" : live;
				break;
			case "stop":
				runs = "";
				break;
			case "ticket":
				ticket = act.Text;
				break;
			case "story":
				story = act.Text ?? "";
				break;
			case "layout":
				layout = act.Index;
				break;
			case "color":
				color = act.Text ?? color;
				break;
			case "place" when act.Kind == PanelActKind.Open:
				await Task.Delay(400, token);
				found = ["Bridge", "Harbour", "Market", "Station"];
				break;
			case "place":
				place = act.Text;
				break;
			case "table":
				row = act.Text;
				break;
			case "allowed":
				allowed = act.On;
				break;
			case "follow":
				follow = act.On;
				break;
			case "refresh":
				refresh = act.On;
				break;
			case "to.rows":
				parts.ScrollTo("rows");
				break;
			case "to.end":
				parts.ScrollTo("end");
				break;
		}
		if (act.Kind is not PanelActKind.Edit)
			Note($"{act.Kind} {act.Id} {act.Text}".TrimEnd());
	}

	public void Dispose() => clock.Dispose();
}
