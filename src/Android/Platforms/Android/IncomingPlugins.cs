using Android.Content;
using Android.Provider;
using Android.Widget;
using Isleep2late.Files.Services.Plugins;
using Isleep2late.Files.Views;
using AApplication = Android.App.Application;
using Uri = Android.Net.Uri;

namespace Isleep2late.Files.Platforms.Android;

public static class IncomingPlugins
{
	public const string DoneExtra = "is2l.devkit.incoming.done";

	public const long MaxBytes = 1L * 1024 * 1024 * 1024;

	public static string CacheRoot => Path.Combine(Microsoft.Maui.Storage.FileSystem.CacheDirectory, "incoming");

	public static string NotAPackage(string name) =>
		$"{name} is not a plug-in package: a plug-in file is named *{PluginStore.Extension}. Nothing was changed.";

	public static string TooLarge(string name) =>
		$"{name} is larger than {MaxBytes / (1024 * 1024)} MiB, so it was not opened. Nothing was changed.";

	public static bool Handle(Intent? intent)
	{
		if (intent is null || intent.Action != Intent.ActionView || intent.GetBooleanExtra(DoneExtra, false))
			return false;
		if (intent.Data is not { } uri || uri.Scheme is not ("content" or "file"))
			return false;
		intent.PutExtra(DoneExtra, true);
		var typed = string.Equals(intent.Type, PluginPanelActions.MimeType, StringComparison.OrdinalIgnoreCase);
		_ = Task.Run(() => Tell(Install(uri, typed)));
		return true;
	}

	private static string Install(Uri uri, bool typed)
	{
		var name = NameOf(uri);
		if (!typed && !PluginPanelActions.IsPackageName(name))
			return NotAPackage(name);
		var temp = Path.Combine(CacheRoot, "plugin-" + Guid.NewGuid().ToString("N")[..8] + PluginStore.Extension);
		try
		{
			Directory.CreateDirectory(CacheRoot);
			var resolver = AApplication.Context.ContentResolver ?? throw new IOException("The system's file access is not there.");
			using (var input = resolver.OpenInputStream(uri) ?? throw new FileNotFoundException(name))
			using (var output = File.Create(temp))
			{
				var buffer = new byte[1 << 20];
				long total = 0;
				int read;
				while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
				{
					total += read;
					if (total > MaxBytes)
						return TooLarge(name);
					output.Write(buffer, 0, read);
				}
			}
			return PluginRegistry.Shared.InstallFile(temp).Message;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Java.Lang.Exception)
		{
			return $"{name} could not be read ({ex.Message}). Nothing was changed.";
		}
		finally
		{
			try
			{
				File.Delete(temp);
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
			}
		}
	}

	private static string NameOf(Uri uri)
	{
		try
		{
			using var cursor = AApplication.Context.ContentResolver?.Query(uri, [IOpenableColumns.DisplayName], null, null, null);
			if (cursor is not null && cursor.MoveToFirst() && cursor.GetString(0) is { Length: > 0 } shown)
				return Path.GetFileName(shown);
		}
		catch (Exception ex) when (ex is Java.Lang.Exception or InvalidOperationException)
		{
		}
		return Path.GetFileName(uri.LastPathSegment ?? "") is { Length: > 0 } last ? last : "file";
	}

	private static void Tell(string line)
	{
		FramePhone.Say(line);
		MainThread.BeginInvokeOnMainThread(() =>
		{
			try
			{
				Toast.MakeText(AApplication.Context, line, ToastLength.Long)?.Show();
			}
			catch (Exception ex) when (ex is Java.Lang.Exception or InvalidOperationException)
			{
			}
		});
	}
}
