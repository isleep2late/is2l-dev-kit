using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Isleep2late.Files.Services.Plugins;

public sealed record PluginIndexEntry(string Id, string Name, string Version, string Url, string Sha256, long Size, string Summary);

public sealed record PluginOffer(PluginIndexEntry Entry, string? InstalledVersion);

public sealed class PluginUpdates
{
	public const string Schema = "is2l-plugin-index/1";
	public const string AddressFile = "index.url";
	public const string CheckButton = "Check plug-in updates";
	public const string NoAddress = "No plug-in index is set. Put its HTTPS address on the first line of plugins/index.url, or type it in the box and press Use.";
	public const string NothingNew = "Every installed plug-in is the newest the index lists.";
	public const long MaxIndexBytes = 4L * 1024 * 1024;

	private readonly PluginRegistry registry;
	private readonly Func<Uri, long, CancellationToken, Task<byte[]?>> fetch;

	public PluginUpdates(PluginRegistry registry, Func<Uri, long, CancellationToken, Task<byte[]?>>? fetch = null)
	{
		this.registry = registry;
		this.fetch = fetch ?? HttpFetch;
	}

	public static bool AddressOk(string? url) =>
		Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

	public string Address
	{
		get
		{
			try
			{
				var path = Path.Combine(registry.Store.Root, AddressFile);
				var line = File.Exists(path) ? File.ReadLines(path).FirstOrDefault()?.Trim() : null;
				return AddressOk(line) ? line! : "";
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				return "";
			}
		}
	}

	public string SetAddress(string? text)
	{
		var url = text?.Trim() ?? "";
		if (url.Length > 0 && !AddressOk(url))
			return "The plug-in index address was not changed: it must start with https://.";
		try
		{
			var path = Path.Combine(registry.Store.Root, AddressFile);
			if (url.Length == 0)
			{
				File.Delete(path);
				return "The plug-in index address was cleared.";
			}
			File.WriteAllText(path, url + Environment.NewLine);
			return $"Plug-in updates now come from {url}.";
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return $"The plug-in index address was not changed: {PluginStore.Reason(ex.Message)}.";
		}
	}

	public static (IReadOnlyList<PluginIndexEntry> Entries, IReadOnlyList<string> Refused) Parse(string json)
	{
		var entries = new List<PluginIndexEntry>();
		var refused = new List<string>();
		using var doc = JsonDocument.Parse(json);
		var root = doc.RootElement;
		if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schema", out var schema) || schema.GetString() != Schema)
			throw new FormatException($"the index is not {Schema}");
		if (!root.TryGetProperty("plugins", out var list) || list.ValueKind != JsonValueKind.Array)
			throw new FormatException("the index has no \"plugins\" list");
		foreach (var e in list.EnumerateArray())
		{
			var id = Str(e, "id");
			var version = Str(e, "version");
			var url = Str(e, "url");
			var sha = Str(e, "sha256")?.ToLowerInvariant();
			var size = e.TryGetProperty("size", out var sz) && sz.ValueKind == JsonValueKind.Number && sz.TryGetInt64(out var n) ? n : 0;
			var why = id is null || !PluginManifest.IdOk(id) ? "no valid id"
				: !PluginVersion.Exact(version) ? "no valid version"
				: !AddressOk(url) ? "its address is not https"
				: sha is null || sha.Length != 64 || !sha.All(Uri.IsHexDigit) ? "no SHA-256"
				: size <= 0 || size > PluginStore.MaxTotalBytes ? "no size, or a size over the cap"
				: null;
			if (why is not null)
			{
				refused.Add($"{id ?? "(no id)"} {version}: {why}");
				continue;
			}
			entries.Add(new PluginIndexEntry(id!, Str(e, "name") ?? id!, version!, url!, sha!, size, Str(e, "summary") ?? ""));
		}
		return (entries, refused);

		static string? Str(JsonElement e, string name) =>
			e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
	}

	public IReadOnlyList<PluginOffer> Offers(IEnumerable<PluginIndexEntry> entries)
	{
		var installed = registry.Store.Newest().ToDictionary(p => p.Manifest.Id, StringComparer.OrdinalIgnoreCase);
		return entries
			.GroupBy(e => e.Id, StringComparer.OrdinalIgnoreCase)
			.Select(g => g.OrderByDescending(e => PluginVersion.Parse(e.Version)).First())
			.Select(e => new PluginOffer(e, installed.TryGetValue(e.Id, out var have) ? have.Manifest.Version : null))
			.Where(o => o.InstalledVersion is null || PluginVersion.Compare(o.Entry.Version, o.InstalledVersion) > 0)
			.OrderBy(o => o.InstalledVersion is null)
			.ThenBy(o => o.Entry.Name, StringComparer.OrdinalIgnoreCase)
			.ToList();
	}

	public async Task<(IReadOnlyList<PluginOffer> Offers, string Message)> CheckAsync(CancellationToken ct = default)
	{
		var address = Address;
		if (address.Length == 0)
			return ([], NoAddress);
		byte[]? bytes;
		try
		{
			bytes = await fetch(new Uri(address), MaxIndexBytes, ct).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException or InvalidDataException)
		{
			return ([], $"The plug-in index could not be read: {PluginStore.Reason(ex.Message)}.");
		}
		if (bytes is null)
			return ([], "The plug-in index could not be read.");
		try
		{
			var (entries, refused) = Parse(System.Text.Encoding.UTF8.GetString(bytes));
			var offers = Offers(entries);
			var updates = offers.Count(o => o.InstalledVersion is not null);
			var text = offers.Count == 0 ? NothingNew : $"{updates} update(s) and {offers.Count - updates} new plug-in(s) in the index.";
			if (refused.Count > 0)
				text += $" Left out: {string.Join("; ", refused)}.";
			return (offers, text);
		}
		catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException)
		{
			return ([], $"The plug-in index could not be read: {PluginStore.Reason(ex.Message)}.");
		}
	}

	public async Task<(bool Ok, string Message)> InstallAsync(PluginIndexEntry entry, CancellationToken ct = default)
	{
		byte[]? bytes;
		try
		{
			bytes = await fetch(new Uri(entry.Url), entry.Size, ct).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException or InvalidDataException)
		{
			return (false, $"{entry.Name} {entry.Version} was not installed: the download failed ({PluginStore.Reason(ex.Message)}). Nothing was changed.");
		}
		if (bytes is null)
			return (false, $"{entry.Name} {entry.Version} was not installed: the download failed. Nothing was changed.");
		if (bytes.LongLength != entry.Size)
			return (false, $"{entry.Name} {entry.Version} was not installed: the download is {bytes.LongLength} bytes, the index says {entry.Size}. Nothing was changed.");
		var got = Convert.ToHexStringLower(SHA256.HashData(bytes));
		if (got != entry.Sha256)
			return (false, $"{entry.Name} {entry.Version} was not installed: the download does not match the index: its SHA-256 starts {got[..12]} where the index lists {entry.Sha256[..12]}. Nothing was changed.");
		using var stream = new MemoryStream(bytes, false);
		var (ok, message, _) = registry.Store.Install(stream, m =>
			!string.Equals(m.Id, entry.Id, StringComparison.OrdinalIgnoreCase) || PluginVersion.Compare(m.Version, entry.Version) != 0
				? $"the package is {m.Id} {m.Version}, the index offered {entry.Id} {entry.Version}"
				: null);
		if (ok)
			registry.Reload();
		return (ok, message);
	}

	private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };

	private static async Task<byte[]?> HttpFetch(Uri uri, long cap, CancellationToken ct)
	{
		using var response = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
		if (response.RequestMessage?.RequestUri is not { } answered || answered.Scheme != Uri.UriSchemeHttps || !response.IsSuccessStatusCode)
			return null;
		if (response.Content.Headers.ContentLength is { } length && length > cap)
			throw new InvalidDataException($"it is larger than {cap} bytes");
		await using var body = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
		using var buffer = new MemoryStream();
		var chunk = new byte[81920];
		int read;
		while ((read = await body.ReadAsync(chunk, ct).ConfigureAwait(false)) > 0)
		{
			if (buffer.Length + read > cap)
				throw new InvalidDataException($"it is larger than {cap} bytes");
			buffer.Write(chunk, 0, read);
		}
		return buffer.ToArray();
	}
}
