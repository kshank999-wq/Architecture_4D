using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;
using Architecture4D.Core.Parameters;

namespace Architecture4D.Core.Families;

/// <summary>
/// A loadable, parametric component — door, window, column, light, furniture — described as data:
/// parameters with formulas, named types, and parts whose sizes and positions are formulas too
/// (FAM-01, FAM-02, ID-03). The same format is what the furniture and component creator saves, so a
/// family made by a user is indistinguishable from one shipped with the program.
///
/// Local frame: X along the host (or the front of the object), Y toward the exterior / back,
/// Z up, origin at the insertion point on the host's base. Lengths are feet; formulas may use units.
/// </summary>
public sealed class FamilyDefinition
{
    public string Name { get; set; } = "";
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public Category Category { get; set; } = Category.GenericModels;
    /// <summary>"Wall" for doors and windows; null for freestanding.</summary>
    public string? Host { get; set; }
    public int Version { get; set; } = 1;
    public string? Description { get; set; }
    public string? Manufacturer { get; set; }
    public string? Source { get; set; }
    public string? License { get; set; }
    /// <summary>Library approval (LIB-01): Approved, Draft or Unverified.</summary>
    public string Status { get; set; } = "Approved";
    public List<string> Tags { get; set; } = new();

    public List<ParameterDef> Parameters { get; set; } = new();
    /// <summary>Type name → type parameter values.</summary>
    public Dictionary<string, Dictionary<string, object?>> Types { get; set; } = new();
    public List<FamilyPart> Parts { get; set; } = new();
    /// <summary>Plan symbol; when empty the outline of every part's footprint is drawn.</summary>
    public List<PlanSymbol> Plan { get; set; } = new();
    public OpeningSpec? Opening { get; set; }
    public LightSpec? Light { get; set; }
    /// <summary>A door or window made in the creator: when set, its solids and plan come from <see cref="Openings.OpeningGenerator"/>, not <see cref="Parts"/>.</summary>
    public Openings.OpeningAssembly? Assembly { get; set; }
    /// <summary>Clearance in front of the object, for clash and accessibility checks (ID-03).</summary>
    public string? FrontClearance { get; set; }

    public string DefaultType => Types.Keys.FirstOrDefault() ?? "Default";

    public ResolvedParameters Resolve(string? typeName, IReadOnlyDictionary<string, object?>? instance,
                                      IReadOnlyDictionary<string, object>? context = null, ResolvedParameters? lastGood = null)
    {
        Dictionary<string, object?>? tv = null;
        if (typeName != null) Types.TryGetValue(typeName, out tv);
        tv ??= Types.Values.FirstOrDefault();
        return ParameterResolver.Resolve(Parameters, tv, instance, lastGood, context);
    }

    public string ToJson() => JsonSerializer.Serialize(this, FamilyJson.Options);
    public static FamilyDefinition FromJson(string json) =>
        JsonSerializer.Deserialize<FamilyDefinition>(json, FamilyJson.Options)
        ?? throw new InvalidDataException("not a component");
}

public static class FamilyJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };
}

/// <summary>
/// One solid of a family. Every number is a formula string: "Width - 2*Frame", "1 1/2\"", "36\"".
/// <see cref="Repeat"/> makes an array; inside it <c>i</c> is the index from 0.
/// </summary>
public sealed class FamilyPart
{
    public string Name { get; set; } = "";
    /// <summary>box | cylinder | sphere | extrusion</summary>
    public string Shape { get; set; } = "box";
    /// <summary>A material name, or a Material parameter's name prefixed with '=' (e.g. "=Leaf Material").</summary>
    public string Material { get; set; } = "Default";
    // box: min corner and size; cylinder: base centre, Radius, Height along Axis; sphere: centre, Radius
    public string X { get; set; } = "0";
    public string Y { get; set; } = "0";
    public string Z { get; set; } = "0";
    public string? Sx { get; set; }
    public string? Sy { get; set; }
    public string? Sz { get; set; }
    public string? Radius { get; set; }
    public string? Height { get; set; }
    /// <summary>z (default), x or y, for cylinders.</summary>
    public string Axis { get; set; } = "z";
    /// <summary>For extrusions: a closed outline in the part's XY plane as formula pairs, extruded by Sz.</summary>
    public List<string[]>? Profile { get; set; }
    /// <summary>Rotations in degrees about the part's own origin (X, Y, Z): applied Z then Y then X.</summary>
    public string? RotX { get; set; }
    public string? RotY { get; set; }
    public string? RotZ { get; set; }
    public string? Repeat { get; set; }
    public string? Dx { get; set; }
    public string? Dy { get; set; }
    public string? Dz { get; set; }
    /// <summary>Formula that hides the part when false: "Drawers > 0", "Has Arms".</summary>
    public string? Visible { get; set; }
    /// <summary>Adds this part to the family's cut list (casework, built-ins).</summary>
    public bool Cut { get; set; }
}

/// <summary>A plan-view mark: line, rect, arc (door swing) or circle.</summary>
public sealed class PlanSymbol
{
    public string Type { get; set; } = "line";
    public string? X1 { get; set; }
    public string? Y1 { get; set; }
    public string? X2 { get; set; }
    public string? Y2 { get; set; }
    public string? X { get; set; }
    public string? Y { get; set; }
    public string? Sx { get; set; }
    public string? Sy { get; set; }
    public string? R { get; set; }
    /// <summary>Degrees, counter-clockwise from local +X.</summary>
    public string? Start { get; set; }
    public string? Sweep { get; set; }
    public string? Visible { get; set; }
    public string Style { get; set; } = "Symbol";
}

/// <summary>The hole a hosted family cuts in its wall, relative to the host base and opening centre.</summary>
public sealed class OpeningSpec
{
    public string Width { get; set; } = "Width";
    public string Height { get; set; } = "Height";
    public string Sill { get; set; } = "0";
}

/// <summary>Photometric data that becomes a light in renders and in the lighting calculation.</summary>
public sealed class LightSpec
{
    public string Lumens { get; set; } = "Lumens";
    public string Cct { get; set; } = "3000";
    public string BeamAngle { get; set; } = "120";
    /// <summary>Point | Spot | Area</summary>
    public string Shape { get; set; } = "Spot";
    public string X { get; set; } = "0";
    public string Y { get; set; } = "0";
    public string Z { get; set; } = "0";
    /// <summary>Downward unless set; "0,0,1" for uplights.</summary>
    public string? Direction { get; set; }
    public string? Width { get; set; }
    public string? Length { get; set; }
}

/// <summary>All families available to a project: the shipped library plus the project's own.</summary>
public sealed class FamilyLibrary
{
    private readonly Dictionary<string, FamilyDefinition> _families = new(StringComparer.OrdinalIgnoreCase);

    public IEnumerable<FamilyDefinition> All => _families.Values.OrderBy(f => f.Category).ThenBy(f => f.Name);
    public FamilyDefinition? Find(string name) => _families.TryGetValue(name, out var f) ? f : null;
    public IEnumerable<FamilyDefinition> InCategory(Category c) => All.Where(f => f.Category == c);

    public void Add(FamilyDefinition f) => _families[f.Name] = f;

    /// <summary>Library search across name, category, tags and manufacturer (LIB-01).</summary>
    public IEnumerable<FamilyDefinition> Search(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return All.Where(f => words.All(w =>
            f.Name.Contains(w, StringComparison.OrdinalIgnoreCase) ||
            f.Category.ToString().Contains(w, StringComparison.OrdinalIgnoreCase) ||
            (f.Manufacturer?.Contains(w, StringComparison.OrdinalIgnoreCase) ?? false) ||
            f.Tags.Any(t => t.Contains(w, StringComparison.OrdinalIgnoreCase))));
    }

    private static FamilyLibrary? _builtIn;
    private static readonly object Gate = new();

    /// <summary>The families shipped inside the program (Library/families/*.json).</summary>
    public static FamilyLibrary BuiltIn()
    {
        lock (Gate)
        {
            if (_builtIn != null) return _builtIn;
            var lib = new FamilyLibrary();
            var asm = typeof(FamilyLibrary).Assembly;
            foreach (var name in asm.GetManifestResourceNames().Where(n => n.StartsWith("families/") && n.EndsWith(".json")))
            {
                using var s = asm.GetManifestResourceStream(name)!;
                using var r = new StreamReader(s);
                var json = r.ReadToEnd();
                try { lib.Add(FamilyDefinition.FromJson(json)); }
                catch (JsonException e) { throw new InvalidDataException($"built-in component {name}: {e.Message}", e); }
            }
            return _builtIn = lib;
        }
    }

    /// <summary>The shipped library plus <paramref name="projectFamilies"/>, the project's versions winning.</summary>
    public static FamilyLibrary For(IEnumerable<FamilyDefinition> projectFamilies)
    {
        var lib = new FamilyLibrary();
        foreach (var f in BuiltIn().All) lib.Add(f);
        foreach (var f in projectFamilies) lib.Add(f);
        return lib;
    }
}
