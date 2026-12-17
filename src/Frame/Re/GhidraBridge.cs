using System.Diagnostics;
using System.Security.Cryptography;
using Isleep2late.Plugins;

namespace Isleep2late.Files.Services.Re;

public sealed record GhidraInstall(string Folder, string Version, string Launcher, string? Headless);

public sealed record GhidraDownload(string Name, Uri Url, long Bytes, string Sha256);

public sealed record JavaRuntime(string Home, string Java, int Major);

public sealed record GhidraInstallPlan(IReadOnlyList<GhidraDownload> Downloads, string Folder, JavaRuntime? Java = null, string? JavaMissing = null)
{
	public long TotalBytes => Downloads.Sum(d => d.Bytes);

	public bool IncludesJava => Downloads.Any(d => d.Name.StartsWith("Java", StringComparison.Ordinal));

	public string Question =>
		$"Download and install {(IncludesJava ? "Ghidra and a Java runtime" : "Ghidra")}? {TotalBytes / 1048576.0:N0} MB from {string.Join(" and ", Downloads.Select(d => d.Url.Host).Distinct())} into {Folder}. Nothing is downloaded until you press Install."
		+ (Java is { } j ? $" Ghidra will use the Java {j.Major} runtime found in {j.Home}." : "")
		+ (JavaMissing is { Length: > 0 } m ? " " + m : "");
}

public static class GhidraBridge
{
	public const string ToolId = "ghidra";
	public const string ToolName = "Open in Ghidra";

	internal static bool ProofSkipConfirm;
	internal static bool ProofSkipPin;

	static readonly char[] CmdMeta = ['"', '&', '|', '<', '>', '^', '%', '!', '\n', '\r'];

	public static readonly GhidraDownload Ghidra = new(
		"Ghidra 12.1.2",
		new Uri("https://github.com/NationalSecurityAgency/ghidra/releases/download/Ghidra_12.1.2_build/ghidra_12.1.2_PUBLIC_20260605.zip"),
		572803866,
		"b62e81a0390618466c019c60d8c2f796ced2509c4c1aea4a37644a77272cf99d");

	public const int JavaMajorNeeded = 21;

	public static GhidraDownload? JavaFor(string rid) => rid switch
	{
		"linux-x64" => new("Java 21 (Temurin JDK)", new Uri("https://api.adoptium.net/v3/binary/latest/21/ga/linux/x64/jdk/hotspot/normal/eclipse"), 206000000, ""),
		"linux-arm64" => new("Java 21 (Temurin JDK)", new Uri("https://api.adoptium.net/v3/binary/latest/21/ga/linux/aarch64/jdk/hotspot/normal/eclipse"), 204000000, ""),
		"win-x64" => new("Java 21 (Temurin JDK)", new Uri("https://api.adoptium.net/v3/binary/latest/21/ga/windows/x64/jdk/hotspot/normal/eclipse"), 205000000, ""),
		"osx-arm64" => new("Java 21 (Temurin JDK)", new Uri("https://api.adoptium.net/v3/binary/latest/21/ga/mac/aarch64/jdk/hotspot/normal/eclipse"), 200000000, ""),
		"osx-x64" => new("Java 21 (Temurin JDK)", new Uri("https://api.adoptium.net/v3/binary/latest/21/ga/mac/x64/jdk/hotspot/normal/eclipse"), 202000000, ""),
		_ => null,
	};

	public static IEnumerable<string> JavaHomes(string home)
	{
		if (Environment.GetEnvironmentVariable("JAVA_HOME") is { Length: > 0 } jh) yield return jh;
		var tools = Path.Combine(home, HostInfo.DataFolderName, "tools");
		if (Directory.Exists(tools))
		{
			List<string> subs;
			try { subs = Directory.EnumerateDirectories(tools, "jdk*", SearchOption.TopDirectoryOnly).OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase).ToList(); }
			catch (Exception) { subs = []; }
			foreach (var d in subs)
			{
				yield return d;
				yield return Path.Combine(d, "Contents", "Home");
			}
		}
		foreach (var root in new[] { "/usr/lib/jvm", "/Library/Java/JavaVirtualMachines", Environment.GetEnvironmentVariable("ProgramFiles") is { Length: > 0 } pf ? Path.Combine(pf, "Eclipse Adoptium") : "", Environment.GetEnvironmentVariable("ProgramFiles") is { Length: > 0 } pf2 ? Path.Combine(pf2, "Java") : "" })
		{
			if (root.Length == 0 || !Directory.Exists(root)) continue;
			List<string> subs;
			try { subs = Directory.EnumerateDirectories(root).OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase).ToList(); }
			catch (Exception) { continue; }
			foreach (var d in subs)
			{
				yield return d;
				yield return Path.Combine(d, "Contents", "Home");
			}
		}
		foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
		{
			string? real = null;
			try
			{
				var java = Path.Combine(dir, OperatingSystem.IsWindows() ? "java.exe" : "java");
				if (File.Exists(java)) real = Path.GetDirectoryName(Path.GetDirectoryName(new FileInfo(java).ResolveLinkTarget(true)?.FullName ?? java));
			}
			catch (Exception) { }
			if (real is not null) yield return real;
		}
	}

	public static JavaRuntime? InspectJava(string javaHome)
	{
		var java = Path.Combine(javaHome, "bin", OperatingSystem.IsWindows() ? "java.exe" : "java");
		if (!File.Exists(java)) return null;
		var release = Path.Combine(javaHome, "release");
		var major = 0;
		if (File.Exists(release))
		{
			var line = File.ReadLines(release).FirstOrDefault(l => l.StartsWith("JAVA_VERSION=", StringComparison.Ordinal));
			var v = line?["JAVA_VERSION=".Length..].Trim('"') ?? "";
			var head = v.StartsWith("1.", StringComparison.Ordinal) ? v[2..] : v;
			var digits = new string(head.TakeWhile(char.IsDigit).ToArray());
			int.TryParse(digits, out major);
		}
		return new JavaRuntime(javaHome, java, major);
	}

	public static JavaRuntime? DetectJava(string home)
	{
		JavaRuntime? unknown = null;
		foreach (var h in JavaHomes(home))
		{
			if (!Directory.Exists(h) || InspectJava(h) is not { } j) continue;
			if (j.Major >= JavaMajorNeeded) return j;
			if (j.Major == 0) unknown ??= j;
		}
		return unknown;
	}

	public static IEnumerable<string> SearchFolders(string home)
	{
		if (Environment.GetEnvironmentVariable("GHIDRA_INSTALL_DIR") is { Length: > 0 } env) yield return env;
		yield return Path.Combine(home, HostInfo.DataFolderName, "tools", "ghidra");
		yield return Path.Combine(home, "ghidra");
		yield return Path.Combine(home, "Applications");
		yield return "/opt";
		yield return "/usr/share";
		yield return "/Applications";
		if (Environment.GetEnvironmentVariable("ProgramFiles") is { Length: > 0 } pf) yield return pf;
	}

	public static GhidraInstall? Inspect(string folder)
	{
		var props = Path.Combine(folder, "Ghidra", "application.properties");
		if (!File.Exists(props)) return null;
		var version = File.ReadLines(props).Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("application.version=", StringComparison.Ordinal))?["application.version=".Length..] ?? "";
		var win = OperatingSystem.IsWindows();
		var launcher = Path.Combine(folder, win ? "ghidraRun.bat" : "ghidraRun");
		if (!File.Exists(launcher)) return null;
		var headless = Path.Combine(folder, "support", win ? "analyzeHeadless.bat" : "analyzeHeadless");
		return new GhidraInstall(folder, version, launcher, File.Exists(headless) ? headless : null);
	}

	public static GhidraInstall? Detect(string home)
	{
		foreach (var root in SearchFolders(home))
		{
			if (!Directory.Exists(root)) continue;
			if (Inspect(root) is { } direct) return direct;
			IEnumerable<string> subs;
			try { subs = Directory.EnumerateDirectories(root, "ghidra*", SearchOption.TopDirectoryOnly).OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase).ToList(); }
			catch (Exception) { continue; }
			foreach (var s in subs)
				if (Inspect(s) is { } found) return found;
		}
		return null;
	}

	public static GhidraInstallPlan Plan(string home, GhidraDownload? jdk) =>
		new(jdk is null ? [Ghidra] : [Ghidra, jdk], Path.Combine(home, HostInfo.DataFolderName, "tools"));

	public static GhidraInstallPlan PlanWithJava(string home, string rid)
	{
		var folder = Path.Combine(home, HostInfo.DataFolderName, "tools");
		if (DetectJava(home) is { } found) return new([Ghidra], folder, found);
		var jdk = JavaFor(rid);
		if (jdk is { Sha256.Length: 64 }) return new([Ghidra, jdk], folder);
		return new([Ghidra], folder, null, $"Ghidra needs a Java {JavaMajorNeeded} or newer runtime (JDK) and none was found. Install one first (for example Eclipse Temurin {JavaMajorNeeded} from adoptium.net), or set JAVA_HOME, then open Ghidra.");
	}

	public static async Task<string> InstallAsync(GhidraInstallPlan plan, bool userConfirmed, Func<Uri, CancellationToken, Task<Stream>> fetch, IProgress<double>? progress, CancellationToken ct)
	{
		if (!userConfirmed && !ProofSkipConfirm)
			throw new InvalidOperationException("Ghidra is only downloaded after you confirm the download size.");
		if (!ProofSkipPin && plan.Downloads.FirstOrDefault(d => d.Sha256.Length != 64) is { } unpinned)
			throw new InvalidDataException($"{unpinned.Name} has no pinned SHA-256; nothing was downloaded.");
		Directory.CreateDirectory(plan.Folder);
		long done = 0;
		foreach (var d in plan.Downloads)
		{
			var file = Path.Combine(plan.Folder, Path.GetFileName(d.Url.LocalPath));
			var part = file + ".part";
			await using (var src = await fetch(d.Url, ct))
			await using (var dst = File.Create(part))
			{
				using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
				var buf = new byte[1 << 16];
				int n;
				while ((n = await src.ReadAsync(buf, ct)) > 0)
				{
					sha.AppendData(buf, 0, n);
					await dst.WriteAsync(buf.AsMemory(0, n), ct);
					done += n;
					if (plan.TotalBytes > 0) progress?.Report((double)done / plan.TotalBytes);
				}
				var got = Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
				if (!string.Equals(got, d.Sha256, StringComparison.OrdinalIgnoreCase))
				{
					dst.Close();
					File.Delete(part);
					throw new InvalidDataException($"{d.Name} did not match its published checksum; nothing was installed.");
				}
			}
			File.Move(part, file, true);
			await ExtractAsync(file, plan.Folder, ct);
		}
		return plan.Folder;
	}

	static async Task ExtractAsync(string file, string folder, CancellationToken ct)
	{
		var head = new byte[4];
		await using (var probe = File.OpenRead(file)) _ = await probe.ReadAsync(head, ct);
		if (head[0] == 0x1F && head[1] == 0x8B)
		{
			await using var fs = File.OpenRead(file);
			await using var gz = new System.IO.Compression.GZipStream(fs, System.IO.Compression.CompressionMode.Decompress);
			await System.Formats.Tar.TarFile.ExtractToDirectoryAsync(gz, folder, true, ct);
			return;
		}
		System.IO.Compression.ZipFile.ExtractToDirectory(file, folder, true);
	}

	public static ProcessStartInfo OpenCommand(GhidraInstall install, string file, string projectFolder, JavaRuntime? java = null)
	{
		var psi = OpenCommandCore(install, file, projectFolder);
		if (java is not null) psi.Environment["JAVA_HOME"] = java.Home;
		return psi;
	}

	static ProcessStartInfo OpenCommandCore(GhidraInstall install, string file, string projectFolder)
	{
		if (install.Headless is null)
			return new ProcessStartInfo(install.Launcher) { UseShellExecute = false };
		if (OperatingSystem.IsWindows() && (file + projectFolder).IndexOfAny(CmdMeta) >= 0)
			throw new ArgumentException("This file path has characters a Windows batch launcher cannot pass safely; rename or move the file first.");
		var psi = new ProcessStartInfo(install.Headless) { UseShellExecute = false };
		psi.ArgumentList.Add(projectFolder);
		psi.ArgumentList.Add("is2l");
		psi.ArgumentList.Add("-import");
		psi.ArgumentList.Add(file);
		psi.ArgumentList.Add("-overwrite");
		return psi;
	}
}
