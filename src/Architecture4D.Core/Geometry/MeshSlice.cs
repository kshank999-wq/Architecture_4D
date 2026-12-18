namespace Architecture4D.Core.Geometry;

/// <summary>
/// Plans made from 3D: a mesh cut by a level plane, and the outline of what is below the cut as
/// seen from above. Used for elements whose shape came from another program, which have no plan of
/// their own; it is the same thing Civil Survey 4D does to cut a plan from a linked model.
/// </summary>
public static class MeshSlice
{
    /// <summary>Where a plan cuts, above its level: 4'-0", the common architectural cut.</summary>
    public const double PlanCutHeight = 4.0;

    public sealed record Line(List<Vec2> Points, bool Closed);

    /// <summary>The mesh cut by the horizontal plane at <paramref name="z"/>, as chained lines.</summary>
    public static List<Line> At(Mesh m, double z)
    {
        var segs = new List<(Vec2 a, Vec2 b)>();
        for (int t = 0; t + 2 < m.Indices.Count; t += 3)
        {
            var p = new[] { m.Positions[m.Indices[t]], m.Positions[m.Indices[t + 1]], m.Positions[m.Indices[t + 2]] };
            // nudge the plane off vertices so each crossing is counted once
            var hits = new List<Vec2>(2);
            for (int k = 0; k < 3; k++)
            {
                var a = p[k]; var b = p[(k + 1) % 3];
                double da = a.Z - z, db = b.Z - z;
                if (Math.Abs(da) < 1e-9) da = 1e-9;
                if (Math.Abs(db) < 1e-9) db = 1e-9;
                if (da * db >= 0) continue;
                double f = da / (da - db);
                hits.Add(new Vec2(a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f));
            }
            if (hits.Count == 2 && hits[0].DistanceTo(hits[1]) > 1e-9) segs.Add((hits[0], hits[1]));
        }
        return Chain(segs);
    }

    /// <summary>The outline of the mesh's upward faces seen from above: edges of the top that no other top face shares.</summary>
    public static List<Line> TopOutline(Mesh m)
    {
        var count = new Dictionary<(long, long, long, long), (Vec2 a, Vec2 b, int n)>();
        (long, long) K(Vec3 v) => ((long)Math.Round(v.X * 1e4), (long)Math.Round(v.Y * 1e4));
        for (int t = 0; t + 2 < m.Indices.Count; t += 3)
        {
            var a = m.Positions[m.Indices[t]]; var b = m.Positions[m.Indices[t + 1]]; var c = m.Positions[m.Indices[t + 2]];
            var n = (b - a).Cross(c - a);
            if (n.Length < 1e-12 || n.Z / n.Length < 0.2) continue;
            foreach (var (u, v) in new[] { (a, b), (b, c), (c, a) })
            {
                var ku = K(u); var kv = K(v);
                var key = ku.CompareTo(kv) < 0 ? (ku.Item1, ku.Item2, kv.Item1, kv.Item2) : (kv.Item1, kv.Item2, ku.Item1, ku.Item2);
                if (ku == kv) continue;
                count[key] = count.TryGetValue(key, out var e) ? (e.a, e.b, e.n + 1) : (u.XY, v.XY, 1);
            }
        }
        return Chain(count.Values.Where(e => e.n == 1).Select(e => (e.a, e.b)).ToList());
    }

    /// <summary>Joins segments that share ends into polylines; closed where they come back round.</summary>
    public static List<Line> Chain(List<(Vec2 a, Vec2 b)> segs)
    {
        (long, long) K(Vec2 v) => ((long)Math.Round(v.X * 1e4), (long)Math.Round(v.Y * 1e4));
        var at = new Dictionary<(long, long), List<int>>();
        for (int i = 0; i < segs.Count; i++)
            foreach (var k in new[] { K(segs[i].a), K(segs[i].b) })
            {
                if (!at.TryGetValue(k, out var l)) at[k] = l = new List<int>();
                l.Add(i);
            }
        var used = new bool[segs.Count];
        var lines = new List<Line>();
        for (int i = 0; i < segs.Count; i++)
        {
            if (used[i]) continue;
            used[i] = true;
            var pts = new LinkedList<Vec2>(new[] { segs[i].a, segs[i].b });
            bool Grow(bool forward)
            {
                var end = forward ? pts.Last!.Value : pts.First!.Value;
                foreach (var j in at[K(end)])
                {
                    if (used[j]) continue;
                    used[j] = true;
                    var next = K(segs[j].a) == K(end) ? segs[j].b : segs[j].a;
                    if (forward) pts.AddLast(next); else pts.AddFirst(next);
                    return true;
                }
                return false;
            }
            while (Grow(true)) { }
            while (Grow(false)) { }
            var list = pts.ToList();
            bool closed = list.Count > 3 && K(list[0]) == K(list[^1]);
            if (closed) list.RemoveAt(list.Count - 1);
            lines.Add(new Line(list, closed));
        }
        return lines;
    }
}
