using System.Text.Json;

namespace Architecture4D.Core.Preferences;

/// <summary>
/// The office's own choices, kept for every project rather than in one: the north arrow every sheet carries and the
/// company name set in its middle. Saved as JSON in the user's application data folder (or wherever
/// <see cref="Path"/> is pointed, which the tests do).
/// </summary>
public sealed class OfficePreferences
{
    /// <summary>The north arrow, by name (a <see cref="Sheets.NorthArrowStyle"/>).</summary>
    public string NorthArrowStyle { get; set; } = "Survey";

    /// <summary>The company's name, set in the middle of the north arrow. Blank for none.</summary>
    public string CompanyName { get; set; } = "";

    public static string Path { get; set; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Architecture4D", "preferences.json");

    private static OfficePreferences? _current;

    /// <summary>The preferences in force, read once from <see cref="Path"/>; the defaults where there is no file or it will not read.</summary>
    public static OfficePreferences Current
    {
        get => _current ??= Load();
        set => _current = value;
    }

    public Sheets.NorthArrowStyle Style =>
        Enum.TryParse<Sheets.NorthArrowStyle>(NorthArrowStyle, true, out var s) ? s : Sheets.NorthArrowStyle.Survey;

    public static OfficePreferences Load()
    {
        try
        {
            if (File.Exists(Path)) return JsonSerializer.Deserialize<OfficePreferences>(File.ReadAllText(Path)) ?? new();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        return new OfficePreferences();
    }

    public void Save()
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        File.WriteAllText(Path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        _current = this;
    }
}
