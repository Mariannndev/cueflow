using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cueflow.License;

/// <summary>What a key says: who it is for, the edition and (optionally) when it ends.</summary>
public sealed record LicensePayload(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("n")] string Name,
    [property: JsonPropertyName("e")] string Edition,
    [property: JsonPropertyName("i")] DateOnly Issued,
    [property: JsonPropertyName("x")] DateOnly? Expires);

/// <summary>
/// Key format shared by the app and tools/LicenseTool:
/// <c>CUEFLOW1.&lt;base64url(payload JSON)&gt;.&lt;base64url(ECDSA P-256 / SHA-256 signature, IEEE P1363)&gt;</c>.
/// Verifying needs only the public key, so it works offline and instantly.
/// </summary>
public static class LicenseFormat
{
    public const string Prefix = "CUEFLOW1";

    public static string Issue(LicensePayload payload, ECDsa privateKey)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(payload);
        var sig = privateKey.SignData(body, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return $"{Prefix}.{B64(body)}.{B64(sig)}";
    }

    /// <summary>The payload when the signature is valid, else null (expiry is the caller's business).</summary>
    public static LicensePayload? Verify(string key, ECDsa publicKey)
    {
        try
        {
            var parts = Normalize(key).Split('.');
            if (parts.Length != 3 || parts[0] != Prefix) return null;
            var body = UnB64(parts[1]);
            var sig = UnB64(parts[2]);
            if (!publicKey.VerifyData(body, sig, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)) return null;
            return JsonSerializer.Deserialize<LicensePayload>(body);
        }
        catch { return null; }
    }

    /// <summary>Keys pasted from mail get spaces and line breaks; drop them.</summary>
    public static string Normalize(string key)
    {
        var sb = new StringBuilder(key.Length);
        foreach (var c in key) if (!char.IsWhiteSpace(c)) sb.Append(c);
        return sb.ToString();
    }

    private static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] UnB64(string s)
    {
        s = s.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(s + new string('=', (4 - s.Length % 4) % 4));
    }
}
