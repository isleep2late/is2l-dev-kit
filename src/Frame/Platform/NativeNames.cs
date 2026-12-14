using System.IO;

namespace Isleep2late.Files.Services.Platform;

public static class NativeNames
{
	public const string IosInternal = "__Internal";

	private const string CorePrefix = "libretro_";

	private static readonly string[] StaticOnIos = [];

	public static string Bare(string logical)
	{
		if (logical.StartsWith(CorePrefix, StringComparison.Ordinal))
			return logical;
		return logical.Length > 3 && logical.StartsWith("lib", StringComparison.Ordinal) ? logical[3..] : logical;
	}

	public static bool LinkedStaticallyOnIos(string logical) => Array.IndexOf(StaticOnIos, Bare(logical)) >= 0;

	public static string FileFor(string logical) => FileFor(logical, HostPlatform.Os);

	public static string FileFor(string logical, HostOs os)
	{
		var bare = Bare(logical);
		return os switch
		{
			HostOs.Windows => bare + ".dll",
			HostOs.MacOS => "lib" + bare + ".dylib",
			HostOs.IOS => LinkedStaticallyOnIos(bare) ? IosInternal : bare + ".framework/" + bare,
			_ => "lib" + bare + ".so",
		};
	}

	public static string LibraryExtension() => LibraryExtension(HostPlatform.Os);

	public static string LibraryExtension(HostOs os) => os switch
	{
		HostOs.Windows => ".dll",
		HostOs.MacOS or HostOs.IOS => ".dylib",
		_ => ".so",
	};

	public static string CoreFileFor(string registryFile) => CoreFileFor(registryFile, HostPlatform.Os);

	public static string CoreFileFor(string registryFile, HostOs os)
	{
		if (string.IsNullOrEmpty(registryFile) || !registryFile.EndsWith(".so", StringComparison.Ordinal))
			return registryFile;
		var stem = registryFile[..^3];
		return os switch
		{
			HostOs.Windows => stem + ".dll",
			HostOs.MacOS => stem + ".dylib",
			HostOs.IOS => "Frameworks/" + stem + ".framework/" + stem,
			_ => registryFile,
		};
	}

	public static string? AppBundleRoot(string? dir)
	{
		if (string.IsNullOrEmpty(dir))
			return null;
		var current = dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
		while (!string.IsNullOrEmpty(current))
		{
			if (current.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
				return current;
			var parent = Path.GetDirectoryName(current);
			if (string.IsNullOrEmpty(parent) || parent == current)
				break;
			current = parent;
		}
		return null;
	}

	public static IEnumerable<string> SearchDirectories(HostOs os, string? baseDir, string? processDir)
	{
		var seen = new HashSet<string>(StringComparer.Ordinal);
		var trimmedBase = baseDir?.TrimEnd(Path.DirectorySeparatorChar);
		if (os == HostOs.IOS)
		{
			if (!string.IsNullOrEmpty(baseDir))
			{
				var frameworks = Path.Combine(baseDir, "Frameworks");
				if (seen.Add(frameworks))
					yield return frameworks;
				if (seen.Add(baseDir))
					yield return baseDir;
			}
			yield break;
		}
		if (!string.IsNullOrEmpty(baseDir) && seen.Add(baseDir))
			yield return baseDir;
		if (os == HostOs.MacOS && AppBundleRoot(baseDir) is { } bundle)
		{
			var contents = Path.Combine(bundle, "Contents");
			foreach (var dir in new[] { Path.Combine(contents, "Frameworks"), Path.Combine(contents, "MacOS") })
			{
				if (string.Equals(dir, trimmedBase, StringComparison.Ordinal))
					continue;
				if (seen.Add(dir))
					yield return dir;
			}
		}
		if (!string.IsNullOrEmpty(processDir) && !string.Equals(processDir, trimmedBase, StringComparison.Ordinal) && seen.Add(processDir))
			yield return processDir;
	}
}
