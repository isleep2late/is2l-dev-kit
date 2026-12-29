using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Isleep2late.Plugins;
using Permissions = Isleep2late.Plugins.Permissions;

namespace Isleep2late.Files.Services.Plugins;

public sealed record LoadedPanel(string PluginId, string PluginName, PanelSpec Spec)
{
	public string? WrongHead { get; init; }

	public IReadOnlyList<string> Folders { get; init; } = [];
}

public sealed record LoadedAutoMode(string PluginId, AutoModeSpec Spec);

public sealed class PluginHostServices
{
	public Func<PluginGame?> Game { get; init; } = PluginHostHub.Game;

	public Func<ulong, int, Task<byte[]?>> ReadMemory { get; init; } = PluginHostHub.ReadMemoryAsync;

	public Func<string, ICoreAccess?> Core { get; init; } = system => PluginHostHub.Core(system);

	public Func<IDocuments?> Documents { get; init; } = PluginHostHub.Documents;

	public Func<IRe?> Re { get; init; } = PluginHostHub.Re;

	public Func<string, ProcessRequest, Task<bool>> ConfirmLaunch { get; init; } = (_, _) => Task.FromResult(false);

	public Func<string, JsonElement, CancellationToken, Task<VerbReply>> SendVerb { get; init; } = PluginHostHub.SendVerbAsync;

	public PluginConsent? Consent { get; init; }

	public IReadOnlySet<string> Revoked { get; init; } = new HashSet<string>(StringComparer.Ordinal);

	public string Rid { get; init; } = Isleep2late.Files.Services.Platform.HostPlatform.Rid;
}

public sealed partial class PluginLoader
{
	private readonly PluginRegistry registry;
	private readonly PluginHostServices host;
	private readonly List<LoadedPanel> panels = [];
	private readonly List<LoadedAutoMode> modes = [];
	private readonly List<string> log = [];
	private bool loaded;

	public PluginLoader(PluginRegistry registry, PluginHostServices host)
	{
		this.registry = registry;
		this.host = host;
		Isleep2late.Files.Services.Scripting.ScriptConsole.Shared.Attach(ui => new Isleep2late.Files.Services.Scripting.ScriptHost(
			ui,
			host.Documents,
			() => host.Core(host.Game()?.System ?? ""),
			host.SendVerb));
	}

	private PluginConsent? consent;

	public PluginConsent Consent => host.Consent ?? (consent ??= new PluginConsent(registry.Store.Root));

	public IReadOnlyList<LoadedPanel> Panels => panels;

	public PluginActivation? Activation { get; private set; }

	public List<SystemSpec> Systems { get; } = [];

	public IReadOnlyList<InstalledPlugin> LiveCores => Activation?.Filter(registry.Active(PluginKind.Core)) ?? [];

	public IReadOnlyList<LoadedAutoMode> AutoModes => modes;

	public IReadOnlyList<string> Log
	{
		get
		{
			lock (log)
				return log.ToArray();
		}
	}

	private void AddLog(string line)
	{
		lock (log)
			log.Add(line);
	}

	public void LoadAll()
	{
		if (loaded)
			return;
		loaded = true;
		string? marker = null;
		try
		{
			marker = Path.Combine(registry.Store.Root, LoadingFile);
			if (File.Exists(marker))
			{
				var stuck = File.ReadAllText(marker).Trim();
				File.Delete(marker);
				if (PluginManifest.IdOk(stuck))
					AddLog(registry.TurnOff(stuck) ?? $"{stuck}: it stopped the app while it loaded last time, so it is turned off. Show it again in Plug-ins to retry, or remove it.");
			}
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			AddLog($"the plug-in start guard could not be read: {ex.Message}");
			marker = null;
		}
		foreach (var line in PluginQuarantine.AtStart(registry))
			AddLog(line);
		PluginQuarantine.Watch(registry.Store.Root);
		var everything = registry.Active(PluginKind.Panel).Concat(registry.Active(PluginKind.Core)).Concat(registry.Active(PluginKind.Data)).Concat(registry.Active(PluginKind.AutoPilot)).ToList();
		Activation = new PluginActivation(everything);
		var nativeDirs = PluginHost2.NativeDirectories(everything, host.Rid);
		var before = Isleep2late.Files.Services.Embedded.EmbeddedNativeResolver.ExtraDirectories;
		if (nativeDirs.Count > 0)
			Isleep2late.Files.Services.Embedded.EmbeddedNativeResolver.ExtraDirectories = () => (before?.Invoke() ?? []).Concat(nativeDirs);
		var problems = new List<string>();
		Systems.AddRange(PluginHost2.Systems(everything, problems));
		foreach (var p in problems)
			AddLog(p);
		foreach (var plugin in registry.Active(PluginKind.Panel))
		{
			var guarded = marker is not null && Guard(marker, plugin.Manifest.Id);
			LoadOne(plugin);
			if (guarded)
				Guard(marker!, null);
		}
		LoadCompiledIn(marker);
	}

	public const string LoadingFile = "loading";

	public static bool AsksForHost(PluginManifest m) => m.Requires.Any(c => c.Equals(Is2l.Host.HostContract.Capability, StringComparison.Ordinal) || c.StartsWith(Is2l.Host.HostContract.Capability + ".", StringComparison.Ordinal));

	public static bool MayHaveHost(InstalledPlugin plugin) => plugin.Seeded || plugin.Signature.Trusted || PluginHost2.ProofPlant == "host-any-plugin";

	private void AttachHost(Is2l.Host.IHostAware aware, InstalledPlugin plugin)
	{
		var m = plugin.Manifest;
		if (!AsksForHost(m))
		{
			AddLog($"{m.Name}: it uses the host contract but its plugin.json does not require {Is2l.Host.HostContract.Capability}, so the host was not given to it");
			return;
		}
		if (!MayHaveHost(plugin))
		{
			AddLog($"{m.Name}: the host contract is given only to add-ons that come with the app or are signed by a trusted key ({plugin.Signature.Text.TrimEnd('.')}), so it was not given to it");
			return;
		}
		var product = PluginHostHub.Host();
		try
		{
			var view = new PluginHostView(product, SlotOwner.Of(plugin, Consent.Granted(m, host.Revoked)), m.Replaces);
			var said = aware.Attach(view);
			AddLog($"{m.Name} {m.Version}: host contract {product.ContractVersion} given{(said is { Length: > 0 } ? ": " + said : "")}");
		}
		catch (Exception ex)
		{
			AddLog($"{m.Name} {m.Version}: it failed while taking the host contract and keeps running without it ({ex.GetType().Name}: {PluginStore.Reason(ex.Message)})");
		}
	}

	private bool Guard(string marker, string? id)
	{
		try
		{
			if (id is null)
				File.Delete(marker);
			else
				File.WriteAllText(marker, id);
			return true;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			AddLog($"the plug-in start guard could not be written: {ex.Message}");
			return false;
		}
	}

	private void LoadOne(InstalledPlugin plugin)
	{
		var m = plugin.Manifest;
		if (PluginCompiledIn.Stands(m.Id))
			return;
		if (registry.Head == PluginApi.HeadIos)
		{
			AddLog($"{m.Name} {m.Version}: it carries program code, which this app does not run on iPhone and iPad, so it was not loaded");
			return;
		}
		string? wrong = null;
		try
		{
			var file = m.AssemblyFor(registry.Head)!;
			var path = plugin.FilePath(file);
			wrong = PluginHead.WrongHead(m.Name, file, PluginHead.BuiltFor(PluginHead.References(path), registry.Head), registry.Head);
			var alc = new PluginLoadContext(path, plugin, host.Rid);
			var asm = alc.LoadFromAssemblyPath(path);
			var types = asm.GetExportedTypes().Where(t => typeof(IIs2lPlugin).IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false }).ToList();
			if (types.Count == 0)
			{
				AddLog(wrong ?? $"{m.Name}: {file} has no public class that implements IIs2lPlugin");
				return;
			}
			var dataFolder = Path.Combine(registry.Store.Root, PluginStore.DataFolder, m.Id);
			Directory.CreateDirectory(dataFolder);
			var context = new Context(this, plugin, dataFolder);
			try
			{
				foreach (var type in types)
				{
					var instance = (IIs2lPlugin) Activator.CreateInstance(type)!;
					instance.Register(context);
					if (instance is Is2l.Host.IHostAware aware)
						AttachHost(aware, plugin);
				}
			}
			finally
			{
				context.Close();
			}
			panels.AddRange(wrong is null ? context.Panels : context.Panels.Select(p => p with { WrongHead = wrong }));
			modes.AddRange(context.Modes);
			if (context.Panels.Count > 0)
				registry.MarkPanelLive(m.Id);
			AddLog(wrong ?? $"{m.Name} {m.Version}: loaded");
		}
		catch (Exception ex)
		{
			AddLog(wrong ?? $"{m.Name} {m.Version}: did not load and was skipped ({ex.GetType().Name}: {PluginStore.Reason(ex.Message)})");
		}
	}

	private sealed class PluginLoadContext : AssemblyLoadContext
	{
		private readonly AssemblyDependencyResolver? resolver;
		private readonly string folder;

		private readonly InstalledPlugin? plugin;
		private readonly string rid = "";

		public PluginLoadContext(string mainAssembly, InstalledPlugin plugin, string rid) : this(mainAssembly)
		{
			this.plugin = plugin;
			this.rid = rid;
			PluginQuarantine.Own(this, plugin);
		}

		public PluginLoadContext(string mainAssembly) : base(Path.GetFileNameWithoutExtension(mainAssembly), false)
		{
			folder = Path.GetDirectoryName(mainAssembly)!;
			try
			{
				resolver = new AssemblyDependencyResolver(mainAssembly);
			}
			catch (Exception ex) when (ex is InvalidOperationException or PlatformNotSupportedException or DllNotFoundException or EntryPointNotFoundException or TypeLoadException)
			{
				resolver = null;
			}
		}

		protected override Assembly? Load(AssemblyName name)
		{
			if (Default.Assemblies.FirstOrDefault(a => a.GetName().Name == name.Name) is { } shared)
				return shared;
			if (PluginParts.PartAssemblies.Contains(name.Name, StringComparer.OrdinalIgnoreCase))
				return Default.LoadFromAssemblyName(new AssemblyName(name.Name!));
			if (name.Name == typeof(IIs2lPlugin).Assembly.GetName().Name)
				return typeof(IIs2lPlugin).Assembly;
			if (name.Name == Is2l.Host.HostContract.AssemblyName)
				return typeof(Is2l.Host.IHost).Assembly;
			if (resolver?.ResolveAssemblyToPath(name) is { } path)
				return LoadFromAssemblyPath(path);
			var local = Path.Combine(folder, name.Name + ".dll");
			return File.Exists(local) ? LoadFromAssemblyPath(local) : null;
		}

		protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
		{
			if (plugin is null || !plugin.Manifest.ShipsNative || !plugin.Signature.Trusted)
				return IntPtr.Zero;
			if (PluginHost2.NativeFile(plugin, rid, unmanagedDllName) is { } own)
				return LoadUnmanagedDllFromPath(own);
			return resolver?.ResolveUnmanagedDllToPath(unmanagedDllName) is { } path ? LoadUnmanagedDllFromPath(path) : IntPtr.Zero;
		}
	}

	private sealed class Context : IPluginContext2
	{
		private readonly PluginLoader owner;
		private readonly InstalledPlugin plugin;

		public Context(PluginLoader owner, InstalledPlugin plugin, string dataFolder)
		{
			this.owner = owner;
			this.plugin = plugin;
			DataFolder = dataFolder;
			store = new JsonSettingsStore(Path.Combine(dataFolder, "settings.json"));
			Storage = new FolderStorage(Path.Combine(dataFolder, "storage"));
			GrantedPermissions = owner.Consent.Granted(plugin.Manifest, owner.host.Revoked);
			Capabilities = PluginHost2.Capabilities(owner.registry.Head, PluginHost2.CoreNativeBuild);
			Process = GrantedPermissions.Contains(Permissions.ProcessExternal) && owner.registry.Head == PluginApi.HeadDesktop
				? new ConfirmedProcessLauncher(plugin.Manifest.Name, owner.host.ConfirmLaunch) : null;
		}

		private readonly JsonSettingsStore store;

		public IHostCapabilities Capabilities { get; }

		public IReadOnlyList<string> GrantedPermissions { get; }

		public ISettingsStore SettingsStore => store;

		public IPluginStorage Storage { get; }

		public IReadOnlyList<string> DataFiles(string dataType) => PluginHost2.DataFiles(plugin, dataType);

		private GatedCore? gatedCore;

		private ReadOnlyDocuments? readOnlyDocuments;

		public ICoreAccess? Core(string system)
		{
			if (owner.host.Core(system) is not { } core)
				return null;
			lock (this)
				return gatedCore = GatedCore.Reuse(gatedCore, core, GrantedPermissions);
		}

		public IDocuments Documents
		{
			get
			{
				if (!GrantedPermissions.Contains(Permissions.DocumentsRead) || owner.host.Documents() is not { } d)
					throw new NotSupportedException(PluginApi.Unsupported);
				if (GrantedPermissions.Contains(Permissions.DocumentsWrite) || PluginHost2.ProofPlant == "dk-documents-writable")
					return d;
				lock (this)
					return readOnlyDocuments = ReadOnlyDocuments.Reuse(readOnlyDocuments, d);
			}
		}

		public IRe Re => owner.host.Re() ?? throw new NotSupportedException(PluginApi.Unsupported);

		public IProcessLauncher? Process { get; }

		public Task<VerbReply> SendVerbAsync(string verb, JsonElement args, CancellationToken cancellationToken) =>
			PluginVerbs.Refusal(verb, GrantedPermissions) is { } refused && PluginHost2.ProofPlant != "dk-verb-ungated" ? Task.FromResult(refused) : owner.host.SendVerb(verb, args, cancellationToken);

		public void RegisterSystem(SystemSpec system)
		{
			ArgumentNullException.ThrowIfNull(system);
			if (closed)
				throw new InvalidOperationException("systems can only be added while the plug-in registers");
			if (!PluginManifest.IdOk(system.Id) || owner.Systems.Any(s => s.Id == system.Id))
				throw new ArgumentException($"the system id {system.Id} is not usable or is taken");
			owner.Systems.Add(system);
		}

		public IReadOnlyDictionary<string, JsonElement> Extensions => plugin.Manifest.Extensions;

		public string PluginId => plugin.Manifest.Id;

		public string Head => owner.registry.Head;

		public string FrameVersion => PluginApi.FrozenFrame;

		public int ApiVersion => PluginApi.Version;

		public string PluginFolder => plugin.Folder;

		public string DataFolder { get; }

		public PluginGame? Game => owner.host.Game();

		public IReadOnlyDictionary<string, string> Settings => store.Snapshot;

		private bool closed;

		public List<LoadedPanel> Panels { get; } = [];

		public List<LoadedAutoMode> Modes { get; } = [];

		public void Close() => closed = true;

		public void AddPanel(PanelSpec panel)
		{
			ArgumentNullException.ThrowIfNull(panel);
			if (closed)
				throw new InvalidOperationException("panels can only be added while the plug-in registers");
			Panels.Add(new LoadedPanel(PluginId, plugin.Manifest.Name, panel) { Folders = [plugin.Folder, DataFolder] });
		}

		public void AddAutoMode(AutoModeSpec mode)
		{
			ArgumentNullException.ThrowIfNull(mode);
			if (closed)
				throw new InvalidOperationException("auto modes can only be added while the plug-in registers");
			Modes.Add(new LoadedAutoMode(PluginId, mode));
		}

		public Task<byte[]?> ReadMemoryAsync(ulong address, int length) =>
			plugin.Manifest.SchemaVersion >= 2 && !GrantedPermissions.Contains(Permissions.MemoryRead) && PluginHost2.ProofPlant != "dk-memory-ungated" ? Task.FromResult<byte[]?>(null) : owner.host.ReadMemory(address, length);

		public void Log(string message)
		{
			lock (owner.log)
				owner.log.Add($"{plugin.Manifest.Name}: {message}");
		}
	}
}
