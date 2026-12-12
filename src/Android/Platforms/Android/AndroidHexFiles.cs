using Android.Content;
using Isleep2late.Files.Services.HexTool;
using AApplication = Android.App.Application;
using Uri = Android.Net.Uri;

namespace Isleep2late.Files.Platforms.Android;

public sealed class AndroidHexFiles : IHexFiles
{
	private static ContentResolver Resolver() =>
		AApplication.Context.ContentResolver ?? throw new IOException("The system's file access is not there.");

	private static Uri Location(HexPickedFile file) =>
		Uri.Parse(file.Token) ?? throw new IOException($"{file.Name} has no location to open.");

	public async Task<HexPickedFile?> PickAsync()
	{
		var intent = new Intent(Intent.ActionOpenDocument);
		intent.AddCategory(Intent.CategoryOpenable);
		intent.SetType("*/*");
		intent.PutExtra(Intent.ExtraAllowMultiple, false);
		intent.AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission | ActivityFlags.GrantPersistableUriPermission);
		var uri = await SafBridge.PickAsync(intent);
		if (uri is null)
			return null;
		Keep(uri);
		var (name, size) = Describe(uri);
		return new HexPickedFile(name, uri.ToString()!, size);
	}

	public Stream OpenRead(HexPickedFile file)
	{
		try
		{
			return Resolver().OpenInputStream(Location(file)) ?? throw new IOException($"{file.Name} could not be opened for reading.");
		}
		catch (Java.Lang.Exception ex)
		{
			throw new IOException($"{file.Name} could not be opened for reading ({ex.Message}).", ex);
		}
	}

	public void WriteExact(HexPickedFile file, string sourcePath)
	{
		try
		{
			Write(file, sourcePath);
		}
		catch (Java.Lang.Exception ex)
		{
			throw new IOException($"{file.Name} could not be written ({ex.Message}).", ex);
		}
	}

	private static void Write(HexPickedFile file, string sourcePath)
	{
		var resolver = Resolver();
		var uri = Location(file);
		using var input = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
		if (WriteInPlace(resolver, uri, input))
			return;
		input.Position = 0;
		using var pfd = resolver.OpenFileDescriptor(uri, "wt") ?? throw new IOException($"{file.Name} could not be opened for writing.");
		using var output = new Java.IO.FileOutputStream(pfd.FileDescriptor);
		var buffer = new byte[1 << 20];
		int read;
		while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
			output.Write(buffer, 0, read);
		output.Flush();
	}

	private static bool WriteInPlace(ContentResolver resolver, Uri uri, Stream input)
	{
		FileStream? output = null;
		try
		{
			using var pfd = resolver.OpenFileDescriptor(uri, "rw");
			if (pfd is null)
				return false;
			var fd = pfd.DetachFd();
			output = new FileStream(new Microsoft.Win32.SafeHandles.SafeFileHandle((IntPtr)fd, ownsHandle: true), FileAccess.ReadWrite, 0);
			if (!output.CanSeek)
			{
				output.Dispose();
				return false;
			}
		}
		catch (Exception ex) when (ex is Java.Lang.Exception or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
		{
			output?.Dispose();
			return false;
		}
		using (output)
		{
			output.Position = 0;
			input.CopyTo(output, 1 << 20);
			output.SetLength(output.Position);
			output.Flush(true);
		}
		return true;
	}

	public async Task<string?> ExportAsync(string sourcePath, string suggestedName)
	{
		var intent = new Intent(Intent.ActionCreateDocument);
		intent.AddCategory(Intent.CategoryOpenable);
		intent.SetType("application/octet-stream");
		intent.PutExtra(Intent.ExtraTitle, suggestedName);
		var uri = await SafBridge.PickAsync(intent);
		if (uri is null)
			return null;
		await Task.Run(() =>
		{
			using var output = Resolver().OpenOutputStream(uri, "wt") ?? throw new IOException("The chosen place could not be opened for writing.");
			using var input = File.OpenRead(sourcePath);
			input.CopyTo(output, 1 << 20);
			output.Flush();
		});
		return Describe(uri).Name;
	}

	private static void Keep(Uri uri)
	{
		try
		{
			AApplication.Context.ContentResolver?.TakePersistableUriPermission(uri, ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission);
			return;
		}
		catch (Java.Lang.Exception)
		{
		}
		try
		{
			AApplication.Context.ContentResolver?.TakePersistableUriPermission(uri, ActivityFlags.GrantReadUriPermission);
		}
		catch (Java.Lang.Exception)
		{
		}
	}

	private static (string Name, long? Size) Describe(Uri uri)
	{
		string? name = null;
		long? size = null;
		try
		{
			using var cursor = AApplication.Context.ContentResolver?.Query(uri, null, null, null, null);
			if (cursor is not null && cursor.MoveToFirst())
			{
				var n = cursor.GetColumnIndex(global::Android.Provider.IOpenableColumns.DisplayName);
				if (n >= 0 && !cursor.IsNull(n))
					name = cursor.GetString(n);
				var s = cursor.GetColumnIndex(global::Android.Provider.IOpenableColumns.Size);
				if (s >= 0 && !cursor.IsNull(s))
					size = cursor.GetLong(s);
			}
		}
		catch (Java.Lang.Exception)
		{
		}
		return (string.IsNullOrEmpty(name) ? uri.LastPathSegment ?? "file" : name, size is >= 0 ? size : null);
	}
}
