using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace Architecture4D.Core.Licensing;

/// <summary>
/// Which computer this is, as far as a seat is concerned.
///
/// Windows' own installation id (<c>HKLM\SOFTWARE\Microsoft\Cryptography\MachineGuid</c>), hashed with a
/// product-specific prefix so the raw id never leaves the computer and is no use to anything else. It
/// survives reinstalling the program and Windows updates; reinstalling Windows makes a new one, which is
/// what a "new computer" should be.
///
/// If it cannot be read, a random id is made once and kept in local app data. That is weaker — deleting
/// the folder looks like a new computer — but it is a corner case, and the server still caps how many
/// computers a seat can hold at once.
/// </summary>
public static class MachineIdentity
{
    private static string? _id;

    public static string Id => _id ??= Compute();

    /// <summary>The name the customer will recognise in their account: "OFFICE-DESKTOP".</summary>
    public static string Name => Environment.MachineName;

    public static string OsVersion => Environment.OSVersion.VersionString;

    private static string Compute()
    {
        string? guid = null;
        try
        {
            if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
            using var key = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)
                .OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
            guid = key?.GetValue("MachineGuid") as string;
        }
        catch (Exception)
        {
            // Unreadable registry: fall through to the stored id.
        }

        if (string.IsNullOrWhiteSpace(guid)) guid = StoredFallback();
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes("architecture-4d:" + guid.Trim().ToLowerInvariant()));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string StoredFallback()
    {
        string path = Path.Combine(LicenceStore.Folder, "machine.id");
        try
        {
            if (File.Exists(path))
            {
                string s = File.ReadAllText(path).Trim();
                if (s.Length > 0) return s;
            }
            Directory.CreateDirectory(LicenceStore.Folder);
            string made = Guid.NewGuid().ToString();
            File.WriteAllText(path, made);
            return made;
        }
        catch (Exception)
        {
            return Environment.MachineName + "|" + Environment.UserName;
        }
    }
}
