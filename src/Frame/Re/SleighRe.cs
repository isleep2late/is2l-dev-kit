using System.Runtime.InteropServices;
using System.Text.Json;
using Isleep2late.Plugins;

namespace Isleep2late.Files.Services.Re;

public sealed unsafe class SleighRe : IRe, IDisposable
{
	public const string LibraryEnv = "IS2L_SLEIGH_LIB";

	internal static bool ProofIgnoreCancel;
	internal static bool ProofDropPspec;
	internal static bool ProofDropLimit;

	readonly nint _lib;
	readonly delegate* unmanaged<uint> _apiVersion;
	readonly delegate* unmanaged<byte*, int> _caps;
	readonly delegate* unmanaged<byte*, byte*, byte*, nint*, int> _open;
	readonly delegate* unmanaged<nint, void> _close;
	readonly delegate* unmanaged<nint> _cancelNew;
	readonly delegate* unmanaged<nint, void> _cancelSet;
	readonly delegate* unmanaged<nint, void> _cancelFree;
	readonly delegate* unmanaged<nint, Host*, ulong, uint, Limits*, nint, nint*, nuint*, int> _disasm;
	readonly delegate* unmanaged<nint, Host*, ulong, uint, Limits*, nint, nint*, nuint*, int> _pcode;
	readonly delegate* unmanaged<nint, Host*, ulong, byte*, Limits*, nint, nint*, nuint*, int> _decompile;
	readonly delegate* unmanaged<nint, void> _free;
	readonly List<string> _loaded = [];

	[StructLayout(LayoutKind.Sequential)]
	struct Host
	{
		public uint StructSize;
		public nint User;
		public delegate* unmanaged<nint, ulong, byte*, nuint, int> ReadBytes;
		public delegate* unmanaged<nint, ulong, byte*> SymbolAt;
		public fixed long Reserved[8];
	}

	[StructLayout(LayoutKind.Sequential)]
	struct Limits
	{
		public uint TimeoutMs;
		public uint MaxMemoryMb;
		public uint MaxInstructions;
	}

	[StructLayout(LayoutKind.Sequential)]
	struct NativeCaps
	{
		public uint StructSize, Version, HasDisasm, HasPcode, HasDecompiler, MaxInstructions;
		public fixed uint Reserved[8];
	}

	sealed class Language(nint handle, string id, SleighRe owner) : IReLanguage
	{
		public nint Handle = handle;
		public string Id { get; } = id;
		public void Dispose()
		{
			var h = Interlocked.Exchange(ref Handle, 0);
			if (h != 0) owner._close(h);
		}
	}

	SleighRe(nint lib)
	{
		_lib = lib;
		nint E(string n) => NativeLibrary.GetExport(lib, n);
		_apiVersion = (delegate* unmanaged<uint>)E("is2l_sleigh_api_version");
		_caps = (delegate* unmanaged<byte*, int>)E("is2l_sleigh_caps");
		_open = (delegate* unmanaged<byte*, byte*, byte*, nint*, int>)E("is2l_sleigh_open_language");
		_close = (delegate* unmanaged<nint, void>)E("is2l_sleigh_close_language");
		_cancelNew = (delegate* unmanaged<nint>)E("is2l_sleigh_cancel_new");
		_cancelSet = (delegate* unmanaged<nint, void>)E("is2l_sleigh_cancel_set");
		_cancelFree = (delegate* unmanaged<nint, void>)E("is2l_sleigh_cancel_free");
		_disasm = (delegate* unmanaged<nint, Host*, ulong, uint, Limits*, nint, nint*, nuint*, int>)E("is2l_sleigh_disasm");
		_pcode = (delegate* unmanaged<nint, Host*, ulong, uint, Limits*, nint, nint*, nuint*, int>)E("is2l_sleigh_pcode");
		_decompile = (delegate* unmanaged<nint, Host*, ulong, byte*, Limits*, nint, nint*, nuint*, int>)E("is2l_sleigh_decompile");
		_free = (delegate* unmanaged<nint, void>)E("is2l_sleigh_free");
	}

	public static IEnumerable<string> Candidates()
	{
		if (Environment.GetEnvironmentVariable(LibraryEnv) is { Length: > 0 } env) yield return env;
		var name = OperatingSystem.IsWindows() ? "is2l_sleigh.dll" : OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() ? "libis2l_sleigh.dylib" : "libis2l_sleigh.so";
		yield return Path.Combine(AppContext.BaseDirectory, name);
		yield return name;
	}

	public static SleighRe? TryLoad(out string why)
	{
		if (OperatingSystem.IsIOS() || OperatingSystem.IsTvOS() || OperatingSystem.IsMacCatalyst())
		{
			var main = NativeLibrary.GetMainProgramHandle();
			if (NativeLibrary.TryGetExport(main, "is2l_sleigh_api_version", out _))
			{
				var re = new SleighRe(main);
				if (re._apiVersion() == 1) { why = ""; return re; }
			}
		}
		foreach (var c in Candidates())
		{
			if (!NativeLibrary.TryLoad(c, out var lib)) continue;
			try
			{
				var re = new SleighRe(lib);
				if (re._apiVersion() != 1) { why = "The decompiler library is a different version than this app expects."; return null; }
				why = "";
				return re;
			}
			catch (EntryPointNotFoundException)
			{
				NativeLibrary.Free(lib);
			}
		}
		why = "The decompiler library is not installed with this build.";
		return null;
	}

	public ReCaps Caps
	{
		get
		{
			var c = new NativeCaps { StructSize = (uint)sizeof(NativeCaps) };
			if (_caps((byte*)&c) != 0) return new ReCaps(0, false, false, false, 0, []);
			lock (_loaded) return new ReCaps((int)c.Version, c.HasDisasm != 0, c.HasPcode != 0, c.HasDecompiler != 0, (int)c.MaxInstructions, _loaded.ToArray());
		}
	}

	static byte* Utf8(string? s, List<nint> keep)
	{
		if (s is null) return null;
		var p = Marshal.StringToCoTaskMemUTF8(s);
		keep.Add(p);
		return (byte*)p;
	}

	public Task<ReResult<IReLanguage>> OpenLanguageAsync(string slaPath, string pspecPath, string cspecPath, CancellationToken cancellationToken) =>
		Task.Run(() =>
		{
			cancellationToken.ThrowIfCancellationRequested();
			var keep = new List<nint>();
			try
			{
				nint h = 0;
				var st = (ReStatus)_open(Utf8(slaPath, keep), Utf8(ProofDropPspec || string.IsNullOrEmpty(pspecPath) ? null : pspecPath, keep), Utf8(string.IsNullOrEmpty(cspecPath) ? null : cspecPath, keep), &h);
				if (st != ReStatus.Ok || h == 0) return new ReResult<IReLanguage>(st == ReStatus.Ok ? ReStatus.Error : st, null, "That processor description could not be opened.");
				var id = Path.GetFileNameWithoutExtension(slaPath);
				lock (_loaded) if (!_loaded.Contains(id)) _loaded.Add(id);
				return new ReResult<IReLanguage>(ReStatus.Ok, new Language(h, id, this), null);
			}
			finally { foreach (var p in keep) Marshal.FreeCoTaskMem(p); }
		}, cancellationToken);

	[UnmanagedCallersOnly]
	static int ReadThunk(nint user, ulong addr, byte* dst, nuint len)
	{
		try
		{
			var bytes = (IReBytes)GCHandle.FromIntPtr(user).Target!;
			return bytes.Read(addr, new Span<byte>(dst, checked((int)len)));
		}
		catch { return -1; }
	}

	delegate int Call(nint lang, Host* host, Limits* limits, nint cancel, nint* outp, nuint* len);

	ReResult<string> Invoke(IReLanguage language, IReBytes bytes, ReLimits limits, CancellationToken ct, Call call)
	{
		if (language is not Language l || l.Handle == 0) return new(ReStatus.BadLanguage, null, "The language is closed.");
		var gch = GCHandle.Alloc(bytes);
		var cancel = _cancelNew();
		var reg = ProofIgnoreCancel ? default : ct.Register(() => _cancelSet(cancel));
		try
		{
			var host = new Host { StructSize = (uint)sizeof(Host), User = GCHandle.ToIntPtr(gch), ReadBytes = &ReadThunk };
			var lim = new Limits { TimeoutMs = (uint)Math.Max(0, limits.TimeoutMs), MaxMemoryMb = (uint)Math.Max(0, limits.MaxMemoryMb), MaxInstructions = ProofDropLimit ? 0u : (uint)Math.Max(0, limits.MaxInstructions) };
			nint outp = 0;
			nuint len = 0;
			var st = (ReStatus)call(l.Handle, &host, &lim, cancel, &outp, &len);
			string? text = null;
			if (outp != 0)
			{
				text = Marshal.PtrToStringUTF8(outp, checked((int)len));
				_free(outp);
			}
			return new(st, text, st == ReStatus.Ok ? null : Explain(st));
		}
		finally
		{
			reg.Dispose();
			_cancelFree(cancel);
			gch.Free();
		}
	}

	public static string Explain(ReStatus st) => st switch
	{
		ReStatus.Cancelled => "Stopped.",
		ReStatus.Limit => "Stopped at the time or size limit; the part shown so far is complete.",
		ReStatus.Unsupported => "This build cannot do that yet.",
		ReStatus.BadLanguage => "That processor description could not be used.",
		ReStatus.BadAddress => "There is no readable code at that address.",
		ReStatus.Error => "The decompiler hit an error.",
		_ => "",
	};

	public Task<ReResult<IReadOnlyList<ReInstruction>>> DisasmAsync(IReLanguage language, IReBytes bytes, ulong address, ReOptions options, ReLimits limits, CancellationToken cancellationToken) =>
		Task.Run(() =>
		{
			var count = (uint)Math.Max(1, options.Count);
			var r = Invoke(language, bytes, limits, cancellationToken, (h, host, lim, c, o, n) => _disasm(h, host, address, count, lim, c, o, n));
			return new ReResult<IReadOnlyList<ReInstruction>>(r.Status, r.Value is null ? null : ParseInstructions(r.Value), r.Message);
		});

	public Task<ReResult<IReadOnlyList<RePcodeOp>>> LiftPcodeAsync(IReLanguage language, IReBytes bytes, ulong address, ReOptions options, ReLimits limits, CancellationToken cancellationToken) =>
		Task.Run(() =>
		{
			var count = (uint)Math.Max(1, options.Count);
			var r = Invoke(language, bytes, limits, cancellationToken, (h, host, lim, c, o, n) => _pcode(h, host, address, count, lim, c, o, n));
			return new ReResult<IReadOnlyList<RePcodeOp>>(r.Status, r.Value is null ? null : ParsePcode(r.Value), r.Message);
		});

	public Task<ReResult<(IReadOnlyList<ReInstruction> Instructions, IReadOnlyList<RePcodeOp> Pcode)>> DisasmWithPcodeAsync(IReLanguage language, IReBytes bytes, ulong address, ReOptions options, ReLimits limits, CancellationToken cancellationToken) =>
		Task.Run(() =>
		{
			var count = (uint)Math.Max(1, options.Count);
			var r = Invoke(language, bytes, limits, cancellationToken, (h, host, lim, c, o, n) => _pcode(h, host, address, count, lim, c, o, n));
			return new ReResult<(IReadOnlyList<ReInstruction>, IReadOnlyList<RePcodeOp>)>(r.Status, r.Value is null ? default : (ParseInstructions(r.Value), ParsePcode(r.Value)), r.Message);
		});

	public Task<ReResult<string>> DecompileAsync(IReLanguage language, IReBytes bytes, ulong address, ReOptions options, ReLimits limits, CancellationToken cancellationToken) =>
		Task.Run(() =>
		{
			var keep = new List<nint>();
			try
			{
				var spec = Utf8(options.CompilerSpec, keep);
				return Invoke(language, bytes, limits, cancellationToken, (h, host, lim, c, o, n) => _decompile(h, host, address, spec, lim, c, o, n));
			}
			finally { foreach (var p in keep) Marshal.FreeCoTaskMem(p); }
		});

	public static IReadOnlyList<ReInstruction> ParseInstructions(string json)
	{
		var list = new List<ReInstruction>();
		using var doc = JsonDocument.Parse(json);
		foreach (var e in doc.RootElement.EnumerateArray())
		{
			if (e.TryGetProperty("error", out _)) break;
			list.Add(new ReInstruction(e.GetProperty("addr").GetUInt64(), e.GetProperty("length").GetInt32(), e.GetProperty("mnemonic").GetString() ?? "", e.GetProperty("operands").GetString() ?? "", []));
		}
		return list;
	}

	static string Var(JsonElement v) => $"({v.GetProperty("space").GetString()},0x{v.GetProperty("offset").GetUInt64():x},{v.GetProperty("size").GetInt32()})";

	public static IReadOnlyList<RePcodeOp> ParsePcode(string json)
	{
		var list = new List<RePcodeOp>();
		using var doc = JsonDocument.Parse(json);
		foreach (var e in doc.RootElement.EnumerateArray())
		{
			if (e.TryGetProperty("error", out _) || !e.TryGetProperty("pcode", out var ops)) continue;
			var addr = e.GetProperty("addr").GetUInt64();
			var seq = 0;
			foreach (var op in ops.EnumerateArray())
			{
				var text = (op.TryGetProperty("out", out var o) ? Var(o) + " = " : "") + op.GetProperty("op").GetString() + " " + string.Join(", ", op.GetProperty("in").EnumerateArray().Select(Var));
				list.Add(new RePcodeOp(addr, seq++, text.TrimEnd()));
			}
		}
		return list;
	}

	public void Dispose() { }
}

public sealed class ArrayBytes(ulong baseAddress, byte[] data) : IReBytes
{
	public int Read(ulong address, Span<byte> destination)
	{
		destination.Clear();
		if (address < baseAddress) return 0;
		var off = address - baseAddress;
		if (off >= (ulong)data.Length) return 0;
		var n = (int)Math.Min((ulong)destination.Length, (ulong)data.Length - off);
		data.AsSpan((int)off, n).CopyTo(destination);
		return destination.Length;
	}

	public string? SymbolAt(ulong address) => null;
}
