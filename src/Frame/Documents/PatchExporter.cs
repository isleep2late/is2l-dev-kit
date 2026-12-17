using System.Security.Cryptography;
using Isleep2late.Files.Services.Documents.DevKit;
using Isleep2late.Plugins;

namespace Isleep2late.Files.Services.Documents;

public sealed class PatchExporter(MadePatchFormat format) : IExporter
{
	public const string AnyFormat = "*";

	public static bool ProofTargetAsSource;

	public static IReadOnlyList<IExporter> BuiltIn { get; } =
	[
		new PatchExporter(MadePatchFormat.Ips),
		new PatchExporter(MadePatchFormat.Ups),
		new PatchExporter(MadePatchFormat.Bps),
	];

	public MadePatchFormat Format => format;

	public string Id => PatchMaker.Extension(format)[1..];

	public string Accepts => AnyFormat;

	public async Task ExportAsync(Diff diff, IDocument document, Stream destination, CancellationToken cancellationToken)
	{
		var target = new byte[document.Bytes.Length];
		var filled = 0;
		while (filled < target.Length)
		{
			var read = document.Bytes.Read(filled, target.AsSpan(filled));
			if (read <= 0)
				throw new InvalidDataException($"{document.DisplayName} ended before its length.");
			filled += read;
		}
		if (target.LongLength != diff.NewLength || Hash(target) != diff.NewSha256)
			throw new InvalidDataException($"{document.DisplayName} changed after its diff was taken.");
		var source = new byte[diff.OriginalLength];
		target.AsSpan(0, (int) Math.Min(source.LongLength, target.LongLength)).CopyTo(source);
		foreach (var range in diff.Ranges)
			range.Original.Span.CopyTo(source.AsSpan((int) range.Offset));
		if (Hash(source) != diff.OriginalSha256)
			throw new InvalidDataException($"The diff does not describe the original bytes of {document.DisplayName}.");
		var patch = PatchMaker.Make(format, ProofTargetAsSource ? target : source, target);
		await destination.WriteAsync(patch, cancellationToken);
	}

	private static string Hash(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
}
