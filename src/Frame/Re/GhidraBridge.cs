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
		$"Download and install {string.Join(" and ", Downloads.Select(d => d.Name))}? {TotalBytes / 1048576.0:N0} MB from {string.Join(" and ", Downloads.Select(d => d.Url.Host).Distinct())} into {Folder}. Nothing is downloaded until you press Install."
		+ (Java is { } j ? $" Ghidra will use the Java {j.Major} runtime found in {j.Home}." : "")
		+ (JavaMissing is { Length: > 0 } m ? " " + m : "");
}

public static class GhidraBridge
{
	public const string ToolId = "ghidra";
	public const string ToolName = "Open in Ghidra";

	internal static bool ProofSkipConfirm;
	internal static bool ProofSkipPin;

	internal static bool ProofNoByteCap;
	internal static bool ProofAnyOs;
	internal static bool ProofLaunchAnyway;

	static readonly char[] CmdMeta = ['"', '&', '|', '<', '>', '^', '%', '!', '\n', '\r'];

	public static readonly GhidraDownload Ghidra = new(
		"Ghidra 12.1.2",
		new Uri("https://github.com/NationalSecurityAgency/ghidra/releases/download/Ghidra_12.1.2_build/ghidra_12.1.2_PUBLIC_20260605.zip"),
		572803866,
		"b62e81a0390618466c019c60d8c2f796ced2509c4c1aea4a37644a77272cf99d");

	public const int JavaMajorNeeded = 21;

	const string TemurinBase = "https://github.com/adoptium/temurin21-binaries/releases/download/jdk-21.0.13.1%2B2/OpenJDK21U-jdk_";
	const string TemurinName = "Java 21 (Eclipse Temurin JDK 21.0.13.1+2)";

	public static GhidraDownload? JavaFor(string rid) => rid switch
	{
		"linux-x64" => new(TemurinName, new Uri(TemurinBase + "x64_linux_hotspot_21.0.13.1_2.tar.gz"), 207869899, "bb8a93f9ae6e7a693b2b721e85dbeff26ae1a77447985a8d7afcdd9c7cf6222e"),
		"linux-arm64" => new(TemurinName, new Uri(TemurinBase + "aarch64_linux_hotspot_21.0.13.1_2.tar.gz"), 206031041, "8c72816a6b308842d5ed1f13e5826b69c567da4784f7238d7e800efa71fe54b1"),
		"win-x64" => new(TemurinName, new Uri(TemurinBase + "x64_windows_hotspot_21.0.13.1_2.zip"), 205447663, "bbebea1469996b276683c9299c227b294f85c847039c82633218186a4ad4fbf2"),
		"osx-arm64" => new(TemurinName, new Uri(TemurinBase + "aarch64_mac_hotspot_21.0.13.1_2.tar.gz"), 199772678, "48067f2b7c958ed104a9d8a5749be7d25220b0a356b4d2d1bcfaab3e16ad0b14"),
		"osx-x64" => new(TemurinName, new Uri(TemurinBase + "x64_mac_hotspot_21.0.13.1_2.tar.gz"), 193986883, "1b5eff1741bb83d32e2e19aade71452bb42e40f047c01d3e178d438304c9a26d"),
		_ => null,
	};

	public static string CurrentOs =>
		OperatingSystem.IsAndroid() ? "android" : OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst() || OperatingSystem.IsTvOS() ? "ios" : OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : OperatingSystem.IsLinux() ? "linux" : "other";

	public static bool CanRunOn(string os) => ProofAnyOs || os is "linux" or "windows" or "macos";

	public static bool CanRun => CanRunOn(CurrentOs);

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
		if (!File.Exists(java) || !File.Exists(Path.Combine(javaHome, "bin", OperatingSystem.IsWindows() ? "javac.exe" : "javac"))) return null;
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
		yield return Path.Combine(home, HostInfo.DataFolderName, "tools");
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
		if (!ProofSkipPin && plan.Downloads.FirstOrDefault(d => d.Bytes <= 0) is { } unsized)
			throw new InvalidDataException($"{unsized.Name} has no pinned size; nothing was downloaded.");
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
				long got = 0;
				int n;
				while ((n = await src.ReadAsync(buf.AsMemory(0, (int)Math.Min(buf.Length, ProofNoByteCap ? buf.Length : d.Bytes - got + 1)), ct)) > 0)
				{
					got += n;
					if (got > d.Bytes && !ProofNoByteCap)
					{
						dst.Close();
						File.Delete(part);
						throw new InvalidDataException($"{d.Name} is longer than its pinned {d.Bytes:N0} bytes; the download was stopped and nothing was installed.");
					}
					sha.AppendData(buf, 0, n);
					await dst.WriteAsync(buf.AsMemory(0, n), ct);
					done += n;
					if (plan.TotalBytes > 0) progress?.Report((double)done / plan.TotalBytes);
				}
				var hash = Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
				if (!string.Equals(hash, d.Sha256, StringComparison.OrdinalIgnoreCase))
				{
					dst.Close();
					File.Delete(part);
					throw new InvalidDataException($"{d.Name} did not match its published checksum; nothing was installed.");
				}
			}
			File.Move(part, file, true);
			await ExtractAsync(file, plan.Folder, ct);
			File.Delete(file);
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

	public static async Task<string> InstallOverHttpAsync(GhidraInstallPlan plan, string home, string dataDir, IProgress<double>? progress, CancellationToken ct)
	{
		using var http = new HttpClient { Timeout = TimeSpan.FromHours(2) };
		try
		{
			var folder = await InstallAsync(plan, true, async (u, c) => await http.GetStreamAsync(u, c), progress, ct);
			var found = Find(home, dataDir);
			var java = DetectJava(home);
			return (found is null ? "The download was unpacked in " + folder + " but Ghidra was not found there." : $"Ghidra {found.Version} installed in {found.Folder}.")
				+ (java is null ? $" No Java {JavaMajorNeeded} JDK was found; install one (for example Eclipse Temurin {JavaMajorNeeded} from adoptium.net) or set JAVA_HOME." : $" It will use the Java {(java.Major > 0 ? java.Major.ToString() : "")} JDK in {java.Home}.");
		}
		catch (Exception e) when (e is HttpRequestException or IOException or InvalidDataException or InvalidOperationException or OperationCanceledException or UnauthorizedAccessException)
		{
			return "Ghidra was not installed: " + e.Message;
		}
	}

	public const string ProjectName = "is2l";

	static bool HasDotFolder(string path) =>
		Path.GetFullPath(path).Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries).Any(p => p.StartsWith('.'));

	public static string ProjectsFolder(string dataDir, string home)
	{
		var inData = Path.Combine(dataDir, "ghidra-projects");
		return HasDotFolder(inData) ? Path.Combine(home, "is2l-ghidra-projects") : inData;
	}

	public static string ImportLog(string dataDir) => Path.Combine(dataDir, "ghidra-last-import.log");

	public static string ChosenFile(string dataDir) => Path.Combine(dataDir, "ghidra-folder.txt");

	public static GhidraInstall? Chosen(string dataDir)
	{
		try
		{
			var f = ChosenFile(dataDir);
			if (!File.Exists(f)) return null;
			var folder = File.ReadAllText(f).Trim();
			return folder.Length > 0 && Directory.Exists(folder) ? InspectOrChild(folder) : null;
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
	}

	static GhidraInstall? InspectOrChild(string folder)
	{
		if (Inspect(folder) is { } direct) return direct;
		try
		{
			foreach (var s in Directory.EnumerateDirectories(folder, "ghidra*", SearchOption.TopDirectoryOnly).OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase))
				if (Inspect(s) is { } found) return found;
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
		return null;
	}

	public static string Choose(string dataDir, string folder)
	{
		if (InspectOrChild(folder) is not { } found)
			return $"{folder} is not a Ghidra folder (it has no ghidraRun and Ghidra/application.properties). Nothing was changed.";
		Directory.CreateDirectory(dataDir);
		File.WriteAllText(ChosenFile(dataDir), found.Folder);
		return $"Open in Ghidra will use Ghidra {found.Version} in {found.Folder}.";
	}

	public static GhidraInstall? Find(string home, string dataDir) => Chosen(dataDir) ?? Detect(home);

	public sealed record OpenResult(bool Opened, bool Missing, string Message);

	public sealed record OpenCommands(ProcessStartInfo Import, ProcessStartInfo Launch, string ProjectFile, string Program);

	public static string MissingMessage =>
		$"Ghidra is not installed. Install Ghidra… downloads it ({Ghidra.Bytes / 1048576.0:N0} MB, after you confirm), or Choose Ghidra folder… points the app at a copy you already have.";

	public static OpenCommands OpenPlan(GhidraInstall install, string file, string projectsFolder, JavaRuntime? java = null)
	{
		if (install.Headless is null)
			throw new InvalidOperationException($"The Ghidra in {install.Folder} has no support/analyzeHeadless, so the app cannot import a file into it.");
		if (OperatingSystem.IsWindows() && (file + projectsFolder).IndexOfAny(CmdMeta) >= 0)
			throw new ArgumentException("This file path has characters a Windows batch launcher cannot pass safely; rename or move the file first.");
		var import = new ProcessStartInfo(install.Headless) { UseShellExecute = false };
		foreach (var a in new[] { projectsFolder, ProjectName, "-import", file, "-overwrite", "-noanalysis" })
			import.ArgumentList.Add(a);
		var gpr = Path.Combine(projectsFolder, ProjectName + ".gpr");
		var launch = new ProcessStartInfo(install.Launcher) { UseShellExecute = false };
		launch.ArgumentList.Add(gpr);
		foreach (var psi in new[] { import, launch })
		{
			if (java is null) continue;
			psi.Environment["JAVA_HOME"] = java.Home;
			psi.Environment["PATH"] = Path.Combine(java.Home, "bin") + Path.PathSeparator + (Environment.GetEnvironmentVariable("PATH") ?? "");
		}
		return new OpenCommands(import, launch, gpr, Path.GetFileName(file));
	}

	public static async Task<OpenResult> OpenAsync(string? file, string home, string dataDir, string os, Func<ProcessStartInfo, bool, CancellationToken, Task<(int Code, string Output)>> run, CancellationToken ct)
	{
		if (!CanRunOn(os))
			return new(false, false, "Ghidra runs on a computer (Windows, macOS or Linux), not on this device.");
		if (string.IsNullOrWhiteSpace(file) || !File.Exists(file))
			return new(false, false, "Open a file first, then press Open in Ghidra.");
		if (Find(home, dataDir) is not { } install)
			return new(false, true, MissingMessage);
		var java = DetectJava(home);
		if (java is null || (java.Major > 0 && java.Major < JavaMajorNeeded))
			return new(false, true, $"Ghidra {install.Version} is in {install.Folder}, but it needs a Java {JavaMajorNeeded} or newer JDK and none was found. Install Ghidra… can download one, or set JAVA_HOME.");
		OpenCommands plan;
		try { plan = OpenPlan(install, file, ProjectsFolder(dataDir, home), java); }
		catch (Exception e) when (e is InvalidOperationException or ArgumentException) { return new(false, false, e.Message); }
		if (HasDotFolder(ProjectsFolder(dataDir, home)))
			return new(false, false, $"Ghidra does not accept a project folder with a name that starts with a dot, and {ProjectsFolder(dataDir, home)} has one.");
		Directory.CreateDirectory(ProjectsFolder(dataDir, home));
		try
		{
			var (code, output) = await run(plan.Import, true, ct);
			try
			{
				Directory.CreateDirectory(dataDir);
				File.WriteAllText(ImportLog(dataDir), output);
			}
			catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
			var imported = output.Contains("Import succeeded", StringComparison.Ordinal) || output.Contains("REPORT: Save succeeded", StringComparison.Ordinal);
			if ((code != 0 || !imported) && !ProofLaunchAnyway)
			{
				var locked = output.Contains("LockException", StringComparison.Ordinal) || output.Contains("Unable to lock project", StringComparison.Ordinal);
				var tail = string.Join(" | ", output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(l => l.Contains("ERROR", StringComparison.Ordinal) || l.Contains("Exception", StringComparison.Ordinal)).TakeLast(3));
				return new(false, false, locked
					? $"Ghidra already has the {ProjectName} project open, so the file was not imported. In Ghidra use File > Import File on {file}, or close Ghidra and press Open in Ghidra again."
					: $"Ghidra could not import {Path.GetFileName(file)} (exit {code}); its full output is in {ImportLog(dataDir)}. {tail}".TrimEnd());
			}
			var (started, startOutput) = await run(plan.Launch, false, ct);
			if (started != 0)
				return new(false, false, $"{Path.GetFileName(file)} was imported into {plan.ProjectFile}, but Ghidra did not start (exit {started}). {startOutput}".TrimEnd());
			return new(true, false, $"Ghidra {install.Version} is opening project {ProjectName} ({plan.ProjectFile}) with {plan.Program} imported. Double-click it there to open it in the CodeBrowser. The first time, Ghidra shows its own user agreement before its window.");
		}
		catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
		{
			return new(false, false, "Ghidra could not be started: " + e.Message);
		}
	}

	public static async Task<(int Code, string Output)> RunProcessAsync(ProcessStartInfo psi, bool wait, CancellationToken ct)
	{
		if (!wait)
		{
			using var started = Process.Start(psi);
			return (started is null ? 1 : 0, "");
		}
		psi.RedirectStandardOutput = true;
		psi.RedirectStandardError = true;
		using var p = Process.Start(psi) ?? throw new InvalidOperationException("the process did not start");
		var o = p.StandardOutput.ReadToEndAsync(ct);
		var e = p.StandardError.ReadToEndAsync(ct);
		try { await p.WaitForExitAsync(ct); }
		catch (OperationCanceledException) { try { p.Kill(true); } catch (Exception) { } throw new InvalidOperationException("cancelled"); }
		return (p.ExitCode, await o + "\n" + await e);
	}
}
