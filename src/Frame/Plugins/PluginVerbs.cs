using System;
using System.Collections.Generic;
using System.Linq;
using Isleep2late.Plugins;
using Permissions = Isleep2late.Plugins.Permissions;

namespace Isleep2late.Files.Services.Plugins;

public static class PluginVerbs
{
	public const string Ping = "ping";
	public const string Status = "status";
	public const string Pause = "pause";
	public const string Resume = "resume";
	public const string Run = "run";
	public const string Peek = "peek";
	public const string Poke = "poke";
	public const string Press = "press";
	public const string Hold = "hold";
	public const string Release = "release";
	public const string Screenshot = "screenshot";

	public static IReadOnlyList<string> BuiltIn { get; } = [Ping, Status, Pause, Resume, Run, Peek, Poke, Press, Hold, Release, Screenshot];

	public static string? Permission(string verb)
	{
		var op = (verb ?? "").Trim();
		var space = op.IndexOf(' ');
		if (space > 0)
			op = op[..space];
		if (op.Length == 0)
			return null;
		return op switch
		{
			Ping or Status or ViewVerbs.Caps or ViewVerbs.Fingerprint => "",
			Peek => Permissions.MemoryRead,
			Poke => Permissions.MemoryWrite,
			Press or Hold or Release => Permissions.InputInject,
			Pause or Resume or Run => Permissions.Debug,
			Screenshot => Permissions.VideoTap,
			_ when DebugVerbs.Verbs.Contains(op, StringComparer.Ordinal) => Permissions.Debug,
			_ when ViewVerbs.Verbs.Contains(op, StringComparer.Ordinal) => Permissions.ViewControl,
			_ => "",
		};
	}

	public static VerbReply? Refusal(string verb, IReadOnlyCollection<string> granted) =>
		Permission(verb) switch
		{
			null => VerbReply.NotSupported,
			"" => null,
			{ } p when granted.Contains(p, StringComparer.Ordinal) => null,
			{ } p => new VerbReply(false, $"permission {p} not granted", null),
		};
}
