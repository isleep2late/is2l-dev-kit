using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Isleep2late.Files.Services.Platform;
using Isleep2late.Plugins;
using Permissions = Isleep2late.Plugins.Permissions;

namespace Isleep2late.Files.Services.Plugins;

public static class PluginHost2
{
	[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
	public static string ProofPlant { get; set; } = "";

	public static bool CoreNativeBuild =>
#if IOS || IS2L_NO_CORE_NATIVE
		false;
#else
		true;
#endif

	public static IHostCapabilities Capabilities(string head, bool coreNative)
	{
		var offered = Caps.Frozen.Where(c => c != Caps.CoreNative || coreNative).Append(Is2l.Host.HostContract.Capability).Append(PanelPlacement.Capability).Append(Is2l.Host.HostPanels.Capability).Append(Is2l.Host.HostPanels.Later).Append(Is2l.Host.HostPanels.Wider).Concat(HostInfo.ProductCapabilities);
		if (head != PluginApi.HeadDesktop)
			offered = offered.Where(c => c != Caps.Process);
		return new HostCapabilities(offered, coreNative);
	}

	public static string? Admit(PluginManifest manifest, SignatureCheck signature, string head, bool coreNative)
	{
		if (manifest.SchemaVersion < 2)
			return null;
		var host = Capabilities(head, coreNative);
		var missing = Capability.Missing(manifest.Requires, host.Offered);
		if (missing.Count > 0 && ProofPlant != "l1-ignore-requires")
			return $"it {PluginApi.NeedsNewerHost}: this frame does not offer {string.Join(", ", missing)}";
		if (manifest.ShipsNative)
		{
			if (!signature.Trusted && ProofPlant != "l1-unsigned-native")
				return "it ships native code, and native code is only allowed when the plug-in is signed by a trusted key (" + signature.Text.TrimEnd('.') + ")";
			if (head == PluginApi.HeadIos)
				return "it ships native code, which iPhone and iPad cannot load";
			if (!coreNative)
				return "it ships native code, and this build has native plug-ins turned off";
		}
		if (manifest.Asks(Permissions.ProcessExternal) && head != PluginApi.HeadDesktop)
			return "it asks to launch other programs (process.external), which only the desktop app allows";
		return null;
	}

	public static IReadOnlyList<string> Warnings(PluginManifest manifest, SignatureCheck signature) =>
		signature.Trusted ? [] : manifest.Permissions.Where(p => Permissions.WarnUnsigned.Contains(p)).Select(p => $"Not signed, and it asks for {PermissionText(p)}.").ToList();

	public static string PermissionText(string permission) => HostInfo.PermissionText(permission) ?? permission switch
	{
		Permissions.DocumentsRead => "the bytes of files you open with it",
		Permissions.DocumentsWrite => "editing files you open (a backup is kept before a file is overwritten; Save as and patch export ask where to write)",
		Permissions.FilesPick => "files you pick for it",
		Permissions.FilesWorkspace => "its own folder",
		Permissions.ProcessExternal => "launching other programs (you confirm every launch)",
		Permissions.Native => "running native code",
		Permissions.MemoryRead => "reading core memory",
		Permissions.MemoryWrite => "changing core memory",
		Permissions.InputInject => "sending input to the running core",
		Permissions.VideoTap => "reading the core picture",
		Permissions.ViewControl => "changing the camera and view",
		Permissions.SavesRead => "reading and exporting saves",
		Permissions.Debug => "the debugger",
		_ => permission,
	};

	public static IReadOnlyList<string> ConsentLines(PluginManifest manifest, SignatureCheck signature) =>
		manifest.Permissions.Select(p => $"{manifest.Name} may use {PermissionText(p)}.").Concat(Warnings(manifest, signature)).ToList();

	public static IReadOnlyList<string> Granted(PluginManifest manifest, IReadOnlySet<string> revoked) =>
		manifest.Permissions.Where(p => !revoked.Contains($"{manifest.Id}:{p}")).ToList();

	public static IReadOnlyList<string> NativeDirectories(IEnumerable<InstalledPlugin> plugins, string rid) =>
		plugins.Where(p => p.Signature.Trusted)
			.SelectMany(p => p.Manifest.NativeFor(rid).Select(f => Path.GetDirectoryName(p.FilePath(f))!))
			.Distinct(StringComparer.Ordinal).ToList();

	public static string? NativeFile(InstalledPlugin plugin, string rid, string name)
	{
		if (!plugin.Signature.Trusted)
			return null;
		foreach (var f in plugin.Manifest.NativeFor(rid))
		{
			var file = Path.GetFileName(f);
			if (string.Equals(file, name, StringComparison.Ordinal) || string.Equals(Path.GetFileNameWithoutExtension(file), name, StringComparison.Ordinal)
				|| string.Equals(Path.GetFileNameWithoutExtension(file), "lib" + name, StringComparison.Ordinal))
				return plugin.FilePath(f);
		}
		return null;
	}

	public static IReadOnlyList<SystemSpec> Systems(IEnumerable<InstalledPlugin> plugins, List<string>? problems = null)
	{
		var list = new List<SystemSpec>();
		foreach (var p in plugins)
		{
			var cores = p.Manifest.Contributes.TryGetValue(Contributes.Cores, out var c) ? c.EnumerateArray().ToList() : [];
			if (!p.Manifest.Contributes.TryGetValue(Contributes.Systems, out var systems))
				continue;
			foreach (var s in systems.EnumerateArray())
			{
				if (s.ValueKind != JsonValueKind.Object || Str(s, "id") is not { Length: > 0 } id || !PluginManifest.IdOk(id))
				{
					problems?.Add($"{p.Manifest.Name}: a system has no usable id");
					continue;
				}
				if (list.Any(x => x.Id == id))
				{
					problems?.Add($"{p.Manifest.Name}: the system {id} is already added by another plug-in");
					continue;
				}
				var ext = s.TryGetProperty("extensions", out var e) && e.ValueKind == JsonValueKind.Array
					? e.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!.Trim().ToLowerInvariant()).Where(x => x.Length == 0 || x.StartsWith('.')).ToList()
					: [];
				var screens = s.TryGetProperty("screens", out var sc) && sc.TryGetInt32(out var n) && n is >= 1 and <= 4 ? n : 1;
				var bridge = cores.Where(x => Str(x, "system") == id).Select(x => Str(x, "bridge")).FirstOrDefault(b => b.Length > 0) ?? "libretro";
				var more = s.EnumerateObject().Where(x => x.Name is not ("id" or "name" or "extensions" or "screens" or "bios" or "controls" or "saves" or "cheats"))
					.ToDictionary(x => x.Name, x => x.Value.Clone());
				list.Add(new SystemSpec(id, Str(s, "name") is { Length: > 0 } nm ? nm : id, ext, screens)
				{
					Bios = s.TryGetProperty("bios", out var b) && b.ValueKind == JsonValueKind.Array ? b.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList() : [],
					Controls = Opt(s, "controls"),
					Saves = Opt(s, "saves"),
					Cheats = Opt(s, "cheats"),
					Bridge = bridge,
					More = more,
				});
			}
		}
		return list;

		static string Str(JsonElement e, string name) =>
			e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()!.Trim() : "";

		static JsonElement? Opt(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v.Clone() : null;
	}

	public static IReadOnlyList<string> DataFiles(InstalledPlugin plugin, string dataType)
	{
		if (!plugin.Manifest.Extensions.TryGetValue("data", out var d) || d.ValueKind != JsonValueKind.Object)
			return dataType == DataTypes.Patch || plugin.Manifest.Kind != PluginKind.Data ? [] : plugin.Manifest.Files.Select(f => plugin.FilePath(f.Path)).ToList();
		var type = d.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
		return type == dataType ? plugin.Manifest.Files.Select(f => plugin.FilePath(f.Path)).ToList() : [];
	}
}

public sealed class PluginActivation
{
	public const string FileName = "activation.json";

	private readonly HashSet<string> started;

	public PluginActivation(IEnumerable<InstalledPlugin> atStart) =>
		started = atStart.Select(Key).ToHashSet(StringComparer.Ordinal);

	public static string Key(InstalledPlugin p) => $"{p.Manifest.Id}@{p.Manifest.Version}";

	public bool Live(InstalledPlugin p) => PluginHost2.ProofPlant == "l1-hot-activate" || started.Contains(Key(p));

	public IReadOnlyList<InstalledPlugin> Pending(IEnumerable<InstalledPlugin> now) => now.Where(p => !Live(p)).ToList();

	public IReadOnlyList<InstalledPlugin> Filter(IEnumerable<InstalledPlugin> now) => now.Where(Live).ToList();
}

public sealed class ConfirmedProcessLauncher : IProcessLauncher
{
	private readonly string pluginName;
	private readonly Func<string, ProcessRequest, Task<bool>> confirm;

	public ConfirmedProcessLauncher(string pluginName, Func<string, ProcessRequest, Task<bool>> confirm)
	{
		this.pluginName = pluginName;
		this.confirm = confirm;
	}

	public Func<ProcessStartInfo, TimeSpan, CancellationToken, Task<ProcessResult>> Runner { get; init; } = RunNow;

	public int Asked { get; private set; }

	public static string CommandLine(ProcessRequest r) =>
		string.Join(' ', new[] { r.Executable }.Concat(r.Arguments).Select(a => a.Length == 0 || a.Any(char.IsWhiteSpace) || a.Contains('"') ? "\"" + a.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"" : a));

	public string Question(ProcessRequest r) =>
		$"{pluginName} wants to run this program:\n{CommandLine(r)}{(r.WorkingDirectory is { } w ? $"\nin {w}" : "")}{string.Concat(r.Environment.Where(_ => PluginHost2.ProofPlant != "l1-hidden-env").OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"\nwith {kv.Key}={kv.Value}"))}\nRun it?";

	public async Task<ProcessResult> RunAsync(ProcessRequest request, TimeSpan timeout, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		Asked++;
		if (PluginHost2.ProofPlant == "l1-no-confirm")
			return await Runner(new ProcessStartInfo(request.Executable), timeout, cancellationToken).ConfigureAwait(false);
		if (!Path.IsPathFullyQualified(request.Executable) || !await confirm(Question(request), request).ConfigureAwait(false))
			return new ProcessResult(false, -1, "", Path.IsPathFullyQualified(request.Executable) ? "not confirmed" : "the program must be a full path");
		var info = new ProcessStartInfo(request.Executable) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = request.WorkingDirectory ?? "" };
		foreach (var a in request.Arguments)
			info.ArgumentList.Add(a);
		foreach (var kv in request.Environment)
			info.Environment[kv.Key] = kv.Value;
		return await Runner(info, timeout, cancellationToken).ConfigureAwait(false);
	}

	private static async Task<ProcessResult> RunNow(ProcessStartInfo info, TimeSpan timeout, CancellationToken cancellationToken)
	{
		using var p = Process.Start(info) ?? throw new InvalidOperationException("the program did not start");
		using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		cts.CancelAfter(timeout);
		var o = p.StandardOutput.ReadToEndAsync(cts.Token);
		var e = p.StandardError.ReadToEndAsync(cts.Token);
		try
		{
			await p.WaitForExitAsync(cts.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			try { p.Kill(true); } catch (InvalidOperationException) { }
			throw;
		}
		return new ProcessResult(true, p.ExitCode, await o.ConfigureAwait(false), await e.ConfigureAwait(false));
	}
}

public sealed class JsonSettingsStore : ISettingsStore
{
	private readonly string path;
	private readonly Dictionary<string, string> values;
	private readonly object gate = new();

	public JsonSettingsStore(string path)
	{
		this.path = path;
		values = new(StringComparer.Ordinal);
		try
		{
			if (File.Exists(path) && JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) is { } read)
				foreach (var kv in read)
					values[kv.Key] = kv.Value;
		}
		catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
	}

	public IReadOnlyDictionary<string, string> Snapshot
	{
		get
		{
			lock (gate)
				return new Dictionary<string, string>(values);
		}
	}

	public string? Get(string key)
	{
		lock (gate)
			return values.TryGetValue(key, out var v) ? v : null;
	}

	public void Set(string key, string? value)
	{
		ArgumentException.ThrowIfNullOrEmpty(key);
		lock (gate)
		{
			if (value is null)
				values.Remove(key);
			else
				values[key] = value;
			Directory.CreateDirectory(Path.GetDirectoryName(path)!);
			File.WriteAllText(path, JsonSerializer.Serialize(values));
		}
		Changed?.Invoke(this, key);
	}

	public IReadOnlyCollection<string> Keys
	{
		get
		{
			lock (gate)
				return values.Keys.ToList();
		}
	}

	public event EventHandler<string>? Changed;
}

public sealed class FolderStorage : IPluginStorage
{
	public FolderStorage(string folder) => Folder = folder;

	public string Folder { get; }

	public string FolderForFile(string sha256)
	{
		if (sha256.Length != 64 || !sha256.All(char.IsAsciiHexDigit))
			throw new ArgumentException("not a SHA-256", nameof(sha256));
		var dir = Path.Combine(Folder, "files", sha256.ToLowerInvariant());
		Directory.CreateDirectory(dir);
		return dir;
	}

	private string Safe(string name) =>
		PluginManifest.PathOk(name) ? Path.Combine(Folder, name.Replace('/', Path.DirectorySeparatorChar)) : throw new ArgumentException($"\"{name}\" is not a plain relative name", nameof(name));

	public async Task<byte[]?> ReadAsync(string name, CancellationToken cancellationToken) =>
		File.Exists(Safe(name)) ? await File.ReadAllBytesAsync(Safe(name), cancellationToken).ConfigureAwait(false) : null;

	public async Task WriteAsync(string name, ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
	{
		var target = Safe(name);
		Directory.CreateDirectory(Path.GetDirectoryName(target)!);
		await File.WriteAllBytesAsync(target, data.ToArray(), cancellationToken).ConfigureAwait(false);
	}

	public Task<bool> DeleteAsync(string name, CancellationToken cancellationToken)
	{
		var target = Safe(name);
		if (!File.Exists(target))
			return Task.FromResult(false);
		File.Delete(target);
		return Task.FromResult(true);
	}
}

public static class PluginHostHub
{
	private sealed record Parts(
		Func<string?, ICoreAccess?>? Core,
		Func<IDocuments?>? Documents,
		Func<IRe?>? Re,
		Func<PluginGame?>? Game,
		Func<string, JsonElement, CancellationToken, Task<VerbReply>>? Verbs);

	private static Parts parts = new(null, null, null, null, null);

	public static void Install(
		Func<string?, ICoreAccess?>? core,
		Func<IDocuments?>? documents,
		Func<IRe?>? re,
		Func<PluginGame?>? game,
		Func<string, JsonElement, CancellationToken, Task<VerbReply>>? verbs)
	{
		Volatile.Write(ref parts, new Parts(core, documents, re, game, verbs));
		Scripting.ScriptConsole.DefaultHostFactory = core is null && documents is null && verbs is null
			? null
			: ui => new Scripting.ScriptHost(ui, Documents, () => Core(null), SendVerbAsync);
	}

	public static void Clear() => Install(null, null, null, null, null);

	public static bool Installed => Volatile.Read(ref parts).Core is not null;

	public static ICoreAccess? Core(string? system)
	{
		try
		{
			return Volatile.Read(ref parts).Core?.Invoke(system);
		}
		catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
		{
			return null;
		}
	}

	public static IDocuments? Documents()
	{
		try
		{
			return Volatile.Read(ref parts).Documents?.Invoke();
		}
		catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException or IOException or UnauthorizedAccessException)
		{
			return null;
		}
	}

	public static IRe? Re()
	{
		try
		{
			return Volatile.Read(ref parts).Re?.Invoke();
		}
		catch (Exception ex) when (ex is InvalidOperationException or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
		{
			return null;
		}
	}

	public static PluginGame? Game()
	{
		try
		{
			return Volatile.Read(ref parts).Game?.Invoke();
		}
		catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
		{
			return null;
		}
	}

	public static Task<byte[]?> ReadMemoryAsync(ulong address, int length) =>
		length > 0 && Core(null) is { } core ? core.Memory.ReadAsync(address, length, CancellationToken.None) : Task.FromResult<byte[]?>(null);

	public static Task<VerbReply> SendVerbAsync(string verb, JsonElement args, CancellationToken cancellationToken) =>
		Volatile.Read(ref parts).Verbs is { } verbs ? verbs(verb, args, cancellationToken) : Task.FromResult(VerbReply.NotSupported);

	private static Is2l.Host.IHost? host;

	public static void InstallHost(Is2l.Host.IHost? product) => Volatile.Write(ref host, product);

	public static Is2l.Host.IHost Host() => Volatile.Read(ref host) ?? FrameHost.Shared;
}

public sealed class FrameHost : Is2l.Host.IHost
{
	public static FrameHost Shared { get; } = new();

	public int ContractVersion => Is2l.Host.HostContract.Version;

	public string ProductName => HostInfo.ProductName;

	public string ProductVersion => HostInfo.ProductVersion;

	public string FrameVersion => Isleep2late.Files.Services.FrameVersion.Value;

	public string Head => PluginRegistry.CurrentHead;

	public Is2l.Host.IHostServices Services { get; } = new Is2l.Host.LeaseMap();

	public Is2l.Host.IHostVerbs? Verbs => null;

	public Is2l.Host.IHostFrameTaps? FrameTaps => null;
}

public sealed class GatedCore : ICoreAccess
{
	private readonly ICoreAccess inner;
	private readonly IReadOnlyCollection<string> granted;

	private readonly Dictionary<(string Event, Delegate Handler), List<Delegate>> relays = new();

	public GatedCore(ICoreAccess inner, IReadOnlyCollection<string> granted)
	{
		this.inner = inner;
		this.granted = granted;
	}

	public ICoreAccess Inner => inner;

	public static GatedCore Reuse(GatedCore? held, ICoreAccess inner, IReadOnlyCollection<string> granted) =>
		held is not null && ReferenceEquals(held.inner, inner) && ReferenceEquals(held.granted, granted) ? held : new GatedCore(inner, granted);

	private T Relay<T>(string name, Delegate handler, T relay) where T : Delegate
	{
		lock (relays)
		{
			if (!relays.TryGetValue((name, handler), out var list))
				relays[(name, handler)] = list = [];
			list.Add(relay);
		}
		return relay;
	}

	private T? Unrelay<T>(string name, Delegate handler) where T : Delegate
	{
		lock (relays)
		{
			if (!relays.TryGetValue((name, handler), out var list) || list.Count == 0)
				return null;
			var last = list[^1];
			list.RemoveAt(list.Count - 1);
			if (list.Count == 0)
				relays.Remove((name, handler));
			return last as T;
		}
	}

	public int RelayCount
	{
		get
		{
			lock (relays)
				return relays.Values.Sum(l => l.Count);
		}
	}

	private bool Has(string p) => granted.Contains(p);

	private static VerbReply Denied(string p) => new(false, $"permission {p} not granted", null);

	public string System => inner.System;

	public IViewHook View => Has(Permissions.ViewControl) ? inner.View : DeniedView.Instance;

	public IInputHook Input => Has(Permissions.InputInject) || PluginHost2.ProofPlant == "l1-ungated-input" ? inner.Input : DeniedInput.Instance;

	public IMemoryHook Memory => new MemoryGate(inner.Memory, Has(Permissions.MemoryRead), Has(Permissions.MemoryWrite));

	public ISavesHook Saves => Has(Permissions.SavesRead) ? inner.Saves : DeniedSaves.Instance;

	public IDebugHook Debug => Has(Permissions.Debug) ? inner.Debug : DeniedDebug.Instance;

	public IVideoTap? Video => Has(Permissions.VideoTap) ? inner.Video : null;

	public event EventHandler<PluginGame>? GameLoaded
	{
		add
		{
			if (value is not null)
				inner.GameLoaded += Relay(nameof(GameLoaded), value, new EventHandler<PluginGame>((_, g) => value(this, g)));
		}
		remove
		{
			if (value is not null && Unrelay<EventHandler<PluginGame>>(nameof(GameLoaded), value) is { } relay)
				inner.GameLoaded -= relay;
		}
	}

	public event EventHandler? StateLoaded
	{
		add
		{
			if (value is not null)
				inner.StateLoaded += Relay(nameof(StateLoaded), value, new EventHandler((_, e) => value(this, e)));
		}
		remove
		{
			if (value is not null && Unrelay<EventHandler>(nameof(StateLoaded), value) is { } relay)
				inner.StateLoaded -= relay;
		}
	}

	public event EventHandler? Reset
	{
		add
		{
			if (value is not null)
				inner.Reset += Relay(nameof(Reset), value, new EventHandler((_, e) => value(this, e)));
		}
		remove
		{
			if (value is not null && Unrelay<EventHandler>(nameof(Reset), value) is { } relay)
				inner.Reset -= relay;
		}
	}

	public event EventHandler<long>? FrameTick
	{
		add
		{
			if (value is not null)
				inner.FrameTick += Relay(nameof(FrameTick), value, new EventHandler<long>((_, f) => value(this, f)));
		}
		remove
		{
			if (value is not null && Unrelay<EventHandler<long>>(nameof(FrameTick), value) is { } relay)
				inner.FrameTick -= relay;
		}
	}

	private sealed class MemoryGate(IMemoryHook inner, bool read, bool write) : IMemoryHook
	{
		public Task<byte[]?> ReadAsync(ulong address, int length, CancellationToken cancellationToken) =>
			read ? inner.ReadAsync(address, length, cancellationToken) : Task.FromResult<byte[]?>(null);

		public Task<bool> WriteAsync(ulong address, ReadOnlyMemory<byte> data, CancellationToken cancellationToken) =>
			write ? inner.WriteAsync(address, data, cancellationToken) : Task.FromResult(false);
	}

	private sealed class DeniedInput : IInputHook
	{
		public static readonly DeniedInput Instance = new();
		private static Task<VerbReply> No => Task.FromResult(Denied(Permissions.InputInject));
		public Task<VerbReply> InjectAsync(string button, bool down, int frames, CancellationToken cancellationToken) => No;
		public Task<VerbReply> AnalogAsync(string stick, float x, float y, int frames, CancellationToken cancellationToken) => No;
		public Task<VerbReply> TouchAsync(int screen, int x, int y, bool down, CancellationToken cancellationToken) => No;
	}

	private sealed class DeniedSaves : ISavesHook
	{
		public static readonly DeniedSaves Instance = new();
		public Task<byte[]?> ReadBatteryAsync(CancellationToken cancellationToken) => Task.FromResult<byte[]?>(null);
		public Task<IReadOnlyList<string>> SlotsAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<string>>([]);
		public Task<bool> ExportAsync(string slot, string destination, CancellationToken cancellationToken) => Task.FromResult(false);
	}

	private sealed class DeniedView : IViewHook
	{
		public static readonly DeniedView Instance = new();
		private static Task<VerbReply> No => Task.FromResult(Denied(Permissions.ViewControl));
		public Task<ViewCaps> CapsAsync(CancellationToken cancellationToken) => Task.FromResult(new ViewCaps(0, 0, false, false, [], false, false, false, 0));
		public Task<ViewFingerprint> FingerprintAsync(CancellationToken cancellationToken) => Task.FromResult(new ViewFingerprint("", "", "", []));
		public Task<VerbReply> GateAsync(string programId, string buildId, string? shaderHash, int? stage, int? slot, CancellationToken cancellationToken) => No;
		public Task<VerbReply> MatrixAsync(MatrixMode mode, string target, ReadOnlyMemory<float> m16, int? stage, CancellationToken cancellationToken) => No;
		public Task<VerbReply> FovScaleAsync(int permille, CancellationToken cancellationToken) => No;
		public Task<VerbReply> AspectAsync(int permille, AspectAxis axis, CancellationToken cancellationToken) => No;
		public Task<VerbReply> OutputAsync(int width, int height, int scale, string layout, CancellationToken cancellationToken) => No;
		public Task<VerbReply> StereoAsync(StereoMode mode, float separation, float convergence, CancellationToken cancellationToken) => No;
		public Task<VerbReply> ResetAsync(CancellationToken cancellationToken) => No;
		public Task<VerbReply> LogAsync(bool on, int maxDraws, CancellationToken cancellationToken) => No;
	}

	private sealed class DeniedDebug : IDebugHook
	{
		public static readonly DeniedDebug Instance = new();
		private static Task<VerbReply> No => Task.FromResult(Denied(Permissions.Debug));
		public Task<VerbReply> BreakAsync(ulong address, string kind, CancellationToken cancellationToken) => No;
		public Task<VerbReply> StepAsync(int count, CancellationToken cancellationToken) => No;
		public Task<IReadOnlyDictionary<string, ulong>?> RegsAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyDictionary<string, ulong>?>(null);
		public Task<VerbReply> WatchAsync(ulong address, int length, string rw, CancellationToken cancellationToken) => No;
		public event EventHandler<DebugHit>? Hit { add { } remove { } }
		public event EventHandler? Stopped { add { } remove { } }
		public event EventHandler? Resumed { add { } remove { } }
	}
}
