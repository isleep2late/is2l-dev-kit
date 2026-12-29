using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Is2l.Host;

namespace Isleep2late.Files.Services.Plugins;

public sealed class PanelDiskFile(string path, Action<string>? say = null) : IPanelFile
{
	public string Name => Path.GetFileName(path);

	public long? Length
	{
		get
		{
			try
			{
				return new FileInfo(path) is { Exists: true } info ? info.Length : null;
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				return null;
			}
		}
	}

	public string? LocalPath => path;

	public bool CanWrite => PanelFiles.Refusal(path, out _) is null;

	public Task<Stream> OpenAsync(CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		return Task.FromResult<Stream>(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, PanelFiles.Buffer, FileOptions.Asynchronous));
	}

	public Task<Stream> OpenSeekableAsync(CancellationToken token) => OpenAsync(token);

	public Task<bool> WriteAsync(Func<Stream, CancellationToken, Task> write, CancellationToken token) => PanelFiles.Replace(path, write, token, say);
}

public static class PanelFiles
{
	public const int Buffer = 81920;

	public static string? Refusal(string path, out string target)
	{
		target = path;
		try
		{
			target = Path.GetFullPath(path);
			if (new FileInfo(target).LinkTarget is not null && File.ResolveLinkTarget(target, true) is { } real)
				target = real.FullName;
			if (Directory.Exists(target))
				return $"{Path.GetFileName(path)} is a folder";
			if (Path.GetDirectoryName(target) is not { } folder || !Directory.Exists(folder))
				return $"the folder of {Path.GetFileName(path)} is not there";
			if (File.Exists(target) && File.GetAttributes(target).HasFlag(FileAttributes.ReadOnly))
				return $"{Path.GetFileName(path)} is read-only";
			return null;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
		{
			return $"{Path.GetFileName(path)} cannot be written ({PluginStore.Reason(ex.Message)})";
		}
	}

	private static FileStream? Part(string name, bool own, out string part)
	{
		part = name;
		try
		{
			var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.ReadWrite, Share = FileShare.None, BufferSize = Buffer, Options = FileOptions.Asynchronous };
			if (own && !OperatingSystem.IsWindows())
				options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
			return new FileStream(part, options);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return null;
		}
	}

	private static void Drop(string part)
	{
		try
		{
			File.Delete(part);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
		}
	}

	public static async Task<bool> Replace(string path, Func<Stream, CancellationToken, Task> write, CancellationToken token, Action<string>? say = null)
	{
		token.ThrowIfCancellationRequested();
		if (Refusal(path, out var target) is { } refused)
		{
			say?.Invoke($"Not written: {refused}.");
			return false;
		}
		if (PluginHost2.ProofPlant == "panel-file-torn")
		{
			await using var straight = new FileStream(target, FileMode.Create, FileAccess.ReadWrite, FileShare.None, Buffer, FileOptions.Asynchronous);
			await write(straight, token);
			return true;
		}
		var tail = "." + Guid.NewGuid().ToString("N")[..8] + ".part";
		var beside = true;
		var stream = Part(Path.Combine(Path.GetDirectoryName(target)!, "." + Path.GetFileName(target) + tail), File.Exists(target), out var part);
		if (stream is null)
		{
			beside = false;
			stream = Part(Path.Combine(Path.GetTempPath(), "panel-file" + tail), true, out part);
		}
		if (stream is null)
		{
			say?.Invoke($"Not written: no room to write {Path.GetFileName(path)} first.");
			return false;
		}
		try
		{
			await using (stream)
			{
				await write(stream, token);
				token.ThrowIfCancellationRequested();
				if (stream.CanWrite)
				{
					await stream.FlushAsync(token);
					stream.Flush(true);
				}
			}
		}
		catch
		{
			Drop(part);
			throw;
		}
		try
		{
			if (beside)
			{
				if (!OperatingSystem.IsWindows() && File.Exists(target))
					File.SetUnixFileMode(part, File.GetUnixFileMode(target));
				File.Move(part, target, true);
			}
			else
			{
				await using var from = new FileStream(part, FileMode.Open, FileAccess.Read, FileShare.Read, Buffer, FileOptions.Asynchronous);
				await using var to = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, Buffer, FileOptions.Asynchronous);
				await from.CopyToAsync(to, CancellationToken.None);
				await to.FlushAsync(CancellationToken.None);
			}
			return true;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			say?.Invoke($"Not written: {Path.GetFileName(path)} could not be replaced ({PluginStore.Reason(ex.Message)}).");
			return false;
		}
		finally
		{
			Drop(part);
		}
	}
}
