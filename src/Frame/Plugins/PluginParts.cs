using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.Loader;

namespace Isleep2late.Files.Services.Plugins;

public sealed record PartChoice(string Assembly, string Path, string Source, string? PluginId, string? Version);

public sealed record PartIdentity(Version? Version, IReadOnlyList<(string Name, Version Version)> References);

public static class PluginParts
{
	public const string BuiltinFolder = "parts";
	public const string ProbationFile = "parts-probation";
	public const string ProvenFile = "parts-proven";
	public const string FailedFile = "parts-failed";

	private static readonly object Gate = new();
	private static bool hooked;
	private static IReadOnlyList<PartChoice> choices = [];
	private static readonly List<string> Log = [];
	private static readonly List<string> Notes = [];
	private static readonly Dictionary<string, string> Aside = new(StringComparer.OrdinalIgnoreCase);
	private static string? probationRoot;

	public static IReadOnlyList<string> Messages
	{
		get
		{
			lock (Gate)
				return Log.ToArray();
		}
	}

	public static IReadOnlyList<string> Problems
	{
		get
		{
			lock (Gate)
				return Notes.ToArray();
		}
	}

	public static IReadOnlyList<PartChoice> Choices
	{
		get
		{
			lock (Gate)
				return choices;
		}
	}

	public static bool BuiltinPartsShipped => Directory.Exists(Path.Combine(AppContext.BaseDirectory, BuiltinFolder));

	public const string NotYetLive = " This build still carries the built-in copy inside the app, so the replacement is kept but not used yet.";

	public static IReadOnlyList<string> PartAssemblies =>
		BuiltinPlugins.All.Where(p => p.PartAssembly is not null).Select(p => p.PartAssembly!).ToArray();

	private static string Key(string id, string version) => id + " " + version;

	public static string SetAside(string id, string version)
	{
		lock (Gate)
			return Aside.TryGetValue(Key(id, version), out var why) ? " Not used: " + why : "";
	}

	public static PartIdentity? Inspect(string path)
	{
		try
		{
			using var stream = File.OpenRead(path);
			using var pe = new PEReader(stream);
			if (!pe.HasMetadata)
				return null;
			var md = pe.GetMetadataReader();
			if (!md.IsAssembly)
				return null;
			var refs = md.AssemblyReferences.Select(h => md.GetAssemblyReference(h)).Select(r => (md.GetString(r.Name), r.Version)).ToList();
			return new PartIdentity(md.GetAssemblyDefinition().Version, refs);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException or ArgumentException)
		{
			return null;
		}
	}

	public static IReadOnlyList<PartChoice> Choose(IEnumerable<InstalledPlugin> active, string baseDirectory, Func<string, bool> exists,
		Func<string, PartIdentity?>? inspect = null, Func<InstalledPlugin, string?>? skip = null, List<string>? notes = null)
	{
		var candidates = new Dictionary<string, List<InstalledPlugin>>(StringComparer.OrdinalIgnoreCase);
		var all = active.ToList();
		foreach (var name in PartAssemblies)
		{
			var list = new List<InstalledPlugin>();
			foreach (var p in all.Where(p => p.Manifest.Kind == PluginKind.Part && string.Equals(p.Manifest.Part, name, StringComparison.OrdinalIgnoreCase) && p.Manifest.Assembly is not null)
				.OrderByDescending(p => PluginVersion.Parse(p.Manifest.Version)))
			{
				if (!exists(p.FilePath(p.Manifest.Assembly!)))
					continue;
				if (skip?.Invoke(p) is { } why)
				{
					notes?.Add($"{p.Manifest.Name} {p.Manifest.Version}: {why}");
					continue;
				}
				list.Add(p);
			}
			candidates[name] = list;
		}
		var at = PartAssemblies.ToDictionary(n => n, _ => 0, StringComparer.OrdinalIgnoreCase);
		var result = new List<PartChoice>();
		for (var pass = 0; pass < 64; pass++)
		{
			result = [];
			foreach (var name in PartAssemblies)
			{
				if (at[name] < candidates[name].Count)
				{
					var plugin = candidates[name][at[name]];
					result.Add(new PartChoice(name, plugin.FilePath(plugin.Manifest.Assembly!), PluginRow.SourceInstalled, plugin.Manifest.Id, plugin.Manifest.Version));
					continue;
				}
				var builtin = Path.Combine(baseDirectory, BuiltinFolder, name + ".dll");
				if (exists(builtin))
					result.Add(new PartChoice(name, builtin, PluginRow.SourceBuiltIn, null, null));
			}
			if (inspect is null)
				break;
			var seen = result.ToDictionary(c => c.Assembly, c => inspect(c.Path), StringComparer.OrdinalIgnoreCase);
			var dropped = false;
			foreach (var choice in result.Where(c => c.PluginId is not null))
			{
				if (seen[choice.Assembly] is not { } identity)
					continue;
				foreach (var (refName, refVersion) in identity.References)
				{
					if (string.Equals(refName, choice.Assembly, StringComparison.OrdinalIgnoreCase) || !seen.TryGetValue(refName, out var other) || other?.Version is not { } have || refVersion <= have)
						continue;
					var plugin = candidates[choice.Assembly][at[choice.Assembly]];
					var why = $"it was built against {refName} {refVersion}, and {refName} {have} is the one in use; the next choice for {choice.Assembly} is used instead";
					notes?.Add($"{plugin.Manifest.Name} {plugin.Manifest.Version}: {why}");
					lock (Gate)
						Aside[Key(plugin.Manifest.Id, plugin.Manifest.Version)] = why + ".";
					at[choice.Assembly]++;
					dropped = true;
					break;
				}
				if (dropped)
					break;
			}
			if (!dropped)
				break;
		}
		return result;
	}

	private static HashSet<string> Lines(string path)
	{
		var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		if (File.Exists(path))
		{
			foreach (var line in File.ReadAllLines(path))
			{
				if (line.Trim().Length > 0)
					set.Add(line.Trim());
			}
		}
		return set;
	}

	public static IReadOnlySet<string> Settle(string root)
	{
		var failed = Lines(Path.Combine(root, FailedFile));
		var pending = Lines(Path.Combine(root, ProbationFile));
		if (pending.Count > 0)
		{
			failed.UnionWith(pending);
			File.WriteAllLines(Path.Combine(root, FailedFile), failed.OrderBy(x => x, StringComparer.OrdinalIgnoreCase));
			File.Delete(Path.Combine(root, ProbationFile));
		}
		return failed;
	}

	public static IReadOnlyList<PartChoice> ChooseOnProbation(PluginRegistry registry, string baseDirectory, Func<string, bool> exists, Func<string, PartIdentity?>? inspect, bool probe, List<string> notes)
	{
		var root = registry.Store.Root;
		var failed = probe ? Settle(root) : Lines(Path.Combine(root, FailedFile));
		const string stopped = "it did not let the app start last time, so the built-in part is used. Turn it off and on again in Plug-ins to try it once more, or remove it.";
		var chosen = Choose(registry.Active(PluginKind.Part), baseDirectory, exists, inspect, p =>
		{
			if (!failed.Contains(Key(p.Manifest.Id, p.Manifest.Version)))
				return null;
			lock (Gate)
				Aside[Key(p.Manifest.Id, p.Manifest.Version)] = stopped;
			return stopped;
		}, notes);
		if (probe)
		{
			var proven = Lines(Path.Combine(root, ProvenFile));
			var unproven = chosen.Where(c => c.PluginId is not null).Select(c => Key(c.PluginId!, c.Version!)).Where(k => !proven.Contains(k)).ToList();
			if (unproven.Count > 0)
				File.WriteAllLines(Path.Combine(root, ProbationFile), unproven);
		}
		return chosen;
	}

	public static void ConfirmIn(string root)
	{
		var path = Path.Combine(root, ProbationFile);
		var pending = Lines(path);
		if (pending.Count == 0)
			return;
		var proven = Lines(Path.Combine(root, ProvenFile));
		proven.UnionWith(pending);
		File.WriteAllLines(Path.Combine(root, ProvenFile), proven.OrderBy(x => x, StringComparer.OrdinalIgnoreCase));
		File.Delete(path);
	}

	public static void Confirm()
	{
		string? root;
		lock (Gate)
		{
			root = probationRoot;
			probationRoot = null;
		}
		if (root is null)
			return;
		try
		{
			ConfirmIn(root);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			lock (Gate)
				Log.Add("parts: the start could not be recorded: " + ex.Message);
		}
	}

	public static void Forgive(PluginStore store, string id)
	{
		lock (Gate)
		{
			foreach (var key in Aside.Keys.Where(k => k.StartsWith(id + " ", StringComparison.OrdinalIgnoreCase)).ToList())
				Aside.Remove(key);
		}
		try
		{
			var path = Path.Combine(store.Root, FailedFile);
			var failed = Lines(path);
			if (failed.RemoveWhere(k => k.StartsWith(id + " ", StringComparison.OrdinalIgnoreCase)) == 0)
				return;
			if (failed.Count == 0)
				File.Delete(path);
			else
				File.WriteAllLines(path, failed.OrderBy(x => x, StringComparer.OrdinalIgnoreCase));
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
		}
	}

	public static string StartFailureNote()
	{
		var used = Choices.Where(c => c.PluginId is not null).Select(c => $"{c.PluginId} {c.Version} ({c.Assembly})").ToList();
		return used.Count == 0 ? "" : $"A part plug-in is in use: {string.Join(", ", used)}. The next start uses the built-in part instead; to remove the plug-in now, run the app with --remove-plugin <id>.";
	}

	public static void Hook(Func<PluginRegistry> registry, bool probe = false)
	{
		var subscribe = false;
		lock (Gate)
		{
			try
			{
				choices = Choose([], AppContext.BaseDirectory, File.Exists);
			}
			catch (Exception ex)
			{
				Log.Add("parts: " + ex.Message);
				choices = [];
			}
			if (!hooked)
			{
				hooked = true;
				subscribe = true;
			}
		}
		if (subscribe)
			AssemblyLoadContext.Default.Resolving += Resolve;
		try
		{
			var reg = registry();
			var notes = new List<string>();
			var chosen = ChooseOnProbation(reg, AppContext.BaseDirectory, File.Exists, Inspect, probe, notes);
			lock (Gate)
			{
				choices = chosen;
				Notes.Clear();
				Notes.AddRange(notes);
				Log.AddRange(notes.Select(n => "parts: " + n));
				probationRoot = probe ? reg.Store.Root : null;
			}
		}
		catch (Exception ex)
		{
			lock (Gate)
			{
				var line = $"the plug-in parts could not be read ({ex.GetType().Name}: {PluginStore.Reason((ex.InnerException ?? ex).Message)}); the built-in parts are used";
				Log.Add("parts: " + line);
				Notes.Add(line);
			}
		}
	}

	private static Assembly? Resolve(AssemblyLoadContext context, AssemblyName name)
	{
		PartChoice? choice;
		lock (Gate)
			choice = choices.FirstOrDefault(c => string.Equals(c.Assembly, name.Name, StringComparison.OrdinalIgnoreCase));
		if (choice is null)
			return null;
		string why;
		try
		{
			var found = AssemblyName.GetAssemblyName(choice.Path);
			why = Mismatch(found, name);
			if (why.Length == 0)
			{
				var asm = context.LoadFromAssemblyPath(choice.Path);
				lock (Gate)
					Log.Add($"{choice.Assembly} {asm.GetName().Version} from {choice.Source}{(choice.PluginId is null ? "" : " plug-in " + choice.PluginId)}");
				return asm;
			}
		}
		catch (Exception ex) when (ex is IOException or BadImageFormatException or FileLoadException or ArgumentException or UnauthorizedAccessException)
		{
			why = PluginStore.Reason(ex.Message);
		}
		lock (Gate)
			Log.Add($"{choice.Assembly}: the {choice.Source} copy did not load ({why})");
		if (choice.PluginId is null)
			return null;
		var fallback = Path.Combine(AppContext.BaseDirectory, BuiltinFolder, choice.Assembly + ".dll");
		if (!File.Exists(fallback))
			return null;
		var builtin = context.LoadFromAssemblyPath(fallback);
		lock (Gate)
			Log.Add($"{choice.Assembly} {builtin.GetName().Version} from {PluginRow.SourceBuiltIn} instead");
		return builtin;
	}

	public static string Mismatch(AssemblyName found, AssemblyName wanted)
	{
		if (!string.Equals(found.Name, wanted.Name, StringComparison.OrdinalIgnoreCase))
			return $"the file is the assembly {found.Name}, not {wanted.Name}";
		if (wanted.Version is { } need && (found.Version ?? new Version(0, 0)) < need)
			return $"it is version {found.Version}, older than the {need} this frame was built against";
		return "";
	}
}
