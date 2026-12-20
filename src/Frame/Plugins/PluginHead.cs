using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Isleep2late.Plugins;

namespace Isleep2late.Files.Services.Plugins;

public static class PluginHead
{
	public const string DesktopToolkit = "Avalonia";

	public const string PhoneToolkit = "Microsoft.Maui";

	internal static bool ProofNoHeadCheck;

	public static string Name(string head) =>
		string.Equals(head, PluginApi.HeadAndroid, StringComparison.OrdinalIgnoreCase) ? "phone"
		: string.Equals(head, PluginApi.HeadDesktop, StringComparison.OrdinalIgnoreCase) ? "desktop"
		: string.Equals(head, PluginApi.HeadIos, StringComparison.OrdinalIgnoreCase) ? "iPhone and iPad"
		: head;

	public static bool IsPhone(string? head) =>
		string.Equals(head, PluginApi.HeadAndroid, StringComparison.OrdinalIgnoreCase)
		|| (string.Equals(head, PluginApi.HeadIos, StringComparison.OrdinalIgnoreCase) && PluginHost2.ProofPlant != "dk-ios-wronghead");

	public static string Other(string head) =>
		IsPhone(head) ? PluginApi.HeadDesktop : PluginApi.HeadAndroid;

	public static string Toolkit(string head) =>
		string.Equals(head, PluginApi.HeadAndroid, StringComparison.OrdinalIgnoreCase) || string.Equals(head, PluginApi.HeadIos, StringComparison.OrdinalIgnoreCase) ? PhoneToolkit : DesktopToolkit;

	public static string? BuiltFor(IEnumerable<string> references) => BuiltFor(references, null);

	public static string? BuiltFor(IEnumerable<string> references, string? head)
	{
		var desktop = false;
		var phone = false;
		foreach (var name in references)
		{
			desktop |= name.StartsWith(DesktopToolkit, StringComparison.OrdinalIgnoreCase);
			phone |= name.StartsWith(PhoneToolkit, StringComparison.OrdinalIgnoreCase);
		}
		if (desktop == phone)
			return null;
		if (desktop)
			return PluginApi.HeadDesktop;
		return IsPhone(head) ? head!.ToLowerInvariant() : PluginApi.HeadAndroid;
	}

	public static IReadOnlyList<string> References(string path)
	{
		try
		{
			using var stream = File.OpenRead(path);
			using var pe = new PEReader(stream);
			if (!pe.HasMetadata)
				return [];
			var md = pe.GetMetadataReader();
			return md.AssemblyReferences.Select(handle => md.GetString(md.GetAssemblyReference(handle).Name)).ToList();
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException)
		{
			return [];
		}
	}

	public static string NeedsBuild(string head) => $"It needs a package that also carries a {Name(head)} build.";

	public static string? WrongHead(string pluginName, string file, string? builtFor, string head) =>
		ProofNoHeadCheck || builtFor is null || string.Equals(builtFor, head, StringComparison.OrdinalIgnoreCase) || (IsPhone(builtFor) && IsPhone(head))
			? null
			: $"{pluginName}: {file} was built for the {Name(builtFor)} app and this is the {Name(head)} app, so its panel cannot be shown here. {NeedsBuild(head)}";

	public static string FailedToOpen(string pluginName, Exception ex, string head)
	{
		var loading = ex is TypeLoadException or FileNotFoundException or FileLoadException or MissingMemberException or BadImageFormatException or TypeInitializationException;
		if (!ProofNoHeadCheck && loading && ex.ToString().Contains(Toolkit(Other(head)), StringComparison.OrdinalIgnoreCase))
			return $"{pluginName}: the panel was built for the {Name(Other(head))} app and this is the {Name(head)} app, so it cannot be shown here. {NeedsBuild(head)}";
		return $"{pluginName}: the panel failed to open ({ex.GetType().Name}: {PluginStore.Reason(ex.Message)}).";
	}
}
