using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Views;

/// <summary>Which face of the building an elevation shows (the viewer stands on that side, looking in).</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ViewDirection { North, South, East, West }

/// <summary>A visible line of a projected view, in view feet (x across, y up).</summary>
public readonly record struct ViewSeg(Vec2 A, Vec2 B, double Weight);

/// <summary>
/// How an elevation or section looks at the model: <see cref="Forward"/> is the direction of view
/// (level), <see cref="Right"/> runs across the view, and up is +Z. A section cuts at the plane
/// through <see cref="Origin"/> square to <see cref="Forward"/>, shows only what lies within
/// <see cref="Far"/> beyond it, and is cropped to <see cref="Width"/> along <see cref="Right"/>.
/// </summary>
public sealed record ViewFrame(Vec3 Origin, Vec3 Right, Vec3 Forward, bool Cut, double Far = double.PositiveInfinity, double? Width = null);

/// <summary>An elevation or section worked out from the model: hidden lines removed, cut faces closed into regions.</summary>
public sealed class ProjectedView
{
    /// <summary>Edges seen beyond the cut (or all edges, for an elevation), hidden parts removed.</summary>
    public List<ViewSeg> Lines { get; } = new();
    /// <summary>Closed regions where a section cuts through solids (drawn with a poché).</summary>
    public List<List<Vec2>> CutRegions { get; } = new();
    /// <summary>The outlines of cut solids, drawn heavy.</summary>
    public List<ViewSeg> CutLines { get; } = new();
    /// <summary>Levels as horizontal datum lines: name and height in view feet.</summary>
    public List<(string Name, double Y)> Levels { get; } = new();
    /// <summary>Where the ground line is drawn: the lowest storey.</summary>
    public double GroundY { get; set; }
    public Vec2 Min { get; set; }
    public Vec2 Max { get; set; }
    public bool IsEmpty => Lines.Count == 0 && CutLines.Count == 0;
}

/// <summary>
/// Projects the model into elevations and sections (DOC-03). Every element's solids are flattened
/// onto the view plane; an edge is drawn where faces meet at an angle, at a solid's outline as seen
/// from the view, and at open boundaries. Hidden parts are removed exactly: each edge is split where
/// it passes behind a nearer triangle (the depths along both are linear, so the hidden interval is
/// solved for, not sampled). A section also cuts every solid at its plane and closes the cut into
/// regions. The output is plain line work in feet, ready to be scaled onto a sheet.
/// </summary>
public static class ViewProjector
{
    /// <summary>Faces meeting at more than this are drawn as an edge.</summary>
    private const double FeatureAngle = 25;
    private const double DepthTolerance = 1e-3;

    public static ViewFrame Elevation(ViewDirection d)
    {
        // the viewer stands on the named side, looking in
        var f = d switch
        {
            ViewDirection.North => new Vec3(0, -1, 0),
            ViewDirection.South => new Vec3(0, 1, 0),
            ViewDirection.East => new Vec3(-1, 0, 0),
            _ => new Vec3(1, 0, 0),
        };
        return new ViewFrame(Vec3.Zero, f.Cross(Vec3.UnitZ), f, Cut: false);
    }

    /// <summary>A section along the line from <paramref name="a"/> to <paramref name="b"/>, looking to its left.</summary>
    public static ViewFrame Section(Vec2 a, Vec2 b, double far)
    {
        var d = (b - a).Normalized();
        if (d.Length < 0.5) throw new ArgumentException("a section line needs two different points");
        var f = new Vec3(-d.Y, d.X, 0);
        return new ViewFrame(a.At(0), f.Cross(Vec3.UnitZ), f, Cut: true, Far: far > 0 ? far : double.PositiveInfinity, Width: a.DistanceTo(b));
    }

    // ------------------------------------------------------------------ caching
    private sealed class Cache { public long Revision = -1; public readonly Dictionary<ViewFrame, ProjectedView> Views = new(); }
    private static readonly ConditionalWeakTable<Document, Cache> Caches = new();

    /// <summary>The view, worked out once per project revision.</summary>
    public static ProjectedView Project(Document doc, ViewFrame frame)
    {
        var cache = Caches.GetOrCreateValue(doc);
        lock (cache)
        {
            if (cache.Revision != doc.Project.Revision) { cache.Views.Clear(); cache.Revision = doc.Project.Revision; }
            if (cache.Views.TryGetValue(frame, out var v)) return v;
            v = Compute(doc, frame);
            cache.Views[frame] = v;
            return v;
        }
    }

    // ------------------------------------------------------------------ the work
    private readonly struct Tri
    {
        public readonly Vec3 A, B, C; // view coordinates: x across, y up, z depth (away from the viewer)
        public readonly double MinX, MinY, MaxX, MaxY, Pa, Pb, Pc;
        public readonly double Sign;
        public Tri(Vec3 a, Vec3 b, Vec3 c)
        {
            A = a; B = b; C = c;
            MinX = Math.Min(a.X, Math.Min(b.X, c.X)); MaxX = Math.Max(a.X, Math.Max(b.X, c.X));
            MinY = Math.Min(a.Y, Math.Min(b.Y, c.Y)); MaxY = Math.Max(a.Y, Math.Max(b.Y, c.Y));
            double det = (b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y);
            Sign = Math.Sign(det);
            if (Math.Abs(det) < 1e-12) { Pa = Pb = Pc = 0; Sign = 0; return; }
            // depth on the triangle's plane: z = Pa x + Pb y + Pc
            Pa = ((b.Z - a.Z) * (c.Y - a.Y) - (c.Z - a.Z) * (b.Y - a.Y)) / det;
            Pb = ((b.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (b.Z - a.Z)) / det;
            Pc = a.Z - Pa * a.X - Pb * a.Y;
        }
    }

    private static ProjectedView Compute(Document doc, ViewFrame f)
    {
        var view = new ProjectedView();
        var up = Vec3.UnitZ;
        Vec3 V(Vec3 p) { var d = p - f.Origin; return new Vec3(d.Dot(f.Right), d.Dot(up), d.Dot(f.Forward)); }

        var occluders = new List<Tri>();
        var edges = new List<(Vec3 a, Vec3 b)>();
        var cuts = new List<List<(Vec2 a, Vec2 b)>>();
        double cosF = Math.Cos(FeatureAngle * Math.PI / 180);

        foreach (var (e, g) in doc.All())
        {
            if (e is Room) continue;
            foreach (var mesh in g.Meshes.Values)
            {
                if (mesh.IsEmpty) continue;
                // weld coincident corners so that edges between triangles are found
                var weld = new Dictionary<(long, long, long), int>();
                var pos = new List<Vec3>();
                var map = new int[mesh.Positions.Count];
                for (int i = 0; i < mesh.Positions.Count; i++)
                {
                    var q = mesh.Positions[i];
                    var key = ((long)Math.Round(q.X * 1e4), (long)Math.Round(q.Y * 1e4), (long)Math.Round(q.Z * 1e4));
                    if (!weld.TryGetValue(key, out int k)) { k = pos.Count; pos.Add(q); weld[key] = k; }
                    map[i] = k;
                }
                var vpos = pos.Select(V).ToList();
                int nt = mesh.Indices.Count / 3;
                var normals = new Vec3[nt];
                var edgeFaces = new Dictionary<(int, int), List<int>>();
                var cut = new List<(Vec2, Vec2)>();
                for (int t = 0; t < nt; t++)
                {
                    int i0 = map[mesh.Indices[3 * t]], i1 = map[mesh.Indices[3 * t + 1]], i2 = map[mesh.Indices[3 * t + 2]];
                    if (i0 == i1 || i1 == i2 || i0 == i2) { normals[t] = Vec3.Zero; continue; }
                    normals[t] = (pos[i1] - pos[i0]).Cross(pos[i2] - pos[i0]).Normalized();
                    foreach (var (u, w) in new[] { (i0, i1), (i1, i2), (i2, i0) })
                    {
                        var k = u < w ? (u, w) : (w, u);
                        if (!edgeFaces.TryGetValue(k, out var l)) edgeFaces[k] = l = new List<int>(2);
                        l.Add(t);
                    }
                    Vec3 a = vpos[i0], b = vpos[i1], c = vpos[i2];
                    if (f.Cut)
                    {
                        if (CutSegment(a, b, c) is { } s) cut.Add(s);
                        foreach (var piece in ClipDepth(new List<Vec3> { a, b, c }, 0, f.Far))
                            occluders.Add(piece);
                    }
                    else occluders.Add(new Tri(a, b, c));
                }
                if (cut.Count > 0) cuts.Add(cut);
                foreach (var (k, faces) in edgeFaces)
                {
                    bool keep;
                    if (faces.Count != 2) keep = true; // an open edge or a non-manifold one
                    else
                    {
                        var n1 = normals[faces[0]]; var n2 = normals[faces[1]];
                        double f1 = n1.Dot(f.Forward), f2 = n2.Dot(f.Forward);
                        if (f1 > -1e-9 && f2 > -1e-9) continue; // both faces turned away: behind its own solid
                        bool sharp = Math.Abs(n1.Dot(n2)) < cosF;
                        bool outline = (f1 < -1e-9) != (f2 < -1e-9);
                        keep = sharp || outline;
                    }
                    if (keep) edges.Add((vpos[k.Item1], vpos[k.Item2]));
                }
            }
        }

        // a grid over the view, so each edge is only tested against triangles near it
        var grid = new TriGrid(occluders);
        double? width = f.Width;
        foreach (var (a0, b0) in edges)
        {
            // only what lies beyond the cut and within the far clip
            if (!ClipSegmentDepth(a0, b0, f.Cut ? 0 : double.NegativeInfinity, f.Far, out var a, out var b)) continue;
            foreach (var (t0, t1) in Visible(grid, a, b))
            {
                var va = a + (b - a) * t0; var vb = a + (b - a) * t1;
                foreach (var (u0, u1) in NotSeams(grid, va, vb))
                {
                    var pa3 = va + (vb - va) * u0; var pb3 = va + (vb - va) * u1;
                    Vec2 pa = new(pa3.X, pa3.Y), pb = new(pb3.X, pb3.Y);
                    var (sa, sb) = width is { } wd ? Crop(pa, pb, 0, wd) : (pa, pb);
                    if (sa.DistanceTo(sb) > 1e-4) view.Lines.Add(new ViewSeg(sa, sb, 0.35));
                }
            }
        }

        foreach (var cut in cuts)
        {
            var (loops, open) = Chain(cut);
            foreach (var loop in loops)
            {
                var poly = width is { } wd ? ClipPolygonX(loop, 0, wd) : loop;
                if (poly.Count >= 3 && Math.Abs(Polygon.SignedArea(poly)) > 1e-8) view.CutRegions.Add(poly);
                for (int i = 0; i < loop.Count; i++)
                {
                    var (sa, sb) = width is { } w2 ? Crop(loop[i], loop[(i + 1) % loop.Count], 0, w2) : (loop[i], loop[(i + 1) % loop.Count]);
                    if (sa.DistanceTo(sb) > 1e-6) view.CutLines.Add(new ViewSeg(sa, sb, 1.0));
                }
            }
            foreach (var (pa, pb) in open)
            {
                var (sa, sb) = width is { } w3 ? Crop(pa, pb, 0, w3) : (pa, pb);
                if (sa.DistanceTo(sb) > 1e-6) view.CutLines.Add(new ViewSeg(sa, sb, 1.0));
            }
        }

        var pts = view.Lines.SelectMany(l => new[] { l.A, l.B }).Concat(view.CutLines.SelectMany(l => new[] { l.A, l.B })).ToList();
        var p = doc.Project;
        foreach (var lv in p.Levels.OrderBy(l => l.Elevation)) view.Levels.Add((lv.Name, lv.Elevation - f.Origin.Z));
        var storeys = p.Levels.Where(l => l.IsStorey).ToList();
        view.GroundY = (storeys.Count > 0 ? storeys.Min(l => l.Elevation) : 0) - f.Origin.Z;
        if (pts.Count == 0) { view.Min = new Vec2(0, view.GroundY); view.Max = new Vec2(1, view.GroundY + 1); return view; }
        view.Min = new Vec2(pts.Min(q => q.X), Math.Min(pts.Min(q => q.Y), view.GroundY));
        view.Max = new Vec2(pts.Max(q => q.X), pts.Max(q => q.Y));
        return view;
    }

    private static (Vec2, Vec2) Crop(Vec2 a, Vec2 b, double x0, double x1)
    {
        double t0 = 0, t1 = 1, dx = b.X - a.X;
        if (Math.Abs(dx) < 1e-12)
            return a.X < x0 - 1e-9 || a.X > x1 + 1e-9 ? (a, a) : (a, b);
        double ta = (x0 - a.X) / dx, tb = (x1 - a.X) / dx;
        t0 = Math.Max(t0, Math.Min(ta, tb)); t1 = Math.Min(t1, Math.Max(ta, tb));
        if (t1 <= t0) return (a, a);
        return (a + (b - a) * t0, a + (b - a) * t1);
    }

    /// <summary>Sutherland–Hodgman against the two vertical lines of a section's crop.</summary>
    private static List<Vec2> ClipPolygonX(List<Vec2> poly, double x0, double x1)
    {
        List<Vec2> Clip(List<Vec2> input, Func<Vec2, double> side)
        {
            var output = new List<Vec2>();
            for (int i = 0; i < input.Count; i++)
            {
                var cur = input[i]; var prev = input[(i + input.Count - 1) % input.Count];
                double sc = side(cur), sp = side(prev);
                if (sc >= 0)
                {
                    if (sp < 0) output.Add(prev + (cur - prev) * (sp / (sp - sc)));
                    output.Add(cur);
                }
                else if (sp >= 0) output.Add(prev + (cur - prev) * (sp / (sp - sc)));
            }
            return output;
        }
        var r = Clip(poly, q => q.X - x0);
        return r.Count == 0 ? r : Clip(r, q => x1 - q.X);
    }

    /// <summary>Where a triangle crosses the cut plane (depth 0), as a segment in the view.</summary>
    private static (Vec2, Vec2)? CutSegment(Vec3 a, Vec3 b, Vec3 c)
    {
        var pts = new List<Vec2>(2);
        void Edge(Vec3 p, Vec3 q)
        {
            if ((p.Z > 0) == (q.Z > 0)) return;
            double t = p.Z / (p.Z - q.Z);
            pts.Add(new Vec2(p.X + (q.X - p.X) * t, p.Y + (q.Y - p.Y) * t));
        }
        Edge(a, b); Edge(b, c); Edge(c, a);
        if (pts.Count != 2 || pts[0].DistanceTo(pts[1]) < 1e-7) return null;
        return (pts[0], pts[1]);
    }

    /// <summary>The parts of a triangle between two depths, as triangles.</summary>
    private static IEnumerable<Tri> ClipDepth(List<Vec3> poly, double near, double far)
    {
        List<Vec3> Clip(List<Vec3> input, Func<Vec3, double> side)
        {
            var output = new List<Vec3>();
            for (int i = 0; i < input.Count; i++)
            {
                var cur = input[i]; var prev = input[(i + input.Count - 1) % input.Count];
                double sc = side(cur), sp = side(prev);
                if (sc >= 0)
                {
                    if (sp < 0) output.Add(prev + (cur - prev) * (sp / (sp - sc)));
                    output.Add(cur);
                }
                else if (sp >= 0) output.Add(prev + (cur - prev) * (sp / (sp - sc)));
            }
            return output;
        }
        var r = Clip(poly, q => q.Z - near);
        if (r.Count >= 3 && !double.IsPositiveInfinity(far)) r = Clip(r, q => far - q.Z);
        for (int i = 1; i + 1 < r.Count; i++) yield return new Tri(r[0], r[i], r[i + 1]);
    }

    private static bool ClipSegmentDepth(Vec3 a, Vec3 b, double near, double far, out Vec3 ca, out Vec3 cb)
    {
        double t0 = 0, t1 = 1, dz = b.Z - a.Z;
        ca = a; cb = b;
        if (Math.Abs(dz) < 1e-12)
        {
            if (a.Z < near - 1e-9 || a.Z > far + 1e-9) return false;
            return true;
        }
        double tn = (near - a.Z) / dz, tf = (far - a.Z) / dz;
        if (double.IsInfinity(near)) tn = dz > 0 ? double.NegativeInfinity : double.PositiveInfinity;
        if (double.IsInfinity(far)) tf = dz > 0 ? double.PositiveInfinity : double.NegativeInfinity;
        t0 = Math.Max(t0, Math.Min(tn, tf)); t1 = Math.Min(t1, Math.Max(tn, tf));
        if (t1 - t0 < 1e-9) return false;
        ca = a + (b - a) * t0; cb = a + (b - a) * t1;
        return true;
    }

    /// <summary>The visible pieces of an edge: the parts not behind any triangle.</summary>
    private static List<(double, double)> Visible(TriGrid grid, Vec3 a, Vec3 b)
    {
        var hidden = new List<(double, double)>();
        var a2 = new Vec2(a.X, a.Y); var b2 = new Vec2(b.X, b.Y);
        double len = a2.DistanceTo(b2);
        var result = new List<(double, double)>();
        if (len < 1e-9) return result; // an edge seen end on
        foreach (int ti in grid.Near(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)))
        {
            ref readonly var t = ref grid.Tris[ti];
            if (t.Sign == 0) continue;
            if (Hidden(t, a, b, len) is { } h) hidden.Add(h);
        }
        hidden.Sort();
        double at = 0;
        foreach (var (h0, h1) in hidden)
        {
            if (h0 > at + 1e-9) result.Add((at, h0));
            at = Math.Max(at, h1);
            if (at >= 1) break;
        }
        if (at < 1 - 1e-9) result.Add((at, 1));
        return result;
    }

    /// <summary>
    /// The parts of a visible line that are real edges, as fractions along it. A line that only marks
    /// where one flat surface was built in pieces (a wall run split around an opening) is dropped:
    /// just either side of it the nearest surface is the same plane, and the line lies on it. So is
    /// a line running along the joint between two nearer faces, which the hidden-line test leaves
    /// (it spares edges on a triangle's boundary). The line is classified every few inches and split
    /// where that changes.
    /// </summary>
    private static List<(double, double)> NotSeams(TriGrid grid, Vec3 a, Vec3 b)
    {
        var result = new List<(double, double)>();
        var d = new Vec2(b.X - a.X, b.Y - a.Y);
        double len = d.Length;
        if (len < 1e-6) return result;
        var side = d.Perp / len * 0.01;
        bool SeamAt(double t)
        {
            var m = a + (b - a) * t;
            int i = grid.Front(m.X + side.X, m.Y + side.Y), j = grid.Front(m.X - side.X, m.Y - side.Y);
            if (i < 0 || j < 0) return false;
            ref readonly var p = ref grid.Tris[i];
            ref readonly var q = ref grid.Tris[j];
            double zp = p.Pa * m.X + p.Pb * m.Y + p.Pc, zq = q.Pa * m.X + q.Pb * m.Y + q.Pc;
            // behind the surfaces on both sides (an edge running along the joint between two nearer faces)
            if (zp < m.Z - DepthTolerance && zq < m.Z - DepthTolerance) return true;
            if (Math.Abs(p.Pa - q.Pa) > 1e-6 || Math.Abs(p.Pb - q.Pb) > 1e-6) return false;
            return Math.Abs(zp - zq) < DepthTolerance && Math.Abs(m.Z - zp) < 10 * DepthTolerance;
        }
        int n = Math.Max(1, (int)Math.Ceiling(len / 0.25));
        var seam = new bool[n];
        for (int c = 0; c < n; c++) seam[c] = SeamAt((c + 0.5) / n);
        // where neighbouring samples disagree, find the change to a few hundredths of an inch
        double Boundary(int c)
        {
            double lo = (c + 0.5) / n, hi = (c + 1.5) / n;
            bool sLo = seam[c];
            while ((hi - lo) * len > 0.002)
            {
                double mid = (lo + hi) / 2;
                if (SeamAt(mid) == sLo) lo = mid; else hi = mid;
            }
            return (lo + hi) / 2;
        }
        double start = 0;
        for (int c = 0; c < n; c++)
        {
            bool last = c == n - 1;
            if (!last && seam[c] == seam[c + 1]) continue;
            double end = last ? 1 : Boundary(c);
            if (!seam[c] && end - start > 1e-9) result.Add((start, end));
            start = end;
        }
        return result;
    }

    /// <summary>The part of the edge (as fractions along it) behind the triangle, if any.</summary>
    private static (double, double)? Hidden(in Tri t, Vec3 a, Vec3 b, double len)
    {
        double t0 = 0, t1 = 1;
        // inside each of the triangle's edges, by a hair: an edge lying along the boundary stays seen
        double eps = 1e-7 * Math.Max(1, len);
        var vs = new[] { t.A, t.B, t.C };
        for (int i = 0; i < 3; i++)
        {
            var p = vs[i]; var q = vs[(i + 1) % 3];
            double ex = q.X - p.X, ey = q.Y - p.Y, el = Math.Sqrt(ex * ex + ey * ey);
            if (el < 1e-12) return null;
            double fa = t.Sign * (ex * (a.Y - p.Y) - ey * (a.X - p.X)) / el - eps;
            double fb = t.Sign * (ex * (b.Y - p.Y) - ey * (b.X - p.X)) / el - eps;
            if (!Positive(fa, fb, ref t0, ref t1)) return null;
        }
        // behind: the edge's depth exceeds the triangle's plane there
        double ga = a.Z - (t.Pa * a.X + t.Pb * a.Y + t.Pc) - DepthTolerance;
        double gb = b.Z - (t.Pa * b.X + t.Pb * b.Y + t.Pc) - DepthTolerance;
        if (!Positive(ga, gb, ref t0, ref t1)) return null;
        return t1 - t0 > 1e-9 ? (t0, t1) : null;
    }

    /// <summary>Narrows [t0, t1] to where the linear function from fa (t=0) to fb (t=1) is positive.</summary>
    private static bool Positive(double fa, double fb, ref double t0, ref double t1)
    {
        if (fa <= 0 && fb <= 0) return false;
        if (fa > 0 && fb > 0) return t1 > t0;
        double r = fa / (fa - fb);
        if (fa > 0) t1 = Math.Min(t1, r); else t0 = Math.Max(t0, r);
        return t1 > t0;
    }

    /// <summary>Joins cut segments end to end into closed loops, and whatever does not close into open chains.</summary>
    private static (List<List<Vec2>> loops, List<(Vec2, Vec2)> open) Chain(List<(Vec2 a, Vec2 b)> segs)
    {
        (long, long) K(Vec2 v) => ((long)Math.Round(v.X * 1e4), (long)Math.Round(v.Y * 1e4));
        var at = new Dictionary<(long, long), List<int>>();
        for (int i = 0; i < segs.Count; i++)
        {
            foreach (var k in new[] { K(segs[i].a), K(segs[i].b) })
            {
                if (!at.TryGetValue(k, out var l)) at[k] = l = new List<int>(2);
                l.Add(i);
            }
        }
        var used = new bool[segs.Count];
        var loops = new List<List<Vec2>>();
        var open = new List<(Vec2, Vec2)>();
        for (int s = 0; s < segs.Count; s++)
        {
            if (used[s]) continue;
            used[s] = true;
            var loop = new List<Vec2> { segs[s].a, segs[s].b };
            var startKey = K(segs[s].a);
            var path = new List<int> { s };
            bool closed = false;
            while (true)
            {
                var key = K(loop[^1]);
                if (key == startKey && loop.Count > 2) { closed = true; loop.RemoveAt(loop.Count - 1); break; }
                int next = at[key].FirstOrDefault(i => !used[i], -1);
                if (next < 0) break;
                used[next] = true;
                path.Add(next);
                loop.Add(K(segs[next].a) == key ? segs[next].b : segs[next].a);
            }
            if (closed && loop.Count >= 3) loops.Add(loop);
            else foreach (var i in path) open.Add(segs[i]);
        }
        return (loops, open);
    }

    /// <summary>A uniform grid of triangle boxes.</summary>
    private sealed class TriGrid
    {
        public readonly Tri[] Tris;
        private readonly double _x0, _y0, _cell;
        private readonly int _nx, _ny;
        private readonly List<int>[] _cells;
        private readonly int[] _stamp;
        private int _round;

        public TriGrid(List<Tri> tris)
        {
            Tris = tris.ToArray();
            _stamp = new int[Tris.Length];
            if (Tris.Length == 0) { _nx = _ny = 1; _cell = 1; _cells = new[] { new List<int>() }; return; }
            _x0 = Tris.Min(t => t.MinX); _y0 = Tris.Min(t => t.MinY);
            double w = Math.Max(Tris.Max(t => t.MaxX) - _x0, 1e-6), h = Math.Max(Tris.Max(t => t.MaxY) - _y0, 1e-6);
            _cell = Math.Max(w, h) / 96;
            _nx = Math.Max(1, (int)Math.Ceiling(w / _cell)); _ny = Math.Max(1, (int)Math.Ceiling(h / _cell));
            _cells = new List<int>[_nx * _ny];
            for (int i = 0; i < _cells.Length; i++) _cells[i] = new List<int>();
            for (int i = 0; i < Tris.Length; i++)
            {
                if (Tris[i].Sign == 0) continue;
                var (cx0, cy0, cx1, cy1) = Range(Tris[i].MinX, Tris[i].MinY, Tris[i].MaxX, Tris[i].MaxY);
                for (int y = cy0; y <= cy1; y++)
                    for (int x = cx0; x <= cx1; x++) _cells[y * _nx + x].Add(i);
            }
        }

        private (int, int, int, int) Range(double x0, double y0, double x1, double y1) =>
            (Math.Clamp((int)((x0 - _x0) / _cell), 0, _nx - 1), Math.Clamp((int)((y0 - _y0) / _cell), 0, _ny - 1),
             Math.Clamp((int)((x1 - _x0) / _cell), 0, _nx - 1), Math.Clamp((int)((y1 - _y0) / _cell), 0, _ny - 1));

        /// <summary>The nearest triangle over a point of the view, or -1.</summary>
        public int Front(double x, double y)
        {
            int best = -1;
            double bestZ = double.PositiveInfinity;
            foreach (int i in Near(x, y, x, y))
            {
                ref readonly var t = ref Tris[i];
                if (!Inside(t, x, y)) continue;
                double z = t.Pa * x + t.Pb * y + t.Pc;
                if (z < bestZ) { bestZ = z; best = i; }
            }
            return best;
        }

        private static bool Inside(in Tri t, double x, double y) =>
            E(t.Sign, t.A, t.B, x, y) >= 0 && E(t.Sign, t.B, t.C, x, y) >= 0 && E(t.Sign, t.C, t.A, x, y) >= 0;

        private static double E(double sign, Vec3 p, Vec3 q, double x, double y) => sign * ((q.X - p.X) * (y - p.Y) - (q.Y - p.Y) * (x - p.X));

        public IEnumerable<int> Near(double x0, double y0, double x1, double y1)
        {
            _round++;
            var (cx0, cy0, cx1, cy1) = Range(x0, y0, x1, y1);
            var found = new List<int>();
            for (int y = cy0; y <= cy1; y++)
                for (int x = cx0; x <= cx1; x++)
                    foreach (int i in _cells[y * _nx + x])
                    {
                        if (_stamp[i] == _round) continue;
                        _stamp[i] = _round;
                        ref readonly var t = ref Tris[i];
                        if (t.MaxX < x0 || t.MinX > x1 || t.MaxY < y0 || t.MinY > y1) continue;
                        found.Add(i);
                    }
            return found;
        }
    }
}
