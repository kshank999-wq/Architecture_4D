namespace Architecture4D.Core.Geometry;

/// <summary>
/// One face of a straight skeleton: the part of the polygon swept by one edge as it moves in.
/// <see cref="Times"/> is when the wavefront reached each point, so a roof's height is base plus
/// time times slope.
/// </summary>
public sealed record SkeletonFace(int Edge, List<Vec2> Points, List<double> Times);

/// <summary>
/// The straight skeleton of a polygon, with or without holes, for hip, valley and gable roofs on any
/// footprint (ROOF-02). Every edge moves inward at its weight's speed; weight 1 is a sloped roof
/// plane and weight 0 an edge that does not move, a gable. Vertices run along the bisectors of
/// their edges; when an edge shrinks to nothing (edge event) its neighbours join, and when a reflex
/// vertex runs into an opposite edge (split event) the wavefront splits in two. Simultaneous events,
/// which square-cornered plans are full of, are taken one at a time, and a wavefront that has
/// closed to a line is retired whole as ridges.
/// <para>
/// The result is checked before it is returned: there must be one face per edge, the faces must
/// tile the polygon, and every corner of a face must lie on its edge's plane. If any check fails
/// the result is null, so a caller can fall back rather than draw a wrong roof.
/// </para>
/// </summary>
public static class StraightSkeleton
{
    private sealed record Edge(Vec2 A, Vec2 B, Vec2 D, Vec2 N, double W);

    private sealed class Vx
    {
        public Vec2 P0;
        public double T0;
        public Vec2 Vel;
        public int L, R;   // the edges before and after the vertex
        public int Node;   // the skeleton node it started from
        public Vx Prev = null!, Next = null!;
        public Vec2 At(double t) => P0 + Vel * (t - T0);
    }

    /// <summary>
    /// The faces of a counter-clockwise polygon, one per edge (edge i runs from point i to i+1),
    /// or null if the skeleton could not be built. Weights default to 1.
    /// </summary>
    public static List<SkeletonFace>? Faces(IReadOnlyList<Vec2> polygon, IReadOnlyList<double>? weights = null) =>
        Faces(new[] { polygon }, weights);

    /// <summary>
    /// The faces of a polygon with holes: <paramref name="rings"/>[0] is the outline,
    /// counter-clockwise, and the rest are holes, clockwise, so the inside is always on the left.
    /// Edges are numbered ring after ring (edge i of a ring runs from its point i to i+1), and so
    /// are the faces and the weights. A corner of a hole that runs into an edge of another ring
    /// joins the two wavefronts into one.
    /// </summary>
    public static List<SkeletonFace>? Faces(IReadOnlyList<IReadOnlyList<Vec2>> rings, IReadOnlyList<double>? weights = null)
    {
        if (rings.Count == 0 || rings[0].Count < 3 || Polygon.SignedArea(rings[0]) <= 0) return null;
        for (int r = 1; r < rings.Count; r++)
            if (rings[r].Count < 3 || Polygon.SignedArea(rings[r]) >= 0) return null;
        var edges = new List<Edge>();
        var starts = new List<int>();
        foreach (var ring in rings)
        {
            starts.Add(edges.Count);
            int n = ring.Count;
            for (int i = 0; i < n; i++)
            {
                var a = ring[i]; var b = ring[(i + 1) % n];
                if (a.DistanceTo(b) < 1e-9) return null;
                var d = (b - a).Normalized();
                edges.Add(new Edge(a, b, d, d.Perp, weights?[edges.Count] ?? 1));
            }
        }
        if (edges.All(e => e.W <= 0)) return null;
        var all = rings.SelectMany(r => r).ToList();
        double scale = all.Max(p => Math.Max(Math.Abs(p.X), Math.Abs(p.Y))) + edges.Max(e => e.A.DistanceTo(e.B));
        double eps = 1e-9 * Math.Max(1, scale);

        var s = new Builder(edges, eps);
        try
        {
            if (!s.Run(rings)) return null;
        }
        catch (InvalidOperationException) { return null; }
        return s.TraceFaces(rings);
    }

    private sealed class Builder
    {
        private readonly List<Edge> _e;
        private readonly double _eps;
        private readonly List<(Vec2 p, double t)> _nodes = new();
        private readonly HashSet<(int, int)> _arcs = new();
        private readonly List<Vx> _lavs = new(); // one vertex of each live wavefront

        public Builder(List<Edge> edges, double eps) { _e = edges; _eps = eps; }

        private int Node(Vec2 p, double t)
        {
            for (int i = 0; i < _nodes.Count; i++)
                if (_nodes[i].p.DistanceTo(p) < _eps * 100)
                {
                    if (t < _nodes[i].t) _nodes[i] = (_nodes[i].p, t);
                    return i;
                }
            _nodes.Add((p, t));
            return _nodes.Count - 1;
        }

        private void Arc(int a, int b) { if (a != b) _arcs.Add(a < b ? (a, b) : (b, a)); }

        private void Retire(Vx v, int node) => Arc(v.Node, node);

        private void SetVelocity(Vx v)
        {
            var el = _e[v.L]; var er = _e[v.R];
            double det = el.N.Cross(er.N);
            if (Math.Abs(det) < 1e-12)
            {
                // parallel edges: in line they carry on together; facing each other they have met
                v.Vel = el.N.Dot(er.N) > 0 ? el.N * Math.Max(el.W, er.W) : new Vec2(0, 0);
                return;
            }
            v.Vel = new Vec2((el.W * er.N.Y - el.N.Y * er.W) / det, (el.N.X * er.W - el.W * er.N.X) / det);
        }

        private static IEnumerable<Vx> Ring(Vx start)
        {
            var v = start;
            do { yield return v; v = v.Next; } while (v != start);
        }

        public bool Run(IReadOnlyList<IReadOnlyList<Vec2>> rings)
        {
            int n = 0, first = 0;
            foreach (var ring in rings)
            {
                int m = ring.Count;
                var vs = new Vx[m];
                for (int i = 0; i < m; i++)
                    vs[i] = new Vx { P0 = ring[i], T0 = 0, L = first + (i - 1 + m) % m, R = first + i, Node = Node(ring[i], 0) };
                for (int i = 0; i < m; i++) { vs[i].Next = vs[(i + 1) % m]; vs[i].Prev = vs[(i - 1 + m) % m]; }
                foreach (var v in vs) SetVelocity(v);
                _lavs.Add(vs[0]);
                first += m;
            }
            n = first;

            double now = 0;
            for (int guard = 0; _lavs.Count > 0; guard++)
            {
                if (guard > 40 * n * n + 200) return false;
                // the earliest event of any wavefront; edge events first when tied
                (double t, int kind, Vx a, Vx b, int lav)? best = null;
                for (int li = 0; li < _lavs.Count; li++)
                {
                    foreach (var u in Ring(_lavs[li]))
                    {
                        var ee = EdgeEvent(u, now);
                        if (ee is { } te && (best == null || te < best.Value.t - _eps || (Math.Abs(te - best.Value.t) <= _eps && best.Value.kind > 0)))
                            best = (te, 0, u, u.Next, li);
                        foreach (var (ts, x) in SplitEvents(u, now, li))
                            if (best == null || ts < best.Value.t - _eps)
                                best = (ts, 1, u, x, li);
                    }
                }
                if (best == null)
                {
                    // nothing left moves toward anything: an open wavefront would run off forever
                    return false;
                }
                var (t, kind, va, vb, lavIndex) = best.Value;
                now = Math.Max(now, t);
                _lavs.RemoveAt(lavIndex);
                if (kind == 0) DoEdgeEvent(va, vb, now);
                else
                {
                    // a corner that runs into another wavefront joins the two into one
                    int other = _lavs.FindIndex(l => Ring(l).Contains(vb));
                    if (other >= 0) _lavs.RemoveAt(other);
                    DoSplitEvent(va, vb, now, other >= 0);
                }
            }
            return true;
        }

        private double? EdgeEvent(Vx u, double now)
        {
            var v = u.Next;
            var e = _e[u.R];
            double len = (v.At(now) - u.At(now)).Dot(e.D);
            if (len <= _eps * 10) return now;
            double shrink = (v.Vel - u.Vel).Dot(e.D);
            if (shrink >= -1e-12) return null;
            return now + len / -shrink;
        }

        private IEnumerable<(double t, Vx x)> SplitEvents(Vx v, double now, int own)
        {
            var el = _e[v.L]; var er = _e[v.R];
            if (el.D.Cross(er.D) >= -1e-9) yield break; // only reflex vertices split
            if (v.Vel.Length < 1e-12) yield break;
            // the edges of its own wavefront, then those of the others (the holes it can run into)
            var targets = Ring(v).Concat(_lavs.Where((l, i) => i != own).SelectMany(Ring));
            foreach (var x in targets)
            {
                var y = x.Next;
                if (x == v || y == v) continue;
                var e = _e[x.R];
                if (x.R == v.L || x.R == v.R) continue;
                double closing = e.W - v.Vel.Dot(e.N);
                if (closing <= 1e-12) continue;
                double gap = (v.At(now) - e.A).Dot(e.N) - e.W * now;
                if (gap < -_eps * 10) continue;
                double t = now + Math.Max(gap, 0) / closing;
                var at = v.At(t);
                double sx = (x.At(t) - e.A).Dot(e.D), sy = (y.At(t) - e.A).Dot(e.D), sp = (at - e.A).Dot(e.D);
                double tol = _eps * 1000;
                if (sp < sx - tol || sp > sy + tol) continue;
                yield return (t, x);
            }
        }

        private void DoEdgeEvent(Vx u, Vx v, double t)
        {
            var at = (u.At(t) + v.At(t)) / 2;
            int node = Node(at, t);
            Retire(u, node);
            Retire(v, node);
            if (v.Next == u)
            {
                // a two-vertex wavefront: done
                return;
            }
            if (v.Next.Next == u)
            {
                // a triangle closing to a point
                var w = v.Next;
                int wn = Node(w.At(t), t);
                Retire(w, wn);
                Arc(wn, node);
                return;
            }
            var nv = new Vx { P0 = at, T0 = t, L = u.L, R = v.R, Node = node, Prev = u.Prev, Next = v.Next };
            u.Prev.Next = nv; v.Next.Prev = nv;
            SetVelocity(nv);
            Keep(nv, t);
        }

        private void DoSplitEvent(Vx v, Vx x, double t, bool join)
        {
            var y = x.Next;
            var at = v.At(t);
            int node = Node(at, t);
            Retire(v, node);
            int e = x.R;
            var v1 = new Vx { P0 = at, T0 = t, L = v.L, R = e, Node = node };
            var v2 = new Vx { P0 = at, T0 = t, L = e, R = v.R, Node = node };
            // v.Prev → v1 → y ... and x → v2 → v.Next ...
            var vp = v.Prev; var vn = v.Next;
            vp.Next = v1; v1.Prev = vp; v1.Next = y; y.Prev = v1;
            x.Next = v2; v2.Prev = x; v2.Next = vn; vn.Prev = v2;
            SetVelocity(v1); SetVelocity(v2);
            // within one wavefront the same splice cuts it in two; across two it joins them
            Keep(v1, t);
            if (!join) Keep(v2, t);
        }

        /// <summary>Keeps a wavefront going, or retires it if it has closed to a point or a line.</summary>
        private void Keep(Vx start, double t)
        {
            var ring = Ring(start).ToList();
            var pts = ring.Select(v => v.At(t)).ToList();
            double per = pts.Select((p, i) => p.DistanceTo(pts[(i + 1) % pts.Count])).Sum();
            if (ring.Count >= 3 && Math.Abs(Polygon.SignedArea(pts)) > 1e-10 * Math.Max(1, per * per))
            {
                _lavs.Add(start);
                return;
            }
            // closed up: what is left is the ridge it closed onto
            var nodes = ring.Select(v => { int nd = Node(v.At(t), t); Retire(v, nd); return nd; }).ToList();
            for (int i = 0; i < nodes.Count; i++) Arc(nodes[i], nodes[(i + 1) % nodes.Count]);
        }

        // ------------------------------------------------------------ faces
        public List<SkeletonFace>? TraceFaces(IReadOnlyList<IReadOnlyList<Vec2>> rings)
        {
            int n = _e.Count;
            // the first n nodes are the rings' corners in order; edge i runs from node ea[i] to eb[i]
            var ea = new int[n]; var eb = new int[n];
            for (int r = 0, first = 0; r < rings.Count; first += rings[r].Count, r++)
                for (int i = 0; i < rings[r].Count; i++) { ea[first + i] = first + i; eb[first + i] = first + (i + 1) % rings[r].Count; }
            var rim = new HashSet<(int, int)>(Enumerable.Range(0, n).Select(i => (ea[i], eb[i])));
            var segs = _arcs.Select(a => (a.Item1, a.Item2)).ToList();
            for (int i = 0; i < n; i++) segs.Add((ea[i], eb[i]));
            // split any segment that passes through a node
            var edges = new HashSet<(int, int)>();
            foreach (var (a, b) in segs)
            {
                var pa = _nodes[a].p; var pb = _nodes[b].p;
                var d = pb - pa;
                double len2 = d.Dot(d);
                if (len2 < 1e-18) continue;
                var on = new List<(double s, int k)> { (0, a), (1, b) };
                for (int k = 0; k < _nodes.Count; k++)
                {
                    if (k == a || k == b) continue;
                    double s = (_nodes[k].p - pa).Dot(d) / len2;
                    if (s <= 1e-9 || s >= 1 - 1e-9) continue;
                    if ((pa + d * s).DistanceTo(_nodes[k].p) < _eps * 1000) on.Add((s, k));
                }
                on.Sort((p, q) => p.s.CompareTo(q.s));
                for (int i = 1; i < on.Count; i++)
                    if (on[i - 1].k != on[i].k) edges.Add(on[i - 1].k < on[i].k ? (on[i - 1].k, on[i].k) : (on[i].k, on[i - 1].k));
            }
            var around = new Dictionary<int, List<int>>();
            foreach (var (a, b) in edges)
            {
                (around.TryGetValue(a, out var la) ? la : around[a] = new()).Add(b);
                (around.TryGetValue(b, out var lb) ? lb : around[b] = new()).Add(a);
            }
            double Ang(int from, int to) { var d = _nodes[to].p - _nodes[from].p; return Math.Atan2(d.Y, d.X); }
            foreach (var (k, list) in around) list.Sort((p, q) => Ang(k, p).CompareTo(Ang(k, q)));

            var faces = new SkeletonFace?[n];
            var used = new HashSet<(int, int)>();
            for (int i = 0; i < n; i++)
            {
                int a = ea[i], b = eb[i];
                if (_e[i].W <= 0)
                {
                    // a gable: the face stands upright on its edge, so in plan it is the edge with
                    // the points the roof meets it at (the gable's peak among them)
                    var e0 = _e[i]; var dd = e0.B - e0.A; double l2 = dd.Dot(dd);
                    var onEdge = Enumerable.Range(0, _nodes.Count)
                        .Select(k => (k, s: (_nodes[k].p - e0.A).Dot(dd) / l2))
                        .Where(x => x.k == a || x.k == b || (x.s > 1e-9 && x.s < 1 - 1e-9 && (e0.A + dd * x.s).DistanceTo(_nodes[x.k].p) < _eps * 1000))
                        .OrderBy(x => x.k == a ? -1 : x.k == b ? 2 : x.s).ToList();
                    faces[i] = new SkeletonFace(i, onEdge.Select(x => _nodes[x.k].p).ToList(), onEdge.Select(x => _nodes[x.k].t).ToList());
                    continue;
                }
                if (!around.ContainsKey(a) || !around[a].Contains(b)) return null;
                var loop = new List<int>();
                var cur = (a, b);
                for (int guard = 0; ; guard++)
                {
                    if (guard > edges.Count * 2 + 4 || !used.Add(cur)) return null;
                    loop.Add(cur.Item1);
                    var (u, v) = cur;
                    var list = around[v];
                    int back = list.IndexOf(u);
                    int w = list[(back - 1 + list.Count) % list.Count];
                    cur = (v, w);
                    if (cur == (a, b)) break;
                }
                // a face holds its own edge and no other
                for (int j = 1; j < loop.Count; j++)
                    if (rim.Contains((loop[j], loop[(j + 1) % loop.Count]))) return null;
                faces[i] = new SkeletonFace(i, loop.Select(k => _nodes[k].p).ToList(), loop.Select(k => _nodes[k].t).ToList());
            }

            // checks: the faces tile the polygon and each lies in its edge's plane
            double total = faces.Sum(f => Polygon.SignedArea(f!.Points));
            double area = rings.Sum(r => Polygon.SignedArea(r));
            if (Math.Abs(total - area) > 1e-6 * Math.Max(1, area)) return null;
            foreach (var f in faces)
            {
                if (Polygon.SignedArea(f!.Points) <= -1e-9) return null;
                var e = _e[f.Edge];
                for (int j = 0; j < f.Points.Count; j++)
                {
                    double off = (f.Points[j] - e.A).Dot(e.N);
                    if (e.W > 0 ? Math.Abs(off - e.W * f.Times[j]) > 1e-6 * Math.Max(1, Math.Abs(off)) : Math.Abs(off) > 1e-6) return null;
                }
            }
            return faces.Select(f => f!).ToList();
        }
    }
}
