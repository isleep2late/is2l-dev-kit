using System;
using System.IO;

namespace Isleep2late.Files.Services;

public static class AppPaths
{
	public static string AppDataDirectory
	{
		get
		{
#if ANDROID || IOS
			return Microsoft.Maui.Storage.FileSystem.AppDataDirectory;
#else
			var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), HostInfo.DataFolderName);
			if (!Directory.Exists(dir))
				Directory.CreateDirectory(dir);
			return dir;
#endif
		}
	}

	public static string ExecutableDirectory => AppContext.BaseDirectory;

	public static string UserFilesDirectory
	{
		get
		{
#if IOS
			var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
			return string.IsNullOrEmpty(documents) ? AppDataDirectory : documents;
#elif ANDROID
			return ExternalFilesDirectory ?? AppDataDirectory;
#else
			return AppDataDirectory;
#endif
		}
	}

	public static string? ExternalFilesDirectory
	{
		get
		{
#if ANDROID
			try
			{
				return Android.App.Application.Context.GetExternalFilesDir(null)?.AbsolutePath;
			}
			catch (Exception)
			{
				return null;
			}
#else
			return null;
#endif
		}
	}

	public static string? NativeLibraryDirectory
	{
		get
		{
#if ANDROID
			try
			{
				return Android.App.Application.Context.ApplicationInfo?.NativeLibraryDir;
			}
			catch (Exception)
			{
				return null;
			}
#else
			return null;
#endif
		}
	}
}
