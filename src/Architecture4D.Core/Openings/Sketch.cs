using Architecture4D.Core.Geometry;

namespace Architecture4D.Core.Openings;

/// <summary>
/// One edge of a traced outline: a straight line, or an arc given by its bulge.
/// <see cref="Bulge"/> is tan(included angle / 4), the DXF convention: 0 is straight, 1 is a semicircle
/// to the left of the direction of travel, and -1 is a semicircle to the right.
/// </summary>
public readonly record struct SketchSegment(Vec2 Start, Vec2 End, double Bulge = 0)
{
    public bool IsArc => Math.Abs(Bulge) > 1e-9;

    /// <summary>Points along the segment, from Start, without End; arcs are split to at most <paramref name="maxAngleDeg"/> each.</summary>
    /// <summary>
    /// The arc from <paramref name="start"/> through <paramref name="through"/> to <paramref name="end"/>, the way an
    /// arc is traced with three clicks. Three points in a line give a straight segment.
    /// </summary>
    public static SketchSegment FromThreePoints(Vec2 start, Vec2 through, Vec2 end)
    {
        double cross = (through - start).Cross(end - start);
        double chord = start.DistanceTo(end);
        if (chord < 1e-12 || Math.Abs(cross) < 1e-9 * chord * chord) return new SketchSegment(start, end, 0);
        // the inscribed angle at "through" is half the arc's complement: bulge = tan(sweep / 4)
        var a = start - through; var b = end - through;
        double inscribed = Math.Atan2(Math.Abs(a.Cross(b)), a.Dot(b)); // angle start-through-end, 0..pi
        double sweep = 2 * (Math.PI - inscribed);
        // "through" left of start->end (cross > 0) is a counter-clockwise arc: positive bulge
        return new SketchSegment(start, end, Math.Sign(cross) * Math.Tan(sweep / 4));
    }

    public IEnumerable<Vec2> Flatten(double maxAngleDeg = 7.5)
    {
        yield return Start;
        if (!IsArc) yield break;

        double sweep = 4 * Math.Atan(Bulge);
        var chord = End - Start;
        double c = chord.Length;
        if (c < 1e-12) yield break;

        // Centre of the arc: from the chord's middle, along its left normal, by the sagitta's complement.
        double r = c / (2 * Math.Sin(Math.Abs(sweep) / 2));
        double toCentre = r * Math.Cos(sweep / 2);
        var mid = (Start + End) / 2;
        var left = chord.Perp.Normalized();
        var centre = mid + left * (toCentre * Math.Sign(sweep));
        if (Math.Abs(sweep) > Math.PI) centre = mid - left * (Math.Abs(toCentre) * Math.Sign(sweep));

        double a0 = Math.Atan2(Start.Y - centre.Y, Start.X - centre.X);
        int n = Math.Max(2, (int)Math.Ceiling(Math.Abs(sweep) * 180 / Math.PI / maxAngleDeg));
        if (n % 2 == 1) n++; // an even count puts a vertex on the arc's crown, so heights are exact
        for (int k = 1; k < n; k++)
        {
            double a = a0 + sweep * k / n;
            yield return new Vec2(centre.X + r * Math.Cos(a), centre.Y + r * Math.Sin(a));
        }
    }
}

/// <summary>A closed loop of segments; each segment ends where the next begins.</summary>
public sealed class SketchLoop
{
    public List<SketchSegment> Segments { get; set; } = new();

    public SketchLoop() { }
    public SketchLoop(IEnumerable<SketchSegment> segments) { Segments = segments.ToList(); }

    /// <summary>A polygon through the given points, closed back to the first.</summary>
    public static SketchLoop Polygon(IReadOnlyList<Vec2> pts)
    {
        var l = new SketchLoop();
        for (int i = 0; i < pts.Count; i++) l.Segments.Add(new SketchSegment(pts[i], pts[(i + 1) % pts.Count]));
        return l;
    }

    public static SketchLoop Rectangle(double x0, double y0, double x1, double y1) =>
        Polygon(new[] { new Vec2(x0, y0), new Vec2(x1, y0), new Vec2(x1, y1), new Vec2(x0, y1) });

    /// <summary>A full circle as two half-circle arcs.</summary>
    public static SketchLoop Circle(Vec2 centre, double r) => new(new[]
    {
        new SketchSegment(centre + new Vec2(r, 0), centre + new Vec2(-r, 0), 1),
        new SketchSegment(centre + new Vec2(-r, 0), centre + new Vec2(r, 0), 1),
    });

    /// <summary>
    /// A rectangle with a segmental arch on top: <paramref name="width"/> wide, <paramref name="height"/> to the
    /// crown, the arch rising <paramref name="rise"/> above its springing line. A rise of half the width is a
    /// semicircle (round top).
    /// </summary>
    public static SketchLoop Arch(double width, double height, double rise)
    {
        double w = width / 2, spring = height - rise;
        // bulge = tan(θ/4) where θ is the included angle; for a segment of rise h over half-chord w, tan(θ/4) = h/w.
        double bulge = rise / w;
        return new SketchLoop(new[]
        {
            new SketchSegment(new Vec2(-w, 0), new Vec2(w, 0)),
            new SketchSegment(new Vec2(w, 0), new Vec2(w, spring)),
            new SketchSegment(new Vec2(w, spring), new Vec2(-w, spring), bulge),
            new SketchSegment(new Vec2(-w, spring), new Vec2(-w, 0)),
        });
    }

    /// <summary>The loop as a polygon, arcs flattened.</summary>
    public List<Vec2> ToPolygon(double maxAngleDeg = 7.5) => Segments.SelectMany(s => s.Flatten(maxAngleDeg)).ToList();

    public double Area => Geometry.Polygon.Area(ToPolygon());

    /// <summary>Moves every point through <paramref name="f"/>; arcs keep their bulge (their included angle).</summary>
    public SketchLoop Map(Func<Vec2, Vec2> f) => new(Segments.Select(s => s with { Start = f(s.Start), End = f(s.End) }));
}

/// <summary>A problem in a traced profile, naming the segments at fault so they can be shown.</summary>
public sealed record SketchIssue(string Message, int Loop, IReadOnlyList<int> Segments);

/// <summary>
/// A traced profile (DW-04): an outer loop and any number of inner loops (glazing, panel recesses).
/// Coordinates are wall-local feet: X across the opening, Y up.
/// </summary>
public sealed class Sketch
{
    public SketchLoop Outer { get; set; } = new();
    public List<SketchLoop> Inner { get; set; } = new();

    /// <summary>
    /// Builds a closed loop from traced points, e.g. clicks on the reference snapshot already converted to wall-local
    /// feet. The last point is joined to the first when it is within <paramref name="closeTolerance"/>, and closed
    /// regardless otherwise; a closing point that repeats the first is dropped.
    /// </summary>
    public static SketchLoop Trace(IReadOnlyList<Vec2> points, double closeTolerance = 1.0 / 12)
    {
        var pts = points.ToList();
        if (pts.Count > 1 && pts[0].DistanceTo(pts[^1]) <= closeTolerance) pts.RemoveAt(pts.Count - 1);
        return SketchLoop.Polygon(pts);
    }

    /// <summary>
    /// Douglas–Peucker simplification of a freehand trace: no point of the result is more than
    /// <paramref name="tolerance"/> from the original. Only straight segments are simplified.
    /// </summary>
    public static List<Vec2> Simplify(IReadOnlyList<Vec2> pts, double tolerance)
    {
        if (pts.Count < 3 || tolerance <= 0) return pts.ToList();
        var keep = new bool[pts.Count];
        keep[0] = keep[^1] = true;
        var stack = new Stack<(int a, int b)>();
        stack.Push((0, pts.Count - 1));
        while (stack.Count > 0)
        {
            var (a, b) = stack.Pop();
            double worst = -1; int at = -1;
            for (int i = a + 1; i < b; i++)
            {
                double d = DistanceToSegment(pts[i], pts[a], pts[b]);
                if (d > worst) { worst = d; at = i; }
            }
            if (at > 0 && worst > tolerance)
            {
                keep[at] = true;
                stack.Push((a, at));
                stack.Push((at, b));
            }
        }
        return pts.Where((_, i) => keep[i]).ToList();
    }

    /// <summary>
    /// Checks the profile: each loop closed with a real area and no crossing edges; inner loops inside the outer
    /// and clear of each other. An empty list means it is usable.
    /// </summary>
    public List<SketchIssue> Validate()
    {
        var issues = new List<SketchIssue>();
        CheckLoop(Outer, 0, issues);
        for (int k = 0; k < Inner.Count; k++) CheckLoop(Inner[k], k + 1, issues);
        if (issues.Count > 0) return issues;

        var outer = Outer.ToPolygon();
        for (int k = 0; k < Inner.Count; k++)
        {
            var inner = Inner[k].ToPolygon();
            if (!inner.All(p => Geometry.Polygon.Contains(outer, p)) || LoopsCross(Outer, Inner[k], out _))
                issues.Add(new SketchIssue($"inner loop {k + 1} is not inside the outline", k + 1, Enumerable.Range(0, Inner[k].Segments.Count).ToList()));
            for (int j = 0; j < k; j++)
            {
                var other = Inner[j].ToPolygon();
                if (LoopsCross(Inner[j], Inner[k], out var hits) || inner.Any(p => Geometry.Polygon.Contains(other, p)) ||
                    other.Any(p => Geometry.Polygon.Contains(inner, p)))
                    issues.Add(new SketchIssue($"inner loops {j + 1} and {k + 1} overlap", k + 1, hits));
            }
        }
        return issues;
    }

    private static void CheckLoop(SketchLoop loop, int index, List<SketchIssue> issues)
    {
        var segs = loop.Segments;
        string name = index == 0 ? "the outline" : $"inner loop {index}";
        if (segs.Count < (segs.Any(s => s.IsArc) ? 2 : 3))
        {
            issues.Add(new SketchIssue($"{name} needs at least three corners", index, Enumerable.Range(0, segs.Count).ToList()));
            return;
        }
        foreach (var s in segs)
            if (!double.IsFinite(s.Start.X) || !double.IsFinite(s.Start.Y) || !double.IsFinite(s.End.X) || !double.IsFinite(s.End.Y) || !double.IsFinite(s.Bulge))
            {
                issues.Add(new SketchIssue($"{name} has a point with no usable coordinates", index, new[] { segs.IndexOf(s) }));
                return;
            }
        for (int i = 0; i < segs.Count; i++)
            if (segs[i].End.DistanceTo(segs[(i + 1) % segs.Count].Start) > 1e-6)
                issues.Add(new SketchIssue($"{name} is not closed between segments {i + 1} and {(i + 1) % segs.Count + 1}", index, new[] { i, (i + 1) % segs.Count }));
        if (issues.Count > 0) return;

        if (loop.Area < 1e-6)
        {
            issues.Add(new SketchIssue($"{name} has no area", index, Enumerable.Range(0, segs.Count).ToList()));
            return;
        }

        var crossing = SelfIntersections(loop);
        if (crossing.Count > 0)
            issues.Add(new SketchIssue($"{name} crosses itself at segments {string.Join(", ", crossing.Select(c => c + 1))}", index, crossing));
    }

    /// <summary>The segments of a loop that cross another segment of it (neighbours meeting at a corner do not count).</summary>
    public static List<int> SelfIntersections(SketchLoop loop)
    {
        var pieces = Pieces(loop);
        var bad = new SortedSet<int>();
        for (int a = 0; a < pieces.Count; a++)
            for (int b = a + 1; b < pieces.Count; b++)
            {
                var (pa, sa) = pieces[a]; var (pb, sb) = pieces[b];
                if (Adjacent(a, b, pieces.Count)) continue;
                if (SegmentsCross(pa.a, pa.b, pb.a, pb.b) && sa != sb) { bad.Add(sa); bad.Add(sb); }
            }
        return bad.ToList();
    }

    private static bool LoopsCross(SketchLoop l1, SketchLoop l2, out List<int> hits)
    {
        var p1 = Pieces(l1); var p2 = Pieces(l2);
        var bad = new SortedSet<int>();
        foreach (var (a, _) in p1)
            foreach (var (b, sb) in p2)
                if (SegmentsCross(a.a, a.b, b.a, b.b)) bad.Add(sb);
        hits = bad.ToList();
        return hits.Count > 0;
    }

    /// <summary>The loop's flattened edges, each with the index of the segment it came from.</summary>
    private static List<((Vec2 a, Vec2 b) e, int seg)> Pieces(SketchLoop loop)
    {
        var r = new List<((Vec2, Vec2), int)>();
        for (int s = 0; s < loop.Segments.Count; s++)
        {
            var pts = loop.Segments[s].Flatten().ToList();
            pts.Add(loop.Segments[s].End);
            for (int i = 0; i + 1 < pts.Count; i++) r.Add(((pts[i], pts[i + 1]), s));
        }
        return r;
    }

    private static bool Adjacent(int a, int b, int n) => b == a + 1 || (a == 0 && b == n - 1);

    /// <summary>Whether two segments cross or touch, apart from sharing an end point.</summary>
    public static bool SegmentsCross(Vec2 p, Vec2 p2, Vec2 q, Vec2 q2)
    {
        const double e = 1e-9;
        var r = p2 - p; var s = q2 - q;
        double d = r.Cross(s);
        if (Math.Abs(d) < e)
        {
            // parallel: overlapping collinear segments cross; parallel apart do not
            if (Math.Abs((q - p).Cross(r)) > e) return false;
            double rr = r.Dot(r);
            if (rr < e) return false;
            double t0 = (q - p).Dot(r) / rr, t1 = (q2 - p).Dot(r) / rr;
            return Math.Max(t0, t1) > e && Math.Min(t0, t1) < 1 - e;
        }
        double t = (q - p).Cross(s) / d, u = (q - p).Cross(r) / d;
        return t > e && t < 1 - e && u > e && u < 1 - e;
    }

    public static double DistanceToSegment(Vec2 p, Vec2 a, Vec2 b)
    {
        var ab = b - a;
        double l = ab.Dot(ab);
        if (l < 1e-18) return p.DistanceTo(a);
        double t = Math.Clamp((p - a).Dot(ab) / l, 0, 1);
        return p.DistanceTo(a + ab * t);
    }
}
