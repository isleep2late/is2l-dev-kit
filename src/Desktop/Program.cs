using System;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia;
using Isleep2late.Files.Services;
using Isleep2late.Files.Services.Plugins;

namespace Isleep2late.Files.Desktop;

public static partial class Program
{
	[STAThread]
	public static int Main(string[] args)
	{
		if (PluginPanelActions.OpenedFile(args) is { } openedPlugin)
		{
			if (PluginCommand.Relayed(openedPlugin, Console.Out))
				return 0;
			PluginCommand.Open(openedPlugin);
			args = [];
		}
		if (args.Length > 0 && !PluginCommand.Asked(args))
		{
			AttachConsoleForCommandLine();
			PluginCommand.Usage(Console.Out);
			return 2;
		}
		PluginSeeds.SeedAtStart(PluginSeeds.FromFolder(PluginSeeds.DesktopFolder));
		PluginParts.Hook(static () => PluginRegistry.Shared, probe: !PluginCommand.Asked(args));
		if (PluginCommand.Asked(args))
		{
			AttachConsoleForCommandLine();
			return PluginCommand.Run(args, Console.Out);
		}
		try
		{
			BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
		}
		catch (Exception ex)
		{
			ReportStartupFailure(ex);
			throw;
		}
		PluginParts.Confirm();
		return 0;
	}

	public static AppBuilder BuildAvaloniaApp() =>
		AppBuilder.Configure<App>()
			.UsePlatformDetect()
			.WithInterFont()
			.LogToTrace();

	public const string StartLogName = "start-failure.log";

	private static void ReportStartupFailure(Exception ex)
	{
		var parts = "";
		try
		{
			parts = PluginParts.StartFailureNote();
		}
		catch (Exception)
		{
		}
		var text = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {HostInfo.ProductName} failed to start.{Environment.NewLine}{(parts.Length == 0 ? "" : parts + Environment.NewLine)}{ex}{Environment.NewLine}";
		try
		{
			File.AppendAllText(Path.Combine(AppPaths.AppDataDirectory, StartLogName), text);
		}
		catch (Exception io) when (io is IOException or UnauthorizedAccessException)
		{
		}
		Console.Error.Write(text);
	}

	[LibraryImport("kernel32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool AttachConsole(int processId);

	private static void AttachConsoleForCommandLine()
	{
		if (!OperatingSystem.IsWindows())
			return;
		try
		{
			if (!AttachConsole(-1))
				return;
			Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
			Console.SetError(new StreamWriter(Console.OpenStandardError()) { AutoFlush = true });
		}
		catch (Exception ex) when (ex is IOException or DllNotFoundException or EntryPointNotFoundException)
		{
		}
	}
}
