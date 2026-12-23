using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Is2l.Host;

namespace Isleep2late.Files.Services.Plugins;

public interface IPanelSecrets
{
	bool Has(string name);

	void Set(string name, string? text);
}

public static class PanelSecrets
{
	public static string NameOf(PanelNode node) => string.IsNullOrEmpty(node.Value) ? node.Id : node.Value;

	public static bool Has(IPanelSecrets? store, string name, Action<string>? log)
	{
		if (store is null || string.IsNullOrEmpty(name))
			return false;
		try
		{
			return store.Has(name);
		}
		catch (Exception ex)
		{
			log?.Invoke($"the secret {name} could not be looked up ({ex.GetType().Name})");
			return false;
		}
	}
}

public sealed class PanelSecretMemory : IPanelSecrets
{
	private static readonly ConcurrentDictionary<string, PanelSecretMemory> Stores = new(StringComparer.Ordinal);

	private readonly HashSet<string> held = new(StringComparer.Ordinal);

	public static PanelSecretMemory For(string owner) => Stores.GetOrAdd(owner, _ => new PanelSecretMemory());

	public bool Has(string name)
	{
		lock (held)
			return held.Contains(name);
	}

	public void Set(string name, string? text)
	{
		lock (held)
		{
			if (string.IsNullOrEmpty(text))
				held.Remove(name);
			else
				held.Add(name);
		}
	}
}
