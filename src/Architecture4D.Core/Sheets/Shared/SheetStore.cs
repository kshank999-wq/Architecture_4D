using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Architecture4D.Core.Sheets.Shared;

/// <summary>
/// The sheet setup a project carries, in Civil Survey 4D's shapes: its own templates, fields and sheet sets
/// (written as a standards bundle, the same as a .cs4dsheet file), the project's and each sheet's field
/// values, and the revisions.
/// </summary>
[JsonConverter(typeof(SheetDataConverter))]
public sealed class SheetData
{
    public ObservableCollection<SheetTemplate> Templates { get; } = new();
    public ObservableCollection<SmartFieldDefinition> Fields { get; } = new();
    public ObservableCollection<SheetSetPreset> Sets { get; } = new();
    public ObservableCollection<RevisionRecord> Revisions { get; } = new();
    public Dictionary<string, string> ProjectValues { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, Dictionary<string, string>> SheetValues { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool IsEmpty => Templates.Count + Fields.Count + Sets.Count + Revisions.Count + ProjectValues.Count + SheetValues.Count == 0;
}

/// <summary>
/// Civil Survey 4D's sheet code reads its templates, fields, values and revisions from program-wide stores;
/// here those stores are the open project's <see cref="SheetData"/>, so a change goes through the project's
/// undo and is saved with it. <see cref="Use"/> points them at a project (the sheet renderer does it each time
/// it draws).
/// </summary>
public static class SheetStore
{
    [ThreadStatic] internal static SheetData? _data;
    [ThreadStatic] internal static Model.Project? _project;

    public static SheetData Data => _data ??= new SheetData();
    public static Model.Project? Project => _project;

    public static void Use(Model.Project p)
    {
        _project = p;
        _data = p.SheetData;
    }

    public static IReadOnlyList<Sheet> Sheets => (IReadOnlyList<Sheet>?)_project?.Sheets ?? Array.Empty<Sheet>();
    public static IReadOnlyList<SheetSize> Sizes => SheetSize.Standard;
    /// <summary>A template's size when none is given: ANSI D, as in Civil Survey 4D.</summary>
    public static SheetSize DefaultSize => SheetSize.Find("ANSI D (22 x 34)");
}

/// <summary>Writes <see cref="SheetData"/> as a standards bundle plus Civil's value and revision records.</summary>
public sealed class SheetDataConverter : JsonConverter<SheetData>
{
    private sealed record ValueDto(string Key, string Value);
    private sealed record SheetValueDto(string Sheet, string Key, string Value);
    private sealed class RevisionDto
    {
        public string Id { get; set; } = "";
        public string Date { get; set; } = "";
        public string Description { get; set; } = "";
        public string By { get; set; } = "";
        public string Scope { get; set; } = "Project";
        public string Status { get; set; } = "Draft";
        public int Order { get; set; }
        public List<string> Sheets { get; set; } = new();
    }
    private sealed class Dto
    {
        public JsonElement? Standards { get; set; }
        public List<ValueDto> ProjectValues { get; set; } = new();
        public List<SheetValueDto> SheetValues { get; set; } = new();
        public List<RevisionDto> Revisions { get; set; } = new();
    }

    public override SheetData Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var dto = JsonSerializer.Deserialize<Dto>(ref reader) ?? new Dto();
        var data = new SheetData();
        var (was, wasProject) = (SheetStoreAccess.Swap(data, null));
        try
        {
            if (dto.Standards is { ValueKind: JsonValueKind.Object } s) Shared.Standards.Read(s.GetRawText());
        }
        finally { SheetStoreAccess.Swap(was, wasProject); }
        foreach (var v in dto.ProjectValues) if (v.Key.Length > 0) data.ProjectValues[v.Key] = v.Value;
        foreach (var v in dto.SheetValues)
        {
            if (v.Sheet.Length == 0 || v.Key.Length == 0) continue;
            if (!data.SheetValues.TryGetValue(v.Sheet, out var d)) data.SheetValues[v.Sheet] = d = new(StringComparer.OrdinalIgnoreCase);
            d[v.Key] = v.Value;
        }
        foreach (var r in dto.Revisions)
        {
            var rec = new RevisionRecord
            {
                Id = r.Id, Date = r.Date, Description = r.Description, By = r.By, Order = r.Order,
                Scope = Enum.TryParse<RevisionScope>(r.Scope, true, out var sc) ? sc : RevisionScope.Project,
                Status = Enum.TryParse<RevisionStatus>(r.Status, true, out var st) ? st : RevisionStatus.Draft,
            };
            rec.Sheets.AddRange(r.Sheets);
            data.Revisions.Add(rec);
        }
        return data;
    }

    public override void Write(Utf8JsonWriter writer, SheetData value, JsonSerializerOptions options)
    {
        var dto = new Dto();
        if (value.Templates.Count + value.Fields.Count + value.Sets.Count > 0)
        {
            var (was, wasProject) = SheetStoreAccess.Swap(value, null);
            try { dto.Standards = JsonDocument.Parse(Shared.Standards.Write()).RootElement.Clone(); }
            finally { SheetStoreAccess.Swap(was, wasProject); }
        }
        dto.ProjectValues = value.ProjectValues.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase).Select(k => new ValueDto(k.Key, k.Value)).ToList();
        dto.SheetValues = value.SheetValues.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase)
            .SelectMany(s => s.Value.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase).Select(k => new SheetValueDto(s.Key, k.Key, k.Value))).ToList();
        dto.Revisions = value.Revisions.Select(r => new RevisionDto
        {
            Id = r.Id, Date = r.Date, Description = r.Description, By = r.By, Order = r.Order,
            Scope = r.Scope.ToString(), Status = r.Status.ToString(), Sheets = r.Sheets.ToList(),
        }).ToList();
        JsonSerializer.Serialize(writer, dto);
    }
}

internal static class SheetStoreAccess
{
    /// <summary>Points the stores at another data set for a moment; returns what they pointed at.</summary>
    public static (SheetData? data, Model.Project? project) Swap(SheetData? data, Model.Project? project)
    {
        var was = (SheetStore._data, SheetStore._project);
        SheetStore._data = data;
        SheetStore._project = project;
        return was;
    }
}
