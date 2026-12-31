using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Architecture4D.Core.Families;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Interop;
using Architecture4D.Core.Parameters;
using Architecture4D.Core.Units;

namespace Architecture4D.Core.Model;

/// <summary>
/// Where the model sits in the world (INT-04): the survey coordinates of the model origin, the
/// rotation from project north to true/grid north and the elevation datum. Stored, never applied
/// silently — exports and the Civil Survey link convert explicitly.
/// </summary>
public sealed class ProjectLocation
{
    /// <summary>Survey (northing/easting/elevation as X=easting, Y=northing, Z) of model (0,0,0), feet.</summary>
    public Vec3 SurveyPointOfOrigin { get; set; }
    /// <summary>Degrees counter-clockwise from model +Y to grid north.</summary>
    public double AngleToNorth { get; set; }
    public string CoordinateSystem { get; set; } = "Unspecified";
    public string VerticalDatum { get; set; } = "Unspecified";

    /// <summary>
    /// The project center: the working center of the drawing, a point on the building (model feet)
    /// that is not the survey's origin. The survey coordinates stay as they are; plans, elevations,
    /// sections and site plans are centred on this point, so every sheet lines up. Null until set,
    /// when views centre on what they show.
    /// </summary>
    public Vec2? Center { get; set; }
    public string CenterName { get; set; } = "Project Center";

    /// <summary>The center's survey coordinates (easting, northing, elevation of level 1's floor).</summary>
    public Vec3? CenterSurvey => Center is { } c ? ToSurvey(new Vec3(c.X, c.Y, 0)) : null;

    /// <summary>Puts the center on the survey point given in survey coordinates.</summary>
    public void SetCenterFromSurvey(double easting, double northing) =>
        Center = FromSurvey(new Vec3(easting, northing, SurveyPointOfOrigin.Z)).XY;

    public Vec3 ToSurvey(Vec3 model)
    {
        double a = AngleToNorth * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
        return new Vec3(SurveyPointOfOrigin.X + model.X * c - model.Y * s,
                        SurveyPointOfOrigin.Y + model.X * s + model.Y * c,
                        SurveyPointOfOrigin.Z + model.Z);
    }

    public Vec3 FromSurvey(Vec3 survey)
    {
        double a = -AngleToNorth * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
        var d = survey - SurveyPointOfOrigin;
        return new Vec3(d.X * c - d.Y * s, d.X * s + d.Y * c, d.Z);
    }
}

/// <summary>
/// An Architecture 4D project: one discipline-owned dataset (INT-01) with its levels, grids,
/// elements, types, materials and links. Saved as JSON with the .a4d extension, the sibling of
/// Civil Survey 4D's .cs4d companion file.
/// </summary>
public sealed class Project
{
    public const int CurrentSchemaVersion = 1;
    public const string FileExtension = ".a4d";

    public Guid Id { get; set; } = Guid.NewGuid();
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public string Application { get; set; } = "Architecture 4D";
    public string Name { get; set; } = "Untitled";
    public UnitSystem Units { get; set; } = UnitSystem.Imperial;
    public ProjectLocation Location { get; set; } = new();
    /// <summary>Design conditions for the heating and cooling loads (HVACDESIGN).</summary>
    public Mep.HvacDesign Hvac { get; set; } = new();
    /// <summary>The drawing layers turned off (see <see cref="DrawingLayers"/>); everything else shows.</summary>
    /// <summary>Elevations and sections not placed on a sheet yet (the browser lists these with the placed ones).</summary>
    public List<Sheets.Viewport> Views { get; set; } = new();

    /// <summary>A view by id: one of <see cref="Views"/>, or a viewport on a sheet (with its sheet).</summary>
    public (Sheets.Viewport vp, Sheets.Sheet? sheet)? FindView(Guid id)
    {
        if (Views.FirstOrDefault(v => v.Id == id) is { } free) return (free, null);
        foreach (var s in Sheets) if (s.Viewports.FirstOrDefault(v => v.Id == id) is { } vp) return (vp, s);
        return null;
    }

    /// <summary>Walkthroughs recorded from the 3D view, for videos.</summary>
    public List<Video.Walkthrough> Walkthroughs { get; set; } = new();

    /// <summary>The project's details (wall sections, connections...), placed on detail sheets.</summary>
    public List<Details.Detail> Details { get; set; } = new();
    /// <summary>A detail added to the project goes onto the detail sheets (A-501...) by itself.</summary>
    public bool AutoDetailSheets { get; set; } = true;
    public HashSet<string> LayersOff { get; set; } = new(StringComparer.OrdinalIgnoreCase) { DrawingLayers.CeilingFraming, DrawingLayers.StructureAbove };
    public bool LayerShown(string layer) => !LayersOff.Contains(layer);
    /// <summary>Title block templates, field values and revisions: Civil Survey 4D's sheet system, shared (docs/SHARED-FEATURES.md).</summary>
    public Sheets.Shared.SheetData SheetData { get; set; } = new();
    /// <summary>Increments on every committed change (SYNC-01).</summary>
    public long Revision { get; set; }

    public List<Level> Levels { get; set; } = new();
    public List<GridLine> Grids { get; set; } = new();
    /// <summary>Drawing sheets with their title blocks and placed views (DOC-01).</summary>
    public List<Sheets.Sheet> Sheets { get; set; } = new();
    /// <summary>Dimensions, notes and tags placed by hand on plans (DOC-02).</summary>
    public Annotation.AnnotationSet Annotations { get; set; } = new();
    public List<Element> Elements { get; set; } = new();
    public List<AssemblyType> Assemblies { get; set; } = new();
    public List<Material> Materials { get; set; } = new();
    /// <summary>Families created or overridden in this project; the shipped library is not copied in.</summary>
    public List<FamilyDefinition> Families { get; set; } = new();
    public List<CivilLink> CivilLinks { get; set; } = new();
    /// <summary>Publish the coordination package beside the project on every save, for Civil Survey 4D drawings that link it.</summary>
    public bool PublishOnSave { get; set; } = true;
    public List<ScanLink> Scans { get; set; } = new();
    /// <summary>What door and window captures measured from scans, linked from the instances they made (DW-02).</summary>
    public List<Openings.OpeningEvidence> Evidence { get; set; } = new();
    public List<AuditEntry> Audit { get; set; } = new();
    /// <summary>Clashes found by the clash check, tracked to a close (CLASH-03).</summary>
    public List<Clash.ClashIssue> Issues { get; set; } = new();

    [JsonIgnore] private FamilyLibrary? _library;
    [JsonIgnore] public FamilyLibrary Library => _library ??= FamilyLibrary.For(Families);
    public void InvalidateLibrary() => _library = null;

    public static Project CreateNew(string name = "Untitled", UnitSystem units = UnitSystem.Imperial)
    {
        var p = new Project { Name = name, Units = units };
        p.Levels.Add(new Level { Name = "Level 1", Elevation = 0 });
        p.Levels.Add(new Level { Name = "Level 2", Elevation = 10 });
        p.Materials.AddRange(StandardMaterials.All());
        p.Assemblies.AddRange(StandardAssemblies.All());
        return p;
    }

    public Level? Level(Guid id) => Levels.FirstOrDefault(l => l.Id == id);
    public Level? LevelByName(string name) => Levels.FirstOrDefault(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    public double LevelElevation(Guid id) => Level(id)?.Elevation ?? 0;
    /// <summary>The next storey above, for "up to next level" heights.</summary>
    public Level? LevelAbove(Guid id)
    {
        var l = Level(id);
        return l == null ? null : Levels.Where(x => x.Elevation > l.Elevation + 1e-6).OrderBy(x => x.Elevation).FirstOrDefault();
    }

    public Element? Find(Guid id) => Elements.FirstOrDefault(e => e.Id == id);
    public T? Find<T>(Guid id) where T : Element => Elements.OfType<T>().FirstOrDefault(e => e.Id == id);
    public Material? Material(string name) => Materials.FirstOrDefault(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    public AssemblyType? Assembly(string name) => Assemblies.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    // ---------------------------------------------------------------- persistence
    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
        PropertyNameCaseInsensitive = true,
    };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static Project FromJson(string json)
    {
        var p = JsonSerializer.Deserialize<Project>(json, Json) ?? throw new InvalidDataException("not an Architecture 4D project");
        if (p.SchemaVersion > CurrentSchemaVersion)
            throw new InvalidDataException($"this project was saved by a newer Architecture 4D (schema {p.SchemaVersion}); this version reads up to {CurrentSchemaVersion}");
        return p;
    }

    /// <summary>Writes atomically: to a temporary file first, then swapped in, so a crash never leaves half a project (NFR-02).</summary>
    public void Save(string path)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, ToJson(), Encoding.UTF8);
        if (File.Exists(path))
        {
            File.Copy(path, path + ".bak", overwrite: true);
            File.Replace(tmp, path, null);
        }
        else File.Move(tmp, path);
    }

    public static Project Load(string path) => FromJson(File.ReadAllText(path, Encoding.UTF8));

    /// <summary>SHA-256 of an element's stored form; equal hashes mean nothing about it changed.</summary>
    public static string Hash(Element e) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(e, Json))));
}

public sealed record AuditEntry(long Revision, DateTime Utc, string Author, string Action, int Added, int Modified, int Removed);

/// <summary>Wall, floor, roof and ceiling assemblies a new project starts with.</summary>
public static class StandardAssemblies
{
    private static double In(double inches) => inches / 12.0;

    /// <summary>A pitched roof of a roofing over underlayment and sheathing on 2x10 rafters.</summary>
    private static AssemblyType Pitched(string name, string roofing, double roofingInches) => new()
    {
        Name = name, Category = Category.Roofs,
        Layers =
        {
            new(roofing, In(roofingInches), LayerFunction.Finish),
            new("Membrane - Underlayment", In(0.0625), LayerFunction.Membrane),
            new("Sheathing - Plywood", In(5.0 / 8), LayerFunction.Substrate),
            new("Wood Stud", In(9.25), LayerFunction.Structure),
        },
    };

    public static IEnumerable<AssemblyType> All() => new[]
    {
        new AssemblyType
        {
            Name = "Exterior - 2x6 Wood Stud, Fiber Cement", Category = Category.Walls,
            Source = "Generic residential assembly (not a listed design)",
            Layers =
            {
                new("Siding - Fiber Cement", In(5.0 / 16), LayerFunction.Finish),
                new("Sheathing - OSB", In(7.0 / 16), LayerFunction.Substrate),
                new("Insulation - Batt", In(5.5), LayerFunction.Structure),
                new("Gypsum Board", In(0.5), LayerFunction.Finish),
            },
        },
        new AssemblyType
        {
            Name = "Exterior - Brick Veneer on 2x6", Category = Category.Walls,
            Source = "Generic residential assembly (not a listed design)",
            Layers =
            {
                new("Brick - Red", In(3.625), LayerFunction.Finish),
                new("Default", In(1), LayerFunction.AirSpace),
                new("Sheathing - OSB", In(7.0 / 16), LayerFunction.Substrate),
                new("Insulation - Batt", In(5.5), LayerFunction.Structure),
                new("Gypsum Board", In(0.5), LayerFunction.Finish),
            },
        },
        new AssemblyType
        {
            Name = "Exterior - 8\" CMU, Stucco", Category = Category.Walls,
            Layers =
            {
                new("Stucco - White", In(0.875), LayerFunction.Finish),
                new("CMU", In(7.625), LayerFunction.Structure),
                new("Insulation - Rigid", In(1.5), LayerFunction.Insulation),
                new("Gypsum Board", In(0.5), LayerFunction.Finish),
            },
        },
        new AssemblyType
        {
            Name = "Interior - 2x4 Partition", Category = Category.Walls,
            Layers =
            {
                new("Gypsum Board", In(0.5), LayerFunction.Finish),
                new("Wood Stud", In(3.5), LayerFunction.Structure),
                new("Gypsum Board", In(0.5), LayerFunction.Finish),
            },
        },
        new AssemblyType
        {
            Name = "Generic - 8\" Concrete", Category = Category.Walls,
            Layers = { new("Concrete", In(8), LayerFunction.Structure) },
        },
        new AssemblyType
        {
            Name = "Floor - Wood Joist, Oak", Category = Category.Floors,
            Layers =
            {
                new("Wood - White Oak Floor", In(0.75), LayerFunction.Finish),
                new("Sheathing - OSB", In(0.75), LayerFunction.Substrate),
                new("Wood Stud", In(11.25), LayerFunction.Structure),
            },
        },
        new AssemblyType
        {
            Name = "Slab on Grade - 4\" Concrete", Category = Category.Floors,
            Layers = { new("Concrete - Polished", In(4), LayerFunction.Structure) },
        },
        new AssemblyType
        {
            Name = "Roof - Asphalt Shingle on Rafters", Category = Category.Roofs,
            Layers =
            {
                new("Roofing - Asphalt Shingle", In(0.25), LayerFunction.Finish),
                new("Sheathing - OSB", In(5.0 / 8), LayerFunction.Substrate),
                new("Wood Stud", In(9.25), LayerFunction.Structure),
            },
        },
        Pitched("Roof - Clay Tile on Rafters", "Roofing - Clay Tile", 0.75),
        Pitched("Roof - Concrete Tile on Rafters", "Roofing - Concrete Tile", 0.75),
        Pitched("Roof - Slate on Rafters", "Roofing - Slate", 0.375),
        Pitched("Roof - Corrugated Metal on Rafters", "Roofing - Corrugated Metal", 0.75),
        new AssemblyType
        {
            Name = "Roof - Modified Bitumen, Low Slope", Category = Category.Roofs,
            Layers =
            {
                new("Roofing - Modified Bitumen", In(0.25), LayerFunction.Finish),
                new("Insulation - Rigid", In(4), LayerFunction.Insulation),
                new("Sheathing - Plywood", In(0.75), LayerFunction.Substrate),
            },
        },
        new AssemblyType
        {
            Name = "Roof - Standing Seam Metal", Category = Category.Roofs,
            Layers =
            {
                new("Roofing - Standing Seam", In(1), LayerFunction.Finish),
                new("Insulation - Rigid", In(4), LayerFunction.Insulation),
                new("Sheathing - OSB", In(5.0 / 8), LayerFunction.Substrate),
            },
        },
        new AssemblyType
        {
            Name = "Ceiling - 5/8\" Gypsum", Category = Category.Ceilings,
            Layers = { new("Paint - Warm White", In(0.625), LayerFunction.Finish) },
        },
    };
}

/// <summary>
/// What an element's regeneration can see: the project, levels, the hosted openings of a wall, the
/// joins at its ends and the family library. Results already produced this pass are cached so a
/// wall reading its doors' rough openings resolves each door only once.
/// </summary>
public sealed class RegenContext
{
    public Project Project { get; }
    public FamilyLibrary Library => Project.Library;
    private readonly Dictionary<Guid, ResolvedParameters> _params = new();
    private readonly Dictionary<Guid, ResolvedParameters> _lastGood;

    public RegenContext(Project project, Dictionary<Guid, ResolvedParameters>? lastGood = null)
    {
        Project = project;
        _lastGood = lastGood ?? new();
    }

    public double Elevation(Guid levelId) => Project.LevelElevation(levelId);

    public IEnumerable<FamilyInstance> Hosted(Guid hostId) =>
        Project.Elements.OfType<FamilyInstance>().Where(f => f.HostId == hostId);

    /// <summary>Resolves (and caches) a family instance's parameters, keeping last-good values for failures.</summary>
    public ResolvedParameters Params(FamilyInstance fi, FamilyDefinition fam, IReadOnlyDictionary<string, object>? context = null)
    {
        if (_params.TryGetValue(fi.Id, out var r)) return r;
        _lastGood.TryGetValue(fi.Id, out var good);
        r = fam.Resolve(fi.TypeName, fi.Params, context, good);
        _params[fi.Id] = r;
        if (r.IsValid) _lastGood[fi.Id] = r;
        return r;
    }

    public IReadOnlyDictionary<Guid, ResolvedParameters> ResolvedThisPass => _params;
}
