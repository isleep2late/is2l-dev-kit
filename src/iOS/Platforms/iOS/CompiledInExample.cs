#if KIT_COMPILED_IN_EXAMPLE
using System.Text.Json;
using Isleep2late.Files.Services.Plugins;

namespace Isleep2late.Files.Platforms.iOS;

public static class CompiledInExample
{
	public const string ManifestResource = "Is2l.DevKit.CompiledInExample.plugin.json";

	public static void Register()
	{
		using var stream = typeof(CompiledInExample).Assembly.GetManifestResourceStream(ManifestResource)
			?? throw new InvalidOperationException($"this app was built without the resource {ManifestResource}");
		using var doc = JsonDocument.Parse(stream);
		var root = doc.RootElement;
		PluginCompiledIn.Add(new CompiledInAddon(Text(root, "id"), Text(root, "name"), Text(root, "version"), () => [new Is2lExamples.DescribedPanel.DescribedPanelPlugin()])
		{
			Summary = Text(root, "summary"),
		});
	}

	private static string Text(JsonElement root, string name) =>
		root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()!.Trim() : "";
}
#endif
