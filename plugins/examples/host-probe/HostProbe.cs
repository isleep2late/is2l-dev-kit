using System;
using System.Linq;
using Is2l.Host;
using Isleep2late.Plugins;

namespace Is2lExamples.HostProbe;

public sealed class HostProbePlugin : IIs2lPlugin, IHostAware
{
	public const string Tag = "is2l-host-probe";

	public void Register(IPluginContext context) => context.Log($"registered on {context.Head}, frame {context.FrameVersion}, API {context.ApiVersion}");

	public string? Attach(IHost host)
	{
		var mark = new ProbeMark();
		bool leased;
		using (host.Services.Scope(mark))
			leased = ReferenceEquals(host.Services.Get<ProbeMark>(), mark);
		var released = host.Services.Get<ProbeMark>() is null;
		var filled = "";
		if (host.Slots is { } slots && slots.Names.Contains(EchoSlot))
		{
			try
			{
				slots.Fill<Func<string, string>>(EchoSlot, Echo);
				filled = $"; it fills {EchoSlot}";
			}
			catch (Exception ex) when (ex is UnauthorizedAccessException or ArgumentException)
			{
				filled = $"; {EchoSlot} refused it: {ex.Message}";
			}
		}
		var line = $"{Tag}: bound to {HostContract.AssemblyName} contract {host.ContractVersion} in {host.ProductName} {host.ProductVersion} (frame {host.FrameVersion}, {host.Head}); a lease in the host's services {(leased && released ? "went in and out" : "did not work")}{filled}";
		Console.WriteLine(line);
		return line;
	}

	public const string EchoSlot = "example.echo";

	private static string Echo(string text) => text == "throw" ? throw new InvalidOperationException("the host probe was asked to fail") : "probe:" + text;

	private sealed class ProbeMark
	{
	}
}
