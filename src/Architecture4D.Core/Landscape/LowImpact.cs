using System.Globalization;
using System.Text.Json.Serialization;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Landscape;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum StorageKind { RainBarrel, Cistern }

/// <summary>A size of rain barrel or cistern as sold: capacity and the tank's outside size.</summary>
public sealed record StorageSize(string Id, StorageKind Kind, double Gallons, double Diameter, double Height, string Note);

/// <summary>
/// Low impact development (LID): rainwater kept where it falls. Rain barrels and cisterns under downspouts,
/// rain gardens that soak in what overflows. Sizes are the common ones sold; the manufacturer and model are
/// entered on each element from the product chosen. Capture is worked out from the roof area each downspout
/// drains.
/// </summary>
public static class LowImpact
{
    /// <summary>Gallons of runoff per square foot of roof per inch of rain.</summary>
    public const double GallonsPerSfInch = 0.623;

    public static readonly IReadOnlyList<StorageSize> Sizes = new StorageSize[]
    {
        new("barrel-50", StorageKind.RainBarrel, 50, 24 / 12.0, 36 / 12.0, "Common round barrel, screened lid, spigot and overflow"),
        new("barrel-55", StorageKind.RainBarrel, 55, 23 / 12.0, 35 / 12.0, "Recycled 55-gal drum conversion"),
        new("barrel-60", StorageKind.RainBarrel, 60, 26 / 12.0, 38 / 12.0, ""),
        new("barrel-65", StorageKind.RainBarrel, 65, 26 / 12.0, 42 / 12.0, "Planter-top barrels are often this size"),
        new("barrel-80", StorageKind.RainBarrel, 80, 30 / 12.0, 40 / 12.0, ""),
        new("cistern-165", StorageKind.Cistern, 165, 32 / 12.0, 54 / 12.0, "Slim above-ground tank"),
        new("cistern-265", StorageKind.Cistern, 265, 38 / 12.0, 60 / 12.0, ""),
        new("cistern-305", StorageKind.Cistern, 305, 46 / 12.0, 48 / 12.0, ""),
        new("cistern-530", StorageKind.Cistern, 530, 54 / 12.0, 60 / 12.0, ""),
        new("cistern-1000", StorageKind.Cistern, 1000, 64 / 12.0, 78 / 12.0, ""),
        new("cistern-1500", StorageKind.Cistern, 1500, 84 / 12.0, 72 / 12.0, ""),
    };

    public static StorageSize? Size(string id) => Sizes.FirstOrDefault(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    /// <summary>The downspouts of every roof, with the roof area each drains (the roof's plan area shared among its downspouts).</summary>
    public static List<(Roof roof, Vec3 top, Vec3 bottom, double area)> Downspouts(Document doc)
    {
        var list = new List<(Roof, Vec3, Vec3, double)>();
        foreach (var (e, g) in doc.All())
            if (e is Roof r && r.PlacedDownspouts.Count > 0)
            {
                double area = g.Quantities.GetValueOrDefault("Footprint Area") + 0; // plan area takes the rain
                double each = area / r.PlacedDownspouts.Count;
                foreach (var d in r.PlacedDownspouts) list.Add((r, d.top, d.bottom, each));
            }
        return list;
    }

    /// <summary>The roof area draining to a point: every downspout whose foot is within reach of it.</summary>
    public static double Catchment(Document doc, Vec2 at, double reach = 6) =>
        Downspouts(doc).Where(d => d.bottom.XY.DistanceTo(at) <= reach).Sum(d => d.area);

    public static double Gallons(double roofSf, double inches) => roofSf * inches * GallonsPerSfInch;
}

/// <summary>A rain barrel or cistern under a downspout (LID): a tank on a stand, lid, spigot and overflow.</summary>
public sealed class RainwaterTank : Element
{
    public Vec2 Location { get; set; }
    public string Size { get; set; } = "barrel-55";
    public string Manufacturer { get; set; } = "";
    public string Model { get; set; } = "";
    /// <summary>Height of the stand it sits on, so a bucket or hose fits under the spigot.</summary>
    public double StandHeight { get; set; } = 16 / 12.0;
    /// <summary>Tanks linked side by side.</summary>
    public int Count { get; set; } = 1;
    public string Material { get; set; } = "Plastic - Charcoal";
    /// <summary>The design storm, inches of rain, for the capture check.</summary>
    public double DesignStorm { get; set; } = 1.0;
    public override Category Category => Category.Stormwater;

    public override ElementGeometry Generate(RegenContext ctx)
    {
        var g = new ElementGeometry();
        var s = LowImpact.Size(Size);
        if (s == null) { g.Warnings.Add($"'{Size}' is not a tank size"); s = LowImpact.Sizes[1]; }
        double z = SiteSurface.GroundAt(ctx.Project, LevelId, Location);
        double r = s.Diameter / 2, stand = s.Kind == StorageKind.Cistern ? 0.5 : StandHeight;
        for (int i = 0; i < Math.Max(1, Count); i++)
        {
            var c = Location + new Vec2(i * (s.Diameter + 0.25), 0);
            // the stand: concrete blocks or a gravel pad under a cistern
            if (s.Kind == StorageKind.Cistern) g.For("Gravel").AddCylinder(c.At(z), r + 0.5, stand, 24);
            else g.For("Concrete").AddBox(new Vec3(c.X - r * 0.9, c.Y - r * 0.9, z), new Vec3(c.X + r * 0.9, c.Y + r * 0.9, z + stand));
            g.For(Material).AddCylinder(c.At(z + stand), r, s.Height, 28);
            g.For(Material).AddCylinder(c.At(z + stand + s.Height), r * 0.92, 0.08, 28);          // lid rim
            g.For("Steel").AddCylinder(c.At(z + stand + s.Height + 0.08), r * 0.35, 0.03, 16);      // screened inlet
            // spigot near the bottom, overflow near the top, on the front
            g.For("Brass").AddBox(new Vec3(c.X - 0.05, c.Y - r - 0.25, z + stand + 0.3), new Vec3(c.X + 0.05, c.Y - r, z + stand + 0.4));
            g.For("Plastic - Charcoal").AddBox(new Vec3(c.X + r * 0.5, c.Y - r - 0.3, z + stand + s.Height - 0.35), new Vec3(c.X + r * 0.5 + 0.13, c.Y - r, z + stand + s.Height - 0.22));
            var circle = Enumerable.Range(0, 24).Select(k => c + new Vec2(Math.Cos(k * Math.PI / 12), Math.Sin(k * Math.PI / 12)) * r).ToList();
            g.Plan.Add(new PlanCurve(circle, true, PlanStyle.Projection));
            g.Plan.Add(new PlanCurve(Enumerable.Range(0, 16).Select(k => c + new Vec2(Math.Cos(k * Math.PI / 8), Math.Sin(k * Math.PI / 8)) * r * 0.35).ToList(), true, PlanStyle.Symbol));
        }
        double cap = s.Gallons * Math.Max(1, Count);
        g.Quantities["Capacity (gal)"] = cap;
        g.Quantities["Count"] = Math.Max(1, Count);
        return g;
    }
}

/// <summary>
/// A rain garden (LID): a shallow planted basin that takes a downspout's overflow and lets it soak in -
/// ponding depth over amended soil over drain rock. Sized by its area against the roof area draining to it.
/// </summary>
public sealed class RainGarden : Element
{
    public List<Vec2> Boundary { get; set; } = new();
    /// <summary>How deep water stands before it spills, feet.</summary>
    public double PondingDepth { get; set; } = 6 / 12.0;
    public double SoilDepth { get; set; } = 18 / 12.0;
    public double RockDepth { get; set; } = 12 / 12.0;
    public double DesignStorm { get; set; } = 1.0;
    public override Category Category => Category.Stormwater;

    public override ElementGeometry Generate(RegenContext ctx)
    {
        var g = new ElementGeometry();
        if (Boundary.Count < 3) { g.Warnings.Add("a rain garden needs at least three boundary points"); return g; }
        var c = Polygon.Centroid(Boundary);
        double z = SiteSurface.GroundAt(ctx.Project, LevelId, c);
        // the basin floor, planted, and a berm round it
        var inner = Polygon.Offset(Boundary, -Math.Min(1.0, Math.Sqrt(Polygon.Area(Boundary)) * 0.15));
        g.For("Mulch").AddExtrusion(inner, z - PondingDepth - 0.05, z - PondingDepth);
        g.For("Grass").AddExtrusion(Boundary, new List<IReadOnlyList<Vec2>> { inner }, z - 0.05, z);
        g.For("Water").AddExtrusion(inner, z - PondingDepth, z - PondingDepth + 0.02);
        g.Plan.Add(new PlanCurve(Boundary, true, PlanStyle.Projection));
        g.Plan.Add(new PlanCurve(inner, true, PlanStyle.Hidden));
        double area = Polygon.Area(inner);
        g.Quantities["Area"] = area;
        g.Quantities["Storage (gal)"] = area * PondingDepth * 7.48;
        g.Quantities["Soil Mix (CY)"] = area * SoilDepth / 27;
        g.Quantities["Drain Rock (CY)"] = area * RockDepth / 27;
        return g;
    }
}
