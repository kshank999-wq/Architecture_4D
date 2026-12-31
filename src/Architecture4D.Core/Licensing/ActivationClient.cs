using System.Net.Http;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Architecture4D.Core.Licensing;

/// <summary>
/// Talks to the website's activation routes. Every answer the contract defines comes back as an
/// <see cref="ActivationResult"/> rather than an exception, because each one is something to tell the
/// person, not a crash: a mistyped key, a seat already on two computers, no connection.
/// </summary>
public static class ActivationClient
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    public static string AppVersion =>
        (Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly()).GetName().Version?.ToString() ?? "0";

    /// <summary>Activate this computer, or refresh its pass. On success the pass is verified and saved.</summary>
    public static async Task<ActivationResult> ActivateAsync(string licenseKey, CancellationToken ct = default)
    {
        var body = new
        {
            license_key = licenseKey,
            machine_id = MachineIdentity.Id,
            machine_name = MachineIdentity.Name,
            os_version = MachineIdentity.OsVersion,
            app_version = AppVersion,
        };
        var (status, json) = await PostAsync("/api/licence/activate", body, ct);
        if (json is null) return ActivationResult.Offline();

        string answer = json.Value.TryGetProperty("status", out var s) ? s.GetString() ?? "" : "";
        switch (answer)
        {
            case "activated":
            case "active":
                string token = json.Value.GetProperty("pass").GetString() ?? "";
                var pass = ActivationPass.Verify(token, LicenceConfig.PublicKey);
                if (pass is null || pass.Evaluate(MachineIdentity.Id, DateTimeOffset.UtcNow) is PassStatus.OtherComputer or PassStatus.WrongVersion)
                    return ActivationResult.Fail("The server's answer could not be verified. Check this copy of Architecture 4D is up to date.");
                LicenceStore.WritePass(token);
                return ActivationResult.Ok(pass);

            case "limit":
                var machines = json.Value.TryGetProperty("machines", out var m)
                    ? m.Deserialize<List<SeatMachine>>() ?? new()
                    : new();
                return ActivationResult.AtLimit(machines);

            case "malformed_key":
                return ActivationResult.Fail("That isn't a valid licence key. Check it against your order.");
            case "unknown_key":
                return ActivationResult.Fail("That key wasn't recognised. Check it against your order or your account.");
            case "inactive":
                return ActivationResult.Fail("This licence is no longer active. Contact support@architecture-4d.com.");
            default:
                return status >= 500 ? ActivationResult.Offline() : ActivationResult.Fail("Activation didn't work. Try again in a minute.");
        }
    }

    /// <summary>Release a computer from a seat: this one, or one listed in a "limit" answer.</summary>
    public static async Task<bool> ReleaseAsync(string licenseKey, string machineId, CancellationToken ct = default)
    {
        var (_, json) = await PostAsync("/api/licence/deactivate", new { license_key = licenseKey, machine_id = machineId }, ct);
        string answer = json?.TryGetProperty("status", out var s) == true ? s.GetString() ?? "" : "";
        return answer is "released" or "not_active";
    }

    private static async Task<(int status, JsonElement? json)> PostAsync(string path, object body, CancellationToken ct)
    {
        try
        {
            using var response = await Http.PostAsJsonAsync(LicenceConfig.Server + path, body, ct);
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            return ((int)response.StatusCode, doc.RootElement.Clone());
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return (0, null); // no connection, DNS, timeout, or a reply that isn't JSON
        }
    }
}

public sealed record SeatMachine
{
    [JsonPropertyName("machine_id")] public string MachineId { get; init; } = "";
    [JsonPropertyName("machine_name")] public string? MachineName { get; init; }
    [JsonPropertyName("last_seen_at")] public DateTimeOffset LastSeenAt { get; init; }
}

public sealed record ActivationResult
{
    public bool Success { get; init; }
    public bool IsOffline { get; init; }
    public string Message { get; init; } = "";
    public ActivationPass? Pass { get; init; }
    public IReadOnlyList<SeatMachine> Machines { get; init; } = Array.Empty<SeatMachine>();
    public bool AtSeatLimit => Machines.Count > 0;

    public static ActivationResult Ok(ActivationPass pass) => new() { Success = true, Pass = pass };
    public static ActivationResult Fail(string message) => new() { Message = message };
    public static ActivationResult Offline() => new()
    {
        IsOffline = true,
        Message = "Couldn't reach architecture-4d.com. Check the internet connection and try again.",
    };
    public static ActivationResult AtLimit(List<SeatMachine> machines) => new()
    {
        Machines = machines,
        Message = "This key is already in use on the most computers one seat allows. Release one of them to use it here.",
    };
}
