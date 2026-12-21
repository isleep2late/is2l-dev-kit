using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Isleep2late.Files.Services.Plugins;

public sealed record BundledAddon(string Name, byte[] Package);

public sealed record BundledSeed(string Id, string Name, string Version, string ManifestSha256, IReadOnlyList<string> Permissions, IReadOnlyDictionary<string, string> Files);

public static class PluginSeeds
{
	public const string FolderName = "addons";
	public const string IndexFile = "bundled.txt";
	public const string RecordFile = "seeds.json";
	public const string ReservedPrefix = "is2l.";
	public const string Group = "Bundled add-ons";
	public const string EmptyNote = "None yet. Add-ons that come with the app are listed here, each with its own version, and can be updated from a newer file without a new app version.";

	internal static string? ProofReleaseKey;

	private static IReadOnlyDictionary<string, BundledSeed> current = new Dictionary<string, BundledSeed>(StringComparer.OrdinalIgnoreCase);

	public static IReadOnlyCollection<BundledSeed> Current => current.Values.ToList();

	public static BundledSeed? Bundled(string? id) => id is not null && current.TryGetValue(id, out var seed) ? seed : null;

	public static void UseForTests(IEnumerable<BundledSeed>? seeds) =>
		current = (seeds ?? []).ToDictionary(s => s.Id, StringComparer.OrdinalIgnoreCase);

	public static string Source(InstalledPlugin plugin) =>
		plugin.Seeded ? $"bundled, v{plugin.Manifest.Version}, updatable"
		: Bundled(plugin.Manifest.Id) is { } seed ? $"bundled v{seed.Version}, updated to v{plugin.Manifest.Version}"
		: PluginRow.SourceInstalled;

	public static bool Matches(string id, string version, string manifestSha256) =>
		Bundled(id) is { } seed && string.Equals(seed.Version, version, StringComparison.Ordinal) && string.Equals(seed.ManifestSha256, manifestSha256, StringComparison.Ordinal);

	public static bool ConsentGranted(PluginManifest m) =>
		PluginHost2.ProofPlant != "seed-consent-asked"
		&& Bundled(m.Id) is { } seed && string.Equals(seed.Version, m.Version, StringComparison.Ordinal)
		&& (string.Equals(seed.ManifestSha256, m.TextSha256, StringComparison.Ordinal) || PluginHost2.ProofPlant == "seed-consent-any-bytes")
		&& seed.Permissions.ToHashSet(StringComparer.Ordinal).SetEquals(m.Permissions);

	public static bool Reserved(string id) => id.StartsWith(ReservedPrefix, StringComparison.OrdinalIgnoreCase);

	public static bool ReleaseSigned(SignatureCheck signature) =>
		signature.Trusted && signature.KeyId is { } key
		&& (PluginSignature.BuiltIn.Any(k => k.Id == key) || (ProofReleaseKey is { } proof && proof == key));

	private static IReadOnlyList<string> messages = [];

	public static IReadOnlyList<string> Messages => messages;

	public static string DesktopFolder => Path.Combine(AppContext.BaseDirectory, FolderName);

	public static void SeedAtStart(IReadOnlyList<BundledAddon> bundled)
	{
		try
		{
			var registry = PluginRegistry.Shared;
			var lines = Seed(registry.Store, bundled);
			messages = lines.Where(l => !l.EndsWith(": in place", StringComparison.Ordinal)).ToList();
			if (bundled.Count > 0)
				registry.AfterSeeding();
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
		{
			messages = [$"the add-ons that come with the app were not checked ({PluginStore.Reason(ex.Message)})"];
		}
	}

	public static IReadOnlyList<BundledAddon> FromFolder(string? folder)
	{
		var list = new List<BundledAddon>();
		try
		{
			if (folder is null || !Directory.Exists(folder))
				return list;
			foreach (var file in Directory.EnumerateFiles(folder, "*" + PluginStore.Extension).Order(StringComparer.Ordinal))
				list.Add(new BundledAddon(Path.GetFileName(file), File.ReadAllBytes(file)));
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
		}
		return list;
	}

	public static IReadOnlyList<string> IndexNames(string text) =>
		text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#') && l.EndsWith(PluginStore.Extension, StringComparison.Ordinal) && !l.Contains('/') && !l.Contains('\\')).ToList();

	private static (BundledSeed? Seed, byte[]? ManifestBytes, string? Error) Read(BundledAddon addon)
	{
		try
		{
			using var zip = new ZipArchive(new MemoryStream(addon.Package), ZipArchiveMode.Read);
			var entry = zip.GetEntry(PluginManifest.FileName);
			if (entry is null)
				return (null, null, "it has no plugin.json");
			using var ms = new MemoryStream();
			using (var s = entry.Open())
				s.CopyTo(ms);
			var bytes = ms.ToArray();
			var (manifest, error) = PluginManifest.Parse(Encoding.UTF8.GetString(bytes));
			if (manifest is null)
				return (null, null, error);
			var files = manifest.Files.ToDictionary(f => f.Path, f => f.Sha256, StringComparer.Ordinal);
			return (new BundledSeed(manifest.Id, manifest.Name, manifest.Version, Sha(bytes), manifest.Permissions, files), bytes, null);
		}
		catch (Exception ex) when (ex is InvalidDataException or IOException or ArgumentException or NotSupportedException)
		{
			return (null, null, "it is not a plug-in package (zip): " + PluginStore.Reason(ex.Message));
		}
	}

	private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

	public static bool Intact(InstalledPlugin plugin, BundledSeed seed)
	{
		try
		{
			var manifestPath = Path.Combine(plugin.Folder, PluginManifest.FileName);
			if (!File.Exists(manifestPath) || Sha(File.ReadAllBytes(manifestPath)) != seed.ManifestSha256)
				return false;
			var onDisk = Directory.EnumerateFiles(plugin.Folder, "*", SearchOption.AllDirectories)
				.Select(f => Path.GetRelativePath(plugin.Folder, f).Replace(Path.DirectorySeparatorChar, '/'))
				.Where(f => f is not PluginManifest.FileName and not PluginSignature.FileName)
				.ToHashSet(StringComparer.Ordinal);
			if (!onDisk.SetEquals(seed.Files.Keys))
				return false;
			foreach (var (path, sha) in seed.Files)
			{
				using var s = File.OpenRead(plugin.FilePath(path));
				if (PluginStore.Sha256(s) != sha)
					return false;
			}
			return true;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return false;
		}
	}

	public static IReadOnlyList<string> Seed(PluginStore store, IReadOnlyList<BundledAddon> bundled)
	{
		var lines = new List<string>();
		var read = new List<(BundledAddon Addon, BundledSeed Seed)>();
		foreach (var addon in bundled)
		{
			var (seed, _, error) = Read(addon);
			if (seed is null)
				lines.Add($"bundled {addon.Name} was not used: {PluginStore.Reason(error)}");
			else if (read.Any(r => string.Equals(r.Seed.Id, seed.Id, StringComparison.OrdinalIgnoreCase)))
				lines.Add($"bundled {addon.Name} was not used: the app ships {seed.Id} twice");
			else
				read.Add((addon, seed));
		}
		current = read.ToDictionary(r => r.Seed.Id, r => r.Seed, StringComparer.OrdinalIgnoreCase);
		if (read.Count == 0 || PluginHost2.ProofPlant == "seed-skip")
			return lines;
		var record = ReadRecord(store);
		foreach (var (addon, seed) in read)
		{
			var versions = store.Installed().Where(p => string.Equals(p.Manifest.Id, seed.Id, StringComparison.OrdinalIgnoreCase)).ToList();
			var same = versions.FirstOrDefault(p => p.Manifest.Version == seed.Version);
			if (PluginHost2.ProofPlant == "seed-over-newer")
				foreach (var v in versions.Where(p => PluginVersion.Compare(p.Manifest.Version, seed.Version) > 0))
					TryDelete(v.Folder);
			if (PluginHost2.ProofPlant == "seed-over-newer")
				versions = store.Installed().Where(p => string.Equals(p.Manifest.Id, seed.Id, StringComparison.OrdinalIgnoreCase)).ToList();
			var untrusted = versions.Where(p => PluginVersion.Compare(p.Manifest.Version, seed.Version) > 0 && !UpdateTrusted(p)).ToList();
			if (untrusted.Count > 0 && PluginHost2.ProofPlant != "seed-untrusted-update-wins")
			{
				foreach (var u in untrusted)
				{
					var (put, putMessage, _) = PluginSetAside.Put(store, u, PluginSetAside.KindUntrustedUpdate, UntrustedReason(u));
					lines.Add(put
						? $"bundled {seed.Name} {seed.Version}: the installed {u.Manifest.Version} is an update this build does not trust ({u.Signature.Text.TrimEnd('.')}), so it was set aside, not deleted (Plug-ins, {PluginSetAside.Group}), and the bundled {seed.Version} is used"
						: $"bundled {seed.Name} {seed.Version}: the installed {u.Manifest.Version} is an update this build does not trust, and it could not be set aside ({putMessage})");
				}
				versions = store.Installed().Where(p => string.Equals(p.Manifest.Id, seed.Id, StringComparison.OrdinalIgnoreCase)).ToList();
				same = versions.FirstOrDefault(p => p.Manifest.Version == seed.Version);
			}
			var newer = versions.Where(p => PluginVersion.Compare(p.Manifest.Version, seed.Version) > 0).OrderByDescending(p => PluginVersion.Parse(p.Manifest.Version)).FirstOrDefault();
			if (same is not null && (Intact(same, seed) || PluginHost2.ProofPlant == "seed-trust-folder"))
			{
				lines.Add($"bundled {seed.Name} {seed.Version}: in place");
			}
			else if (same is not null && record.TryGetValue(KeptKey(seed.Id), out var kept) && kept.Contains(ManifestSha(same)))
			{
				lines.Add($"bundled {seed.Name} {seed.Version}: your own copy of the same version was restored in its place and stays in use");
				continue;
			}
			else if (same is not null && !same.Seeded && same.Signature.Trusted)
			{
				lines.Add($"bundled {seed.Name} {seed.Version}: an update signed by {same.Signature.Owner} with the same version is installed; it stays");
			}
			else if (same is not null && !Ours(same, seed, record) && PluginHost2.ProofPlant != "seed-deletes-user-copy")
			{
				var (put, putMessage, entry) = PluginSetAside.Put(store, same, PluginSetAside.KindSameVersion, $"it has the id and version of the add-on bundled with the app but other files, so the bundled one was installed in its place");
				if (!put)
				{
					lines.Add($"bundled {seed.Name} {seed.Version}: a package you installed has the same id and version but other files, and it could not be set aside ({putMessage}); it stays and the bundled one is not used");
					continue;
				}
				var (ok, message, _) = store.InstallSeed(new MemoryStream(addon.Package));
				if (!ok)
				{
					PluginSetAside.Restore(store, entry!.Key);
					lines.Add($"bundled {seed.Name} {seed.Version} was not installed ({PluginStore.Reason(message)}); your package with the same version stays in use");
					continue;
				}
				lines.Add($"bundled {seed.Name} {seed.Version} is installed; a package you installed with the same id and version but other files was set aside, not deleted (Plug-ins, {PluginSetAside.Group})");
			}
			else if (same is not null)
			{
				var aside = Path.Combine(store.Root, ".seed-aside-" + Guid.NewGuid().ToString("N")[..8]);
				try
				{
					Directory.Move(same.Folder, aside);
				}
				catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
				{
					lines.Add($"bundled {seed.Name} {seed.Version}: its files differ from the copy inside the app and could not be put back ({PluginStore.Reason(ex.Message)}); it is not used until they are");
					continue;
				}
				var (ok, message, _) = store.InstallSeed(new MemoryStream(addon.Package));
				if (ok)
				{
					TryDelete(aside);
					lines.Add($"bundled {seed.Name} {seed.Version}: its files differed from the copy inside the app, so they were copied again");
				}
				else
				{
					TryMove(aside, same.Folder);
					lines.Add($"bundled {seed.Name} {seed.Version}: its files differ from the copy inside the app and copying it again failed ({PluginStore.Reason(message)})");
				}
			}
			else if (newer is not null && PluginHost2.ProofPlant != "seed-no-upgrade")
			{
				lines.Add($"bundled {seed.Name} {seed.Version}: {newer.Manifest.Version}, which is newer, is installed and stays in use");
				continue;
			}
			else if (versions.Count > 0 && PluginHost2.ProofPlant == "seed-no-upgrade")
			{
				lines.Add($"bundled {seed.Name} {seed.Version}: not installed over {string.Join(", ", versions.Select(v => v.Manifest.Version))}");
				continue;
			}
			else
			{
				if (PluginHost2.ProofPlant == "seed-remove-first")
					foreach (var v in versions)
						TryDelete(v.Folder);
				var (ok, message, _) = store.InstallSeed(new MemoryStream(addon.Package));
				if (!ok)
				{
					lines.Add($"bundled {seed.Name} {seed.Version} was not installed ({PluginStore.Reason(message)}); {(versions.Count == 0 ? "it is not in use" : "the installed version stays in use")}");
					continue;
				}
				var older = versions.Where(p => PluginVersion.Compare(p.Manifest.Version, seed.Version) < 0
					&& record.TryGetValue(seed.Id, out var seeded) && seeded.Contains(ManifestSha(p))).ToList();
				foreach (var p in older)
					TryDelete(p.Folder);
				lines.Add(versions.Count == 0 ? $"bundled {seed.Name} {seed.Version} is installed"
					: $"bundled {seed.Name} {seed.Version} is installed over {string.Join(", ", versions.Select(v => v.Manifest.Version))}{(older.Count > 0 ? $" (the earlier bundled {string.Join(", ", older.Select(o => o.Manifest.Version))} removed)" : "")}");
			}
			if (!record.TryGetValue(seed.Id, out var list))
				record[seed.Id] = list = [];
			if (!list.Contains(seed.ManifestSha256))
				list.Add(seed.ManifestSha256);
		}
		WriteRecord(store, record, lines);
		return lines;
	}

	private static string KeptKey(string id) => "kept/" + id;

	public static bool UpdateTrusted(InstalledPlugin update) => !Reserved(update.Manifest.Id) || ReleaseSigned(update.Signature);

	public static string UntrustedReason(InstalledPlugin update) =>
		$"an update of an add-on that comes with the app holds only when it is signed with the release key, and this build does not trust its signature ({update.Signature.Text.TrimEnd('.')}); a test build or a copy put in by hand installs such updates, so the bundled copy is used";

	private static bool Ours(InstalledPlugin same, BundledSeed seed, Dictionary<string, List<string>> record)
	{
		var sha = ManifestSha(same);
		return sha == seed.ManifestSha256 || (record.TryGetValue(seed.Id, out var seeded) && seeded.Contains(sha));
	}

	public static void Keep(PluginStore store, string id, string manifestSha)
	{
		var record = ReadRecord(store);
		if (!record.TryGetValue(KeptKey(id), out var list))
			record[KeptKey(id)] = list = [];
		if (!list.Contains(manifestSha))
			list.Add(manifestSha);
		WriteRecord(store, record, []);
	}

	private static string ManifestSha(InstalledPlugin p)
	{
		try
		{
			return Sha(File.ReadAllBytes(Path.Combine(p.Folder, PluginManifest.FileName)));
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return "";
		}
	}

	private static Dictionary<string, List<string>> ReadRecord(PluginStore store)
	{
		try
		{
			var path = Path.Combine(store.Root, RecordFile);
			if (File.Exists(path) && JsonSerializer.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(path)) is { } saved)
				return new Dictionary<string, List<string>>(saved, StringComparer.OrdinalIgnoreCase);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
		{
		}
		return new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
	}

	private static void WriteRecord(PluginStore store, Dictionary<string, List<string>> record, List<string> lines)
	{
		try
		{
			var path = Path.Combine(store.Root, RecordFile);
			var tmp = path + ".tmp";
			File.WriteAllText(tmp, JsonSerializer.Serialize(record.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(kv => kv.Key, kv => kv.Value)), new UTF8Encoding(false));
			File.Move(tmp, path, true);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			lines.Add($"{RecordFile} could not be written ({PluginStore.Reason(ex.Message)})");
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

	private static void TryMove(string from, string to)
	{
		try
		{
			Directory.Move(from, to);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
		}
	}
}
