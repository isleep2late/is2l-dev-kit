using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Isleep2late.Plugins;

public interface IPluginContext2 : IPluginContext
{
	IHostCapabilities Capabilities { get; }

	IReadOnlyList<string> GrantedPermissions { get; }

	ISettingsStore SettingsStore { get; }

	IPluginStorage Storage { get; }

	IReadOnlyList<string> DataFiles(string dataType);

	ICoreAccess? Core(string system);

	IDocuments Documents { get; }

	IRe Re { get; }

	IProcessLauncher? Process { get; }

	Task<VerbReply> SendVerbAsync(string verb, JsonElement args, CancellationToken cancellationToken);

	void RegisterSystem(SystemSpec system);

	IReadOnlyDictionary<string, JsonElement> Extensions { get; }
}

public static class PluginContextExtensions
{
	public static IPluginContext2? V2(this IPluginContext context) => context as IPluginContext2;

	public static bool Has(this IPluginContext context, string capability) =>
		context is IPluginContext2 v2 && v2.Capabilities.Has(capability);
}

public sealed record VerbReply(bool Ok, string Status, JsonElement? Result)
{
	public static VerbReply NotSupported { get; } = new(false, PluginApi.Unsupported, null);
}

public interface ISettingsStore
{
	string? Get(string key);

	void Set(string key, string? value);

	IReadOnlyCollection<string> Keys { get; }

	event EventHandler<string>? Changed;
}

public interface IPluginStorage
{
	string Folder { get; }

	string FolderForFile(string sha256);

	Task<byte[]?> ReadAsync(string name, CancellationToken cancellationToken);

	Task WriteAsync(string name, ReadOnlyMemory<byte> data, CancellationToken cancellationToken);

	Task<bool> DeleteAsync(string name, CancellationToken cancellationToken);
}

public sealed record SystemSpec(string Id, string Name, IReadOnlyList<string> Extensions, int Screens)
{
	public IReadOnlyList<string> Bios { get; init; } = [];

	public JsonElement? Controls { get; init; }

	public JsonElement? Saves { get; init; }

	public JsonElement? Cheats { get; init; }

	public string Bridge { get; init; } = "libretro";

	public IReadOnlyDictionary<string, JsonElement> More { get; init; } = new Dictionary<string, JsonElement>();
}

public interface ICoreAccess
{
	string System { get; }

	IViewHook View { get; }

	IInputHook Input { get; }

	IMemoryHook Memory { get; }

	ISavesHook Saves { get; }

	IDebugHook Debug { get; }

	IVideoTap? Video { get; }

	event EventHandler<PluginGame>? GameLoaded;

	event EventHandler? StateLoaded;

	event EventHandler? Reset;

	event EventHandler<long>? FrameTick;
}

public sealed record ViewCaps(int Version, int MatrixSlots, bool Stereo, bool DepthExport, IReadOnlyList<string> Screens, bool Fov, bool Aspect, bool Output, long Skipped);

public sealed record ViewFingerprint(string ProgramId, string BuildId, string Region, IReadOnlyList<string> ShaderHashes);

public enum MatrixMode { Replace, Premultiply, Postmultiply }

public enum StereoMode { Off, Sbs, Anaglyph, Depth }

public enum AspectAxis { Auto, X, Y }

public interface IViewHook
{
	Task<ViewCaps> CapsAsync(CancellationToken cancellationToken);

	Task<ViewFingerprint> FingerprintAsync(CancellationToken cancellationToken);

	Task<VerbReply> GateAsync(string programId, string buildId, string? shaderHash, int? stage, int? slot, CancellationToken cancellationToken);

	Task<VerbReply> MatrixAsync(MatrixMode mode, string target, ReadOnlyMemory<float> m16, int? stage, CancellationToken cancellationToken);

	Task<VerbReply> FovScaleAsync(int permille, CancellationToken cancellationToken);

	Task<VerbReply> AspectAsync(int permille, AspectAxis axis, CancellationToken cancellationToken);

	Task<VerbReply> OutputAsync(int width, int height, int scale, string layout, CancellationToken cancellationToken);

	Task<VerbReply> StereoAsync(StereoMode mode, float separation, float convergence, CancellationToken cancellationToken);

	Task<VerbReply> ResetAsync(CancellationToken cancellationToken);

	Task<VerbReply> LogAsync(bool on, int maxDraws, CancellationToken cancellationToken);
}

public interface IInputHook
{
	Task<VerbReply> InjectAsync(string button, bool down, int frames, CancellationToken cancellationToken);

	Task<VerbReply> AnalogAsync(string stick, float x, float y, int frames, CancellationToken cancellationToken);

	Task<VerbReply> TouchAsync(int screen, int x, int y, bool down, CancellationToken cancellationToken);
}

public interface IMemoryHook
{
	Task<byte[]?> ReadAsync(ulong address, int length, CancellationToken cancellationToken);

	Task<bool> WriteAsync(ulong address, ReadOnlyMemory<byte> data, CancellationToken cancellationToken);
}

public interface ISavesHook
{
	Task<byte[]?> ReadBatteryAsync(CancellationToken cancellationToken);

	Task<IReadOnlyList<string>> SlotsAsync(CancellationToken cancellationToken);

	Task<bool> ExportAsync(string slot, string destination, CancellationToken cancellationToken);
}

public enum DebugHitKind { Break, Watch }

public sealed record DebugHit(DebugHitKind Kind, ulong Address, ulong Pc, IReadOnlyDictionary<string, ulong> Registers);

public static class DebugVerbs
{
	public const string Break = "debug.break";
	public const string Step = "debug.step";
	public const string Regs = "debug.regs";
	public const string Watch = "debug.watch";
	public const string Hit = "debug.hit";
	public const string Stopped = "debug.stopped";
	public const string Resumed = "debug.resumed";

	public static IReadOnlyList<string> Verbs { get; } = [Break, Step, Regs, Watch];

	public static IReadOnlyList<string> Events { get; } = [Hit, Stopped, Resumed];
}

public static class ViewVerbs
{
	public const string Caps = "view.caps";
	public const string Fingerprint = "view.fingerprint";
	public const string Gate = "view.gate";
	public const string Matrix = "view.matrix";
	public const string FovScale = "view.fov_scale";
	public const string Aspect = "view.aspect";
	public const string Output = "view.output";
	public const string Stereo = "view.stereo";
	public const string Reset = "view.reset";
	public const string Log = "view.log";

	public const int FovMin = 250;
	public const int FovMax = 4000;
	public const int AspectMin = 500;
	public const int AspectMax = 3000;

	public static IReadOnlyList<string> Verbs { get; } = [Caps, Fingerprint, Gate, Matrix, FovScale, Aspect, Output, Stereo, Reset, Log];
}

public static class ScriptEvents
{
	public const string GameLoaded = "game.loaded";
	public const string StateLoaded = "state.loaded";
	public const string Reset = "reset";
	public const string Frame = "frame";
	public const string DocumentOpened = "document.opened";
	public const string DocumentChanged = "document.changed";

	public static IReadOnlyList<string> Frozen { get; } = [GameLoaded, StateLoaded, Reset, Frame, DocumentOpened, DocumentChanged];
}

public interface IDebugHook
{
	Task<VerbReply> BreakAsync(ulong address, string kind, CancellationToken cancellationToken);

	Task<VerbReply> StepAsync(int count, CancellationToken cancellationToken);

	Task<IReadOnlyDictionary<string, ulong>?> RegsAsync(CancellationToken cancellationToken);

	Task<VerbReply> WatchAsync(ulong address, int length, string rw, CancellationToken cancellationToken);

	event EventHandler<DebugHit>? Hit;

	event EventHandler? Stopped;

	event EventHandler? Resumed;
}

public sealed record ProcessRequest(string Executable, IReadOnlyList<string> Arguments, string? WorkingDirectory)
{
	public IReadOnlyDictionary<string, string> Environment { get; init; } = new Dictionary<string, string>();
}

public sealed record ProcessResult(bool Confirmed, int ExitCode, string StandardOutput, string StandardError);

public interface IProcessLauncher
{
	Task<ProcessResult> RunAsync(ProcessRequest request, TimeSpan timeout, CancellationToken cancellationToken);
}
