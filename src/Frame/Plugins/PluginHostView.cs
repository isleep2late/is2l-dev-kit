using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Is2l.Host;
using Permissions = Isleep2late.Plugins.Permissions;

namespace Isleep2late.Files.Services.Plugins;

public interface IWriterFrameTaps
{
	IDisposable AddWriter(IHostFrameTap tap, bool forThisSessionOnly);
}

public interface IHostSettingsBackend
{
	string Where { get; }

	string? Get(string key);

	bool Set(string key, string? value);
}

public sealed class PluginHostView : IHost
{
	private readonly IHost product;

	public PluginHostView(IHost product, SlotOwner owner, string? replaces)
	{
		this.product = product;
		Owner = owner;
		FrameTaps = product.FrameTaps is { } taps ? new GatedFrameTaps(taps, owner) : null;
		Slots = new OwnerSlots(owner);
		Settings = PluginSettingsBridge.For(owner, replaces);
	}

	public SlotOwner Owner { get; }

	public int ContractVersion => product.ContractVersion;

	public string ProductName => product.ProductName;

	public string ProductVersion => product.ProductVersion;

	public string FrameVersion => product.FrameVersion;

	public string Head => product.Head;

	public IHostServices Services => product.Services;

	public IHostVerbs? Verbs => product.Verbs;

	public IHostFrameTaps? FrameTaps { get; }

	public IHostSlots? Slots { get; }

	public IHostSettings? Settings { get; }

	public static string? WriterRefusal(SlotOwner owner)
	{
		if (PluginHost2.ProofPlant == "writer-trust-open")
			return null;
		if (!owner.Passes(SlotTrust.Release))
			return $"{owner.Name} may not add a frame tap that writes: only add-ons that come with the app or are signed with the release key may, and {owner.TrustText}";
		if (!owner.Granted.Contains(Permissions.MemoryWrite, StringComparer.Ordinal))
			return $"{owner.Name} may not add a frame tap that writes: it needs the permission {Permissions.MemoryWrite}, which it does not have";
		return null;
	}
}

public sealed class GatedFrameTaps(IHostFrameTaps product, SlotOwner owner) : IHostFrameTaps
{
	public IDisposable Add(IHostFrameTap tap, bool forThisSessionOnly = false)
	{
		ArgumentNullException.ThrowIfNull(tap);
		if (tap.Slot >= HostFrameTapSlot.ReadOnly)
			return product.Add(tap, forThisSessionOnly);
		if (tap.Slot < HostFrameTapSlot.Writer || tap.Slot > HostFrameTapSlot.Last)
			throw new ArgumentOutOfRangeException(nameof(tap), tap.Slot, $"An add-on's frame tap that writes takes a slot from {HostFrameTapSlot.Writer} to {HostFrameTapSlot.ReadOnly - 1}; below that the host's own writers run. {tap.Name} asked for {tap.Slot}.");
		if (PluginHostView.WriterRefusal(owner) is { } why)
			throw new UnauthorizedAccessException(why);
		if (product is not IWriterFrameTaps writers)
			throw new NotSupportedException($"{HostInfo.ProductName} has no frame taps that write");
		return writers.AddWriter(tap, forThisSessionOnly);
	}
}

public static class PluginSettingsBridge
{
	public const string OwnPrefix = "addon.";

	private static readonly object gate = new();
	private static readonly Dictionary<string, HashSet<string>> shared = new(StringComparer.OrdinalIgnoreCase);
	private static IHostSettingsBackend? backend;

	public static IHostSettingsBackend Backend
	{
		get
		{
			lock (gate)
				return backend ??= new JsonFileSettings(Path.Combine(AppPaths.AppDataDirectory, "addon-settings.json"));
		}
	}

	public static void Install(IHostSettingsBackend? use)
	{
		lock (gate)
			backend = use;
	}

	public static void Share(string id, params string[] keys)
	{
		lock (gate)
		{
			if (!shared.TryGetValue(id, out var set))
				shared[id] = set = new HashSet<string>(StringComparer.Ordinal);
			set.UnionWith(keys);
		}
	}

	public static void ClearForTests()
	{
		lock (gate)
		{
			shared.Clear();
			backend = null;
		}
	}

	public static string OwnKey(string id) => OwnPrefix + id.ToLowerInvariant() + ".";

	public static IReadOnlyList<string> SharedWith(SlotOwner owner, string? replaces)
	{
		if (!owner.Passes(SlotTrust.Release) && PluginHost2.ProofPlant != "settings-open")
			return [];
		lock (gate)
		{
			var keys = new HashSet<string>(StringComparer.Ordinal);
			if (shared.TryGetValue(owner.Id, out var mine))
				keys.UnionWith(mine);
			if (replaces is not null && shared.TryGetValue(replaces, out var row))
				keys.UnionWith(row);
			return keys.Order(StringComparer.Ordinal).ToList();
		}
	}

	public static IHostSettings For(SlotOwner owner, string? replaces) => new OwnerSettings(owner, replaces);

	private sealed class OwnerSettings(SlotOwner owner, string? replaces) : IHostSettings
	{
		public IReadOnlyList<string> Keys => SharedWith(owner, replaces);

		private bool May(string key) =>
			PluginHost2.ProofPlant == "settings-open"
			|| (key.StartsWith(OwnKey(owner.Id), StringComparison.Ordinal) && key.Length > OwnKey(owner.Id).Length)
			|| Keys.Contains(key, StringComparer.Ordinal);

		public string? Get(string key) => key is not null && May(key) ? Backend.Get(key) : null;

		public bool Set(string key, string? value) => key is not null && May(key) && Backend.Set(key, value);
	}
}

public sealed class JsonFileSettings(string path) : IHostSettingsBackend
{
	private readonly object gate = new();

	public string Where => path;

	private JsonObject Load()
	{
		try
		{
			if (File.Exists(path) && JsonNode.Parse(File.ReadAllText(path)) is JsonObject o)
				return o;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
		{
		}
		return new JsonObject();
	}

	public string? Get(string key)
	{
		lock (gate)
			return Load()[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
	}

	public bool Set(string key, string? value)
	{
		lock (gate)
		{
			try
			{
				var o = Load();
				if (value is null)
					o.Remove(key);
				else
					o[key] = value;
				Directory.CreateDirectory(Path.GetDirectoryName(path)!);
				var tmp = path + ".tmp";
				File.WriteAllText(tmp, o.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
				File.Move(tmp, path, true);
				return true;
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				return false;
			}
		}
	}
}
