using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using Isleep2late.Files.Services.Platform;

namespace Isleep2late.Files.Services.Embedded;

public static class EmbeddedNativeResolver
{
	private static bool registered;
	private static readonly object Lock = new();

	internal static string? ProofDirectory { get; set; }

	public static Func<IEnumerable<string>>? ExtraDirectories { get; set; }

	public static void Register()
	{
		lock (Lock)
		{
			if (registered) return;
			registered = true;
			try
			{
				NativeLibrary.SetDllImportResolver(typeof(EmbeddedNativeResolver).Assembly, Resolve);
			}
			catch (InvalidOperationException) { }
		}
	}

	private static readonly ConcurrentDictionary<string, bool> Probed = new();

	public static bool CanLoad(string name)
	{
		Register();
		return Probed.GetOrAdd(name, static probe =>
		{
#if IOS
			if (LinkedStatically(probe) || ExportsCreate(probe))
				return true;
			try
			{
				return Resolve(probe, typeof(EmbeddedNativeResolver).Assembly, null) != IntPtr.Zero;
			}
			catch (Exception)
			{
				return false;
			}
#else
			try
			{
				if (Resolve(probe, typeof(EmbeddedNativeResolver).Assembly, null) != IntPtr.Zero)
					return true;
				return NativeLibrary.TryLoad(probe, typeof(EmbeddedNativeResolver).Assembly, null, out _);
			}
			catch (Exception)
			{
				return false;
			}
#endif
		});
	}

#if IOS
	private static bool LinkedStatically(string name) => name switch
	{
		_ => false,
	};

	private static bool ExportsCreate(string name)
	{
		var bare = name.StartsWith("lib", StringComparison.Ordinal) ? name[3..] : name;
		try
		{
			return NativeLibrary.TryGetExport(NativeLibrary.GetMainProgramHandle(), bare + "_create", out _);
		}
		catch (Exception)
		{
			return false;
		}
	}
#endif

	private static readonly string[] Mapped = ["is2l_sleigh"];

	private static bool IsMapped(string name, HostOs os)
	{
		var bare = NativeNames.Bare(name);
		if (name != bare && name != "lib" + bare)
			return false;
		if (os == HostOs.IOS)
			return !NativeNames.LinkedStaticallyOnIos(bare) && Array.IndexOf(Mapped, bare) >= 0;
		return Array.IndexOf(Mapped, bare) >= 0;
	}

	private static IntPtr Resolve(string name, System.Reflection.Assembly assembly, DllImportSearchPath? searchPath)
	{
		var os = HostPlatform.Os;
		if (!IsMapped(name, os)) return IntPtr.Zero;
		var targetFile = NativeNames.FileFor(name, os);

		foreach (var dir in CandidateDirectories(os))
		{
			var candidate = Path.Combine(dir, targetFile);
			if (File.Exists(candidate) && NativeLibrary.TryLoad(candidate, out var handle)) return handle;
		}

		return IntPtr.Zero;
	}

	private static IEnumerable<string> CandidateDirectories(HostOs os)
	{
		if (ProofDirectory is { Length: > 0 } proof) yield return proof;
		var baseDir = AppContext.BaseDirectory;
		var processPath = Environment.ProcessPath;
		var processDir = string.IsNullOrEmpty(processPath) ? null : Path.GetDirectoryName(processPath);
		foreach (var dir in NativeNames.SearchDirectories(os, baseDir, processDir))
			yield return dir;
		if (ExtraDirectories is { } extra)
		{
			foreach (var dir in extra())
				yield return dir;
		}
	}
}
