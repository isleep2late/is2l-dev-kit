using System;
using System.Collections.Generic;

namespace Isleep2late.Files.Services.Plugins;

public interface IPanelNatives
{
	bool Has(string name);

	object? Make(string name);

	void Release(string name, object control)
	{
	}
}

public sealed class PanelNatives : IPanelNatives
{
	private readonly Dictionary<string, Func<object?>> makers = new(StringComparer.Ordinal);

	public PanelNatives With(string name, Func<object?> make)
	{
		makers[name] = make;
		return this;
	}

	public bool Has(string name) => makers.ContainsKey(name);

	public object? Make(string name) => makers.TryGetValue(name, out var make) ? make() : null;

	public void Release(string name, object control) => (control as IDisposable)?.Dispose();

	public static bool Has(IPanelNatives? natives, string name, Action<string>? log)
	{
		if (natives is null || string.IsNullOrEmpty(name))
			return false;
		try
		{
			return natives.Has(name);
		}
		catch (Exception ex)
		{
			log?.Invoke($"this app failed when it was asked for its own control {name} ({ex.GetType().Name}: {PluginStore.Reason(ex.Message)})");
			return false;
		}
	}
}
