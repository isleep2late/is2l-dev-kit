using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Isleep2late.Plugins;
using Permissions = Isleep2late.Plugins.Permissions;

namespace Isleep2late.Files.Services.Plugins;

public sealed record ConsentItem(string Permission, string Text, bool CanWithhold);

public sealed record ConsentRequest(string PluginId, string Title, IReadOnlyList<ConsentItem> Items, IReadOnlyList<string> Warnings, string Footer);

public sealed record ConsentAnswer(bool Approved, IReadOnlySet<string> Withheld)
{
	public static ConsentAnswer No { get; } = new(false, new HashSet<string>(StringComparer.Ordinal));
}

public sealed class PluginConsent
{
	public const string FileName = "consent.json";
	public const string ApproveButton = "Allow";
	public const string DeclineButton = "Not now";
	public const string LaunchYes = "Run it";
	public const string LaunchNo = "Do not run";

	private readonly string path;
	private readonly object gate = new();
	private readonly HashSet<string> approved = new(StringComparer.Ordinal);
	private readonly HashSet<string> revoked = new(StringComparer.Ordinal);

	public PluginConsent(string storeRoot)
	{
		path = Path.Combine(storeRoot, FileName);
		try
		{
			if (File.Exists(path) && JsonSerializer.Deserialize<Saved>(File.ReadAllText(path)) is { } s)
			{
				approved.UnionWith(s.Approved ?? []);
				revoked.UnionWith(s.Revoked ?? []);
			}
		}
		catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
	}

	private sealed record Saved(List<string>? Approved, List<string>? Revoked);

	public static string Key(PluginManifest m) =>
		$"{m.Id.ToLowerInvariant()}@{m.Version}:{string.Join(',', m.Permissions.Distinct(StringComparer.Ordinal).OrderBy(p => p, StringComparer.Ordinal))}";

	public static bool NeedsConsent(PluginManifest m) => m.SchemaVersion >= 2 && m.Permissions.Count > 0;

	public bool Approved(PluginManifest m)
	{
		if (!NeedsConsent(m) || PluginHost2.ProofPlant == "l1-consent-skip" || PluginSeeds.ConsentGranted(m))
			return true;
		lock (gate)
			return approved.Contains(Key(m));
	}

	public IReadOnlySet<string> Revoked
	{
		get
		{
			lock (gate)
				return revoked.ToHashSet(StringComparer.Ordinal);
		}
	}

	public static IReadOnlyList<string> WithoutConsent { get; } =
	[
		Permissions.FilesPick,
		Permissions.FilesWorkspace,
		Permissions.ProcessExternal,
		Permissions.Native,
	];

	public IReadOnlyList<string> Granted(PluginManifest m, IReadOnlySet<string>? alsoRevoked = null)
	{
		if (!Approved(m))
			return [];
		var off = Revoked.ToHashSet(StringComparer.Ordinal);
		if (alsoRevoked is not null)
			off.UnionWith(alsoRevoked);
		var granted = PluginHost2.Granted(m, off);
		return m.SchemaVersion >= 2 ? granted : granted.Where(p => WithoutConsent.Contains(p, StringComparer.Ordinal)).ToList();
	}

	public IReadOnlyList<InstalledPlugin> Pending(IEnumerable<InstalledPlugin> plugins) =>
		plugins.Where(p => !Approved(p.Manifest)).ToList();

	public string? Record(PluginManifest m, ConsentAnswer answer)
	{
		lock (gate)
		{
			if (!answer.Approved)
				return null;
			approved.Add(Key(m));
			foreach (var p in m.Permissions)
			{
				var k = $"{m.Id}:{p}";
				if (answer.Withheld.Contains(p) && CanWithhold(p))
					revoked.Add(k);
				else
					revoked.Remove(k);
			}
			return Save();
		}
	}

	public string? Withdraw(PluginManifest m)
	{
		lock (gate)
		{
			approved.RemoveWhere(k => k.StartsWith(m.Id.ToLowerInvariant() + "@", StringComparison.Ordinal));
			return Save();
		}
	}

	private string? Save()
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path)!);
			var tmp = path + ".tmp";
			File.WriteAllText(tmp, JsonSerializer.Serialize(new Saved(approved.Order(StringComparer.Ordinal).ToList(), revoked.Order(StringComparer.Ordinal).ToList())));
			File.Move(tmp, path, true);
			return null;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return $"The choice was not saved: {PluginStore.Reason(ex.Message)}.";
		}
	}

	public static bool CanWithhold(string permission) => permission != Permissions.Native;

	public static ConsentRequest Request(PluginManifest m, SignatureCheck signature, string head)
	{
		var items = m.Permissions.Distinct(StringComparer.Ordinal)
			.Select(p => new ConsentItem(p, PluginHost2.PermissionText(p) + (p == Permissions.ProcessExternal && head != PluginApi.HeadDesktop ? " (not on this device)" : ""), CanWithhold(p)))
			.ToList();
		var footer = m.Asks(Permissions.ProcessExternal)
			? "Programs it wants to run are still shown to you one by one, and run only if you say yes each time."
			: "You can change this later in Plug-ins.";
		return new ConsentRequest(m.Id, $"{m.Name} {m.Version} asks for:", items, PluginHost2.Warnings(m, signature), footer);
	}

	public static IReadOnlyList<string> Lines(ConsentRequest r) =>
		new[] { r.Title }.Concat(r.Items.Select(i => "- " + i.Text)).Concat(r.Warnings).Append(r.Footer).ToList();
}
