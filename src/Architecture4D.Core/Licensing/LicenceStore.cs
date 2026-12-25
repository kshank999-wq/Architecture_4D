using System.IO;

namespace Architecture4D.Core.Licensing;

/// <summary>
/// Where the activation pass is kept between runs: <c>%LOCALAPPDATA%\Architecture4D\Licence\pass.txt</c>.
///
/// Local, not roaming, and not on the Google Drive: a pass belongs to one computer, the same reasoning
/// that keeps autosave there. It is not secret — it is signed, not encrypted, and anyone reading it
/// learns only the firm's name and dates — so it is a plain file.
/// </summary>
public static class LicenceStore
{
    public static string Folder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Architecture4D", "Licence");

    private static string PassFile => Path.Combine(Folder, "pass.txt");

    public static string? ReadPass()
    {
        try { return File.Exists(PassFile) ? File.ReadAllText(PassFile).Trim() : null; }
        catch (Exception) { return null; }
    }

    public static void WritePass(string token)
    {
        Directory.CreateDirectory(Folder);
        string temp = PassFile + ".tmp";
        File.WriteAllText(temp, token);
        File.Move(temp, PassFile, overwrite: true); // never a half-written pass
    }

    public static void Forget()
    {
        try { if (File.Exists(PassFile)) File.Delete(PassFile); } catch (Exception) { }
    }
}
