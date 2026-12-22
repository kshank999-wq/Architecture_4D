using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;

namespace Architecture4D.Core.Licensing;

/// <summary>What a note from Help ▸ Suggest a Feature or Report a Problem is.</summary>
public enum FeedbackKind { Suggestion, Problem, Question }

/// <summary>
/// Sends suggestions, problem reports and questions to the website (<c>/api/feedback</c>), against
/// this copy's licence key. Nothing from the project goes with it: the version and Windows version
/// only, and an email if the person leaves one.
/// </summary>
public static class FeedbackClient
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    /// <summary>Null when it was received; otherwise what to tell the person.</summary>
    public static async Task<string?> SendAsync(string licenseKey, FeedbackKind kind, string title, string body, string? email, CancellationToken ct = default)
    {
        try
        {
            using var response = await Http.PostAsJsonAsync(LicenceConfig.Server + "/api/feedback", new
            {
                license_key = licenseKey,
                kind = kind.ToString().ToLowerInvariant(),
                title,
                body,
                email = string.IsNullOrWhiteSpace(email) ? null : email.Trim(),
                app_version = ActivationClient.AppVersion,
                windows = MachineIdentity.OsVersion,
            }, ct);
            string status = "";
            try
            {
                using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                status = doc.RootElement.TryGetProperty("status", out var s) ? s.GetString() ?? "" : "";
            }
            catch (JsonException) { }
            return status switch
            {
                "received" => null,
                "too_many" => "That's a lot of notes from this computer today. Please try again tomorrow.",
                "unknown_key" or "malformed_key" => "This copy's licence key wasn't recognised, so the note couldn't be sent.",
                "bad_request" => "Give the note a title and say a little about it.",
                _ => "The website couldn't take the note just now. Please try again later.",
            };
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return "Couldn't reach architecture-4d.com. Check the internet connection and try again.";
        }
    }
}
