using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Isleep2late.Files.Services.Plugins;

namespace Isleep2late.Files.Desktop;

public static class PluginCommand
{
	public const string AddFlag = "--add-plugin";
	public const string RemoveFlag = "--remove-plugin";
	public const string ReportFlag = "--plugins-report";
	public const string MoveFlag = "--plugin-move";
	public const string ResetOrderFlag = "--plugin-reset-order";
	public const string UnstarWord = "unstar";
	public const string HideFlag = "--plugin-hide";
	public const string ShowFlag = "--plugin-show";
	public const string ShowAllFlag = "--plugin-show-all";
	public const string StarFlag = "--plugin-star";
	public const string UnstarFlag = "--plugin-unstar";
	public const string UpdateFlag = "--plugin-update";
	public const string OnlySignedFlag = "--plugin-only-signed";
	public const string VersionFlag = "--version";
	public const string HelpFlag = "--help";

	private static readonly string[] Flags = [AddFlag, RemoveFlag, ReportFlag, MoveFlag, ResetOrderFlag, HideFlag, ShowFlag, ShowAllFlag, StarFlag, UnstarFlag, UpdateFlag, OnlySignedFlag, VersionFlag, HelpFlag];

	public const string NotForThisHead = "not for this device";

	public static string? OpenedFileMessage { get; private set; }

	public static Func<TextWriter, int>? ExtraReport { get; set; }
	public static bool OpenedFileOk { get; private set; }

	public static bool Relayed(string path, TextWriter output)
	{
		if (RelayedExit(path, output) is not { } code)
			return false;
		if (code != 0)
			Environment.ExitCode = code;
		return true;
	}

	public static int? RelayedExit(string path, TextWriter output)
	{
		try
		{
			if (PluginOpenRelay.Send(PluginRegistry.Shared.Store.Root, path) is not { } reply)
				return null;
			var (ok, message) = PluginOpenRelay.Read(reply);
			output.WriteLine(PluginOpenRelay.HandedOver + message);
			return ok ? 0 : PluginOpenRelay.RefusedExit;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or TypeInitializationException)
		{
			return null;
		}
	}

	public static string OpenInRunningApp(string path)
	{
		Install(path, false);
		return OpenedFileMessage ?? "";
	}

	public static void Open(string path) => Install(path, true);

	private static void Install(string path, bool appStarting)
	{
		OpenedFileOk = false;
		try
		{
			var registry = PluginRegistry.Shared;
			registry.Store.AppStarting = appStarting;
			try
			{
				(OpenedFileOk, OpenedFileMessage) = registry.InstallFile(path);
			}
			finally
			{
				registry.Store.AppStarting = false;
			}
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or TypeInitializationException)
		{
			OpenedFileMessage = PluginStore.NotInstalled(ex.Message);
		}
	}

	private static (bool Ok, string Message) WithAppState(PluginRegistry registry, bool noAppRunning, Func<(bool Ok, string Message)> act)
	{
		registry.Store.AppStarting = noAppRunning;
		try
		{
			return act();
		}
		finally
		{
			registry.Store.AppStarting = false;
		}
	}

	public static bool NoAppRunning(PluginRegistry registry) => !PluginOpenRelay.Running(registry.Store.Root);

	public static bool Asked(string[] args) =>
		args.Length > 0 && (Flags.Contains(args[0]) || args[0].StartsWith("--", StringComparison.Ordinal));

	public static int Run(string[] args, TextWriter output)
	{
		try
		{
			return RunChecked(args, output);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or NotSupportedException or TypeInitializationException)
		{
			output.WriteLine($"The plug-in command did not finish: {ex.GetType().Name}: {PluginStore.Reason((ex.InnerException ?? ex).Message)}. Nothing more was changed.");
			return 1;
		}
	}

	private static int RunChecked(string[] args, TextWriter output)
	{
		var registry = PluginRegistry.Shared;
		switch (args[0])
		{
			case AddFlag when args.Length == 2:
			{
				var (ok, message) = WithAppState(registry, NoAppRunning(registry), () => registry.InstallFile(Path.GetFullPath(args[1])));
				output.WriteLine(message);
				return ok ? 0 : 1;
			}
			case RemoveFlag when args.Length == 2:
			{
				var (ok, message) = WithAppState(registry, NoAppRunning(registry), () => PluginPanelActions.Remove(registry, args[1]));
				output.WriteLine(message);
				return ok ? 0 : 1;
			}
			case ReportFlag when args.Length == 1:
				return Report(registry, output);
			case MoveFlag when args.Length == 3 && PanelOrder.TryStep(args[2], out var step):
			{
				var before = registry.Order.ToList();
				var stars = registry.Favourites.ToList();
				var rows = PanelRows(registry, PanelsOf(registry));
				output.WriteLine(registry.MoveRow(rows, args[1], step));
				return before.SequenceEqual(registry.Order) && stars.SequenceEqual(registry.Favourites) ? 1 : 0;
			}
			case ResetOrderFlag when args.Length == 1 || (args.Length == 2 && args[1] == UnstarWord):
			{
				var unstar = args.Length == 2;
				output.WriteLine(registry.ResetOrder(unstar));
				return registry.Order.Count == 0 && (!unstar || registry.Favourites.Count == 0) ? 0 : 1;
			}
			case HideFlag or ShowFlag when args.Length == 2:
			{
				var want = args[0] == ShowFlag;
				output.WriteLine(registry.SetShown(args[1], want));
				return registry.IsSetShown(args[1]) == want ? 0 : 1;
			}
			case ShowAllFlag when args.Length == 1:
				output.WriteLine(registry.ShowAll());
				return 0;
			case StarFlag or UnstarFlag when args.Length == 2:
			{
				var want = args[0] == StarFlag;
				output.WriteLine(registry.SetFavourite(args[1], want));
				return registry.IsFavourite(args[1]) == want ? 0 : 1;
			}
			case UpdateFlag when args.Length == 3:
			{
				var (ok, message) = PluginPanelActions.UpdateFromFile(registry, args[1], Path.GetFullPath(args[2]));
				output.WriteLine(message);
				return ok ? 0 : 1;
			}
			case OnlySignedFlag when args.Length == 2 && args[1] is "on" or "off":
			{
				var want = args[1] == "on";
				output.WriteLine(registry.Store.SetOnlySigned(want));
				return registry.Store.OnlySigned == want ? 0 : 1;
			}
			case VersionFlag when args.Length == 1:
				output.WriteLine($"{Services.HostInfo.ProductName} {Services.HostInfo.ProductVersion}: frame {Services.FrameVersion.Value}, plug-in API {Isleep2late.Plugins.PluginApi.Version}");
				return 0;
			case HelpFlag when args.Length == 1:
				Usage(output);
				return 0;
			default:
				Usage(output);
				return 2;
		}
	}

	public static void Usage(TextWriter output)
	{
		var exe = Services.HostInfo.ExecutableName;
		var ext = PluginStore.Extension;
		output.WriteLine($"usage: {exe}                                    open the window");
		output.WriteLine($"       {exe} <file{ext}>                    add the plug-in, then open the window");
		output.WriteLine($"       {exe} {AddFlag} <file{ext}>");
		output.WriteLine($"       {exe} {UpdateFlag} <plug-in id> <file{ext}>");
		output.WriteLine($"       {exe} {RemoveFlag} <plug-in id>");
		output.WriteLine($"       {exe} {HideFlag} <plug-in id> | {ShowFlag} <plug-in id> | {ShowAllFlag}");
		output.WriteLine($"       {exe} {StarFlag} <plug-in id> | {UnstarFlag} <plug-in id>");
		output.WriteLine($"       {exe} {MoveFlag} <panel id> up|down|top|bottom");
		output.WriteLine($"       {exe} {ResetOrderFlag} [{UnstarWord}]");
		output.WriteLine($"       {exe} {OnlySignedFlag} on|off");
		output.WriteLine($"       {exe} {ReportFlag} | {VersionFlag} | {HelpFlag}");
		output.WriteLine("       any other argument prints this text and ends with exit code 2");
		output.WriteLine(FramePanelRows.CommandLineScope);
	}

	private static IReadOnlyList<LoadedPanel> PanelsOf(PluginRegistry registry)
	{
		var loader = new PluginLoader(registry, new PluginHostServices());
		loader.LoadAll();
		return loader.Panels;
	}

	public static IReadOnlyList<OrderRow> PanelRows(PluginRegistry registry, IReadOnlyList<LoadedPanel> panels) =>
		FramePanelRows.Rows(registry, panels);

	private static int Report(PluginRegistry registry, TextWriter output)
	{
		output.WriteLine($"{Services.HostInfo.ProductName} {Services.HostInfo.ProductVersion}: frame {Services.FrameVersion.Value}, plug-in API {Isleep2late.Plugins.PluginApi.Version}, head {registry.Head}, store {registry.Store.RootPath}");
		foreach (var row in registry.Rows())
			output.WriteLine($"plugin {row.Id} | {row.Kind} | {row.Version} | {row.Source} | {(row.Shown ? "shown" : "hidden")}{(registry.IsFavourite(row.Id) ? " | favourite " + (PluginFavourites.IndexOf(registry.Favourites, row.Id) + 1) : "")}{(row.Installed is { } inst ? " | " + inst.Signature.Text : "")}{(row.Installed is { } made && !made.Manifest.RunsOn(registry.Head) ? " | " + NotForThisHead : "")}");
		foreach (var problem in registry.Problems)
			output.WriteLine("problem " + problem);
		var failed = 0;
		foreach (var name in PluginParts.PartAssemblies)
		{
			try
			{
				var asm = Assembly.Load(new AssemblyName(name));
				output.WriteLine($"part {name} {asm.GetName().Version} {(string.IsNullOrEmpty(asm.Location) ? "(no path)" : asm.Location)}");
			}
			catch (Exception ex) when (ex is FileNotFoundException or FileLoadException or BadImageFormatException)
			{
				failed++;
				output.WriteLine($"part {name} did not load: {ex.Message}");
			}
		}
		failed += ExtraReport?.Invoke(output) ?? 0;
		foreach (var line in PluginParts.Messages)
			output.WriteLine("resolver " + line);
		foreach (var line in PluginSeeds.Messages)
			output.WriteLine(line.StartsWith("bundled ", StringComparison.Ordinal) ? line : "bundled " + line);
		foreach (var entry in PluginSetAside.List(registry.Store))
			output.WriteLine($"set-aside {entry.Key} {PluginSetAside.Line(entry)}");
		var loader = new PluginLoader(registry, new PluginHostServices());
		loader.LoadAll();
		foreach (var line in loader.Log.Where(l => l.Contains("host contract", StringComparison.Ordinal)))
			output.WriteLine("host " + line);
		foreach (var panel in loader.Panels)
			output.WriteLine($"panel {panel.PluginId} {panel.Spec.Id} \"{panel.Spec.Title}\"");
		output.WriteLine(registry.Order.Count == 0 ? "order none saved: the panels are in the built-in order" : $"order saved {registry.Order.Count}: {string.Join(",", registry.Order)}");
		var place = 0;
		foreach (var row in registry.ArrangedRows(PanelRows(registry, loader.Panels)))
			output.WriteLine($"place {++place} | {row.Key} | {(row.Shown ? "shown" : "hidden")}{(registry.IsFavourite(row.PluginId) ? " | favourite" : "")} | {row.Title}");
		foreach (var mode in loader.AutoModes)
			output.WriteLine($"script {mode.PluginId} {mode.Spec.Id} \"{mode.Spec.Title}\"");
		foreach (var line in loader.Log)
			output.WriteLine("loader " + line);
		return failed == 0 ? 0 : 1;
	}
}
