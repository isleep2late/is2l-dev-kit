using System;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Isleep2late.Files.Services.Plugins;

public sealed class PluginOpenRelay : IDisposable
{
	public const int ConnectMs = 400;
	public const int ReplyMs = 20000;
	public const string HandedOver = "The running " + HostInfo.ProductName + " took the file: ";
	public const string RefusedMark = "[refused] ";
	public const int RefusedExit = 1;

	public static string Reply(bool ok, string message) => ok ? message : RefusedMark + message;

	public static (bool Ok, string Message) Read(string reply) =>
		reply.StartsWith(RefusedMark, StringComparison.Ordinal) ? (false, reply[RefusedMark.Length..]) : (true, reply);

	private readonly CancellationTokenSource stop = new();
	private readonly string name;
	private readonly Func<string, string> open;

	private PluginOpenRelay(string name, Func<string, string> open)
	{
		this.name = name;
		this.open = open;
	}

	public static string PipeName(string storeRoot)
	{
		var tag = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(storeRoot))))[..16];
		return OperatingSystem.IsWindows() ? HostInfo.ExecutableName + "-" + tag : "/tmp/" + HostInfo.ExecutableName + "-" + tag + ".sock";
	}

	public static string? Send(string storeRoot, string path, int connectMs = ConnectMs, int replyMs = ReplyMs)
	{
		try
		{
			using var client = new NamedPipeClientStream(".", PipeName(storeRoot), PipeDirection.InOut, PipeOptions.CurrentUserOnly);
			client.Connect(connectMs);
			client.Write(Encoding.UTF8.GetBytes((path.Length == 0 ? "" : Path.GetFullPath(path)).ReplaceLineEndings(" ") + "\n"));
			client.Flush();
			using var reader = new StreamReader(client, Encoding.UTF8);
			var read = reader.ReadLineAsync();
			return read.Wait(replyMs) ? read.Result : null;
		}
		catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException or InvalidOperationException or AggregateException or ArgumentException or NotSupportedException)
		{
			return null;
		}
	}

	public static bool Running(string storeRoot) => Send(storeRoot, "", ConnectMs, 2000) is not null;

	public static PluginOpenRelay? Listen(string storeRoot, Func<string, string> open)
	{
		ArgumentNullException.ThrowIfNull(open);
		if (Running(storeRoot))
			return null;
		var relay = new PluginOpenRelay(PipeName(storeRoot), open);
		NamedPipeServerStream first;
		try
		{
			first = relay.Next();
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or NotSupportedException)
		{
			relay.stop.Dispose();
			return null;
		}
		_ = Task.Run(() => relay.ServeAsync(first));
		return relay;
	}

	private NamedPipeServerStream Next() =>
		new(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

	private async Task ServeAsync(NamedPipeServerStream waiting)
	{
		var current = waiting;
		try
		{
			while (!stop.IsCancellationRequested)
			{
				await current.WaitForConnectionAsync(stop.Token).ConfigureAwait(false);
				var connected = current;
				current = Next();
				_ = Task.Run(() => AnswerAsync(connected));
			}
		}
		catch (Exception ex) when (ex is OperationCanceledException or IOException or UnauthorizedAccessException or InvalidOperationException or ObjectDisposedException)
		{
		}
		finally
		{
			current.Dispose();
		}
	}

	private async Task AnswerAsync(NamedPipeServerStream pipe)
	{
		try
		{
			using var reader = new StreamReader(pipe, Encoding.UTF8, false, 4096, leaveOpen: true);
			var line = await reader.ReadLineAsync(stop.Token).ConfigureAwait(false);
			var reply = string.IsNullOrEmpty(line) ? "" : open(line);
			await pipe.WriteAsync(Encoding.UTF8.GetBytes(reply.ReplaceLineEndings(" ") + "\n"), stop.Token).ConfigureAwait(false);
			await pipe.FlushAsync(stop.Token).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is OperationCanceledException or IOException or UnauthorizedAccessException or InvalidOperationException or ObjectDisposedException)
		{
		}
		finally
		{
			pipe.Dispose();
		}
	}

	public void Dispose()
	{
		try
		{
			stop.Cancel();
		}
		catch (ObjectDisposedException)
		{
		}
	}
}
