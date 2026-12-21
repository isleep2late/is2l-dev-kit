using System;
using System.Collections.Generic;

namespace Is2l.Host;

public interface IHostSlots
{
	IReadOnlyList<string> Names { get; }

	IDisposable Fill<T>(string slot, T provider) where T : class;
}

public interface IHostSettings
{
	IReadOnlyList<string> Keys { get; }

	string? Get(string key);

	bool Set(string key, string? value);
}
