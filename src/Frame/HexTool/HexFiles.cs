using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace Isleep2late.Files.Services.HexTool;

public readonly record struct HexPickedFile(string Name, string Token, long? Length);

public interface IHexFiles
{
	Task<HexPickedFile?> PickAsync();

	Stream OpenRead(HexPickedFile file);

	void WriteExact(HexPickedFile file, string sourcePath);

	Task<string?> ExportAsync(string sourcePath, string suggestedName);
}

public sealed class HexSourceChangedException(string message) : InvalidOperationException(message);

public static class HexPaths
{
	[DllImport("libc", EntryPoint = "open", SetLastError = true)]
	private static extern int OpenNative([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

	public static string NotAFile(string path) =>
		$"{Path.GetFileName(path)} is a pipe, a socket or a device, not a file with stored bytes, so it was not opened";

	public static bool IsPlainFile(string path)
	{
		if (OperatingSystem.IsWindows())
			return true;
		var apple = OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst() || OperatingSystem.IsTvOS();
		var flags = apple ? 0x4 | 0x1000000 : 0x800 | 0x80000;
		int fd;
		try
		{
			fd = OpenNative(path, flags);
		}
		catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
		{
			return true;
		}
		if (fd < 0)
			return true;
		var handle = new SafeFileHandle((IntPtr)fd, true);
		try
		{
			using var stream = new FileStream(handle, FileAccess.Read, 1);
			if (!stream.CanSeek)
				return false;
			return stream.Length > 0 || stream.ReadByte() < 0;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
		{
			return true;
		}
		finally
		{
			handle.Dispose();
		}
	}

	public static SafeFileHandle OpenRead(string path)
	{
		if (!IsPlainFile(path))
			throw new IOException(NotAFile(path) + ".");
		return File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
	}

	public static bool IsLink(string path)
	{
		try
		{
			return new FileInfo(path).LinkTarget is not null;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return false;
		}
	}

	public static string Target(string fullPath)
	{
		var info = new FileInfo(fullPath);
		if (info.LinkTarget is null)
			return fullPath;
		return info.ResolveLinkTarget(true)?.FullName ?? fullPath;
	}

	public static bool IsReadOnly(string path)
	{
		try
		{
			return File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReadOnly) != 0;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return false;
		}
	}

	public static string ReadOnly(string path) =>
		$"{Path.GetFileName(path)} is read-only, so nothing was written to it. Clear the read-only mark first, or write another file with Save as.";
}

public sealed class HexDiscardGuard
{
	private (string Action, string Target, HexDocument Document, int Revision)? armed;

	public bool Armed => armed is not null;

	public bool Allows(HexDocument? document, string action, string target = "")
	{
		if (document is null || !document.Dirty)
		{
			armed = null;
			return true;
		}
		if (armed is { } a && a.Action == action && a.Target == target && ReferenceEquals(a.Document, document) && a.Revision == document.Revision)
		{
			armed = null;
			return true;
		}
		armed = (action, target, document, document.Revision);
		return false;
	}

	public void Disarm() => armed = null;
}
