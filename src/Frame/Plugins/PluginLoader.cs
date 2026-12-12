using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Threading.Tasks;
using Isleep2late.Plugins;

namespace Isleep2late.Files.Services.Plugins;

public sealed record LoadedPanel(string PluginId, string PluginName, PanelSpec Spec);

public sealed record LoadedScript(string PluginId, AutoModeSpec Spec);

public sealed class PluginHostServices
{
	public Func<PluginGame?> Subject { get; init; } = () => null;

	public Func<ulong, int, Task<byte[]?>> ReadMemory { get; init; } = (_, _) => Task.FromResult<byte[]?>(null);
}

public sealed class PluginLoader
{
	private readonly PluginRegistry registry;
	private readonly PluginHostServices host;
	private readonly List<LoadedPanel> panels = [];
	private readonly List<LoadedScript> scripts = [];
	private readonly List<string> log = [];
	private bool loaded;

	public PluginLoader(PluginRegistry registry, PluginHostServices host)
	{
		this.registry = registry;
		this.host = host;
	}

	public IReadOnlyList<LoadedPanel> Panels => panels;

	public IReadOnlyList<LoadedScript> Scripts => scripts;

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
		foreach (var plugin in registry.Active(PluginKind.Panel))
		{
			var guarded = marker is not null && Guard(marker, plugin.Manifest.Id);
			LoadOne(plugin);
			if (guarded)
				Guard(marker!, null);
		}
	}

	public const string LoadingFile = "loading";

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
		try
		{
			var path = plugin.FilePath(m.Assembly!);
			var alc = new PluginLoadContext(path);
			var asm = alc.LoadFromAssemblyPath(path);
			var types = asm.GetExportedTypes().Where(t => typeof(IIs2lPlugin).IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false }).ToList();
			if (types.Count == 0)
			{
				AddLog($"{m.Name}: {m.Assembly} has no public class that implements IIs2lPlugin");
				return;
			}
			var dataFolder = Path.Combine(registry.Store.Root, "data", m.Id);
			Directory.CreateDirectory(dataFolder);
			var context = new Context(this, plugin, dataFolder);
			try
			{
				foreach (var type in types)
				{
					var instance = (IIs2lPlugin) Activator.CreateInstance(type)!;
					instance.Register(context);
				}
			}
			finally
			{
				context.Close();
			}
			panels.AddRange(context.Panels);
			scripts.AddRange(context.Scripts);
			if (context.Panels.Count > 0)
				registry.MarkPanelLive(m.Id);
			AddLog($"{m.Name} {m.Version}: loaded");
		}
		catch (Exception ex)
		{
			AddLog($"{m.Name} {m.Version}: did not load and was skipped ({ex.GetType().Name}: {ex.Message})");
		}
	}

	private sealed class PluginLoadContext : AssemblyLoadContext
	{
		private readonly AssemblyDependencyResolver? resolver;
		private readonly string folder;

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
			if (resolver?.ResolveAssemblyToPath(name) is { } path)
				return LoadFromAssemblyPath(path);
			var local = Path.Combine(folder, name.Name + ".dll");
			return File.Exists(local) ? LoadFromAssemblyPath(local) : null;
		}

		protected override IntPtr LoadUnmanagedDll(string unmanagedDllName) =>
			resolver?.ResolveUnmanagedDllToPath(unmanagedDllName) is { } path ? LoadUnmanagedDllFromPath(path) : IntPtr.Zero;
	}

	private sealed class Context : IPluginContext
	{
		private readonly PluginLoader owner;
		private readonly InstalledPlugin plugin;

		public Context(PluginLoader owner, InstalledPlugin plugin, string dataFolder)
		{
			this.owner = owner;
			this.plugin = plugin;
			DataFolder = dataFolder;
		}

		public string PluginId => plugin.Manifest.Id;

		public string Head => owner.registry.Head;

		public string FrameVersion => AppVersion.Value;

		public int ApiVersion => PluginApi.Version;

		public string PluginFolder => plugin.Folder;

		public string DataFolder { get; }

		public PluginGame? Game => owner.host.Subject();

		public IReadOnlyDictionary<string, string> Settings { get; } = new Dictionary<string, string>();

		private bool closed;

		public List<LoadedPanel> Panels { get; } = [];

		public List<LoadedScript> Scripts { get; } = [];

		public void Close() => closed = true;

		public void AddPanel(PanelSpec panel)
		{
			ArgumentNullException.ThrowIfNull(panel);
			if (closed)
				throw new InvalidOperationException("panels can only be added while the plug-in registers");
			Panels.Add(new LoadedPanel(PluginId, plugin.Manifest.Name, panel));
		}

		public void AddAutoMode(AutoModeSpec mode)
		{
			ArgumentNullException.ThrowIfNull(mode);
			if (closed)
				throw new InvalidOperationException("scripts can only be added while the plug-in registers");
			Scripts.Add(new LoadedScript(PluginId, mode));
		}

		public Task<byte[]?> ReadMemoryAsync(ulong address, int length) => owner.host.ReadMemory(address, length);

		public void Log(string message)
		{
			lock (owner.log)
				owner.log.Add($"{plugin.Manifest.Name}: {message}");
		}
	}
}
