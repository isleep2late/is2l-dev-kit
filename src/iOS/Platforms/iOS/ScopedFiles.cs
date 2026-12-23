using System.Runtime.ExceptionServices;
using Foundation;

namespace Isleep2late.Files.Platforms.iOS;

internal static class ScopedFiles
{
	public static T Read<T>(NSUrl url, Func<string, T> use) => Coordinate(url, false, use);

	public static void Write(NSUrl url, Action<string> use) => Coordinate(url, true, path =>
	{
		use(path);
		return true;
	});

	public static Stream OpenRead(NSUrl url)
	{
		var scoped = url.StartAccessingSecurityScopedResource();
		try
		{
			return Coordinate(url, false, path => new ScopedStream(path, url, scoped));
		}
		catch
		{
			if (scoped)
				url.StopAccessingSecurityScopedResource();
			throw;
		}
	}

	private static T Coordinate<T>(NSUrl url, bool write, Func<string, T> use)
	{
		var scoped = url.StartAccessingSecurityScopedResource();
		try
		{
			using var coordinator = new NSFileCoordinator();
			T result = default!;
			var ran = false;
			ExceptionDispatchInfo? failed = null;
			void Run(NSUrl at)
			{
				ran = true;
				try
				{
					result = use(at.Path ?? throw new IOException("The file has no path to open."));
				}
				catch (Exception ex)
				{
					failed = ExceptionDispatchInfo.Capture(ex);
				}
			}
			NSError? error;
			if (write)
				coordinator.CoordinateWrite(url, NSFileCoordinatorWritingOptions.ForMerging, out error, Run);
			else
				coordinator.CoordinateRead(url, NSFileCoordinatorReadingOptions.WithoutChanges, out error, Run);
			failed?.Throw();
			return ran ? result : throw new IOException(error?.LocalizedDescription ?? "The system did not give access to the file.");
		}
		finally
		{
			if (scoped)
				url.StopAccessingSecurityScopedResource();
		}
	}

	private sealed class ScopedStream(string path, NSUrl url, bool scoped)
		: FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16)
	{
		private int open = scoped ? 1 : 0;

		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);
			if (disposing && Interlocked.Exchange(ref open, 0) == 1)
				url.StopAccessingSecurityScopedResource();
		}
	}
}
