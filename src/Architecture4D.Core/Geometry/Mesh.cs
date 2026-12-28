namespace Architecture4D.Core.Geometry;

/// <summary>
/// A triangle mesh with one normal per vertex. Faces are built flat (vertices are not shared across
/// a crease) because architecture is mostly planar and hard edges must stay hard in every renderer.
/// </summary>
public sealed class Mesh
{
    public List<Vec3> Positions { get; } = new();
    public List<Vec3> Normals { get; } = new();
    /// <summary>Texture coordinates in real-world feet, so a material's tile size maps the same on every face.</summary>
    public List<Vec2> Uvs { get; } = new();
    public List<int> Indices { get; } = new();

    public int TriangleCount => Indices.Count / 3;
    public bool IsEmpty => Indices.Count == 0;

    public Box3 Bounds()
    {
        var b = Box3.Empty;
        foreach (var p in Positions) b = b.Include(p);
        return b;
    }

    public void Append(Mesh other, Mat4? transform = null)
    {
        int baseIndex = Positions.Count;
        for (int i = 0; i < other.Positions.Count; i++)
        {
            Positions.Add(transform is { } t ? t.TransformPoint(other.Positions[i]) : other.Positions[i]);
            Normals.Add(transform is { } t2 ? t2.TransformDirection(other.Normals[i]).Normalized() : other.Normals[i]);
            Uvs.Add(i < other.Uvs.Count ? other.Uvs[i] : default);
        }
        foreach (int idx in other.Indices) Indices.Add(baseIndex + idx);
    }

    /// <summary>
    /// The part of the mesh at or below a height, each triangle the plane crosses cut along it - for a 3D
    /// view cut through a storey like a plan, so the rooms inside show. The cut face is left open.
    /// </summary>
    public Mesh ClippedBelow(double z)
    {
        var r = new Mesh();
        bool uv = Uvs.Count == Positions.Count;
        int Add(Vec3 p, Vec3 n, Vec2 t) { r.Positions.Add(p); r.Normals.Add(n); r.Uvs.Add(t); return r.Positions.Count - 1; }
        for (int i = 0; i + 2 < Indices.Count; i += 3)
        {
            var ids = new[] { Indices[i], Indices[i + 1], Indices[i + 2] };
            var poly = new List<(Vec3 p, Vec3 n, Vec2 t)>();
            for (int k = 0; k < 3; k++)
            {
                int a = ids[k], b = ids[(k + 1) % 3];
                var pa = Positions[a]; var pb = Positions[b];
                var na = a < Normals.Count ? Normals[a] : new Vec3(0, 0, 1); var nb = b < Normals.Count ? Normals[b] : na;
                var ta = uv ? Uvs[a] : default; var tb = uv ? Uvs[b] : default;
                bool ina = pa.Z <= z, inb = pb.Z <= z;
                if (ina) poly.Add((pa, na, ta));
                if (ina != inb)
                {
                    double f = (z - pa.Z) / (pb.Z - pa.Z);
                    poly.Add((pa + (pb - pa) * f, na, ta + (tb - ta) * f));
                }
            }
            if (poly.Count < 3) continue;
            int first = Add(poly[0].p, poly[0].n, poly[0].t);
            int prev = Add(poly[1].p, poly[1].n, poly[1].t);
            for (int k = 2; k < poly.Count; k++)
            {
                int cur = Add(poly[k].p, poly[k].n, poly[k].t);
                r.Indices.Add(first); r.Indices.Add(prev); r.Indices.Add(cur);
                prev = cur;
            }
        }
        return r;
    }

    public Mesh Transformed(Mat4 m)
    {
        var r = new Mesh();
        r.Append(this, m);
        return r;
    }

    /// <summary>Enclosed volume (cubic feet) by the divergence theorem; valid for closed meshes.</summary>
    public double Volume()
    {
        double v = 0;
        for (int i = 0; i < Indices.Count; i += 3)
        {
            var a = Positions[Indices[i]]; var b = Positions[Indices[i + 1]]; var c = Positions[Indices[i + 2]];
            v += a.Dot(b.Cross(c)) / 6.0;
        }
        return Math.Abs(v);
    }

    /// <summary>Total triangle area (square feet).</summary>
    public double SurfaceArea()
    {
        double s = 0;
        for (int i = 0; i < Indices.Count; i += 3)
        {
            var a = Positions[Indices[i]]; var b = Positions[Indices[i + 1]]; var c = Positions[Indices[i + 2]];
            s += (b - a).Cross(c - a).Length * 0.5;
        }
        return s;
    }
}

/// <summary>Builds closed solids and faces into a <see cref="Mesh"/>.</summary>
public sealed class MeshBuilder
{
    public Mesh Mesh { get; }
    public MeshBuilder(Mesh? target = null) { Mesh = target ?? new Mesh(); }

    /// <summary>
    /// Set while a mirroring transform is being applied: every face's winding is reversed so its
    /// normal still points out of the solid.
    /// </summary>
    private bool _mirror;

    private void WithTransform(Mat4? m, Action build)
    {
        bool old = _mirror;
        _mirror = m is { } t && t.Det3 < 0;
        try { build(); } finally { _mirror = old; }
    }

    /// <summary>Adds a planar polygon face (any simple polygon, convex or not). Winding sets the normal.</summary>
    public void AddFace(IReadOnlyList<Vec3> loop)
    {
        if (loop.Count < 3) return;
        if (_mirror) loop = loop.Reverse().ToList();
        var n = Polygon.Normal(loop);
        if (n.Length < 1e-12) return;
        // project to the dominant plane for triangulation
        var (u, v) = Basis(n);
        var flat = loop.Select(p => new Vec2(p.Dot(u), p.Dot(v))).ToList();
        var tris = Polygon.Triangulate(flat);
        int b = Mesh.Positions.Count;
        foreach (var p in loop)
        {
            Mesh.Positions.Add(p);
            Mesh.Normals.Add(n);
            Mesh.Uvs.Add(new Vec2(p.Dot(u), p.Dot(v)));
        }
        foreach (var t in tris) { Mesh.Indices.Add(b + t.A); Mesh.Indices.Add(b + t.B); Mesh.Indices.Add(b + t.C); }
    }

    public void AddQuad(Vec3 a, Vec3 b, Vec3 c, Vec3 d) => AddFace(new[] { a, b, c, d });

    /// <summary>A planar face with holes in it. The outline's winding sets the normal; the holes may run either way.</summary>
    public void AddFace(IReadOnlyList<Vec3> loop, IReadOnlyList<IReadOnlyList<Vec3>> holes)
    {
        if (holes.Count == 0) { AddFace(loop); return; }
        if (loop.Count < 3) return;
        if (_mirror) loop = loop.Reverse().ToList();
        var n = Polygon.Normal(loop);
        if (n.Length < 1e-12) return;
        var (u, v) = Basis(n);
        Vec2 F(Vec3 p) => new(p.Dot(u), p.Dot(v));
        var tris = Polygon.Triangulate(loop.Select(F).ToList(), holes.Select(h => (IReadOnlyList<Vec2>)h.Select(F).ToList()).ToList());
        int b = Mesh.Positions.Count;
        foreach (var p in loop.Concat(holes.SelectMany(h => h)))
        {
            Mesh.Positions.Add(p);
            Mesh.Normals.Add(n);
            Mesh.Uvs.Add(F(p));
        }
        foreach (var t in tris) { Mesh.Indices.Add(b + t.A); Mesh.Indices.Add(b + t.B); Mesh.Indices.Add(b + t.C); }
    }

    /// <summary>Extrudes a plan polygon with holes from z0 to z1 (a slab with openings).</summary>
    public void AddExtrusion(IReadOnlyList<Vec2> outline, IReadOnlyList<IReadOnlyList<Vec2>> holes, double z0, double z1)
    {
        if (holes.Count == 0) { AddExtrusion(outline, z0, z1); return; }
        if (outline.Count < 3 || Math.Abs(z1 - z0) < 1e-9) return;
        var pts = Polygon.SignedArea(outline) < 0 ? outline.Reverse().ToList() : outline.ToList();
        var hs = holes.Where(h => h.Count >= 3).Select(h => Polygon.SignedArea(h) > 0 ? h.Reverse().ToList() : h.ToList()).ToList();
        if (z1 < z0) (z0, z1) = (z1, z0);
        AddFace(pts.Select(p => p.At(z1)).ToList(), hs.Select(h => (IReadOnlyList<Vec3>)h.Select(p => p.At(z1)).ToList()).ToList());
        AddFace(pts.AsEnumerable().Reverse().Select(p => p.At(z0)).ToList(), hs.Select(h => (IReadOnlyList<Vec3>)h.Select(p => p.At(z0)).ToList()).ToList());
        foreach (var ring in hs.Prepend(pts))
            for (int i = 0; i < ring.Count; i++)
            {
                var a = ring[i]; var c = ring[(i + 1) % ring.Count];
                AddQuad(a.At(z0), c.At(z0), c.At(z1), a.At(z1));
            }
    }

    /// <summary>A closed box between two corners (axis-aligned in the frame of <paramref name="m"/>).</summary>
    public void AddBox(Vec3 min, Vec3 max, Mat4? m = null)
    {
        if (max.X - min.X < 1e-9 || max.Y - min.Y < 1e-9 || max.Z - min.Z < 1e-9) return;
        WithTransform(m, () => BoxCore(min, max, m));
    }

    private void BoxCore(Vec3 min, Vec3 max, Mat4? m)
    {
        Vec3 P(double x, double y, double z) => m is { } t ? t.TransformPoint(new Vec3(x, y, z)) : new Vec3(x, y, z);
        var p000 = P(min.X, min.Y, min.Z); var p100 = P(max.X, min.Y, min.Z);
        var p110 = P(max.X, max.Y, min.Z); var p010 = P(min.X, max.Y, min.Z);
        var p001 = P(min.X, min.Y, max.Z); var p101 = P(max.X, min.Y, max.Z);
        var p111 = P(max.X, max.Y, max.Z); var p011 = P(min.X, max.Y, max.Z);
        AddQuad(p000, p010, p110, p100); // bottom (normal -Z)
        AddQuad(p001, p101, p111, p011); // top
        AddQuad(p000, p100, p101, p001); // front (-Y)
        AddQuad(p100, p110, p111, p101); // right (+X)
        AddQuad(p110, p010, p011, p111); // back (+Y)
        AddQuad(p010, p000, p001, p011); // left (-X)
    }

    /// <summary>Extrudes a plan polygon (counter-clockwise or not) from z0 to z1.</summary>
    public void AddExtrusion(IReadOnlyList<Vec2> outline, double z0, double z1, Mat4? m = null)
    {
        if (outline.Count < 3 || Math.Abs(z1 - z0) < 1e-9) return;
        var pts = Polygon.SignedArea(outline) < 0 ? outline.Reverse().ToList() : outline.ToList();
        if (z1 < z0) (z0, z1) = (z1, z0);
        WithTransform(m, () => ExtrusionCore(pts, z0, z1, m));
    }

    private void ExtrusionCore(List<Vec2> pts, double z0, double z1, Mat4? m)
    {
        Vec3 P(Vec2 p, double z) => m is { } t ? t.TransformPoint(p.At(z)) : p.At(z);
        AddFace(pts.Select(p => P(p, z1)).ToList());
        AddFace(pts.AsEnumerable().Reverse().Select(p => P(p, z0)).ToList());
        for (int i = 0; i < pts.Count; i++)
        {
            var a = pts[i]; var b = pts[(i + 1) % pts.Count];
            AddQuad(P(a, z0), P(b, z0), P(b, z1), P(a, z1));
        }
    }

    /// <summary>A capped cylinder along Z.</summary>
    public void AddCylinder(Vec3 baseCenter, double radius, double height, int segments = 24, Mat4? m = null)
    {
        if (radius <= 0 || height <= 0) return;
        var ring = Enumerable.Range(0, segments)
            .Select(i => new Vec2(baseCenter.X + radius * Math.Cos(2 * Math.PI * i / segments),
                                  baseCenter.Y + radius * Math.Sin(2 * Math.PI * i / segments))).ToList();
        AddExtrusion(ring, baseCenter.Z, baseCenter.Z + height, m);
    }

    /// <summary>A UV sphere, for pendants and globes.</summary>
    public void AddSphere(Vec3 c, double r, int seg = 16, Mat4? m = null) => WithTransform(m, () => SphereCore(c, r, seg, m));

    private void SphereCore(Vec3 c, double r, int seg, Mat4? m)
    {
        Vec3 P(double th, double ph)
        {
            var p = new Vec3(c.X + r * Math.Sin(th) * Math.Cos(ph), c.Y + r * Math.Sin(th) * Math.Sin(ph), c.Z + r * Math.Cos(th));
            return m is { } t ? t.TransformPoint(p) : p;
        }
        int rings = seg / 2;
        for (int i = 0; i < rings; i++)
            for (int j = 0; j < seg; j++)
            {
                double t0 = Math.PI * i / rings, t1 = Math.PI * (i + 1) / rings;
                double p0 = 2 * Math.PI * j / seg, p1 = 2 * Math.PI * (j + 1) / seg;
                if (i == 0) AddFace(new[] { P(t0, p0), P(t1, p0), P(t1, p1) });
                else if (i == rings - 1) AddFace(new[] { P(t0, p0), P(t1, p0), P(t0, p1) });
                else AddQuad(P(t0, p0), P(t1, p0), P(t1, p1), P(t0, p1));
            }
    }

    internal static (Vec3 u, Vec3 v) Basis(Vec3 n)
    {
        // Walls: u runs horizontally and v straight up, so wallpaper and brick stand upright.
        // Floors and roofs: u follows world X, so floor patterns line up across rooms.
        Vec3 u = Math.Abs(n.Z) < 0.9
            ? Vec3.UnitZ.Cross(n).Normalized()
            : (Vec3.UnitX - n * n.X).Normalized();
        var v = n.Cross(u).Normalized();
        return (u, v);
    }
}

/// <summary>Plan-polygon arithmetic.</summary>
public static class Polygon
{
    public readonly record struct Tri(int A, int B, int C);

    public static double SignedArea(IReadOnlyList<Vec2> p)
    {
        double s = 0;
        for (int i = 0; i < p.Count; i++) s += p[i].Cross(p[(i + 1) % p.Count]);
        return s * 0.5;
    }

    public static double Area(IReadOnlyList<Vec2> p) => Math.Abs(SignedArea(p));

    public static double Perimeter(IReadOnlyList<Vec2> p)
    {
        double s = 0;
        for (int i = 0; i < p.Count; i++) s += p[i].DistanceTo(p[(i + 1) % p.Count]);
        return s;
    }

    public static Vec2 Centroid(IReadOnlyList<Vec2> p)
    {
        double a = SignedArea(p);
        if (Math.Abs(a) < 1e-12) return new Vec2(p.Average(q => q.X), p.Average(q => q.Y));
        double cx = 0, cy = 0;
        for (int i = 0; i < p.Count; i++)
        {
            var q0 = p[i]; var q1 = p[(i + 1) % p.Count];
            double c = q0.Cross(q1);
            cx += (q0.X + q1.X) * c; cy += (q0.Y + q1.Y) * c;
        }
        return new Vec2(cx / (6 * a), cy / (6 * a));
    }

    public static bool Contains(IReadOnlyList<Vec2> poly, Vec2 pt)
    {
        bool inside = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            var a = poly[i]; var b = poly[j];
            if ((a.Y > pt.Y) != (b.Y > pt.Y) && pt.X < (b.X - a.X) * (pt.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
        }
        return inside;
    }

    /// <summary>Newell's method: the normal of a 3D loop, robust for slightly non-planar input.</summary>
    public static Vec3 Normal(IReadOnlyList<Vec3> loop)
    {
        double x = 0, y = 0, z = 0;
        for (int i = 0; i < loop.Count; i++)
        {
            var a = loop[i]; var b = loop[(i + 1) % loop.Count];
            x += (a.Y - b.Y) * (a.Z + b.Z);
            y += (a.Z - b.Z) * (a.X + b.X);
            z += (a.X - b.X) * (a.Y + b.Y);
        }
        return new Vec3(x, y, z).Normalized();
    }

    /// <summary>
    /// Ear-clipping triangulation of a simple polygon. Indices refer to the input order and the
    /// triangles keep the input's winding.
    /// </summary>
    public static List<Tri> Triangulate(IReadOnlyList<Vec2> pts) =>
        pts.Count < 3 ? new List<Tri>() : Clip(pts, Enumerable.Range(0, pts.Count).ToList(), SignedArea(pts) > 0);

    /// <summary>
    /// Triangulates a polygon with holes. Indices run over the outline's points and then each
    /// hole's in turn. Each hole is joined to the outline by a cut to a corner it can see, and the
    /// resulting single loop is ear-clipped; triangles keep the outline's winding, whichever way the
    /// holes run.
    /// </summary>
    public static List<Tri> Triangulate(IReadOnlyList<Vec2> outer, IReadOnlyList<IReadOnlyList<Vec2>> holes)
    {
        if (holes.Count == 0) return Triangulate(outer);
        var pts = outer.Concat(holes.SelectMany(h => h)).ToList();
        bool ccw = SignedArea(outer) > 0;
        var loop = Enumerable.Range(0, outer.Count).ToList();
        var rings = new List<List<int>>();
        int first = outer.Count;
        foreach (var h in holes)
        {
            var r = Enumerable.Range(first, h.Count).ToList();
            first += h.Count;
            if (h.Count < 3) continue;
            // a hole runs the other way to the outline
            if ((SignedArea(h) > 0) == ccw) r.Reverse();
            rings.Add(r);
        }
        // the hole reaching furthest right first, so later cuts do not cross earlier ones
        foreach (var r in rings.OrderByDescending(r => r.Max(i => pts[i].X)).ToList())
        {
            int mAt = 0;
            for (int i = 1; i < r.Count; i++) if (pts[r[i]].X > pts[r[mAt]].X) mAt = i;
            var m = pts[r[mAt]];
            var others = rings.Where(o => o != r).ToList();
            int best = -1; double bestD = double.MaxValue;
            for (int k = 0; k < loop.Count; k++)
            {
                var q = pts[loop[k]];
                double d = q.DistanceTo(m);
                if (d >= bestD || d < 1e-12) continue;
                if (Crosses(pts, loop, m, q) || others.Any(o => Crosses(pts, o, m, q)) || Crosses(pts, r, m, q)) continue;
                // the cut must leave the corner into the inside of the loop
                var prev = pts[loop[(k - 1 + loop.Count) % loop.Count]]; var next = pts[loop[(k + 1) % loop.Count]];
                if (!Inside(prev, q, next, m, ccw)) continue;
                best = k; bestD = d;
            }
            if (best < 0) continue; // no corner in sight: leave the hole out rather than fail
            var splice = new List<int> { loop[best] };
            for (int i = 0; i <= r.Count; i++) splice.Add(r[(mAt + i) % r.Count]);
            splice.Add(loop[best]);
            loop.InsertRange(best + 1, splice.Skip(1));
            rings.Remove(r);
        }
        return Clip(pts, loop, ccw);
    }

    /// <summary>Whether direction <paramref name="to"/> from corner <paramref name="b"/> points into the polygon there.</summary>
    private static bool Inside(Vec2 a, Vec2 b, Vec2 c, Vec2 to, bool ccw)
    {
        double s = ccw ? 1 : -1;
        bool convex = s * (b - a).Cross(c - b) > 0;
        double l = s * (b - a).Cross(to - b), r = s * (c - b).Cross(to - b);
        return convex ? l > 0 && r > 0 : !(l <= 0 && r <= 0);
    }

    /// <summary>Whether segment pq properly crosses an edge of the ring (touching at an end does not count).</summary>
    private static bool Crosses(List<Vec2> pts, List<int> ring, Vec2 p, Vec2 q)
    {
        for (int i = 0; i < ring.Count; i++)
        {
            var a = pts[ring[i]]; var b = pts[ring[(i + 1) % ring.Count]];
            if (a.DistanceTo(p) < 1e-12 || a.DistanceTo(q) < 1e-12 || b.DistanceTo(p) < 1e-12 || b.DistanceTo(q) < 1e-12) continue;
            double d1 = (q - p).Cross(a - p), d2 = (q - p).Cross(b - p), d3 = (b - a).Cross(p - a), d4 = (b - a).Cross(q - a);
            if ((d1 > 0) != (d2 > 0) && (d3 > 0) != (d4 > 0) && Math.Abs(d1) > 1e-14 && Math.Abs(d2) > 1e-14) return true;
        }
        return false;
    }

    private static List<Tri> Clip(IReadOnlyList<Vec2> pts, List<int> idx, bool ccw)
    {
        var result = new List<Tri>();
        int n = idx.Count;
        if (n < 3) return result;
        int guard = 0;
        while (idx.Count > 3 && guard++ < n * n)
        {
            bool clipped = false;
            for (int i = 0; i < idx.Count; i++)
            {
                int ia = idx[(i + idx.Count - 1) % idx.Count], ib = idx[i], ic = idx[(i + 1) % idx.Count];
                var a = pts[ia]; var b = pts[ib]; var c = pts[ic];
                double cross = (b - a).Cross(c - b);
                if (ccw ? cross <= 1e-14 : cross >= -1e-14) continue; // reflex or degenerate
                bool contains = false;
                foreach (int k in idx)
                {
                    if (k == ia || k == ib || k == ic) continue;
                    var pk = pts[k];
                    // the two ends of a cut to a hole are the same corner twice: not inside
                    if (pk.DistanceTo(a) < 1e-12 || pk.DistanceTo(b) < 1e-12 || pk.DistanceTo(c) < 1e-12) continue;
                    if (PointInTri(pk, a, b, c)) { contains = true; break; }
                }
                if (contains) continue;
                result.Add(new Tri(ia, ib, ic));
                idx.RemoveAt(i);
                clipped = true;
                break;
            }
            if (!clipped)
            {
                // degenerate input (collinear runs): drop the vertex that is most nearly straight
                int worst = 0; double best = double.MaxValue;
                for (int i = 0; i < idx.Count; i++)
                {
                    var a = pts[idx[(i + idx.Count - 1) % idx.Count]]; var b = pts[idx[i]]; var c = pts[idx[(i + 1) % idx.Count]];
                    double cr = Math.Abs((b - a).Cross(c - b));
                    if (cr < best) { best = cr; worst = i; }
                }
                idx.RemoveAt(worst);
            }
        }
        if (idx.Count == 3) result.Add(new Tri(idx[0], idx[1], idx[2]));
        return result;
    }

    private static bool PointInTri(Vec2 p, Vec2 a, Vec2 b, Vec2 c)
    {
        double d1 = (b - a).Cross(p - a), d2 = (c - b).Cross(p - b), d3 = (a - c).Cross(p - c);
        bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
        return !(neg && pos);
    }

    /// <summary>Offsets a counter-clockwise polygon outward by <paramref name="d"/> using mitred corners.</summary>
    public static List<Vec2> Offset(IReadOnlyList<Vec2> poly, double d)
    {
        var p = SignedArea(poly) < 0 ? poly.Reverse().ToList() : poly.ToList();
        int n = p.Count;
        var r = new List<Vec2>(n);
        for (int i = 0; i < n; i++)
        {
            var prev = p[(i + n - 1) % n]; var cur = p[i]; var next = p[(i + 1) % n];
            var n0 = -(cur - prev).Normalized().Perp; // outward for CCW
            var n1 = -(next - cur).Normalized().Perp;
            var bis = (n0 + n1).Normalized();
            double cos = bis.Dot(n1);
            r.Add(cur + bis * (d / Math.Max(cos, 0.2)));
        }
        return r;
    }
}
