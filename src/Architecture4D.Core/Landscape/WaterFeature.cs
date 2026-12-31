using System.Text.Json.Serialization;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Landscape;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WaterKind { Pond, Pool, Fountain, ReflectingPool }

/// <summary>
/// Water in the landscape: a pond with a natural stone edge, a pool or reflecting pool with coping, a fountain
/// with its basin and jet. The water renders clear and rippled; the basin, liner and edge are counted.
/// </summary>
public sealed class WaterFeature : Element
{
    public List<Vec2> Boundary { get; set; } = new();
    public WaterKind Kind { get; set; } = WaterKind.Pond;
    /// <summary>Water depth, feet.</summary>
    public double Depth { get; set; } = 2;
    /// <summary>How far the water stands below the edge, feet.</summary>
    public double Freeboard { get; set; } = 0.25;
    /// <summary>Coping or edge stone width, feet.</summary>
    public double EdgeWidth { get; set; } = 1;
    public override Category Category => Category.SiteFeatures;

    public override ElementGeometry Generate(RegenContext ctx)
    {
        var g = new ElementGeometry();
        if (Boundary.Count < 3) { g.Warnings.Add("a water feature needs at least three boundary points"); return g; }
        var c = Polygon.Centroid(Boundary);
        double z = SiteSurface.GroundAt(ctx.Project, LevelId, c);
        double water = z - Freeboard;
        string edge = Kind == WaterKind.Pond ? "Rock - Granite" : "Concrete";
        string basin = Kind == WaterKind.Pond ? "Plastic - Black" : "Tile - Porcelain Grey";
        // the basin floor and walls, the water surface
        g.For(basin).AddExtrusion(Boundary, z - Depth - Freeboard - 0.3, z - Depth - Freeboard);
        g.For("Water").AddExtrusion(Boundary, z - Depth - Freeboard, water);
        // the edge: coping round a pool, stones round a pond
        var outer = Polygon.Offset(Boundary, EdgeWidth);
        if (Kind == WaterKind.Pond)
        {
            var rnd = new Random(Id.GetHashCode());
            double per = Polygon.Perimeter(Boundary), along = 0;
            for (int i = 0; i < Boundary.Count; i++)
            {
                var a = Boundary[i]; var b = Boundary[(i + 1) % Boundary.Count];
                double len = a.DistanceTo(b);
                var d = (b - a).Normalized(); var n = d.Perp;
                if ((c - a).Dot(n) > 0) n = -n;
                for (double t = 0; t < len; t += 1.1 + rnd.NextDouble() * 0.6)
                {
                    var q = a + d * t + n * (EdgeWidth * 0.35);
                    double r = 0.45 + rnd.NextDouble() * 0.35, h = 0.35 + rnd.NextDouble() * 0.4;
                    g.For(edge).AddSphere(new Vec3(q.X, q.Y, z - 0.1 + h * 0.4), r, 8);
                    along++;
                }
            }
            g.Quantities["Edge Stones"] = along;
        }
        else
        {
            g.For(edge).AddExtrusion(outer, new List<IReadOnlyList<Vec2>> { Boundary }, z - 0.33, z + 0.08);
            g.Quantities["Coping LF"] = Polygon.Perimeter(Boundary);
        }
        if (Kind == WaterKind.Fountain)
        {
            g.For("Concrete").AddCylinder(new Vec3(c.X, c.Y, z - Depth), 0.8, Depth + 1.2, 24);
            g.For("Water").AddCylinder(new Vec3(c.X, c.Y, z + 0.2), 0.08, 3.0, 12);
        }
        g.Plan.Add(new PlanCurve(Boundary, true, PlanStyle.Projection));
        g.Plan.Add(new PlanCurve(outer, true, PlanStyle.Projection));
        g.Plan.Add(new PlanCurve(Polygon.Offset(Boundary, -0.5), true, PlanStyle.Hidden));
        double area = Polygon.Area(Boundary);
        g.Quantities["Area"] = area;
        g.Quantities["Water (gal)"] = area * Depth * 7.48;
        g.Quantities["Liner SF"] = area + Polygon.Perimeter(Boundary) * (Depth + Freeboard + 1);
        g.Quantities["Excavation (CY)"] = area * (Depth + Freeboard + 0.3) / 27;
        return g;
    }
}
