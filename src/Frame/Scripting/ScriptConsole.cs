using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Isleep2late.Plugins;
using Permissions = Isleep2late.Plugins.Permissions;

namespace Isleep2late.Files.Services.Scripting;

public sealed record ScriptEntry(string Id, string Title, string Source, string Path, IReadOnlyList<string> Permissions);

public sealed class ScriptConsole : IScriptUi, IDisposable
{
	public const int MaxLines = 2000;

	public static readonly IReadOnlyList<string> ConsolePermissions =
		[Permissions.DocumentsRead, Permissions.MemoryRead, Permissions.InputInject, Permissions.Debug];

	private readonly List<string> lines = [];
	private readonly Dictionary<string, ScriptRuntime> running = new(StringComparer.Ordinal);
	private readonly object sync = new();
	private readonly IScriptUi? dialogs;
	private Func<IScriptUi, IScriptHost>? hostFactory;
	private ScriptRuntime? immediate;

	public ScriptConsole(IScriptUi? dialogs = null) => this.dialogs = dialogs;

	public static ScriptConsole Shared { get; } = new();

	public Func<IEnumerable<ScriptEntry>>? Catalog { get; set; }

	public IScriptUi? Dialogs { get; set; }

	public event Action? Changed;

	public IReadOnlyList<string> Lines
	{
		get
		{
			lock (sync)
				return lines.ToList();
		}
	}

	public IReadOnlyList<string> Running
	{
		get
		{
			lock (sync)
				return running.Keys.ToList();
		}
	}

	public void Attach(Func<IScriptUi, IScriptHost> factory)
	{
		hostFactory = factory;
		immediate?.Dispose();
		immediate = null;
	}

	public static Func<IScriptUi, IScriptHost>? DefaultHostFactory { get; set; }

	private IScriptHost Host() => (hostFactory ?? DefaultHostFactory ?? (ui => new ScriptHost(ui)))(this);

	public void Log(string scriptId, string line)
	{
		lock (sync)
		{
			foreach (var part in line.Split('\n'))
				lines.Add(scriptId == "console" ? part : $"[{scriptId}] {part}");
			if (lines.Count > MaxLines)
				lines.RemoveRange(0, lines.Count - MaxLines);
		}
		Changed?.Invoke();
	}

	public void Clear()
	{
		lock (sync)
			lines.Clear();
		Changed?.Invoke();
	}

	public Task<string?> PromptAsync(string title, string message, string? initial, CancellationToken cancellationToken) =>
		(Dialogs ?? dialogs) is { } d ? d.PromptAsync(title, message, initial, cancellationToken) : Task.FromResult(initial);

	public Task<bool> ConfirmAsync(string title, string message, CancellationToken cancellationToken) =>
		(Dialogs ?? dialogs) is { } d ? d.ConfirmAsync(title, message, cancellationToken) : Task.FromResult(false);

	public Task<int> ChooseAsync(string title, IReadOnlyList<string> options, CancellationToken cancellationToken) =>
		(Dialogs ?? dialogs) is { } d ? d.ChooseAsync(title, options, cancellationToken) : Task.FromResult(-1);

	public IReadOnlyList<ScriptEntry> Scripts() => (Catalog?.Invoke() ?? []).ToList();

	public async Task SubmitAsync(string? input, CancellationToken cancellationToken = default)
	{
		var text = (input ?? "").Trim();
		if (text.Length == 0)
			return;
		Log("console", "> " + text);
		var (json, error) = Translate(text);
		if (error is not null)
		{
			Log("console", error);
			return;
		}
		if (json is null)
			return;
		var (program, parseError) = ScriptProgram.Parse(json, "console", ConsolePermissions);
		if (program is null)
		{
			Log("console", parseError ?? "The step could not be read.");
			return;
		}
		program = program with { Permissions = ConsolePermissions };
		if (immediate is null)
			immediate = new ScriptRuntime(program, Host());
		var run = new ScriptRuntime(program, Host());
		foreach (var (k, v) in immediate.Vars)
			if (!k.StartsWith("doc.", StringComparison.Ordinal))
				SetVar(run, k, v);
		await run.RunMainAsync(cancellationToken).ConfigureAwait(false);
		immediate.Dispose();
		immediate = run;
	}

	private static void SetVar(ScriptRuntime run, string name, object value) =>
		((Dictionary<string, object>) run.Vars)[name] = value;

	private (string? Json, string? Error) Translate(string text)
	{
		if (text[0] is '{' or '[')
			return (text[0] == '{' ? $"[{text}]" : text, null);
		var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		string Arg(int i) => i < words.Length ? words[i] : throw new FormatException("missing argument");
		try
		{
			switch (words[0].ToLowerInvariant())
			{
				case "help":
					Log("console", "Commands: info, docs, read <offset> [length], find <hex>, findtext <text>, mem <address> [length], regs, press <button>[+button] [frames], scripts, run <id>, stop <id>, clear. Or type a JSON step, e.g. {\"doc.read\":{\"offset\":\"0x100\",\"length\":32}}. Reference: docs/plugin-api/script-1.md.");
					return (null, null);
				case "clear":
					Clear();
					return (null, null);
				case "info":
					return ("[{\"doc.info\":1}]", null);
				case "docs":
					return ("[{\"doc.list\":1}]", null);
				case "read":
					return (Steps(new { @doc_read = new { offset = Arg(1), length = words.Length > 2 ? words[2] : "64" } }), null);
				case "find":
					return (Steps(new { @doc_find = string.Concat(words.Skip(1)) }), null);
				case "findtext":
					return (Steps(new { @doc_find = new { text = text[(text.IndexOf(' ') + 1)..] } }), null);
				case "mem":
					return (Steps(new { @mem_read = new { address = Arg(1), length = words.Length > 2 ? words[2] : "16" } }), null);
				case "regs":
					return ("[{\"debug.regs\":1}]", null);
				case "press":
					return (Steps(new { press = Arg(1), frames = words.Length > 2 ? words[2] : "2" }), null);
				case "scripts":
					foreach (var s in Scripts())
						Log("console", $"{s.Id}  {s.Title}  ({s.Source}; {(s.Permissions.Count == 0 ? "no permissions" : string.Join(", ", s.Permissions))})");
					if (Scripts().Count == 0)
						Log("console", "No scripts are installed. Plug-ins add them under contributes.scripts.");
					return (null, null);
				case "run":
					_ = StartAsync(Arg(1));
					return (null, null);
				case "stop":
					return (null, Stop(Arg(1)));
				default:
					return (null, $"'{words[0]}' is not a command. Type help.");
			}
		}
		catch (FormatException ex)
		{
			return (null, ex.Message);
		}
	}

	private static string Steps(object step) =>
		"[" + JsonSerializer.Serialize(step).Replace("\"doc_read\"", "\"doc.read\"").Replace("\"doc_find\"", "\"doc.find\"").Replace("\"mem_read\"", "\"mem.read\"") + "]";

	public async Task<bool> StartAsync(string id, CancellationToken cancellationToken = default)
	{
		var entry = Scripts().FirstOrDefault(s => s.Id == id);
		if (entry is null)
		{
			Log("console", $"No script is named '{id}'. Type scripts.");
			return false;
		}
		string json;
		try
		{
			json = await File.ReadAllTextAsync(entry.Path, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			Log("console", $"{id}: {ex.Message}");
			return false;
		}
		return await StartAsync(json, entry.Source, entry.Permissions, cancellationToken).ConfigureAwait(false);
	}

	public async Task<bool> StartAsync(string json, string source, IReadOnlyList<string> granted, CancellationToken cancellationToken = default)
	{
		var (program, error) = ScriptProgram.Parse(json, source, granted);
		if (program is null)
		{
			Log("console", $"{source}: {error}");
			return false;
		}
		Stop(program.Id);
		var runtime = new ScriptRuntime(program, Host());
		runtime.Ended += why => Log(program.Id, why);
		lock (sync)
			running[program.Id] = runtime;
		Log(program.Id, $"started ({(program.Permissions.Count == 0 ? "no permissions" : string.Join(", ", program.Permissions))})");
		runtime.Bind();
		var ok = await runtime.RunMainAsync(cancellationToken).ConfigureAwait(false);
		if (!runtime.Listening)
		{
			lock (sync)
				running.Remove(program.Id);
			runtime.Dispose();
			Log(program.Id, ok ? "finished" : "ended with an error");
		}
		Changed?.Invoke();
		return ok;
	}

	public string Stop(string id)
	{
		ScriptRuntime? runtime;
		lock (sync)
		{
			if (!running.Remove(id, out runtime))
				return $"'{id}' is not running.";
		}
		runtime.Stop("stopped");
		runtime.Dispose();
		Changed?.Invoke();
		return $"'{id}' stopped.";
	}

	public void Dispose()
	{
		foreach (var id in Running)
			Stop(id);
		immediate?.Dispose();
	}
}
