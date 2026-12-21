using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Isleep2late.Files.Services.Plugins;

public sealed record InstalledPlugin(PluginManifest Manifest, string Folder)
{
	public SignatureCheck Signature { get; init; } = SignatureCheck.None;

	public bool Seeded { get; init; }

	public string FilePath(string relative) => Path.Combine(Folder, relative.Replace('/', Path.DirectorySeparatorChar));
}

public sealed record PluginState(IReadOnlySet<string> Hidden, IReadOnlySet<string> Disabled)
{
	public IReadOnlyList<string> Favourites { get; init; } = [];

	public IReadOnlyList<string> Order { get; init; } = [];

	public static PluginState Empty { get; } = new(new HashSet<string>(StringComparer.OrdinalIgnoreCase), new HashSet<string>(StringComparer.OrdinalIgnoreCase));
}

public sealed class PluginStore
{
	public const string FolderName = "plugins";
	public const string InstalledFolder = "installed";
	public const string StateFile = "state.json";
	public const string Extension = ".is2lplug";
	public const long MaxEntryBytes = 256L * 1024 * 1024;
	public const long MaxTotalBytes = 768L * 1024 * 1024;
	public const long MaxManifestBytes = 1024 * 1024;
	public const string RemoveMarker = ".remove";

	internal static bool ProofFrameIsProduct;

	private readonly string? rootOverride;
	private readonly object gate = new();

	public PluginStore(string? root = null) => rootOverride = root;

	public Func<string, bool> DeleteFolder { get; init; } = DeleteNow;

	public long EntryCap { get; init; } = MaxEntryBytes;

	public long TotalCap { get; init; } = MaxTotalBytes;

	private static bool DeleteNow(string dir)
	{
		try
		{
			Directory.Delete(dir, true);
			return true;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return false;
		}
	}

	private sealed class Refused(string why) : Exception(why);

	private static bool Unreadable(Exception ex) =>
		ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or NotSupportedException or System.Security.SecurityException;

	public string Root
	{
		get
		{
			var dir = rootOverride ?? Path.Combine(AppPaths.AppDataDirectory, FolderName);
			Directory.CreateDirectory(dir);
			return dir;
		}
	}

	public string RootPath => rootOverride ?? Path.Combine(AppPaths.AppDataDirectory, FolderName);

	public string InstalledRoot => Path.Combine(Root, InstalledFolder);

	public List<string> Problems { get; } = [];

	public IReadOnlyList<string> ProblemsNow()
	{
		lock (gate)
			return Problems.ToArray();
	}

	public IReadOnlyList<InstalledPlugin> Installed()
	{
		lock (gate)
		{
			Problems.RemoveAll(p => !p.StartsWith(StateFile, StringComparison.Ordinal));
			var list = new List<InstalledPlugin>();
			try
			{
				var trusted = PluginSignature.Trusted(Root, Problems);
				if (!Directory.Exists(InstalledRoot))
					return list;
				foreach (var idDir in Directory.EnumerateDirectories(InstalledRoot).ToList())
				{
					if (Path.GetFileName(idDir).StartsWith('.') || File.Exists(Path.Combine(idDir, RemoveMarker)))
					{
						DeleteFolder(idDir);
						continue;
					}
					AddVersions(idDir, list, trusted);
				}
			}
			catch (Exception ex) when (Unreadable(ex))
			{
				Problems.Add($"the plug-in folder could not be read: {ex.Message}");
			}
			return list;
		}
	}

	private void AddVersions(string idDir, List<InstalledPlugin> list, IReadOnlyList<PluginTrustKey> trusted)
	{
		try
		{
				foreach (var verDir in Directory.EnumerateDirectories(idDir))
				{
					if (Path.GetFileName(verDir).StartsWith('.'))
					{
						TryDelete(verDir);
						continue;
					}
					var manifestPath = Path.Combine(verDir, PluginManifest.FileName);
					try
					{
						var manifestBytes = File.ReadAllBytes(manifestPath);
						var (manifest, error) = PluginManifest.Parse(Encoding.UTF8.GetString(manifestBytes));
						if (manifest is null)
							Problems.Add($"{Path.GetFileName(idDir)}/{Path.GetFileName(verDir)}: {error}");
						else if (!string.Equals(manifest.Id, Path.GetFileName(idDir), StringComparison.OrdinalIgnoreCase) || manifest.Version != Path.GetFileName(verDir))
							Problems.Add($"{Path.GetFileName(idDir)}/{Path.GetFileName(verDir)}: the folder does not match {manifest.Id} {manifest.Version}");
						else
						{
							var sigPath = Path.Combine(verDir, PluginSignature.FileName);
							var sig = File.Exists(sigPath) ? File.ReadAllBytes(sigPath) : null;
							list.Add(new InstalledPlugin(manifest, verDir) { Signature = PluginSignature.Verify(manifestBytes, sig, trusted), Seeded = PluginSeeds.Matches(manifest.Id, manifest.Version, Convert.ToHexStringLower(SHA256.HashData(manifestBytes))) });
						}
					}
					catch (Exception ex) when (Unreadable(ex))
					{
						Problems.Add($"{Path.GetFileName(idDir)}/{Path.GetFileName(verDir)}: {ex.Message}");
					}
				}
		}
		catch (Exception ex) when (Unreadable(ex))
		{
			Problems.Add($"{Path.GetFileName(idDir)}: {ex.Message}");
		}
	}

	private static void TryDelete(string dir)
	{
		try
		{
			Directory.Delete(dir, true);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
		}
	}

	public IReadOnlyList<InstalledPlugin> Newest() =>
		Installed().GroupBy(p => p.Manifest.Id, StringComparer.OrdinalIgnoreCase)
			.Select(g => g.OrderByDescending(p => PluginVersion.Parse(p.Manifest.Version)).First())
			.OrderBy(p => p.Manifest.Name, StringComparer.OrdinalIgnoreCase)
			.ToList();

	public PluginState LoadState()
	{
		lock (gate)
			Problems.RemoveAll(p => p.StartsWith(StateFile, StringComparison.Ordinal));
		try
		{
			var path = Path.Combine(Root, StateFile);
			if (!File.Exists(path))
				return PluginState.Empty;
			using var doc = JsonDocument.Parse(File.ReadAllText(path));
			return new PluginState(Set(doc.RootElement, "hidden"), Set(doc.RootElement, "disabled")) { Favourites = PluginFavourites.Read(doc.RootElement), Order = PanelOrder.Read(doc.RootElement) };
		}
		catch (Exception ex) when (Unreadable(ex) || ex is JsonException)
		{
			lock (gate)
				Problems.Add($"{StateFile} could not be read ({Reason(ex.Message)}); every plug-in is shown, in the usual order, until a change is saved");
			return PluginState.Empty;
		}

		static HashSet<string> Set(JsonElement e, string name)
		{
			var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var arr) && arr.ValueKind == JsonValueKind.Array)
			{
				foreach (var s in arr.EnumerateArray())
				{
					if (s.ValueKind == JsonValueKind.String && s.GetString() is { Length: > 0 } v)
						set.Add(v);
				}
			}
			return set;
		}
	}

	public string? SaveState(PluginState state)
	{
		lock (gate)
		{
			try
			{
			var fields = new Dictionary<string, object>
			{
				["schema"] = "is2l-plugin-state/1",
				["hidden"] = state.Hidden.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToArray(),
				["disabled"] = state.Disabled.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToArray(),
			};
			if (state.Favourites.Count > 0)
				fields[PluginFavourites.Key] = state.Favourites.ToArray();
			if (state.Order.Count > 0)
				fields[PanelOrder.Key] = state.Order.ToArray();
			var json = JsonSerializer.Serialize(fields, new JsonSerializerOptions { WriteIndented = true });
			var path = Path.Combine(Root, StateFile);
			var tmp = path + ".tmp";
			File.WriteAllText(tmp, json, new UTF8Encoding(false));
			File.Move(tmp, path, true);
			return null;
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				return $"The plug-in list could not be saved ({Reason(ex.Message)}); nothing was changed.";
			}
		}
	}

	public static string Sha256(Stream stream) => Convert.ToHexStringLower(SHA256.HashData(stream));

	public (bool Ok, string Message, InstalledPlugin? Plugin) InstallFile(string path)
	{
		try
		{
			using var stream = File.OpenRead(path);
			return Install(stream);
		}
		catch (Exception ex) when (Unreadable(ex))
		{
			return (false, NotInstalled(ex.Message), null);
		}
	}

	public (bool Ok, string Message, InstalledPlugin? Plugin) Install(Stream package, Func<PluginManifest, string?>? expect = null) => Install(package, expect, false);

	public (bool Ok, string Message, InstalledPlugin? Plugin) InstallSeed(Stream package) => Install(package, null, true);

	private (bool Ok, string Message, InstalledPlugin? Plugin) Install(Stream package, Func<PluginManifest, string?>? expect, bool seed)
	{
		string? createdIdDir = null;
		lock (gate)
		{
			string? staging = null;
			try
			{
				using var zip = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true);
				var manifestEntry = zip.Entries.FirstOrDefault(e => e.FullName == PluginManifest.FileName);
				if (manifestEntry is null)
					return Refuse("the package has no plugin.json at its top level");
				if (manifestEntry.Length > MaxManifestBytes)
					return Refuse("plugin.json is larger than 1 MiB");
				var manifestBytes = ReadEntry(manifestEntry, MaxManifestBytes, "plugin.json is larger than 1 MiB");
				var (manifest, error) = PluginManifest.Parse(Encoding.UTF8.GetString(manifestBytes));
				if (manifest is null)
					return Refuse(error!);
				if (expect?.Invoke(manifest) is { } unexpected)
					return Refuse(unexpected);
				var sigEntry = zip.Entries.FirstOrDefault(e => e.FullName == PluginSignature.FileName);
				if (sigEntry is not null && sigEntry.Length > PluginSignature.MaxBytes)
					return Refuse($"{PluginSignature.FileName} is larger than {PluginSignature.MaxBytes / 1024} KiB");
				var sigBytes = sigEntry is null ? null : ReadEntry(sigEntry, PluginSignature.MaxBytes, $"{PluginSignature.FileName} is larger than {PluginSignature.MaxBytes / 1024} KiB");
				var signature = PluginSignature.Verify(manifestBytes, sigBytes, PluginSignature.Trusted(Root));
				if (signature.State == SignatureState.Bad)
					return Refuse(signature.Text.TrimEnd('.'));
				var manifestSha = Convert.ToHexStringLower(SHA256.HashData(manifestBytes));
				if (seed && !PluginSeeds.Matches(manifest.Id, manifest.Version, manifestSha))
					return Refuse($"{manifest.Id} {manifest.Version} is not one of the add-ons that come with this app");
				if (!seed && PluginSeeds.Reserved(manifest.Id) && !PluginSeeds.ReleaseSigned(signature) && PluginHost2.ProofPlant != "seed-reserved-open")
					return Refuse($"ids that start with {PluginSeeds.ReservedPrefix} belong to the add-ons that come with the app, and an update for one must be signed with the app's release key ({signature.Text.TrimEnd('.')})");
				if (!seed && PluginSeeds.Bundled(manifest.Id) is { } bundled && PluginVersion.Compare(manifest.Version, bundled.Version) < 0 && PluginHost2.ProofPlant != "seed-below-open")
					return Refuse($"{bundled.Name} {bundled.Version} comes with the app, and {manifest.Version} is older, so it would never be used");
				if ((!seed || PluginHost2.ProofPlant == "seed-only-signed") && OnlySigned && !signature.Trusted)
					return Refuse($"only signed plug-ins are allowed here, and this one is not signed by a trusted key ({signature.Text.TrimEnd('.')})");
				var before = Installed();
				var earlierSigned = before.Where(p => string.Equals(p.Manifest.Id, manifest.Id, StringComparison.OrdinalIgnoreCase) && HoldsKey(p.Signature))
					.OrderByDescending(p => PluginVersion.Parse(p.Manifest.Version)).FirstOrDefault();
				if ((!seed || PluginHost2.ProofPlant == "seed-same-key") && earlierSigned is not null && (!HoldsKey(signature) || signature.KeyId != earlierSigned.Signature.KeyId))
					return Refuse($"{manifest.Name} {earlierSigned.Manifest.Version} is installed signed {(earlierSigned.Signature.Owner is { } owner ? "by " + owner : "with a key this app does not trust")} (key {earlierSigned.Signature.KeyId}); a new version must be signed by the same key");
				var signedRival = manifest.Replaces is null || (seed && PluginHost2.ProofPlant != "seed-rival-refused") ? null : before.FirstOrDefault(p => p.Signature.Trusted
					&& (!p.Seeded || PluginHost2.ProofPlant == "seed-rival-refused")
					&& !string.Equals(p.Manifest.Id, manifest.Id, StringComparison.OrdinalIgnoreCase)
					&& string.Equals(p.Manifest.Replaces, manifest.Replaces, StringComparison.OrdinalIgnoreCase)
					&& (!signature.Trusted || signature.KeyId != p.Signature.KeyId));
				if (signedRival is not null)
					return Refuse($"{manifest.Replaces} is already replaced by {signedRival.Manifest.Name} {signedRival.Manifest.Version}, signed by {signedRival.Signature.Owner} (key {signedRival.Signature.KeyId}); another replacement must be signed by the same key, or remove that one first");
				var newerInstalled = before.Where(p => string.Equals(p.Manifest.Id, manifest.Id, StringComparison.OrdinalIgnoreCase) && PluginVersion.Compare(p.Manifest.Version, manifest.Version) > 0)
					.OrderByDescending(p => PluginVersion.Parse(p.Manifest.Version)).FirstOrDefault();
				if (newerInstalled is not null)
					return Refuse($"{manifest.Name} {newerInstalled.Manifest.Version} is installed and is newer than {manifest.Version}, so {manifest.Version} would never be used; {RemoveFirst(newerInstalled.Manifest)}");
				if (PluginHost2.Admit(manifest, signature, Head ?? PluginRegistry.CurrentHead, PluginHost2.CoreNativeBuild) is { } refused)
					return Refuse(refused);
				if (manifest.Api > Isleep2late.Plugins.PluginApi.Version)
					return Refuse($"it needs plug-in API {manifest.Api}; this frame offers API {Isleep2late.Plugins.PluginApi.Version}. Update the frame first");
				if (PluginVersion.Compare(manifest.MinFrame, ProofFrameIsProduct ? HostInfo.ProductVersion : Isleep2late.Plugins.PluginApi.FrozenFrame) > 0)
					return Refuse($"it needs frame {manifest.MinFrame} or newer; this is frame {Isleep2late.Plugins.PluginApi.FrozenFrame}");
				if (BuiltinPlugins.Find(manifest.Id) is not null && manifest.Replaces is null)
					return Refuse($"its id {manifest.Id} is a built-in plug-in's; a replacement names it in \"replaces\"");
				if (manifest.Replaces is { } rep && BuiltinPlugins.Find(rep) is not { } replaced)
					return Refuse($"it replaces {rep}, which is not a built-in plug-in");
				if (manifest.Replaces is { } rep2 && BuiltinPlugins.Find(rep2) is { } replaced2 && replaced2.Kind != manifest.Kind)
					return Refuse($"it replaces {rep2}, a {replaced2.Kind} plug-in, but it is a {manifest.Kind} plug-in");
				if (BuiltinPlugins.Find(manifest.Replaces) is { Core: true, Kind: not PluginKind.Part } frame)
					return Refuse($"it replaces {frame.Name}, which is the frame itself and cannot be replaced");
				if (manifest.Kind == PluginKind.Part && BuiltinPlugins.Find(manifest.Replaces ?? "") is { PartAssembly: { } partName } && !string.Equals(partName, manifest.Part, StringComparison.Ordinal))
					return Refuse($"it replaces the {partName} part but names the part {manifest.Part}");

				var listed = manifest.Files.ToDictionary(f => f.Path, StringComparer.Ordinal);
				long total = 0;
				foreach (var entry in zip.Entries)
				{
					if (entry.FullName.EndsWith('/') && entry.Length == 0)
						continue;
					if (entry.FullName is PluginManifest.FileName or PluginSignature.FileName)
						continue;
					if (!listed.ContainsKey(entry.FullName))
						return Refuse($"{entry.FullName} is in the package but not listed in plugin.json");
					if (entry.Length > EntryCap)
						return Refuse($"{entry.FullName} is larger than {Size(EntryCap)}");
					total += entry.Length;
					if (total > TotalCap)
						return Refuse($"the package unpacks to more than {Size(TotalCap)}");
				}
				total = 0;

				var idDir = Path.Combine(InstalledRoot, manifest.Id);
				var finalDir = Path.Combine(idDir, manifest.Version);
				var rootFull = Path.GetFullPath(InstalledRoot) + Path.DirectorySeparatorChar;
				if (!Path.GetFullPath(finalDir).StartsWith(rootFull, StringComparison.Ordinal) || Path.GetFileName(finalDir) != manifest.Version)
					return Refuse($"the version {manifest.Version} would be written outside the plug-in folder");
				if (Directory.Exists(idDir) && File.Exists(Path.Combine(idDir, RemoveMarker)) && !DeleteFolder(idDir))
					return Refuse($"{manifest.Id} is being removed and its files are still in use; restart the app, then add it again");
				if (Directory.Exists(finalDir) || (Directory.Exists(idDir) && Installed().Any(p => string.Equals(p.Manifest.Id, manifest.Id, StringComparison.OrdinalIgnoreCase) && PluginVersion.Compare(p.Manifest.Version, manifest.Version) == 0)))
					return Refuse($"{manifest.Name} {manifest.Version} is already installed");
				if (!Directory.Exists(idDir))
					createdIdDir = idDir;
				Directory.CreateDirectory(idDir);
				staging = Path.Combine(idDir, "." + manifest.Version + "-" + Guid.NewGuid().ToString("N")[..8]);
				Directory.CreateDirectory(staging);
				var stagingFull = Path.GetFullPath(staging) + Path.DirectorySeparatorChar;

				foreach (var file in manifest.Files)
				{
					var entry = zip.GetEntry(file.Path);
					if (entry is null)
						return Refuse($"{file.Path} is listed in plugin.json but missing from the package", staging);
					var target = Path.GetFullPath(Path.Combine(staging, file.Path.Replace('/', Path.DirectorySeparatorChar)));
					if (!target.StartsWith(stagingFull, StringComparison.Ordinal))
						return Refuse($"{file.Path} would be written outside the plug-in folder", staging);
					Directory.CreateDirectory(Path.GetDirectoryName(target)!);
					using (var input = entry.Open())
					using (var output = File.Create(target))
						total += CopyCapped(input, output, Math.Min(EntryCap, TotalCap - total),
							$"{file.Path} unpacks to more than the package may hold ({Size(EntryCap)} a file, {Size(TotalCap)} in all)");
					string got;
					using (var check = File.OpenRead(target))
						got = Sha256(check);
					if (got != file.Sha256)
						return Refuse($"{file.Path} does not match plugin.json: its SHA-256 starts {got[..12]} where plugin.json lists {file.Sha256[..12]}", staging);
				}
				var onDisk = Directory.EnumerateFiles(staging, "*", SearchOption.AllDirectories)
					.Select(f => Path.GetRelativePath(staging, f).Replace(Path.DirectorySeparatorChar, '/')).ToHashSet(StringComparer.Ordinal);
				if (onDisk.Count != manifest.Files.Count || manifest.Files.Any(f => !onDisk.Contains(f.Path)))
					return Refuse("the files written do not match the files plugin.json lists (two names fell on one file on this system)", staging);
				File.WriteAllBytes(Path.Combine(staging, PluginManifest.FileName), manifestBytes);
				if (sigBytes is not null)
					File.WriteAllBytes(Path.Combine(staging, PluginSignature.FileName), sigBytes);
				Directory.Move(staging, finalDir);
				staging = null;
				var installed = new InstalledPlugin(manifest, finalDir) { Signature = signature, Seeded = PluginSeeds.Matches(manifest.Id, manifest.Version, manifestSha) };
				return (true, $"{manifest.Name} {manifest.Version} is installed.{RestartNote(manifest)}", installed);
			}
			catch (InvalidDataException ex)
			{
				return Refuse("the file is not a plug-in package (zip): " + ex.Message, staging);
			}
			catch (Refused ex)
			{
				return Refuse(ex.Message, staging);
			}
			catch (Exception ex) when (Unreadable(ex))
			{
				return Refuse(ex.Message, staging);
			}
		}

		(bool, string, InstalledPlugin?) Refuse(string why, string? cleanup = null)
		{
			if (cleanup is not null)
				TryDelete(cleanup);
			if (createdIdDir is not null && Directory.Exists(createdIdDir) && !Directory.EnumerateFileSystemEntries(createdIdDir).Any())
				TryDelete(createdIdDir);
			return (false, NotInstalled(why), null);
		}
	}

	private static string Size(long bytes) => bytes >= 1024 * 1024 ? $"{bytes / (1024 * 1024)} MiB" : $"{bytes} bytes";

	private static byte[] ReadEntry(ZipArchiveEntry entry, long cap, string tooLarge)
	{
		using var input = entry.Open();
		using var ms = new MemoryStream();
		CopyCapped(input, ms, cap, tooLarge);
		return ms.ToArray();
	}

	private static long CopyCapped(Stream input, Stream output, long cap, string tooLarge)
	{
		var buffer = new byte[81920];
		long done = 0;
		int n;
		while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
		{
			done += n;
			if (done > cap)
				throw new Refused(tooLarge);
			output.Write(buffer, 0, n);
		}
		return done;
	}

	public bool OnlySigned
	{
		get
		{
			try
			{
				return File.Exists(Path.Combine(Root, PluginSignature.OnlySignedFile));
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				return false;
			}
		}
	}

	public string SetOnlySigned(bool on) => SetOnlySigned(on, PluginSignature.Trusted(Root).Count);

	internal string SetOnlySigned(bool on, int trustedKeys)
	{
		try
		{
			var path = Path.Combine(Root, PluginSignature.OnlySignedFile);
			if (on && trustedKeys == 0)
				return $"The setting was not changed: this app trusts no signing key, so every plug-in would be refused. Add a line \"<name> <base64 public key>\" to {PluginSignature.TrustFile} in {Root} first.";
			if (on)
				File.WriteAllText(path, "only plug-ins signed by a trusted key install" + Environment.NewLine);
			else
				File.Delete(path);
			return on
				? "Only plug-ins signed by a trusted key install from now on. Plug-ins already installed stay."
				: "Unsigned plug-ins can be installed again; the list says which ones are signed.";
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return $"The setting was not changed: {Reason(ex.Message)}.";
		}
	}

	public const string RestartSentence = " Restart the app to use it.";

	public static string Restart(PluginManifest manifest) => manifest.Kind is PluginKind.Panel or PluginKind.Part or PluginKind.Data or PluginKind.Core
		? RestartSentence
		: "";

	public string? Head { get; set; }

	public bool AppStarting { get; set; }

	public string RestartNote(PluginManifest manifest) => Restart(manifest, Head, !AppStarting);

	public static string Restart(PluginManifest manifest, string? head, bool appRunning) =>
		head is not null && !manifest.RunsOn(head) ? NotForThisDevice(manifest)
		: appRunning ? Restart(manifest)
		: "";

	public static string NotForThisDevice(PluginManifest manifest) =>
		$" It is made for {string.Join(", ", manifest.Heads)}, not for this device, so it adds nothing here; it stays in the list.";

	public static string Reason(string? message) => (message ?? "").Trim().TrimEnd('.', ' ');

	public static string NotInstalled(string? why) => $"The plug-in was not installed: {Reason(why)}. Nothing was changed.";

	public static string NotUpdated(string? why) => $"The plug-in was not updated: {Reason(why)}. Nothing was changed.";

	public static string AsUpdate(string line)
	{
		const string installed = "was not installed";
		var at = line.IndexOf(installed, StringComparison.Ordinal);
		return at < 0 ? line : string.Concat(line.AsSpan(0, at), "was not updated", line.AsSpan(at + installed.Length));
	}

	public static string RemoveFirst(PluginManifest installed) =>
		$"remove {(installed.Name.Length > 0 ? installed.Name : installed.Id)} first, then add this version";

	public IReadOnlySet<string>? LoadedAtStart { get; set; }

	internal static bool ProofRemoveAlwaysRestarts;

	public bool LoadedHere(string id) => ProofRemoveAlwaysRestarts || LoadedAtStart is not { } atStart || atStart.Contains(id);

	public const string DataFolder = "data";

	private void DropEmptyData(string id)
	{
		try
		{
			var data = Path.Combine(Root, DataFolder, id);
			if (Directory.Exists(data) && !Directory.EnumerateFileSystemEntries(data).Any())
				Directory.Delete(data);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
		}
	}

	public static string Removed(string name, bool loadsHere, bool appRunning) =>
		loadsHere && appRunning ? $"{name} was removed. Restart the app to finish." : $"{name} was removed.";

	public static string RemovedInUse(string name) =>
		$"{name} was removed. Some of its files are in use by the running app; they are cleared at the next start.";

	public (bool Ok, string Message) Remove(string id, string? version = null)
	{
		lock (gate)
		{
			if (!PluginManifest.IdOk(id))
				return (false, "That is not a plug-in id.");
			var idDir = Path.Combine(InstalledRoot, id);
			if (!Directory.Exists(idDir))
				return (false, $"{id} is not installed.");
			var had = Newest().FirstOrDefault(p => string.Equals(p.Manifest.Id, id, StringComparison.OrdinalIgnoreCase));
			var name = had?.Manifest.Name is { Length: > 0 } known ? known : id;
			if (version is null && Installed().Where(p => string.Equals(p.Manifest.Id, id, StringComparison.OrdinalIgnoreCase)).ToList() is { } all && all.Any(p => p.Seeded))
			{
				var own = all.Where(p => !p.Seeded).ToList();
				if (own.Count == 0)
					return (false, $"{name} comes with the app, so it cannot be removed; hide it instead, or update it from a newer file.");
				try
				{
					foreach (var p in own)
						Directory.Delete(p.Folder, true);
				}
				catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
				{
					return (false, $"{name} was not removed: {Reason(ex.Message)}.");
				}
				var kept = all.First(p => p.Seeded).Manifest.Version;
				return (true, $"{name} {string.Join(", ", own.Select(p => p.Manifest.Version))} was removed; {kept}, which comes with the app, is used again.{((had is null || Head is null || had.Manifest.RunsOn(Head)) && LoadedHere(id) && !AppStarting ? " Restart the app to finish." : "")}");
			}
			var loadsHere = (had is null || Head is null || had.Manifest.RunsOn(Head)) && LoadedHere(id);
			try
			{
				if (version is null)
				{
					File.WriteAllText(Path.Combine(idDir, RemoveMarker), "removed" + Environment.NewLine);
					var cleared = DeleteFolder(idDir);
					DropEmptyData(id);
					if (!cleared)
						return (true, RemovedInUse(name));
				}
				else
				{
					var dir = Path.Combine(idDir, version);
					if (!Directory.Exists(dir))
						return (false, $"{id} {version} is not installed.");
					Directory.Delete(dir, true);
					if (!Directory.EnumerateFileSystemEntries(idDir).Any())
						Directory.Delete(idDir);
				}
				return (true, Removed(name, loadsHere, !AppStarting));
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				return (false, $"{name} was not removed: {Reason(ex.Message)}.");
			}
		}
	}

	internal static bool ProofSameKeyTrustedOnly;

	public static bool HoldsKey(SignatureCheck signature) =>
		signature.KeyId is not null && (signature.State == SignatureState.Signed || (signature.State == SignatureState.UnknownKey && !ProofSameKeyTrustedOnly));
}
