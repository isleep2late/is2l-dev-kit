using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Is2l.Host;

public sealed class LeaseMap : IHostServices
{
	private readonly ConcurrentDictionary<Type, object> map = new();

	public event Action<Type>? Changed;

	public IReadOnlyList<Type> Types => map.Keys.OrderBy(t => t.FullName, StringComparer.Ordinal).ToList();

	public void Set<T>(T? value) where T : class
	{
		if (value is null)
			map.TryRemove(typeof(T), out _);
		else
			map[typeof(T)] = value;
		Changed?.Invoke(typeof(T));
	}

	public T? Get<T>() where T : class => map.TryGetValue(typeof(T), out var value) ? value as T : null;

	public bool Remove<T>(T expected) where T : class
	{
		if (!map.TryGetValue(typeof(T), out var held) || !ReferenceEquals(held, expected))
			return false;
		if (!((ICollection<KeyValuePair<Type, object>>) map).Remove(new KeyValuePair<Type, object>(typeof(T), held)))
			return false;
		Changed?.Invoke(typeof(T));
		return true;
	}

	public IDisposable Scope<T>(T value) where T : class
	{
		Set(value);
		return new Lease<T>(this, value);
	}

	private sealed class Lease<T>(LeaseMap owner, T value) : IDisposable where T : class
	{
		private int done;

		public void Dispose()
		{
			if (Interlocked.Exchange(ref done, 1) == 0)
				owner.Remove(value);
		}
	}
}
