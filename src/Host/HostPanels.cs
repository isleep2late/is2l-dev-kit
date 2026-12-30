using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Is2l.Host;

public static class HostPanels
{
	public const int Contract = 1;

	public const string Capability = "panel/1";

	public const string Later = "panel/1.1";

	public const string Wider = "panel/1.2";

	public const int Closed = -1;

	public const string OwnSurface = "panel";

	public static string SlotOf(string row) => "host.panel." + row;
}

public interface IPanelProvider
{
	int Contract { get; }

	IPanelScreen? Open(string surface, IPanelParts parts);
}

public interface IPanelParts
{
	string Head { get; }

	IPanelAsk Ask { get; }

	T? Port<T>() where T : class;

	bool Has(string feature);

	void Changed();

	void ScrollTo(string id)
	{
	}

	string? Argument => null;

	Task<string?> Open(string surface, string title, string? argument = null) => Task.FromResult<string?>(null);

	void Close(string? result = null)
	{
	}

	bool HasSecret(string name) => false;

	bool HasNative(string name) => false;
}

public interface IPanelScreen : IDisposable
{
	IReadOnlyList<PanelNode> View();

	Task ActAsync(PanelAct act, CancellationToken token);

	Task<bool> MayClose(CancellationToken token) => Task.FromResult(true);

	void Shown(bool shown)
	{
	}
}

public enum PanelActKind
{
	Press,
	Toggle,
	Commit,
	Choose,
	Edit,
	Open,
	Down,
	Up,
}

public enum PanelInput
{
	Text,
	Number,
	Hex,
	Url,
}

public sealed record PanelAct(string Id, PanelActKind Kind)
{
	public bool On { get; init; }

	public string? Text { get; init; }

	public int Index { get; init; } = -1;

	public long At { get; init; }
}

public enum PanelNodeKind
{
	Group,
	Card,
	Row,
	Wrap,
	Heading,
	Text,
	Switch,
	Check,
	Button,
	Picker,
	Entry,
	Progress,
	Fold,
	List,
	Table,
	Panes,
	Picture,
	Secret,
	Hold,
	Native,
}

public enum PanelInk
{
	Text,
	Dim,
	Head,
	Accent,
	Good,
	Warn,
}

public enum PanelTextSize
{
	Tiny,
	Small,
	Body,
	Title,
	Large,
}

public enum PanelRole
{
	Plain,
	Primary,
	Positive,
	Danger,
}

public enum PanelTone
{
	Plain,
	Accent,
	Good,
	Warn,
	Danger,
}

public sealed record PanelCell(string Text)
{
	public PanelInk Ink { get; init; }

	public bool Bold { get; init; }
}

public sealed record PanelLine(string Id, IReadOnlyList<PanelCell> Cells)
{
	public PanelLine(string id, string text) : this(id, [new PanelCell(text)])
	{
	}
}

public sealed record PanelColumn(string Text)
{
	public double Weight { get; init; }

	public bool AtEnd { get; init; }
}

public sealed record PanelNode(string Id, PanelNodeKind Kind)
{
	public string Text { get; init; } = "";

	public string? Tip { get; init; }

	public PanelInk Ink { get; init; }

	public PanelTextSize Size { get; init; }

	public PanelRole Role { get; init; }

	public bool Bold { get; init; }

	public bool Selectable { get; init; }

	public bool Enabled { get; init; } = true;

	public bool Overlaps { get; init; }

	public bool On { get; init; }

	public int Index { get; init; } = -1;

	public double? Part { get; init; }

	public string? Value { get; init; }

	public string? Hint { get; init; }

	public int Revision { get; init; }

	public double Weight { get; init; }

	public bool Landmark { get; init; }

	public bool Mono { get; init; }

	public double MinWidth { get; init; }

	public PanelInput Input { get; init; }

	public int MaxLength { get; init; }

	public double? Min { get; init; }

	public double? Max { get; init; }

	public double? Step { get; init; }

	public int Lines { get; init; }

	public int? LiveAfter { get; init; }

	public bool Search { get; init; }

	public bool FillOnOpen { get; init; }

	public bool Follow { get; init; }

	public double Width { get; init; }

	public double Height { get; init; }

	public PanelTone Tone { get; init; }

	public bool Chosen { get; init; }

	public bool Framed { get; init; }

	public string? Subtitle { get; init; }

	public IReadOnlyList<PanelLine> Rows { get; init; } = [];

	public IReadOnlyList<PanelColumn> Columns { get; init; } = [];

	public IReadOnlyList<string> Choices { get; init; } = [];

	public IReadOnlyList<PanelNode> Children { get; init; } = [];
}

public interface IPanelFile
{
	string Name { get; }

	long? Length { get; }

	Task<Stream> OpenAsync(CancellationToken token);

	string? LocalPath => null;

	bool CanWrite => false;

	async Task<Stream> OpenSeekableAsync(CancellationToken token)
	{
		var stream = await OpenAsync(token);
		if (stream.CanSeek)
			return stream;
		await using (stream)
		{
			var held = new MemoryStream();
			await stream.CopyToAsync(held, token);
			held.Position = 0;
			return held;
		}
	}

	Task<bool> WriteAsync(Func<Stream, CancellationToken, Task> write, CancellationToken token) => Task.FromResult(false);
}

public interface IPanelAsk
{
	Task<bool> Confirm(string title, string text, string yes, string no);

	Task<string?> Prompt(string title, string text, string initial);

	Task<IReadOnlyList<IPanelFile>> PickFiles(string title, IReadOnlyList<string> patterns, bool many);

	Task<string?> PickFolder(string title);

	void Status(string line);

	Task<int> Choose(string title, string text, IReadOnlyList<string> options) => Task.FromResult(HostPanels.Closed);

	Task Tell(string title, string text)
	{
		Status(text);
		return Task.CompletedTask;
	}

	Task<bool> Copy(string text) => Task.FromResult(false);

	Task<string?> SaveFile(string title, string name, Func<Stream, CancellationToken, Task> write) => Task.FromResult<string?>(null);

	Task<bool> OpenLink(string address) => Task.FromResult(false);

	Task<bool> OpenFolder(string path) => Task.FromResult(false);
}
