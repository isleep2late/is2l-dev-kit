using System.IO.Compression;

namespace Isleep2late.Files.Services.Documents.DevKit;

public static class ApkV1Signature
{
	public static bool IsV1File(string entry)
	{
		if (!entry.StartsWith("META-INF/", StringComparison.OrdinalIgnoreCase) || entry.IndexOf('/', 9) >= 0)
			return false;
		var leaf = entry[9..];
		if (leaf.Equals("MANIFEST.MF", StringComparison.OrdinalIgnoreCase))
			return true;
		var ext = Path.GetExtension(leaf).ToUpperInvariant();
		return ext is ".SF" or ".RSA" or ".DSA" or ".EC" || leaf.StartsWith("SIG-", StringComparison.OrdinalIgnoreCase);
	}

	public static byte[] Strip(byte[] zip, out int removed)
	{
		removed = 0;
		using (var probe = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read))
			if (!probe.Entries.Any(e => IsV1File(e.FullName)))
				return zip;
		var m = new MemoryStream();
		m.Write(zip);
		using (var z = new ZipArchive(m, ZipArchiveMode.Update, true))
		{
			foreach (var e in z.Entries.Where(e => IsV1File(e.FullName)).ToList())
			{
				e.Delete();
				removed++;
			}
		}
		return m.ToArray();
	}

	public static string Sentence(int removed) =>
		removed == 0 ? "" : $"{removed} stale v1 signature file(s) removed from META-INF. {ZipAlign.SignHint}";
}
