using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Isleep2late.Plugins;

namespace Isleep2late.Files.Services.Scripting;

public interface IScriptUi
{
	void Log(string scriptId, string line);

	Task<string?> PromptAsync(string title, string message, string? initial, CancellationToken cancellationToken);

	Task<bool> ConfirmAsync(string title, string message, CancellationToken cancellationToken);

	Task<int> ChooseAsync(string title, IReadOnlyList<string> options, CancellationToken cancellationToken);
}

public interface IScriptHost
{
	IScriptUi Ui { get; }

	IDocuments? Documents { get; }

	ICoreAccess? Core { get; }

	Task<VerbReply> SendVerbAsync(string verb, JsonElement args, CancellationToken cancellationToken);
}

public sealed class ScriptHost(IScriptUi ui, Func<IDocuments?>? documents = null, Func<ICoreAccess?>? core = null, Func<string, JsonElement, CancellationToken, Task<VerbReply>>? verbs = null) : IScriptHost
{
	public IScriptUi Ui { get; } = ui;

	public IDocuments? Documents => documents?.Invoke();

	public ICoreAccess? Core => core?.Invoke();

	public Task<VerbReply> SendVerbAsync(string verb, JsonElement args, CancellationToken cancellationToken) =>
		verbs is null ? Task.FromResult(new VerbReply(false, "This host has no verb channel.", null)) : verbs(verb, args, cancellationToken);
}

public static class ScriptValues
{
	public static long Number(JsonElement e)
	{
		switch (e.ValueKind)
		{
			case JsonValueKind.Number:
				return e.TryGetInt64(out var n) ? n : (long) e.GetDouble();
			case JsonValueKind.True:
				return 1;
			case JsonValueKind.False:
				return 0;
			case JsonValueKind.String:
				return Number(e.GetString() ?? "");
			default:
				throw new FormatException("A number was expected.");
		}
	}

	public static long Number(string text)
	{
		text = text.Trim().Replace("_", "", StringComparison.Ordinal);
		if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
			return (long) ulong.Parse(text[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
		if (text.StartsWith('$'))
			return (long) ulong.Parse(text[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
		if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
			return parsed;
		throw new FormatException($"'{text}' is not a number.");
	}

	public static byte[] Hex(string text)
	{
		var clean = text.Replace(" ", "", StringComparison.Ordinal).Replace("-", "", StringComparison.Ordinal);
		if (clean.Length % 2 != 0)
			throw new FormatException($"'{text}' has an odd number of hex digits.");
		return Convert.FromHexString(clean);
	}
}
