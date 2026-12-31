using Architecture4D.Core.Geometry;

namespace Architecture4D.Core.Model;

/// <summary>
/// Finds the space a point is in from the walls around it (ROOM-02), the way a room is placed by
/// clicking inside it. The drawn lines of the level's walls are split where they meet or cross
/// into a planar graph, dead ends are pruned, the smallest enclosed face around the point is
/// traced, and each edge is moved in to its wall's face. Bounded rooms keep the point they were
/// placed with and are found again whenever walls change (<see cref="Refresh"/>).
/// </summary>
public static class RoomFinder
{
    private const double Tol = 1.0 / 48; // a quarter inch, as wall joins use

    /// <summary>The room boundary around <paramref name="at"/> (counter-clockwise, on wall faces), or null if it is not enclosed.</summary>
    public static List<Vec2>? Find(Project p, Guid levelId, Vec2 at)
    {
        var walls = p.Elements.OfType<Wall>().Where(w => w.LevelId == levelId && w.Length > Tol).ToList();
        if (walls.Count < 2) return null;
        var g = Graph.Build(p, walls);
        g.Prune();
        var face = g.Faces()
            .Where(f => f.area > 0 && Polygon.Contains(f.pts.Select(x => x.pt).ToList(), at))
            .OrderBy(f => f.area)
            .Select(f => f.pts)
            .FirstOrDefault();
        if (face == null) return null;
        var outline = Inset(p, face);
        if (outline == null || outline.Count < 3 || Polygon.SignedArea(outline) <= 1e-6 || !Polygon.Contains(outline, at)) return null;
        return outline;
    }

    /// <summary>
    /// The outline of the building on a level at the exterior faces of its walls (counter-clockwise),
    /// for a roof or a slab that follows the walls; the largest if the walls make several buildings.
    /// Null if the walls do not close.
    /// </summary>
    public static List<Vec2>? Outline(Project p, Guid levelId)
    {
        var walls = p.Elements.OfType<Wall>().Where(w => w.LevelId == levelId && w.Length > Tol).ToList();
        if (walls.Count < 3) return null;
        var g = Graph.Build(p, walls);
        g.Prune();
        // the outside of each closed group of walls is traced clockwise, with the outdoors on its left
        var outer = g.Faces().Where(f => f.area < 0).OrderBy(f => f.area).Select(f => f.pts).FirstOrDefault();
        if (outer == null) return null;
        var outline = Inset(p, outer);
        if (outline == null || outline.Count < 3) return null;
        outline.Reverse();
        return Polygon.SignedArea(outline) > 0 ? outline : null;
    }

    /// <summary>
    /// Places a room bounded by the walls around <paramref name="at"/>. Refuses a point no walls
    /// enclose and a space that already has a room. Call inside <see cref="Document.Edit"/>.
    /// </summary>
    public static Room Place(Project p, Guid levelId, Vec2 at, string name = "Room")
    {
        var outline = Find(p, levelId, at)
            ?? throw new ArgumentException("no walls enclose that point: close the walls, or draw the room with ROOMRECT");
        var there = p.Elements.OfType<Room>().FirstOrDefault(r => r.LevelId == levelId && r.Boundary.Count >= 3
                                                                  && (Polygon.Contains(r.Boundary, at) || Polygon.Contains(outline, Polygon.Centroid(r.Boundary))));
        if (there != null) throw new ArgumentException($"there is already a room here ({$"{there.Mark} {there.Name}".Trim()})");
        var room = new Room { Name = name, LevelId = levelId, Boundary = outline, Bounded = true, Seed = at };
        room.Mark = Editing.Modify.NextRoomNumber(p, levelId);
        p.Elements.Add(room);
        return room;
    }

    /// <summary>
    /// A bounded room in every enclosed space on a level that has none yet (smaller than
    /// <paramref name="minArea"/> square feet is left out: chases and wall cavities).
    /// </summary>
    public static List<Room> PlaceAll(Project p, Guid levelId, double minArea = 4)
    {
        var placed = new List<Room>();
        var walls = p.Elements.OfType<Wall>().Where(w => w.LevelId == levelId && w.Length > Tol).ToList();
        if (walls.Count < 2) return placed;
        var g = Graph.Build(p, walls);
        g.Prune();
        foreach (var (face, area) in g.Faces().Where(f => f.area > 0).OrderByDescending(f => f.pts.Min(x => x.pt.Y)).ThenBy(f => f.pts.Min(x => x.pt.X)))
        {
            var outline = Inset(p, face);
            if (outline == null || outline.Count < 3 || Polygon.SignedArea(outline) < minArea) continue;
            var seed = Polygon.Centroid(outline);
            if (!Polygon.Contains(outline, seed))
            {
                var tris = Polygon.Triangulate(outline);
                if (tris.Count == 0) continue;
                var big = tris.OrderByDescending(t => Math.Abs((outline[t.B] - outline[t.A]).Cross(outline[t.C] - outline[t.A]))).First();
                seed = (outline[big.A] + outline[big.B] + outline[big.C]) / 3;
            }
            if (p.Elements.OfType<Room>().Any(r => r.LevelId == levelId && r.Boundary.Count >= 3
                                                && (Polygon.Contains(r.Boundary, seed) || Polygon.Contains(outline, Polygon.Centroid(r.Boundary)))))
                continue;
            if (Find(p, levelId, seed) is not { } again || Math.Abs(Polygon.Area(again) - Polygon.Area(outline)) > 1e-6) continue;
            placed.Add(Place(p, levelId, seed));
        }
        return placed;
    }

    /// <summary>
    /// Finds every bounded room again from its placement point. A room whose walls no longer enclose
    /// it keeps its last boundary (and its geometry says so). Returns the rooms that changed.
    /// </summary>
    public static List<Room> Refresh(Project p)
    {
        var changed = new List<Room>();
        foreach (var room in p.Elements.OfType<Room>().Where(r => r.Bounded).ToList())
        {
            // a room drawn by hand and then set to Bounded starts from its middle
            if (room.Seed == null && room.Boundary.Count >= 3 && Polygon.Contains(room.Boundary, Polygon.Centroid(room.Boundary)))
                room.Seed = Polygon.Centroid(room.Boundary);
            if (room.Seed == null) continue;
            var found = Find(p, room.LevelId, room.Seed!.Value);
            if (found == null || Same(found, room.Boundary)) continue;
            room.Boundary = found;
            changed.Add(room);
        }
        return changed;
    }

    private static bool Same(List<Vec2> a, List<Vec2> b) =>
        a.Count == b.Count && a.Zip(b).All(x => x.First.DistanceTo(x.Second) < 1e-6);

    // ------------------------------------------------------------------ faces to wall faces
    /// <summary>Moves each edge of a face (interior on its left) in to the face of its wall.</summary>
    private static List<Vec2>? Inset(Project p, List<(Vec2 pt, Wall? wall)> face)
    {
        int n = face.Count;
        var lines = new List<(Vec2 a, Vec2 d)>();
        for (int i = 0; i < n; i++)
        {
            var (a, w) = face[i];
            var b = face[(i + 1) % n].pt;
            var d = (b - a).Normalized();
            var left = d.Perp;
            double off = 0;
            if (w != null)
            {
                double ext = w.ExteriorFaceOffset(p), t = w.Thickness(p);
                off = left.Dot(w.ExteriorNormal) > 0 ? ext : t - ext;
            }
            lines.Add((a + left * off, d));
        }
        var pts = new List<Vec2>();
        for (int i = 0; i < n; i++)
        {
            var (pa, pd) = lines[(i - 1 + n) % n];
            var (na, nd) = lines[i];
            double cross = pd.Cross(nd);
            if (Math.Abs(cross) < 1e-9)
            {
                // straight on: the same face carries on, or steps where the wall thickness changes
                var corner = face[i].pt;
                var e1 = pa + pd * (corner - pa).Dot(pd);
                var s2 = na + nd * (corner - na).Dot(nd);
                if (e1.DistanceTo(s2) > 1e-6) { pts.Add(e1); pts.Add(s2); }
                continue;
            }
            double s = (na - pa).Cross(nd) / cross;
            pts.Add(pa + pd * s);
        }
        // drop points left in line by a run of walls of the same thickness
        var clean = new List<Vec2>();
        for (int i = 0; i < pts.Count; i++)
        {
            var prev = pts[(i - 1 + pts.Count) % pts.Count];
            var cur = pts[i];
            var next = pts[(i + 1) % pts.Count];
            if (cur.DistanceTo(prev) < 1e-6) continue;
            if (Math.Abs((cur - prev).Cross(next - cur)) < 1e-9 * Math.Max(1, (cur - prev).Length * (next - cur).Length)
                && (cur - prev).Dot(next - cur) > 0) continue;
            clean.Add(cur);
        }
        return clean;
    }

    // ------------------------------------------------------------------ planar graph
    private sealed class Graph
    {
        private readonly List<Vec2> _nodes = new();
        /// <summary>Undirected edges with the wall each lies along (null for a connector).</summary>
        private readonly Dictionary<(int, int), Wall?> _edges = new();

        private int Node(Vec2 v)
        {
            for (int i = 0; i < _nodes.Count; i++) if (_nodes[i].DistanceTo(v) < Tol) return i;
            _nodes.Add(v);
            return _nodes.Count - 1;
        }

        private void Edge(int a, int b, Wall? w)
        {
            if (a == b) return;
            var k = a < b ? (a, b) : (b, a);
            if (!_edges.ContainsKey(k) || _edges[k] == null) _edges[k] = w;
        }

        public static Graph Build(Project p, List<Wall> walls)
        {
            var g = new Graph();
            var segs = walls.Select(w => (w, a: w.Start, b: w.End)).ToList();
            // a wall drawn to another's face rather than its line still closes the room: carry the
            // end on to the other wall's line
            var connectors = new List<(Vec2 a, Vec2 b)>();
            foreach (var (w, a, b) in segs)
                foreach (var (end, dir) in new[] { (a, (a - b).Normalized()), (b, (b - a).Normalized()) })
                    foreach (var (o, oa, ob) in segs)
                    {
                        if (o == w) continue;
                        var od = ob - oa;
                        double t = (end - oa).Dot(od) / od.Dot(od);
                        if (t < -1e-9 || t > 1 + 1e-9) continue;
                        var foot = oa + od * t;
                        double dist = end.DistanceTo(foot);
                        if (dist < Tol || dist > o.Thickness(p) + Tol) continue;
                        if ((foot - end).Normalized().Dot(dir) < 0.99) continue; // only straight on
                        connectors.Add((end, foot));
                    }

            // split every segment where anything meets or crosses it
            var all = segs.Select(s => ((Wall?)s.w, s.a, s.b)).Concat(connectors.Select(c => ((Wall?)null, c.a, c.b))).ToList();
            foreach (var (w, a, b) in all)
            {
                var cuts = new List<double> { 0, 1 };
                var d = b - a;
                foreach (var (_, c, e) in all)
                {
                    foreach (var q in new[] { c, e })
                    {
                        double t = (q - a).Dot(d) / d.Dot(d);
                        if (t > 0 && t < 1 && (a + d * t).DistanceTo(q) < Tol) cuts.Add(t);
                    }
                    var f = e - c;
                    double den = d.Cross(f);
                    if (Math.Abs(den) < 1e-12) continue;
                    double s = (c - a).Cross(f) / den, u = (c - a).Cross(d) / den;
                    if (s > 0 && s < 1 && u >= -1e-9 && u <= 1 + 1e-9) cuts.Add(s);
                }
                cuts.Sort();
                for (int i = 1; i < cuts.Count; i++)
                {
                    var p0 = a + d * cuts[i - 1];
                    var p1 = a + d * cuts[i];
                    if (p0.DistanceTo(p1) < Tol) continue;
                    g.Edge(g.Node(p0), g.Node(p1), w);
                }
            }
            return g;
        }

        /// <summary>Removes dead ends (walls that stop in the open) until none are left.</summary>
        public void Prune()
        {
            while (true)
            {
                var degree = new int[_nodes.Count];
                foreach (var (a, b) in _edges.Keys) { degree[a]++; degree[b]++; }
                var dead = _edges.Keys.Where(k => degree[k.Item1] < 2 || degree[k.Item2] < 2).ToList();
                if (dead.Count == 0) return;
                foreach (var k in dead) _edges.Remove(k);
            }
        }

        /// <summary>
        /// Every face of the graph, traced with the face on the left of each edge. Enclosed faces come
        /// out counter-clockwise (positive area); the outside of each piece comes out clockwise.
        /// </summary>
        public List<(List<(Vec2 pt, Wall? wall)> pts, double area)> Faces()
        {
            var outgoing = new Dictionary<int, List<int>>();
            foreach (var (a, b) in _edges.Keys)
            {
                (outgoing.TryGetValue(a, out var la) ? la : outgoing[a] = new()).Add(b);
                (outgoing.TryGetValue(b, out var lb) ? lb : outgoing[b] = new()).Add(a);
            }
            double Angle(int from, int to) { var d = _nodes[to] - _nodes[from]; return Math.Atan2(d.Y, d.X); }
            foreach (var (n, list) in outgoing) list.Sort((x, y) => Angle(n, x).CompareTo(Angle(n, y)));

            var used = new HashSet<(int, int)>();
            var faces = new List<(List<(Vec2, Wall?)>, double)>();
            foreach (var (a, b) in _edges.Keys)
                foreach (var start in new[] { (a, b), (b, a) })
                {
                    if (used.Contains(start)) continue;
                    var loop = new List<(Vec2, Wall?)>();
                    var cur = start;
                    for (int guard = 0; guard < 10000 && used.Add(cur); guard++)
                    {
                        var (u, v) = cur;
                        loop.Add((_nodes[u], _edges[u < v ? (u, v) : (v, u)]));
                        // at v, turn as far right as possible from the way back: the next edge
                        // clockwise of v→u, which keeps the face on the left
                        var around = outgoing[v];
                        int back = around.IndexOf(u);
                        int w = around[(back - 1 + around.Count) % around.Count];
                        cur = (v, w);
                    }
                    if (loop.Count >= 3) faces.Add((loop, Polygon.SignedArea(loop.Select(x => x.Item1).ToList())));
                }
            return faces;
        }
    }
}
