using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace Isleep2late.Files.Services.Documents.DevKit;

public enum DevViewKind
{
	Text,
	Json,
	Xml,
	Plist,
	AndroidManifest,
	ArscStrings,
	DebControl,
	BinaryLayout,
}

public sealed record DevView(DevViewKind Kind, string Title, string Body, bool Editable, string? Member = null);

public static class DevKitTools
{
	public const string Title = "Dev tools";

	public const string Lead = "Read and edit app manifests, Info.plist, deb control files, PE/ELF sections and resources, text, JSON and XML. Compare two files into an IPS, UPS or BPS patch, or apply one to any file. Writes go to a new file next to the work copy.";

	public static IReadOnlyList<DevView> Inspect(string path)
	{
		var bytes = File.ReadAllBytes(path);
		var ext = Path.GetExtension(path).ToLowerInvariant();
		var views = new List<DevView>();
		if (ext is ".apk" or ".xapk" or ".jar" or ".aab" || (ext == ".zip" && HasEntry(bytes, "AndroidManifest.xml")))
		{
			if (Entry(bytes, e => e == "AndroidManifest.xml" || e == "base/manifest/AndroidManifest.xml") is { } m && AndroidBinaryXml.IsBinaryXml(m.Data))
				views.Add(new DevView(DevViewKind.AndroidManifest, "AndroidManifest.xml", AndroidBinaryXml.Decode(m.Data), true, m.Name));
			if (Entry(bytes, e => e == "resources.arsc") is { } r)
				views.Add(new DevView(DevViewKind.ArscStrings, "resources.arsc strings", Safe(() => ResourcesArsc.Describe(r.Data)), false, r.Name));
			views.Add(new DevView(DevViewKind.Text, "Signing", ZipAlign.SignHint, false));
		}
		else if (ext == ".ipa")
		{
			if (Entry(bytes, e => e.StartsWith("Payload/", StringComparison.Ordinal) && e.EndsWith(".app/Info.plist", StringComparison.Ordinal) && e.Count(c => c == '/') == 2) is { } p)
				views.Add(new DevView(DevViewKind.Plist, p.Name, BinaryPlist.ToXml(BinaryPlist.Read(p.Data)), true, p.Name));
			views.Add(new DevView(DevViewKind.Text, "Signing", ZipAlign.SignHint, false));
		}
		else if (ext == ".deb")
		{
			var deb = DebPackage.Open(bytes);
			views.Add(new DevView(DevViewKind.DebControl, "control", deb.Control, true));
			views.Add(new DevView(DevViewKind.Text, "data files", string.Join("\n", deb.DataListing()), false));
		}
		else if (BinaryLayout.Read(bytes) is { } layout)
			views.Add(new DevView(DevViewKind.BinaryLayout, "Sections and resources", layout.Text(), false));
		else if (BinaryPlist.IsBinary(bytes) || ext == ".plist")
			views.Add(new DevView(DevViewKind.Plist, "plist", BinaryPlist.ToXml(BinaryPlist.Read(bytes)), true));
		else if (AndroidBinaryXml.IsBinaryXml(bytes))
			views.Add(new DevView(DevViewKind.AndroidManifest, "Android binary XML", AndroidBinaryXml.Decode(bytes), true));
		else if (ResourcesArscHead(bytes))
			views.Add(new DevView(DevViewKind.ArscStrings, "resources.arsc strings", ResourcesArsc.Describe(bytes), false));
		else if (LooksText(bytes))
		{
			var text = Decode(bytes);
			var trimmed = text.TrimStart();
			if (ext == ".json" || trimmed.StartsWith('{') || trimmed.StartsWith('['))
				views.Add(new DevView(DevViewKind.Json, "JSON", Safe(() => JsonSerializer.Serialize(JsonDocument.Parse(text).RootElement, new JsonSerializerOptions { WriteIndented = true }), text), true));
			else if (ext is ".xml" or ".svg" or ".xaml" or ".axaml" || trimmed.StartsWith('<'))
				views.Add(new DevView(DevViewKind.Xml, "XML", Safe(() => XDocument.Parse(text).ToString(), text), true));
			else
				views.Add(new DevView(DevViewKind.Text, "Text", text, true));
		}
		return views;
	}

	public static string SaveEdited(string path, DevView view, string edited, string? manifestOld = null, string? manifestNew = null)
	{
		var bytes = File.ReadAllBytes(path);
		var ext = Path.GetExtension(path);
		byte[] result;
		string said;
		switch (view.Kind)
		{
			case DevViewKind.Json:
				JsonDocument.Parse(edited).Dispose();
				result = Encoding.UTF8.GetBytes(edited);
				said = "JSON checked and written.";
				break;
			case DevViewKind.Xml:
				XDocument.Parse(edited);
				result = Encoding.UTF8.GetBytes(edited);
				said = "XML checked and written.";
				break;
			case DevViewKind.Text:
				result = Encoding.UTF8.GetBytes(edited);
				said = "Text written.";
				break;
			case DevViewKind.Plist:
				{
					var tree = BinaryPlist.FromXml(edited);
					if (view.Member is null)
					{
						result = BinaryPlist.IsBinary(bytes) ? BinaryPlist.WriteBinary(tree) : Encoding.UTF8.GetBytes(BinaryPlist.ToXml(tree));
						said = "plist written.";
					}
					else
					{
						var old = Entry(bytes, e => e == view.Member)!.Data;
						result = ReplaceEntry(bytes, view.Member, BinaryPlist.IsBinary(old) ? BinaryPlist.WriteBinary(tree) : Encoding.UTF8.GetBytes(BinaryPlist.ToXml(tree)));
						said = $"Info.plist replaced in the IPA. {ZipAlign.SignHint}";
					}
					break;
				}
			case DevViewKind.AndroidManifest:
				{
					if (string.IsNullOrEmpty(manifestOld))
						return "Give the string to find and its replacement (binary XML is edited string by string).";
					var axml = view.Member is null ? bytes : Entry(bytes, e => e == view.Member)!.Data;
					var changed = AndroidBinaryXml.ReplaceString(axml, manifestOld, manifestNew ?? "", out var n);
					if (n == 0 && int.TryParse(manifestNew, out var iv))
						changed = AndroidBinaryXml.SetIntAttribute(axml, manifestOld, iv, out n);
					if (n == 0)
						return $"\"{manifestOld}\" is not a string or integer attribute in this manifest.";
					result = view.Member is null ? changed : ZipAlign.Align(ReplaceEntry(bytes, view.Member, changed));
					said = view.Member is null ? $"{n} replaced." : $"{n} replaced; APK repacked and zipaligned. {ZipAlign.SignHint}";
					break;
				}
			case DevViewKind.DebControl:
				{
					var problem = DebPackage.Validate(edited);
					if (problem.Length > 0)
						return problem;
					var deb = DebPackage.Open(bytes);
					deb.Control = edited;
					result = deb.Repack();
					said = "deb repacked (control.tar.gz; data member kept as it was).";
					break;
				}
			default:
				return "This view is read-only.";
		}
		var outPath = NextFree(path, "edited", ext);
		File.WriteAllBytes(outPath, result);
		return $"{said} Saved as {outPath}.";
	}

	public static string Compare(string a, string b, MadePatchFormat? format)
	{
		var x = File.ReadAllBytes(a);
		var y = File.ReadAllBytes(b);
		var diff = PatchMaker.Compare(x, y);
		if (format is not { } f)
			return diff.Sentence();
		var patch = PatchMaker.Make(f, x, y);
		var outPath = NextFree(b, "patch", PatchMaker.Extension(f));
		File.WriteAllBytes(outPath, patch);
		return $"{diff.Sentence()} Patch ({patch.Length:N0} bytes) saved as {outPath}.";
	}

	public static string Apply(string patchPath, string target)
	{
		var outPath = NextFree(target, "patched", Path.GetExtension(target));
		var r = PatchMaker.ApplyToFile(patchPath, target, outPath);
		return $"Patched file saved as {outPath}. {r}";
	}

	public static string ZipAlignFile(string path)
	{
		var outPath = NextFree(path, "aligned", Path.GetExtension(path));
		var bytes = File.ReadAllBytes(path);
		var removed = 0;
		if (Path.GetExtension(path).Equals(".apk", StringComparison.OrdinalIgnoreCase))
			bytes = ApkV1Signature.Strip(bytes, out removed);
		File.WriteAllBytes(outPath, ZipAlign.Align(bytes));
		return $"Aligned copy saved as {outPath}. {(removed > 0 ? ApkV1Signature.Sentence(removed) : ZipAlign.SignHint)}";
	}

	public static string NextFree(string path, string tag, string ext)
	{
		var dir = Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".";
		var stem = Path.GetFileNameWithoutExtension(path);
		for (var i = 1; ; i++)
		{
			var p = Path.Combine(dir, i == 1 ? $"{stem}-{tag}{ext}" : $"{stem}-{tag}-{i}{ext}");
			if (!File.Exists(p))
				return p;
		}
	}

	static bool ResourcesArscHead(byte[] b) => b.Length > 12 && b[0] == 2 && b[1] == 0 && b[2] == 12 && b[3] == 0;

	static bool LooksText(byte[] b)
	{
		var n = Math.Min(b.Length, 8192);
		for (var i = 0; i < n; i++)
			if (b[i] == 0 && !(b.Length > 1 && (b[0] == 0xFF || b[0] == 0xFE)))
				return false;
		return true;
	}

	static string Decode(byte[] b)
	{
		using var r = new StreamReader(new MemoryStream(b), Encoding.UTF8, true);
		return r.ReadToEnd();
	}

	static string Safe(Func<string> f, string fallback = "")
	{
		try
		{
			return f();
		}
		catch (Exception ex) when (ex is InvalidDataException or JsonException or System.Xml.XmlException or ArgumentException or IndexOutOfRangeException or FormatException)
		{
			return fallback.Length > 0 ? fallback : $"Could not read: {ex.Message}";
		}
	}

	static bool HasEntry(byte[] zip, string name) => Entry(zip, e => e == name) is not null;

	static ArMember? Entry(byte[] zip, Func<string, bool> match)
	{
		try
		{
			using var z = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
			var e = z.Entries.FirstOrDefault(x => match(x.FullName));
			if (e is null)
				return null;
			using var s = e.Open();
			using var m = new MemoryStream();
			s.CopyTo(m);
			return new ArMember(e.FullName, m.ToArray());
		}
		catch (InvalidDataException)
		{
			return null;
		}
	}

	static byte[] ReplaceEntry(byte[] zip, string name, byte[] data)
	{
		var m = new MemoryStream();
		m.Write(zip);
		using (var z = new ZipArchive(m, ZipArchiveMode.Update, true))
		{
			var old = z.GetEntry(name);
			old?.Delete();
			var e = z.CreateEntry(name, CompressionLevel.Optimal);
			using var s = e.Open();
			s.Write(data);
		}
		return m.ToArray();
	}
}
