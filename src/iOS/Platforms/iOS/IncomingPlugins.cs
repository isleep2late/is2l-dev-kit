using Foundation;
using Isleep2late.Files.Services.Plugins;
using Isleep2late.Files.Views;

namespace Isleep2late.Files.Platforms.iOS;

public static class IncomingPlugins
{
	public const long MaxBytes = 1L * 1024 * 1024 * 1024;

	public static string CacheRoot => Path.Combine(FileSystem.CacheDirectory, "incoming");

	public static string NotAPackage(string name) =>
		$"{name} is not a plug-in package: a plug-in file is named *{PluginStore.Extension}. Nothing was changed.";

	public static string TooLarge(string name) =>
		$"{name} is larger than {MaxBytes / (1024 * 1024)} MiB, so it was not opened. Nothing was changed.";

	public static bool Handle(NSUrl? url)
	{
		if (url is not { IsFileUrl: true })
			return false;
		_ = Task.Run(() => Tell(Install(url)));
		return true;
	}

	private static string Install(NSUrl url)
	{
		var name = url.LastPathComponent is { Length: > 0 } last ? last : "file";
		var temp = Path.Combine(CacheRoot, "plugin-" + Guid.NewGuid().ToString("N")[..8] + PluginStore.Extension);
		try
		{
			if (!PluginPanelActions.IsPackageName(name))
				return NotAPackage(name);
			Directory.CreateDirectory(CacheRoot);
			var copied = ScopedFiles.Read(url, path =>
			{
				if (new FileInfo(path).Length > MaxBytes)
					return false;
				using var input = File.OpenRead(path);
				using var output = File.Create(temp);
				input.CopyTo(output, 1 << 20);
				return true;
			});
			return copied ? PluginRegistry.Shared.InstallFile(temp).Message : TooLarge(name);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return $"{name} could not be read ({ex.Message}). Nothing was changed.";
		}
		finally
		{
			Delete(temp);
			if (InboxCopy(url) is { } copy)
				Delete(copy);
		}
	}

	private static string? InboxCopy(NSUrl url)
	{
		var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
		var container = Path.GetFileName(Path.GetDirectoryName(documents));
		return !string.IsNullOrEmpty(container) && url.Path is { } path
			&& path.Contains($"/{container}/{Path.GetFileName(documents)}/Inbox/", StringComparison.Ordinal) ? path : null;
	}

	private static void Delete(string path)
	{
		try
		{
			File.Delete(path);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
		}
	}

	private static void Tell(string line)
	{
		FramePhone.Say(line);
		MainThread.BeginInvokeOnMainThread(async () =>
		{
			try
			{
				if (Shell.Current?.CurrentPage is { } page and not HomePage)
				{
					FramePhone.TakeLastLine();
					await page.DisplayAlertAsync(PluginsPage.PanelTitle, line, "OK");
				}
			}
			catch (Exception ex)
			{
				Ui.Failed?.Invoke("Show the plug-in answer", ex);
			}
		});
	}
}
