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
    /// <summary>A shared office details library folder; blank uses Documents\Architecture 4D\Library\Details.</summary>
    public string DetailsFolder { get; set; } = "";

    public static string Path { get; set; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Architecture4D", "preferences.json");

    /// <summary>
    /// The office file both programs read (docs/SHARED-FEATURES.md): %APPDATA%\VC Entertainment\office.json, holding
    /// {"NorthArrowStyle", "CompanyName"}. Its values win over this program's own file; saving writes both.
    /// Null turns it off (the tests do).
    /// </summary>
    public static string? SharedPath { get; set; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VC Entertainment", "office.json");

    private sealed class Shared
    {
        public string? NorthArrowStyle { get; set; }
        public string? CompanyName { get; set; }
    }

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
        var made = new OfficePreferences();
        try
        {
            if (File.Exists(Path)) made = JsonSerializer.Deserialize<OfficePreferences>(File.ReadAllText(Path)) ?? new();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        try
        {
            if (SharedPath != null && File.Exists(SharedPath) && JsonSerializer.Deserialize<Shared>(File.ReadAllText(SharedPath)) is { } office)
            {
                if (!string.IsNullOrWhiteSpace(office.NorthArrowStyle)) made.NorthArrowStyle = office.NorthArrowStyle!;
                if (office.CompanyName != null) made.CompanyName = office.CompanyName;
            }
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        return made;
    }

    public void Save()
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        File.WriteAllText(Path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        if (SharedPath != null)
        {
            try
            {
                // keep whatever else the other program put there
                var keep = File.Exists(SharedPath) ? System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(SharedPath)) as System.Text.Json.Nodes.JsonObject : null;
                keep ??= new System.Text.Json.Nodes.JsonObject();
                keep["NorthArrowStyle"] = NorthArrowStyle;
                keep["CompanyName"] = CompanyName;
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(SharedPath)!);
                File.WriteAllText(SharedPath, keep.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        }
        _current = this;
    }
}
