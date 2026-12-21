using System;
using System.Collections.Generic;

namespace Is2l.Host;

public static class HostContract
{
	public const int Version = 1;

	public const string Capability = "host/1";

	public const string AssemblyName = "Is2l.Host";
}

public interface IHost
{
	int ContractVersion { get; }

	string ProductName { get; }

	string ProductVersion { get; }

	string FrameVersion { get; }

	string Head { get; }

	IHostServices Services { get; }

	IHostVerbs? Verbs { get; }

	IHostFrameTaps? FrameTaps { get; }

	IHostSlots? Slots => null;

	IHostSettings? Settings => null;
}

public interface IHostAware
{
	string? Attach(IHost host);
}

public interface IHostServices
{
	IReadOnlyList<Type> Types { get; }

	event Action<Type>? Changed;

	void Set<T>(T? value) where T : class;

	T? Get<T>() where T : class;

	bool Remove<T>(T expected) where T : class;

	IDisposable Scope<T>(T value) where T : class;
}
