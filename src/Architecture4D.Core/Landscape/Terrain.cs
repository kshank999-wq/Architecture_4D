using System.Globalization;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Editing;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Landscape;

/// <summary>
/// The existing ground (TERRAIN): survey points with their elevations, triangulated into a surface.
/// Grading pads cut and fill it into the proposed ground. Elevations are stored in the project's
/// frame (level 1's floor is 0); <see cref="Datum"/> is the survey elevation of that floor, so labels
/// and entries read real elevations (100.00 by default).
/// </summary>
public sealed class Terrain : Element
{
    public List<Vec3> Points { get; set; } = new();
    /// <summary>The survey elevation of the project's zero (level 1's floor).</summary>
    public double Datum { get; set; } = 100;
    public double ContourInterval { get; set; } = 1;
    public int MajorEvery { get; set; } = 5;
    public bool ShowExisting { get; set; } = true;
    public string Material { get; set; } = "Grass";

    public override Category Category => Category.Topography;

    /// <summary>Pads reshape the ground, so they rebuild it.</summary>
    public override IEnumerable<Guid> DependsOn(Project p) => p.Elements.OfType<GradingPad>().Select(x => x.Id);

    public override ElementGeometry Generate(RegenContext ctx)
    {
        var g = new ElementGeometry();
        var s = SiteSurface.For(ctx.Project);
        if (s == null || s.Terrain.Id != Id) { g.Warnings.Add("a terrain needs at least three survey points, not all in a line"); return g; }
        var top = g.For(Material);
        foreach (var t in s.Tris)
            top.AddFace(new[] { s.Verts[t.A], s.Verts[t.B], s.Verts[t.C] });
        // a site-model skirt down to a level base, so the ground reads as a solid
        double baseZ = Math.Floor(s.Verts.Min(v => v.Z) - 2);
        var soil = g.For("Soil");
        for (int i = 0; i < s.Hull.Count; i++)
        {
            var a = s.Hull[i]; var b = s.Hull[(i + 1) % s.Hull.Count];
            double za = s.ProposedAt(a) ?? baseZ, zb = s.ProposedAt(b) ?? baseZ;
            soil.AddFace(new[] { new Vec3(a.X, a.Y, baseZ), new Vec3(b.X, b.Y, baseZ), new Vec3(b.X, b.Y, zb), new Vec3(a.X, a.Y, za) });
        }
        g.Plan.Add(new PlanCurve(s.Hull, true, PlanStyle.Projection));
        if (ShowExisting)
            foreach (var c in s.ExistingContours) g.Plan.Add(new PlanCurve(c.Points, c.Closed, PlanStyle.Hidden));
        foreach (var c in s.ProposedContours) g.Plan.Add(new PlanCurve(c.Points, c.Closed, c.Major ? PlanStyle.Cut : PlanStyle.Projection));
        g.Quantities["Area"] = Polygon.Area(s.Hull);
        g.Quantities["Cut (CY)"] = s.CutCY;
        g.Quantities["Fill (CY)"] = s.FillCY;
        g.Quantities["Net (CY)"] = s.FillCY - s.CutCY;
        g.Quantities["Low point"] = s.Verts.Min(v => v.Z) + Datum;
        g.Quantities["High point"] = s.Verts.Max(v => v.Z) + Datum;
        g.Quantities["Survey points"] = Points.Count;
        return g;
    }

    public string Format(double projectZ) => (projectZ + Datum).ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>Survey points from text: one per line, "x, y, z" or "id, x, y, z" (comma, tab or space separated); z is a survey elevation.</summary>
    public static List<Vec3> ParsePoints(string text, double datum)
    {
        var list = new List<Vec3>();
        foreach (var raw in text.Replace("\r", "").Split('\n'))
        {
            var parts = raw.Split(new[] { ',', '\t', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries);
            var nums = parts.Select(x => double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : (double?)null).ToList();
            if (nums.Count >= 4 && nums.Skip(nums.Count - 3).All(v => v != null)) nums = nums.Skip(nums.Count - 3).ToList();
            else if (nums.Count != 3 || nums.Any(v => v == null)) continue;
            list.Add(new Vec3(nums[0]!.Value, nums[1]!.Value, nums[2]!.Value - datum));
        }
        return list;
    }
}

/// <summary>
/// A grading pad (PAD): a flat outline at an elevation (a building pad, patio, drive, play area)
/// that the ground is cut down to or filled up to, with cut and fill slopes (H:V) running out from
/// its edge until they meet the existing ground (the daylight line).
/// </summary>
public sealed class GradingPad : Element
{
    public List<Vec2> Boundary { get; set; } = new();
    /// <summary>Project frame: 0 is level 1's floor.</summary>
    public double Elevation { get; set; }
    /// <summary>Horizontal to vertical, so 2 is a 2:1 slope.</summary>
    public double CutSlope { get; set; } = 2;
    public double FillSlope { get; set; } = 3;

    public override Category Category => Category.Topography;

    public override ElementGeometry Generate(RegenContext ctx)
    {
        var g = new ElementGeometry();
        if (Boundary.Count < 3) { g.Warnings.Add("a pad needs at least three points"); return g; }
        g.Plan.Add(new PlanCurve(Boundary, true, PlanStyle.Cut));
        double area = Polygon.Area(Boundary);
        g.Quantities["Area"] = area;
        var s = SiteSurface.For(ctx.Project);
        if (s == null) { g.Warnings.Add("draw the existing ground (TERRAIN) for the pad to grade"); return g; }
        if (s.PerPad.TryGetValue(Id, out var cf)) { g.Quantities["Cut (CY)"] = cf.cut; g.Quantities["Fill (CY)"] = cf.fill; }
        // the daylight line: the edge of the cut and fill slopes
        foreach (var c in s.Daylight(this)) g.Plan.Add(new PlanCurve(c.Points, c.Closed, PlanStyle.Hidden));
        double maxCut = Boundary.Select(p => (s.ExistingAt(p) ?? Elevation) - Elevation).DefaultIfEmpty(0).Max();
        double maxFill = Boundary.Select(p => Elevation - (s.ExistingAt(p) ?? Elevation)).DefaultIfEmpty(0).Max();
        g.Quantities["Max cut at edge"] = Math.Max(0, maxCut);
        g.Quantities["Max fill at edge"] = Math.Max(0, maxFill);
        if (Math.Max(maxCut, maxFill) > 4) g.Warnings.Add($"over 4' of {(maxCut > maxFill ? "cut" : "fill")} at the pad's edge: consider a retaining wall");
        return g;
    }
}

/// <summary>A spot elevation (SPOT): the finished (and existing) grade at a point, labelled in plan.</summary>
public sealed class SpotElevation : Element
{
    public Vec2 Location { get; set; }
    public override Category Category => Category.Topography;
    public override IEnumerable<Guid> DependsOn(Project p) => SiteSurface.Inputs(p);

    public override ElementGeometry Generate(RegenContext ctx)
    {
        var g = new ElementGeometry();
        double r = 0.6;
        g.Plan.Add(new PlanCurve(new[] { Location + new Vec2(-r, 0), Location + new Vec2(r, 0) }, false, PlanStyle.Symbol));
        g.Plan.Add(new PlanCurve(new[] { Location + new Vec2(0, -r), Location + new Vec2(0, r) }, false, PlanStyle.Symbol));
        var s = SiteSurface.For(ctx.Project);
        if (s?.ProposedAt(Location) is { } fg) g.Quantities["Finished grade"] = fg + s.Terrain.Datum;
        else g.Warnings.Add("the spot is off the terrain");
        if (s?.ExistingAt(Location) is { } eg) g.Quantities["Existing grade"] = eg + s.Terrain.Datum;
        return g;
    }
}

/// <summary>A slope arrow (SLOPEARROW): points downhill between two points, labelled with the finished grade's slope in percent.</summary>
public sealed class SlopeArrow : Element
{
    public Vec2 Start { get; set; }
    public Vec2 End { get; set; }
    public override Category Category => Category.Topography;
    public override IEnumerable<Guid> DependsOn(Project p) => SiteSurface.Inputs(p);

    /// <summary>The slope in percent (positive) and whether the arrow runs downhill from Start to End.</summary>
    public (double percent, bool downhill)? Slope(Project p)
    {
        var s = SiteSurface.For(p);
        double run = Start.DistanceTo(End);
        if (s == null || run < 1e-6 || s.ProposedAt(Start) is not { } a || s.ProposedAt(End) is not { } b) return null;
        return (Math.Abs(a - b) / run * 100, b <= a);
    }

    public override ElementGeometry Generate(RegenContext ctx)
    {
        var g = new ElementGeometry();
        var sl = Slope(ctx.Project);
        var (from, to) = sl is { downhill: false } ? (End, Start) : (Start, End);
        g.Plan.Add(new PlanCurve(new[] { from, to }, false, PlanStyle.Symbol));
        var d = (to - from).Normalized();
        double l = Math.Min(1.5, from.DistanceTo(to) / 3);
        g.Plan.Add(new PlanCurve(new[] { to - d * l + d.Perp * (l * 0.35), to, to - d * l - d.Perp * (l * 0.35) }, false, PlanStyle.Symbol));
        if (sl is { } v)
        {
            g.Quantities["Slope (%)"] = v.percent;
            if (v.percent < 1) g.Warnings.Add("under 1%: water may stand here");
        }
        return g;
    }
}

/// <summary>A contour or daylight line.</summary>
public sealed record Contour(double Level, List<Vec2> Points, bool Closed, bool Major);

/// <summary>A triangulated surface with a quick lookup of the triangle under a point.</summary>
public sealed class TinSurface
{
    public List<Vec3> Points { get; }
    public List<Polygon.Tri> Tris { get; }
    private readonly Dictionary<(int, int), List<int>> _buckets = new();
    private readonly double _cell;
    private readonly Vec2 _min;

    public TinSurface(List<Vec3> points, List<Polygon.Tri> tris)
    {
        Points = points; Tris = tris;
        double minX = points.Min(p => p.X), minY = points.Min(p => p.Y), maxX = points.Max(p => p.X), maxY = points.Max(p => p.Y);
        _min = new Vec2(minX, minY);
        _cell = Math.Max(1, Math.Sqrt((maxX - minX) * (maxY - minY) / Math.Max(1, tris.Count)) * 1.5);
        for (int i = 0; i < tris.Count; i++)
        {
            var t = tris[i];
            var a = points[t.A]; var b = points[t.B]; var c = points[t.C];
            int x0 = Key(Math.Min(a.X, Math.Min(b.X, c.X)) - _min.X), x1 = Key(Math.Max(a.X, Math.Max(b.X, c.X)) - _min.X);
            int y0 = Key(Math.Min(a.Y, Math.Min(b.Y, c.Y)) - _min.Y), y1 = Key(Math.Max(a.Y, Math.Max(b.Y, c.Y)) - _min.Y);
            for (int x = x0; x <= x1; x++)
                for (int y = y0; y <= y1; y++)
                {
                    if (!_buckets.TryGetValue((x, y), out var list)) _buckets[(x, y)] = list = new();
                    list.Add(i);
                }
        }
    }

    private int Key(double v) => (int)Math.Floor(v / _cell);

    /// <summary>The surface's elevation at a point, or null off the surface.</summary>
    public double? Z(Vec2 q)
    {
        if (!_buckets.TryGetValue((Key(q.X - _min.X), Key(q.Y - _min.Y)), out var list)) return null;
        foreach (var i in list)
        {
            var t = Tris[i];
            var a = Points[t.A]; var b = Points[t.B]; var c = Points[t.C];
            double det = (b.Y - c.Y) * (a.X - c.X) + (c.X - b.X) * (a.Y - c.Y);
            if (Math.Abs(det) < 1e-12) continue;
            double l1 = ((b.Y - c.Y) * (q.X - c.X) + (c.X - b.X) * (q.Y - c.Y)) / det;
            double l2 = ((c.Y - a.Y) * (q.X - c.X) + (a.X - c.X) * (q.Y - c.Y)) / det;
            double l3 = 1 - l1 - l2;
            const double e = -1e-9;
            if (l1 >= e && l2 >= e && l3 >= e) return l1 * a.Z + l2 * b.Z + l3 * c.Z;
        }
        return null;
    }
}

/// <summary>Delaunay triangulation (Bowyer–Watson) of points in plan.</summary>
public static class Delaunay
{
    public static List<Polygon.Tri> Triangulate(IReadOnlyList<Vec2> pts)
    {
        int n = pts.Count;
        var result = new List<Polygon.Tri>();
        if (n < 3) return result;
        double minX = pts.Min(p => p.X), minY = pts.Min(p => p.Y), maxX = pts.Max(p => p.X), maxY = pts.Max(p => p.Y);
        double d = Math.Max(maxX - minX, maxY - minY) * 20 + 10;
        double cx = (minX + maxX) / 2, cy = (minY + maxY) / 2;
        var p = pts.ToList();
        p.Add(new Vec2(cx - d, cy - d)); p.Add(new Vec2(cx + d, cy - d)); p.Add(new Vec2(cx, cy + d));
        var tris = new List<(int a, int b, int c, double x, double y, double r2)> { Circ(p, n, n + 1, n + 2) };
        for (int i = 0; i < n; i++)
        {
            var q = p[i];
            var bad = new List<int>();
            for (int t = 0; t < tris.Count; t++)
            {
                var tr = tris[t];
                double dx = q.X - tr.x, dy = q.Y - tr.y;
                if (dx * dx + dy * dy < tr.r2 * (1 - 1e-12)) bad.Add(t);
            }
            // the hole's boundary: edges of bad triangles not shared with another bad triangle
            var edges = new Dictionary<(int, int), int>();
            foreach (var t in bad)
            {
                var tr = tris[t];
                foreach (var (u, v) in new[] { (tr.a, tr.b), (tr.b, tr.c), (tr.c, tr.a) })
                {
                    var k = u < v ? (u, v) : (v, u);
                    edges[k] = edges.TryGetValue(k, out var c) ? c + 1 : 1;
                }
            }
            var boundary = new List<(int, int)>();
            foreach (var t in bad)
            {
                var tr = tris[t];
                foreach (var (u, v) in new[] { (tr.a, tr.b), (tr.b, tr.c), (tr.c, tr.a) })
                    if (edges[u < v ? (u, v) : (v, u)] == 1) boundary.Add((u, v));
            }
            for (int k = bad.Count - 1; k >= 0; k--) tris.RemoveAt(bad[k]);
            foreach (var (u, v) in boundary) tris.Add(Circ(p, u, v, i));
        }
        foreach (var t in tris)
        {
            if (t.a >= n || t.b >= n || t.c >= n) continue;
            double area = (p[t.b].X - p[t.a].X) * (p[t.c].Y - p[t.a].Y) - (p[t.c].X - p[t.a].X) * (p[t.b].Y - p[t.a].Y);
            if (Math.Abs(area) < 1e-10) continue;
            result.Add(area > 0 ? new Polygon.Tri(t.a, t.b, t.c) : new Polygon.Tri(t.a, t.c, t.b));
        }
        return result;
    }

    private static (int, int, int, double, double, double) Circ(List<Vec2> p, int a, int b, int c)
    {
        var A = p[a]; var B = p[b]; var C = p[c];
        double d = 2 * (A.X * (B.Y - C.Y) + B.X * (C.Y - A.Y) + C.X * (A.Y - B.Y));
        if (Math.Abs(d) < 1e-14) return (a, b, c, A.X, A.Y, double.MaxValue);
        double a2 = A.X * A.X + A.Y * A.Y, b2 = B.X * B.X + B.Y * B.Y, c2 = C.X * C.X + C.Y * C.Y;
        double x = (a2 * (B.Y - C.Y) + b2 * (C.Y - A.Y) + c2 * (A.Y - B.Y)) / d;
        double y = (a2 * (C.X - B.X) + b2 * (A.X - C.X) + c2 * (B.X - A.X)) / d;
        return (a, b, c, x, y, (A.X - x) * (A.X - x) + (A.Y - y) * (A.Y - y));
    }

    /// <summary>The convex hull, counter-clockwise (monotone chain).</summary>
    public static List<Vec2> Hull(IEnumerable<Vec2> points)
    {
        var p = points.Distinct().OrderBy(v => v.X).ThenBy(v => v.Y).ToList();
        if (p.Count < 3) return p;
        double Cross(Vec2 o, Vec2 a, Vec2 b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
        var h = new List<Vec2>();
        foreach (var v in p) { while (h.Count >= 2 && Cross(h[^2], h[^1], v) <= 0) h.RemoveAt(h.Count - 1); h.Add(v); }
        int lower = h.Count + 1;
        for (int i = p.Count - 2; i >= 0; i--) { var v = p[i]; while (h.Count >= lower && Cross(h[^2], h[^1], v) <= 0) h.RemoveAt(h.Count - 1); h.Add(v); }
        h.RemoveAt(h.Count - 1);
        return h;
    }
}

/// <summary>
/// The site's ground: the existing surface from the terrain's survey points, and the proposed
/// surface after every grading pad has cut and filled it, as one triangulated mesh with both
/// elevations at each vertex. Built once per change of the terrain or its pads.
/// </summary>
public sealed class SiteSurface
{
    public Terrain Terrain { get; private init; } = null!;
    public TinSurface Existing { get; private init; } = null!;
    public List<GradingPad> Pads { get; private init; } = new();
    public List<Vec2> Hull { get; private init; } = new();
    /// <summary>The proposed surface's vertices (z is proposed) and the existing elevation at each.</summary>
    public List<Vec3> Verts { get; } = new();
    public List<double> ExistingZ { get; } = new();
    public List<Polygon.Tri> Tris { get; private set; } = new();
    public double CutCY { get; private set; }
    public double FillCY { get; private set; }
    public Dictionary<Guid, (double cut, double fill)> PerPad { get; } = new();
    public List<Contour> ExistingContours { get; private set; } = new();
    public List<Contour> ProposedContours { get; private set; } = new();
    public double Spacing { get; private set; }
    private TinSurface _proposed = null!;
    private readonly List<int> _padOf = new();

    private static readonly object Gate = new();
    private static (string key, SiteSurface? surface) _cache;

    /// <summary>The terrain and pads: everything draped on the ground depends on them.</summary>
    public static IEnumerable<Guid> Inputs(Project p) =>
        p.Elements.Where(e => e is Landscape.Terrain or GradingPad).Select(e => e.Id);

    /// <summary>The ground of a project, or null if it has no terrain with three points.</summary>
    public static SiteSurface? For(Project p)
    {
        var terrain = p.Elements.OfType<Terrain>().FirstOrDefault(t => t.Points.Count >= 3);
        if (terrain == null) return null;
        var pads = p.Elements.OfType<GradingPad>().Where(x => x.Boundary.Count >= 3).ToList();
        var key = Key(terrain, pads);
        lock (Gate)
        {
            if (_cache.key == key) return _cache.surface;
            var s = Build(terrain, pads);
            _cache = (key, s);
            return s;
        }
    }

    private static string Key(Terrain t, List<GradingPad> pads)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(t.Id).Append(t.ContourInterval).Append(',').Append(t.MajorEvery).Append(';');
        foreach (var v in t.Points) sb.Append(v.X.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(v.Y.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(v.Z.ToString("R", CultureInfo.InvariantCulture)).Append(';');
        foreach (var pd in pads)
        {
            sb.Append('|').Append(pd.Id).Append(pd.Elevation.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(pd.CutSlope).Append(',').Append(pd.FillSlope);
            foreach (var v in pd.Boundary) sb.Append(';').Append(v.X.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(v.Y.ToString("R", CultureInfo.InvariantCulture));
        }
        return sb.ToString();
    }

    private static SiteSurface? Build(Terrain terrain, List<GradingPad> pads)
    {
        var survey = terrain.Points.GroupBy(v => (Math.Round(v.X, 4), Math.Round(v.Y, 4))).Select(g => g.First()).ToList();
        var hull = Delaunay.Hull(survey.Select(v => new Vec2(v.X, v.Y)));
        if (hull.Count < 3 || Polygon.Area(hull) < 1) return null;
        var existingTris = Delaunay.Triangulate(survey.Select(v => new Vec2(v.X, v.Y)).ToList());
        var existing = new TinSurface(survey, existingTris);
        var s = new SiteSurface { Terrain = terrain, Existing = existing, Pads = pads, Hull = hull };

        // the proposed mesh: survey points, a grid, the hull's edge and every pad's edge
        double area = Polygon.Area(hull);
        s.Spacing = Math.Max(1.5, Math.Sqrt(area / 2500));
        double sp = s.Spacing;
        var pts = new List<Vec2>(survey.Select(v => new Vec2(v.X, v.Y)));
        void Densify(IReadOnlyList<Vec2> loop, double step, bool keepInside)
        {
            for (int i = 0; i < loop.Count; i++)
            {
                var a = loop[i]; var b = loop[(i + 1) % loop.Count];
                int k = Math.Max(1, (int)Math.Ceiling(a.DistanceTo(b) / step));
                for (int j = 0; j < k; j++)
                {
                    var q = a + (b - a) * ((double)j / k);
                    if (!keepInside || Editing.AreaSelection.Inside(hull, q)) pts.Add(q);
                }
            }
        }
        Densify(hull, sp, false);
        foreach (var pd in pads) Densify(pd.Boundary, sp / 2, true);
        double minX = hull.Min(v => v.X), minY = hull.Min(v => v.Y), maxX = hull.Max(v => v.X), maxY = hull.Max(v => v.Y);
        int ix = 0;
        for (double x = minX + sp / 2; x < maxX; x += sp, ix++)
        {
            int iy = 0;
            for (double y = minY + sp / 2; y < maxY; y += sp, iy++)
            {
                // a tiny, repeatable jitter keeps grid points off each other's circumcircles
                var q = new Vec2(x + ((ix * 7 + iy * 13) % 11 - 5) * sp * 1e-4, y + ((ix * 11 + iy * 5) % 13 - 6) * sp * 1e-4);
                if (Editing.AreaSelection.Inside(hull, q) && DistanceToLoop(hull, q) > sp * 0.3) pts.Add(q);
            }
        }
        pts = pts.GroupBy(v => (Math.Round(v.X / (sp * 0.05)), Math.Round(v.Y / (sp * 0.05)))).Select(g => g.First()).ToList();
        var tris = Delaunay.Triangulate(pts);
        foreach (var q in pts)
        {
            double ez = existing.Z(q) ?? NearestZ(survey, q);
            var (pz, pad) = s.Grade(q, ez);
            s.Verts.Add(new Vec3(q.X, q.Y, pz));
            s.ExistingZ.Add(ez);
            s._padOf.Add(pad);
        }
        s.Tris = tris.Where(t => Editing.AreaSelection.Inside(hull, (pts[t.A] + pts[t.B] + pts[t.C]) / 3)).ToList();
        s._proposed = new TinSurface(s.Verts, s.Tris);

        // earthwork: each triangle's mean depth of cut and fill
        foreach (var t in s.Tris)
        {
            var a = pts[t.A]; var b = pts[t.B]; var c = pts[t.C];
            double triArea = Math.Abs((b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y)) / 2;
            double cut = 0, fill = 0;
            foreach (var i in new[] { t.A, t.B, t.C })
            {
                double dz = s.Verts[i].Z - s.ExistingZ[i];
                if (dz > 0) fill += dz / 3; else cut -= dz / 3;
            }
            cut *= triArea / 27; fill *= triArea / 27;
            s.CutCY += cut; s.FillCY += fill;
            int pad = new[] { s._padOf[t.A], s._padOf[t.B], s._padOf[t.C] }.Max();
            if (pad >= 0)
            {
                var id = pads[pad].Id;
                var cur = s.PerPad.GetValueOrDefault(id);
                s.PerPad[id] = (cur.cut + cut, cur.fill + fill);
            }
        }

        // contours
        double interval = terrain.ContourInterval > 0.01 ? terrain.ContourInterval : 1;
        int major = Math.Max(1, terrain.MajorEvery);
        var xy = pts;
        s.ExistingContours = Contours(xy, s.ExistingZ, s.Tris, interval, major, terrain.Datum, _ => true);
        s.ProposedContours = Contours(xy, s.Verts.Select(v => v.Z).ToList(), s.Tris, interval, major, terrain.Datum,
            t => new[] { t.A, t.B, t.C }.Any(i => Math.Abs(s.Verts[i].Z - s.ExistingZ[i]) > 0.005));
        return s;
    }

    /// <summary>The proposed elevation at a point given the existing one, and the last pad that changed it (-1 if none).</summary>
    private (double z, int pad) Grade(Vec2 q, double existing)
    {
        double z = existing; int changed = -1;
        for (int i = 0; i < Pads.Count; i++)
        {
            var pd = Pads[i];
            double d = Editing.AreaSelection.Inside(pd.Boundary, q) ? 0 : DistanceToLoop(pd.Boundary, q);
            double hi = pd.Elevation + d / Math.Max(0.1, pd.CutSlope), lo = pd.Elevation - d / Math.Max(0.1, pd.FillSlope);
            double nz = Math.Clamp(z, lo, hi);
            if (Math.Abs(nz - z) > 1e-9) changed = i;
            z = nz;
        }
        return (z, changed);
    }

    public double? ExistingAt(Vec2 q) => Existing.Z(q);
    public double? ProposedAt(Vec2 q)
    {
        var z = _proposed.Z(q);
        if (z != null) return z;
        // just inside the hull's edge, between mesh points: grade the existing directly
        return Existing.Z(q) is { } e ? Grade(q, e).z : null;
    }

    /// <summary>Where a pad's slopes meet the existing ground: the zero contour of proposed minus existing near the pad.</summary>
    public List<Contour> Daylight(GradingPad pad)
    {
        int idx = Pads.IndexOf(pad);
        if (idx < 0) return new();
        // the edge between graded (cut or fill) and untouched ground
        var diff = Verts.Select((v, i) => Math.Abs(v.Z - ExistingZ[i]) - 0.01).ToList();
        var xy = Verts.Select(v => new Vec2(v.X, v.Y)).ToList();
        var lines = Trace(xy, diff, Tris.Where(t => new[] { t.A, t.B, t.C }.Any(i => _padOf[i] == idx)).ToList(), 0);
        return lines.Select(l => new Contour(0, l.pts, l.closed, false)).ToList();
    }

    /// <summary>The finished-grade elevation for something on the ground: the proposed surface when it is on level 1 and on the terrain, else the level's floor.</summary>
    public static double GroundAt(Project p, Guid levelId, Vec2 q)
    {
        double floor = p.LevelElevation(levelId);
        var lowest = p.Levels.OrderBy(l => l.Elevation).FirstOrDefault();
        if (lowest == null || lowest.Id != levelId) return floor;
        return For(p)?.ProposedAt(q) ?? floor;
    }

    public static bool OnGround(Project p, Guid levelId, Vec2 q)
    {
        var lowest = p.Levels.OrderBy(l => l.Elevation).FirstOrDefault();
        return lowest != null && lowest.Id == levelId && For(p)?.ProposedAt(q) != null;
    }

    internal static double DistanceToLoop(IReadOnlyList<Vec2> loop, Vec2 q)
    {
        double best = double.MaxValue;
        for (int i = 0; i < loop.Count; i++)
            best = Math.Min(best, new Seg2(loop[i], loop[(i + 1) % loop.Count]).Closest(q).DistanceTo(q));
        return best;
    }

    private static double NearestZ(List<Vec3> pts, Vec2 q) => pts.OrderBy(v => (v.X - q.X) * (v.X - q.X) + (v.Y - q.Y) * (v.Y - q.Y)).First().Z;

    private static List<Contour> Contours(List<Vec2> xy, List<double> z, List<Polygon.Tri> tris, double interval, int major, double datum, Func<Polygon.Tri, bool> use)
    {
        var picked = tris.Where(use).ToList();
        if (picked.Count == 0) return new();
        double lo = picked.SelectMany(t => new[] { z[t.A], z[t.B], z[t.C] }).Min(), hi = picked.SelectMany(t => new[] { z[t.A], z[t.B], z[t.C] }).Max();
        var result = new List<Contour>();
        // levels on round survey elevations
        for (double lv = Math.Ceiling((lo + datum) / interval) * interval; lv <= hi + datum; lv += interval)
        {
            double level = lv - datum;
            int step = (int)Math.Round(lv / interval);
            foreach (var (pts, closed) in Trace(xy, z.Select(v => v - level).ToList(), picked, 0))
                if (pts.Count >= 2) result.Add(new Contour(lv, pts, closed, step % major == 0));
            if (result.Count > 4000) break;
        }
        return result;
    }

    /// <summary>The zero lines of a field over triangles, chained into polylines.</summary>
    private static List<(List<Vec2> pts, bool closed)> Trace(List<Vec2> xy, List<double> f, List<Polygon.Tri> tris, double _)
    {
        var segs = new List<((int, int) a, (int, int) b)>();
        foreach (var t in tris)
        {
            var hits = new List<(int, int)>(2);
            foreach (var (u, v) in new[] { (t.A, t.B), (t.B, t.C), (t.C, t.A) })
            {
                double fu = f[u], fv = f[v];
                // a vertex exactly on the level counts as just above it, so lines never double up
                bool au = fu >= 0, av = fv >= 0;
                if (au != av) hits.Add(u < v ? (u, v) : (v, u));
            }
            if (hits.Count == 2) segs.Add((hits[0], hits[1]));
        }
        Vec2 At((int, int) e)
        {
            var (u, v) = e;
            double fu = f[u], fv = f[v], k = fu / (fu - fv);
            return xy[u] + (xy[v] - xy[u]) * k;
        }
        var byEdge = new Dictionary<(int, int), List<int>>();
        for (int i = 0; i < segs.Count; i++)
        {
            foreach (var e in new[] { segs[i].a, segs[i].b })
            {
                if (!byEdge.TryGetValue(e, out var l)) byEdge[e] = l = new();
                l.Add(i);
            }
        }
        var used = new bool[segs.Count];
        var lines = new List<(List<Vec2>, bool)>();
        for (int i = 0; i < segs.Count; i++)
        {
            if (used[i]) continue;
            used[i] = true;
            var chain = new LinkedList<(int, int)>();
            chain.AddLast(segs[i].a); chain.AddLast(segs[i].b);
            void Grow(bool atEnd)
            {
                while (true)
                {
                    var e = atEnd ? chain.Last!.Value : chain.First!.Value;
                    int next = byEdge[e].FirstOrDefault(k => !used[k], -1);
                    if (next < 0) return;
                    used[next] = true;
                    var other = segs[next].a == e ? segs[next].b : segs[next].a;
                    if (atEnd) chain.AddLast(other); else chain.AddFirst(other);
                }
            }
            Grow(true); Grow(false);
            bool closed = chain.Count > 3 && chain.First!.Value == chain.Last!.Value;
            var pts = chain.Select(At).ToList();
            if (closed) pts.RemoveAt(pts.Count - 1);
            lines.Add((pts, closed));
        }
        return lines;
    }
}
