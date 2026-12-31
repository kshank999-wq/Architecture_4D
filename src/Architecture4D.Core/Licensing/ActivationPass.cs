using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;

namespace Architecture4D.Core.Licensing;

/// <summary>
/// The activation pass the website issues: what lets the program start with no signal.
///
/// Format <c>&lt;payload&gt;.&lt;signature&gt;</c>, both base64url. The payload is UTF-8 JSON; the
/// signature is Ed25519 over the payload's base64url TEXT, made with the website's private key. This
/// checks it with the PUBLIC key, which can only check, never sign — so a pass edited on disk to
/// stretch its dates or move it to another computer no longer verifies.
///
/// The contract is <c>docs/ACTIVATION.md</c> in the website repository; <c>src/lib/licence-token.ts</c>
/// there is the signing side. Nothing in this file touches Windows or WPF, so the licensing tests
/// can run it anywhere.
/// </summary>
public sealed record ActivationPass
{
    [JsonPropertyName("v")] public int Version { get; init; }
    [JsonPropertyName("seat_id")] public string SeatId { get; init; } = "";
    [JsonPropertyName("license_key")] public string LicenseKey { get; init; } = "";
    [JsonPropertyName("machine_id")] public string MachineId { get; init; } = "";
    [JsonPropertyName("org_name")] public string OrgName { get; init; } = "";
    [JsonPropertyName("major_version")] public int MajorVersion { get; init; }
    [JsonPropertyName("maintenance_until")] public DateTimeOffset? MaintenanceUntil { get; init; }
    [JsonPropertyName("issued_at")] public DateTimeOffset IssuedAt { get; init; }
    [JsonPropertyName("refresh_after")] public DateTimeOffset RefreshAfter { get; init; }
    [JsonPropertyName("valid_until")] public DateTimeOffset ValidUntil { get; init; }

    /// <summary>The pass in <paramref name="token"/>, if its signature checks out; otherwise null.</summary>
    public static ActivationPass? Verify(string? token, byte[] publicKey)
    {
        if (string.IsNullOrWhiteSpace(token) || publicKey.Length != 32) return null;
        string[] parts = token.Trim().Split('.');
        if (parts.Length != 2 || parts[0].Length == 0 || parts[1].Length == 0) return null;

        byte[] signature;
        byte[] payloadJson;
        try
        {
            signature = Base64Url(parts[1]);
            payloadJson = Base64Url(parts[0]);
        }
        catch (FormatException)
        {
            return null;
        }
        if (signature.Length != 64) return null;

        var signer = new Ed25519Signer();
        signer.Init(false, new Ed25519PublicKeyParameters(publicKey, 0));
        byte[] signed = Encoding.ASCII.GetBytes(parts[0]);
        signer.BlockUpdate(signed, 0, signed.Length);
        if (!signer.VerifySignature(signature)) return null;

        try
        {
            return JsonSerializer.Deserialize<ActivationPass>(payloadJson);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>What a verified pass means for this computer at this moment.</summary>
    public PassStatus Evaluate(string machineId, DateTimeOffset now)
    {
        if (Version != 1) return PassStatus.WrongVersion;
        if (!string.Equals(MachineId, machineId, StringComparison.Ordinal)) return PassStatus.OtherComputer;
        if (now >= ValidUntil) return PassStatus.Expired;
        if (now >= RefreshAfter) return PassStatus.ValidRefreshDue;
        return PassStatus.Valid;
    }

    /// <summary>
    /// Whether a release is covered: at or below the major version bought outright, or published
    /// while maintenance was live (plus the grace the website allows).
    /// </summary>
    public bool Covers(int releaseMajorVersion, DateTimeOffset releasePublished, int graceDays = 14) =>
        releaseMajorVersion <= MajorVersion
        || (MaintenanceUntil is { } until && releasePublished <= until.AddDays(graceDays));

    private static byte[] Base64Url(string s)
    {
        string b = s.Replace('-', '+').Replace('_', '/');
        b = b.PadRight(b.Length + (4 - b.Length % 4) % 4, '=');
        return Convert.FromBase64String(b);
    }
}

public enum PassStatus
{
    /// <summary>Run.</summary>
    Valid,
    /// <summary>Run, and refresh in the background when there is a connection.</summary>
    ValidRefreshDue,
    /// <summary>Offline too long: must reach the server before running.</summary>
    Expired,
    /// <summary>Copied from another computer: void here.</summary>
    OtherComputer,
    /// <summary>A pass format this build does not understand.</summary>
    WrongVersion,
}
