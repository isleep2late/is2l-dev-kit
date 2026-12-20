using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Isleep2late.Plugins;
using Permissions = Isleep2late.Plugins.Permissions;

namespace Isleep2late.Files.Services.Scripting;

public sealed class ScriptStopped(string message) : Exception(message);

public sealed partial class ScriptRuntime : IDisposable
{
	public const int StepBudget = 200_000;

	public const int MaxRead = 1 << 20;

	public const int MaxMemoryRead = 4096;

	public const int MaxLoop = 100_000;

	public const int FrameEvery = 1;

	public static readonly TimeSpan RunLimit = TimeSpan.FromSeconds(30);

	private readonly ScriptProgram program;
	private readonly IScriptHost host;
	private readonly Dictionary<string, object> vars = new(StringComparer.Ordinal);
	private readonly List<Action> unbind = [];
	private readonly SemaphoreSlim gate = new(1, 1);
	private readonly CancellationTokenSource life = new();
	private IDocument? current;
	private int steps;
	private bool readOnlyEvent;
	private int frameBusy;

	public ScriptRuntime(ScriptProgram program, IScriptHost host)
	{
		this.program = program ?? throw new ArgumentNullException(nameof(program));
		this.host = host ?? throw new ArgumentNullException(nameof(host));
		foreach (var (k, v) in program.Vars)
			vars[k] = v;
	}

	public ScriptProgram Program => program;

	public bool Listening => unbind.Count > 0;

	public IReadOnlyDictionary<string, object> Vars => vars;

	public event Action<string>? Ended;

	public bool Granted(string permission) => program.Permissions.Contains(permission, StringComparer.Ordinal);

	public async Task<bool> RunMainAsync(CancellationToken cancellationToken = default)
	{
		if (!program.HasMain)
			return true;
		return await RunHandlerAsync("main", program.Main, null, false, cancellationToken).ConfigureAwait(false);
	}

	public void Bind()
	{
		Unbind();
		var docs = host.Documents;
		if (docs is not null && program.Handlers.ContainsKey(ScriptEvents.DocumentOpened))
		{
			EventHandler<IDocument> opened = (_, d) => Fire(ScriptEvents.DocumentOpened, d);
			docs.Opened += opened;
			unbind.Add(() => docs.Opened -= opened);
		}
		if (docs is not null && program.Handlers.ContainsKey(ScriptEvents.DocumentChanged))
		{
			var watched = new HashSet<IDocument>();
			void Watch(IDocument d)
			{
				if (!watched.Add(d))
					return;
				EventHandler<ByteRange> changed = (_, _) => Fire(ScriptEvents.DocumentChanged, d);
				d.Changed += changed;
				unbind.Add(() => d.Changed -= changed);
			}
			foreach (var d in docs.Open)
				Watch(d);
			EventHandler<IDocument> add = (_, d) => Watch(d);
			docs.Opened += add;
			unbind.Add(() => docs.Opened -= add);
		}
		var core = host.Core;
		if (core is null)
			return;
		if (program.Handlers.ContainsKey(ScriptEvents.GameLoaded))
		{
			EventHandler<PluginGame> loaded = (_, g) =>
			{
				vars["game.system"] = g.System;
				vars["game.title"] = g.Title;
				vars["game.sha1"] = g.Sha1;
				Fire(ScriptEvents.GameLoaded, null);
			};
			core.GameLoaded += loaded;
			unbind.Add(() => core.GameLoaded -= loaded);
		}
		if (program.Handlers.ContainsKey(ScriptEvents.StateLoaded))
		{
			EventHandler state = (_, _) => Fire(ScriptEvents.StateLoaded, null);
			core.StateLoaded += state;
			unbind.Add(() => core.StateLoaded -= state);
		}
		if (program.Handlers.ContainsKey(ScriptEvents.Reset))
		{
			EventHandler reset = (_, _) => Fire(ScriptEvents.Reset, null);
			core.Reset += reset;
			unbind.Add(() => core.Reset -= reset);
		}
		if (program.Handlers.ContainsKey(ScriptEvents.Frame))
		{
			EventHandler<long> frame = (_, n) =>
			{
				if (Interlocked.Exchange(ref frameBusy, 1) == 1)
					return;
				vars["frame"] = n;
				_ = RunHandlerAsync(ScriptEvents.Frame, program.Handlers[ScriptEvents.Frame], null, false, life.Token)
					.ContinueWith(_ => Interlocked.Exchange(ref frameBusy, 0), TaskScheduler.Default);
			};
			if (core.Video is { } video)
			{
				video.FrameReady += frame;
				unbind.Add(() => video.FrameReady -= frame);
			}
			else
			{
				core.FrameTick += frame;
				unbind.Add(() => core.FrameTick -= frame);
			}
		}
	}

	public void Unbind()
	{
		foreach (var u in unbind)
			u();
		unbind.Clear();
	}

	public void Stop(string why)
	{
		Unbind();
		life.Cancel();
		Ended?.Invoke(why);
	}

	public void Dispose()
	{
		Unbind();
		life.Cancel();
		life.Dispose();
		gate.Dispose();
	}

	private void Fire(string name, IDocument? doc)
	{
		if (!program.Handlers.TryGetValue(name, out var handler))
			return;
		var readOnly = name is ScriptEvents.DocumentOpened or ScriptEvents.DocumentChanged;
		_ = RunHandlerAsync(name, handler, doc, readOnly, life.Token);
	}

	private async Task<bool> RunHandlerAsync(string name, JsonElement handler, IDocument? doc, bool readOnly, CancellationToken outer)
	{
		using var linked = CancellationTokenSource.CreateLinkedTokenSource(outer, life.Token);
		linked.CancelAfter(RunLimit);
		var token = linked.Token;
		try
		{
			await gate.WaitAsync(token).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			return false;
		}
		try
		{
			steps = 0;
			readOnlyEvent = readOnly;
			if (doc is not null)
				current = doc;
			current ??= host.Documents?.Open.LastOrDefault();
			if (current is not null)
			{
				vars["doc.name"] = current.DisplayName;
				vars["doc.length"] = current.Bytes.Length;
				vars["doc.format"] = current.FormatId;
			}
			await BlockAsync(handler, token).ConfigureAwait(false);
			return true;
		}
		catch (ScriptStopped stop)
		{
			if (stop.Message.Length > 0)
				Log(stop.Message);
			return true;
		}
		catch (OperationCanceledException)
		{
			Log(life.IsCancellationRequested ? $"{name}: stopped." : $"{name}: stopped after {RunLimit.TotalSeconds:0} s (the run limit).");
			return false;
		}
		catch (Exception ex) when (ex is FormatException or InvalidOperationException or KeyNotFoundException or OverflowException or ArgumentException or UnauthorizedAccessException)
		{
			Log($"{name}: error: {ex.Message}");
			return false;
		}
		finally
		{
			readOnlyEvent = false;
			gate.Release();
		}
	}

	private void Log(string line) => host.Ui.Log(program.Id, line);

	private async Task BlockAsync(JsonElement block, CancellationToken token)
	{
		if (block.ValueKind != JsonValueKind.Array)
			throw new FormatException("A list of steps was expected.");
		foreach (var step in block.EnumerateArray())
			await StepAsync(step, token).ConfigureAwait(false);
	}

	private void Need(string permission)
	{
		if (!Granted(permission))
			throw new UnauthorizedAccessException($"this script was not granted '{permission}'.");
	}

	private IDocument Doc() => current ?? throw new InvalidOperationException("no document is open.");

	private ICoreAccess Core() => host.Core ?? throw new InvalidOperationException("no " + HostInfo.RunningNoun + " is running.");

	private async Task StepAsync(JsonElement step, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		if (++steps > StepBudget)
			throw new InvalidOperationException($"the script ran more than {StepBudget} steps in one run.");
		if (step.ValueKind != JsonValueKind.Object)
			throw new FormatException("Each step is a JSON object.");
		var verb = step.EnumerateObject().First().Name;
		switch (verb)
		{
			case "log":
			case "say":
				Log(Text(step.GetProperty(verb)));
				break;
			case "set":
				vars[Str(step, "set")] = Value(step.GetProperty("value"));
				break;
			case "add":
				vars[Str(step, "add")] = Num(Get(Str(step, "add"))) + Num(Value(step.GetProperty("value")));
				break;
			case "if":
				if (Truth(step.GetProperty("if")))
					await BlockAsync(step.GetProperty("then"), token).ConfigureAwait(false);
				else if (step.TryGetProperty("else", out var otherwise))
					await BlockAsync(otherwise, token).ConfigureAwait(false);
				break;
			case "repeat":
			{
				var n = Num(Value(step.GetProperty("repeat")));
				if (n < 0 || n > MaxLoop)
					throw new ArgumentException($"repeat must be 0..{MaxLoop}.");
				var index = step.TryGetProperty("as", out var a) ? a.GetString() ?? "i" : "i";
				for (long i = 0; i < n; i++)
				{
					vars[index] = i;
					await BlockAsync(step.GetProperty("do"), token).ConfigureAwait(false);
				}
				break;
			}
			case "while":
			{
				var guard = 0;
				while (Truth(step.GetProperty("while")))
				{
					if (++guard > MaxLoop)
						throw new InvalidOperationException($"the while loop ran more than {MaxLoop} times.");
					await BlockAsync(step.GetProperty("do"), token).ConfigureAwait(false);
				}
				break;
			}
			case "stop":
				throw new ScriptStopped(step.GetProperty("stop").ValueKind == JsonValueKind.String ? Text(step.GetProperty("stop")) : "");
			case "wait":
			{
				var frames = Math.Clamp(Num(Value(step.GetProperty("wait"))), 0, 60 * 60);
				await Task.Delay(TimeSpan.FromMilliseconds(frames * 1000.0 / 60.0), token).ConfigureAwait(false);
				break;
			}
			case "prompt":
			{
				var answer = await host.Ui.PromptAsync(program.Title, Text(step.GetProperty("prompt")), step.TryGetProperty("default", out var d) ? Text(d) : null, token).ConfigureAwait(false);
				vars[Into(step)] = answer ?? "";
				break;
			}
			case "confirm":
				vars[Into(step)] = await host.Ui.ConfirmAsync(program.Title, Text(step.GetProperty("confirm")), token).ConfigureAwait(false) ? 1L : 0L;
				break;
			case "choose":
			{
				var options = step.GetProperty("options").EnumerateArray().Select(Text).ToList();
				vars[Into(step)] = (long) await host.Ui.ChooseAsync(Text(step.GetProperty("choose")), options, token).ConfigureAwait(false);
				break;
			}
			case "doc.info":
			{
				var d = Doc();
				Log($"{d.DisplayName}  format {d.FormatId}  {d.Bytes.Length} bytes  sha256 {d.Sha256}{(d.ReadOnly ? "  read-only" : "")}");
				break;
			}
			case "doc.list":
				Need(Permissions.DocumentsRead);
				foreach (var d in host.Documents?.Open ?? [])
					Log($"{d.Id}  {d.DisplayName}  {d.FormatId}  {d.Bytes.Length} bytes");
				break;
			case "doc.select":
			{
				Need(Permissions.DocumentsRead);
				var want = Text(step.GetProperty("doc.select"));
				current = host.Documents?.Open.FirstOrDefault(d => d.Id == want || string.Equals(d.DisplayName, want, StringComparison.OrdinalIgnoreCase))
					?? throw new InvalidOperationException($"no open document is named '{want}'.");
				vars["doc.name"] = current.DisplayName;
				vars["doc.length"] = current.Bytes.Length;
				break;
			}
			case "doc.read":
			{
				Need(Permissions.DocumentsRead);
				var bytes = ReadDoc(step.GetProperty("doc.read"));
				Store(step, bytes);
				break;
			}
			case "doc.find":
			{
				Need(Permissions.DocumentsRead);
				var needle = Pattern(step.GetProperty("doc.find"));
				var start = step.TryGetProperty("from", out var f) ? Num(Value(f)) : 0;
				var hit = Find(Doc().Bytes, needle, start, token);
				vars[Into(step)] = hit;
				if (!step.TryGetProperty("into", out _))
					Log(hit < 0 ? "not found" : $"found at 0x{hit:X}");
				break;
			}
			case "doc.write":
			{
				Need(Permissions.DocumentsWrite);
				if (readOnlyEvent)
					throw new InvalidOperationException("document event handlers are read-only.");
				var d = Doc();
				if (d.ReadOnly)
					throw new InvalidOperationException($"{d.DisplayName} is read-only.");
				var w = step.GetProperty("doc.write");
				var offset = Num(Value(w.GetProperty("offset")));
				var data = Pattern(w.GetProperty("bytes"));
				if (offset < 0 || offset + data.Length > d.Bytes.Length)
					throw new ArgumentException("the write falls outside the document.");
				d.Bytes.Write(offset, data);
				Log($"wrote {data.Length} bytes at 0x{offset:X} (undo with the document's undo)");
				break;
			}
			case "doc.annotate":
			{
				Need(Permissions.DocumentsRead);
				if (readOnlyEvent)
					throw new InvalidOperationException("document event handlers are read-only.");
				var n = step.GetProperty("doc.annotate");
				var kind = Enum.Parse<AnnotationKind>(Str(n, "kind", "Bookmark"), true);
				Doc().Annotations.Add([new Annotation(kind, Num(Value(n.GetProperty("offset"))), n.TryGetProperty("length", out var l) ? Num(Value(l)) : 1, Text(n.GetProperty("text")), "script:" + program.Id)]);
				break;
			}
			case "mem.read":
			{
				Need(Permissions.MemoryRead);
				var r = step.GetProperty("mem.read");
				var address = (ulong) Num(Value(r.GetProperty("address")));
				var length = (int) Math.Clamp(r.TryGetProperty("length", out var len) ? Num(Value(len)) : 1, 1, MaxMemoryRead);
				var bytes = await Core().Memory.ReadAsync(address, length, token).ConfigureAwait(false)
					?? throw new InvalidOperationException($"memory at 0x{address:X} could not be read.");
				Store(step, bytes);
				break;
			}
			case "mem.write":
			{
				Need(Permissions.MemoryWrite);
				var r = step.GetProperty("mem.write");
				var address = (ulong) Num(Value(r.GetProperty("address")));
				var data = Pattern(r.GetProperty("bytes"));
				if (!await Core().Memory.WriteAsync(address, data, token).ConfigureAwait(false))
					throw new InvalidOperationException($"memory at 0x{address:X} could not be written.");
				break;
			}
			case "press":
			{
				Need(Permissions.InputInject);
				var frames = (int) Math.Clamp(step.TryGetProperty("frames", out var fr) ? Num(Value(fr)) : 2, 1, 600);
				foreach (var button in Text(step.GetProperty("press")).Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
					Reply("press", await Core().Input.InjectAsync(button, true, frames, token).ConfigureAwait(false));
				break;
			}
			case "release":
				Need(Permissions.InputInject);
				Reply("release", await Core().Input.InjectAsync(Text(step.GetProperty("release")), false, 1, token).ConfigureAwait(false));
				break;
			case "stick":
			{
				Need(Permissions.InputInject);
				var s = step.GetProperty("stick");
				Reply("stick", await Core().Input.AnalogAsync(Str(s, "stick", "left"), (float) s.GetProperty("x").GetDouble(), (float) s.GetProperty("y").GetDouble(), (int) Math.Clamp(s.TryGetProperty("frames", out var sf) ? Num(Value(sf)) : 2, 1, 600), token).ConfigureAwait(false));
				break;
			}
			case "touch":
			{
				Need(Permissions.InputInject);
				var t = step.GetProperty("touch");
				var screen = (int) (t.TryGetProperty("screen", out var sc) ? Num(Value(sc)) : 1);
				var x = (int) Num(Value(t.GetProperty("x")));
				var y = (int) Num(Value(t.GetProperty("y")));
				Reply("touch", await Core().Input.TouchAsync(screen, x, y, true, token).ConfigureAwait(false));
				await Task.Delay(50, token).ConfigureAwait(false);
				Reply("touch", await Core().Input.TouchAsync(screen, x, y, false, token).ConfigureAwait(false));
				break;
			}
			case DebugVerbs.Regs:
			{
				Need(Permissions.Debug);
				var regs = await Core().Debug.RegsAsync(token).ConfigureAwait(false) ?? throw new InvalidOperationException("the core has no registers to show.");
				foreach (var (k, v) in regs)
					vars["reg." + k] = (long) v;
				Log(string.Join("  ", regs.Select(p => $"{p.Key}={p.Value:X}")));
				break;
			}
			case DebugVerbs.Break:
			{
				Need(Permissions.Debug);
				var b = step.GetProperty(DebugVerbs.Break);
				Reply(verb, await Core().Debug.BreakAsync((ulong) Num(Value(b.GetProperty("address"))), Str(b, "kind", "exec"), token).ConfigureAwait(false));
				break;
			}
			case DebugVerbs.Step:
				Need(Permissions.Debug);
				Reply(verb, await Core().Debug.StepAsync((int) Math.Clamp(Num(Value(step.GetProperty(verb))), 1, 10000), token).ConfigureAwait(false));
				break;
			case DebugVerbs.Watch:
			{
				Need(Permissions.Debug);
				var w = step.GetProperty(verb);
				Reply(verb, await Core().Debug.WatchAsync((ulong) Num(Value(w.GetProperty("address"))), (int) Math.Clamp(w.TryGetProperty("length", out var wl) ? Num(Value(wl)) : 1, 1, 64), Str(w, "rw", "w"), token).ConfigureAwait(false));
				break;
			}
			default:
				if (ViewVerbs.Verbs.Contains(verb))
				{
					if (verb is not (ViewVerbs.Caps or ViewVerbs.Fingerprint or ViewVerbs.Log))
						Need(Permissions.ViewControl);
					var reply = await host.SendVerbAsync(verb, step.GetProperty(verb), token).ConfigureAwait(false);
					Reply(verb, reply);
					if (reply.Result is { } result && step.TryGetProperty("into", out _))
						vars[Into(step)] = result.GetRawText();
					break;
				}
				throw new FormatException($"'{verb}' is not a script step.");
		}
	}

	private void Reply(string verb, VerbReply reply)
	{
		if (!reply.Ok)
			throw new InvalidOperationException($"{verb}: {reply.Status}");
	}

	private byte[] ReadDoc(JsonElement r)
	{
		var buffer = Doc().Bytes;
		var offset = Num(Value(r.GetProperty("offset")));
		var length = (int) Math.Clamp(r.TryGetProperty("length", out var l) ? Num(Value(l)) : 1, 1, MaxRead);
		if (offset < 0 || offset >= buffer.Length)
			throw new ArgumentException($"offset 0x{offset:X} is outside the document ({buffer.Length} bytes).");
		length = (int) Math.Min(length, buffer.Length - offset);
		var bytes = new byte[length];
		var got = buffer.Read(offset, bytes);
		return got == length ? bytes : bytes[..got];
	}

	private void Store(JsonElement step, byte[] bytes)
	{
		var into = step.TryGetProperty("into", out var i) ? i.GetString() : null;
		var width = step.TryGetProperty("as", out var a) ? a.GetString() ?? "hex" : "hex";
		object value = width switch
		{
			"u8" => (long) bytes[0],
			"u16" => (long) BitConverter.ToUInt16(Pad(bytes, 2)),
			"u16be" => (long) (ushort) ((bytes[0] << 8) | Pad(bytes, 2)[1]),
			"u32be" => (long) System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(Pad(bytes, 4)),
			"u32" =>(long) BitConverter.ToUInt32(Pad(bytes, 4)),
			"s32" => (long) BitConverter.ToInt32(Pad(bytes, 4)),
			"ascii" => Encoding.ASCII.GetString(bytes).TrimEnd('\0'),
			_ => Convert.ToHexString(bytes),
		};
		if (into is { Length: > 0 })
			vars[into] = value;
		else
			Log(width == "hex" ? Dump(bytes) : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "");
	}

	private static byte[] Pad(byte[] b, int n) => b.Length >= n ? b : [.. b, .. new byte[n - b.Length]];

	public static string Dump(byte[] bytes)
	{
		var sb = new StringBuilder();
		for (var i = 0; i < bytes.Length; i += 16)
		{
			var row = bytes.AsSpan(i, Math.Min(16, bytes.Length - i));
			sb.Append(CultureInfo.InvariantCulture, $"{i:X6}  {Convert.ToHexString(row).ToLowerInvariant()}  ");
			foreach (var c in row)
				sb.Append(c is >= 0x20 and < 0x7F ? (char) c : '.');
			if (i + 16 < bytes.Length)
				sb.Append('\n');
		}
		return sb.ToString();
	}

	private static long Find(IByteBuffer buffer, byte[] needle, long start, CancellationToken token)
	{
		if (needle.Length == 0)
			return -1;
		const int chunk = 1 << 16;
		var window = new byte[chunk + needle.Length - 1];
		for (var pos = Math.Max(0, start); pos < buffer.Length; pos += chunk)
		{
			token.ThrowIfCancellationRequested();
			var got = buffer.Read(pos, window.AsSpan(0, (int) Math.Min(window.Length, buffer.Length - pos)));
			var at = window.AsSpan(0, got).IndexOf(needle);
			if (at >= 0)
				return pos + at;
		}
		return -1;
	}

	private byte[] Pattern(JsonElement e)
	{
		if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty("text", out var t))
			return Encoding.UTF8.GetBytes(Text(t));
		return ScriptValues.Hex(Text(e));
	}

	private static string Into(JsonElement step) => step.TryGetProperty("into", out var i) ? i.GetString() ?? "result" : "result";

	private static string Str(JsonElement e, string name, string? fallback = null) =>
		e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString()!
		: fallback ?? throw new FormatException($"\"{name}\" was expected.");

	private object Get(string name) => vars.TryGetValue(name, out var v) ? v : 0L;

	private object Value(JsonElement e) => e.ValueKind switch
	{
		JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => ScriptValues.Number(e),
		JsonValueKind.String => Expr(e.GetString() ?? ""),
		_ => throw new FormatException("A value was expected."),
	};

	private object Expr(string text)
	{
		var t = text.Trim();
		if (t.StartsWith('$') && t.Length > 1 && !char.IsAsciiHexDigit(t[1]))
			return Get(t[1..]);
		var m = Binary().Match(t);
		if (m.Success)
		{
			var a = Num(Expr(m.Groups[1].Value));
			var b = Num(Expr(m.Groups[3].Value));
			return m.Groups[2].Value switch
			{
				"+" => a + b, "-" => a - b, "*" => a * b, "/" => b == 0 ? throw new ArgumentException("division by zero.") : a / b,
				"%" => b == 0 ? throw new ArgumentException("division by zero.") : a % b,
				"&" => a & b, "|" => a | b, "^" => a ^ b, "<<" => a << (int) b, ">>" => a >> (int) b,
				"==" => a == b ? 1L : 0L, "!=" => a != b ? 1L : 0L, "<" => a < b ? 1L : 0L, ">" => a > b ? 1L : 0L,
				"<=" => a <= b ? 1L : 0L, ">=" => a >= b ? 1L : 0L,
				_ => throw new FormatException($"'{m.Groups[2].Value}' is not an operator."),
			};
		}
		try
		{
			return ScriptValues.Number(t);
		}
		catch (FormatException)
		{
			return Text(t);
		}
	}

	private bool Truth(JsonElement e) => Num(Value(e)) != 0;

	private static long Num(object o) => o switch
	{
		long l => l,
		int i => i,
		string s when s.Length == 0 => 0,
		string s => ScriptValues.Number(s),
		_ => throw new FormatException("A number was expected."),
	};

	private string Text(JsonElement e) => e.ValueKind == JsonValueKind.String ? Text(e.GetString() ?? "") : e.GetRawText();

	private string Text(string s) => Placeholder().Replace(s, m =>
	{
		var name = m.Groups[1].Value;
		var fmt = m.Groups[2].Success ? m.Groups[2].Value : "";
		var v = Get(name);
		return v is long l && fmt == "x" ? $"0x{l:X}" : Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";
	});

	[GeneratedRegex(@"\{([A-Za-z_][\w.]*)(?::(x))?\}")]
	private static partial Regex Placeholder();

	[GeneratedRegex(@"^(\$?[\w.]+)\s*(<<|>>|==|!=|<=|>=|[+\-*/%&|^<>])\s*(\$?[\w.]+)$")]
	private static partial Regex Binary();
}
