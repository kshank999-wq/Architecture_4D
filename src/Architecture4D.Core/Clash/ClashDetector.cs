using Architecture4D.Core.Geometry;
using Architecture4D.Core.Interop;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Clash;

/// <summary>What kind of problem a clash is (CLASH-01).</summary>
public enum ClashKind
{
    /// <summary>Two solids pass into each other further than the tolerance.</summary>
    Hard,
    /// <summary>A utility or stair passes through a wall, floor or roof that has no opening for it.</summary>
    Penetration,
    /// <summary>Nothing touches, but something is closer than it is allowed to be.</summary>
    Clearance,
    /// <summary>The same thing modelled twice in the same place.</summary>
    Duplicate,
}

public enum ClashSeverity { Low, Medium, High }

/// <summary>Something that takes part in a clash check: an element of this model, or a solid from a linked civil drawing.</summary>
public sealed record ClashItem(string Key, string Label, string Discipline, Category? Category, Guid? ElementId, Guid LevelId,
                               IReadOnlyList<Mesh> Meshes, Box3 Bounds, bool Structural)
{
    public bool IsExternal => ElementId == null;
}

/// <summary>One problem found between two items, or one item found twice.</summary>
public sealed record ClashFinding(ClashKind Kind, ClashSeverity Severity, ClashItem A, ClashItem B, double Depth, Vec3 Location, string Description)
{
    /// <summary>Stable across runs: the same two things clashing the same way give the same key.</summary>
    public string Key => string.CompareOrdinal(A.Key, B.Key) <= 0 ? $"{Kind}|{A.Key}|{B.Key}" : $"{Kind}|{B.Key}|{A.Key}";
}

/// <summary>Tolerances and clearances, in feet.</summary>
public sealed class ClashSettings
{
    /// <summary>Solids may run into each other this far before it counts: 1/2".</summary>
    public double Tolerance { get; set; } = 0.5 / 12;
    /// <summary>A hard clash deeper than this is high severity: 2".</summary>
    public double HighDepth { get; set; } = 2.0 / 12;
    /// <summary>The least distance from a linked utility to anything in the building (0 turns it off).</summary>
    public double UtilityClearance { get; set; } = 0.5;
    /// <summary>The clear floor in front of and behind a door that furniture and casework must keep out of (0 turns it off).</summary>
    public double DoorClearance { get; set; } = 3.0;
    /// <summary>Two copies are the same thing if their extents agree this closely: 1/16".</summary>
    public double DuplicateTolerance { get; set; } = 1.0 / 192;
    /// <summary>Include linked civil solids.</summary>
    public bool IncludeCivil { get; set; } = true;
}

/// <summary>
/// Finds clashes between the elements of a model and the solids of its linked civil drawings
/// (CLASH-01): a broad phase on bounding boxes, then an exact test on the triangles of the two
/// solids. A pair counts as a clash only if one solid runs into the other by more than the
/// tolerance, so faces that merely touch (a cabinet against a wall, a stair on its floor) do not.
/// Contacts that are meant to be there are never tested: a door and its wall, walls with the
/// floors, roofs and other walls they join, beams on their bearings.
/// </summary>
public static class ClashDetector
{
    /// <summary>The discipline that owns a category, for the clash matrix and for issue owners.</summary>
    public static string Discipline(Category c, bool structural) => c switch
    {
        Category.Columns or Category.StructuralFraming => "Structure",
        Category.Walls when structural => "Structure",
        Category.Furniture or Category.Casework => "Interiors",
        Category.PlumbingFixtures or Category.LightingFixtures or Category.SpecialtyEquipment => "MEP",
        _ => "Architecture",
    };

    /// <summary>Every element with solid geometry, plus the linked civil solids when <paramref name="civil"/> is given.</summary>
    public static List<ClashItem> Items(Document doc, IEnumerable<(CivilLink link, CivilData data)>? civil = null)
    {
        var items = new List<ClashItem>();
        foreach (var (e, g) in doc.All())
        {
            if (e.Category == Category.Rooms) continue;
            var meshes = g.Meshes.Values.Where(m => !m.IsEmpty).ToList();
            if (meshes.Count == 0) continue;
            var box = Box3.Empty;
            foreach (var m in meshes) box = box.Union(m.Bounds());
            bool structural = e switch { Wall w => w.Structural, Beam => true, _ => e.Category == Category.Columns };
            items.Add(new ClashItem(e.Id.ToString(), Label(e), Discipline(e.Category, structural), e.Category, e.Id, e.LevelId, meshes, box, structural));
        }
        if (civil != null)
            foreach (var (link, data) in civil)
                if (link.Visible) items.AddRange(CivilItems(doc.Project, link, data)); // a link turned off is not checked
        return items;
    }

    /// <summary>A linked drawing's solids (pipes, structures, walls) in model coordinates.</summary>
    public static IEnumerable<ClashItem> CivilItems(Project p, CivilLink link, CivilData data)
    {
        var file = System.IO.Path.GetFileNameWithoutExtension(link.Path);
        for (int i = 0; i < data.Solids.Count; i++)
        {
            var (name, mesh, _) = data.Solids[i];
            if (mesh.IsEmpty) continue;
            var m = new Mesh();
            foreach (var v in mesh.Positions) m.Positions.Add(p.Location.FromSurvey(v) + link.AdditionalOffset);
            m.Indices.AddRange(mesh.Indices);
            yield return new ClashItem($"civil:{link.Id}:{i}:{name}", $"{name} ({file})", "Civil", null, null, Guid.Empty,
                                       new[] { m }, m.Bounds(), false);
        }
    }

    public static string Label(Element e)
    {
        string what = e switch
        {
            FamilyInstance fi => string.IsNullOrEmpty(fi.TypeName) ? fi.Family : $"{fi.Family} {fi.TypeName}",
            _ => e.Category.ToString().TrimEnd('s'),
        };
        if (e.Category == Category.StructuralFraming) what = "Beam";
        if (!string.IsNullOrEmpty(e.Mark)) return $"{what} {e.Mark}";
        if (!string.IsNullOrEmpty(e.Name) && e is not FamilyInstance) return e.Name;
        return $"{what} {e.Id.ToString()[..4]}";
    }

    /// <summary>
    /// Checks the model. With <paramref name="only"/>, checks only pairs that involve those
    /// elements: the check that runs after an edit (CLASH-02).
    /// </summary>
    public static List<ClashFinding> Check(Document doc, IEnumerable<(CivilLink link, CivilData data)>? civil = null,
                                    ClashSettings? settings = null, IEnumerable<Guid>? only = null)
    {
        settings ??= new ClashSettings();
        var items = Items(doc, settings.IncludeCivil ? civil : null);
        return Check(doc.Project, items, settings, only);
    }

    public static List<ClashFinding> Check(Project p, IReadOnlyList<ClashItem> items, ClashSettings settings, IEnumerable<Guid>? only = null)
    {
        var focus = only?.Select(g => g.ToString()).ToHashSet();
        var hosts = p.Elements.OfType<FamilyInstance>().Where(f => f.HostId != null)
                     .ToDictionary(f => f.Id.ToString(), f => f.HostId!.Value.ToString());
        var result = new List<ClashFinding>();
        var solids = new Dictionary<ClashItem, Solid>();
        Solid S(ClashItem i) => solids.TryGetValue(i, out var s) ? s : solids[i] = new Solid(i.Meshes);

        // broad phase: sort by min X and sweep
        var order = items.OrderBy(i => i.Bounds.Min.X).ToList();
        double reach = Math.Max(settings.UtilityClearance, 0) + settings.Tolerance;
        for (int i = 0; i < order.Count; i++)
        {
            var a = order[i];
            for (int j = i + 1; j < order.Count; j++)
            {
                var b = order[j];
                if (b.Bounds.Min.X > a.Bounds.Max.X + reach) break;
                if (focus != null && !focus.Contains(a.Key) && !focus.Contains(b.Key)) continue;
                if (a.IsExternal && b.IsExternal) continue;
                bool civilPair = a.IsExternal || b.IsExternal;
                double pad = civilPair ? reach : settings.DuplicateTolerance;
                if (!a.Bounds.Intersects(b.Bounds, pad)) continue;

                if (Duplicate(a, b, settings) is { } dup) { result.Add(dup); continue; }
                var test = Tested(a, b, hosts);
                if (test == null) continue;

                var (depth, at) = Penetration(S(a), S(b), settings.Tolerance);
                if (depth >= settings.Tolerance)
                {
                    var kind = test.Value;
                    // deep, structural, or a utility in the way: each needs a redesign, not a nudge
                    var sev = kind == ClashKind.Hard && (depth > settings.HighDepth || a.Structural || b.Structural || civilPair) ? ClashSeverity.High : ClashSeverity.Medium;
                    result.Add(new ClashFinding(kind, sev, a, b, depth, at, Describe(kind, a, b, depth)));
                }
                else if (civilPair && settings.UtilityClearance > 0)
                {
                    var (gap, near) = Gap(S(a), S(b), settings.UtilityClearance);
                    if (gap < settings.UtilityClearance)
                        result.Add(new ClashFinding(ClashKind.Clearance, ClashSeverity.Low, a, b, settings.UtilityClearance - gap, near,
                                             $"{(a.IsExternal ? a : b).Label} is {Feet(gap)} from {(a.IsExternal ? b : a).Label}; {Feet(settings.UtilityClearance)} is required"));
                }
            }
        }
        if (settings.DoorClearance > 0) result.AddRange(DoorClearances(p, items, settings, focus));
        return result.OrderByDescending(c => c.Severity).ThenBy(c => c.Kind).ThenByDescending(c => c.Depth).ToList();
    }

    private static string Describe(ClashKind kind, ClashItem a, ClashItem b, double depth) => kind switch
    {
        ClashKind.Penetration => $"{Through(a, b).Label} passes through {Other(a, b).Label} with no opening ({Feet(depth)} in)",
        _ => $"{a.Label} runs {Feet(depth)} into {b.Label}",
    };

    private static ClashItem Through(ClashItem a, ClashItem b) => a.IsExternal || a.Category == Category.Stairs ? a : b;
    private static ClashItem Other(ClashItem a, ClashItem b) => Through(a, b) == a ? b : a;

    public static string Feet(double ft)
    {
        double inches = ft * 12;
        if (inches < 12) return $"{inches:0.#}\"";
        int whole = (int)Math.Floor(ft);
        return $"{whole}'-{(ft - whole) * 12:0.#}\"";
    }

    private static readonly HashSet<Category> Envelope = new()
    {
        Category.Walls, Category.Floors, Category.Roofs, Category.Ceilings, Category.Columns, Category.StructuralFraming,
    };
    private static readonly HashSet<Category> Contents = new()
    {
        Category.Furniture, Category.Casework, Category.PlumbingFixtures, Category.LightingFixtures,
        Category.SpecialtyEquipment, Category.GenericModels,
    };

    /// <summary>
    /// The clash matrix: whether a pair is tested at all, and what a clash between them is called.
    /// Null means the two are meant to touch.
    /// </summary>
    private static ClashKind? Tested(ClashItem a, ClashItem b, Dictionary<string, string> hosts)
    {
        if (hosts.TryGetValue(a.Key, out var ha) && ha == b.Key) return null;
        if (hosts.TryGetValue(b.Key, out var hb) && hb == a.Key) return null;
        if (a.IsExternal || b.IsExternal)
        {
            var c = (a.IsExternal ? b : a).Category!.Value;
            return c is Category.Walls or Category.Floors or Category.Roofs or Category.Ceilings ? ClashKind.Penetration : ClashKind.Hard;
        }
        var x = a.Category!.Value; var y = b.Category!.Value;
        bool Is(Category p, Category q) => (x == p && y == q) || (x == q && y == p);
        bool Either(Func<Category, bool> f1, Func<Category, bool> f2) => (f1(x) && f2(y)) || (f1(y) && f2(x));

        // the shell joins and bears on itself
        if (Envelope.Contains(x) && Envelope.Contains(y)) return null;
        // a stair through a floor needs an opening in it; against a wall it must not run in
        if (Is(Category.Stairs, Category.Floors)) return ClashKind.Penetration;
        if (Either(c => c == Category.Stairs, c => c is Category.Walls or Category.Columns or Category.StructuralFraming or Category.Doors or Category.Windows)) return ClashKind.Hard;
        // doors and windows in the wrong wall, or into each other or into a column
        bool opening(Category c) => c is Category.Doors or Category.Windows;
        if (Either(opening, c => c is Category.Walls or Category.Columns or Category.StructuralFraming or Category.Doors or Category.Windows)) return ClashKind.Hard;
        // contents sit on floors and stand against walls; they must not run into them, doors, windows or each other's fixtures
        if (Either(c => Contents.Contains(c), c => c is Category.Walls or Category.Columns or Category.StructuralFraming or Category.Doors or Category.Windows or Category.Stairs or Category.Railings)) return ClashKind.Hard;
        if (Is(Category.Casework, Category.Casework) || Is(Category.Casework, Category.PlumbingFixtures) || Is(Category.PlumbingFixtures, Category.PlumbingFixtures)) return ClashKind.Hard;
        if (Either(c => c == Category.Railings, c => c is Category.Doors or Category.Windows)) return ClashKind.Hard;
        return null;
    }

    private static ClashFinding? Duplicate(ClashItem a, ClashItem b, ClashSettings s)
    {
        if (a.IsExternal || b.IsExternal || a.Category != b.Category) return null;
        double t = s.DuplicateTolerance;
        bool Same(Vec3 u, Vec3 v) => Math.Abs(u.X - v.X) <= t && Math.Abs(u.Y - v.Y) <= t && Math.Abs(u.Z - v.Z) <= t;
        if (!Same(a.Bounds.Min, b.Bounds.Min) || !Same(a.Bounds.Max, b.Bounds.Max)) return null;
        int ta = a.Meshes.Sum(m => m.TriangleCount), tb = b.Meshes.Sum(m => m.TriangleCount);
        if (ta != tb) return null;
        var size = a.Bounds.Size;
        return new ClashFinding(ClashKind.Duplicate, ClashSeverity.Medium, a, b, Math.Min(size.X, Math.Min(size.Y, size.Z)), a.Bounds.Center,
                         $"{b.Label} is a copy of {a.Label} in the same place");
    }

    // ----------------------------------------------------------------------- door clearance
    /// <summary>
    /// Furniture and casework standing in the clear floor on either side of a door (an
    /// accessibility and egress clearance). Measured in the door's wall: the zone is as wide as
    /// the door and <see cref="ClashSettings.DoorClearance"/> deep.
    /// </summary>
    private static IEnumerable<ClashFinding> DoorClearances(Project p, IReadOnlyList<ClashItem> items, ClashSettings s, HashSet<string>? focus)
    {
        var byKey = items.Where(i => !i.IsExternal).ToDictionary(i => i.Key);
        var contents = items.Where(i => i.Category is Category.Furniture or Category.Casework or Category.PlumbingFixtures or Category.SpecialtyEquipment).ToList();
        if (contents.Count == 0) yield break;
        foreach (var door in p.Elements.OfType<FamilyInstance>().Where(f => f.Category == Category.Doors && f.HostId != null))
        {
            if (!byKey.TryGetValue(door.Id.ToString(), out var di)) continue;
            var wall = p.Find<Wall>(door.HostId!.Value);
            if (wall == null || wall.Length < 1e-9) continue;
            var d = wall.Direction; var n = d.Perp; var o = wall.Start;
            (double u, double v) Frame(Vec3 q) { var r = q.XY - o; return (r.Dot(d), r.Dot(n)); }
            double u0 = double.MaxValue, u1 = double.MinValue, v0 = double.MaxValue, v1 = double.MinValue, z0 = double.MaxValue;
            foreach (var m in di.Meshes)
                foreach (var q in m.Positions)
                {
                    var (u, v) = Frame(q);
                    u0 = Math.Min(u0, u); u1 = Math.Max(u1, u); v0 = Math.Min(v0, v); v1 = Math.Max(v1, v); z0 = Math.Min(z0, q.Z);
                }
            double z1 = z0 + 80.0 / 12;
            foreach (var c in contents)
            {
                if (focus != null && !focus.Contains(c.Key) && !focus.Contains(di.Key)) continue;
                if (c.Bounds.Min.Z >= z1 || c.Bounds.Max.Z <= z0) continue; // wall cabinets above the head are clear
                double cu0 = double.MaxValue, cu1 = double.MinValue, cv0 = double.MaxValue, cv1 = double.MinValue, cz0 = double.MaxValue;
                foreach (var m in c.Meshes)
                    foreach (var q in m.Positions)
                    {
                        var (u, v) = Frame(q);
                        cu0 = Math.Min(cu0, u); cu1 = Math.Max(cu1, u); cv0 = Math.Min(cv0, v); cv1 = Math.Max(cv1, v); cz0 = Math.Min(cz0, q.Z);
                    }
                if (cz0 >= z1) continue;
                double across = Math.Min(u1, cu1) - Math.Max(u0, cu0);
                if (across < s.Tolerance) continue;
                // into the zone on the far side (+v) or the near side (-v)
                double into = Math.Max(Math.Min(v1 + s.DoorClearance, cv1) - Math.Max(v1, cv0),
                                       Math.Min(v0, cv1) - Math.Max(v0 - s.DoorClearance, cv0));
                if (into < s.Tolerance) continue;
                double um = (Math.Max(u0, cu0) + Math.Min(u1, cu1)) / 2;
                bool far = cv1 > v1;
                var at2 = o + d * um + n * (far ? v1 + s.DoorClearance / 2 : v0 - s.DoorClearance / 2);
                yield return new ClashFinding(ClashKind.Clearance, ClashSeverity.Low, di, c, into, at2.At(z0),
                                       $"{c.Label} stands {Feet(into)} into the clear floor at {di.Label}");
            }
        }
    }

    // ----------------------------------------------------------------------- exact tests
    /// <summary>
    /// How far one solid runs into the other: the greatest distance from a point of one that lies
    /// inside the other to the other's surface. The points tried are each solid's corners and the
    /// pieces of its edges between the places they cross the other's faces.
    /// </summary>
    public static (double depth, Vec3 at) Penetration(Solid a, Solid b, double tolerance)
    {
        var overlap = Overlap(a.Bounds, b.Bounds);
        if (overlap == null) return (0, default);
        var (d1, p1) = Into(a, b, overlap.Value);
        if (d1 > tolerance * 4) return (d1, p1); // clearly in; no need to look the other way
        var (d2, p2) = Into(b, a, overlap.Value);
        return d2 > d1 ? (d2, p2) : (d1, p1);
    }

    private static Box3? Overlap(Box3 a, Box3 b)
    {
        var min = new Vec3(Math.Max(a.Min.X, b.Min.X), Math.Max(a.Min.Y, b.Min.Y), Math.Max(a.Min.Z, b.Min.Z));
        var max = new Vec3(Math.Min(a.Max.X, b.Max.X), Math.Min(a.Max.Y, b.Max.Y), Math.Min(a.Max.Z, b.Max.Z));
        if (min.X > max.X + 1e-9 || min.Y > max.Y + 1e-9 || min.Z > max.Z + 1e-9) return null;
        return new Box3(min, max);
    }

    /// <summary>The deepest point of <paramref name="a"/> inside <paramref name="b"/>.</summary>
    private static (double depth, Vec3 at) Into(Solid a, Solid b, Box3 overlap)
    {
        const double e = 1e-6;
        var region = new Box3(overlap.Min - new Vec3(e, e, e), overlap.Max + new Vec3(e, e, e));
        var tris = b.TrianglesIn(region);
        double best = 0; Vec3 at = default;
        void Try(Vec3 q)
        {
            if (!Inside(region, q)) return;
            if (!b.Contains(q)) return;
            double d = b.Distance(q);
            if (d > best) { best = d; at = q; }
        }
        foreach (var q in a.Points) Try(q);
        var ts = new List<double>();
        foreach (var (i, j) in a.Edges)
        {
            var p0 = a.P[i]; var p1 = a.P[j];
            if (tris.Count == 0 || !SegmentTouches(region, p0, p1)) continue;
            ts.Clear(); ts.Add(0); ts.Add(1);
            var dir = p1 - p0;
            foreach (var t in tris)
                if (SegmentTriangle(p0, dir, b.P[b.I[t]], b.P[b.I[t + 1]], b.P[b.I[t + 2]]) is { } s) ts.Add(s);
            if (ts.Count == 2) continue;
            ts.Sort();
            for (int k = 0; k + 1 < ts.Count; k++)
                if (ts[k + 1] - ts[k] > 1e-9) Try(p0 + dir * ((ts[k] + ts[k + 1]) / 2));
        }
        return (best, at);
    }

    /// <summary>The least distance between the surfaces of two solids, looked for only up to <paramref name="limit"/>.</summary>
    public static (double gap, Vec3 at) Gap(Solid a, Solid b, double limit)
    {
        double best = double.MaxValue; Vec3 at = default;
        void Side(Solid x, Solid y)
        {
            var box = new Box3(y.Bounds.Min - new Vec3(limit, limit, limit), y.Bounds.Max + new Vec3(limit, limit, limit));
            foreach (var q in x.SamplePoints())
            {
                if (!Inside(box, q)) continue;
                double d = y.Distance(q, Math.Min(best, limit));
                if (d < best) { best = d; at = q; }
            }
        }
        Side(a, b); Side(b, a);
        return (best, at);
    }

    private static bool Inside(Box3 b, Vec3 q) =>
        q.X >= b.Min.X && q.X <= b.Max.X && q.Y >= b.Min.Y && q.Y <= b.Max.Y && q.Z >= b.Min.Z && q.Z <= b.Max.Z;

    private static bool SegmentTouches(Box3 b, Vec3 p, Vec3 q) =>
        Math.Max(p.X, q.X) >= b.Min.X && Math.Min(p.X, q.X) <= b.Max.X &&
        Math.Max(p.Y, q.Y) >= b.Min.Y && Math.Min(p.Y, q.Y) <= b.Max.Y &&
        Math.Max(p.Z, q.Z) >= b.Min.Z && Math.Min(p.Z, q.Z) <= b.Max.Z;

    /// <summary>Where on p + t·dir (0 ≤ t ≤ 1) the segment crosses the triangle, if it does (Möller–Trumbore).</summary>
    private static double? SegmentTriangle(Vec3 p, Vec3 dir, Vec3 a, Vec3 b, Vec3 c)
    {
        var e1 = b - a; var e2 = c - a;
        var h = dir.Cross(e2);
        double det = e1.Dot(h);
        if (Math.Abs(det) < 1e-12) return null; // parallel: touching faces are not a crossing
        double f = 1 / det;
        var s = p - a;
        double u = f * s.Dot(h);
        if (u < -1e-9 || u > 1 + 1e-9) return null;
        var q = s.Cross(e1);
        double v = f * dir.Dot(q);
        if (v < -1e-9 || u + v > 1 + 1e-9) return null;
        double t = f * e2.Dot(q);
        return t >= 0 && t <= 1 ? t : null;
    }

    /// <summary>
    /// The triangles of an element as closed shells. A point is inside the solid if it is inside
    /// any shell; each shell answers by counting the faces a ray crosses, three rays voting so a
    /// ray that grazes an edge cannot decide alone.
    /// </summary>
    public sealed class Solid
    {
        public readonly List<Vec3> P = new();
        public readonly List<int> I = new();
        public readonly List<(int, int)> Edges = new();
        public readonly List<Vec3> Points = new();
        public Box3 Bounds = Box3.Empty;
        private readonly List<(Box3 box, List<int> tris)> _shells = new();

        public Solid(IEnumerable<Mesh> meshes)
        {
            // weld coincident corners so faces built separately still share edges
            var weld = new Dictionary<(long, long, long), int>();
            int Weld(Vec3 v)
            {
                var k = ((long)Math.Round(v.X * 1e5), (long)Math.Round(v.Y * 1e5), (long)Math.Round(v.Z * 1e5));
                if (!weld.TryGetValue(k, out var i)) { i = P.Count; P.Add(v); weld[k] = i; Bounds = Bounds.Include(v); }
                return i;
            }
            foreach (var m in meshes)
                for (int t = 0; t + 2 < m.Indices.Count; t += 3)
                {
                    int a = Weld(m.Positions[m.Indices[t]]), b = Weld(m.Positions[m.Indices[t + 1]]), c = Weld(m.Positions[m.Indices[t + 2]]);
                    if (a == b || b == c || a == c) continue;
                    I.Add(a); I.Add(b); I.Add(c);
                }
            Points.AddRange(P);
            var seen = new HashSet<(int, int)>();
            for (int t = 0; t < I.Count; t += 3)
                for (int k = 0; k < 3; k++)
                {
                    int u = I[t + k], v = I[t + (k + 1) % 3];
                    var e = u < v ? (u, v) : (v, u);
                    if (seen.Add(e)) Edges.Add(e);
                }

            // shells: triangles joined through shared corners
            var parent = Enumerable.Range(0, P.Count).ToArray();
            int Find(int x) { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; }
            for (int t = 0; t < I.Count; t += 3)
            {
                int r = Find(I[t]);
                parent[Find(I[t + 1])] = r; parent[Find(I[t + 2])] = Find(I[t]);
            }
            var groups = new Dictionary<int, (Box3 box, List<int> tris)>();
            for (int t = 0; t < I.Count; t += 3)
            {
                int r = Find(I[t]);
                if (!groups.TryGetValue(r, out var g)) g = (Box3.Empty, new List<int>());
                g.box = g.box.Include(P[I[t]]).Include(P[I[t + 1]]).Include(P[I[t + 2]]);
                g.tris.Add(t);
                groups[r] = g;
            }
            _shells.AddRange(groups.Values);
        }

        public List<int> TrianglesIn(Box3 region)
        {
            var list = new List<int>();
            foreach (var (box, tris) in _shells)
            {
                if (!box.Intersects(region)) continue;
                foreach (var t in tris)
                {
                    var a = P[I[t]]; var b = P[I[t + 1]]; var c = P[I[t + 2]];
                    if (Math.Max(a.X, Math.Max(b.X, c.X)) < region.Min.X || Math.Min(a.X, Math.Min(b.X, c.X)) > region.Max.X) continue;
                    if (Math.Max(a.Y, Math.Max(b.Y, c.Y)) < region.Min.Y || Math.Min(a.Y, Math.Min(b.Y, c.Y)) > region.Max.Y) continue;
                    if (Math.Max(a.Z, Math.Max(b.Z, c.Z)) < region.Min.Z || Math.Min(a.Z, Math.Min(b.Z, c.Z)) > region.Max.Z) continue;
                    list.Add(t);
                }
            }
            return list;
        }

        private static readonly Vec3[] Rays =
        {
            new Vec3(0.5773, 0.5774, 0.5774).Normalized(),
            new Vec3(-0.6123, 0.3536, 0.7071).Normalized(),
            new Vec3(0.2588, -0.9659, 0.0131).Normalized(),
        };

        public bool Contains(Vec3 q)
        {
            foreach (var (box, tris) in _shells)
            {
                if (q.X < box.Min.X || q.X > box.Max.X || q.Y < box.Min.Y || q.Y > box.Max.Y || q.Z < box.Min.Z || q.Z > box.Max.Z) continue;
                int votes = 0;
                foreach (var dir in Rays)
                {
                    int hits = 0;
                    foreach (var t in tris)
                        if (RayHits(q, dir, P[I[t]], P[I[t + 1]], P[I[t + 2]])) hits++;
                    if ((hits & 1) == 1) votes++;
                }
                if (votes >= 2) return true;
            }
            return false;
        }

        private static bool RayHits(Vec3 o, Vec3 dir, Vec3 a, Vec3 b, Vec3 c)
        {
            var e1 = b - a; var e2 = c - a;
            var h = dir.Cross(e2);
            double det = e1.Dot(h);
            if (Math.Abs(det) < 1e-14) return false;
            double f = 1 / det;
            var s = o - a;
            double u = f * s.Dot(h);
            if (u < 0 || u > 1) return false;
            var q = s.Cross(e1);
            double v = f * dir.Dot(q);
            if (v < 0 || u + v > 1) return false;
            return f * e2.Dot(q) > 1e-9;
        }

        /// <summary>Distance from <paramref name="q"/> to the nearest face, giving up past <paramref name="limit"/>.</summary>
        public double Distance(Vec3 q, double limit = double.MaxValue)
        {
            double best = limit;
            foreach (var (box, tris) in _shells)
            {
                double dx = Math.Max(0, Math.Max(box.Min.X - q.X, q.X - box.Max.X));
                double dy = Math.Max(0, Math.Max(box.Min.Y - q.Y, q.Y - box.Max.Y));
                double dz = Math.Max(0, Math.Max(box.Min.Z - q.Z, q.Z - box.Max.Z));
                if (Math.Sqrt(dx * dx + dy * dy + dz * dz) >= best) continue;
                foreach (var t in tris)
                {
                    double d = PointTriangle(q, P[I[t]], P[I[t + 1]], P[I[t + 2]]);
                    if (d < best) best = d;
                }
            }
            return best;
        }

        /// <summary>Corners, edge midpoints and face centres: enough to find a near miss between two solids.</summary>
        public IEnumerable<Vec3> SamplePoints()
        {
            foreach (var q in P) yield return q;
            foreach (var (i, j) in Edges)
            {
                var len = (P[j] - P[i]).Length;
                int n = Math.Clamp((int)(len / 0.5), 1, 40);
                for (int k = 1; k < n; k++) yield return P[i] + (P[j] - P[i]) * ((double)k / n);
                if (n == 1) yield return (P[i] + P[j]) * 0.5;
            }
            for (int t = 0; t < I.Count; t += 3) yield return (P[I[t]] + P[I[t + 1]] + P[I[t + 2]]) / 3;
        }

        private static double PointTriangle(Vec3 p, Vec3 a, Vec3 b, Vec3 c)
        {
            // Ericson, Real-Time Collision Detection 5.1.5
            var ab = b - a; var ac = c - a; var ap = p - a;
            double d1 = ab.Dot(ap), d2 = ac.Dot(ap);
            if (d1 <= 0 && d2 <= 0) return (p - a).Length;
            var bp = p - b;
            double d3 = ab.Dot(bp), d4 = ac.Dot(bp);
            if (d3 >= 0 && d4 <= d3) return (p - b).Length;
            double vc = d1 * d4 - d3 * d2;
            if (vc <= 0 && d1 >= 0 && d3 <= 0) return (p - (a + ab * (d1 / (d1 - d3)))).Length;
            var cp = p - c;
            double d5 = ab.Dot(cp), d6 = ac.Dot(cp);
            if (d6 >= 0 && d5 <= d6) return (p - c).Length;
            double vb = d5 * d2 - d1 * d6;
            if (vb <= 0 && d2 >= 0 && d6 <= 0) return (p - (a + ac * (d2 / (d2 - d6)))).Length;
            double va = d3 * d6 - d5 * d4;
            if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0)
                return (p - (b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6))))).Length;
            double denom = 1 / (va + vb + vc);
            return (p - (a + ab * (vb * denom) + ac * (vc * denom))).Length;
        }
    }
}
