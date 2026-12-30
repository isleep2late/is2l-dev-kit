using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Is2l.Host;

namespace Is2lExamples.DescribedPanel;

public sealed class WiderProvider(string dataFolder) : IPanelProvider
{
	public const string NoteSurface = "note";

	public int Contract => HostPanels.Contract;

	internal string? Left { get; set; }

	public IPanelScreen? Open(string surface, IPanelParts parts) => surface switch
	{
		HostPanels.OwnSurface => new WiderScreen(parts, dataFolder, this),
		NoteSurface => new NoteScreen(parts),
		_ => null,
	};
}

public sealed class WiderScreen : IPanelScreen
{
	public const string KeyName = "example.key";
	public const string Slider = "kit.slider";

	private static readonly string[] Tones = ["Plain", "Accent", "Good", "Warn", "Danger"];
	private static readonly string[] Speeds = ["Slow", "Middle", "Fast"];
	private static readonly string[] Lines = ["First", "Second", "Third"];

	private readonly IPanelParts parts;
	private readonly string dataFolder;
	private readonly WiderProvider? from;
	private readonly Timer clock;
	private int ticks;
	private int shown;
	private int hidden;
	private bool onScreen;
	private bool refresh = true;
	private string name = "";
	private string answer = "Nothing was asked yet.";
	private string note = "No note was opened yet.";
	private int tone = 3;
	private int speed = 1;
	private int line = 1;
	private bool known;
	private string pressed = "Nothing was pressed yet.";
	private int downs;
	private int ups;
	private long heldAt;
	private double heldFor;
	private int made;
	private string? late;
	private int keyTold;
	private IPanelFile? file;
	private string fileSaid = "No file was picked yet.";

	public WiderScreen(IPanelParts parts, string dataFolder, WiderProvider? from = null)
	{
		this.parts = parts;
		this.dataFolder = dataFolder;
		this.from = from;
		clock = new Timer(_ =>
		{
			if (!refresh || !onScreen)
				return;
			ticks++;
			parts.Changed();
		}, null, 250, 250);
	}

	private static PanelNode Mark(string id, string text) => new(id, PanelNodeKind.Heading) { Text = text, Landmark = true, Size = PanelTextSize.Title };

	private static PanelNode Say(string id, string text) => new(id, PanelNodeKind.Text) { Text = text, Ink = PanelInk.Dim, Size = PanelTextSize.Body };

	private static PanelNode Press(string id, string text) => new(id, PanelNodeKind.Button) { Text = text, Size = PanelTextSize.Body };

	private string Held() => heldAt == 0 ? heldFor.ToString("0.0", CultureInfo.InvariantCulture) : Stopwatch.GetElapsedTime(heldAt).TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture);

	public IReadOnlyList<PanelNode> View() =>
	[
		new("title", PanelNodeKind.Heading) { Text = "What panel/1.2 adds", Size = PanelTextSize.Large },
		Say("clock", $"Refreshed {ticks} times. Told that it is shown {shown} times and hidden {hidden} times."),
		new("refresh", PanelNodeKind.Check) { Text = "Refresh four times a second", On = refresh, Size = PanelTextSize.Body },
		Mark("typing", "Typing while the page changes"),
		new("name", PanelNodeKind.Entry) { Value = name, Hint = "Type here while the page refreshes", Size = PanelTextSize.Body },
		Say("name.said", name.Length == 0 ? "Nothing was typed yet." : $"The add-on has: {name}"),
		Mark("asks", "Questions and answers"),
		new("ask", PanelNodeKind.Wrap)
		{
			Children =
			[
				Press("choose", "Choose one of three"),
				Press("tell", "Tell"),
				Press("copy", "Copy a line"),
				Press("save", "Save a file"),
				Press("link", "Open a link"),
				Press("nolink", "Open what is no link"),
				Press("folder", "Show a folder"),
			],
		},
		Say("answer", answer),
		Mark("opens", "A window or page of its own"),
		new("open", PanelNodeKind.Button) { Text = "Open a note", Subtitle = "with what is typed above", Size = PanelTextSize.Body },
		Say("note", note),
		Mark("pictures", "Pictures"),
		new("pics", PanelNodeKind.Wrap)
		{
			Children =
			[
				new("pic.mark", PanelNodeKind.Picture) { Value = "pictures/mark.png", Text = "The mark of the example", Width = 96, Height = 96 },
				new("pic.wide", PanelNodeKind.Picture) { Value = "pictures/mark.png", Text = "The mark, 48 wide", Width = 48 },
				new("pic.dots", PanelNodeKind.Picture) { Value = "pictures/dots.png", Text = "Eight dots, shown large", Width = 96, Height = 96 },
				new("pic.late", PanelNodeKind.Picture) { Value = late ?? "made/none.png", Text = late is null ? "No picture was made yet" : "A picture made by the add-on", Width = 96, Height = 96 },
			],
		},
		Press("make", "Make a picture in a second"),
		Say("made", made == 0 ? "The fourth place waits for a picture." : $"{made} made. The picture is written a second after the press and shown when it is there."),
		Mark("secret", "A secret"),
		new("key", PanelNodeKind.Secret) { Value = KeyName, Text = "A key", Hint = "No key yet. Type one and press Enter.", Size = PanelTextSize.Body },
		Say("key.said", $"{(parts.HasSecret(KeyName) ? "A key is set." : "No key is set.")} The add-on was told {keyTold} times and never saw the text."),
		Mark("looks", "Looks"),
		new("tone", PanelNodeKind.Picker) { Text = "The tone of the card", Choices = Tones, Index = tone, Size = PanelTextSize.Body },
		new("card", PanelNodeKind.Card)
		{
			Tone = (PanelTone) tone,
			Children = [new("card.text", PanelNodeKind.Text) { Text = $"A card with the tone {Tones[tone]}.", Size = PanelTextSize.Body }],
		},
		new("speeds", PanelNodeKind.Row)
		{
			Children = [.. Speeds.Select((s, i) => new PanelNode("speed:" + i, PanelNodeKind.Button) { Text = s, Chosen = i == speed, Weight = 1, Size = PanelTextSize.Body })],
		},
		new("lines", PanelNodeKind.Group)
		{
			Framed = true,
			Children =
			[
				.. Lines.Select((l, i) => new PanelNode("line:" + i, PanelNodeKind.Row)
				{
					Chosen = i == line,
					Children =
					[
						new("line.text:" + i, PanelNodeKind.Text) { Text = $"{l} row", Weight = 1, Size = PanelTextSize.Body },
						new("line.pick:" + i, PanelNodeKind.Button) { Text = i == line ? "Chosen" : "Choose", Enabled = i != line, Size = PanelTextSize.Body },
					],
				}),
			],
		},
		new("work", PanelNodeKind.Progress) { Part = known ? ticks % 40 / 40.0 : null },
		new("known", PanelNodeKind.Check) { Text = "The end is known", On = known, Size = PanelTextSize.Body },
		new("stamp", PanelNodeKind.Button) { Text = "Press", Subtitle = "and see how long ago it was", Size = PanelTextSize.Body },
		Say("pressed", pressed),
		Mark("holds", "A hold button"),
		new("hold", PanelNodeKind.Hold) { Text = "Hold", Subtitle = heldAt == 0 ? "to count the time" : "held", Role = PanelRole.Positive, Size = PanelTextSize.Body },
		Say("hold.said", $"Pressed {downs} times, let go {ups} times, held for {Held()} seconds."),
		Say("hold.left", from?.Left ?? "A page that is closed while the button is held is told the let-go first. Open this page again to read how the last one ended."),
		Mark("files", "A file"),
		new("file", PanelNodeKind.Wrap)
		{
			Children =
			[
				Press("pick", "Pick a text file"),
				new("write", PanelNodeKind.Button) { Text = "Add a line and write it back", Enabled = file is { CanWrite: true }, Size = PanelTextSize.Body },
			],
		},
		Say("file.said", fileSaid),
		Mark("natives", "The app's own control"),
		new("native", PanelNodeKind.Native) { Value = Slider, Text = "This app has no slider of its own, so these words stand in its place.", Ink = PanelInk.Dim, Size = PanelTextSize.Body },
		Say("native.said", parts.HasNative(Slider) ? "The slider above is the app's own control. The panel only says where it stands." : "The app says that it has no control named kit.slider."),
	];

	public void Shown(bool now)
	{
		onScreen = now;
		if (now)
			shown++;
		else
			hidden++;
		if (now)
			parts.Changed();
	}

	public async Task ActAsync(PanelAct act, CancellationToken token)
	{
		switch (act.Id)
		{
			case "refresh":
				refresh = act.On;
				break;
			case "name":
				name = act.Text ?? "";
				break;
			case "choose":
				var choice = await parts.Ask.Choose("Choose one", "Closing this question is an answer of its own.", ["The first", "The second", "The third"]);
				answer = choice == HostPanels.Closed ? "The question was closed without an answer." : $"Answer {choice + 1} was chosen.";
				break;
			case "tell":
				await parts.Ask.Tell("Told", "This message waits until it is closed.");
				answer = "The message was closed.";
				break;
			case "copy":
				answer = await parts.Ask.Copy("A line copied from the example panel") ? "A line was copied." : "Nothing was copied.";
				break;
			case "save":
				var saved = await parts.Ask.SaveFile("Save the example file", "example.txt", (stream, cancel) => stream.WriteAsync(Encoding.UTF8.GetBytes($"Written by the example panel after {ticks} refreshes.\n"), cancel).AsTask());
				answer = saved is null ? "Nothing was saved." : $"Saved: {saved}";
				break;
			case "link":
				answer = await parts.Ask.OpenLink("https://example.org/") ? "The link was opened." : "The link was not opened.";
				break;
			case "nolink":
				answer = await parts.Ask.OpenLink("mailto:someone@example.org") ? "It was opened." : "What is no web address was not opened.";
				break;
			case "folder":
				Directory.CreateDirectory(dataFolder);
				answer = await parts.Ask.OpenFolder(dataFolder) ? "The folder of the add-on was shown." : "The folder was not shown.";
				break;
			case "open":
				note = "The note is open.";
				_ = Noted(parts.Open(WiderProvider.NoteSurface, "A note", name));
				break;
			case "make":
				late = $"made/{++made}.png";
				_ = Made(made);
				break;
			case "key":
				keyTold++;
				break;
			case "tone" when act.Index >= 0 && act.Index < Tones.Length:
				tone = act.Index;
				break;
			case "known":
				known = act.On;
				break;
			case "stamp":
				pressed = $"The press was {Stopwatch.GetElapsedTime(act.At).TotalMilliseconds.ToString("0.000", CultureInfo.InvariantCulture)} ms old when the add-on was told.";
				break;
			case "hold" when act.Kind == PanelActKind.Down:
				downs++;
				heldAt = act.At == 0 ? Stopwatch.GetTimestamp() : act.At;
				break;
			case "hold" when act.Kind == PanelActKind.Up:
				ups++;
				heldFor = heldAt == 0 ? 0 : Stopwatch.GetElapsedTime(heldAt, act.At == 0 ? Stopwatch.GetTimestamp() : act.At).TotalSeconds;
				heldAt = 0;
				break;
			case "pick":
				await Pick(token);
				break;
			case "write" when file is not null:
				await Write(file, token);
				break;
			default:
				if (act.Id.StartsWith("speed:", StringComparison.Ordinal) && int.TryParse(act.Id.AsSpan(6), NumberStyles.None, CultureInfo.InvariantCulture, out var chosen))
					speed = chosen;
				else if (act.Id.StartsWith("line.pick:", StringComparison.Ordinal) && int.TryParse(act.Id.AsSpan(10), NumberStyles.None, CultureInfo.InvariantCulture, out var row))
					line = row;
				break;
		}
	}

	private async Task Made(int turn)
	{
		try
		{
			await Task.Delay(1000);
			Directory.CreateDirectory(Path.Combine(dataFolder, "made"));
			await File.WriteAllBytesAsync(Path.Combine(dataFolder, "made", turn + ".png"), ExamplePictures.Squares(turn));
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
		}
		parts.Changed();
	}

	private async Task Noted(Task<string?> opened)
	{
		try
		{
			note = await opened is { } text ? $"The note was closed with: {text}" : "The note was closed without a text.";
		}
		catch (Exception ex)
		{
			note = $"The note failed ({ex.GetType().Name}).";
		}
		parts.Changed();
	}

	private async Task Pick(CancellationToken token)
	{
		var picked = await parts.Ask.PickFiles("Pick a text file", ["*.txt"], false);
		if (picked.Count == 0)
		{
			fileSaid = "No file was picked.";
			return;
		}
		file = picked[0];
		fileSaid = await Facts(file, token);
	}

	private static async Task<string> Facts(IPanelFile file, CancellationToken token)
	{
		await using var stream = await file.OpenSeekableAsync(token);
		var tail = new byte[(int) Math.Min(24, stream.Length)];
		stream.Seek(-tail.Length, SeekOrigin.End);
		await stream.ReadExactlyAsync(tail, token);
		var end = Encoding.UTF8.GetString(tail).Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal).Trim();
		return $"{file.Name}: {stream.Length} bytes, ends with \"{end}\". {(file.LocalPath is { } path ? "It is at " + path : "It has no path of its own")}, and it {(file.CanWrite ? "can" : "cannot")} be written back.";
	}

	private async Task Write(IPanelFile target, CancellationToken token)
	{
		byte[] before;
		await using (var stream = await target.OpenSeekableAsync(token))
		{
			before = new byte[stream.Length];
			await stream.ReadExactlyAsync(before, token);
		}
		var added = Encoding.UTF8.GetBytes($"A line added by the example panel at refresh {ticks}.\n");
		var written = await target.WriteAsync(async (stream, cancel) =>
		{
			await stream.WriteAsync(before, cancel);
			if (before.Length > 0 && before[^1] != (byte) '\n')
				stream.WriteByte((byte) '\n');
			await stream.WriteAsync(added, cancel);
		}, token);
		fileSaid = written ? "Written back. " + await Facts(target, token) : "The file was not written.";
	}

	public void Dispose()
	{
		clock.Dispose();
		if (from is not null && downs > 0)
			from.Left = $"The page before this one ended with {downs} presses and {ups} let-gos, and its last hold took {heldFor.ToString("0.0", CultureInfo.InvariantCulture)} seconds.";
	}
}

public sealed class NoteScreen(IPanelParts parts) : IPanelScreen
{
	private string text = parts.Argument ?? "";
	private bool asks;
	private int shown;

	public IReadOnlyList<PanelNode> View() =>
	[
		new("title", PanelNodeKind.Heading) { Text = "A note", Size = PanelTextSize.Large },
		new("came", PanelNodeKind.Text) { Text = string.IsNullOrEmpty(parts.Argument) ? "It was opened without a text." : $"It was opened with: {parts.Argument}", Ink = PanelInk.Dim, Size = PanelTextSize.Body },
		new("text", PanelNodeKind.Entry) { Value = text, Hint = "The text to close with", Size = PanelTextSize.Body },
		new("asks", PanelNodeKind.Check) { Text = "Ask before this is closed", On = asks, Size = PanelTextSize.Body },
		new("close", PanelNodeKind.Button) { Text = "Close with the text", Role = PanelRole.Positive, Size = PanelTextSize.Body },
		new("shown", PanelNodeKind.Text) { Text = $"Told that it is shown {shown} times.", Ink = PanelInk.Dim, Size = PanelTextSize.Body },
	];

	public Task ActAsync(PanelAct act, CancellationToken token)
	{
		switch (act.Id)
		{
			case "text":
				text = act.Text ?? "";
				break;
			case "asks":
				asks = act.On;
				break;
			case "close":
				parts.Close(text);
				break;
		}
		return Task.CompletedTask;
	}

	public async Task<bool> MayClose(CancellationToken token) =>
		!asks || await parts.Ask.Choose("Close the note?", "What was typed is not kept.", ["Close it", "Stay"]) == 0;

	public void Shown(bool now)
	{
		if (!now)
			return;
		shown++;
		parts.Changed();
	}

	public void Dispose()
	{
	}
}

internal static class ExamplePictures
{
	private static readonly uint[] Table = [.. Enumerable.Range(0, 256).Select(n =>
	{
		var c = (uint) n;
		for (var k = 0; k < 8; k++)
			c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
		return c;
	})];

	private static void Chunk(Stream to, string kind, byte[] data)
	{
		var head = Encoding.ASCII.GetBytes(kind);
		var crc = 0xFFFFFFFF;
		foreach (var b in head.Concat(data))
			crc = Table[(crc ^ b) & 0xFF] ^ (crc >> 8);
		crc ^= 0xFFFFFFFF;
		to.Write([(byte) (data.Length >> 24), (byte) (data.Length >> 16), (byte) (data.Length >> 8), (byte) data.Length]);
		to.Write(head);
		to.Write(data);
		to.Write([(byte) (crc >> 24), (byte) (crc >> 16), (byte) (crc >> 8), (byte) crc]);
	}

	public static byte[] Squares(int turn)
	{
		const int Side = 48;
		(byte R, byte G, byte B)[] inks = [(0xE4, 0x57, 0x2E), (0xEA, 0xF0, 0xFA), (0xB8, 0x48, 0x2A), (0x9F, 0xB0, 0xC8)];
		using var raw = new MemoryStream();
		using (var packed = new ZLibStream(raw, CompressionLevel.Fastest, true))
			for (var y = 0; y < Side; y++)
			{
				packed.WriteByte(0);
				for (var x = 0; x < Side; x++)
				{
					var (r, g, b) = inks[(x / 12 + y / 12 + turn) % inks.Length];
					packed.Write([r, g, b]);
				}
			}
		using var png = new MemoryStream();
		png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
		Chunk(png, "IHDR", [0, 0, 0, Side, 0, 0, 0, Side, 8, 2, 0, 0, 0]);
		Chunk(png, "IDAT", raw.ToArray());
		Chunk(png, "IEND", []);
		return png.ToArray();
	}
}
