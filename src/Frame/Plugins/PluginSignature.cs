using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Isleep2late.Files.Services.Plugins;

public sealed record PluginTrustKey(string Id, string Owner, byte[] PublicKey, bool BuiltIn);

public enum SignatureState
{
	Unsigned,
	Signed,
	UnknownKey,
	Bad,
}

public sealed record SignatureCheck(SignatureState State, string? KeyId, string? Owner, string Text)
{
	public static SignatureCheck None { get; } = new(SignatureState.Unsigned, null, null, PluginSignature.UnsignedText);

	public bool Trusted => State == SignatureState.Signed;
}

public static class PluginSignature
{
	public const string FileName = "plugin.sig";
	public const string Schema = "is2l-plugin-sig/1";
	public const string Algorithm = "ecdsa-p256-sha256";
	public const string TrustFile = "trusted-keys.txt";
	public const string OnlySignedFile = "only-signed";
	public const int MaxBytes = 64 * 1024;
	public const string UnsignedText = "Not signed: who made it is not checked.";

	public static IReadOnlyList<PluginTrustKey> BuiltIn { get; } = BuiltInKeys
		.Select(k => ParseTrustLine(k.Owner + " " + k.Spki) is { } key ? key with { BuiltIn = true } : null)
		.Where(k => k is not null).Select(k => k!).ToList();

	public static int BuiltInDeclared => BuiltInKeys.Count;

	internal static PluginTrustKey? TestKey;

	public const string TestKeyNote = ", a test build's test key: only this test build trusts it";

	private static IReadOnlyList<(string Owner, string Spki)> BuiltInKeys =>
	[
		("isleep2late", "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEXOVnNODbTNTTDX2NKUXSHdKuaBTR/KHGODR+ocNhQkW9onZtP2ksHOjOYGQ4nRYHjtE66qoOMm0Jers+37VpTg=="),
	];

	public static string KeyId(byte[] publicKey) => Convert.ToHexStringLower(SHA256.HashData(publicKey))[..16];

	public static PluginTrustKey? ParseTrustLine(string line)
	{
		var text = line.Trim();
		if (text.Length == 0 || text.StartsWith('#'))
			return null;
		var tab = text.LastIndexOfAny([' ', '\t']);
		if (tab <= 0)
			return null;
		try
		{
			var der = Convert.FromBase64String(text[(tab + 1)..]);
			using var ec = ECDsa.Create();
			ec.ImportSubjectPublicKeyInfo(der, out _);
			if (ec.KeySize != 256)
				return null;
			return new PluginTrustKey(KeyId(der), text[..tab].Trim(), der, false);
		}
		catch (Exception ex) when (ex is FormatException or CryptographicException)
		{
			return null;
		}
	}

	public static string Sign(byte[] manifest, ECDsa key)
	{
		var der = key.ExportSubjectPublicKeyInfo();
		var sig = key.SignData(manifest, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
		return JsonSerializer.Serialize(new Dictionary<string, string>
		{
			["schema"] = Schema,
			["alg"] = Algorithm,
			["key"] = KeyId(der),
			["publicKey"] = Convert.ToBase64String(der),
			["sig"] = Convert.ToBase64String(sig),
		});
	}

	public static SignatureCheck Verify(byte[] manifest, byte[]? signature, IEnumerable<PluginTrustKey> trusted)
	{
		if (signature is null)
			return SignatureCheck.None;
		try
		{
			using var doc = JsonDocument.Parse(signature);
			var root = doc.RootElement;
			if (root.ValueKind != JsonValueKind.Object)
				return Bad(null, $"{FileName} is not a JSON object");
			string? Str(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
			if (Str("schema") != Schema || Str("alg") != Algorithm)
				return Bad(null, $"{FileName} is not {Schema} with {Algorithm}");
			var der = Convert.FromBase64String(Str("publicKey") ?? "");
			var sig = Convert.FromBase64String(Str("sig") ?? "");
			var id = KeyId(der);
			if (Str("key") is { } named && !string.Equals(named, id, StringComparison.OrdinalIgnoreCase))
				return Bad(id, $"{FileName} names key {named} but carries key {id}");
			using var ec = ECDsa.Create();
			ec.ImportSubjectPublicKeyInfo(der, out _);
			if (ec.KeySize != 256 || !ec.VerifyData(manifest, sig, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence))
				return Bad(id, "the signature does not match plugin.json");
			var key = trusted.FirstOrDefault(k => k.PublicKey.AsSpan().SequenceEqual(der));
			return key is null
				? new SignatureCheck(SignatureState.UnknownKey, id, null, $"Signed with key {id}, which this app does not trust: who made it is not checked.")
				: new SignatureCheck(SignatureState.Signed, id, key.Owner, $"Signed by {key.Owner} (key {id}{(key.BuiltIn ? "" : TestKey is { } test && test.Id == key.Id ? TestKeyNote : ", trusted by you")}).");
		}
		catch (Exception ex) when (ex is JsonException or FormatException or CryptographicException or InvalidOperationException or ArgumentException)
		{
			return Bad(null, $"{FileName} could not be read ({PluginStore.Reason(ex.Message)})");
		}

		static SignatureCheck Bad(string? id, string why) => new(SignatureState.Bad, id, null, "Bad signature: " + why + ".");
	}

	public static string TrustStamp(string storeRoot)
	{
		try
		{
			var path = Path.Combine(storeRoot, TrustFile);
			return File.Exists(path) ? Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))) : "";
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return "unreadable";
		}
	}

	public static IReadOnlyList<PluginTrustKey> Trusted(string storeRoot, List<string>? problems = null)
	{
		var keys = new List<PluginTrustKey>(BuiltIn);
		if (TestKey is { } test && keys.All(k => k.Id != test.Id) && PluginHost2.ProofPlant != "test-key-ignored")
			keys.Add(test);
		try
		{
			var path = Path.Combine(storeRoot, TrustFile);
			if (!File.Exists(path))
				return keys;
			var n = 0;
			foreach (var line in File.ReadLines(path, Encoding.UTF8))
			{
				n++;
				if (ParseTrustLine(line) is { } key)
				{
					if (keys.All(k => k.Id != key.Id))
						keys.Add(key);
				}
				else if (line.Trim().Length > 0 && !line.TrimStart().StartsWith('#'))
					problems?.Add($"{TrustFile} line {n}: not \"<name> <base64 public key>\" with a P-256 key");
			}
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			problems?.Add($"{TrustFile} could not be read: {ex.Message}");
		}
		return keys;
	}
}
