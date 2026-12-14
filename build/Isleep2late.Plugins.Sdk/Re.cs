using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Isleep2late.Plugins;

public sealed record ReCaps(int Version, bool HasDisasm, bool HasPcode, bool HasDecompiler, int MaxInstructions, IReadOnlyList<string> LanguagesLoaded);

public sealed record ReLimits(int TimeoutMs, int MaxMemoryMb, int MaxInstructions)
{
	public static ReLimits Default { get; } = new(10000, 512, 100000);
}

public enum ReStatus { Ok, Cancelled, Limit, Unsupported, BadLanguage, BadAddress, Error }

public sealed record ReOptions(string LanguageId)
{
	public string? CompilerSpec { get; init; }

	public int Count { get; init; } = 1;

	public IReadOnlyDictionary<string, JsonElement> Extensions { get; init; } = new Dictionary<string, JsonElement>();
}

public sealed record ReInstruction(ulong Address, int Length, string Mnemonic, string Operands, IReadOnlyList<ulong> Flows);

public sealed record RePcodeOp(ulong Address, int Sequence, string Text);

public sealed record ReResult<T>(ReStatus Status, T? Value, string? Message);

public interface IReLanguage : IDisposable
{
	string Id { get; }
}

public interface IReBytes
{
	int Read(ulong address, Span<byte> destination);

	string? SymbolAt(ulong address);
}

public interface IRe
{
	ReCaps Caps { get; }

	Task<ReResult<IReLanguage>> OpenLanguageAsync(string slaPath, string pspecPath, string cspecPath, CancellationToken cancellationToken);

	Task<ReResult<IReadOnlyList<ReInstruction>>> DisasmAsync(IReLanguage language, IReBytes bytes, ulong address, ReOptions options, ReLimits limits, CancellationToken cancellationToken);

	Task<ReResult<IReadOnlyList<RePcodeOp>>> LiftPcodeAsync(IReLanguage language, IReBytes bytes, ulong address, ReOptions options, ReLimits limits, CancellationToken cancellationToken);

	Task<ReResult<string>> DecompileAsync(IReLanguage language, IReBytes bytes, ulong address, ReOptions options, ReLimits limits, CancellationToken cancellationToken);
}

public static class ReBranding
{
	public const string FeatureName = "IS2L Dev Kit Decompiler";

	public const string PoweredBy = "powered by Ghidra's SLEIGH/decompiler";
}
