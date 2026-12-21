using System;

namespace Isleep2late.Files.Services;

public static class HostInfo
{
	public const string ProductName = "IS2L Dev Kit";

	public const string ProductVersion = "0.0.5-beta";

	public const string ExecutableName = "is2l-dev-kit";

	public const string DataFolderName = ".is2l-dev-kit";

	public const string RelayName = ExecutableName;

	public const string ReCacheVersion = FrameVersion.Value;

	public const string RunningNoun = "core";

	public const string SourceNoun = "file";

	public const string Ips32Note = "IPS32 patches use 32-bit offsets; some tools expect them inside a program folder rather than applied to a single file.";

	public const string Ips32Name = "IPS32 (an IPS with 32-bit offsets)";

	public static (long Bytes, string Header)? DeclaredImageSize(ReadOnlySpan<byte> head) => null;

	public const string PackageId = "com.isleep2late.devkit";

	public const string PlayGroup = "Play panels";

	public const string ToolsGroup = "Built-in tools";

	public const string AutoPilotGroup = "Scripts";

	public const string DefaultOrderName = "built-in";

	public static readonly string[] ProductCapabilities = [];

	public static string? PermissionText(string permission) => null;

	public const string About =
		ProductName + " is a bare frame that hosts plug-ins. Every feature beyond the frame is a plug-in you add as a "
		+ ".is2lplug file: hide what you do not use, star what you use most, move panels into the order you like, "
		+ "update an added plug-in from a newer file or from a plug-in index, and remove it again. "
		+ "The Hex Editor, Files, the Dev Kit Decompiler, Memory and the Script console are built into the frame.";
}
