using System.Text.Json.Serialization;
using Architecture4D.Core.Geometry;

namespace Architecture4D.Core.Model;

/// <summary>BIM categories. Each maps to an IFC class on export (see Export/IfcExporter).</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum Category
{
    Walls, Doors, Windows, Floors, Roofs, Ceilings, Columns, StructuralFraming, Stairs, Railings,
    Rooms, Furniture, Casework, LightingFixtures, PlumbingFixtures, SpecialtyEquipment, GenericModels, Storefronts, Planting, Hardscape, Topography, Irrigation,
    Stormwater, SiteFeatures, Piping, Ducts, Conduit, MechanicalEquipment, ElectricalDevices, ElectricalEquipment,
}

/// <summary>A line or curve drawn in plan views, already in model coordinates.</summary>
/// <summary>A plan line; <see cref="Layer"/> puts it on a layer other than its element's (ceiling joists, the structure above).</summary>
public sealed record PlanCurve(IReadOnlyList<Vec2> Points, bool Closed, PlanStyle Style, string? Layer = null);

public enum PlanStyle { Cut, Projection, Hidden, Swing, Symbol }

/// <summary>A light source that render engines should create, derived from a lighting fixture's photometric data.</summary>
public sealed record LightEmitter(
    Guid ElementId, Vec3 Position, Vec3 Direction, double Lumens, double ColorTemperatureK,
    double BeamAngleDeg, LightShape Shape, double Width = 0, double Length = 0);

public enum LightShape { Point, Spot, Area }

/// <summary>Everything an element produces when it regenerates.</summary>
public sealed class ElementGeometry
{
    /// <summary>Solids by material name.</summary>
    public Dictionary<string, Mesh> Meshes { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<PlanCurve> Plan { get; } = new();
    /// <summary>What the plan of the level below draws of this element as the structure over it (floor joists, beams).</summary>
    public List<PlanCurve> Above { get; } = new();
    /// <summary>What the plan of the level above draws of this element (a stair seen from its top floor, going down).</summary>
    public List<PlanCurve> FromAbove { get; } = new();
    public List<LightEmitter> Lights { get; } = new();
    /// <summary>Named quantities in model units (ft, SF, CF, count), traceable to this element (QTO-01).</summary>
    public Dictionary<string, double> Quantities { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Warnings found while regenerating: ambiguous joins, out-of-range parameters, missing host.</summary>
    public List<string> Warnings { get; } = new();
    /// <summary>Parts to make, for casework and framing (QTO-03).</summary>
    public List<CutPart> CutList { get; } = new();

    public MeshBuilder For(string material)
    {
        if (string.IsNullOrWhiteSpace(material)) material = "Default";
        if (!Meshes.TryGetValue(material, out var m)) { m = new Mesh(); Meshes[material] = m; }
        return new MeshBuilder(m);
    }

    public Box3 Bounds()
    {
        var b = Box3.Empty;
        foreach (var m in Meshes.Values) b = b.Union(m.Bounds());
        return b;
    }

    public void AddQuantity(string name, double value) =>
        Quantities[name] = Quantities.TryGetValue(name, out var v) ? v + value : value;
}

/// <summary>A piece to cut or buy, with real dimensions (feet).</summary>
public sealed record CutPart(string Part, string Material, double Length, double Width, double Thickness, int Count = 1, string? Note = null);

/// <summary>
/// Anything placed in the model. Every element has a stable id that survives edits, save, IFC export
/// and the Civil Survey 4D link (PRD-02, DATA-01).
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "$kind")]
[JsonDerivedType(typeof(Wall), "wall")]
[JsonDerivedType(typeof(FamilyInstance), "instance")]
[JsonDerivedType(typeof(Floor), "floor")]
[JsonDerivedType(typeof(Ceiling), "ceiling")]
[JsonDerivedType(typeof(Roof), "roof")]
[JsonDerivedType(typeof(Beam), "beam")]
[JsonDerivedType(typeof(Stair), "stair")]
[JsonDerivedType(typeof(Room), "room")]
[JsonDerivedType(typeof(Cabinet), "cabinet")]
[JsonDerivedType(typeof(ImportedElement), "imported")]
[JsonDerivedType(typeof(Storefront), "storefront")]
[JsonDerivedType(typeof(Landscape.Plant), "plant")]
[JsonDerivedType(typeof(Landscape.LandscapeArea), "landscapeArea")]
[JsonDerivedType(typeof(Landscape.Terrain), "terrain")]
[JsonDerivedType(typeof(Landscape.GradingPad), "gradingPad")]
[JsonDerivedType(typeof(Landscape.SpotElevation), "spotElevation")]
[JsonDerivedType(typeof(Landscape.SlopeArrow), "slopeArrow")]
[JsonDerivedType(typeof(Landscape.IrrigationHead), "irrigationHead")]
[JsonDerivedType(typeof(Landscape.IrrigationPipe), "irrigationPipe")]
[JsonDerivedType(typeof(Landscape.IrrigationEquipment), "irrigationEquipment")]
[JsonDerivedType(typeof(Landscape.RainwaterTank), "rainwaterTank")]
[JsonDerivedType(typeof(Landscape.RainGarden), "rainGarden")]
[JsonDerivedType(typeof(Mep.MepRun), "mepRun")]
[JsonDerivedType(typeof(Mep.MepDevice), "mepDevice")]
[JsonDerivedType(typeof(Landscape.WaterFeature), "waterFeature")]
public abstract class Element
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    /// <summary>The user's tag: door number, room number, cabinet mark.</summary>
    public string? Mark { get; set; }
    public Guid LevelId { get; set; }
    public string Phase { get; set; } = "New Construction";
    /// <summary>Instance parameter values set by the user; anything not here comes from the type or the default.</summary>
    public Dictionary<string, object?> Params { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    [JsonIgnore] public abstract Category Category { get; }

    /// <summary>Other elements this one's geometry is computed from (beyond its level).</summary>
    public virtual IEnumerable<Guid> DependsOn(Project p) => Array.Empty<Guid>();

    /// <summary>
    /// What regeneration leaves on the element besides its geometry (a wall's frame, a roof's lines): carried over
    /// from the same element before an undo or redo when its cached geometry is kept.
    /// </summary>
    public virtual void KeepRuntimeFrom(Element previous) { }

    public abstract ElementGeometry Generate(RegenContext ctx);

    public override string ToString() => $"{Category}: {(string.IsNullOrEmpty(Name) ? Id.ToString()[..8] : Name)}";
}

/// <summary>A building storey or reference level.</summary>
public sealed class Level
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Level 1";
    /// <summary>Elevation of the level in model feet (relative to the project base point).</summary>
    public double Elevation { get; set; }
    /// <summary>True for a storey (gets floor plans and appears in schedules); false for a reference level.</summary>
    public bool IsStorey { get; set; } = true;
}

/// <summary>A structural grid line with its bubble label.</summary>
public sealed class GridLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "A";
    public Vec2 Start { get; set; }
    public Vec2 End { get; set; }
}

/// <summary>What a layer of an assembly does; drives joins, framing and quantities.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LayerFunction { Structure, Substrate, Insulation, Finish, Membrane, AirBarrier, VaporBarrier, AirSpace }

public sealed class AssemblyLayer
{
    public string Material { get; set; } = "Default";
    public double Thickness { get; set; }
    public LayerFunction Function { get; set; } = LayerFunction.Structure;
    /// <summary>Coats of a paint or coating, 0 for a layer that is not coated; the thickness is the coats' dry film together.</summary>
    public int Coats { get; set; }
    /// <summary>What the layer is called in the wall builder and on sections, when it differs from its material.</summary>
    public string? Label { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string DisplayName => Label ?? (Coats > 0 ? $"{Material} ({Coats} coat{(Coats == 1 ? "" : "s")})" : Material);
    public AssemblyLayer() { }
    public AssemblyLayer(string material, double thickness, LayerFunction function)
    { Material = material; Thickness = thickness; Function = function; }
}

/// <summary>
/// A layered construction for walls, floors, roofs and ceilings (WALL-01). Layers run from the
/// exterior (or top) to the interior (or bottom).
/// </summary>
public sealed class AssemblyType
{
    public string Name { get; set; } = "";
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public Category Category { get; set; } = Category.Walls;
    public List<AssemblyLayer> Layers { get; set; } = new();
    public string? FireRating { get; set; }
    /// <summary>Where the rule or detail came from (WALL-04), shown with the assembly.</summary>
    public string? Source { get; set; }
    /// <summary>How walls of this type are framed and what they sit on; null for a solid or legacy assembly.</summary>
    public FramingSpec? Framing { get; set; }
    public double Thickness => Layers.Sum(l => l.Thickness);
    /// <summary>Thermal resistance from layer R-values only (no film coefficients or framing factor).</summary>
    public double NominalR(Func<string, Material?> mat) =>
        Layers.Sum(l => (mat(l.Material)?.RPerInch ?? 0) * l.Thickness * 12);
}
