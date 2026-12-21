using Isleep2late.Files.Services.Documents;
using Isleep2late.Files.Services.HexTool;
using Isleep2late.Files.Services.MemoryTools;
using Isleep2late.Files.Services.Plugins;
using Isleep2late.Plugins;

namespace Isleep2late.Files.Views;

public static class FramePhone
{
	public const string OpenedFileKind = "file";

	private static PluginLoader? loader;
	private static string startProblem = "";

	public static IReadOnlyList<string> Log => loader?.Log ?? (startProblem.Length == 0 ? [] : [startProblem]);

	public static IReadOnlyList<LoadedPanel> Panels => loader?.Panels ?? [];

	public static string LastLine { get; private set; } = "";

	public static event Action<string>? Said;

	public static void Say(string line)
	{
		LastLine = line;
		Said?.Invoke(line);
	}

	public static string TakeLastLine()
	{
		var line = LastLine;
		LastLine = "";
		return line;
	}

	public static IReadOnlyList<BundledAddon> PackagedAddons()
	{
		var list = new List<BundledAddon>();
		try
		{
			string index;
			using (var s = FileSystem.OpenAppPackageFileAsync(PluginSeeds.FolderName + "/" + PluginSeeds.IndexFile).GetAwaiter().GetResult())
			using (var reader = new StreamReader(s))
				index = reader.ReadToEnd();
			foreach (var name in PluginSeeds.IndexNames(index))
			{
				using var s = FileSystem.OpenAppPackageFileAsync(PluginSeeds.FolderName + "/" + name).GetAwaiter().GetResult();
				using var ms = new MemoryStream();
				s.CopyTo(ms);
				list.Add(new BundledAddon(name, ms.ToArray()));
			}
		}
		catch (Exception)
		{
		}
		return list;
	}

	public static void Start()
	{
		PluginSeeds.SeedAtStart(PackagedAddons());
		try
		{
			var made = new PluginLoader(PluginRegistry.Shared, new PluginHostServices
			{
				Game = OpenedFile,
				ReadMemory = ReadOpenedFile,
				Core = KitCores.For,
				Documents = () => FilesPage.Shared.Service,
				Consent = new PluginConsent(PluginRegistry.Shared.Store.Root),
			});
			made.LoadAll();
			PluginScripts.Wire(PluginRegistry.Shared);
			loader = made;
		}
		catch (Exception ex)
		{
			loader = null;
			startProblem = $"Plug-ins did not load: {ex.GetType().Name}: {ex.Message}";
		}
	}

	public static ILiveMemory OpenFileMemory() => new DelegateMemory(
		KitCores.OpenFile,
		() => HexEditorPage.OpenSession?.Document is not null,
		() => HexEditorPage.OpenSession?.Document is { } doc ? [new MemoryRegion("File", 0, (ulong) doc.Length)] : [],
		(address, length, _) => ReadOpenedFile(address, length),
		(address, data, _) => WriteOpenedFile(address, data));

	private static Task<bool> WriteOpenedFile(ulong address, byte[] data)
	{
		bool Write()
		{
			if (HexEditorPage.OpenSession?.Document is not { } doc || address + (ulong) data.Length > (ulong) doc.Length)
				return false;
			try
			{
				doc.Overwrite((long) address, data);
				return true;
			}
			catch (Exception ex) when (HexSession.Expected(ex))
			{
				return false;
			}
		}
		return MainThread.IsMainThread ? Task.FromResult(Write()) : MainThread.InvokeOnMainThreadAsync(Write);
	}

	private static PluginGame? OpenedFile() =>
		HexEditorPage.OpenSession?.Document is { } doc ? new PluginGame(OpenedFileKind, doc.SourcePath ?? doc.DisplayName, "") : null;

	private static Task<byte[]?> ReadOpenedFile(ulong address, int length)
	{
		byte[]? Read()
		{
			if (HexEditorPage.OpenSession?.Document is not { } doc || length <= 0 || length > 16 * 1024 * 1024 || address >= (ulong) doc.Length)
				return null;
			try
			{
				return doc.ReadBytes((long) address, (int) Math.Min(length, doc.Length - (long) address));
			}
			catch (Exception ex) when (HexSession.Expected(ex))
			{
				return null;
			}
		}
		return MainThread.IsMainThread ? Task.FromResult(Read()) : MainThread.InvokeOnMainThreadAsync(Read);
	}
}
