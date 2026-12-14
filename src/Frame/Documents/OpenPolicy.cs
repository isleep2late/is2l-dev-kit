namespace Isleep2late.Files.Services.Documents;

public sealed class OpenGate
{
	public bool LargeOnPhone { get; init; }

	public bool Program { get; init; }

	public bool Confirmed { get; private set; }

	public bool Forced { get; init; }

	public bool ReadOnly => Forced || (LargeOnPhone || Program) && !Confirmed;

	public string? Why => Forced ? "this source cannot be written."
		: LargeOnPhone && !Confirmed ? $"Files over {DocumentOpenPolicy.PhoneEditLimit >> 20} MiB open read-only on phones until you confirm editing."
		: Program && !Confirmed ? "Programs and app packages open read-only; confirm editing to change bytes."
		: null;

	public bool ConfirmEditing()
	{
		if (Forced)
			return false;
		Confirmed = true;
		return true;
	}
}

public static class DocumentOpenPolicy
{
	public const long PhoneEditLimit = 256L << 20;

	public static bool ProofNoPhoneGate;

	public static bool IsPhone => OverridePhone ?? (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS());

	public static bool? OverridePhone { get; set; }

	public static readonly string[] ProgramFormats = ["pe", "elf", "macho", "apk", "ipa", "deb"];

	public static OpenGate Gate(string formatId, long length, bool writable) => new()
	{
		Forced = !writable,
		LargeOnPhone = IsPhone && length > PhoneEditLimit && !ProofNoPhoneGate,
		Program = ProgramFormats.Contains(formatId),
	};

}
