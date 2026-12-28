using Architecture4D.Core.Annotation;
using Architecture4D.Core.Geometry;

namespace Architecture4D.Core.Model;

/// <summary>A drawing layer, named by the US National CAD Standard: discipline, major group, minor group.</summary>
public sealed record DrawingLayer(string Name, string Description, string Group);

/// <summary>
/// The architectural layers a project's views are drawn on (the layer selector beside Plan, 3D and Sheet,
/// like Civil Survey 4D's layer selector). Every element is on the layer of its category; some of its lines
/// on a layer of their own (ceiling joists, the structure above). A layer turned off is left out of the plan,
/// the 3D view and the sheets.
/// </summary>
public static class DrawingLayers
{
    public const string CeilingFraming = "A-CLNG-FRAM";
    public const string StructureAbove = "S-FRAM-ABV";
    public const string Dimensions = "A-ANNO-DIMS";
    public const string Notes = "A-ANNO-NOTE";
    public const string Grids = "A-GRID";

    public static readonly IReadOnlyList<DrawingLayer> All = new DrawingLayer[]
    {
        new("A-WALL", "Walls", "Architecture"),
        new("A-DOOR", "Doors", "Architecture"),
        new("A-GLAZ", "Windows", "Architecture"),
        new("A-GLAZ-CURT", "Storefront and curtain wall", "Architecture"),
        new("A-FLOR", "Floors and slabs", "Architecture"),
        new("A-FLOR-STRS", "Stairs", "Architecture"),
        new("A-FLOR-HRAL", "Railings", "Architecture"),
        new("A-CLNG", "Ceilings", "Architecture"),
        new(CeilingFraming, "Ceiling joists", "Architecture"),
        new("A-ROOF", "Roofs", "Architecture"),
        new("A-AREA-IDEN", "Rooms", "Architecture"),
        new("A-FLOR-CASE", "Casework", "Interiors"),
        new("A-FURN", "Furniture", "Interiors"),
        new("A-EQPM", "Equipment", "Interiors"),
        new("A-GENM", "Generic models", "Interiors"),
        new("S-COLS", "Columns", "Structure"),
        new("S-BEAM", "Beams", "Structure"),
        new(StructureAbove, "Structure above: the floor framing and beams over this floor", "Structure"),
        new("E-LITE", "Lighting", "Systems"),
        new("P-FIXT", "Plumbing fixtures", "Systems"),
        new("L-PLNT", "Planting", "Site"),
        new("L-SITE", "Hardscape and lawn", "Site"),
        new("C-TOPO", "Topography and grading", "Site"),
        new("L-IRRG", "Irrigation", "Site"),
        new("C-STRM", "Stormwater and LID: gutters' rain barrels, cisterns, rain gardens", "Site"),
        new("L-SITE-FEAT", "Rocks, boulders and water features", "Site"),
        new("P-PIPE", "Plumbing piping", "Systems"),
        new("M-DUCT", "Ductwork", "Systems"),
        new("M-EQPM", "Mechanical equipment", "Systems"),
        new("E-COND", "Conduit", "Systems"),
        new("E-POWR", "Electrical devices: receptacles, switches", "Systems"),
        new("E-EQPM", "Electrical equipment: panels", "Systems"),
        new(Dimensions, "Dimensions", "Annotation"),
        new(Notes, "Text, leaders, tags and labels", "Annotation"),
        new(Grids, "Grid lines", "Annotation"),
    };

    public static string Of(Category c) => c switch
    {
        Category.Walls => "A-WALL",
        Category.Doors => "A-DOOR",
        Category.Windows => "A-GLAZ",
        Category.Storefronts => "A-GLAZ-CURT",
        Category.Floors => "A-FLOR",
        Category.Stairs => "A-FLOR-STRS",
        Category.Railings => "A-FLOR-HRAL",
        Category.Ceilings => "A-CLNG",
        Category.Roofs => "A-ROOF",
        Category.Rooms => "A-AREA-IDEN",
        Category.Casework => "A-FLOR-CASE",
        Category.Furniture => "A-FURN",
        Category.SpecialtyEquipment => "A-EQPM",
        Category.Columns => "S-COLS",
        Category.StructuralFraming => "S-BEAM",
        Category.LightingFixtures => "E-LITE",
        Category.PlumbingFixtures => "P-FIXT",
        Category.Planting => "L-PLNT",
        Category.Hardscape => "L-SITE",
        Category.Topography => "C-TOPO",
        Category.Irrigation => "L-IRRG",
        Category.Stormwater => "C-STRM",
        Category.SiteFeatures => "L-SITE-FEAT",
        Category.Piping => "P-PIPE",
        Category.Ducts => "M-DUCT",
        Category.MechanicalEquipment => "M-EQPM",
        Category.Conduit => "E-COND",
        Category.ElectricalDevices => "E-POWR",
        Category.ElectricalEquipment => "E-EQPM",
        _ => "A-GENM",
    };

    public static string Of(Element e) => Of(e.Category);
    public static string Of(Element e, PlanCurve c) => c.Layer ?? Of(e);

    /// <summary>One line of a plan: whose it is, the line, and whether it is the structure above, seen from below.</summary>
    public readonly record struct Line(Element Element, PlanCurve Curve, bool Above);

    /// <summary>
    /// What a level's plan draws, layer by layer: its own elements' lines on the layers that are on, and - when
    /// S-FRAM-ABV is on - the floor framing and beams of the level above, dashed, which is the structure over it.
    /// </summary>
    public static IEnumerable<Line> PlanLines(Document doc, Guid levelId)
    {
        var p = doc.Project;
        foreach (var (e, g) in doc.All())
        {
            if (e.LevelId != levelId) continue;
            foreach (var c in g.Plan)
                if (p.LayerShown(Of(e, c))) yield return new Line(e, c, false);
        }
        var levels = p.Levels.OrderBy(l => l.Elevation).ToList();
        int i = levels.FindIndex(l => l.Id == levelId);
        // a stair rising from the floor below shows on this one, going down
        if (i > 0)
        {
            var below = levels[i - 1].Id;
            foreach (var (e, g) in doc.All())
                if (e.LevelId == below)
                    foreach (var c in g.FromAbove)
                        if (p.LayerShown(Of(e, c))) yield return new Line(e, c, true);
        }
        if (!p.LayerShown(StructureAbove)) yield break;
        if (i < 0 || i + 1 >= levels.Count) yield break;
        var above = levels[i + 1].Id;
        foreach (var (e, g) in doc.All())
            if (e.LevelId == above)
                foreach (var c in g.Above)
                    yield return new Line(e, c with { Style = PlanStyle.Hidden, Layer = StructureAbove }, true);
    }

    /// <summary>Whether an annotation line or text should show: element labels on their element's layer, dimensions and notes on theirs.</summary>
    public static bool Shows(Project p, Guid owner)
    {
        if (p.Find<Element>(owner) is { } e) return p.LayerShown(Of(e));
        if (p.Annotations.Dimensions.Any(d => d.Id == owner)) return p.LayerShown(Dimensions);
        return p.LayerShown(Notes);
    }

    /// <summary>The annotation of a level with what is on layers that are off taken out.</summary>
    public static AnnotationGraphics Filter(Project p, AnnotationGraphics g)
    {
        if (p.LayersOff.Count == 0) return g;
        var f = new AnnotationGraphics();
        f.Lines.AddRange(g.Lines.Where(l => Shows(p, l.Owner)));
        f.Texts.AddRange(g.Texts.Where(t => Shows(p, t.Owner)));
        return f;
    }
}
