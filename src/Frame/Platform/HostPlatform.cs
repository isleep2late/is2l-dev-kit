using System.Runtime.InteropServices;

namespace Isleep2late.Files.Services.Platform;

public enum HostOs
{
	Linux,
	Android,
	Windows,
	MacOS,
	IOS,
	Other,
}

public enum HostArch
{
	X64,
	Arm64,
	Other,
}

public static class HostPlatform
{
	private static readonly HostOs DetectedOs = Detect();

	internal static string? AppleIdiom { get; set; }

	internal static HostOs? ProofOs { get; set; }

	public static HostOs Os => ProofOs ?? DetectedOs;

	public static HostArch Arch => RuntimeInformation.ProcessArchitecture switch
	{
		Architecture.X64 => HostArch.X64,
		Architecture.Arm64 => HostArch.Arm64,
		_ => HostArch.Other,
	};

	public static string Rid => RidFor(Os, Arch);

	public static bool IsDesktop => IsDesktopOs(Os);

	public static bool IsApple => IsAppleOs(Os);

	public static string OsName => NameFor(Os, AppleIdiom);

	public static string OsVersion
	{
		get
		{
			try
			{
				return Environment.OSVersion.Version.ToString();
			}
			catch (Exception)
			{
				return "unknown";
			}
		}
	}

	public static string OsDescription
	{
		get
		{
			try
			{
				return RuntimeInformation.OSDescription;
			}
			catch (Exception)
			{
				return OsName;
			}
		}
	}

	public static bool IsDesktopOs(HostOs os) => os is HostOs.Linux or HostOs.Windows or HostOs.MacOS;

	public static bool IsAppleOs(HostOs os) => os is HostOs.MacOS or HostOs.IOS;

	public static string RidFor(HostOs os, HostArch arch)
	{
		var prefix = os switch
		{
			HostOs.Linux => "linux",
			HostOs.Android => "android",
			HostOs.Windows => "win",
			HostOs.MacOS => "osx",
			HostOs.IOS => "ios",
			_ => null,
		};
		if (prefix is null)
			return RuntimeInformation.RuntimeIdentifier;
		var suffix = arch switch
		{
			HostArch.X64 => "x64",
			HostArch.Arm64 => "arm64",
			_ => RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant(),
		};
		return prefix + "-" + suffix;
	}

	public static string NameFor(HostOs os, string? appleIdiom = null) => os switch
	{
		HostOs.Linux => "Linux",
		HostOs.Android => "Android",
		HostOs.Windows => "Windows",
		HostOs.MacOS => "macOS",
		HostOs.IOS => IsPad(appleIdiom) ? "iPadOS" : "iOS",
		_ => RuntimeInformation.OSDescription,
	};

	private static bool IsPad(string? idiom) =>
		idiom is not null && (idiom.Equals("pad", StringComparison.OrdinalIgnoreCase)
			|| idiom.Equals("ipad", StringComparison.OrdinalIgnoreCase)
			|| idiom.Equals("tablet", StringComparison.OrdinalIgnoreCase));

	private static HostOs Detect()
	{
		if (OperatingSystem.IsAndroid())
			return HostOs.Android;
		if (OperatingSystem.IsIOS())
			return HostOs.IOS;
		if (OperatingSystem.IsMacOS())
			return HostOs.MacOS;
		if (OperatingSystem.IsWindows())
			return HostOs.Windows;
		if (OperatingSystem.IsLinux())
			return HostOs.Linux;
		return HostOs.Other;
	}
}
