using System.Collections.Generic;

namespace Isleep2late.Files.Services.Plugins;

public static class FrameBuiltins
{
	public const string PluginsId = "frame.plugins";
	public const string PluginsPanel = "plugins";
	public const string PluginsTitle = "Plug-ins";

	public const string HexId = "hexeditor";
	public const string HexPanel = "hexeditor";
	public const string HexTitle = "Hex Editor";

	public static IReadOnlyList<BuiltinPlugin> Rows { get; } =
	[
		BuiltinPlugins.Frame(PluginsId, "Plug-ins (the frame)", [PluginsTitle], [PluginsPanel],
			"This list: adding, hiding, starring, moving, updating and removing plug-ins. This is the frame itself."),
		BuiltinPlugins.Tool(HexId, HexTitle, [HexTitle], [HexPanel],
			"Any file as bytes: edit, search and replace in a file or a folder, decode values and table text."),
	];
}
