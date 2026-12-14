using Isleep2late.Plugins;

namespace Isleep2late.Files.Services.Documents;

public static class BuiltInFormats
{
	public const string Raw = "raw";

	public static readonly IReadOnlyList<FormatSpec> All =
	[
		new("zip", "ZIP archive", [".zip"], ["application/zip"], [new(0, "504B0304"), new(0, "504B0506")], true, 10),
		new("apk", "Android app (APK)", [".apk", ".aab"], ["application/vnd.android.package-archive"], [], true, 20),
		new("ipa", "iOS app (IPA)", [".ipa"], ["application/octet-stream"], [], true, 20),
		new("gzip", "gzip stream", [".gz", ".tgz"], ["application/gzip"], [new(0, "1F8B")], true, 10),
		new("tar", "tar archive", [".tar"], ["application/x-tar"], [new(257, "7573746172")], true, 10),
		new("ar", "ar archive", [".a", ".ar"], ["application/x-archive"], [new(0, "213C617263683E0A")], true, 10),
		new("deb", "Debian package", [".deb"], ["application/vnd.debian.binary-package"], [], true, 20),
		new("pe", "Windows program (PE)", [".exe", ".dll", ".sys"], ["application/vnd.microsoft.portable-executable"], [new(0, "4D5A")], false, 10),
		new("elf", "ELF program", [".elf", ".so", ".axf"], ["application/x-elf"], [new(0, "7F454C46")], false, 10),
		new("macho", "Mach-O program", [".dylib"], ["application/x-mach-binary"], [new(0, "CFFAEDFE"), new(0, "CEFAEDFE"), new(0, "CAFEBABE")], false, 5),
		new("png", "PNG image", [".png"], ["image/png"], [new(0, "89504E470D0A1A0A")], false, 10),
		new("text", "Text", [".txt", ".md", ".json", ".xml", ".ini", ".cfg"], ["text/plain"], [], false, 1),
		new(Raw, "Raw bytes", [], ["application/octet-stream"], [], false, 0),
	];
}

public sealed class FileTypeRegistry : IFileTypeRegistry
{
	public static bool ProofSkipMagic;

	private readonly List<FormatSpec> formats = [.. BuiltInFormats.All];
	private readonly List<OpenerSpec> openers = [];
	private readonly Dictionary<string, string> alwaysUse = new(StringComparer.Ordinal);

	public IReadOnlyList<FormatSpec> Formats => formats;

	public IReadOnlyList<OpenerSpec> Openers => openers;

	public FormatSpec Get(string id) => formats.FirstOrDefault(f => f.Id == id) ?? formats.First(f => f.Id == BuiltInFormats.Raw);

	public bool AddFormat(FormatSpec spec)
	{
		if (formats.Any(f => f.Id == spec.Id))
			return false;
		formats.Add(spec);
		return true;
	}

	public void AddOpener(OpenerSpec opener) => openers.Add(opener);

	public void SetAlwaysUse(string formatId, string entry) => alwaysUse[formatId] = entry;

	public OpenerSpec? Preferred(string formatId)
	{
		var list = openers.Where(o => o.Format == formatId).ToList();
		if (alwaysUse.TryGetValue(formatId, out var e) && list.FirstOrDefault(o => o.Entry == e) is { } chosen)
			return chosen;
		return list.Count == 1 ? list[0] : null;
	}

	public Task<FormatMatch?> ResolveAsync(IByteSource source, CancellationToken cancellationToken) => ResolveAsync(source, null, cancellationToken);

	public async Task<FormatMatch?> ResolveAsync(IByteSource source, string? mime, CancellationToken cancellationToken)
	{
		var head = await source.HeadAsync(1024, cancellationToken);
		FormatSpec? found = null;
		var reason = "";
		if (!ProofSkipMagic)
		{
			var best = formats
				.SelectMany(f => f.Magic.Where(m => Matches(head, m)).Select(m => (f, len: m.Hex.Length)))
				.OrderByDescending(x => x.len).ThenByDescending(x => x.f.Priority).FirstOrDefault();
			if (best.f is not null)
			{
				found = best.f;
				reason = "magic";
			}
		}
		if (found is { Container: true })
		{
			var refined = await RefineAsync(found.Id, source, cancellationToken);
			if (refined is not null)
			{
				found = Get(refined);
				reason = "container";
			}
		}
		if (found is null && mime is not null && formats.FirstOrDefault(f => f.Id != BuiltInFormats.Raw && f.Mime.Contains(mime, StringComparer.OrdinalIgnoreCase)) is { } byMime)
		{
			found = byMime;
			reason = "mime";
		}
		if (found is null)
		{
			var name = source.Name.ToLowerInvariant();
			var byExt = formats.Where(f => f.Extensions.Any(e => name.EndsWith(e, StringComparison.Ordinal))).OrderByDescending(f => f.Priority).FirstOrDefault();
			if (byExt is not null)
			{
				found = byExt;
				reason = "extension";
			}
		}
		if (found is null)
		{
			found = Get(BuiltInFormats.Raw);
			reason = "raw";
		}
		return new FormatMatch(found, reason, openers.Where(o => o.Format == found.Id).ToList());
	}

	private static async Task<string?> RefineAsync(string id, IByteSource source, CancellationToken ct)
	{
		try
		{
			if (id == "zip")
			{
				var names = (await new ZipContainer().ListAsync(source, ct)).Select(e => e.Path).ToList();
				if (names.Contains("AndroidManifest.xml") && names.Any(n => n.EndsWith(".dex", StringComparison.Ordinal)))
					return "apk";
				if (names.Any(n => n.StartsWith("Payload/", StringComparison.Ordinal) && n.Contains(".app/", StringComparison.Ordinal)))
					return "ipa";
			}
			if (id == "ar")
			{
				var names = (await new ArContainer().ListAsync(source, ct)).Select(e => e.Path).ToList();
				if (names.FirstOrDefault() == "debian-binary")
					return "deb";
			}
		}
		catch (Exception ex) when (ex is InvalidDataException or IOException or DocumentRefusedException)
		{
		}
		return null;
	}

	public static bool Matches(byte[] head, MagicRule rule)
	{
		var bytes = Convert.FromHexString(rule.Hex);
		if (rule.Offset + bytes.Length > head.Length)
			return false;
		return head.AsSpan((int)rule.Offset, bytes.Length).SequenceEqual(bytes);
	}
}
