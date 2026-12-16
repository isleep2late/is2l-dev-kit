using System.Diagnostics;
using System.Security.Cryptography;
using Isleep2late.Plugins;

namespace Isleep2late.Files.Services.Re;

public sealed record GhidraInstall(string Folder, string Version, string Launcher, string? Headless);

public sealed record GhidraDownload(string Name, Uri Url, long Bytes, string Sha256);

public sealed record GhidraInstallPlan(IReadOnlyList<GhidraDownload> Downloads, string Folder)
{
	public long TotalBytes => Downloads.Sum(d => d.Bytes);

	public string Question =>
		$"Download and install {(Downloads.Count > 1 ? "Ghidra and a Java runtime" : "Ghidra")}? {TotalBytes / 1048576.0:N0} MB from {string.Join(" and ", Downloads.Select(d => d.Url.Host).Distinct())} into {Folder}. Nothing is downloaded until you press Install.";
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
			System.IO.Compression.ZipFile.ExtractToDirectory(file, plan.Folder, true);
		}
		return plan.Folder;
	}

	public static ProcessStartInfo OpenCommand(GhidraInstall install, string file, string projectFolder)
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
