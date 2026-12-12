using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Isleep2late.Plugins;

public static class PluginApi
{
	public const int Version = 1;

	public const string HeadDesktop = "desktop";

	public const string HeadAndroid = "android";
}

public interface IIs2lPlugin
{
	void Register(IPluginContext context);
}

public sealed record PluginGame(string System, string Title, string Sha1);

public sealed class PanelSpec
{
	public PanelSpec(string id, string title, Func<object> create)
	{
		Id = id;
		Title = title;
		Create = create;
	}

	public string Id { get; }

	public string Title { get; }

	public Func<object> Create { get; }

	public string Group { get; init; } = "Plug-ins";

	public string? System { get; init; }
}

public sealed class AutoModeSpec
{
	public AutoModeSpec(string id, string title, string script)
	{
		Id = id;
		Title = title;
		Script = script;
	}

	public string Id { get; }

	public string Title { get; }

	public string Script { get; }
}

public interface IPluginContext
{
	string PluginId { get; }

	string Head { get; }

	string FrameVersion { get; }

	int ApiVersion { get; }

	string PluginFolder { get; }

	string DataFolder { get; }

	PluginGame? Game { get; }

	void AddPanel(PanelSpec panel);

	void AddAutoMode(AutoModeSpec mode);

	Task<byte[]?> ReadMemoryAsync(ulong address, int length);

	void Log(string message);

	IReadOnlyDictionary<string, string> Settings { get; }
}
