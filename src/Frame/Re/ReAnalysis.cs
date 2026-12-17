using System.Buffers.Binary;
using System.Globalization;
using Isleep2late.Plugins;

namespace Isleep2late.Files.Services.Re;

public enum ReFlow { Fall, Jump, CondJump, Call, IndirectCall, Return, IndirectJump }

public sealed record ReStep(ReInstruction Instruction, ReFlow Flow, bool FallsThrough, IReadOnlyList<ulong> Targets, IReadOnlyList<(ulong Address, string Kind, int Size)> Data);

public sealed record RePrologue(int Align, uint Mask, uint Value, int Width, bool Thumb, string Name);

public static class ReProcessor
{
	static readonly RePrologue[] X64 =
	[
		new(1, 0xFFFFFFFF, 0xFA1E0FF3, 4, false, "endbr64"),
		new(1, 0x00FFFFFF, 0x00E58948, 4, false, "push rbp; mov rbp,rsp"),
	];

	static readonly RePrologue[] X86 =
	[
		new(1, 0xFFFFFFFF, 0xFB1E0FF3, 4, false, "endbr32"),
		new(1, 0x00FFFFFF, 0x00E58955, 4, false, "push ebp; mov ebp,esp"),
		new(1, 0x00FFFFFF, 0x00EC8B55, 4, false, "push ebp; mov ebp,esp"),
	];

	static readonly RePrologue[] Aarch64 =
	[
		new(4, 0xFFC07FFF, 0xA9807BFD, 4, false, "stp x29,x30,[sp,#-n]!"),
		new(4, 0xFFFFFFFF, 0xD503233F, 4, false, "paciasp"),
	];

	static readonly RePrologue[] Arm =
	[
		new(4, 0xFFFF4000, 0xE92D4000, 4, false, "push {...,lr}"),
		new(2, 0x0000FF00, 0x0000B500, 2, true, "push {...,lr}"),
	];

	static readonly RePrologue[] Mips =
	[
		new(4, 0xFFFF8000, 0x27BD8000, 4, false, "addiu sp,sp,-n"),
	];

	static readonly RePrologue[] Ppc =
	[
		new(4, 0xFFFF8000, 0x94218000, 4, false, "stwu r1,-n(r1)"),
		new(4, 0xFFFFFFFF, 0x7C0802A6, 4, false, "mflr r0"),
	];

	static readonly RePrologue[] M68k =
	[
		new(2, 0xFFFF0000, 0x4E560000, 4, false, "link a6,#-n"),
		new(2, 0xFFFF0000, 0x48E70000, 4, false, "movem.l ...,-(sp)"),
	];

	static readonly RePrologue[] RiscV =
	[
		new(2, 0x800FFFFF, 0x80010113, 4, false, "addi sp,sp,-n"),
		new(2, 0x0000FF83, 0x00001101, 2, false, "c.addi sp,-n"),
		new(2, 0x0000EF83, 0x00006101, 2, false, "c.addi16sp"),
	];

	public static IReadOnlyList<RePrologue> Prologues(string languageId) => languageId.Split(':')[0] switch
	{
		"x86" when languageId.Contains(":64:") => X64,
		"x86" => X86,
		"AARCH64" => Aarch64,
		"ARM" => Arm,
		"MIPS" => Mips,
		"PowerPC" => Ppc,
		"68000" => M68k,
		"RISCV" => RiscV,
		_ => []
	};

	public static bool BigEndian(string languageId) => languageId.Contains(":BE:");

	public static int PointerSize(string languageId)
	{
		var parts = languageId.Split(':');
		return parts.Length > 2 && int.TryParse(parts[2], out var bits) ? Math.Max(2, bits / 8) : 4;
	}

	public static int CodeAlign(string languageId) => languageId.Split(':')[0] switch
	{
		"AARCH64" or "MIPS" or "PowerPC" => 4,
		"ARM" or "68000" or "RISCV" => 2,
		_ => 1
	};
}

public sealed record RePcodeArg(string Space, ulong Offset, int Size);

public static class RePcodeText
{
	public static (string Op, RePcodeArg? Out, List<RePcodeArg> In) Parse(string text)
	{
		RePcodeArg? output = null;
		var rest = text;
		var eq = text.IndexOf(" = ", StringComparison.Ordinal);
		if (eq > 0 && text.StartsWith('('))
		{
			output = Arg(text[..eq]);
			rest = text[(eq + 3)..];
		}
		var sp = rest.IndexOf(' ');
		var op = sp < 0 ? rest : rest[..sp];
		var inputs = new List<RePcodeArg>();
		var i = sp < 0 ? rest.Length : sp;
		while (i < rest.Length)
		{
			var open = rest.IndexOf('(', i);
			if (open < 0) break;
			var close = rest.IndexOf(')', open);
			if (close < 0) break;
			if (Arg(rest[open..(close + 1)]) is { } a) inputs.Add(a);
			i = close + 1;
		}
		return (op, output, inputs);
	}

	static RePcodeArg? Arg(string t)
	{
		var parts = t.Trim().TrimStart('(').TrimEnd(')').Split(',');
		if (parts.Length != 3) return null;
		var off = parts[1].StartsWith("0x", StringComparison.Ordinal) ? parts[1][2..] : parts[1];
		if (!ulong.TryParse(off, NumberStyles.HexNumber, null, out var o)) return null;
		return int.TryParse(parts[2], out var size) ? new RePcodeArg(parts[0], o, size) : null;
	}

	public static bool IsInternal(string space) => space is "const" or "unique" or "register" or "join" or "iop" or "fspec";
}

public sealed partial class ReProject
{
	public const int PrologueScanLimit = 64 << 20;
	public const int MaxStrings = 200000;

	readonly Dictionary<ulong, ulong> _owner = [];
	readonly Dictionary<ulong, List<ReXref>> _xrefsTo = [];
	readonly Dictionary<ulong, List<ReXref>> _xrefsFrom = [];

	public List<ReString> Strings { get; } = [];

	public ulong OwnerOf(ulong address) => _owner.TryGetValue(address, out var f) ? f : ulong.MaxValue;

	void AddXref(ulong from, ulong to, string kind)
	{
		var x = new ReXref(from, to, kind);
		Xrefs.Add(x);
		if (!_xrefsTo.TryGetValue(to, out var a)) _xrefsTo[to] = a = [];
		a.Add(x);
		if (!_xrefsFrom.TryGetValue(from, out var b)) _xrefsFrom[from] = b = [];
		b.Add(x);
	}

	public async Task<IReadOnlyList<ReStep>?> DecodeStepsAsync(ulong pc, int count, bool thumb, CancellationToken ct)
	{
		var lang = thumb ? _thumb : _language;
		var id = thumb ? ThumbLanguage?.Id : Language?.Id;
		if (lang is null || id is null) return null;
		var opts = new ReOptions(id) { Count = count };
		IReadOnlyList<ReInstruction> list;
		IReadOnlyList<RePcodeOp> pcode;
		if (_re is SleighRe sleigh)
		{
			var both = await sleigh.DisasmWithPcodeAsync(lang, Image, pc, opts, ReLimits.Default, ct);
			if (both.Value.Instructions is not { Count: > 0 } l1) return null;
			list = l1;
			pcode = both.Value.Pcode ?? [];
		}
		else
		{
			var d = await _re.DisasmAsync(lang, Image, pc, opts, ReLimits.Default, ct);
			if (d.Value is not { Count: > 0 } l2) return null;
			list = l2;
			var p = await _re.LiftPcodeAsync(lang, Image, pc, opts with { Count = list.Count }, ReLimits.Default, ct);
			pcode = p.Value ?? [];
		}
		var byAddr = new Dictionary<ulong, List<string>>();
		foreach (var op in pcode)
		{
			if (!byAddr.TryGetValue(op.Address, out var l)) byAddr[op.Address] = l = [];
			l.Add(op.Text);
		}
		var steps = new List<ReStep>(list.Count);
		foreach (var ins in list) steps.Add(Classify(ins, byAddr.TryGetValue(ins.Address, out var ops) ? ops : [], id));
		return steps;
	}

	ReStep Classify(ReInstruction ins, List<string> ops, string languageId)
	{
		var next = ins.Address + (ulong)ins.Length;
		var flow = ReFlow.Fall;
		var internalCond = false;
		var targets = new List<ulong>();
		var data = new List<(ulong, string, int)>();
		var ptr = ReProcessor.PointerSize(languageId);
		foreach (var text in ops)
		{
			var (op, output, inputs) = RePcodeText.Parse(text);
			var first = inputs.Count > 0 ? inputs[0] : null;
			switch (op)
			{
				case "CALL":
					flow = Max(flow, ReFlow.Call);
					if (first is { } c && c.Space != "const") targets.Add(c.Offset);
					continue;
				case "CALLIND":
					flow = Max(flow, ReFlow.IndirectCall);
					continue;
				case "RETURN":
					flow = Max(flow, ReFlow.Return);
					continue;
				case "BRANCHIND":
					flow = Max(flow, ReFlow.IndirectJump);
					continue;
				case "BRANCH":
					if (first is { Space: "const" }) continue;
					if (first is { } b) { targets.Add(b.Offset); flow = Max(flow, ReFlow.Jump); }
					continue;
				case "CBRANCH":
					if (first is { Space: "const" }) { internalCond = true; continue; }
					if (first is { } cb) { targets.Add(cb.Offset); flow = Max(flow, ReFlow.CondJump); }
					continue;
			}
			if (output is { } o && !RePcodeText.IsInternal(o.Space)) data.Add((o.Offset, "write", o.Size));
			foreach (var a in inputs)
			{
				if (!RePcodeText.IsInternal(a.Space)) data.Add((a.Offset, "read", a.Size));
				else if (a.Space == "const" && a.Size >= Math.Min(ptr, 4) && a.Offset >= 0x100 && Image.SegmentAt(a.Offset) is not null) data.Add((a.Offset, "ptr", a.Size));
			}
		}
		var falls = flow switch
		{
			ReFlow.Fall or ReFlow.CondJump or ReFlow.Call or ReFlow.IndirectCall => true,
			_ => internalCond
		};
		if (flow == ReFlow.Jump && targets.All(t => t == next)) { flow = ReFlow.Fall; falls = true; }
		if (flow == ReFlow.Fall && ops.Count == 0 && ins.Flows.Any(t => t != next))
		{
			targets.AddRange(ins.Flows.Where(t => t != next));
			flow = ins.Flows.Contains(next) ? ReFlow.CondJump : ReFlow.Jump;
			falls = ins.Flows.Contains(next);
		}
		return new ReStep(ins, flow, falls, targets.Distinct().ToList(), data);
	}

	static ReFlow Max(ReFlow a, ReFlow b)
	{
		static int Rank(ReFlow f) => f switch
		{
			ReFlow.Fall => 0,
			ReFlow.CondJump => 1,
			ReFlow.Jump => 2,
			ReFlow.IndirectJump => 3,
			ReFlow.Return => 4,
			ReFlow.IndirectCall => 5,
			ReFlow.Call => 6,
			_ => 0
		};
		return Rank(b) > Rank(a) ? b : a;
	}

	ulong? ReadPointer(ulong address, int size)
	{
		if (size is not (2 or 4 or 8)) return null;
		Span<byte> b = stackalloc byte[8];
		if (Image.DataOffsetOf(address) < 0) return null;
		if (Image.Read(address, b[..size]) != size) return null;
		var be = Image.BigEndian || (Language is { } l && ReProcessor.BigEndian(l.Id));
		return size switch
		{
			2 => be ? BinaryPrimitives.ReadUInt16BigEndian(b) : BinaryPrimitives.ReadUInt16LittleEndian(b),
			4 => be ? BinaryPrimitives.ReadUInt32BigEndian(b) : BinaryPrimitives.ReadUInt32LittleEndian(b),
			_ => be ? BinaryPrimitives.ReadUInt64BigEndian(b) : BinaryPrimitives.ReadUInt64LittleEndian(b),
		};
	}

	bool PrologueAt(ulong address, bool thumb)
	{
		if (Language is null) return false;
		var id = thumb && ThumbLanguage is { } t ? t.Id : Language.Id;
		var be = ReProcessor.BigEndian(id);
		Span<byte> b = stackalloc byte[4];
		foreach (var p in ReProcessor.Prologues(Language.Id))
		{
			if (p.Thumb != thumb) continue;
			if (address % (ulong)p.Align != 0) continue;
			if (Image.Read(address, b[..p.Width]) != p.Width) continue;
			uint w = p.Width == 2
				? (be ? BinaryPrimitives.ReadUInt16BigEndian(b) : BinaryPrimitives.ReadUInt16LittleEndian(b))
				: (be ? BinaryPrimitives.ReadUInt32BigEndian(b) : BinaryPrimitives.ReadUInt32LittleEndian(b));
			if ((w & p.Mask) == p.Value) return true;
		}
		return false;
	}

	async Task<bool> GuessThumbAsync(ulong address, bool callerThumb, CancellationToken ct)
	{
		if (!Interworking) return _language is null && _thumb is not null;
		if (ThumbHints.Contains(address)) return true;
		if ((address & 1) != 0 || (address & 2) != 0) return true;
		var armPro = PrologueAt(address, false);
		var thumbPro = PrologueAt(address, true);
		if (armPro != thumbPro) return thumbPro;
		var a = await DecodeStepsAsync(address, 6, false, ct);
		var t = await DecodeStepsAsync(address, 6, true, ct);
		int Score(IReadOnlyList<ReStep>? s) => s is null ? 0 : s.TakeWhile((x, i) => i == 0 || s[i - 1].FallsThrough).Count();
		var sa = Score(a);
		var st = Score(t);
		return st == sa ? callerThumb : st > sa;
	}

	public async Task<ReStatus> AnalyzeAsync(IProgress<double>? progress, CancellationToken ct)
	{
		if (_language is null && _thumb is null) return ReStatus.BadLanguage;
		Functions.Clear();
		Xrefs.Clear();
		_owner.Clear();
		_xrefsTo.Clear();
		_xrefsFrom.Clear();
		FindStrings();
		var queue = new Queue<(ulong Address, bool? Thumb, string? Name, string Source, bool CallerThumb)>();
		var queued = new HashSet<ulong>();
		void Seed(ulong a, bool? thumb, string? name, string source, bool callerThumb = false)
		{
			if (Interworking && (a & 1) != 0) { a &= ~1UL; thumb = true; }
			if (Image.SegmentAt(a) is not { Exec: true }) return;
			if (Functions.Count + queue.Count >= MaxFunctions || !queued.Add(a)) return;
			queue.Enqueue((a, thumb, name, source, callerThumb));
		}
		var entryThumb = Image.Format == "elf" && Interworking && Image.LanguageId == ThumbLanguage?.Id ? true : (bool?)null;
		Seed(Image.Entry, entryThumb, Image.SymbolAt(Image.Entry) ?? "entry", "entry");
		foreach (var s in Image.Exports) Seed(s.Address, null, s.Name, "export");
		foreach (var s in Image.Symbols.Where(s => s.Function)) Seed(s.Address, null, s.Name, "symbol");
		foreach (var a in Names.Keys) if (Image.SegmentAt(a) is { Exec: true }) Seed(a, null, null, "named");
		var total = 0;
		var limited = false;
		async Task Drain()
		{
			while (queue.Count > 0)
			{
				ct.ThrowIfCancellationRequested();
				if (total >= MaxInstructionsTotal) { limited = true; return; }
				var (a, thumbHint, name, source, callerThumb) = queue.Dequeue();
				if (_owner.TryGetValue(a, out var owner) && owner != a && source is "prologue") continue;
				var thumb = thumbHint ?? await GuessThumbAsync(a, callerThumb, ct);
				if (thumb && _thumb is null) thumb = false;
				if (!thumb && _language is null) thumb = true;
				Functions[a] = new ReFunction(a, name ?? Image.SymbolAt(a) ?? $"FUN_{a:x8}", 0, thumb, 0, source);
				total += await WalkAsync(a, thumb, Seed, ct);
				progress?.Report(Math.Min(1.0, total / (double)MaxInstructionsTotal));
			}
		}
		await Drain();
		foreach (var (a, thumb) in ScanPrologues())
		{
			if (limited || Functions.Count >= MaxFunctions) break;
			if (_owner.ContainsKey(a)) continue;
			var probe = await DecodeStepsAsync(a, 4, thumb, ct);
			if (probe is not { Count: 4 } || probe.Take(3).Any(s => !s.FallsThrough)) continue;
			Seed(a, thumb, null, "prologue");
			await Drain();
		}
		foreach (var x in Xrefs.Where(x => x.Kind == "ptr").Select(x => x.To).Distinct().ToList())
		{
			if (limited || Functions.Count >= MaxFunctions) break;
			if (_owner.ContainsKey(x & ~1UL) || Image.SegmentAt(x & ~1UL) is not { Exec: true }) continue;
			var thumb = Interworking && (x & 1) != 0;
			if (!PrologueAt(x & ~1UL, thumb)) continue;
			Seed(x, thumb, null, "pointer");
			await Drain();
		}
		ApplyNames();
		return limited ? ReStatus.Limit : ReStatus.Ok;
	}

	async Task<int> WalkAsync(ulong start, bool thumb, Action<ulong, bool?, string?, string, bool> seed, CancellationToken ct)
	{
		var work = new Stack<ulong>();
		work.Push(start);
		var count = 0;
		ulong end = start;
		var ptr = Language is { } l ? ReProcessor.PointerSize(l.Id) : 4;
		while (work.Count > 0 && count < MaxInstructionsPerFunction)
		{
			var pc = work.Pop();
			var run = true;
			while (run && count < MaxInstructionsPerFunction)
			{
				if (_owner.TryGetValue(pc, out var owner))
				{
					if (owner != start && Functions.ContainsKey(pc) && pc != start) AddXref(pc, pc, "shared");
					break;
				}
				var steps = await DecodeStepsAsync(pc, 32, thumb, ct);
				if (steps is null) break;
				foreach (var s in steps)
				{
					var ins = s.Instruction;
					if (ins.Address != pc) { run = false; break; }
					if (_owner.ContainsKey(pc)) { run = false; break; }
					_owner[pc] = start;
					count++;
					var next = pc + (ulong)ins.Length;
					if (next > end) end = next;
					foreach (var (addr, kind, size) in s.Data)
					{
						AddXref(pc, addr, kind);
						if (kind == "read" && size == ptr && Image.SegmentAt(addr) is { } seg && seg.DataSize > 0 && ReadPointer(addr, ptr) is { } value && value >= 0x100)
						{
							var target = Interworking ? value & ~1UL : value;
							if (Image.SegmentAt(target) is { } ts)
							{
								AddXref(addr, target, "ptr");
								if (ts.Exec && Interworking && (value & 1) != 0) ThumbHintsRuntime.Add(target);
							}
						}
					}
					switch (s.Flow)
					{
						case ReFlow.Call:
							foreach (var t in s.Targets)
							{
								AddXref(pc, t, "call");
								seed(t, ThumbHintsRuntime.Contains(t) ? true : null, null, "call", thumb);
							}
							break;
						case ReFlow.Jump:
						case ReFlow.CondJump:
							foreach (var t in s.Targets)
							{
								if (t == next) continue;
								if (Functions.ContainsKey(t) && t != start)
								{
									AddXref(pc, t, "tailcall");
									continue;
								}
								AddXref(pc, t, "jump");
								if (Image.SegmentAt(t) is { Exec: true }) work.Push(t);
							}
							break;
					}
					if (!s.FallsThrough) { run = false; break; }
					pc = next;
				}
			}
		}
		if (Functions.TryGetValue(start, out var f)) Functions[start] = f with { Instructions = count, End = end };
		return count;
	}

	HashSet<ulong> ThumbHintsRuntime { get; } = [];

	IEnumerable<(ulong Address, bool Thumb)> ScanPrologues()
	{
		if (Language is null) yield break;
		var pros = ReProcessor.Prologues(Language.Id);
		if (pros.Count == 0) yield break;
		foreach (var seg in Image.Segments.Where(s => s.Exec && s.DataSize > 0).ToList())
		{
			var len = (ulong)Math.Min(seg.DataSize, PrologueScanLimit);
			var step = (ulong)pros.Where(p => !p.Thumb || Interworking).Select(p => p.Align).DefaultIfEmpty(1).Min();
			var startAlign = seg.Address % step == 0 ? seg.Address : seg.Address + step - seg.Address % step;
			for (var a = startAlign; a + 4 <= seg.Address + len; a += step)
			{
				if (_owner.ContainsKey(a)) continue;
				if (PrologueAt(a, false)) yield return (a, false);
				else if (Interworking && PrologueAt(a, true)) yield return (a, true);
			}
		}
	}

	public void SetThumb(ulong address, bool thumb)
	{
		if (thumb) ThumbHints.Add(address); else ThumbHints.Remove(address);
		if (Functions.TryGetValue(address, out var f)) Functions[address] = f with { Thumb = thumb && _thumb is not null };
		SaveNotes();
	}
}
