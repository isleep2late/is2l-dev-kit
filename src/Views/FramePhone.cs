using Isleep2late.Files.Services.HexTool;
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

	public static void Start()
	{
		try
		{
			var made = new PluginLoader(PluginRegistry.Shared, new PluginHostServices { Subject = OpenedFile, ReadMemory = ReadOpenedFile });
			made.LoadAll();
			loader = made;
		}
		catch (Exception ex)
		{
			loader = null;
			startProblem = $"Plug-ins did not load: {ex.GetType().Name}: {ex.Message}";
		}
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
