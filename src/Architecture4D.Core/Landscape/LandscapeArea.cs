using System.Text.Json.Serialization;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Landscape;

/// <summary>What a landscape area is surfaced with.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum Surface { Lawn, PlantingBed, Gravel, DecomposedGranite, Pavers, Concrete, Flagstone, Cobblestone, Soil }

/// <summary>
/// A landscape area (LAWN, BED, PAVING, GRAVEL, PATH): a closed outline surfaced with lawn, mulch,
/// gravel, decomposed granite, pavers, concrete, flagstone or cobbles, a few inches thick, with an
/// edging where it meets the next surface. Quantities give its area and the cubic yards to order.
/// </summary>
public sealed class LandscapeArea : Element
{
    public List<Vec2> Boundary { get; set; } = new();
    public Surface Surface { get; set; } = Surface.Lawn;
    /// <summary>Depth of the surface material, feet (3" of mulch, 2-3/8" pavers).</summary>
    public double Thickness { get; set; } = 3.0 / 12;
    /// <summary>Top of the surface above the level.</summary>
    public double Elevation { get; set; }
    /// <summary>A steel or concrete edge round the area.</summary>
    public bool Edging { get; set; }

    public override Category Category => Surface is Surface.Lawn or Surface.PlantingBed or Surface.Soil ? Category.Planting : Category.Hardscape;

    public override IEnumerable<Guid> DependsOn(Project p) => SiteSurface.Inputs(p);

    public static string MaterialFor(Surface s) => s switch
    {
        Surface.Lawn => "Grass",
        Surface.PlantingBed => "Mulch",
        Surface.Gravel => "Gravel",
        Surface.DecomposedGranite => "Decomposed Granite",
        Surface.Pavers => "Pavers - Brick",
        Surface.Concrete => "Concrete Paving",
        Surface.Flagstone => "Flagstone",
        Surface.Cobblestone => "Cobblestone",
        _ => "Soil",
    };

    /// <summary>The usual depth of each surface.</summary>
    public static double DefaultThickness(Surface s) => s switch
    {
        Surface.Lawn => 0.125 / 12,
        Surface.PlantingBed => 3.0 / 12,
        Surface.Gravel or Surface.DecomposedGranite => 3.0 / 12,
        Surface.Pavers => 2.375 / 12,
        Surface.Concrete => 4.0 / 12,
        Surface.Flagstone => 2.0 / 12,
        Surface.Cobblestone => 4.0 / 12,
        _ => 2.0 / 12,
    };

    public override ElementGeometry Generate(RegenContext ctx)
    {
        var g = new ElementGeometry();
        if (Boundary.Count < 3) { g.Warnings.Add("a landscape area needs at least three points"); return g; }
        var pts = Polygon.SignedArea(Boundary) < 0 ? Boundary.AsEnumerable().Reverse().ToList() : Boundary.ToList();
        // lawn finishes half an inch below paving and beds, as it does on site (and so their tops never coincide)
        double z1 = ctx.Project.LevelElevation(LevelId) + Elevation - (Surface == Surface.Lawn ? 0.5 / 12 : 0), t = Math.Max(Thickness, 1.0 / 96);
        var surface = SiteSurface.For(ctx.Project);
        bool draped = surface != null && Elevation == 0 && pts.All(q => SiteSurface.OnGround(ctx.Project, LevelId, q));
        if (draped) Drape(g.For(MaterialFor(Surface)), pts, surface!, Surface == Surface.Lawn ? 0.03 : 0.06);
        else g.For(MaterialFor(Surface)).AddExtrusion(pts, z1 - t, z1);
        g.Plan.Add(new PlanCurve(pts, true, Surface is Surface.Lawn or Surface.PlantingBed or Surface.Soil ? PlanStyle.Projection : PlanStyle.Cut));
        double area = Math.Abs(Polygon.SignedArea(pts)), perimeter = Polygon.Perimeter(pts);
        if (Edging && !draped)
        {
            // a 1/4" x 4" steel edge standing round the outline
            var edge = g.For("Steel");
            for (int i = 0; i < pts.Count; i++)
            {
                var a = pts[i]; var b = pts[(i + 1) % pts.Count];
                var d = (b - a).Normalized(); var n = d.Perp * (0.25 / 24);
                edge.AddExtrusion(new List<Vec2> { a - n, b - n, b + n, a + n }, z1 - 4.0 / 12, z1 + 0.5 / 12);
            }
            g.Quantities["Edging (LF)"] = perimeter;
        }
        g.Quantities["Area"] = area;
        g.Quantities["Perimeter"] = perimeter;
        g.Quantities["Volume (CY)"] = area * t / 27;
        return g;
    }

    /// <summary>The area laid on the finished grade: triangulated, split into small triangles and lifted just above the ground.</summary>
    private static void Drape(MeshBuilder m, List<Vec2> pts, SiteSurface s, double lift)
    {
        double max = Math.Max(1, s.Spacing);
        Vec3 Up(Vec2 q) => new(q.X, q.Y, (s.ProposedAt(q) ?? 0) + lift);
        void Split(Vec2 a, Vec2 b, Vec2 c, int depth)
        {
            double ab = a.DistanceTo(b), bc = b.DistanceTo(c), ca = c.DistanceTo(a);
            double longest = Math.Max(ab, Math.Max(bc, ca));
            if (longest <= max || depth > 12) { m.AddFace(new[] { Up(a), Up(b), Up(c) }); return; }
            if (ab == longest) { var mid = (a + b) / 2; Split(a, mid, c, depth + 1); Split(mid, b, c, depth + 1); }
            else if (bc == longest) { var mid = (b + c) / 2; Split(a, b, mid, depth + 1); Split(a, mid, c, depth + 1); }
            else { var mid = (c + a) / 2; Split(a, b, mid, depth + 1); Split(mid, b, c, depth + 1); }
        }
        foreach (var t in Polygon.Triangulate(pts)) Split(pts[t.A], pts[t.B], pts[t.C], 0);
    }

    /// <summary>The outline of a path of a width along a polyline: each side offset half the width, mitred at the bends.</summary>
    public static List<Vec2> PathOutline(IReadOnlyList<Vec2> line, double width)
    {
        var pts = line.Where((p, i) => i == 0 || p.DistanceTo(line[i - 1]) > 1e-6).ToList();
        if (pts.Count < 2) return new();
        double h = width / 2;
        Vec2 Offset(int i, double side)
        {
            Vec2 dPrev = i > 0 ? (pts[i] - pts[i - 1]).Normalized() : (pts[1] - pts[0]).Normalized();
            Vec2 dNext = i < pts.Count - 1 ? (pts[i + 1] - pts[i]).Normalized() : dPrev;
            var nPrev = dPrev.Perp; var nNext = dNext.Perp;
            var bis = (nPrev + nNext);
            if (bis.Length < 1e-6) bis = nNext;
            bis = bis.Normalized();
            double cos = Math.Max(0.3, bis.Dot(nNext));
            return pts[i] + bis * (side * h / cos);
        }
        var left = Enumerable.Range(0, pts.Count).Select(i => Offset(i, 1)).ToList();
        var right = Enumerable.Range(0, pts.Count).Select(i => Offset(i, -1)).Reverse().ToList();
        return left.Concat(right).ToList();
    }
}
