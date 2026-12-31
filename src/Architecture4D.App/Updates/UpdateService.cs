using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Serialization;
using Architecture4D.App.Licensing;
using Architecture4D.Core.Licensing;

namespace Architecture4D.App.Updates;

/// <summary>
/// Help ▸ Check for Updates: is there a newer version this licence covers, and installing it.
///
/// The website decides (<c>/api/updates/check</c>): it answers only for a computer that holds the seat,
/// and only offers releases the licence's maintenance covers. The installer it links to is then
/// checked here twice before it is run — its SHA-256 against the hash the website recorded when it
/// was published, and its Authenticode signature, which must be valid and must name the publisher
/// below. A download that fails either is deleted, not run.
/// </summary>
public static class UpdateService
{
    /// <summary>
    /// The signer the installer must carry: the subject of the Artifact Signing certificate profile
    /// (vcentertainment-public). If the certificate profile ever changes to another company name, this
    /// changes with it in the same release.
    /// </summary>
    public const string ExpectedPublisher = "VC Entertainment LLC";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(30) };

    public static string CurrentVersion => ActivationClient.AppVersion;

    private static string DownloadFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Architecture4D", "Updates");

    public static async Task<UpdateCheck> CheckAsync(CancellationToken ct = default)
    {
        var pass = LicenceGate.Current ?? ActivationPass.Verify(LicenceStore.ReadPass(), SafePublicKey());
        if (pass is null) return UpdateCheck.Unlicensed();

        try
        {
            using var response = await Http.PostAsJsonAsync(LicenceConfig.Server + "/api/updates/check", new
            {
                license_key = pass.LicenseKey,
                machine_id = MachineIdentity.Id,
                current_version = CurrentVersion,
            }, ct);
            var answer = await response.Content.ReadFromJsonAsync<UpdateAnswer>(cancellationToken: ct);
            return answer?.Status switch
            {
                "available" when answer.Release is not null => UpdateCheck.Available(answer.Release),
                "up_to_date" => UpdateCheck.UpToDate(),
                "not_covered" => UpdateCheck.NotCovered(answer.Latest, answer.CoveredUntil),
                "not_activated" => UpdateCheck.Problem("This computer isn't activated for that licence any more. Restart Architecture 4D to activate it again."),
                "inactive" => UpdateCheck.Problem("This licence is no longer active. Contact support@architecture-4d.com."),
                _ => UpdateCheck.Problem("The update server didn't answer as expected. Try again later."),
            };
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return UpdateCheck.Problem("Couldn't reach architecture-4d.com. Check the internet connection and try again.");
        }
    }

    /// <summary>Download the installer, then check its hash and its signature. Returns the file, or throws.</summary>
    public static async Task<string> DownloadAsync(ReleaseInfo release, IProgress<double>? progress, CancellationToken ct = default)
    {
        Directory.CreateDirectory(DownloadFolder);
        foreach (string old in Directory.GetFiles(DownloadFolder, "*.exe"))
        {
            try { File.Delete(old); } catch (Exception) { /* in use; harmless */ }
        }
        string file = Path.Combine(DownloadFolder, $"Architecture4D-Setup-{release.Version}.exe");

        using (var response = await Http.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            response.EnsureSuccessStatusCode();
            long total = response.Content.Headers.ContentLength ?? release.FileBytes ?? 0;
            await using var input = await response.Content.ReadAsStreamAsync(ct);
            await using var output = File.Create(file);
            var buffer = new byte[1 << 16];
            long done = 0;
            int read;
            while ((read = await input.ReadAsync(buffer, ct)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read), ct);
                done += read;
                if (total > 0) progress?.Report((double)done / total);
            }
        }

        try
        {
            if (release.Sha256 is { Length: 64 } expected)
            {
                await using var stream = File.OpenRead(file);
                string actual = Convert.ToHexString(await SHA256.HashDataAsync(stream, ct)).ToLowerInvariant();
                if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("The download didn't match the published installer. Nothing was installed; try again.");
            }
            CheckSignature(file);
            return file;
        }
        catch
        {
            try { File.Delete(file); } catch (Exception) { }
            throw;
        }
    }

    /// <summary>
    /// Run the downloaded installer quietly and let this copy close. The installer closes the program
    /// if it is still open, replaces it, and starts the new version (installer/Architecture4D.iss).
    /// </summary>
    public static void Install(string installer)
    {
        Process.Start(new ProcessStartInfo(installer, "/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS")
        {
            UseShellExecute = true, // so Windows can ask for elevation when it is installed for everyone
        });
    }

    // ---- signature ---------------------------------------------------------------------------

    /// <summary>
    /// Windows' own check (WinVerifyTrust, the one Explorer uses): the file is signed, the signature
    /// is intact, and it chains to a trusted root. Then the signer must be our publisher.
    /// </summary>
    private static void CheckSignature(string file)
    {
        int result = WinTrust.Verify(file);
        if (result != 0)
            throw new InvalidOperationException($"The installer's signature isn't valid (0x{result:X8}). Nothing was installed.");

#pragma warning disable SYSLIB0057 // reading the signer of a signed file, not loading a certificate file
        using var cert = new X509Certificate2(X509Certificate.CreateFromSignedFile(file));
#pragma warning restore SYSLIB0057
        string signer = cert.GetNameInfo(X509NameType.SimpleName, false);
        if (!string.Equals(signer, ExpectedPublisher, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"The installer is signed by \"{signer}\", not {ExpectedPublisher}. Nothing was installed.");
    }

    private static byte[] SafePublicKey() =>
        string.IsNullOrEmpty(LicenceConfig.PublicKeyBase64) ? new byte[32] : LicenceConfig.PublicKey;

    private static class WinTrust
    {
        private static readonly Guid GenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

        public static int Verify(string path)
        {
            var file = new FileInfo { cbStruct = (uint)Marshal.SizeOf<FileInfo>(), pcwszFilePath = path };
            IntPtr filePtr = Marshal.AllocHGlobal(Marshal.SizeOf<FileInfo>());
            try
            {
                Marshal.StructureToPtr(file, filePtr, false);
                var data = new Data
                {
                    cbStruct = (uint)Marshal.SizeOf<Data>(),
                    dwUIChoice = 2,            // WTD_UI_NONE
                    fdwRevocationChecks = 0,   // WTD_REVOKE_NONE: offline-safe; the chain is still checked
                    dwUnionChoice = 1,         // WTD_CHOICE_FILE
                    pFile = filePtr,
                    dwStateAction = 0,
                    dwProvFlags = 0x00000080,  // WTD_REVOCATION_CHECK_NONE
                };
                Guid action = GenericVerifyV2;
                return WinVerifyTrust(new IntPtr(-1), ref action, ref data);
            }
            finally
            {
                Marshal.FreeHGlobal(filePtr);
            }
        }

        [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = false, CharSet = CharSet.Unicode)]
        private static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref Data data);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct FileInfo
        {
            public uint cbStruct;
            [MarshalAs(UnmanagedType.LPWStr)] public string pcwszFilePath;
            public IntPtr hFile;
            public IntPtr pgKnownSubject;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Data
        {
            public uint cbStruct;
            public IntPtr pPolicyCallbackData;
            public IntPtr pSIPClientData;
            public uint dwUIChoice;
            public uint fdwRevocationChecks;
            public uint dwUnionChoice;
            public IntPtr pFile;
            public uint dwStateAction;
            public IntPtr hWVTStateData;
            public IntPtr pwszURLReference;
            public uint dwProvFlags;
            public uint dwUIContext;
            public IntPtr pSignatureSettings;
        }
    }
}

public sealed record ReleaseInfo
{
    [JsonPropertyName("version")] public string Version { get; init; } = "";
    [JsonPropertyName("published_at")] public DateTimeOffset PublishedAt { get; init; }
    [JsonPropertyName("notes")] public string? Notes { get; init; }
    [JsonPropertyName("file_bytes")] public long? FileBytes { get; init; }
    [JsonPropertyName("sha256")] public string? Sha256 { get; init; }
    [JsonPropertyName("download_url")] public string DownloadUrl { get; init; } = "";
}

internal sealed record UpdateAnswer
{
    [JsonPropertyName("status")] public string Status { get; init; } = "";
    [JsonPropertyName("release")] public ReleaseInfo? Release { get; init; }
    [JsonPropertyName("latest")] public string? Latest { get; init; }
    [JsonPropertyName("covered_until")] public DateTimeOffset? CoveredUntil { get; init; }
}

public enum UpdateState { UpToDate, Available, NotCovered, Unlicensed, Problem }

public sealed record UpdateCheck
{
    public UpdateState State { get; init; }
    public ReleaseInfo? Release { get; init; }
    public string? LatestVersion { get; init; }
    public DateTimeOffset? CoveredUntil { get; init; }
    public string Message { get; init; } = "";

    public static UpdateCheck UpToDate() => new() { State = UpdateState.UpToDate };
    public static UpdateCheck Available(ReleaseInfo r) => new() { State = UpdateState.Available, Release = r };
    public static UpdateCheck NotCovered(string? latest, DateTimeOffset? until) =>
        new() { State = UpdateState.NotCovered, LatestVersion = latest, CoveredUntil = until };
    public static UpdateCheck Unlicensed() => new()
    {
        State = UpdateState.Unlicensed,
        Message = "Updates come through an installed, activated copy of Architecture 4D. This copy has no activation (a development build, or one not yet activated).",
    };
    public static UpdateCheck Problem(string message) => new() { State = UpdateState.Problem, Message = message };
}
