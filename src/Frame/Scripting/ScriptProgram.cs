using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Isleep2late.Plugins;

namespace Isleep2late.Files.Services.Scripting;

public sealed record ScriptProgram(
	string Id,
	string Title,
	string Description,
	string Source,
	IReadOnlyList<string> Permissions,
	IReadOnlyDictionary<string, long> Vars,
	JsonElement Main,
	IReadOnlyDictionary<string, JsonElement> Handlers,
	string Json)
{
	public const string Format = "is2l-script";

	public const int Version = 1;

	public const int MaxBytes = 512 * 1024;

	public bool HasMain => Main.ValueKind == JsonValueKind.Array && Main.GetArrayLength() > 0;

	public static (ScriptProgram? Program, string? Error) Parse(string? json, string source, IReadOnlyList<string>? granted = null)
	{
		if (string.IsNullOrWhiteSpace(json))
			return (null, "The script is empty.");
		if (json.Length > MaxBytes)
			return (null, $"The script is larger than {MaxBytes / 1024} KB.");
		try
		{
			using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
			var root = doc.RootElement.Clone();
			if (root.ValueKind == JsonValueKind.Array)
				return (new ScriptProgram("console", "Console", "", source, granted ?? [], new Dictionary<string, long>(), root, new Dictionary<string, JsonElement>(), json), null);
			if (root.ValueKind != JsonValueKind.Object)
				return (null, "A script is a JSON object or a list of steps.");
			var format = Str(root, "format");
			if (format is not null && format != Format && format != "is2l-auto-script")
				return (null, $"The format is '{format}', not '{Format}'.");
			if (root.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.Number && v.GetInt32() > Version)
				return (null, $"This script is version {v.GetInt32()}; this host reads version {Version}.");
			var main = root.TryGetProperty("main", out var m) ? m : root.TryGetProperty("steps", out var s) ? s : default;
			if (main.ValueKind is not (JsonValueKind.Array or JsonValueKind.Undefined))
				return (null, "\"main\" must be a list of steps.");
			var handlers = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
			if (root.TryGetProperty("on", out var on))
			{
				if (on.ValueKind != JsonValueKind.Object)
					return (null, "\"on\" must map event names to step lists.");
				foreach (var p in on.EnumerateObject())
				{
					if (!ScriptEvents.Frozen.Contains(p.Name))
						return (null, $"'{p.Name}' is not a script event. Events: {string.Join(", ", ScriptEvents.Frozen)}.");
					if (p.Value.ValueKind != JsonValueKind.Array)
						return (null, $"The '{p.Name}' handler must be a list of steps.");
					handlers[p.Name] = p.Value;
				}
			}
			if (main.ValueKind != JsonValueKind.Array && handlers.Count == 0)
				return (null, "The script has no \"main\" steps and no \"on\" handlers.");
			var vars = new Dictionary<string, long>(StringComparer.Ordinal);
			if (root.TryGetProperty("vars", out var vs) && vs.ValueKind == JsonValueKind.Object)
			{
				foreach (var p in vs.EnumerateObject())
					vars[p.Name] = ScriptValues.Number(p.Value);
			}
			var asked = new List<string>();
			if (root.TryGetProperty("permissions", out var ps) && ps.ValueKind == JsonValueKind.Array)
			{
				foreach (var p in ps.EnumerateArray())
				{
					var name = p.GetString() ?? "";
					if (!Isleep2late.Plugins.Permissions.Frozen.Contains(name))
						return (null, $"'{name}' is not a permission.");
					asked.Add(name);
				}
			}
			var effective = granted is null ? asked : asked.Where(granted.Contains).ToList();
			var id = Str(root, "id") ?? "script";
			return (new ScriptProgram(id, Str(root, "title") ?? id, Str(root, "description") ?? "", source, effective, vars, main, handlers, json), null);
		}
		catch (JsonException ex)
		{
			return (null, $"Not valid JSON: {ex.Message}");
		}
		catch (Exception ex) when (ex is FormatException or InvalidOperationException or OverflowException)
		{
			return (null, ex.Message);
		}
	}

	internal static string? Str(JsonElement e, string name) =>
		e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
}
