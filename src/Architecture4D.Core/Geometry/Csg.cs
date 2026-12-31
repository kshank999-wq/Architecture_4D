namespace Architecture4D.Core.Geometry;

/// <summary>
/// Solid subtraction and intersection on closed meshes, by BSP trees (after Evan Wallace's csg.js,
/// MIT). Used to cut an imported wall's openings out of it, and to clip a wall under a roof with a
/// half space, the way the IFC file says to. The meshes involved are small (a wall, an opening), so
/// the plain recursive form is fast enough.
/// </summary>
public static class Csg
{
    private const double Eps = 1e-6;

    private sealed class Poly
    {
        public readonly List<Vec3> V;
        public readonly Vec3 N; public readonly double W;
        public Poly(List<Vec3> v) { V = v; N = (v[1] - v[0]).Cross(v[2] - v[0]).Normalized(); W = N.Dot(v[0]); }
        public Poly(List<Vec3> v, Vec3 n, double w) { V = v; N = n; W = w; }
        public Poly Flipped() { var r = new List<Vec3>(V); r.Reverse(); return new Poly(r, -N, -W); }
    }

    private sealed class Plane
    {
        public Vec3 N; public double W;
        public Plane(Vec3 n, double w) { N = n; W = w; }
        public void Flip() { N = -N; W = -W; }

        public void Split(Poly p, List<Poly> coFront, List<Poly> coBack, List<Poly> front, List<Poly> back)
        {
            const int Co = 0, Fr = 1, Bk = 2, Sp = 3;
            int type = 0;
            var types = new int[p.V.Count];
            for (int i = 0; i < p.V.Count; i++)
            {
                double t = N.Dot(p.V[i]) - W;
                int ty = t < -Eps ? Bk : t > Eps ? Fr : Co;
                type |= ty; types[i] = ty;
            }
            switch (type)
            {
                case Co: (N.Dot(p.N) > 0 ? coFront : coBack).Add(p); break;
                case Fr: front.Add(p); break;
                case Bk: back.Add(p); break;
                default:
                {
                    var f = new List<Vec3>(); var b = new List<Vec3>();
                    for (int i = 0; i < p.V.Count; i++)
                    {
                        int j = (i + 1) % p.V.Count;
                        int ti = types[i], tj = types[j];
                        var vi = p.V[i]; var vj = p.V[j];
                        if (ti != Bk) f.Add(vi);
                        if (ti != Fr) b.Add(vi);
                        if ((ti | tj) == Sp)
                        {
                            double t = (W - N.Dot(vi)) / N.Dot(vj - vi);
                            var v = vi + (vj - vi) * t;
                            f.Add(v); b.Add(v);
                        }
                    }
                    if (f.Count >= 3) front.Add(new Poly(f, p.N, p.W));
                    if (b.Count >= 3) back.Add(new Poly(b, p.N, p.W));
                    break;
                }
            }
        }
    }

    private sealed class Node
    {
        Plane? _plane; Node? _front, _back;
        readonly List<Poly> _polys = new();

        public Node(List<Poly>? polys = null) { if (polys != null) Build(polys); }

        public void Invert()
        {
            for (int i = 0; i < _polys.Count; i++) _polys[i] = _polys[i].Flipped();
            _plane?.Flip();
            _front?.Invert(); _back?.Invert();
            (_front, _back) = (_back, _front);
        }

        public List<Poly> ClipPolygons(List<Poly> polys)
        {
            if (_plane == null) return new List<Poly>(polys);
            var front = new List<Poly>(); var back = new List<Poly>();
            foreach (var p in polys) _plane.Split(p, front, back, front, back);
            front = _front != null ? _front.ClipPolygons(front) : front;
            back = _back != null ? _back.ClipPolygons(back) : new List<Poly>();
            front.AddRange(back);
            return front;
        }

        public void ClipTo(Node bsp)
        {
            var kept = bsp.ClipPolygons(_polys);
            _polys.Clear(); _polys.AddRange(kept);
            _front?.ClipTo(bsp); _back?.ClipTo(bsp);
        }

        public List<Poly> All()
        {
            var r = new List<Poly>(_polys);
            if (_front != null) r.AddRange(_front.All());
            if (_back != null) r.AddRange(_back.All());
            return r;
        }

        public void Build(List<Poly> polys, int depth = 0)
        {
            if (polys.Count == 0) return;
            _plane ??= new Plane(polys[0].N, polys[0].W);
            var front = new List<Poly>(); var back = new List<Poly>();
            foreach (var p in polys) _plane.Split(p, _polys, _polys, front, back);
            if (depth > 600) { _polys.AddRange(front); _polys.AddRange(back); return; } // pathological input: stop splitting
            if (front.Count > 0) { _front ??= new Node(); _front.Build(front, depth + 1); }
            if (back.Count > 0) { _back ??= new Node(); _back.Build(back, depth + 1); }
        }
    }

    private static List<Poly> ToPolys(Mesh m)
    {
        var o = new List<Poly>();
        for (int t = 0; t + 2 < m.Indices.Count; t += 3)
        {
            var a = m.Positions[m.Indices[t]]; var b = m.Positions[m.Indices[t + 1]]; var c = m.Positions[m.Indices[t + 2]];
            if ((b - a).Cross(c - a).Length < 1e-12) continue;
            o.Add(new Poly(new List<Vec3> { a, b, c }));
        }
        return o;
    }

    private static Mesh ToMesh(List<Poly> polys)
    {
        var m = new Mesh();
        foreach (var p in polys)
        {
            int start = m.Positions.Count;
            m.Positions.AddRange(p.V);
            for (int i = 1; i + 1 < p.V.Count; i++) { m.Indices.Add(start); m.Indices.Add(start + i); m.Indices.Add(start + i + 1); }
        }
        return m;
    }

    /// <summary>What is in <paramref name="a"/> and not in <paramref name="b"/>.</summary>
    public static Mesh Subtract(Mesh a, Mesh b)
    {
        if (a.IsEmpty || b.IsEmpty || !a.Bounds().Intersects(b.Bounds())) return a;
        var na = new Node(ToPolys(a)); var nb = new Node(ToPolys(b));
        na.Invert(); na.ClipTo(nb); nb.ClipTo(na); nb.Invert(); nb.ClipTo(na); nb.Invert();
        na.Build(nb.All()); na.Invert();
        return ToMesh(na.All());
    }

    /// <summary>What is in both.</summary>
    public static Mesh Intersect(Mesh a, Mesh b)
    {
        if (a.IsEmpty || b.IsEmpty || !a.Bounds().Intersects(b.Bounds())) return new Mesh();
        var na = new Node(ToPolys(a)); var nb = new Node(ToPolys(b));
        na.Invert(); nb.ClipTo(na); nb.Invert(); na.ClipTo(nb); nb.ClipTo(na);
        na.Build(nb.All()); na.Invert();
        return ToMesh(na.All());
    }

    /// <summary>A closed box, for half spaces and tests.</summary>
    public static Mesh Box(Vec3 min, Vec3 max)
    {
        var m = new Mesh();
        new MeshBuilder(m).AddExtrusion(new List<Vec2> { new(min.X, min.Y), new(max.X, min.Y), new(max.X, max.Y), new(min.X, max.Y) }, min.Z, max.Z);
        return m;
    }
}
