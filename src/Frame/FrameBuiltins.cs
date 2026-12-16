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

	public const string FilesId = "files";
	public const string FilesPanel = "files";
	public const string FilesTitle = "Files";

	public const string ReId = "re";
	public const string RePanel = "re";
	public const string ReTitle = "Dev Kit Decompiler";

	public const string MemoryId = "memory";
	public const string MemoryPanel = "memory";
	public const string MemoryTitle = "Memory";

	public const string ScriptsId = "scripts";
	public const string ScriptsPanel = "scripts";
	public const string ScriptsTitle = "Script console";

	public static IReadOnlyList<BuiltinPlugin> Rows { get; } =
	[
		BuiltinPlugins.Frame(PluginsId, "Plug-ins (the frame)", [PluginsTitle], [PluginsPanel],
			"This list: adding, hiding, starring, moving, updating and removing plug-ins. This is the frame itself."),
		BuiltinPlugins.Tool(HexId, HexTitle, [HexTitle], [HexPanel],
			"Any file as bytes: edit, search and replace in a file or a folder, decode values and table text."),
		BuiltinPlugins.Tool(FilesId, FilesTitle, [FilesTitle], [FilesPanel],
			"Packages and programs (APK, IPA, DEB, EXE, ELF, archives): browse, extract, edit inside, repack (you sign it again with your own tools), compare and make patches."),
		BuiltinPlugins.Tool(ReId, ReTitle, [ReTitle], [RePanel],
			"IS2L Dev Kit Decompiler (powered by Ghidra's SLEIGH/decompiler): load ELF, PE, Mach-O and DEX, disassemble, decompile, cross-reference, patch."),
		BuiltinPlugins.Tool(MemoryId, MemoryTitle, [MemoryTitle], [MemoryPanel],
			"Search, watch and freeze values in the open file or in a core plug-in's memory; pointer scan, watchpoints."),
		BuiltinPlugins.Tool(ScriptsId, ScriptsTitle, [ScriptsTitle], [ScriptsPanel],
			"Run script/1 scripts that plug-ins contribute, and type commands against the open document or a core."),
	];
}
