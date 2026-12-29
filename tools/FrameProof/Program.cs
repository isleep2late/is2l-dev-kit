using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Isleep2late.Files.Services;
using Isleep2late.Files.Services.Documents;
using Isleep2late.Files.Services.HexTool;
using Isleep2late.Files.Services.Patch;
using Isleep2late.Files.Services.Plugins;
using Isleep2late.Files.Services.Re;
using Isleep2late.Plugins;

namespace Isleep2late.Files.FrameProof;

public static class Program
{
	private static int passed;
	private static int failed;

	private static void Check(bool ok, string text)
	{
		if (ok)
			passed++;
		else
			failed++;
		Console.WriteLine((ok ? "PASS " : "FAIL ") + text);
	}

	public static int Main(string[] args)
	{
		string? example = null;
		string? probe = null;
		for (var i = 0; i < args.Length; i++)
		{
			if (args[i] == "--example" && i + 1 < args.Length)
				example = Path.GetFullPath(args[++i]);
			else if (args[i] == "--probe" && i + 1 < args.Length)
				probe = Path.GetFullPath(args[++i]);
			else if (args[i] == "--crash-child" && i + 2 < args.Length)
				return CrashChild(args[i + 1], args[i + 2]);
			else
			{
				Console.WriteLine("usage: FrameProof [--example <hello-panel package>] [--probe <host-probe package>]");
				return 2;
			}
		}
		var root = Path.Combine(Path.GetTempPath(), "frameproof-" + Guid.NewGuid().ToString("N")[..8]);
		try
		{
			Frame(Path.Combine(root, "frame"));
			Packages(Path.Combine(root, "packages"));
			Schema2(Path.Combine(root, "schema2"));
			Signatures(Path.Combine(root, "signatures"));
			Index(Path.Combine(root, "index"));
			Favourites(Path.Combine(root, "favourites"));
			Order(Path.Combine(root, "order"));
			Replacements(Path.Combine(root, "replacements"));
			Placement(Path.Combine(root, "placement"));
			Loader(Path.Combine(root, "loader"), example);
			Hex(Path.Combine(root, "hex"));
			Documents(Path.Combine(root, "documents"));
			Gates(Path.Combine(root, "gates"));
			Versions(Path.Combine(root, "versions"));
			AutoPilotKind(Path.Combine(root, "autopilot"));
			Heads();
			SameKey(Path.Combine(root, "samekey"));
			HostPieces(Path.Combine(root, "host"));
			KitSeams(Path.Combine(root, "seams"));
			Seeds(Path.Combine(root, "seeds"));
			HostContractSection(Path.Combine(root, "hostcontract"), probe);
			CompiledIn(Path.Combine(root, "compiledin"));
			HostLimits(Path.Combine(root, "limits"), probe);
			PanelProof.Run(Check);
		}
		catch (Exception ex)
		{
			Check(false, $"X0 the proof ran to its end (it stopped: {ex.GetType().Name}: {ex.Message})");
			Console.WriteLine(ex);
		}
		finally
		{
			BuiltinPlugins.UseForTests(null);
			PluginSeeds.UseForTests(null);
			PluginSeeds.ProofReleaseKey = null;
			PluginHostHub.InstallHost(null);
			PluginHost2.ProofPlant = "";
			try
			{
				Directory.Delete(root, true);
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
			}
		}
		Console.WriteLine($"FrameProof: {passed + failed} checks, {passed} passed, {failed} failed");
		return failed == 0 ? 0 : 1;
	}

	private const string Desktop = PluginApi.HeadDesktop;

	private static string Manifest(string id, string version, string kind, IEnumerable<(string Path, byte[] Bytes)> files, string extra = "") =>
		"{\"schema\":\"is2l-plugin/1\",\"id\":\"" + id + "\",\"name\":\"Test " + id + "\",\"version\":\"" + version + "\",\"kind\":\"" + kind + "\"" + extra
		+ ",\"files\":[" + string.Join(",", files.Select(f => "{\"path\":\"" + f.Path + "\",\"sha256\":\"" + Convert.ToHexStringLower(SHA256.HashData(f.Bytes)) + "\"}")) + "]}";

	private static byte[] Package(string manifest, IEnumerable<(string Path, byte[] Bytes)> files)
	{
		using var ms = new MemoryStream();
		using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
		{
			using (var w = new StreamWriter(zip.CreateEntry(PluginManifest.FileName).Open(), new UTF8Encoding(false)))
				w.Write(manifest);
			foreach (var (path, bytes) in files)
			{
				using var s = zip.CreateEntry(path).Open();
				s.Write(bytes);
			}
		}
		return ms.ToArray();
	}

	private static readonly byte[] Note = Encoding.UTF8.GetBytes("{\"note\":\"sample\"}");
	private static readonly (string Path, byte[] Bytes)[] NoteFiles = [("notes/sample.json", Note)];

	private static byte[] Data(string id, string version, string extra = "") => Package(Manifest(id, version, "data", NoteFiles, extra), NoteFiles);

	private static (bool Ok, string Message, InstalledPlugin? Plugin) Add(PluginStore store, byte[] package) => store.Install(new MemoryStream(package));

	private static LoadedPanel Panel(string plugin, string id, string title) =>
		new(plugin, "Test " + plugin, new PanelSpec(id, title, () => new object()));

	private static void Schema2(string root)
	{
		string M2(string id, string extra) => Manifest(id, "1.0.0", "data", NoteFiles, extra).Replace("\"schema\":\"is2l-plugin/1\"", "\"schema\":\"is2l-plugin/2\",\"api\":2", StringComparison.Ordinal);
		var store = new PluginStore(root) { Head = PluginApi.HeadDesktop };
		var plain = Add(store, Package(M2("my.two-plain", ""), NoteFiles));
		Check(plain.Ok && plain.Plugin?.Manifest.SchemaVersion == 2, $"A1 a /2 data package installs and keeps schema 2 ({plain.Message})");
		var newer = Add(store, Package(M2("my.two-newer", ",\"requires\":{\"capabilities\":[\"sdk/99\"]}"), NoteFiles));
		Check(!newer.Ok && newer.Message.Contains(PluginApi.NeedsNewerHost, StringComparison.Ordinal) && !Directory.Exists(Path.Combine(store.InstalledRoot, "my.two-newer")),
			$"A2 a /2 package that requires a capability the frame does not offer is refused as needing a newer host ({newer.Message})");
		var native = Add(store, Package(M2("my.two-native", ",\"permissions\":[\"native\"]"), NoteFiles));
		Check(!native.Ok && native.Message.Contains("native code", StringComparison.Ordinal) && !Directory.Exists(Path.Combine(store.InstalledRoot, "my.two-native")),
			$"A3 an unsigned /2 package that asks for native code is refused ({native.Message})");
		var extDesk = Add(store, Package(M2("my.two-ext", ",\"permissions\":[\"process.external\"]"), NoteFiles));
		var phone = new PluginStore(Path.Combine(root, "phone")) { Head = PluginApi.HeadAndroid };
		var extPhone = Add(phone, Package(M2("my.two-ext", ",\"permissions\":[\"process.external\"]"), NoteFiles));
		Check(extDesk.Ok && !extPhone.Ok && extPhone.Message.Contains("process.external", StringComparison.Ordinal),
			$"A4 asking to launch other programs installs on the desktop and is refused on a phone ({extDesk.Message} | {extPhone.Message})");
	}

	private static void Frame(string root)
	{
		var all = BuiltinPlugins.All;
		var dupes = all.GroupBy(p => p.Id, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
		Check(dupes.Count == 0 && all.All(p => PluginManifest.IdOk(p.Id)) && all.Count == 6, $"F1 the frame has six built-in rows with unique, valid ids ({string.Join(", ", all.Select(p => p.Id))})");
		Check(all.Count(p => p.Core) == 1 && BuiltinPlugins.Find(FrameBuiltins.PluginsId) is { Core: true } && new[] { FrameBuiltins.HexId, FrameBuiltins.FilesId, FrameBuiltins.ReId, FrameBuiltins.MemoryId, FrameBuiltins.ScriptsId }.All(id => BuiltinPlugins.Find(id) is { Core: false, Kind: PluginKind.Panel }),
			"F2 the Plug-ins list is the frame itself; the five built-in tools are panels and not part of the frame core");
		Check(FrameVersion.Value == "1.0.6" && FrameVersion.Value == PluginApi.FrozenFrame && PluginApi.Version == 2 && PluginManifest.Schema == "is2l-plugin/1" && PluginManifest.Schema2 == "is2l-plugin/2" && PluginSignature.Schema == "is2l-plugin-sig/1"
			&& PluginUpdates.Schema == "is2l-plugin-index/1" && PluginStore.Extension == ".is2lplug" && PluginSignature.Algorithm == "ecdsa-p256-sha256",
			"F3 the frame version, API version, schema names, package extension and signature algorithm are the shared format's");
		var store = new PluginStore(root);
		var reg = new PluginRegistry(store, Desktop);
		Check(reg.Rows().Count == all.Count && reg.Rows().All(r => r.Shown && r.Source == PluginRow.SourceBuiltIn) && reg.Problems.Count == 0,
			"F4 a fresh frame lists every built-in, all shown, nothing installed, no problem");
		var msg = reg.SetShown(FrameBuiltins.HexId, false);
		var rows = FramePanelRows.Rows(reg, []);
		Check(!reg.IsShown(FrameBuiltins.HexId) && !reg.IsPanelShown(FrameBuiltins.HexPanel) && !reg.IsDesktopTabShown(FrameBuiltins.HexTitle) && rows.Single(r => r.Key == FrameBuiltins.HexPanel).Shown == false,
			$"F5 hiding the Hex Editor hides its panel and its tab ({msg})");
		Check(!new PluginRegistry(store, Desktop).IsShown(FrameBuiltins.HexId), "F6 a hidden plug-in stays hidden after a restart (state.json)");
		var coreMsg = reg.SetShown(FrameBuiltins.PluginsId, false);
		Check(reg.IsShown(FrameBuiltins.PluginsId) && coreMsg.Contains("always shown", StringComparison.Ordinal), $"F7 the frame row cannot be hidden ({coreMsg})");
		var removeCore = PluginPanelActions.Remove(reg, FrameBuiltins.PluginsId);
		var removeTool = PluginPanelActions.Remove(reg, FrameBuiltins.HexId);
		Check(!removeCore.Ok && !removeTool.Ok && removeTool.Message.Contains("can be hidden, but not removed", StringComparison.Ordinal) && reg.Rows().Count == all.Count,
			$"F8 a built-in cannot be removed ({removeTool.Message})");
		reg.ShowAll();
		Check(reg.IsShown(FrameBuiltins.HexId) && FramePanelRows.Rows(reg, []).Single(r => r.Key == FrameBuiltins.HexPanel).Shown, "F9 Show all brings every hidden plug-in back");
		var badState = Path.Combine(store.Root, PluginStore.StateFile);
		File.WriteAllText(badState, "{ not json");
		var reg3 = new PluginRegistry(store, Desktop);
		Check(reg3.Problems.Any(p => p.Contains(PluginStore.StateFile, StringComparison.Ordinal)), "F10 an unreadable state.json is reported instead of silently showing everything");
		File.WriteAllText(badState, "{\"schema\":\"is2l-plugin-state/1\",\"hidden\":[\"" + FrameBuiltins.PluginsId + "\"],\"disabled\":[\"" + FrameBuiltins.PluginsId + "\"]}");
		var forced = new PluginRegistry(store, Desktop);
		Check(forced.IsShown(FrameBuiltins.PluginsId) && forced.IsSetShown(FrameBuiltins.PluginsId) && forced.Rows().Single(r => r.Id == FrameBuiltins.PluginsId) is { Shown: true, Enabled: true },
			"F13 a state.json edited by hand to hide the frame row does not hide it");
		File.Delete(badState);
		Check(PluginPanelActions.OpenedFile(["a.is2lplug"]) == "a.is2lplug" && PluginPanelActions.OpenedFile(["A.IS2LPLUG"]) is not null && PluginPanelActions.OpenedFile(["--add-plugin"]) is null
			&& PluginPanelActions.OpenedFile(["a.zip"]) is null && PluginPanelActions.OpenedFile(["a.is2lplug", "b.is2lplug"]) is null,
			"F11 one argument that names a .is2lplug file is an opened file; anything else is not");
		Check(HostInfo.DataFolderName != ".isleep2late" && AppPaths.AppDataDirectory.EndsWith(HostInfo.DataFolderName, StringComparison.Ordinal) && new PluginStore().RootPath.Contains(HostInfo.DataFolderName, StringComparison.Ordinal),
			$"F12 the data folder is the Dev Kit's own ({HostInfo.DataFolderName}), so it never shares a plug-in store with another host");
	}

	private static void Packages(string root)
	{
		var store = new PluginStore(root);
		var reg = new PluginRegistry(store, Desktop);
		var (ok, text, plugin) = Add(store, Data("my.notes", "1.0.0"));
		reg.Reload();
		Check(ok && plugin is not null && reg.Rows().Any(r => r.Id == "my.notes" && r.Source == PluginRow.SourceInstalled && r.Group == BuiltinPlugins.GroupData && r.CanRemove),
			$"P1 a content plug-in installs and lists as installed ({text})");
		Check(File.Exists(Path.Combine(store.InstalledRoot, "my.notes", "1.0.0", "notes", "sample.json")) && File.Exists(Path.Combine(store.InstalledRoot, "my.notes", "1.0.0", PluginManifest.FileName)),
			"P2 its files are under plugins/installed/<id>/<version>/");
		var script = Add(store, Package(Manifest("my.steps", "1.0.0", "autopilot", NoteFiles), NoteFiles));
		var dashed = PluginManifest.Parse(Manifest("my.steps2", "1.0.0", "auto-pilot", NoteFiles));
		reg.Reload();
		Check(script.Ok && dashed.Manifest?.Kind == PluginKind.AutoPilot && reg.Rows().Single(r => r.Id == "my.steps").Group == BuiltinPlugins.GroupAuto,
			$"P3 the shared format's fourth kind word is still read, and such a package installs and lists under {BuiltinPlugins.GroupAuto} ({script.Message})");
		var up = Add(store, Data("my.notes", "1.1.0"));
		reg.Reload();
		Check(up.Ok && reg.Rows().Single(r => r.Id == "my.notes").Version == "1.1.0" && Directory.Exists(Path.Combine(store.InstalledRoot, "my.notes", "1.0.0")),
			"P4 a newer version installs beside the old one and becomes the active one");
		var again = Add(store, Data("my.notes", "1.1.0"));
		Check(!again.Ok && again.Message.Contains("already installed", StringComparison.Ordinal), $"P5 the same version twice is refused ({again.Message})");
		var older = Add(store, Data("my.notes", "1.0.5"));
		Check(!older.Ok && older.Message.Contains("newer than", StringComparison.Ordinal), $"P6 a version older than the installed one is refused ({older.Message})");

		var tampered = Add(store, Package(Manifest("my.bad", "1.0.0", "data", NoteFiles), [("notes/sample.json", Encoding.UTF8.GetBytes("{}"))]));
		Check(!tampered.Ok && tampered.Message.Contains("SHA-256", StringComparison.Ordinal) && !Directory.Exists(Path.Combine(store.InstalledRoot, "my.bad")),
			$"P7 a file whose SHA-256 differs from plugin.json is refused and no folder stays behind ({tampered.Message})");
		var extra = Add(store, Package(Manifest("my.extra", "1.0.0", "data", NoteFiles), [.. NoteFiles, ("extra.sh", Note)]));
		Check(!extra.Ok && extra.Message.Contains("not listed", StringComparison.Ordinal) && !Directory.Exists(Path.Combine(store.InstalledRoot, "my.extra")), $"P8 a file the manifest does not list is refused ({extra.Message})");
		var escapeName = "escape-" + Guid.NewGuid().ToString("N")[..8] + ".json";
		var slipFiles = new[] { ("../../" + escapeName, Note) };
		var slip = Add(store, Package(Manifest("my.slip", "1.0.0", "data", slipFiles), slipFiles));
		var slipped = Directory.EnumerateFiles(root, escapeName, SearchOption.AllDirectories).Any() || File.Exists(Path.Combine(Path.GetDirectoryName(root)!, escapeName));
		Check(!slip.Ok && slip.Message.Contains("is not allowed", StringComparison.Ordinal) && !slipped, $"P9 a path that climbs out of the plug-in folder is refused and the file is nowhere ({slip.Message})");
		var takeover = Add(store, Package(Manifest(FrameBuiltins.HexId, "9.0.0", "panel", NoteFiles, ",\"assembly\":\"notes/sample.json\""), NoteFiles));
		Check(!takeover.Ok && takeover.Message.Contains("built-in", StringComparison.Ordinal), $"P10 a package cannot take a built-in id without saying \"replaces\" ({takeover.Message})");
		var future = Add(store, Data("my.future", "1.0.0", ",\"api\":99"));
		Check(!future.Ok && future.Message.Contains("API 99", StringComparison.Ordinal), $"P11 a plug-in for a newer plug-in API is refused with the reason ({future.Message})");
		var newFrame = Add(store, Data("my.frame", "1.0.0", ",\"frame\":\"9.0.0\""));
		Check(!newFrame.Ok && newFrame.Message.Contains("frame 9.0.0", StringComparison.Ordinal), $"P12 a plug-in for a newer frame is refused with the reason ({newFrame.Message})");
		var sameFrame = Add(store, Data("my.sameframe", "1.0.0", ",\"frame\":\"1.0.6\",\"api\":1"));
		Check(sameFrame.Ok, $"P13 a plug-in that asks for frame 1.0.6 and API 1 installs ({sameFrame.Message})");
		var notZip = Add(store, Encoding.UTF8.GetBytes("not a zip"));
		Check(!notZip.Ok, $"P14 a file that is not a package is refused ({notZip.Message})");
		var escapeVersion = "1.0.0-x/../../../../escape-" + Guid.NewGuid().ToString("N")[..6];
		var climb = Add(store, Data("my.climb", escapeVersion));
		var escaped = Directory.EnumerateDirectories(Path.GetDirectoryName(root)!, "escape-*").Any() || Directory.EnumerateDirectories(root, "escape-*", SearchOption.AllDirectories).Any();
		Check(!climb.Ok && !escaped && !Directory.Exists(Path.Combine(store.InstalledRoot, "my.climb")), $"P15 a version that climbs out of the plug-in folder is refused and writes nothing ({climb.Message})");
		var sameAgain = Add(store, Data("my.notes", "1.1.0.0"));
		Check(!sameAgain.Ok && sameAgain.Message.Contains("already installed", StringComparison.Ordinal), $"P16 1.1.0.0 of a plug-in whose 1.1.0 is installed is refused as the same version ({sameAgain.Message})");
		var ghost = Add(store, Data("my.ghost", "1.0.0", ",\"replaces\":\"no.such.builtin\""));
		Check(!ghost.Ok && ghost.Message.Contains("not a built-in", StringComparison.Ordinal) && !Directory.Exists(Path.Combine(store.InstalledRoot, "my.ghost")), $"P17 a plug-in that replaces something that is not a built-in is refused ({ghost.Message})");
		var frameSwap = Add(store, Package(Manifest("my.frameswap", "1.0.0", "panel", NoteFiles, ",\"assembly\":\"notes/sample.json\",\"replaces\":\"" + FrameBuiltins.PluginsId + "\""), NoteFiles));
		Check(!frameSwap.Ok && frameSwap.Message.Contains("cannot be replaced", StringComparison.Ordinal), $"P18 the frame row itself cannot be replaced ({frameSwap.Message})");
		var reserved = Add(store, Data("tab", "1.0.0"));
		var device = Add(store, Data("nul", "1.0.0"));
		var upper = Add(store, Data("My.Notes", "1.0.0"));
		Check(!reserved.Ok && !device.Ok && !upper.Ok, $"P19 an id the frame keeps for itself, a device name and an id with capitals are refused ({reserved.Message})");
		var noAssembly = PluginManifest.Parse(Manifest("my.panel", "1.0.0", "panel", NoteFiles));
		var badKind = PluginManifest.Parse(Manifest("my.kind", "1.0.0", "widget", NoteFiles));
		var badSchema = PluginManifest.Parse(Manifest("my.schema", "1.0.0", "data", NoteFiles).Replace("is2l-plugin/1", "is2l-plugin/9", StringComparison.Ordinal));
		Check(noAssembly.Manifest is null && badKind.Manifest is null && badSchema.Manifest is null && badSchema.Error!.Contains("schema", StringComparison.Ordinal),
			$"P20 a panel plug-in without an assembly, an unknown kind and another schema are refused ({noAssembly.Error}; {badKind.Error}; {badSchema.Error})");
		var otherHead = Add(store, Data("my.phone", "1.0.0", ",\"heads\":[\"android\"]"));
		reg.Reload();
		var phoneRow = reg.Rows().Single(r => r.Id == "my.phone");
		Check(otherHead.Ok && !phoneRow.Enabled && phoneRow.Summary.Contains("not for this device", StringComparison.Ordinal) && !reg.Active(PluginKind.Data).Any(p => p.Manifest.Id == "my.phone"),
			"P21 a plug-in for another head installs, is labelled, and is not active on this head");

		var have = PluginPanelActions.InstalledCopy(reg, "my.notes")!;
		var dir = Path.Combine(root, "files");
		Directory.CreateDirectory(dir);
		string Save(string name, byte[] bytes)
		{
			var path = Path.Combine(dir, name);
			File.WriteAllBytes(path, bytes);
			return path;
		}
		var notNewer = PluginPanelActions.UpdateFromFile(reg, "my.notes", Save("same.is2lplug", Data("my.notes", "1.1.0")));
		var otherId = PluginPanelActions.UpdateFromFile(reg, "my.notes", Save("other.is2lplug", Data("my.other", "5.0.0")));
		var newer = PluginPanelActions.UpdateFromFile(reg, "my.notes", Save("newer.is2lplug", Data("my.notes", "1.2.0")));
		var builtin = PluginPanelActions.UpdateFromFile(reg, FrameBuiltins.HexId, Save("hex.is2lplug", Data("my.notes", "1.3.0")));
		Check(have.Manifest.Version == "1.1.0" && !notNewer.Ok && notNewer.Message.Contains("not an update", StringComparison.Ordinal) && !otherId.Ok && otherId.Message.Contains("my.other", StringComparison.Ordinal)
			&& !Directory.Exists(Path.Combine(store.InstalledRoot, "my.other")) && newer.Ok && reg.Rows().Single(r => r.Id == "my.notes").Version == "1.2.0" && !builtin.Ok,
			$"P22 Update from file takes only a newer version of the same plug-in ({notNewer.Message} | {otherId.Message} | {newer.Message})");
		var removed = PluginPanelActions.Remove(reg, "my.notes");
		Check(removed.Ok && reg.Rows().All(r => r.Id != "my.notes") && new PluginRegistry(store, Desktop).Rows().All(r => r.Id != "my.notes"), $"P23 Remove takes an added plug-in away, every version of it ({removed.Message})");
		var missing = PluginPanelActions.Remove(reg, "my.nothing");
		Check(!missing.Ok, $"P24 removing a plug-in that is not installed says so ({missing.Message})");
		reg.SetShown("my.steps", false);
		var hiddenRow = reg.Rows().Single(r => r.Id == "my.steps");
		Check(!hiddenRow.Shown && !reg.Active(PluginKind.AutoPilot).Any() && new PluginRegistry(store, Desktop).Rows().Single(r => r.Id == "my.steps").Shown == false,
			"P25 an added plug-in can be hidden: it is no longer active, and stays hidden after a restart");
		using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(store.Root, PluginStore.StateFile)));
		Check(doc.RootElement.GetProperty("schema").GetString() == "is2l-plugin-state/1" && doc.RootElement.GetProperty("hidden").EnumerateArray().Any(e => e.GetString() == "my.steps") && doc.RootElement.TryGetProperty("disabled", out _),
			"P26 state.json keeps the shared state format (schema is2l-plugin-state/1 with hidden and disabled lists)");
	}

	private static void Signatures(string root)
	{
		var store = new PluginStore(root);
		var reg = new PluginRegistry(store, Desktop);
		Check(PluginSignature.BuiltInDeclared == 1 && PluginSignature.BuiltIn.Count == 1 && PluginSignature.BuiltIn[0] is { Owner: "isleep2late", Id: "bc266c0b45a65c83", BuiltIn: true },
			$"S1 the frame carries exactly one built-in public key: isleep2late, key id bc266c0b45a65c83 ({string.Join(", ", PluginSignature.BuiltIn.Select(k => k.Owner + " " + k.Id))})");
		using var owner = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using var stranger = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		File.WriteAllLines(Path.Combine(store.Root, PluginSignature.TrustFile), [
			"# test keys",
			"Test owner " + Convert.ToBase64String(owner.ExportSubjectPublicKeyInfo()),
			"Second signer " + Convert.ToBase64String(other.ExportSubjectPublicKeyInfo()),
			"not a key line",
		]);
		byte[] Signed(string id, string version, ECDsa? key, bool tamper = false)
		{
			var text = Manifest(id, version, "data", NoteFiles);
			var sig = key is null ? null : Encoding.UTF8.GetBytes(PluginSignature.Sign(Encoding.UTF8.GetBytes(text), key));
			if (tamper)
				text = text.Replace("\"name\":\"Test ", "\"name\":\"Tampered ", StringComparison.Ordinal);
			return Package(text, sig is null ? NoteFiles : [.. NoteFiles, (PluginSignature.FileName, sig)]);
		}
		var plain = Add(store, Signed("my.plain", "1.0.0", null));
		reg.Reload();
		Check(plain.Ok && reg.Rows().Single(r => r.Id == "my.plain").Summary.Contains(PluginSignature.UnsignedText, StringComparison.Ordinal), "S2 an unsigned plug-in installs and is labelled as not signed");
		var signedOk = Add(store, Signed("my.signed", "1.0.0", owner));
		reg.Reload();
		var signedRow = reg.Rows().FirstOrDefault(r => r.Id == "my.signed");
		Check(signedOk.Ok && signedRow is not null && signedRow.Summary.Contains("Signed by Test owner (key " + PluginSignature.KeyId(owner.ExportSubjectPublicKeyInfo()) + ", trusted by you).", StringComparison.Ordinal),
			$"S3 a plug-in signed with a key from trusted-keys.txt installs and says who signed it and that the trust is the user's ({signedRow?.Summary})");
		Check(reg.Problems.Any(p => p.Contains("line 4", StringComparison.Ordinal)), "S4 a broken trusted-keys line is reported with its line number");
		var tampered = Add(store, Signed("my.tamper", "1.0.0", owner, tamper: true));
		Check(!tampered.Ok && tampered.Message.Contains("does not match", StringComparison.Ordinal) && !Directory.Exists(Path.Combine(store.InstalledRoot, "my.tamper")),
			$"S5 a plugin.json changed after signing is refused ({tampered.Message})");
		var unknown = Add(store, Signed("my.stranger", "1.0.0", stranger));
		reg.Reload();
		Check(unknown.Ok && reg.Rows().Single(r => r.Id == "my.stranger").Summary.Contains("does not trust", StringComparison.Ordinal), "S6 a plug-in signed with a key the frame does not trust installs, labelled as not checked");
		var unsignedUpdate = Add(store, Signed("my.signed", "1.1.0", null));
		var otherKeyUpdate = Add(store, Signed("my.signed", "1.2.0", other));
		var sameKeyUpdate = Add(store, Signed("my.signed", "1.3.0", owner));
		Check(!unsignedUpdate.Ok && !otherKeyUpdate.Ok && otherKeyUpdate.Message.Contains("same key", StringComparison.Ordinal) && sameKeyUpdate.Ok,
			$"S7 once a plug-in is installed signed, an unsigned update and one signed by another trusted key are refused; the same key's update installs ({otherKeyUpdate.Message})");
		var onMsg = store.SetOnlySigned(true);
		var unsignedOnly = Add(store, Signed("my.plain2", "1.0.0", null));
		var strangerOnly = Add(store, Signed("my.stranger2", "1.0.0", stranger));
		var trustedOnly = Add(store, Signed("my.trusted2", "1.0.0", other));
		var wasOn = store.OnlySigned;
		store.SetOnlySigned(false);
		Check(wasOn && !store.OnlySigned && !unsignedOnly.Ok && !strangerOnly.Ok && trustedOnly.Ok, $"S8 with Only signed plug-ins on, unsigned and untrusted-key plug-ins are refused and a trusted one installs ({onMsg} | {unsignedOnly.Message})");
		var garbage = PluginSignature.Verify(Encoding.UTF8.GetBytes("{}"), Encoding.UTF8.GetBytes("{\"schema\":\"is2l-plugin-sig/1\",\"alg\":\"rsa\"}"), []);
		Check(garbage.State == SignatureState.Bad && PluginSignature.ParseTrustLine("x " + Convert.ToBase64String(new byte[] { 1, 2, 3 })) is null, "S9 a signature of another algorithm is bad, and a trust line without a P-256 key is not taken");
		var manifestBytes = Encoding.UTF8.GetBytes(Manifest("my.fields", "1.0.0", "data", NoteFiles));
		using var sigDoc = JsonDocument.Parse(PluginSignature.Sign(manifestBytes, owner));
		var fields = sigDoc.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToList();
		Check(fields.SequenceEqual(["alg", "key", "publicKey", "schema", "sig"]) && sigDoc.RootElement.GetProperty("alg").GetString() == "ecdsa-p256-sha256"
			&& PluginSignature.Verify(manifestBytes, Encoding.UTF8.GetBytes(sigDoc.RootElement.GetRawText()), PluginSignature.Trusted(store.Root)).State == SignatureState.Signed,
			$"S10 plugin.sig has the shared fields ({string.Join(", ", fields)}) and verifies over the exact plugin.json bytes");
	}

	private static void Index(string root)
	{
		var store = new PluginStore(root);
		var reg = new PluginRegistry(store, Desktop);
		Add(store, Data("my.notes", "1.1.0"));
		reg.Reload();
		var served = new Dictionary<string, byte[]>(StringComparer.Ordinal);
		var updates = new PluginUpdates(reg, (uri, cap, _) => Task.FromResult(served.TryGetValue(uri.AbsoluteUri, out var b) && b.LongLength <= cap ? b : null));
		var notes12 = Data("my.notes", "1.2.0");
		var newOne = Data("my.newone", "1.0.0");
		var liar = Data("my.other", "2.0.0");
		string Row(string id, string version, string url, byte[] bytes, long? size = null, string? sha = null) =>
			"{\"id\":\"" + id + "\",\"version\":\"" + version + "\",\"url\":\"" + url + "\",\"sha256\":\"" + (sha ?? Convert.ToHexStringLower(SHA256.HashData(bytes))) + "\",\"size\":" + (size ?? bytes.LongLength) + "}";
		served["https://plugins.test/notes-1.2.0.is2lplug"] = notes12;
		served["https://plugins.test/newone-1.0.0.is2lplug"] = newOne;
		served["https://plugins.test/liar.is2lplug"] = liar;
		var indexJson = "{\"schema\":\"" + PluginUpdates.Schema + "\",\"plugins\":["
			+ Row("my.notes", "1.2.0", "https://plugins.test/notes-1.2.0.is2lplug", notes12) + ","
			+ Row("my.notes", "1.0.5", "https://plugins.test/notes-1.0.5.is2lplug", notes12) + ","
			+ Row("my.newone", "1.0.0", "https://plugins.test/newone-1.0.0.is2lplug", newOne) + ","
			+ Row("my.plain", "1.0.0", "http://plugins.test/plain.is2lplug", newOne) + "]}";
		served["https://plugins.test/index.json"] = Encoding.UTF8.GetBytes(indexJson);
		var noAddress = updates.CheckAsync().GetAwaiter().GetResult();
		var fromIndexNoAddress = PluginPanelActions.UpdateFromIndexAsync(reg, updates, "my.notes").GetAwaiter().GetResult();
		var badAddress = updates.SetAddress("http://plugins.test/index.json");
		updates.SetAddress("https://plugins.test/index.json");
		Check(noAddress.Message == PluginUpdates.NoAddress && !fromIndexNoAddress.Ok && badAddress.Contains("https://", StringComparison.Ordinal) && updates.Address == "https://plugins.test/index.json"
			&& File.Exists(Path.Combine(store.Root, PluginUpdates.AddressFile)),
			"U1 the frame has no default index and fetches nothing without one; an http:// index address is refused; an https:// one is kept in plugins/index.url");
		var (offers, offerText) = updates.CheckAsync().GetAwaiter().GetResult();
		Check(offers.Count == 2 && offers[0].Entry.Id == "my.notes" && offers[0].Entry.Version == "1.2.0" && offers[0].InstalledVersion == "1.1.0"
			&& offers[1].Entry.Id == "my.newone" && offers[1].InstalledVersion is null && offerText.Contains("my.plain", StringComparison.Ordinal),
			$"U2 the index offers the newer version (the older row ignored) and the new plug-in, and names the http row it left out ({offerText})");
		var shaLie = new PluginIndexEntry("my.newone", "my.newone", "1.0.0", "https://plugins.test/newone-1.0.0.is2lplug", new string('a', 64), newOne.LongLength, "");
		var shaRefused = updates.InstallAsync(shaLie).GetAwaiter().GetResult();
		Check(!shaRefused.Ok && shaRefused.Message.Contains("SHA-256", StringComparison.Ordinal) && !Directory.Exists(Path.Combine(store.InstalledRoot, "my.newone")), $"U3 a download whose SHA-256 differs from the index is refused and nothing is written ({shaRefused.Message})");
		var sizeRefused = updates.InstallAsync(offers[1].Entry with { Size = newOne.LongLength + 1 }).GetAwaiter().GetResult();
		Check(!sizeRefused.Ok && sizeRefused.Message.Contains("bytes", StringComparison.Ordinal) && !Directory.Exists(Path.Combine(store.InstalledRoot, "my.newone")), $"U4 a download whose size differs from the index is refused ({sizeRefused.Message})");
		var swap = new PluginIndexEntry("my.newone", "my.newone", "1.0.0", "https://plugins.test/liar.is2lplug", Convert.ToHexStringLower(SHA256.HashData(liar)), liar.LongLength, "");
		var swapRefused = updates.InstallAsync(swap).GetAwaiter().GetResult();
		Check(!swapRefused.Ok && swapRefused.Message.Contains("my.other", StringComparison.Ordinal) && !Directory.Exists(Path.Combine(store.InstalledRoot, "my.other")), $"U5 a package that is not the plug-in the index named is refused before anything is written ({swapRefused.Message})");
		var fromIndex = PluginPanelActions.UpdateFromIndexAsync(reg, updates, "my.notes").GetAwaiter().GetResult();
		Check(fromIndex.Ok && reg.Rows().Single(r => r.Id == "my.notes").Version == "1.2.0" && !updates.Offers(PluginUpdates.Parse(indexJson).Entries).Any(o => o.Entry.Id == "my.notes"),
			$"U6 Update from index downloads, matches SHA-256 and size, installs, and the update is no longer offered ({fromIndex.Message})");
		var nothing = PluginPanelActions.UpdateFromIndexAsync(reg, updates, "my.notes").GetAwaiter().GetResult();
		Check(!nothing.Ok && nothing.Message.Contains("nothing newer", StringComparison.Ordinal), $"U7 Update from index with nothing newer says so ({nothing.Message})");
		var fresh = updates.InstallAsync(offers[1].Entry).GetAwaiter().GetResult();
		Check(fresh.Ok && reg.Rows().Any(r => r.Id == "my.newone" && r.Source == PluginRow.SourceInstalled), $"U8 a new plug-in from the index installs ({fresh.Message})");
	}

	private static void Favourites(string root)
	{
		var store = new PluginStore(root);
		var reg = new PluginRegistry(store, Desktop);
		Add(store, Data("my.alpha", "1.0.0"));
		Add(store, Data("my.beta", "1.0.0"));
		reg.Reload();
		var natural = reg.Rows().Select(r => r.Id).ToList();
		var star = reg.SetFavourite("my.beta", true);
		var first = reg.Ordered(reg.Rows(), r => r.Id).Select(r => r.Id).ToList();
		Check(reg.IsFavourite("my.beta") && first[0] == "my.beta" && first.Skip(1).SequenceEqual(natural.Where(id => id != "my.beta")), $"V1 a starred plug-in is listed first and the rest keep their order ({star})");
		reg.SetFavourite(FrameBuiltins.HexId, true);
		var two = reg.Ordered(reg.Rows(), r => r.Id).Select(r => r.Id).Take(2).ToList();
		Check(two.SequenceEqual(["my.beta", FrameBuiltins.HexId]) && reg.Favourites.SequenceEqual(["my.beta", FrameBuiltins.HexId]), "V2 favourites lead in the order they were starred; a built-in can be a favourite too");
		var restarted = new PluginRegistry(store, Desktop);
		Check(restarted.Favourites.SequenceEqual(["my.beta", FrameBuiltins.HexId]), "V3 favourites survive a restart (state.json)");
		var twice = reg.SetFavourite("my.beta", true);
		var unknown = reg.SetFavourite("my.nothing", true);
		Check(twice.Contains("already", StringComparison.Ordinal) && unknown.Contains("not a plug-in", StringComparison.Ordinal) && reg.Favourites.Count == 2, $"V4 starring twice or starring an unknown id changes nothing ({twice} | {unknown})");
		reg.SetFavourite(FrameBuiltins.HexId, false);
		Check(!reg.IsFavourite(FrameBuiltins.HexId) && reg.Favourites.SequenceEqual(["my.beta"]), "V5 un-starring puts a plug-in back in its usual place");
		reg.Remove("my.beta");
		Check(reg.Favourites.Count == 0 && new PluginRegistry(store, Desktop).Favourites.Count == 0, "V6 removing a plug-in forgets its star");
		reg.SetFavourite("my.alpha", true);
		reg.SetShown("my.alpha", false);
		reg.ShowAll();
		Check(reg.IsFavourite("my.alpha"), "V7 Show all keeps the stars");
	}

	private static void Order(string root)
	{
		var store = new PluginStore(root);
		var reg = new PluginRegistry(store, Desktop);
		foreach (var id in new[] { "my.one", "my.two", "my.three" })
			Add(store, Data(id, "1.0.0"));
		reg.Reload();
		LoadedPanel[] panels = [Panel("my.one", "a", "One A"), Panel("my.one", "b", "One B"), Panel("my.two", "main", "Two"), Panel("my.three", "main", "Three")];
		IReadOnlyList<OrderRow> Rows() => FramePanelRows.Rows(reg, panels);
		List<string> Keys() => reg.ArrangedRows(Rows()).Select(r => r.Key).ToList();
		const string H = FrameBuiltins.HexPanel, Fi = FrameBuiltins.FilesPanel, Re = FrameBuiltins.RePanel, Me = FrameBuiltins.MemoryPanel, Sc = FrameBuiltins.ScriptsPanel;
		const string A = "my.one:a", B = "my.one:b", Two = "my.two:main", Three = "my.three:main";
		string[] natural = [H, Fi, Re, Me, Sc, A, B, Two, Three];
		Check(Keys().SequenceEqual(natural) && reg.Order.Count == 0, $"O1 with nothing saved the panels stand in the built-in order: the built-in tools, then the added panels as they load ({string.Join(",", Keys())})");
		var down = reg.MoveRow(Rows(), Sc, OrderStep.Down);
		Check(Keys().SequenceEqual([H, Fi, Re, Me, A, Sc, B, Two, Three]), $"O2 Move down moves one panel one place ({down})");
		var bottom = reg.MoveRow(Rows(), A, OrderStep.Bottom);
		Check(Keys().SequenceEqual([H, Fi, Re, Me, Sc, B, Two, Three, A]), $"O3 Move to bottom puts a panel last ({bottom})");
		var top = reg.MoveRow(Rows(), Three, OrderStep.Top);
		Check(Keys().SequenceEqual([Three, H, Fi, Re, Me, Sc, B, Two, A]), $"O4 Move to top puts a panel first ({top})");
		var saved = Keys();
		var edge = reg.MoveRow(Rows(), Three, OrderStep.Up);
		var absent = reg.MoveRow(Rows(), "my.nothing:main", OrderStep.Up);
		Check(edge.Contains("already first", StringComparison.Ordinal) && absent.Contains("is not a panel", StringComparison.Ordinal) && Keys().SequenceEqual(saved), $"O5 moving the first panel up or an unknown panel changes nothing ({edge} | {absent})");
		Check(new PluginRegistry(store, Desktop).ArrangedRows(Rows()).Select(r => r.Key).SequenceEqual(saved), "O6 the saved order survives a restart (state.json)");
		var arrangedPanels = FramePanelRows.Arranged(reg, panels).Select(p => p.Key).ToList();
		Check(arrangedPanels.SequenceEqual(saved), "O7 the tab row is built from the same order the rows report");
		var drag = reg.MoveRowBefore(Rows(), A, B);
		Check(Keys().SequenceEqual([Three, H, Fi, Re, Me, Sc, A, B, Two]), $"O8 dragging a panel drops it before the panel it was dropped on ({drag})");
		var dragEnd = reg.MoveRowBefore(Rows(), Three, null);
		Check(Keys().SequenceEqual(natural) && reg.Order.Count == 0, $"O9 dragging back to the built-in order saves nothing ({dragEnd})");
		reg.MoveRow(Rows(), Two, OrderStep.Top);
		reg.SetShown("my.one", false);
		var hiddenKeys = reg.ArrangedRows(Rows()).Where(r => !r.Shown).Select(r => r.Key).ToList();
		reg.MoveRow(Rows(), Three, OrderStep.Up);
		reg.SetShown("my.one", true);
		var afterShow = Keys();
		Check(hiddenKeys.SequenceEqual([A, B]) && afterShow.IndexOf(A) < afterShow.IndexOf(B) && afterShow.Count == natural.Length && afterShow[0] == Two,
			$"O10 hidden panels keep a place in the order and come back in it ({string.Join(",", afterShow)})");
		reg.ResetOrder();
		reg.SetFavourite("my.three", true);
		Check(Keys().SequenceEqual([Three, H, Fi, Re, Me, Sc, A, B, Two]), "O11 a favourite plug-in's panel leads the tab row");
		var above = reg.MoveRow(Rows(), H, OrderStep.Up);
		var below = reg.MoveRow(Rows(), Three, OrderStep.Down);
		Check(above.Contains("not a favourite", StringComparison.Ordinal) && below.Contains("is a favourite", StringComparison.Ordinal) && Keys()[0] == Three, $"O12 a panel that is not a favourite cannot pass a favourite, and a favourite cannot drop below ({above} | {below})");
		reg.MoveRow(Rows(), Two, OrderStep.Top);
		var reset = reg.ResetOrder();
		Check(Keys().SequenceEqual([Three, H, Fi, Re, Me, Sc, A, B, Two]) && reg.Order.Count == 0 && reg.Favourites.Count == 1, $"O13 Reset order puts the built-in order back and keeps the stars ({reset})");
		reg.MoveRow(Rows(), Two, OrderStep.Top);
		var resetAll = reg.ResetOrder(true);
		Check(Keys().SequenceEqual(natural) && reg.Favourites.Count == 0, $"O14 Reset order and un-star all gives exactly the built-in layout ({resetAll})");
		reg.MoveRow(Rows(), Two, OrderStep.Top);
		reg.MoveRow(Rows(), Three, OrderStep.Top);
		var before = reg.Order.ToList();
		reg.Remove("my.two");
		Check(before.Contains(Two) && !reg.Order.Any(k => k.StartsWith("my.two:", StringComparison.Ordinal)) && reg.Order.Contains(Three), "O15 removing a plug-in forgets its panels' saved places and keeps the others");
		var found = FramePanelRows.Matching(FramePanelRows.Natural(reg, panels), "MY.ONE").Select(p => p.Key).ToList();
		var byTitle = FramePanelRows.Matching(FramePanelRows.Natural(reg, panels), "HEX").Select(p => p.Key).ToList();
		var none = FramePanelRows.Matching(FramePanelRows.Natural(reg, panels), "zzz");
		Check(found.SequenceEqual([A, B]) && byTitle.SequenceEqual([H]) && none.Count == 0 && FramePanelRows.Matching(FramePanelRows.Natural(reg, panels), " ").Count == natural.Length,
			"O16 the panel search matches titles and ids without regard to case; an empty search shows every panel");
		Check(PanelOrder.TryStep("TOP", out var step) && step == OrderStep.Top && !PanelOrder.TryStep("sideways", out _), "O17 the command line takes up, down, top and bottom and nothing else");
	}

	private static void Replacements(string root)
	{
		BuiltinPlugins.UseForTests([
			.. FrameBuiltins.Rows,
			BuiltinPlugins.Part("part.sample", "Sample.Core (sample part)", "Sample.Core", true, "A sample part."),
			BuiltinPlugins.Content("content.sample", "Sample content", "A sample content row."),
		]);
		try
		{
			var store = new PluginStore(root);
			var reg = new PluginRegistry(store, Desktop);
			var dll = Encoding.UTF8.GetBytes("MZ-sample-part");
			var partFiles = new[] { ("Sample.Core.dll", dll) };
			var part = Add(store, Package(Manifest("sample-core-next", "2.5.0", "part", partFiles, ",\"part\":\"Sample.Core\",\"assembly\":\"Sample.Core.dll\",\"replaces\":\"part.sample\""), partFiles));
			reg.Reload();
			var row = reg.Rows().Single(r => r.Id == "part.sample");
			Check(part.Ok && row.Source == PluginRow.SourceReplaced && row.Version == "2.5.0", $"R1 a part plug-in installs as the replacement of the built-in part it names ({part.Message})");
			var exe = Path.Combine(root, "exe");
			Directory.CreateDirectory(Path.Combine(exe, PluginParts.BuiltinFolder));
			File.WriteAllBytes(Path.Combine(exe, PluginParts.BuiltinFolder, "Sample.Core.dll"), dll);
			var chosen = PluginParts.Choose(reg.Active(PluginKind.Part), exe, File.Exists).FirstOrDefault(c => c.Assembly == "Sample.Core");
			reg.SetShown("sample-core-next", false);
			var back = PluginParts.Choose(reg.Active(PluginKind.Part), exe, File.Exists).FirstOrDefault(c => c.Assembly == "Sample.Core");
			Check(chosen is { Source: PluginRow.SourceInstalled, Version: "2.5.0" } && back is { Source: PluginRow.SourceBuiltIn }, "R2 the parts resolver picks the installed part over the built-in one, and falls back when the part is turned off");
			var wrongPart = Add(store, Package(Manifest("sample-core-wrong", "1.0.0", "part", partFiles, ",\"part\":\"Other.Core\",\"assembly\":\"Sample.Core.dll\",\"replaces\":\"part.sample\""), partFiles));
			var wrongKind = Add(store, Data("sample-as-data", "1.0.0", ",\"replaces\":\"part.sample\""));
			Check(!wrongPart.Ok && !wrongKind.Ok, $"R3 a part that names another assembly, or a content plug-in that replaces a part, is refused ({wrongPart.Message} | {wrongKind.Message})");
			var wrongName = PluginParts.Mismatch(new System.Reflection.AssemblyName("Other.Core, Version=99.0.0.0"), new System.Reflection.AssemblyName("Sample.Core, Version=2.0.0.0"));
			var olderPart = PluginParts.Mismatch(new System.Reflection.AssemblyName("Sample.Core, Version=1.9.0.0"), new System.Reflection.AssemblyName("Sample.Core, Version=2.0.0.0"));
			var newerPart = PluginParts.Mismatch(new System.Reflection.AssemblyName("Sample.Core, Version=2.5.0.0"), new System.Reflection.AssemblyName("Sample.Core, Version=2.0.0.0"));
			Check(wrongName.Contains("Other.Core", StringComparison.Ordinal) && olderPart.Contains("older", StringComparison.Ordinal) && newerPart.Length == 0, "R4 a part whose assembly has another name, or is older than the frame was built against, is not used; a newer one is");
			var files = new[] { ("pack/list.json", Note) };
			var content = Add(store, Package(Manifest("content-next", "2.0.0", "data", files, ",\"replaces\":\"content.sample\""), files));
			reg.Reload();
			var dir = PluginContent.ReplacementFolder(reg, "content.sample", "pack", "list.json");
			reg.SetShown("content-next", false);
			var off = PluginContent.ReplacementFolder(reg, "content.sample", "pack", "list.json");
			reg.ShowAll();
			var plain = new PluginRegistry(new PluginStore(Path.Combine(root, "plain")), Desktop).SetShown("content.sample", false);
			Check(content.Ok && dir is not null && File.Exists(Path.Combine(dir, "list.json")) && off is null && plain.Contains("stays in use", StringComparison.Ordinal)
				&& PluginContent.ReplacementFolder(reg, "content.sample", "other", "list.json") is null,
				$"R5 a content plug-in replaces a built-in content folder while it is shown, and only when it carries the required file ({content.Message})");
			var back2 = PluginPanelActions.Remove(reg, "content.sample");
			Check(back2.Ok && reg.Rows().Single(r => r.Id == "content.sample").Source == PluginRow.SourceBuiltIn, $"R6 Back to built-in removes the replacement and the built-in row stays ({back2.Message})");
		}
		finally
		{
			BuiltinPlugins.UseForTests(null);
		}
		Check(PluginParts.PartAssemblies.Count == 0 && BuiltinPlugins.All.Count == FrameBuiltins.Rows.Count && BuiltinPlugins.All.All(p => p.Core || p.Kind == PluginKind.Panel), "R7 the Dev Kit itself ships no replaceable part and no content row");
	}

	private static void Placement(string root)
	{
		using var release = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		PluginSeeds.ProofReleaseKey = PluginSignature.KeyId(release.ExportSubjectPublicKeyInfo());
		var fake = new[] { ("Fake.dll", Encoding.UTF8.GetBytes("not an assembly")) };
		byte[] PanelPkg(string id, string version, ECDsa? key, string extra)
		{
			var text = Manifest(id, version, "panel", fake, ",\"assembly\":\"Fake.dll\"" + extra);
			return Package(text, SignedFiles(text, fake, key));
		}
		const string H = FrameBuiltins.HexPanel, Fi = FrameBuiltins.FilesPanel, Re = FrameBuiltins.RePanel, Me = FrameBuiltins.MemoryPanel, Sc = FrameBuiltins.ScriptsPanel;
		const string Mine = "my.memory-next", Near = "my.near", Plain = "my.plain", Seed = "example.memory-seed";
		var n = 0;
		(PluginStore Store, PluginRegistry Reg) Fresh()
		{
			PluginSeeds.UseForTests(null);
			var store = new PluginStore(Path.Combine(root, "p" + ++n));
			File.WriteAllText(Path.Combine(store.Root, PluginSignature.TrustFile), "Release " + Convert.ToBase64String(release.ExportSubjectPublicKeyInfo()) + "\n");
			return (store, new PluginRegistry(store, Desktop));
		}
		LoadedPanel mem = Panel(Mine, "main", "Memory next"), near = Panel(Near, "main", "Near"), plain = Panel(Plain, "main", "Plain");
		LoadedPanel[] panels = [mem, near, plain];
		List<string> Keys(PluginRegistry reg, IReadOnlyList<LoadedPanel> list) => reg.ArrangedRows(FramePanelRows.Rows(reg, list)).Select(r => r.Key).ToList();
		List<string> ShownKeys(PluginRegistry reg, IReadOnlyList<LoadedPanel> list) => FramePanelRows.Arranged(reg, list).Where(p => FramePanelRows.Shown(reg, p)).Select(p => p.Key).ToList();
		try
		{
			var naturalLine = "";
			bool TakesPlace()
			{
				var (store, reg) = Fresh();
				var put = Add(store, PanelPkg(Mine, "1.0.0", null, ",\"replaces\":\"" + FrameBuiltins.MemoryId + "\""));
				Add(store, Data(Plain, "1.0.0"));
				reg.Reload();
				var list = new[] { mem, plain };
				var natural = FramePanelRows.Natural(reg, list);
				var taken = natural.FirstOrDefault(p => p.Key == Me);
				var keys = ShownKeys(reg, list);
				naturalLine = string.Join(",", keys);
				return put.Ok && keys.SequenceEqual([H, Fi, Re, Me, Sc, Plain + ":main"]) && taken is { Added.PluginId: Mine, PluginId: FrameBuiltins.MemoryId, Seat.Takes.Id: FrameBuiltins.MemoryId }
					&& natural.Count(p => p.Key == Me) == 1 && !natural.Any(p => p.Key == Mine + ":main");
			}
			var takesOk = TakesPlace();
			var takesLine = naturalLine;
			Check(takesOk && !Planted("place-no-take", TakesPlace),
				$"PL1 a panel plug-in that replaces a built-in row takes that row's place under the row's own key, with nothing left behind at the end ({takesLine}) (plant: the replacement is put at the end as before, and the check fails)");

			var orderLine = "";
			bool KeepsOrder()
			{
				var (store, reg) = Fresh();
				reg.MoveRow(FramePanelRows.Rows(reg, []), Me, OrderStep.Top);
				var saved = reg.Order.ToList();
				Add(store, PanelPkg(Mine, "1.0.0", null, ",\"replaces\":\"" + FrameBuiltins.MemoryId + "\""));
				reg.Reload();
				var keys = ShownKeys(reg, [mem]);
				var moved = reg.MoveRow(FramePanelRows.Rows(reg, [mem]), Me, OrderStep.Down);
				var after = ShownKeys(reg, [mem]);
				orderLine = $"saved {string.Join(",", saved)}; with the replacement {string.Join(",", keys)}; {moved} {string.Join(",", after)}";
				return saved.Count > 0 && keys.SequenceEqual([Me, H, Fi, Re, Sc]) && after.SequenceEqual([H, Me, Fi, Re, Sc]) && reg.Order.All(k => !k.Contains(':'));
			}
			var orderOk = KeepsOrder();
			var orderLineReal = orderLine;
			Check(orderOk && !Planted("place-no-take", KeepsOrder),
				$"PL2 the order the user saved for the built-in row carries over to its replacement, and moving the replacement keeps saving the row's key ({orderLineReal}) (plant: the replacement is put at the end, and the check fails)");

			var starLine = "";
			bool KeepsStar()
			{
				var (store, reg) = Fresh();
				var starred = reg.SetFavourite(FrameBuiltins.MemoryId, true);
				Add(store, PanelPkg(Mine, "1.0.0", null, ",\"replaces\":\"" + FrameBuiltins.MemoryId + "\""));
				reg.Reload();
				var keys = ShownKeys(reg, [mem]);
				starLine = $"{starred} {string.Join(",", keys)}";
				return reg.IsFavourite(FrameBuiltins.MemoryId) && keys.SequenceEqual([Me, H, Fi, Re, Sc]);
			}
			var starOk = KeepsStar();
			var starLineReal = starLine;
			Check(starOk && !Planted("place-no-star", KeepsStar),
				$"PL3 a star on the built-in row stays on its replacement, which leads with the favourites ({starLineReal}) (plant: the star is looked up under the replacement's own id, and the check fails)");

			var hideLine = "";
			bool KeepsHidden()
			{
				var (store, reg) = Fresh();
				Add(store, PanelPkg(Mine, "1.0.0", null, ",\"replaces\":\"" + FrameBuiltins.MemoryId + "\""));
				reg.Reload();
				var hid = reg.SetShown(FrameBuiltins.MemoryId, false);
				var keys = ShownKeys(reg, [mem]);
				var active = reg.Active(PluginKind.Panel).Select(p => p.Manifest.Id).ToList();
				hideLine = $"{hid} {string.Join(",", keys)}";
				return !keys.Contains(Me) && keys.SequenceEqual([H, Fi, Re, Sc]) && !active.Contains(Mine);
			}
			var hideOk = KeepsHidden();
			var hideLineReal = hideLine;
			Check(hideOk && !Planted("place-hidden-shows", KeepsHidden),
				$"PL4 hiding the built-in row hides its replacement too, and the replacement is not loaded while the row is hidden ({hideLineReal}) (plant: the hidden row's replacement is still shown, and the check fails)");

			var wantLine = "";
			bool StatesPlace()
			{
				var (store, reg) = Fresh();
				reg.MoveRow(FramePanelRows.Rows(reg, []), Sc, OrderStep.Top);
				var saved = reg.Order.ToList();
				var put = Add(store, Data(Near, "1.0.0", ",\"extensions\":{\"" + PanelPlacement.ExtensionKey + "\":{\"after\":\"" + FrameBuiltins.FilesId + "\"}}"));
				Add(store, Data(Plain, "1.0.0"));
				Add(store, Data("my.nowhere", "1.0.0", ",\"extensions\":{\"" + PanelPlacement.ExtensionKey + "\":{\"after\":\"no.such-row\"}}"));
				reg.Reload();
				LoadedPanel[] list = [near, plain, Panel("my.nowhere", "main", "Nowhere")];
				var natural = FramePanelRows.Natural(reg, list).Select(p => p.Key).ToList();
				var shown = ShownKeys(reg, list);
				wantLine = $"natural {string.Join(",", natural)}; under the saved order {string.Join(",", saved)}: {string.Join(",", shown)}";
				return put.Ok && natural.SequenceEqual([H, Fi, Near + ":main", Re, Me, Sc, Plain + ":main", "my.nowhere:main"])
					&& shown.SequenceEqual([Sc, H, Fi, Near + ":main", Re, Me, Plain + ":main", "my.nowhere:main"]);
			}
			var wantOk = StatesPlace();
			var wantLineReal = wantLine;
			Check(wantOk && !Planted("place-ignore-wanted", StatesPlace),
				$"PL5 a new panel can say where it wants to sit with extensions.{PanelPlacement.ExtensionKey} (after a row id); it sits there under an order the user saved before it came, and an unknown row puts it at the end ({wantLineReal}) (plant: the place is ignored, and the check fails)");

			var caps = PluginHost2.Capabilities(Desktop, true);
			var phone = PluginHost2.Capabilities(PluginApi.HeadAndroid, true);
			var (asks, _) = PluginManifest.Parse(Manifest("my.place-only", "1.0.0", "data", NoteFiles, ",\"extensions\":{\"" + PanelPlacement.ExtensionKey + "\":{\"after\":\"files\"}}"));
			var (bare, _) = PluginManifest.Parse(Manifest("my.place-only", "1.0.0", "data", NoteFiles));
			var oldHost = Planted("place-ignore-wanted", () =>
			{
				var (store, reg) = Fresh();
				var put = Add(store, Data(Near, "1.0.0", ",\"extensions\":{\"" + PanelPlacement.ExtensionKey + "\":{\"after\":\"" + FrameBuiltins.FilesId + "\"}}"));
				reg.Reload();
				return put.Ok && ShownKeys(reg, [near]).SequenceEqual([H, Fi, Re, Me, Sc, Near + ":main"]);
			});
			Check(caps.Has(PanelPlacement.Capability) && caps.Has(Caps.View) && caps.VersionOf("view") == Caps.View && phone.Has(PanelPlacement.Capability)
				&& asks is { Requires.Count: 0, Kind: PluginKind.Data } && bare is not null && asks.Id == bare.Id && asks.Permissions.Count == bare.Permissions.Count && oldHost
				&& PanelPlacement.Wanted(asks) is { After: "files" } && PanelPlacement.Wanted(bare) is null,
				$"PL6 view/1.1 is offered on desktop and phone beside view/1 (which stays the version reported for view); the place is an extensions key, so a package that states one needs no new capability, and a host that ignores the key installs it and puts the panel at the end ({string.Join(",", caps.Offered.Where(c => c.StartsWith("view", StringComparison.Ordinal)))})");

			var userLine = "";
			bool UserKeeps()
			{
				var (store, reg) = Fresh();
				var user = Add(store, PanelPkg(Mine, "1.0.0", null, ",\"replaces\":\"" + FrameBuiltins.MemoryId + "\""));
				var seeded = PluginSeeds.Seed(store, [new BundledAddon(Seed + "-2.0.0" + PluginStore.Extension, PanelPkg(Seed, "2.0.0", release, ",\"replaces\":\"" + FrameBuiltins.MemoryId + "\""))]);
				reg.Reload();
				var natural = FramePanelRows.Natural(reg, [mem, Panel(Seed, "main", "Seeded memory")]);
				var taken = natural.Where(p => p.Key == Me).ToList();
				var active = reg.Active(PluginKind.Panel).Select(p => p.Manifest.Id).ToList();
				userLine = $"{string.Join(" | ", seeded)}; {Me} is taken by {string.Join(",", taken.Select(t => t.Added?.PluginId))}; active {string.Join(",", active)}";
				return user.Ok && store.Newest().Any(p => p.Manifest.Id == Seed && p.Seeded) && taken.Count == 1 && taken[0].Added?.PluginId == Mine && active.Contains(Mine) && !active.Contains(Seed);
			}
			var userOk = UserKeeps();
			var userLineReal = userLine;
			Check(userOk && !Planted("seed-outranks-user", UserKeeps),
				$"PL7 D13: when the user installed their own replacement of a row and a signed bundled add-on replaces the same row, the user's replacement keeps running and takes the row's place ({userLineReal}) (plant: the seed outranks the user's, and the check fails)");

			var drawnLine = "";
			bool HostDrawn()
			{
				var (store, reg) = Fresh();
				var put = Add(store, PanelPkg(Mine, "1.0.0", null, ",\"replaces\":\"" + FrameBuiltins.MemoryId + "\""));
				reg.Reload();
				string Summary() => reg.Rows().First(r => r.Id == FrameBuiltins.MemoryId).Summary;
				var before = Summary();
				var slot = PluginSlots.Define<object>("proof.host-drawn", SlotTrust.Trusted);
				using (PluginSlots.Fill(new SlotOwner(Mine, "Memory next", "1.0.0", true, false, false, []), slot.Name, new object()))
				{
					var after = Summary();
					var offered = reg.IsBuiltinOffered(FrameBuiltins.MemoryId) && !reg.ReplacedOut(BuiltinPlugins.Find(FrameBuiltins.MemoryId)!);
					drawnLine = $"before the fill: {(before.Contains(PluginRegistry.PanelNotYetLive, StringComparison.Ordinal) ? "restart note" : "no note")}; filling {slot.Name}: {(after.Contains(PluginRegistry.PanelNotYetLive, StringComparison.Ordinal) ? "restart note" : "no note")}; the built-in row is {(offered ? "still drawn" : "replaced out")}";
					return put.Ok && before.Contains(PluginRegistry.PanelNotYetLive, StringComparison.Ordinal) && !after.Contains(PluginRegistry.PanelNotYetLive, StringComparison.Ordinal) && offered;
				}
			}
			var drawnOk = HostDrawn();
			var drawnLineReal = drawnLine;
			Check(drawnOk && !Planted("host-drawn-not-live", HostDrawn),
				$"PL8 a replacement of a panel row that registers no panel of its own but fills a host slot is drawn by the host in the row's own panel: the row stays offered and is not told to wait for a restart ({drawnLineReal}) (plant: the fill is not seen, the row says the built-in panel stays until a restart, and the check fails)");
		}
		finally
		{
			PluginSeeds.UseForTests(null);
			PluginSeeds.ProofReleaseKey = null;
		}
	}

	private static void Loader(string root, string? example)
	{
		var store = new PluginStore(root);
		var reg = new PluginRegistry(store, Desktop);
		Add(store, Data("my.stuck", "1.0.0"));
		reg.Reload();
		File.WriteAllText(Path.Combine(store.Root, PluginLoader.LoadingFile), "my.stuck");
		var guard = new PluginLoader(reg, new PluginHostServices());
		guard.LoadAll();
		var stuck = reg.Rows().Single(r => r.Id == "my.stuck");
		Check(!stuck.Enabled && stuck.Summary.Contains("Turned off", StringComparison.Ordinal) && !File.Exists(Path.Combine(store.Root, PluginLoader.LoadingFile)) && guard.Log.Any(l => l.Contains("my.stuck", StringComparison.Ordinal)),
			"L1 a plug-in that stopped the host while it loaded is turned off at the next start, and says so");
		reg.SetShown("my.stuck", true);
		Check(reg.Rows().Single(r => r.Id == "my.stuck").Enabled, "L2 showing it again switches it back on");
		var fake = new[] { ("Fake.dll", Encoding.UTF8.GetBytes("not an assembly")) };
		var broken = Add(store, Package(Manifest("my.broken", "1.0.0", "panel", fake, ",\"assembly\":\"Fake.dll\""), fake));
		reg.Reload();
		var loader = new PluginLoader(reg, new PluginHostServices());
		loader.LoadAll();
		Check(broken.Ok && loader.Panels.Count == 0 && loader.Log.Any(l => l.Contains("did not load and was skipped", StringComparison.Ordinal)), $"L3 a panel plug-in whose assembly does not load is skipped with a reason and the frame goes on ({loader.Log.LastOrDefault()})");
		if (example is null)
		{
			Console.WriteLine("SKIP L4-L6 need --example <hello-panel package> (./build.sh proof passes it)");
			return;
		}
		var real = new PluginRegistry(new PluginStore(Path.Combine(root, "real")), Desktop);
		var added = real.InstallFile(example);
		var asked = 0;
		var host = new PluginLoader(real, new PluginHostServices
		{
			Game = () => new PluginGame("file", "sample.bin", ""),
			ReadMemory = (address, length) =>
			{
				asked++;
				return Task.FromResult<byte[]?>(address == 0 && length == 4 ? [1, 2, 3, 4] : null);
			},
		});
		host.LoadAll();
		Check(added.Ok && host.Panels.Count == 1 && host.Panels[0] is { PluginId: "example.hello-panel", Spec.Id: "hello", Spec.Title: "Hello plug-in" } && host.AutoModes.Count == 0,
			$"L4 the packed hello-panel example installs from its file and registers its one panel ({added.Message})");
		Check(host.Log.Any(l => l.Contains("registered on desktop, frame 1.0.6, API 2", StringComparison.Ordinal)) && host.Log.Any(l => l.EndsWith("1.0.0: loaded", StringComparison.Ordinal))
			&& Directory.Exists(Path.Combine(real.Store.Root, "data", "example.hello-panel")),
			$"L5 the example saw the head, the frame version and the API version through the SDK, and got its own data folder ({string.Join(" | ", host.Log)})");
		var rows = FramePanelRows.Rows(real, host.Panels);
		Check(rows.Count == 6 && rows[5] is { Key: "example.hello-panel:hello", PluginId: "example.hello-panel", Shown: true } && asked == 0,
			"L6 its panel is the sixth tab, after the five built-in tools, and nothing was read from the host before the panel asked");
	}

	private static void Hex(string root)
	{
		Directory.CreateDirectory(root);
		var file = Path.Combine(root, "sample.bin");
		var bytes = Enumerable.Range(0, 300).Select(i => (byte) i).ToArray();
		File.WriteAllBytes(file, bytes);
		using var session = new HexSession(HexSession.NewWorkFolder(Path.Combine(root, "work")));
		var opened = session.Open(file);
		var rows = session.Rows(2);
		Check(session.Document is not null && session.Length == 300 && rows.Count == 2 && rows[0].Offset == 0 && rows[0].Bytes.SequenceEqual(bytes.Take(16)) && rows[1].Offset == 16,
			$"H1 the Hex Editor opens any file and shows its bytes in rows of 16 ({opened})");
		session.Document!.Overwrite(0, [0xAA, 0xBB]);
		var dirty = session.Dirty;
		var untouched = File.ReadAllBytes(file).SequenceEqual(bytes);
		var saved = session.Save();
		var now = File.ReadAllBytes(file);
		Check(dirty && untouched && now[0] == 0xAA && now[1] == 0xBB && now.Skip(2).SequenceEqual(bytes.Skip(2)) && !session.Dirty, $"H2 an edit stays in the working copy until Save, and Save writes exactly the edit ({saved})");
		Check(File.Exists(file + ".bak") && File.ReadAllBytes(file + ".bak").SequenceEqual(bytes), "H3 the first Save keeps the original beside the file as .bak");
	}

	private static bool Planted(Action on, Action off, Func<bool> check)
	{
		on();
		try
		{
			return check();
		}
		finally
		{
			off();
		}
	}

	private static bool Planted(string plant, Func<bool> check) =>
		Planted(() => PluginHost2.ProofPlant = plant, () => PluginHost2.ProofPlant = "", check);

	private sealed class TickCore : ICoreAccess
	{
		private EventHandler<long>? tick;
		public bool Ticking => tick is not null;
		public void Fire(long frame) => tick?.Invoke(this, frame);
		public string System => "file";
		public IViewHook View => null!;
		public IInputHook Input => null!;
		public IMemoryHook Memory => null!;
		public ISavesHook Saves => null!;
		public IDebugHook Debug => null!;
		public IVideoTap? Video => null;
		public event EventHandler<PluginGame>? GameLoaded { add { } remove { } }
		public event EventHandler? StateLoaded { add { } remove { } }
		public event EventHandler? Reset { add { } remove { } }
		public event EventHandler<long>? FrameTick { add => tick += value; remove => tick -= value; }
	}

	private static void KitSeams(string root)
	{
		string[] rids = ["linux-x64", "linux-arm64", "win-x64", "osx-arm64", "osx-x64"];
		var downloads = rids.Select(GhidraBridge.JavaFor).Append(GhidraBridge.Ghidra).ToList();
		Check(downloads.All(d => d is { Sha256.Length: 64, Bytes: > 0 } && d.Url.Scheme == "https" && !d.Url.AbsoluteUri.Contains("latest", StringComparison.OrdinalIgnoreCase)),
			$"R1 the Ghidra download and the Java runtime download for each of {rids.Length} systems name a fixed release with its size and SHA-256, never a 'latest' link ({string.Join(", ", downloads.Select(d => d?.Url.Host + " " + d?.Bytes))})");

		var home = Path.Combine(root, "home");
		var plan = GhidraBridge.PlanWithJava(home, "linux-x64");
		Check(plan.Folder == Path.Combine(home, HostInfo.DataFolderName, "tools") && GhidraBridge.SearchFolders(home).Where(f => f.StartsWith(home + Path.DirectorySeparatorChar + ".", StringComparison.Ordinal)).All(f => f.StartsWith(Path.Combine(home, HostInfo.DataFolderName), StringComparison.Ordinal)),
			$"R2 Ghidra and Java go into the host's own data folder ({plan.Folder})");

		bool Refuses()
		{
			var fetched = 0;
			var unpinned = new GhidraInstallPlan([new GhidraDownload("Java (unpinned)", new Uri("https://example.invalid/latest.tar.gz"), 10, "")], Path.Combine(root, "dl"));
			try
			{
				Wait(GhidraBridge.InstallAsync(unpinned, true, (u, c) => { fetched++; return Task.FromResult<Stream>(new MemoryStream(new byte[10])); }, null, CancellationToken.None));
			}
			catch (Exception ex) when (ex is InvalidDataException or IOException)
			{
			}
			return fetched == 0;
		}
		var refuses = Refuses();
		var refusesPlanted = Planted(() => GhidraBridge.ProofSkipPin = true, () => GhidraBridge.ProofSkipPin = false, Refuses);
		Check(refuses && !refusesPlanted, "R3 a download with no pinned SHA-256 is refused before anything is fetched (plant: the pin check skipped, and the check fails)");

		(long Read, bool Stopped, bool Left) Capped()
		{
			var body = new CountingStream(1_000_000);
			var pinned = new GhidraInstallPlan([new GhidraDownload("Java (pinned)", new Uri("https://example.invalid/java.tar.gz"), 4096, new string('0', 64))], Path.Combine(root, "dl-cap"));
			var stopped = false;
			try
			{
				Wait(GhidraBridge.InstallAsync(pinned, true, (u, c) => Task.FromResult<Stream>(body), null, CancellationToken.None));
			}
			catch (InvalidDataException ex)
			{
				stopped = ex.Message.Contains("longer than its pinned", StringComparison.Ordinal);
			}
			return (body.Served, stopped, Directory.Exists(pinned.Folder) && Directory.EnumerateFileSystemEntries(pinned.Folder).Any());
		}
		var capped = Capped();
		var cappedPlanted = Planted(() => GhidraBridge.ProofNoByteCap = true, () => GhidraBridge.ProofNoByteCap = false, () => { var c = Capped(); return c.Stopped && c.Read <= 4097; });
		Check(capped.Stopped && capped.Read <= 4097 && !capped.Left && !cappedPlanted,
			$"R3b a download stops at its pinned byte count: a server that sends 1,000,000 bytes for a 4,096-byte pin is read for {capped.Read:N0} bytes, refused, and leaves nothing behind (plant: no byte cap, and the check fails)");

		var ips = IpsPatch.Inspect("PATCHEOF"u8);
		var ips32 = IpsPatch.Inspect("IPS32EEOF"u8);
		Check(ips.Warnings.Any(w => w.EndsWith($"the right {HostInfo.SourceNoun}.", StringComparison.Ordinal)) && ips32.Warnings.Contains(HostInfo.Ips32Note)
			&& HostInfo.DeclaredImageSize(new byte[0x200]) is null,
			$"P1 the patch decoders name what they patch through the host ('{HostInfo.SourceNoun}'), and the host decides which image headers declare a size");
	}

	private static (string Path, byte[] Bytes)[] SignedFiles(string manifest, (string Path, byte[] Bytes)[] files, ECDsa? key) =>
		key is null ? files : [.. files, (PluginSignature.FileName, Encoding.UTF8.GetBytes(PluginSignature.Sign(Encoding.UTF8.GetBytes(manifest), key)))];

	private static string Two(string manifest) => manifest.Replace("\"schema\":\"is2l-plugin/1\"", "\"schema\":\"is2l-plugin/2\",\"api\":2", StringComparison.Ordinal);

	private static byte[] Pkg(string id, string version, ECDsa? key = null, string extra = "", bool two = false)
	{
		var text = Manifest(id, version, "data", NoteFiles, extra);
		if (two)
			text = Two(text);
		return Package(text, SignedFiles(text, NoteFiles, key));
	}

	private static BundledAddon Bundle(string id, string version, ECDsa? key = null, string extra = "", bool two = false) =>
		new(id + "-" + version + PluginStore.Extension, Pkg(id, version, key, extra, two));

	private static void Seeds(string root)
	{
		using var release = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using var stranger = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		BuiltinPlugins.UseForTests([.. FrameBuiltins.Rows, BuiltinPlugins.Content("content.sample", "Sample content", "A sample content row.")]);
		PluginSeeds.ProofReleaseKey = PluginSignature.KeyId(release.ExportSubjectPublicKeyInfo());
		var n = 0;
		PluginStore Fresh()
		{
			PluginSeeds.UseForTests(null);
			var store = new PluginStore(Path.Combine(root, "s" + ++n));
			File.WriteAllText(Path.Combine(store.Root, PluginSignature.TrustFile), "Release " + Convert.ToBase64String(release.ExportSubjectPublicKeyInfo()) + "\n");
			return store;
		}
		string Active(PluginStore store, string id) => store.Newest().FirstOrDefault(p => string.Equals(p.Manifest.Id, id, StringComparison.OrdinalIgnoreCase))?.Manifest.Version ?? "none";
		const string Seeded = "example.seeded";
		try
		{
			string firstLine = "";
			bool FirstStart()
			{
				var store = Fresh();
				var lines = PluginSeeds.Seed(store, [Bundle(Seeded, "1.0.0")]);
				firstLine = string.Join(" | ", lines);
				var reg = new PluginRegistry(store, Desktop);
				var row = reg.Rows().FirstOrDefault(r => r.Id == Seeded);
				var removed = store.Remove(Seeded);
				return row is { Group: PluginSeeds.Group, Source: "bundled, v1.0.0, updatable", CanRemove: false, Installed.Seeded: true } && !removed.Ok && Active(store, Seeded) == "1.0.0";
			}
			var firstStartOk = FirstStart();
			var firstLineReal = firstLine;
			Check(firstStartOk && !Planted("seed-skip", FirstStart),
				$"B1 first start: a bundled add-on is copied into the store, listed under {PluginSeeds.Group} as \"bundled, v1.0.0, updatable\", and cannot be removed, only hidden or updated ({firstLineReal}) (plant: no seeding, and the check fails)");

			string upLine = "";
			bool Upgrade()
			{
				var store = Fresh();
				var keep = Add(store, Data("my.keep", "1.0.0"));
				PluginSeeds.Seed(store, [Bundle(Seeded, "1.0.0")]);
				var lines = PluginSeeds.Seed(store, [Bundle(Seeded, "1.1.0")]);
				upLine = string.Join(" | ", lines);
				var versions = store.Installed().Where(p => p.Manifest.Id == Seeded).Select(p => p.Manifest.Version).Order(StringComparer.Ordinal).ToList();
				return keep.Ok && Active(store, Seeded) == "1.1.0" && versions.SequenceEqual(["1.1.0"]) && Active(store, "my.keep") == "1.0.0"
					&& store.Newest().Single(p => p.Manifest.Id == Seeded).Seeded;
			}
			var upgradeOk = Upgrade();
			var upLineReal = upLine;
			Check(upgradeOk && !Planted("seed-no-upgrade", Upgrade),
				$"B2 an app with a newer bundled version installs it over the earlier seed, removes the earlier seed and leaves other plug-ins alone ({upLineReal}) (plant: no upgrade over a seed, and the check fails)");

			string belowLine = "";
			bool Below()
			{
				var store = Fresh();
				PluginSeeds.Seed(store, [Bundle(Seeded, "1.1.0")]);
				var lowerWithSeed = Add(store, Pkg(Seeded, "1.0.5"));
				Directory.Delete(store.Installed().Single(p => p.Manifest.Id == Seeded).Folder, true);
				var lower = Add(store, Pkg(Seeded, "1.0.5"));
				belowLine = lower.Message;
				var higher = Add(store, Pkg(Seeded, "1.2.0"));
				return !lowerWithSeed.Ok && !lower.Ok && lower.Message.Contains("comes with the app", StringComparison.Ordinal) && higher.Ok && Active(store, Seeded) == "1.2.0";
			}
			var belowOk = Below();
			var belowLineReal = belowLine;
			Check(belowOk && !Planted("seed-below-open", Below),
				$"B3 a version below the bundled one is refused even when the seed's folder is gone, and a higher one installs ({belowLineReal}) (plant: versions below the seed allowed, and the check fails)");

			string tamperLine = "";
			bool Tampered()
			{
				var store = Fresh();
				PluginSeeds.Seed(store, [Bundle(Seeded, "1.0.0")]);
				var folder = store.Installed().Single(p => p.Manifest.Id == Seeded).Folder;
				var file = Path.Combine(folder, "notes", "sample.json");
				File.WriteAllText(file, "{\"note\":\"changed by someone\"}");
				File.WriteAllText(Path.Combine(folder, "extra.dll"), "planted");
				var lines = PluginSeeds.Seed(store, [Bundle(Seeded, "1.0.0")]);
				tamperLine = string.Join(" | ", lines);
				var again = store.Installed().Single(p => p.Manifest.Id == Seeded);
				return File.ReadAllBytes(Path.Combine(again.Folder, "notes", "sample.json")).AsSpan().SequenceEqual(Note) && !File.Exists(Path.Combine(again.Folder, "extra.dll")) && again.Seeded
					&& tamperLine.Contains("copied again", StringComparison.Ordinal);
			}
			var tamperedOk = Tampered();
			var tamperLineReal = tamperLine;
			Check(tamperedOk && !Planted("seed-trust-folder", Tampered),
				$"B4 a seed whose files no longer match the copy inside the app is copied again at the next start ({tamperLineReal}) (plant: the folder is trusted as it is, and the check fails)");

			string refusedLine = "";
			bool RefusalKeepsOld()
			{
				var store = Fresh();
				PluginSeeds.Seed(store, [Bundle(Seeded, "1.0.0")]);
				var text = Manifest(Seeded, "1.1.0", "data", NoteFiles);
				var broken = new BundledAddon("broken" + PluginStore.Extension, Package(text, [("notes/sample.json", Encoding.UTF8.GetBytes("{\"note\":\"not what plugin.json lists\"}"))]));
				var lines = PluginSeeds.Seed(store, [broken]);
				refusedLine = string.Join(" | ", lines);
				var active = store.Newest().FirstOrDefault(p => p.Manifest.Id == Seeded);
				return active is { Manifest.Version: "1.0.0" } && File.Exists(Path.Combine(active.Folder, "notes", "sample.json")) && refusedLine.Contains("stays in use", StringComparison.Ordinal);
			}
			var refusalKeepsOldOk = RefusalKeepsOld();
			var refusedLineReal = refusedLine;
			Check(refusalKeepsOldOk && !Planted("seed-remove-first", RefusalKeepsOld),
				$"B5 when a newer bundled version is refused, the installed version stays active and whole ({refusedLineReal}) (plant: the old version is removed before the new one installs, and the check fails)");

			string keptLine = "";
			bool NothingLost()
			{
				var store = Fresh();
				var reg = new PluginRegistry(store, Desktop);
				var mine = Add(store, Data("my.keep", "1.0.0"));
				var mineNewer = Add(store, Pkg(Seeded, "2.0.0"));
				reg.Reload();
				reg.SetFavourite("my.keep", true);
				reg.SetShown(FrameBuiltins.HexId, false);
				var state = File.ReadAllText(Path.Combine(store.Root, PluginStore.StateFile));
				var lines = PluginSeeds.Seed(store, [Bundle(Seeded, "1.0.0")]);
				keptLine = string.Join(" | ", lines);
				return mine.Ok && mineNewer.Ok && Active(store, "my.keep") == "1.0.0" && Active(store, Seeded) == "2.0.0" && !store.Newest().Single(p => p.Manifest.Id == Seeded).Seeded
					&& File.ReadAllText(Path.Combine(store.Root, PluginStore.StateFile)) == state;
			}
			var nothingLostOk = NothingLost();
			var keptLineReal = keptLine;
			Check(nothingLostOk && !Planted("seed-over-newer", NothingLost),
				$"B6 seeding never loses a user's plug-ins: other plug-ins, a newer version the user installed, favourites and hidden rows all stay ({keptLineReal}) (plant: the seed is put over a newer version, and the check fails)");

			string outrankLine = "";
			bool UserOutranks()
			{
				var store = Fresh();
				var reg = new PluginRegistry(store, Desktop);
				var mine = Add(store, Pkg("my.content", "1.0.0", null, ",\"replaces\":\"content.sample\""));
				var lines = PluginSeeds.Seed(store, [Bundle("example.content-seed", "3.0.0", release, ",\"replaces\":\"content.sample\"")]);
				reg.Reload();
				var row = reg.Rows().Single(r => r.Id == "content.sample");
				outrankLine = $"{string.Join(" | ", lines)}; content.sample is {row.Source} {row.Version}";
				var active = reg.Active(PluginKind.Data).Select(p => p.Manifest.Id).ToList();
				return mine.Ok && store.Newest().Any(p => p.Manifest.Id == "example.content-seed" && p.Seeded && p.Signature.Trusted)
					&& row is { Source: PluginRow.SourceReplaced, Version: "1.0.0" } && active.Contains("my.content") && !active.Contains("example.content-seed");
			}
			var userOutranksOk = UserOutranks();
			var outrankLineReal = outrankLine;
			Check(userOutranksOk && !Planted("seed-outranks-user", UserOutranks),
				$"B7 a replacement the user installed keeps running when a signed bundled add-on replaces the same row ({outrankLineReal}) (plant: the seed outranks the user's replacement, and the check fails)");

			string besideLine = "";
			bool Beside()
			{
				var store = Fresh();
				PluginSeeds.Seed(store, [Bundle("example.content-seed", "3.0.0", release, ",\"replaces\":\"content.sample\"")]);
				var mine = Add(store, Pkg("my.content", "1.0.0", null, ",\"replaces\":\"content.sample\""));
				besideLine = mine.Message;
				var reg = new PluginRegistry(store, Desktop);
				return mine.Ok && reg.Active(PluginKind.Data).Any(p => p.Manifest.Id == "my.content");
			}
			var besideOk = Beside();
			var besideLineReal = besideLine;
			Check(besideOk && !Planted("seed-rival-refused", Beside),
				$"B8 a user's own replacement installs next to a signed bundled add-on for the same row, and runs ({besideLineReal}) (plant: the seed counts as a signed rival, and the check fails)");

			string onlyLine = "";
			bool OnlySignedExempt()
			{
				var store = Fresh();
				var on = store.SetOnlySigned(true);
				var lines = PluginSeeds.Seed(store, [Bundle(Seeded, "1.0.0")]);
				var user = Add(store, Data("my.unsigned", "1.0.0"));
				onlyLine = $"{string.Join(" | ", lines)}; {user.Message}";
				return store.OnlySigned && Active(store, Seeded) == "1.0.0" && !user.Ok;
			}
			var onlySignedExemptOk = OnlySignedExempt();
			var onlyLineReal = onlyLine;
			Check(onlySignedExemptOk && !Planted("seed-only-signed", OnlySignedExempt),
				$"B9 with only signed plug-ins allowed, an unsigned bundled add-on is still installed and an unsigned user package is still refused ({onlyLineReal}) (plant: seeds held to the only-signed rule, and the check fails)");

			bool Consent()
			{
				var store = Fresh();
				const string perms = ",\"permissions\":[\"documents.read\"]";
				PluginSeeds.Seed(store, [Bundle("example.seed-reads", "1.0.0", null, perms, true)]);
				var consent = new PluginConsent(store.Root);
				var seeded = store.Newest().Single(p => p.Manifest.Id == "example.seed-reads").Manifest;
				var stranger2 = PluginManifest.Parse(Two(Manifest("my.reads", "1.0.0", "data", NoteFiles, perms))).Manifest!;
				var moreAsked = PluginManifest.Parse(Two(Manifest("example.seed-reads", "1.0.0", "data", NoteFiles, ",\"permissions\":[\"documents.read\",\"documents.write\"]"))).Manifest!;
				return PluginConsent.NeedsConsent(seeded) && consent.Approved(seeded) && consent.Granted(seeded).Contains(Isleep2late.Plugins.Permissions.DocumentsRead)
					&& !consent.Approved(stranger2) && !consent.Approved(moreAsked) && !File.Exists(Path.Combine(store.Root, PluginConsent.FileName));
			}
			Check(Consent() && !Planted("seed-consent-asked", Consent),
				"B10 a bundled add-on's permissions are granted without a prompt; the same permissions from another package, or more permissions under the seed's id, still ask (plant: seeds ask too, and the check fails)");

			string reservedLine = "";
			bool Reserved()
			{
				var store = Fresh();
				var unsigned = Add(store, Pkg("is2l.sample", "1.0.0"));
				var unknown = Add(store, Pkg("is2l.sample", "1.0.0", stranger));
				var released = Add(store, Pkg("is2l.sample", "1.0.0", release));
				var notReserved = Add(store, Pkg("my.is2l-fan", "1.0.0", stranger));
				reservedLine = $"{unsigned.Message} | {unknown.Message}";
				return !unsigned.Ok && !unknown.Ok && unknown.Message.Contains("release key", StringComparison.Ordinal) && released.Ok && notReserved.Ok;
			}
			var reservedOk = Reserved();
			var reservedLineReal = reservedLine;
			Check(reservedOk && !Planted("seed-reserved-open", Reserved),
				$"B11 ids that start with {PluginSeeds.ReservedPrefix} accept only packages signed with the release key: unsigned and unknown-key packages are refused ({reservedLineReal}) (plant: the prefix not reserved, and the check fails)");

			string takeoverLine = "";
			(bool Ok, string Line) Takeover()
			{
				var store = Fresh();
				PluginSeeds.Seed(store, [Bundle("is2l.frames-sample", "1.0.0")]);
				var first = Add(store, Pkg("is2l.frames-sample", "1.0.1", stranger));
				var update = Add(store, Pkg("is2l.frames-sample", "1.0.1", release));
				var afterUpdate = Active(store, "is2l.frames-sample");
				var reseed = PluginSeeds.Seed(store, [Bundle("is2l.frames-sample", "1.0.2")]);
				var afterSeed = Active(store, "is2l.frames-sample");
				var later = Add(store, Pkg("is2l.frames-sample", "1.0.3", other));
				return (!first.Ok && update.Ok && afterUpdate == "1.0.1" && afterSeed == "1.0.2" && !later.Ok,
					$"{first.Message} | update {afterUpdate} | {string.Join(" | ", reseed)} | {later.Message}");
			}
			var takeover = Takeover();
			takeoverLine = takeover.Line;
			Check(takeover.Ok && !Planted("seed-reserved-open", () => Takeover().Ok),
				$"B12 an unsigned bundled {PluginSeeds.ReservedPrefix}* add-on cannot be taken over by the first key that signs an update; the release key's update installs ({takeoverLine}) (plant: the prefix not reserved, and the check fails)");
			Check(takeover.Ok && !Planted("seed-same-key", () => Takeover().Ok),
				"B13 a newer bundled version goes in over a release-signed update of the same add-on: the app's own copy is not held to the same-key rule (plant: seeds held to the same-key rule, and the check fails)");

			string sameKeyLine = "";
			bool SameKeyWins()
			{
				var store = Fresh();
				PluginSeeds.Seed(store, [Bundle(Seeded, "1.0.0")]);
				var a = Add(store, Pkg(Seeded, "1.1.0", stranger));
				var b = Add(store, Pkg(Seeded, "1.2.0", other));
				var c = Add(store, Pkg(Seeded, "1.2.0", stranger));
				sameKeyLine = $"{b.Message}";
				return a.Ok && !b.Ok && c.Ok && Active(store, Seeded) == "1.2.0";
			}
			var sameKeyWinsOk = SameKeyWins();
			var sameKeyLineReal = sameKeyLine;
			Check(sameKeyWinsOk && !Planted(() => PluginStore.ProofSameKeyTrustedOnly = true, () => PluginStore.ProofSameKeyTrustedOnly = false, SameKeyWins),
				$"B14 outside the reserved prefix the same-key rule holds over a seed: an update signed by a key the app does not know installs, and then only that key may update it ({sameKeyLineReal}) (plant: only trusted keys pin, and the check fails)");

			string removeLine = "";
			bool RemoveUpdate()
			{
				var store = Fresh();
				PluginSeeds.Seed(store, [Bundle(Seeded, "1.0.0")]);
				Add(store, Pkg(Seeded, "1.5.0"));
				var reg = new PluginRegistry(store, Desktop);
				var row = reg.Rows().Single(r => r.Id == Seeded);
				var gone = store.Remove(Seeded);
				removeLine = $"{row.Source}; {gone.Message}";
				return row is { CanRemove: true, Source: "bundled v1.0.0, updated to v1.5.0" } && gone.Ok && Active(store, Seeded) == "1.0.0" && store.Newest().Single(p => p.Manifest.Id == Seeded).Seeded;
			}
			Check(RemoveUpdate(), $"B15 removing an update of a bundled add-on removes only the update and the bundled version is used again ({removeLine})");

			string asideLine = "";
			bool SameVersionKept()
			{
				var store = Fresh();
				var mine = Add(store, Pkg(Seeded, "1.0.0", null, ",\"summary\":\"my own build\""));
				var mineSha = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(store.Installed().Single(p => p.Manifest.Id == Seeded).Folder, PluginManifest.FileName))));
				var lines = PluginSeeds.Seed(store, [Bundle(Seeded, "1.0.0")]);
				var listed = PluginSetAside.List(store);
				var entry = listed.SingleOrDefault(e => e.Id == Seeded);
				var kept = entry is not null && File.Exists(Path.Combine(entry.Folder, PluginManifest.FileName))
					&& Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(entry.Folder, PluginManifest.FileName)))) == mineSha;
				var seededNow = store.Newest().Single(p => p.Manifest.Id == Seeded).Seeded;
				var restored = entry is null ? (false, "nothing listed") : PluginSetAside.Restore(store, entry.Key);
				var again = PluginSeeds.Seed(store, [Bundle(Seeded, "1.0.0")]);
				var active = store.Newest().Single(p => p.Manifest.Id == Seeded);
				var activeSha = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(active.Folder, PluginManifest.FileName))));
				asideLine = $"{string.Join(" | ", lines)}; listed: {(entry is null ? "none" : PluginSetAside.Line(entry))}; restore: {restored.Item2}; next start: {string.Join(" | ", again)}";
				return mine.Ok && kept && seededNow && restored.Item1 && !active.Seeded && activeSha == mineSha && PluginSetAside.List(store).Count == 0
					&& again.Any(l => l.Contains("your own copy", StringComparison.Ordinal));
			}
			var sameVersionKeptOk = SameVersionKept();
			var asideLineReal = asideLine;
			Check(sameVersionKeptOk && !Planted("seed-deletes-user-copy", SameVersionKept),
				$"B16 a package the user installed with the id and version of a new bundled add-on but other bytes is set aside, not deleted: it is listed under {PluginSetAside.Group}, Restore puts it back in place of the bundled copy, and the next start leaves it in use ({asideLineReal}) (plant: the user's copy is deleted, and the check fails)");

			bool ConsentBytes()
			{
				var store = Fresh();
				const string perms = ",\"permissions\":[\"documents.read\"]";
				PluginSeeds.Seed(store, [Bundle("example.seed-reads", "1.0.0", null, perms, true)]);
				var consent = new PluginConsent(store.Root);
				var seeded = store.Newest().Single(p => p.Manifest.Id == "example.seed-reads").Manifest;
				var lookalike = PluginManifest.Parse(Two(Manifest("example.seed-reads", "1.0.0", "data", NoteFiles, perms + ",\"summary\":\"other bytes\""))).Manifest!;
				return consent.Approved(seeded) && lookalike.Permissions.SequenceEqual(seeded.Permissions) && lookalike.TextSha256 != seeded.TextSha256 && !consent.Approved(lookalike);
			}
			Check(ConsentBytes() && !Planted("seed-consent-any-bytes", ConsentBytes),
				"B17 the pre-granted consent of a bundled add-on is bound to the SHA-256 of its plugin.json: a package with the same id, version and permissions but other manifest bytes still asks (plant: any bytes with the seed's id, version and permissions, and the check fails)");

			string testKeyLine = "";
			bool TestKeyTrust()
			{
				using var test = ECDsa.Create(ECCurve.NamedCurves.nistP256);
				var release0 = PluginSeeds.ProofReleaseKey;
				try
				{
					var store = Fresh();
					PluginSeeds.Seed(store, [Bundle("is2l.frames-sample", "1.0.0")]);
					var before = Add(store, Pkg("is2l.frames-sample", "1.0.1", test));
					PluginSignature.TestKey = PluginSignature.ParseTrustLine("Test release key " + Convert.ToBase64String(test.ExportSubjectPublicKeyInfo()));
					PluginSeeds.ProofReleaseKey = PluginSignature.TestKey?.Id;
					var strangerTry = Add(store, Pkg("is2l.frames-sample", "1.0.1", stranger));
					var unsignedTry = Add(store, Pkg("is2l.frames-sample", "1.0.1"));
					var during = Add(store, Pkg("is2l.frames-sample", "1.0.1", test));
					var active = Active(store, "is2l.frames-sample");
					var trustedOn = store.Newest().Single(p => p.Manifest.Id == "is2l.frames-sample").Signature.Trusted;
					PluginSignature.TestKey = null;
					PluginSeeds.ProofReleaseKey = release0;
					var trustedOff = store.Newest().Single(p => p.Manifest.Id == "is2l.frames-sample").Signature.Trusted;
					var offTry = Add(Fresh(), Pkg("is2l.frames-sample", "1.0.1", test));
					testKeyLine = $"{before.Message} | {strangerTry.Message} | {unsignedTry.Message} | {during.Message}";
					return !before.Ok && !strangerTry.Ok && !unsignedTry.Ok && during.Ok && active == "1.0.1" && trustedOn && !trustedOff && !offTry.Ok;
				}
				finally
				{
					PluginSignature.TestKey = null;
					PluginSeeds.ProofReleaseKey = release0;
				}
			}
			var testKeyOk = TestKeyTrust();
			Check(testKeyOk && PluginSignature.TestKey is null && !Planted("test-key-ignored", TestKeyTrust),
				$"B18 a test release key set by a test build trusts its key as the release key for {PluginSeeds.ReservedPrefix}* updates while it is set: before it is set, and for another key or no signature while it is set, the update is refused; once it is cleared the installed update is no longer trusted and the key is refused again ({testKeyLine}) (plant: the test key ignored, and the check fails)");

			string untrustedLine = "";
			bool UntrustedUpdateSetAside()
			{
				using var test = ECDsa.Create(ECCurve.NamedCurves.nistP256);
				var release0 = PluginSeeds.ProofReleaseKey;
				const string id = "is2l.frames-sample";
				try
				{
					var store = Fresh();
					PluginSeeds.Seed(store, [Bundle(id, "1.0.0")]);
					PluginSignature.TestKey = PluginSignature.ParseTrustLine("Test release key " + Convert.ToBase64String(test.ExportSubjectPublicKeyInfo()));
					PluginSeeds.ProofReleaseKey = PluginSignature.TestKey?.Id;
					var during = Add(store, Pkg(id, "1.0.1", test));
					var testText = store.Newest().Single(p => p.Manifest.Id == id).Signature.Text;
					var testStart = PluginSeeds.Seed(store, [Bundle(id, "1.0.0")]);
					var activeInTest = Active(store, id);
					PluginSignature.TestKey = null;
					PluginSeeds.ProofReleaseKey = release0;
					var lines = PluginSeeds.Seed(store, [Bundle(id, "1.0.0")]);
					var active = store.Newest().Single(p => p.Manifest.Id == id);
					var aside = PluginSetAside.List(store);
					var again = PluginSeeds.Seed(store, [Bundle(id, "1.0.0")]);
					var store2 = Fresh();
					PluginSeeds.Seed(store2, [Bundle(id, "1.0.0")]);
					var signed = Add(store2, Pkg(id, "1.0.1", release));
					var lines2 = PluginSeeds.Seed(store2, [Bundle(id, "1.0.0")]);
					var active2 = Active(store2, id);
					untrustedLine = $"test build: {during.Message} | {testText} | {string.Join(" | ", testStart)}; release build: {string.Join(" | ", lines)}; listed: {(aside.Count == 1 ? PluginSetAside.Line(aside[0]) : aside.Count + " entries")}; next start: {string.Join(" | ", again)}; release-signed 1.0.1: {string.Join(" | ", lines2)}";
					return during.Ok && activeInTest == "1.0.1" && testText.Contains(PluginSignature.TestKeyNote, StringComparison.Ordinal) && !testText.Contains("trusted by you", StringComparison.Ordinal)
						&& active.Manifest.Version == "1.0.0" && active.Seeded && store.Installed().Count(p => p.Manifest.Id == id) == 1
						&& aside.Count == 1 && aside[0].Kind == PluginSetAside.KindUntrustedUpdate && aside[0].Version == "1.0.1" && aside[0].Reason.Contains("does not trust", StringComparison.Ordinal)
						&& lines.Any(l => l.Contains("set aside", StringComparison.Ordinal)) && again.All(l => !l.Contains("set aside", StringComparison.Ordinal))
						&& signed.Ok && active2 == "1.0.1" && PluginSetAside.List(store2).Count == 0;
				}
				finally
				{
					PluginSignature.TestKey = null;
					PluginSeeds.ProofReleaseKey = release0;
				}
			}
			var untrustedOk = UntrustedUpdateSetAside();
			var untrustedLineReal = untrustedLine;
			Check(untrustedOk && PluginSignature.TestKey is null && !Planted("seed-untrusted-update-wins", UntrustedUpdateSetAside),
				$"B19 an update of a bundled {PluginSeeds.ReservedPrefix}* add-on that the running build does not trust never outranks the bundled copy: a test build installs a test-key 1.0.1 (its row says it is a test build's test key, not \"trusted by you\") and keeps it, a release build on the same store sets it aside with its reason and uses the bundled 1.0.0, and a 1.0.1 signed with the release key still outranks the bundled copy ({untrustedLineReal}) (plant: the untrusted update keeps winning, and the check fails)");
		}
		finally
		{
			BuiltinPlugins.UseForTests(null);
			PluginSeeds.UseForTests(null);
			PluginSeeds.ProofReleaseKey = null;
			PluginSignature.TestKey = null;
		}
	}

	private static void HostContractSection(string root, string? probe)
	{
		var caps = PluginHost2.Capabilities(Desktop, true);
		var asks = PluginManifest.Parse(Two(Manifest("my.host-user", "1.0.0", "data", NoteFiles, ",\"requires\":{\"capabilities\":[\"host/1\"]}"))).Manifest!;
		var plain = PluginManifest.Parse(Two(Manifest("my.plain", "1.0.0", "data", NoteFiles))).Manifest!;
		Check(caps.Has(Is2l.Host.HostContract.Capability) && PluginHost2.Admit(asks, SignatureCheck.None, Desktop, true) is null && PluginLoader.AsksForHost(asks) && !PluginLoader.AsksForHost(plain),
			$"X1 the frame offers {Is2l.Host.HostContract.Capability} (the {Is2l.Host.HostContract.AssemblyName} contract, version {Is2l.Host.HostContract.Version}) and a package that requires it is admitted");

		var signed = new SignatureCheck(SignatureState.Signed, "0000000000000000", "Test owner", "Signed by Test owner.");
		bool Gate() =>
			PluginLoader.MayHaveHost(new InstalledPlugin(asks, root) { Seeded = true })
			&& PluginLoader.MayHaveHost(new InstalledPlugin(asks, root) { Signature = signed })
			&& !PluginLoader.MayHaveHost(new InstalledPlugin(asks, root));
		Check(Gate() && !Planted("host-any-plugin", Gate),
			"X2 the host contract goes only to add-ons that come with the app or are signed by a trusted key, never to an unsigned package the user added (plant: every plug-in gets it, and the check fails)");

		var host = PluginHostHub.Host();
		var mark = new object();
		bool leased;
		using (host.Services.Scope(mark))
			leased = ReferenceEquals(host.Services.Get<object>(), mark);
		Check(host.ContractVersion == Is2l.Host.HostContract.Version && host.ProductName == HostInfo.ProductName && host.FrameVersion == FrameVersion.Value && leased && host.Services.Get<object>() is null,
			$"X3 with no product host installed the frame's own host answers: {host.ProductName} {host.ProductVersion}, frame {host.FrameVersion}, and its services lease and release");

		if (probe is null)
		{
			Console.WriteLine("SKIP X4 needs --probe <host-probe package> (./build.sh proof passes it)");
			return;
		}
		var store = new PluginStore(Path.Combine(root, "probe"));
		var lines = PluginSeeds.Seed(store, [new BundledAddon(Path.GetFileName(probe), File.ReadAllBytes(probe))]);
		var reg = new PluginRegistry(store, Desktop);
		var loader = new PluginLoader(reg, new PluginHostServices());
		loader.LoadAll();
		var said = loader.Log.FirstOrDefault(l => l.Contains("host contract", StringComparison.Ordinal)) ?? "(nothing)";
		var listed = reg.Rows().Any(r => r.Id == "example.host-probe" && r.Group == PluginSeeds.Group && r.Source == "bundled, v1.0.1, updatable");
		PluginSeeds.UseForTests(null);
		var plantedUser = new PluginStore(Path.Combine(root, "probe-user"));
		var asUser = plantedUser.Install(new MemoryStream(File.ReadAllBytes(probe)));
		var userReg = new PluginRegistry(plantedUser, Desktop);
		var userLoader = new PluginLoader(userReg, new PluginHostServices());
		userLoader.LoadAll();
		var userSaid = userLoader.Log.FirstOrDefault(l => l.Contains("host contract", StringComparison.Ordinal)) ?? "(nothing)";
		Check(said.Contains("host contract 1 given: is2l-host-probe: bound to Is2l.Host contract 1", StringComparison.Ordinal) && said.Contains("went in and out", StringComparison.Ordinal)
			&& listed
			&& asUser.Ok && userSaid.Contains("was not given", StringComparison.Ordinal),
			$"X4 the host-probe example, seeded as a bundled add-on, loads and binds to {Is2l.Host.HostContract.AssemblyName} through the loader ({string.Join(" | ", lines)}; {said}); added by the user unsigned it loads without the host ({userSaid})");
	}

	private static SlotOwner Owner(string id, bool seeded = false, bool trusted = false, bool release = false, params string[] granted) =>
		new(id, "Test " + id, "1.0.0", seeded, trusted || release, release, granted);

	private sealed class WriterProduct : Is2l.Host.IHostFrameTaps, IWriterFrameTaps
	{
		public List<string> Added { get; } = [];

		public IDisposable Add(Is2l.Host.IHostFrameTap tap, bool forThisSessionOnly = false)
		{
			if (tap.Slot < Is2l.Host.HostFrameTapSlot.ReadOnly)
				throw new ArgumentOutOfRangeException(nameof(tap));
			Added.Add("read " + tap.Slot);
			return new MemoryStream();
		}

		public IDisposable AddWriter(Is2l.Host.IHostFrameTap tap, bool forThisSessionOnly)
		{
			Added.Add("write " + tap.Slot);
			return new MemoryStream();
		}
	}

	private sealed class SlotTap(int slot) : Is2l.Host.IHostFrameTap
	{
		public int Slot => slot;

		public string Name => "tap " + slot;

		public void OnFrame(Is2l.Host.IHostFrame frame)
		{
		}
	}

	private const string EchoSlot = "example.echo";

	private static HostSlot<Func<string, string>> Echo() => PluginSlots.Define<Func<string, string>>(EchoSlot, SlotTrust.Trusted, t => "built-in:" + t);

	private static int CrashChild(string storeRoot, string probe)
	{
		Echo();
		var store = new PluginStore(storeRoot);
		PluginSeeds.Seed(store, [new BundledAddon(Path.GetFileName(probe), File.ReadAllBytes(probe))]);
		var reg = new PluginRegistry(store, Desktop);
		var loader = new PluginLoader(reg, new PluginHostServices());
		loader.LoadAll();
		var provider = Echo().Fillers.Count == 1 ? Echo().Current : null;
		if (provider is null)
		{
			Console.WriteLine("crash-child: the probe did not fill " + EchoSlot + ": " + string.Join(" | ", loader.Log));
			return 3;
		}
		var thread = new Thread(() => provider("throw"));
		thread.Start();
		thread.Join();
		return 4;
	}

	private sealed class BuiltInFiller : IIs2lPlugin, Is2l.Host.IHostAware
	{
		public const string Slot = "example.built-in";

		public void Register(IPluginContext context) => context.Log($"registered from {context.PluginFolder}");

		public string? Attach(Is2l.Host.IHost host)
		{
			host.Slots!.Fill<Func<string, string>>(Slot, text => "built in:" + text);
			return null;
		}
	}

	private static void CompiledIn(string root)
	{
		const string Ios = PluginApi.HeadIos;
		const string Id = "example.described-panel";
		const string Row = "sample.row";
		var code = new[] { ("Described.dll", Encoding.UTF8.GetBytes("program code that this head does not run")) };
		var plain = Package(Manifest(Id, "1.0.0", "panel", code, ",\"assembly\":\"Described.dll\""), code);
		var replacing = Package(Manifest(Id, "1.0.0", "panel", code, ",\"assembly\":\"Described.dll\",\"replaces\":\"" + Row + "\""), code);
		var elsewhere = Package(Manifest(Id, "1.0.0", "panel", code, ",\"assembly\":\"Described.dll\",\"heads\":[\"desktop\",\"android\"]"), code);
		var addon = new CompiledInAddon(Id, "Described panel (built in)", "1.1.0", () => [new Is2lExamples.DescribedPanel.DescribedPanelPlugin(), new BuiltInFiller()]) { Summary = "The example, compiled into the head." };
		var slot = PluginSlots.Define<Func<string, string>>(BuiltInFiller.Slot, SlotTrust.Trusted, text => "the frame:" + text);

		(PluginRegistry Registry, PluginLoader Loader, List<PluginRow> Rows) Start(string name, byte[]? seed)
		{
			var store = new PluginStore(Path.Combine(root, name)) { Head = Ios };
			PluginSeeds.UseForTests(null);
			if (seed is not null)
				PluginSeeds.Seed(store, [new BundledAddon("described" + PluginStore.Extension, seed)]);
			var registry = new PluginRegistry(store, Ios);
			var loader = new PluginLoader(registry, new PluginHostServices());
			loader.LoadAll();
			return (registry, loader, registry.Rows().Where(r => r.Id == Id).ToList());
		}

		static bool Described(PluginLoader loader, string name) =>
			loader.Panels.Count == 3 && loader.Panels.All(p => p.PluginId == Id && p.PluginName == name)
			&& loader.Panels[0].Spec.Id == "described" && loader.Panels[1].Spec.Id == "described.kinds" && loader.Panels[2].Spec.Id == "described.wider" && loader.Panels[0].Spec.Create() is Is2l.Host.IPanelProvider;

		bool Bound()
		{
			var (_, loader, rows) = Start("bound-" + Guid.NewGuid().ToString("N")[..6], plain);
			return Described(loader, "Test " + Id)
				&& loader.Log.Contains($"Test {Id} 1.1.0: {PluginCompiledIn.Source}; {PluginCompiledIn.Bound("1.0.0")}")
				&& !loader.Log.Any(l => l.Contains("carries program code", StringComparison.Ordinal))
				&& loader.Log.Any(l => l.StartsWith($"Test {Id}: registered from ", StringComparison.Ordinal) && l.EndsWith(Path.Combine(PluginStore.InstalledFolder, Id, "1.0.0"), StringComparison.Ordinal))
				&& rows is [{ Name: "Test " + Id, Version: "1.1.0", Source: PluginCompiledIn.Source, Group: PluginSeeds.Group, Shown: true, Enabled: true, Installed.Seeded: true }];
		}

		try
		{
			var before = Start("before", plain);
			var untouched = before.Loader.Panels.Count == 0 && before.Loader.Log.Any(l => l.Contains("carries program code", StringComparison.Ordinal))
				&& before.Rows is [{ Source: "bundled, v1.0.0, updatable", Version: "1.0.0" }] && slot.Fillers.Count == 0;
			var away = Start("away", elsewhere);
			var notHere = away.Loader.Panels.Count == 0 && away.Loader.Log.Count == 0 && away.Rows is [{ Enabled: false }] && away.Rows[0].Summary.Contains("not for this device", StringComparison.Ordinal);
			PluginCompiledIn.Add(addon);
			var twice = false;
			try
			{
				PluginCompiledIn.Add(addon);
			}
			catch (ArgumentException)
			{
				twice = true;
			}
			var alone = Start("alone", null);
			var listed = Described(alone.Loader, "Described panel (built in)")
				&& alone.Loader.Log.Contains($"Described panel (built in) 1.1.0: {PluginCompiledIn.Source}")
				&& alone.Rows is [{ Name: "Described panel (built in)", Version: "1.1.0", Source: PluginCompiledIn.Source, Shown: true, Enabled: true, Installed: null, Builtin: null }]
				&& FramePanelRows.Rows(alone.Registry, alone.Loader.Panels).Count(r => r.PluginId == Id && r.Shown) == 3;
			var owned = slot.Fillers is [(Id, "1.1.0", true, null)] && slot.Current?.Invoke("x") == "built in:x";
			alone.Registry.SetShown(Id, false);
			var hidden = Start("alone", null);
			var switchedOff = hidden.Loader.Panels.Count == 0 && hidden.Rows is [{ Shown: false, Source: PluginCompiledIn.Source }] && slot.Fillers.Count == 1;
			var started = Start("guarded", null);
			File.WriteAllText(Path.Combine(started.Registry.Store.Root, PluginLoader.LoadingFile), Id);
			var stopped = Start("guarded", null);
			var guarded = started.Loader.Panels.Count == 3 && stopped.Loader.Panels.Count == 0 && !File.Exists(Path.Combine(stopped.Registry.Store.Root, PluginLoader.LoadingFile))
				&& stopped.Rows is [{ Shown: true, Enabled: false, Source: PluginCompiledIn.Source }]
				&& stopped.Rows[0].Summary.EndsWith(PluginCompiledIn.TurnedOff.Trim(), StringComparison.Ordinal)
				&& !stopped.Rows[0].Summary.Contains("remove it", StringComparison.Ordinal);
			var bound = Bound();
			var planted = Planted("compiled-in-unbound", Bound);
			var other = Start("elsewhere", elsewhere);
			var boundElsewhere = Described(other.Loader, "Test " + Id)
				&& other.Loader.Log.Contains($"Test {Id} 1.1.0: {PluginCompiledIn.Source}; {PluginCompiledIn.Bound("1.0.0")}")
				&& other.Rows is [{ Version: "1.1.0", Source: PluginCompiledIn.Source, Shown: true, Enabled: true, Installed.Seeded: true }]
				&& !other.Rows[0].Summary.Contains("not for this device", StringComparison.Ordinal);
			BuiltinPlugins.UseForTests([.. FrameBuiltins.Rows, BuiltinPlugins.Tool(Row, "Sample row", ["Sample"], ["sample.panel"], "A sample row.")]);
			var taken = Start("replacing", replacing);
			var replaced = taken.Rows.Count == 0
				&& taken.Registry.Rows().Count(r => r is { Id: Row, Version: "1.1.0", Source: PluginCompiledIn.Source, Installed.Seeded: true, Builtin: not null }) == 1
				&& taken.Registry.ReplacedOut(BuiltinPlugins.Find(Row)!)
				&& FramePanelRows.Rows(taken.Registry, taken.Loader.Panels).Any(r => r is { Key: "sample.panel", Title: "Described panel", Shown: true });
			var fillers = slot.Fillers.Count;
			taken.Registry.SetShown(Row, false);
			var off = Start("replacing", replacing);
			var replacedOff = off.Loader.Panels.Count == 0 && slot.Fillers.Count == fillers
				&& !off.Loader.Log.Any(l => l.Contains(PluginCompiledIn.Source, StringComparison.Ordinal))
				&& off.Registry.Rows().Count(r => r is { Id: Row, Shown: false, Source: PluginCompiledIn.Source }) == 1;
			Check(untouched && notHere && twice && listed && owned && switchedOff && guarded && bound && !planted && boundElsewhere && replaced && replacedOff,
				$"I3 on iOS an add-on that the head registers as built into the app is listed with its version and \"{PluginCompiledIn.Source}\", its three described panels are added like a loaded plug-in's, its slot answer has the add-on as owner, hiding it keeps it from starting, a start that ended while it registered turns it off at the next start and its row says so without offering to remove it, a seeded package of the same id is bound to it for its manifest and data instead of being refused for carrying program code, also when its manifest names only the desktop and Android heads, and one that replaces a built-in row takes that row and stays off while that row is hidden; before the head registers it the package is refused or not for this device as before (untouched {untouched}, not here {notHere}, twice {twice}, listed {listed}, owned {owned}, switched off {switchedOff}, guarded {guarded}, bound {bound}, bound elsewhere {boundElsewhere}, replaced {replaced}, replaced and hidden {replacedOff}) (plant: the package is not bound, the old refusal, and the check fails: {!planted})");
		}
		finally
		{
			PluginCompiledIn.ClearForTests();
			PluginSeeds.UseForTests(null);
			BuiltinPlugins.UseForTests(null);
			PluginSlots.ClearForTests();
		}
	}

	private static void HostLimits(string root, string? probe)
	{
		PluginSlots.ClearForTests();
		PluginSettingsBridge.ClearForTests();
		try
		{
			var trustedSlot = PluginSlots.Define<Func<string, string>>("example.trusted", SlotTrust.Trusted, t => "built-in");
			var releaseSlot = PluginSlots.Define<Func<string, string>>("example.release", SlotTrust.Release, t => "built-in");
			bool Refused(SlotOwner o, string slot)
			{
				try
				{
					PluginSlots.Fill(o, slot, (Func<string, string>) (t => o.Id)).Dispose();
					return false;
				}
				catch (UnauthorizedAccessException)
				{
					return true;
				}
			}
			bool Gate() =>
				Refused(Owner("user.unsigned"), "example.trusted") && !Refused(Owner("seeded.one", seeded: true), "example.trusted") && !Refused(Owner("trusted.one", trusted: true), "example.trusted")
				&& Refused(Owner("trusted.one", trusted: true), "example.release") && !Refused(Owner("release.one", release: true), "example.release") && !Refused(Owner("seeded.one", seeded: true), "example.release");
			Check(Gate() && !Planted("slot-trust-open", Gate),
				"T1 each slot has a trust gate: an unsigned add-on the user added cannot fill a slot, one that comes with the app or is signed by a trusted key can, and a release-only slot also refuses a key that is trusted but not the release key (plant: no trust gate, and the check fails)");

			string writerLine = "";
			bool Writers()
			{
				var product = new WriterProduct();
				var refusals = new List<string>();
				bool Try(SlotOwner o, int slot)
				{
					try
					{
						new GatedFrameTaps(product, o).Add(new SlotTap(slot)).Dispose();
						return true;
					}
					catch (Exception ex) when (ex is UnauthorizedAccessException or ArgumentOutOfRangeException)
					{
						refusals.Add($"{o.Id}@{slot}: {ex.GetType().Name}");
						return false;
					}
				}
				var seededWriter = Owner("seeded.writer", seeded: true, granted: Permissions.MemoryWrite);
				var ok = Try(seededWriter, Is2l.Host.HostFrameTapSlot.Writer)
					&& !Try(Owner("seeded.nowrite", seeded: true), Is2l.Host.HostFrameTapSlot.Writer)
					&& !Try(Owner("trusted.writer", trusted: true, granted: Permissions.MemoryWrite), Is2l.Host.HostFrameTapSlot.Writer)
					&& !Try(Owner("user.writer", granted: Permissions.MemoryWrite), Is2l.Host.HostFrameTapSlot.Writer + 1)
					&& !Try(seededWriter, 100)
					&& Try(Owner("user.reader"), Is2l.Host.HostFrameTapSlot.ReadOnly);
				writerLine = $"added: {string.Join(", ", product.Added)}; refused: {string.Join(", ", refusals)}";
				return ok && product.Added.SequenceEqual(["write 250", "read 300"]);
			}
			var writersOk = Writers();
			var writerLineReal = writerLine;
			Check(writersOk && !Planted("writer-trust-open", Writers),
				$"T2 a frame tap that writes passes a trust gate first: only an add-on that comes with the app or is signed with the release key, and holds {Permissions.MemoryWrite}, gets a writer slot ({Is2l.Host.HostFrameTapSlot.Writer}-{Is2l.Host.HostFrameTapSlot.ReadOnly - 1}); the host's own writer slots below {Is2l.Host.HostFrameTapSlot.Writer} are never given; reading taps pass as before ({writerLineReal}) (plant: no writer gate, and the check fails)");

			string fallbackLine = "";
			bool Fallback()
			{
				var slot = PluginSlots.Define<Func<int, int>>("example.fallback-" + Guid.NewGuid().ToString("N")[..6], SlotTrust.Trusted, n => n + 1000);
				using var seeded = PluginSlots.Fill(Owner("seeded.adder", seeded: true), slot.Name, (Func<int, int>) (n => n == 2 ? throw new InvalidOperationException("seeded copy fails on 2") : n + 100));
				using var mine = PluginSlots.Fill(Owner("trusted.adder", trusted: true), slot.Name, (Func<int, int>) (n => n == 1 ? throw new InvalidOperationException("user copy fails on 1") : n + 10));
				var results = new List<int>();
				try
				{
					results.Add(slot.Call(f => f(0), -1));
					results.Add(slot.Call(f => f(1), -1));
					results.Add(slot.Call(f => f(0), -1));
					results.Add(slot.Call(f => f(2), -1));
					results.Add(slot.Call(f => f(0), -1));
				}
				catch (InvalidOperationException ex)
				{
					fallbackLine = "the throw reached the caller: " + ex.Message;
					return false;
				}
				fallbackLine = $"{string.Join(", ", results)}; {string.Join(" | ", slot.Log.Where(l => l.Contains("failed", StringComparison.Ordinal)))}";
				return results.SequenceEqual([10, 101, 100, 1002, 1000]);
			}
			var fallbackOk = Fallback();
			var fallbackLineReal = fallbackLine;
			Check(fallbackOk && !Planted("slot-no-fallback", Fallback),
				$"T3 an add-on that throws in a slot is set aside for the rest of the run and the call goes on to the next copy: the user's own add-on first, then the copy that comes with the app, then the built-in one; the caller never sees the throw ({fallbackLineReal}) (plant: no fallback, and the check fails)");

			string framesLine = "";
			bool Frames()
			{
				var slot = PluginSlots.Define<Is2l.Host.IGameFrameProvider>(Is2l.Host.HostFrames.Slot + "-" + Guid.NewGuid().ToString("N")[..6], SlotTrust.Trusted, new SampleFrames("built-in", false));
				var before = slot.Call(p => p.Art(new Is2l.Host.HostFrameRequest("plain", "sample") { PictureWidth = 8, PictureHeight = 6 }), new Is2l.Host.HostFrameAnswer(null, "empty"));
				using var seeded = PluginSlots.Fill(Owner("seeded.frames", seeded: true), slot.Name, new SampleFrames("seeded", false));
				var choices = slot.Call(p => p.Choices("sample"), []);
				var from = slot.Call(p => p.Art(new Is2l.Host.HostFrameRequest("plain", "sample") { PictureWidth = 8, PictureHeight = 6 }), new Is2l.Host.HostFrameAnswer(null, "empty"));
				string? refused = null;
				try
				{
					PluginSlots.Fill(Owner("stranger.frames"), slot.Name, new SampleFrames("stranger", false));
				}
				catch (UnauthorizedAccessException ex)
				{
					refused = ex.Message;
				}
				using var broken = PluginSlots.Fill(Owner("trusted.frames", trusted: true), slot.Name, new SampleFrames("broken", true));
				Is2l.Host.HostFrameAnswer after;
				try
				{
					after = slot.Call(p => p.Art(new Is2l.Host.HostFrameRequest("plain", "sample") { PictureWidth = 8, PictureHeight = 6 }), new Is2l.Host.HostFrameAnswer(null, "empty"));
				}
				catch (InvalidOperationException ex)
				{
					framesLine = "the throw reached the caller: " + ex.Message;
					return false;
				}
				framesLine = $"built-in {before.Art?.Source}, filled {from.Art?.Source} with {string.Join("/", choices.Select(c => c.Id))}, stranger {(refused is null ? "let in" : "refused")}, after a throw {after.Art?.Source}";
				return before.Art?.Source == "built-in" && from.Art is { Source: "seeded", Width: 12, Height: 10, Screen: { X: 2, Y: 2, W: 8, H: 6 } } && choices.Count == 2 && choices[0].Id == Is2l.Host.HostFrames.None
					&& refused is not null && after.Art?.Source == "seeded" && slot.Log.Any(l => l.Contains("failed", StringComparison.Ordinal));
			}
			var framesOk = Frames();
			var framesLineReal = framesLine;
			Check(framesOk && !Planted("slot-no-fallback", Frames) && !Planted("slot-trust-open", Frames),
				$"T8 the frames contract in Is2l.Host: a provider of {nameof(Is2l.Host.IGameFrameProvider)} fills {Is2l.Host.HostFrames.Slot}, lists its choices with None first and gives art with its screen rectangle for a picture size; an untrusted one is refused; one that throws is passed over for the copy that comes with the app ({framesLineReal}) (plants: no fallback, open trust, and the check fails)");

			string tapLine = "";
			bool TapAssist()
			{
				var slot = PluginSlots.Define<Is2l.Host.ITapAssist>(Is2l.Host.HostTapAssist.Slot + "-" + Guid.NewGuid().ToString("N")[..6], SlotTrust.Trusted, new SampleTapAssist("built-in", false));
				var held = new List<uint>();
				var said = new List<string>();
				var parts = new Is2l.Host.HostTapAssistParts(_ => Task.FromResult<Is2l.Host.HostLuma?>(new Is2l.Host.HostLuma(4, 2, new byte[8])), k => held.Add(k), said.Add) { IntroRead = (_, n, _) => Task.FromResult<byte[]?>(new byte[n]) };
				var picture = new Is2l.Host.HostLuma(4, 2, new byte[8]);
				bool Tapped(Is2l.Host.ITapAssistRun? run) => run is not null && run.Tap(new Is2l.Host.HostTap(1, 1, 4, 2) { Single = true });
				var before = slot.Call(p => Tapped(p.Create(parts)), false);
				var beforeText = slot.Call(p => p.TextAt(picture, 1, 1, false), true);
				using var seeded = PluginSlots.Fill(Owner("seeded.tap", seeded: true), slot.Name, new SampleTapAssist("seeded", false));
				var run = slot.Call(p => p.Create(parts), null);
				var tapped = Tapped(run);
				var heldFirst = held.ToList();
				run?.Cancel(Is2l.Host.HostTapCancel.PadPressed);
				var dialog = slot.Call(p => p.DialogOn(picture), null);
				var steady = dialog is not null && slot.Call(p => p.DialogSteady(picture, picture, dialog), false);
				string? refused = null;
				try
				{
					PluginSlots.Fill(Owner("stranger.tap"), slot.Name, new SampleTapAssist("stranger", false));
				}
				catch (UnauthorizedAccessException ex)
				{
					refused = ex.Message;
				}
				using var broken = PluginSlots.Fill(Owner("trusted.tap", trusted: true), slot.Name, new SampleTapAssist("broken", true));
				bool after;
				Is2l.Host.ITapAssistRun? afterRun;
				try
				{
					afterRun = slot.Call(p => p.Create(parts), null);
					after = Tapped(afterRun);
				}
				catch (InvalidOperationException ex)
				{
					tapLine = "the throw reached the caller: " + ex.Message;
					return false;
				}
				tapLine = $"built-in tap {before}, text {beforeText}; seeded tap {tapped}, held [{string.Join(",", heldFirst)}], said [{string.Join(" | ", said)}], dialog {dialog?.X0},{dialog?.Y0}-{dialog?.X1},{dialog?.Y1} steady {steady}; stranger {(refused is null ? "let in" : "refused")}; after a throw {(afterRun as SampleTapRun)?.From ?? "none"} tap {after}";
				return !before && !beforeText && tapped && heldFirst.SequenceEqual([1u, 0u]) && said.Contains("seeded: pad") && dialog is { X0: 0, Y0: 0, X1: 4, Y1: 2, Paper: 200 } && steady
					&& refused is not null && after && (afterRun as SampleTapRun)?.From == "seeded" && slot.Log.Any(l => l.Contains("failed", StringComparison.Ordinal));
			}
			var tapOk = TapAssist();
			var tapLineReal = tapLine;
			Check(tapOk && !Planted("slot-no-fallback", TapAssist) && !Planted("slot-trust-open", TapAssist),
				$"T9 the tap-assist contract in Is2l.Host: a provider of {nameof(Is2l.Host.ITapAssist)} fills {Is2l.Host.HostTapAssist.Slot}; it makes a run from (grab, hold, say, introRead) that taps, holds keys and speaks, cancels on a pad press, and reads a dialog and its steadiness from a luma picture; the built-in answer is \"unavailable\"; an untrusted one is refused; one that throws is passed over for the copy that comes with the app ({tapLineReal}) (plants: no fallback, open trust, and the check fails)");

			var settingsFile = Path.Combine(root, "settings", "addon-settings.json");
			PluginSettingsBridge.Install(new JsonFileSettings(settingsFile));
			PluginSettingsBridge.Share("content.sample", "legacy.volume");
			new JsonFileSettings(settingsFile).Set("legacy.volume", "7");
			string settingsLine = "";
			bool Settings()
			{
				var seededView = PluginSettingsBridge.For(Owner("example.sample-addon", seeded: true), "content.sample");
				var userView = PluginSettingsBridge.For(Owner("user.sample-addon"), "content.sample");
				var read = seededView.Get("legacy.volume");
				var wrote = seededView.Set("legacy.volume", "8");
				var own = userView.Set(PluginSettingsBridge.OwnKey("user.sample-addon") + "colour", "blue") && userView.Get(PluginSettingsBridge.OwnKey("user.sample-addon") + "colour") == "blue";
				var userRead = userView.Get("legacy.volume");
				var userWrote = userView.Set("legacy.volume", "0");
				var otherOwn = seededView.Get(PluginSettingsBridge.OwnKey("user.sample-addon") + "colour");
				var after = new JsonFileSettings(settingsFile).Get("legacy.volume");
				settingsLine = $"keys {string.Join(",", seededView.Keys)}; read {read}, wrote {wrote}, now {after}; the user's own add-on: keys [{string.Join(",", userView.Keys)}], own key {own}, legacy read {userRead ?? "refused"}, legacy write {userWrote}; another add-on's key {otherOwn ?? "refused"}";
				return seededView.Keys.SequenceEqual(["legacy.volume"]) && read == "7" && wrote && after == "8" && own && userRead is null && !userWrote && otherOwn is null && userView.Keys.Count == 0;
			}
			var settingsOk = Settings();
			var settingsLineReal = settingsLine;
			Check(settingsOk && !Planted("settings-open", Settings),
				$"T4 the settings bridge: an add-on that comes with the app (or is release-signed) reads and writes the setting keys the host shares for the row it replaces, every add-on has its own addon.<id>. keys, and nothing else is readable ({settingsLineReal}) (plant: every key open, and the check fails)");

			string quarantineLine = "";
			bool Quarantine()
			{
				var store = new PluginStore(Path.Combine(root, "q" + Guid.NewGuid().ToString("N")[..6]));
				var user = Add(store, Data("my.crasher", "1.0.0"));
				PluginSeeds.Seed(store, [Bundle("example.seed-crasher", "1.0.0")]);
				var reg = new PluginRegistry(store, Desktop);
				File.WriteAllText(Path.Combine(store.Root, PluginQuarantine.CrashFile), "my.crasher\n1.0.0\nInvalidOperationException: planted\n");
				var first = PluginQuarantine.AtStart(reg);
				var listed = PluginSetAside.List(store);
				var gone = !store.Installed().Any(p => p.Manifest.Id == "my.crasher");
				File.WriteAllText(Path.Combine(store.Root, PluginQuarantine.CrashFile), "example.seed-crasher\n1.0.0\nInvalidOperationException: planted\n");
				var second = PluginQuarantine.AtStart(reg);
				reg.Reload();
				var seedOff = reg.Rows().Single(r => r.Id == "example.seed-crasher") is { Enabled: false } && store.Installed().Any(p => p.Manifest.Id == "example.seed-crasher");
				var restored = listed.Count == 1 ? PluginSetAside.Restore(store, listed[0].Key) : (false, "nothing listed");
				var back = store.Installed().Any(p => p.Manifest.Id == "my.crasher" && p.Manifest.Version == "1.0.0");
				quarantineLine = $"{string.Join(" | ", first)} | {string.Join(" | ", second)} | restore: {restored.Item2}";
				return user.Ok && gone && listed.Count == 1 && listed[0].Kind == PluginSetAside.KindCrashed && seedOff && restored.Item1 && back && !File.Exists(Path.Combine(store.Root, PluginQuarantine.CrashFile));
			}
			var quarantineOk = Quarantine();
			var quarantineLineReal = quarantineLine;
			Check(quarantineOk && !Planted("quarantine-off", Quarantine),
				$"T5 a plug-in recorded as having stopped the app after it loaded is set aside at the next start and listed under {PluginSetAside.Group}, where Restore puts it back; one that comes with the app is turned off instead, since the app would copy it again ({quarantineLineReal}) (plant: no quarantine, and the check fails)");

			if (probe is null)
			{
				Console.WriteLine("SKIP T6 T7 need --probe <host-probe package> (./build.sh proof passes it)");
				return;
			}
			Echo();
			var store6 = new PluginStore(Path.Combine(root, "probe6"));
			var lines6 = PluginSeeds.Seed(store6, [new BundledAddon(Path.GetFileName(probe), File.ReadAllBytes(probe))]);
			var reg6 = new PluginRegistry(store6, Desktop);
			var loader6 = new PluginLoader(reg6, new PluginHostServices());
			loader6.LoadAll();
			var said6 = loader6.Log.FirstOrDefault(l => l.Contains("host contract", StringComparison.Ordinal)) ?? "(nothing)";
			var echo = Echo();
			var normal = echo.Call(f => f("hi"), "none");
			Exception? thrown = null;
			try
			{
				echo.Current?.Invoke("throw");
			}
			catch (InvalidOperationException ex)
			{
				thrown = ex;
			}
			var blamed = PluginQuarantine.Blame(thrown)?.Manifest.Id;
			var fell = echo.Call(f => f("throw"), "none");
			var after6 = echo.Call(f => f("hi"), "none");
			var recordDir = Path.Combine(root, "probe6-record");
			Directory.CreateDirectory(recordDir);
			bool Records() => PluginQuarantine.Record(thrown, recordDir) == "example.host-probe" && File.ReadAllText(Path.Combine(recordDir, PluginQuarantine.CrashFile)).StartsWith("example.host-probe\n", StringComparison.Ordinal);
			var recorded = Records() ? "example.host-probe" : "nothing";
			Check(said6.Contains("it fills " + EchoSlot, StringComparison.Ordinal) && normal == "probe:hi" && blamed == "example.host-probe" && fell == "built-in:throw" && after6 == "built-in:hi" && recorded == "example.host-probe" && !Planted("quarantine-off", Records),
				$"T6 the seeded host-probe fills {EchoSlot} through the host's slots ({said6}); its answer is used ({normal}); when it throws, the built-in answer is used and play goes on ({fell}, then {after6}); the throw is traced to its plug-in ({blamed}) and recorded for the next start ({recorded}) (plant: nothing recorded, and the check fails)");

			var childStore = Path.Combine(root, "child");
			var self = Environment.ProcessPath;
			var dll = typeof(Program).Assembly.Location;
			if (self is null || !File.Exists(dll))
			{
				Check(false, "T7 the proof could not start itself as a child process");
				return;
			}
			var psi = new System.Diagnostics.ProcessStartInfo(self) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
			if (!Path.GetFileNameWithoutExtension(self).Equals("FrameProof", StringComparison.OrdinalIgnoreCase))
				psi.ArgumentList.Add(dll);
			foreach (var a in new[] { "--crash-child", childStore, probe })
				psi.ArgumentList.Add(a);
			using var child = System.Diagnostics.Process.Start(psi)!;
			var outText = child.StandardOutput.ReadToEndAsync();
			var errText = child.StandardError.ReadToEndAsync();
			child.WaitForExit(120_000);
			var crashed = File.Exists(Path.Combine(childStore, PluginQuarantine.CrashFile)) ? File.ReadAllText(Path.Combine(childStore, PluginQuarantine.CrashFile)).Replace('\n', ' ').Trim() : "(none)";
			PluginSeeds.Seed(new PluginStore(childStore), [new BundledAddon(Path.GetFileName(probe), File.ReadAllBytes(probe))]);
			var regChild = new PluginRegistry(new PluginStore(childStore), Desktop);
			var next = PluginQuarantine.AtStart(regChild);
			regChild.Reload();
			var off = regChild.Rows().FirstOrDefault(r => r.Id == "example.host-probe") is { Enabled: false };
			Check(child.ExitCode != 0 && child.ExitCode != 3 && child.ExitCode != 4 && crashed.StartsWith("example.host-probe 1.0.1 InvalidOperationException", StringComparison.Ordinal) && off,
				$"T7 a real crash: a child process loads the seeded host-probe and its slot answer throws on a thread of its own, which ends the process (exit {child.ExitCode}); the app's handler wrote '{crashed}', and at the next start the probe, which comes with the app, is turned off ({string.Join(" | ", next)}){(child.ExitCode is 3 or 4 ? "; child said: " + outText.Result.Trim() + errText.Result.Trim()[..Math.Min(300, errText.Result.Trim().Length)] : "")}");
		}
		finally
		{
			PluginSlots.ClearForTests();
			PluginSettingsBridge.ClearForTests();
			PluginSeeds.UseForTests(null);
		}
	}

	private static void HostPieces(string root)
	{
		var core = new TickCore();
		var granted = new List<string>();
		var gated = new GatedCore(core, granted);
		var idle = !core.Ticking && gated.RelayCount == 0;
		var seen = new List<object?>();
		EventHandler<long> handler = (sender, frame) => seen.Add(sender);
		gated.FrameTick += handler;
		var during = core.Ticking && gated.RelayCount == 1;
		core.Fire(7);
		gated.FrameTick -= handler;
		core.Fire(8);
		var same = GatedCore.Reuse(gated, core, granted);
		var fresh = GatedCore.Reuse(gated, new TickCore(), granted);
		Check(idle && during && !core.Ticking && gated.RelayCount == 0 && seen.Count == 1 && ReferenceEquals(seen[0], gated) && ReferenceEquals(same, gated) && !ReferenceEquals(fresh, gated),
			"C1 wrapping a core for a plug-in subscribes nothing until the plug-in does; its handler sees the gated core, is dropped on remove, and a wrapper is reused for the same core");

		bool Verbs()
		{
			PluginVerbs.Install(["auth"], ["verbs"], ["outside"], op => op is "custom" or "verbs");
			try
			{
				return PluginVerbs.Permission("auth") is null && PluginVerbs.Permission("outside") is null && PluginVerbs.Permission("verbs") == ""
					&& PluginVerbs.Permission("custom") == Isleep2late.Plugins.Permissions.Debug && PluginVerbs.Permission("peek") == Isleep2late.Plugins.Permissions.MemoryRead
					&& PluginVerbs.Refusal("custom", []) is { Ok: false } && PluginVerbs.Refusal("auth", []) == VerbReply.NotSupported;
			}
			finally
			{
				PluginVerbs.Uninstall();
			}
		}
		var verbs = Verbs();
		Check(verbs && !Planted("ca-registered-ungated", Verbs) && !PluginVerbs.Installed,
			"C2 a host's own verbs can be marked refused, outside the opened subject or free; any other verb the host registered needs the debug permission (plant: registered verbs ungated, and the check fails)");

		bool Closed() =>
			!PluginVerbs.Installed
			&& PluginVerbs.Permission("ping") == "" && PluginVerbs.Permission("status") == ""
			&& PluginVerbs.Permission("peek") == Isleep2late.Plugins.Permissions.MemoryRead && PluginVerbs.Permission("press") == Isleep2late.Plugins.Permissions.InputInject
			&& PluginVerbs.Permission("pause") == Isleep2late.Plugins.Permissions.Debug
			&& PluginVerbs.Permission("openthing") is null && PluginVerbs.Permission("custom") is null && PluginVerbs.Permission("auth") is null
			&& PluginVerbs.Refusal("openthing", [Isleep2late.Plugins.Permissions.Debug]) == VerbReply.NotSupported
			&& PluginVerbs.Refusal("peek", []) is { Ok: false } && PluginVerbs.Refusal("ping", []) is null;
		var closed = Closed();
		var closedPlanted = Planted("dk-verbs-open", Closed);
		Check(closed && !closedPlanted,
			"C5 until a host installs its verb lists, the plug-in verbs fail closed: ping and status stay free, the frame's own verbs need their permission, and any other verb (openthing, a host verb nobody listed) is refused even with every permission (plant: verbs open before Install, and the check fails)");

		Check(HostInfo.RelayName.Length > 0 && PluginOpenRelay.PipeName(root).Contains(HostInfo.RelayName + "-", StringComparison.Ordinal)
			&& Isleep2late.Files.Services.Re.SleighPack.Stamp([1, 2, 3]).EndsWith(" " + HostInfo.ReCacheVersion, StringComparison.Ordinal),
			$"C6 the open-file relay is named from HostInfo.RelayName and the decompiler bundle stamp (SleighPack) ends with HostInfo.ReCacheVersion, so a host keeps its own names ({PluginOpenRelay.PipeName(root)}, {Isleep2late.Files.Services.Re.SleighPack.Stamp([1, 2, 3])})");

		var nothing = new PluginHostServices();
		var before = nothing.Core("file") is null && Wait(nothing.ReadMemory(0, 4)) is null && nothing.Game() is null && Wait(nothing.SendVerb("ping", default, CancellationToken.None)) == VerbReply.NotSupported;
		var subject = new PluginGame("file", "sample.bin", "");
		PluginHostHub.Install(_ => core, null, null, () => subject, null);
		var wired = new PluginHostServices();
		var after = ReferenceEquals(wired.Core("file"), core) && ReferenceEquals(wired.Game(), subject) && PluginHostHub.Installed;
		PluginHostHub.Clear();
		Check(before && after && !PluginHostHub.Installed && new PluginHostServices().Core("file") is null,
			"C3 a loader's host services default to the host hub: nothing until the host installs its core and game, and nothing again after Clear");

		var cache = Path.Combine(root, "cache");
		var inside = Path.Combine(cache, new string('a', 32), new string('b', 32), "picked.is2lplug");
		Directory.CreateDirectory(Path.GetDirectoryName(inside)!);
		File.WriteAllBytes(inside, [1]);
		var outside = Path.Combine(root, "elsewhere.is2lplug");
		File.WriteAllBytes(outside, [1]);
		bool Picker() => PluginPanelActions.PickerCopy(cache, inside) == Path.GetFullPath(inside) && PluginPanelActions.PickerCopy(cache, outside) is null && PluginPanelActions.PickerCopy(cache, cache) is null;
		var picker = Picker();
		var pickerPlanted = Planted(() => PluginPanelActions.ProofPickerCopyKept = true, () => PluginPanelActions.ProofPickerCopyKept = false, Picker);
		var dropped = PluginPanelActions.DropPickerCopy(cache, inside) && !File.Exists(inside) && File.Exists(outside) && !PluginPanelActions.DropPickerCopy(cache, outside);
		Check(picker && !pickerPlanted && dropped,
			"C4 only a file inside the picker's cache folder counts as a picker copy, and dropping it deletes that copy and never a file elsewhere (plant: picker copies kept, and the check fails)");
	}

	private static void SameKey(string root)
	{
		using var stranger = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		byte[] Signed(string version, ECDsa? key)
		{
			var text = Manifest("my.thirdparty", version, "data", NoteFiles);
			return key is null ? Package(text, NoteFiles) : Package(text, [.. NoteFiles, (PluginSignature.FileName, Encoding.UTF8.GetBytes(PluginSignature.Sign(Encoding.UTF8.GetBytes(text), key)))]);
		}
		(bool First, bool Unsigned, bool OtherKey, bool SameKey, string Message) Run(string where)
		{
			var store = new PluginStore(Path.Combine(root, where));
			var first = Add(store, Signed("1.0.0", stranger));
			var unsigned = Add(store, Signed("1.1.0", null));
			var otherKey = Add(store, Signed("1.2.0", other));
			var same = Add(store, Signed("1.3.0", stranger));
			return (first.Ok, unsigned.Ok, otherKey.Ok, same.Ok, otherKey.Message);
		}
		var real = Run("real");
		var planted = Planted(() => PluginStore.ProofSameKeyTrustedOnly = true, () => PluginStore.ProofSameKeyTrustedOnly = false, () => Run("plant") is { First: true, Unsigned: false, OtherKey: false, SameKey: true });
		Check(real is { First: true, Unsigned: false, OtherKey: false, SameKey: true } && real.Message.Contains("with a key this app does not trust", StringComparison.Ordinal) && !planted,
			$"J1 a plug-in signed by a key the frame does not trust is pinned to that key: an unsigned update and one signed by another key are refused, the same key's update installs ({real.Message}) (plant: only trusted keys pin, and the check fails)");
	}

	private static void Heads()
	{
		var native = PluginManifest.Parse(Manifest("my.native", "1.0.0", "data", NoteFiles, ",\"permissions\":[\"native\"]").Replace("\"schema\":\"is2l-plugin/1\"", "\"schema\":\"is2l-plugin/2\",\"api\":2", StringComparison.Ordinal)).Manifest!;
		var signed = new SignatureCheck(SignatureState.Signed, "0000000000000000", "Test owner", "Signed by Test owner.");
		(string Head, string? Refusal) On(Isleep2late.Files.Services.Platform.HostOs os)
		{
			Isleep2late.Files.Services.Platform.HostPlatform.ProofOs = os;
			try
			{
				var head = PluginRegistry.CurrentHead;
				return (head, PluginHost2.Admit(native, signed, head, true));
			}
			finally
			{
				Isleep2late.Files.Services.Platform.HostPlatform.ProofOs = null;
			}
		}
		bool Right()
		{
			var ios = On(Isleep2late.Files.Services.Platform.HostOs.IOS);
			var android = On(Isleep2late.Files.Services.Platform.HostOs.Android);
			var linux = On(Isleep2late.Files.Services.Platform.HostOs.Linux);
			var windows = On(Isleep2late.Files.Services.Platform.HostOs.Windows);
			var mac = On(Isleep2late.Files.Services.Platform.HostOs.MacOS);
			return ios.Head == "ios" && ios.Refusal is { } r && r.Contains("iPhone and iPad cannot load", StringComparison.Ordinal)
				&& android is { Head: "android", Refusal: null } && linux is { Head: "desktop", Refusal: null } && windows.Head == "desktop" && mac.Head == "desktop"
				&& PluginHead.Toolkit(ios.Head) == PluginHead.PhoneToolkit && PluginHead.Toolkit(android.Head) == PluginHead.PhoneToolkit && PluginHead.Toolkit(linux.Head) == PluginHead.DesktopToolkit;
		}
		var ok = Right();
		var planted = Planted("dk-ios-as-android", Right);
		var ios = On(Isleep2late.Files.Services.Platform.HostOs.IOS);
		bool Wording()
		{
			const string Ios = PluginApi.HeadIos;
			var phoneOnIos = PluginHead.BuiltFor(["System.Runtime", "Microsoft.Maui.Controls"], Ios);
			var deskOnIos = PluginHead.WrongHead("Sample", "Sample.dll", PluginHead.BuiltFor(["Avalonia.Controls"], Ios), Ios);
			var failed = PluginHead.FailedToOpen("Sample", new TypeLoadException("could not load Avalonia.Controls.UserControl"), Ios);
			var iosAssembly = PluginManifest.Parse(Manifest("my.three", "1.0.0", "panel", [("Desk.dll", Note), ("Phone.dll", Note), ("Pad.dll", Note)],
				",\"heads\":[\"desktop\",\"android\",\"ios\"],\"assemblies\":{\"desktop\":\"Desk.dll\",\"android\":\"Phone.dll\",\"ios\":\"Pad.dll\"}")).Manifest;
			var twoHeads = PluginManifest.Parse(Manifest("my.two", "1.0.0", "panel", [("Desk.dll", Note), ("Phone.dll", Note)],
				",\"assemblies\":{\"desktop\":\"Desk.dll\",\"android\":\"Phone.dll\"}")).Manifest;
			var unknown = PluginManifest.Parse(Manifest("my.web", "1.0.0", "panel", [("Desk.dll", Note)], ",\"assemblies\":{\"desktop\":\"Desk.dll\",\"web\":\"Desk.dll\"}")).Error ?? "";
			return phoneOnIos == Ios
				&& PluginHead.WrongHead("Sample", "Sample.dll", phoneOnIos, Ios) is null
				&& PluginHead.WrongHead("Sample", "Sample.dll", PluginApi.HeadAndroid, Ios) is null
				&& deskOnIos is { } d && d.Contains("built for the desktop app and this is the iPhone and iPad app", StringComparison.Ordinal)
				&& PluginHead.Other(Ios) == Desktop && PluginHead.Other(PluginApi.HeadAndroid) == Desktop && PluginHead.Other(Desktop) == PluginApi.HeadAndroid
				&& failed.Contains("built for the desktop app and this is the iPhone and iPad app", StringComparison.Ordinal)
				&& PluginHead.BuiltFor(["Microsoft.Maui.Controls"]) == PluginApi.HeadAndroid
				&& PluginHead.WrongHead("Sample", "Sample.dll", Desktop, PluginApi.HeadAndroid) is { } a && a.Contains("built for the desktop app and this is the phone app", StringComparison.Ordinal)
				&& PluginManifest.KnownHeads.Contains(Ios) && iosAssembly?.AssemblyFor(Ios) == "Pad.dll" && twoHeads is not null
				&& unknown.Contains("the heads are desktop, android and ios", StringComparison.Ordinal);
		}
		var worded = Wording();
		var wordedPlanted = Planted("dk-ios-wronghead", Wording);
		Check(worded && !wordedPlanted,
			"I2 on iOS a panel built with the phone toolkit is not refused as built for another app, a desktop-built panel is refused as built for the desktop app on the iPhone and iPad app, \"assemblies\" may name an ios file, and a panel with no \"heads\" still needs files only for desktop and android (plant: iOS not counted as a phone head, the old wording, and the check fails)");

		Check(ok && !planted && PluginRegistry.CurrentHead == Desktop,
			$"I1 on iOS the frame reports the head \"ios\" and refuses a trusted package's native code there, and its panels use the phone toolkit; Android reports \"android\", Linux, Windows and macOS \"desktop\" ({ios.Head}: {ios.Refusal}) (plant: iOS reported as android, the old bug, and the check fails)");
	}

	private static void AutoPilotKind(string root)
	{
		BuiltinPlugins.UseForTests([
			.. FrameBuiltins.Rows,
			BuiltinPlugins.Mode("mode.sample", "Sample mode", "SampleMode", "A sample auto-pilot mode row."),
		]);
		try
		{
			var modeFiles = new[] { ("modes/sample.json", Note) };
			bool Replaces(string where)
			{
				var store = new PluginStore(Path.Combine(root, where));
				var reg = new PluginRegistry(store, Desktop);
				var added = Add(store, Package(Manifest("my.mode", "1.0.0", "autopilot", modeFiles, ",\"replaces\":\"mode.sample\""), modeFiles));
				reg.Reload();
				var row = reg.Rows().SingleOrDefault(r => r.Id == "mode.sample");
				return added.Ok && BuiltinPlugins.Find("mode.sample") is { Kind: PluginKind.AutoPilot, Group: BuiltinPlugins.GroupAuto, AutoMode: "SampleMode" }
					&& row is { Source: PluginRow.SourceReplaced, Version: "1.0.0" } && !reg.IsAutoModeShown("SampleMode") && reg.IsAutoModeShown("NoSuchMode")
					&& PluginContent.AutoScripts(reg).Any(s => s.Path.EndsWith(Path.Combine("modes", "sample.json"), StringComparison.Ordinal));
			}
			var real = Replaces("real");
			var planted = Planted("dk-autopilot-kind", () => Replaces("plant"));
			Check(real && !planted,
				"K1 a kind autopilot package that replaces an auto-pilot mode row installs as its replacement, the built-in mode steps aside and the package's scripts are listed (plant: the word autopilot read as another kind, and the check fails)");
			var store = new PluginStore(Path.Combine(root, "kinds"));
			var reg = new PluginRegistry(store, Desktop);
			var asPanel = Add(store, Package(Manifest("my.mode-panel", "1.0.0", "panel", modeFiles, ",\"assembly\":\"modes/sample.json\",\"replaces\":\"mode.sample\""), modeFiles));
			var plain = Add(store, Package(Manifest("my.mode-plain", "1.0.0", "auto-pilot", modeFiles), modeFiles));
			reg.Reload();
			var hidden = reg.SetShown("mode.sample", false);
			var off = !reg.IsAutoModeShown("SampleMode");
			reg.ShowAll();
			Check(!asPanel.Ok && asPanel.Message.Contains("AutoPilot", StringComparison.Ordinal) && plain.Ok && reg.Rows().Single(r => r.Id == "my.mode-plain").Group == BuiltinPlugins.GroupAuto
				&& off && reg.IsAutoModeShown("SampleMode"),
				$"K2 a panel package cannot replace an auto-pilot mode row; an autopilot package without replaces lists under {BuiltinPlugins.GroupAuto}; hiding the mode row hides its mode and Show all brings it back ({asPanel.Message} | {hidden})");
		}
		finally
		{
			BuiltinPlugins.UseForTests(null);
		}
	}

	private static void Versions(string root)
	{
		bool FrameAccepted(string where)
		{
			var store = new PluginStore(Path.Combine(root, where + "-" + Guid.NewGuid().ToString("N")[..6]));
			var at = Add(store, Data("my.frame106", "1.0.0", ",\"frame\":\"" + PluginApi.FrozenFrame + "\""));
			var two = Add(store, Package(Manifest("my.frame106b", "1.0.0", "data", NoteFiles, ",\"frame\":\"" + PluginApi.FrozenFrame + "\"").Replace("\"schema\":\"is2l-plugin/1\"", "\"schema\":\"is2l-plugin/2\",\"api\":2", StringComparison.Ordinal), NoteFiles));
			var above = Add(store, Data("my.frame107", "1.0.0", ",\"frame\":\"1.0.7\""));
			return at.Ok && two.Ok && !above.Ok && above.Message.Contains("this is frame " + PluginApi.FrozenFrame, StringComparison.Ordinal);
		}
		var accepted = FrameAccepted("real");
		var planted = Planted(() => PluginStore.ProofFrameIsProduct = true, () => PluginStore.ProofFrameIsProduct = false, () => FrameAccepted("plant"));
		Check(accepted && !planted && FrameVersion.Value == PluginApi.FrozenFrame,
			$"N1 with product version {HostInfo.ProductVersion}, packages for frame {PluginApi.FrozenFrame} (schema /1 and /2) install and one for frame 1.0.7 is refused naming the frame, not the product (plant: the frame check reads the product version, and the check fails)");
		var row = new PluginRegistry(new PluginStore(Path.Combine(root, "rows")), Desktop).Rows().Single(r => r.Id == FrameBuiltins.HexId);
		Check(row.Version == HostInfo.ProductVersion && PluginRegistry.BuiltinVersion(BuiltinPlugins.Find(FrameBuiltins.HexId)!) == HostInfo.ProductVersion,
			$"N2 a built-in tool row shows the product version it ships in ({row.Version}), while packages are checked against frame {FrameVersion.Value}");
	}

	private static T Wait<T>(Task<T> task) => task.GetAwaiter().GetResult();

	private sealed class Dialogs(string pick, string saveFolder)
	{
		public string? Pick { get; set; } = pick;

		public string? SaveTo { get; set; }

		public List<string> Suggested { get; } = [];

		public List<string> Written { get; } = [];

		public Task<string?> PickPathAsync(CancellationToken ct) => Task.FromResult(Pick);

		public Task<string?> SavePathAsync(string suggested)
		{
			Suggested.Add(suggested);
			return Task.FromResult<string?>(SaveTo ?? Path.Combine(saveFolder, suggested));
		}

		public Task WrittenAsync(string path)
		{
			Written.Add(path);
			return Task.CompletedTask;
		}

		public DocumentService Wired(string root)
		{
			var service = new DocumentService(root);
			DocumentDialogs.Wire(service, PickPathAsync, SavePathAsync, WrittenAsync);
			return service;
		}
	}

	private static void Documents(string root)
	{
		Directory.CreateDirectory(root);
		var outFolder = Path.Combine(root, "out");
		Directory.CreateDirectory(outFolder);
		var file = Path.Combine(root, "sample.bin");
		var original = Enumerable.Range(0, 300).Select(i => (byte) (i * 7)).ToArray();
		File.WriteAllBytes(file, original);
		var dialogs = new Dialogs(file, outFolder);
		var service = dialogs.Wired(Path.Combine(root, "data"));

		bool Exporters(DocumentService s) => s.Exporters.Select(e => e.Id).SequenceEqual(["ips", "ups", "bps"]) && s.Exporters.All(e => e.Accepts == PatchExporter.AnyFormat);
		var exportersPlanted = Planted(() => DocumentService.ProofNoExporters = true, () => DocumentService.ProofNoExporters = false, () => Exporters(new DocumentService(Path.Combine(root, "plant"))));
		Check(Exporters(service) && !exportersPlanted, "D1 every documents service carries the ips, ups and bps patch exporters (plant: no exporters, and the check fails)");

		bool PickWorks(DocumentService s) => Wait(s.PickAsync(CancellationToken.None)) is Document d && d.DisplayName == "sample.bin" && d.ToArray().SequenceEqual(original) && s.Open.Contains(d);
		var pickPlanted = Planted(() => DocumentDialogs.ProofUnwired = true, () => DocumentDialogs.ProofUnwired = false, () => PickWorks(dialogs.Wired(Path.Combine(root, "plant"))));
		dialogs.Pick = null;
		var cancelled = Wait(service.PickAsync(CancellationToken.None)) is null;
		dialogs.Pick = file;
		Check(PickWorks(service) && cancelled && !pickPlanted, "D2 IDocuments.PickAsync opens the file the user picks and returns null when nothing is picked (plant: dialogs not wired, and the check fails)");

		var doc = (Document) Wait(service.OpenAsync(new FileByteSource(file), CancellationToken.None))!;
		doc.Bytes.Write(10, [0xDE, 0xAD, 0xBE, 0xEF]);
		doc.Bytes.Insert(100, [1, 2, 3]);
		var edited = doc.ToArray();

		bool SaveAsWorks(DocumentService s, Document d)
		{
			dialogs.Suggested.Clear();
			dialogs.Written.Clear();
			var target = Path.Combine(outFolder, "sample.bin");
			File.Delete(target);
			var outcome = Wait(s.Saver.SaveAsAsync(d, CancellationToken.None));
			return outcome == SaveOutcome.Saved && dialogs.Suggested.SequenceEqual(["sample.bin"]) && File.ReadAllBytes(target).SequenceEqual(d.ToArray())
				&& dialogs.Written.SequenceEqual([target]) && File.ReadAllBytes(file).SequenceEqual(original);
		}
		var saveAsPlanted = Planted(() => DocumentDialogs.ProofUnwired = true, () => DocumentDialogs.ProofUnwired = false, () =>
		{
			var s = dialogs.Wired(Path.Combine(root, "plant2"));
			return SaveAsWorks(s, (Document) Wait(s.OpenAsync(new FileByteSource(file), CancellationToken.None))!);
		});
		Check(SaveAsWorks(service, doc) && !saveAsPlanted, "D3 IDocumentSaver.SaveAsAsync asks where, writes the edited bytes there, leaves the original alone and reports the path to the host (plant: dialogs not wired, and the check fails)");

		bool ExportRoundTrips(string id)
		{
			dialogs.Suggested.Clear();
			var target = Path.Combine(outFolder, "sample." + id);
			File.Delete(target);
			var outcome = Wait(service.Saver.ExportPatchAsync(doc, id, CancellationToken.None));
			if (outcome != SaveOutcome.Saved || !dialogs.Suggested.SequenceEqual(["sample." + id]) || !File.Exists(target) || File.Exists(target + ".is2l-tmp"))
				return false;
			var patch = File.ReadAllBytes(target);
			try
			{
				return RomPatch.Apply(original, patch).SequenceEqual(edited);
			}
			catch (Exception ex) when (ex is PatchException or InvalidDataException or ArgumentException or IndexOutOfRangeException)
			{
				return false;
			}
		}
		var each = new[] { "ips", "ups", "bps" }.Select(id => (id, ok: ExportRoundTrips(id))).ToList();
		var exportPlanted = Planted(() => PatchExporter.ProofTargetAsSource = true, () => PatchExporter.ProofTargetAsSource = false, () => ExportRoundTrips("bps"));
		var unwiredExport = Planted(() => DocumentDialogs.ProofUnwired = true, () => DocumentDialogs.ProofUnwired = false, () =>
		{
			var s = dialogs.Wired(Path.Combine(root, "plant3"));
			var d = Wait(s.OpenAsync(new FileByteSource(file), CancellationToken.None))!;
			return Wait(s.Saver.ExportPatchAsync(d, "bps", CancellationToken.None)) == SaveOutcome.Saved;
		});
		Check(each.All(e => e.ok) && File.ReadAllBytes(file).SequenceEqual(original) && !exportPlanted && !unwiredExport,
			$"D4 IDocumentSaver.ExportPatchAsync writes IPS, UPS and BPS patches that turn the original into the edited bytes ({string.Join(", ", each.Select(e => e.id + (e.ok ? " ok" : " FAILED")))}; plants: patch made from the wrong source, dialogs not wired, and the check fails)");

		dialogs.SaveTo = file;
		var onItself = Wait(service.Saver.ExportPatchAsync(doc, "ips", CancellationToken.None));
		dialogs.SaveTo = null;
		var unknown = Wait(service.Saver.ExportPatchAsync(doc, "xdelta", CancellationToken.None));
		Check(onItself == SaveOutcome.Refused && unknown == SaveOutcome.Refused && File.ReadAllBytes(file).SequenceEqual(original),
			$"D5 a patch is never written over the document's own file, and an exporter id the frame does not have is refused ({onItself}, {unknown})");
	}

	public sealed class GrabContext : IIs2lPlugin
	{
		public const string Key = "frameproof.context.";

		public void Register(IPluginContext context) => AppDomain.CurrentDomain.SetData(Key + context.V2()!.PluginId, context);
	}

	private static void Gates(string root)
	{
		Directory.CreateDirectory(root);
		var file = Path.Combine(root, "sample.bin");
		var original = Enumerable.Range(0, 64).Select(i => (byte) i).ToArray();
		File.WriteAllBytes(file, original);
		var outFolder = Path.Combine(root, "out");
		Directory.CreateDirectory(outFolder);
		var dialogs = new Dialogs(file, outFolder);
		var service = dialogs.Wired(Path.Combine(root, "data"));
		var store = new PluginStore(Path.Combine(root, "store"));
		var reg = new PluginRegistry(store, Desktop);
		var self = File.ReadAllBytes(typeof(Program).Assembly.Location);
		var files = new[] { ("FrameProof.dll", self) };
		string M2(string id, string permissions) => Manifest(id, "1.0.0", "panel", files, ",\"assembly\":\"FrameProof.dll\",\"permissions\":[" + permissions + "]")
			.Replace("\"schema\":\"is2l-plugin/1\"", "\"schema\":\"is2l-plugin/2\",\"api\":2", StringComparison.Ordinal);
		var narrow = Add(store, Package(M2("proof.narrow", "\"documents.read\""), files));
		var wide = Add(store, Package(M2("proof.wide", "\"documents.read\",\"documents.write\",\"memory.read\",\"debug\""), files));
		var consent = new PluginConsent(store.Root);
		foreach (var p in new[] { narrow.Plugin, wide.Plugin })
			if (p is not null)
				consent.Record(p.Manifest, new ConsentAnswer(true, new HashSet<string>(StringComparer.Ordinal)));
		reg.Reload();
		var memoryAsked = 0;
		var verbsAsked = new List<string>();
		var loader = new PluginLoader(reg, new PluginHostServices
		{
			Documents = () => service,
			ReadMemory = (_, _) =>
			{
				memoryAsked++;
				return Task.FromResult<byte[]?>([9, 8, 7, 6]);
			},
			SendVerb = (verb, _, _) =>
			{
				verbsAsked.Add(verb);
				return Task.FromResult(new VerbReply(true, "host", null));
			},
			Consent = consent,
		});
		loader.LoadAll();
		var n = AppDomain.CurrentDomain.GetData(GrabContext.Key + "proof.narrow") as IPluginContext2;
		var w = AppDomain.CurrentDomain.GetData(GrabContext.Key + "proof.wide") as IPluginContext2;
		Check(narrow.Ok && wide.Ok && n is not null && w is not null && n.GrantedPermissions.SequenceEqual(["documents.read"]) && w.GrantedPermissions.Contains("memory.read"),
			$"G0 two /2 test plug-ins load through the frame's loader with the permissions they were allowed ({narrow.Message} | {wide.Message} | {string.Join(" | ", loader.Log)})");
		if (n is null || w is null)
			return;

		bool MemoryGated()
		{
			memoryAsked = 0;
			var refused = Wait(n.ReadMemoryAsync(0, 4)) is null && memoryAsked == 0;
			var allowed = Wait(w.ReadMemoryAsync(0, 4)) is [9, 8, 7, 6] && memoryAsked == 1;
			return refused && allowed;
		}
		Check(MemoryGated() && !Planted("dk-memory-ungated", MemoryGated), "G1 ReadMemoryAsync gives a /2 plug-in nothing without memory.read and never asks the host; with memory.read it reads (plant: no memory.read check, and the check fails)");

		var none = JsonDocument.Parse("{}").RootElement;
		bool VerbsGated()
		{
			verbsAsked.Clear();
			var peek = Wait(n.SendVerbAsync("peek", none, CancellationToken.None));
			var regs = Wait(n.SendVerbAsync(DebugVerbs.Regs, none, CancellationToken.None));
			var poke = Wait(w.SendVerbAsync("poke 0 1", none, CancellationToken.None));
			var ping = Wait(n.SendVerbAsync("ping", none, CancellationToken.None));
			var widePeek = Wait(w.SendVerbAsync("peek", none, CancellationToken.None));
			var empty = Wait(n.SendVerbAsync(" ", none, CancellationToken.None));
			return !peek.Ok && peek.Status == "permission memory.read not granted" && !regs.Ok && regs.Status == "permission debug not granted"
				&& !poke.Ok && poke.Status == "permission memory.write not granted" && ping.Ok && widePeek.Ok && empty == VerbReply.NotSupported
				&& verbsAsked.SequenceEqual(["ping", "peek"]);
		}
		Check(VerbsGated() && !Planted("dk-verb-ungated", VerbsGated), "G2 SendVerbAsync refuses a verb whose permission was not granted before the host sees it, and passes free and granted verbs on (plant: no verb check, and the check fails)");

		bool DocumentsGated()
		{
			var nd = n.Documents;
			var picked = Wait(nd.PickAsync(CancellationToken.None));
			var opened = Wait(nd.OpenAsync(new FileByteSource(file), CancellationToken.None));
			var refusedWrite = false;
			try
			{
				opened!.Bytes.Write(0, [0xFF]);
			}
			catch (UnauthorizedAccessException)
			{
				refusedWrite = true;
			}
			var saveAs = Wait(nd.Saver.SaveAsAsync(opened!, CancellationToken.None));
			var save = Wait(nd.Saver.SaveAsync(opened!, CancellationToken.None));
			var export = Wait(nd.Saver.ExportPatchAsync(opened!, "bps", CancellationToken.None));
			var diff = nd.Saver.ComputeDiff(opened!);
			var wideDocs = w.Documents;
			return !ReferenceEquals(nd, service) && picked is { ReadOnly: true } && opened is { ReadOnly: true } && refusedWrite
				&& saveAs == SaveOutcome.Refused && save == SaveOutcome.Refused && export == SaveOutcome.Refused && diff.Ranges.Count == 0
				&& ReferenceEquals(wideDocs, service) && File.ReadAllBytes(file).SequenceEqual(original);
		}
		Check(DocumentsGated() && !Planted("dk-documents-writable", DocumentsGated), "G3 with documents.read alone a plug-in gets read-only documents: it can pick, open and diff, and every write, save and patch export is refused; with documents.write it gets the documents service (plant: no documents.write check, and the check fails)");
	}
}

internal sealed class CountingStream(long length) : Stream
{
	public long Served { get; private set; }

	public override bool CanRead => true;

	public override bool CanSeek => false;

	public override bool CanWrite => false;

	public override long Length => length;

	public override long Position { get => Served; set => throw new NotSupportedException(); }

	public override void Flush()
	{
	}

	public override int Read(byte[] buffer, int offset, int count)
	{
		var n = (int)Math.Min(count, length - Served);
		Array.Clear(buffer, offset, n);
		Served += n;
		return n;
	}

	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	public override void SetLength(long value) => throw new NotSupportedException();

	public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}

internal sealed class SampleTapRun(string from, Is2l.Host.HostTapAssistParts parts) : Is2l.Host.ITapAssistRun
{
	public string From => from;

	public bool Tap(Is2l.Host.HostTap tap)
	{
		parts.Hold(1);
		parts.Hold(0);
		parts.Say(from + ": tapped " + tap.X + "," + tap.Y);
		return true;
	}

	public void Cancel(Is2l.Host.HostTapCancel why)
	{
		if (why == Is2l.Host.HostTapCancel.PadPressed)
			parts.Say(from + ": pad");
	}

	public void TextBoxNext(bool on, bool only)
	{
	}

	public Is2l.Host.HostCorner? HintAt => Is2l.Host.HostCorner.TopRight;

	public bool Busy => false;
}

internal sealed class SampleTapAssist(string name, bool broken) : Is2l.Host.ITapAssist
{
	private void Fail()
	{
		if (broken)
			throw new InvalidOperationException(name + " fails");
	}

	public Is2l.Host.ITapAssistRun? Create(Is2l.Host.HostTapAssistParts parts)
	{
		Fail();
		return name == "built-in" ? null : new SampleTapRun(name, parts);
	}

	public bool TextAt(Is2l.Host.HostLuma picture, double x, double y, bool loose)
	{
		Fail();
		return name != "built-in";
	}

	public bool BlockAt(Is2l.Host.HostLuma picture, double x, double y, bool paperOnly)
	{
		Fail();
		return false;
	}

	public Is2l.Host.HostTapDialog? DialogOn(Is2l.Host.HostLuma picture)
	{
		Fail();
		return name == "built-in" ? null : new(0, 0, picture.Width, picture.Height, 200, [(0, 1)]);
	}

	public bool ChoiceBesides(Is2l.Host.HostLuma picture, Is2l.Host.HostTapDialog dialog)
	{
		Fail();
		return false;
	}

	public bool DialogSteady(Is2l.Host.HostLuma before, Is2l.Host.HostLuma now, Is2l.Host.HostTapDialog dialog)
	{
		Fail();
		return before.Width == now.Width;
	}
}

internal sealed class SampleFrames(string name, bool broken) : Is2l.Host.IGameFrameProvider
{
	public IReadOnlyList<Is2l.Host.HostFrameChoice> Choices(string system) => broken ? throw new InvalidOperationException(name + " fails") : [new(Is2l.Host.HostFrames.None, "None"), new("plain", "Plain")];

	public Is2l.Host.HostFrameAnswer Art(Is2l.Host.HostFrameRequest request)
	{
		if (broken)
			throw new InvalidOperationException(name + " fails");
		var w = request.PictureWidth + 4;
		var h = request.PictureHeight + 4;
		return new(new Is2l.Host.HostFrameArt(w, h, new uint[w * h], new Is2l.Host.HostRect(2, 2, request.PictureWidth, request.PictureHeight), 1, name, true), null);
	}
}

