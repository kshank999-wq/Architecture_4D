using Architecture4D.Core.Geometry;

namespace Architecture4D.Core.Interop;

/// <summary>
/// An unconstrained Delaunay triangulation (Bowyer–Watson) of terrain points, for showing the civil
/// surface under the building and reading ground elevations at a footprint. It does not honour
/// breaklines or boundaries as constraints; design decisions use Civil Survey 4D's own surface.
/// </summary>
public sealed class Tin
{
    public List<Vec3> Vertices { get; } = new();
    public List<(int a, int b, int c)> Triangles { get; } = new();

    public static Tin Build(IReadOnlyList<Vec3> input)
    {
        var tin = new Tin();
        // drop duplicates in plan (keep the first)
        var seen = new HashSet<(long, long)>();
        foreach (var p in input)
            if (seen.Add(((long)Math.Round(p.X * 1000), (long)Math.Round(p.Y * 1000)))) tin.Vertices.Add(p);
        int n = tin.Vertices.Count;
        if (n < 3) return tin;

        // work relative to the centroid: survey coordinates are large and circumcircles lose precision
        double cx = tin.Vertices.Average(v => v.X), cy = tin.Vertices.Average(v => v.Y);
        var pts = tin.Vertices.Select(v => new Vec2(v.X - cx, v.Y - cy)).ToList();
        double span = Math.Max(pts.Max(p => Math.Abs(p.X)), pts.Max(p => Math.Abs(p.Y))) * 20 + 1;
        pts.Add(new Vec2(-span, -span)); pts.Add(new Vec2(span, -span)); pts.Add(new Vec2(0, span));
        var tris = new List<(int a, int b, int c, Vec2 cc, double r2)> { Make(pts, n, n + 1, n + 2) };

        for (int i = 0; i < n; i++)
        {
            var p = pts[i];
            var bad = new List<int>();
            for (int t = 0; t < tris.Count; t++)
                if ((p - tris[t].cc).Dot(p - tris[t].cc) < tris[t].r2 * (1 + 1e-12)) bad.Add(t);
            var edges = new Dictionary<(int, int), int>();
            foreach (int t in bad)
            {
                var (a, b, c, _, _) = tris[t];
                foreach (var e in new[] { (a, b), (b, c), (c, a) })
                {
                    var key = e.Item1 < e.Item2 ? e : (e.Item2, e.Item1);
                    edges[key] = edges.TryGetValue(key, out var k) ? k + 1 : 1;
                }
            }
            for (int k = bad.Count - 1; k >= 0; k--) tris.RemoveAt(bad[k]);
            foreach (var ((a, b), count) in edges)
                if (count == 1) tris.Add(Make(pts, a, b, i));
        }
        foreach (var (a, b, c, _, _) in tris)
            if (a < n && b < n && c < n)
            {
                bool ccw = (pts[b] - pts[a]).Cross(pts[c] - pts[a]) > 0;
                tin.Triangles.Add(ccw ? (a, b, c) : (a, c, b));
            }
        return tin;
    }

    private static (int, int, int, Vec2, double) Make(List<Vec2> p, int a, int b, int c)
    {
        Vec2 A = p[a], B = p[b], C = p[c];
        double d = 2 * (A.X * (B.Y - C.Y) + B.X * (C.Y - A.Y) + C.X * (A.Y - B.Y));
        if (Math.Abs(d) < 1e-18) return (a, b, c, new Vec2(double.MaxValue / 4, 0), 0);
        double a2 = A.Dot(A), b2 = B.Dot(B), c2 = C.Dot(C);
        var cc = new Vec2((a2 * (B.Y - C.Y) + b2 * (C.Y - A.Y) + c2 * (A.Y - B.Y)) / d,
                          (a2 * (C.X - B.X) + b2 * (A.X - C.X) + c2 * (B.X - A.X)) / d);
        return (a, b, c, cc, (A - cc).Dot(A - cc));
    }

    /// <summary>Ground elevation at a plan point, or null outside the surface.</summary>
    public double? ElevationAt(Vec2 q)
    {
        foreach (var (a, b, c) in Triangles)
        {
            var A = Vertices[a]; var B = Vertices[b]; var C = Vertices[c];
            double det = (B.Y - C.Y) * (A.X - C.X) + (C.X - B.X) * (A.Y - C.Y);
            if (Math.Abs(det) < 1e-12) continue;
            double l1 = ((B.Y - C.Y) * (q.X - C.X) + (C.X - B.X) * (q.Y - C.Y)) / det;
            double l2 = ((C.Y - A.Y) * (q.X - C.X) + (A.X - C.X) * (q.Y - C.Y)) / det;
            double l3 = 1 - l1 - l2;
            if (l1 >= -1e-9 && l2 >= -1e-9 && l3 >= -1e-9) return l1 * A.Z + l2 * B.Z + l3 * C.Z;
        }
        return null;
    }

    public Mesh ToMesh(Func<Vec3, Vec3>? map = null)
    {
        var m = new Mesh();
        var b = new MeshBuilder(m);
        foreach (var (a, bb, c) in Triangles)
        {
            Vec3 P(int i) => map != null ? map(Vertices[i]) : Vertices[i];
            b.AddFace(new[] { P(a), P(bb), P(c) });
        }
        return m;
    }
}
