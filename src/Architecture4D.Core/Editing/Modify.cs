using System.Text.Json;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Editing;

/// <summary>A rigid plan transform: rotate about <see cref="Center"/>, then translate (CORE-02).</summary>
public readonly record struct Rigid2(Vec2 Center, double Degrees, Vec2 Offset)
{
    public static Rigid2 Translation(Vec2 d) => new(default, 0, d);
    public static Rigid2 Rotation(Vec2 center, double degrees) => new(center, degrees, default);

    public bool IsTranslation => Math.Abs(Degrees) < 1e-9;
    private double Rad => Degrees * Math.PI / 180;

    public Vec2 ApplyDir(Vec2 v)
    {
        double c = Math.Cos(Rad), s = Math.Sin(Rad);
        return new Vec2(v.X * c - v.Y * s, v.X * s + v.Y * c);
    }

    public Vec2 Apply(Vec2 p) => Center + ApplyDir(p - Center) + Offset;
}

public enum GripKind { End, Corner, Edge, Offset }

/// <summary>
/// A grip on a selected element: an end, an outline corner, an edge midpoint that adds a corner, or
/// an offset grip that slides a whole edge in or out. <see cref="From"/> (and <see cref="To"/> for
/// corners and edges) are the neighbouring points the rubber band runs to while it is dragged.
/// <see cref="Normal"/> is the outward direction of an edge; views draw the offset grip a little way
/// out along it so that it does not sit on the add-corner grip.
/// </summary>
public readonly record struct Grip(GripKind Kind, int Index, Vec2 At, Vec2 From, Vec2? To = null, Vec2 Normal = default);

/// <summary>A reflection across the line through <see cref="A"/> and <see cref="B"/>.</summary>
public readonly record struct Mirror2(Vec2 A, Vec2 B)
{
    private Vec2 U => (B - A).Normalized();
    public Vec2 ApplyDir(Vec2 v) { var u = U; return u * (2 * v.Dot(u)) - v; }
    public Vec2 Apply(Vec2 p) => A + ApplyDir(p - A);
}

/// <summary>A straight piece of linework: a wall line or face, a grid line, a boundary edge.</summary>
public readonly record struct Seg2(Vec2 A, Vec2 B)
{
    public Vec2 Dir => (B - A).Normalized();
    public double Length => A.DistanceTo(B);
    public Vec2 Mid => (A + B) / 2;

    public Vec2 Closest(Vec2 p)
    {
        var d = B - A; double l2 = d.Dot(d);
        if (l2 < 1e-18) return A;
        return A + d * Math.Clamp((p - A).Dot(d) / l2, 0, 1);
    }

    public double DistanceTo(Vec2 p) => Closest(p).DistanceTo(p);

    /// <summary>The point where the two infinite lines cross, or null when they are parallel.</summary>
    public static Vec2? Intersect(Seg2 s, Seg2 t)
    {
        var r = s.B - s.A; var q = t.B - t.A;
        double den = r.Cross(q);
        if (Math.Abs(den) < 1e-12 * Math.Max(1, r.Length * q.Length)) return null;
        return s.A + r * ((t.A - s.A).Cross(q) / den);
    }

    /// <summary>True when the lines are parallel within <paramref name="degrees"/>.</summary>
    public static bool Parallel(Seg2 s, Seg2 t, double degrees = 0.5) =>
        Math.Abs(s.Dir.Cross(t.Dir)) < Math.Sin(degrees * Math.PI / 180);
}

/// <summary>What a move, copy or rotate did, for the status line and the command history.</summary>
public sealed class ModifyResult
{
    public List<Guid> Moved { get; } = new();
    public List<Guid> Created { get; } = new();
    /// <summary>Walls outside the selection whose ends were moved to stay joined.</summary>
    public List<Guid> Stretched { get; } = new();
    public List<string> Notes { get; } = new();
}

/// <summary>
/// The modify commands on the model (CORE-02): move, copy, rotate and align. Each changes the
/// project in place, so call it inside <see cref="Document.Edit"/>: the whole command is then one
/// undo step and rolls back whole if it throws.
///
/// Joins follow the edit, as in the plan: a wall outside the selection whose end meets a moved wall
/// keeps meeting it (its end moves with the corner, or slides along its own line to the moved wall's
/// new line), and doors and windows go with their wall. A door or window moved on its own slides
/// along its wall and stays inside it.
/// </summary>
public static class Modify
{
    // ------------------------------------------------------------------ move and rotate
    public static ModifyResult Move(Project p, IEnumerable<Guid> ids, Vec2 delta) => Transform(p, ids, Rigid2.Translation(delta));

    public static ModifyResult Rotate(Project p, IEnumerable<Guid> ids, Vec2 center, double degrees) =>
        Transform(p, ids, Rigid2.Rotation(center, degrees));

    public static ModifyResult Transform(Project p, IEnumerable<Guid> ids, Rigid2 t) =>
        Relocate(p, ids.ToHashSet(), t.Apply, t.IsTranslation, (e, _) => Apply(e, t), (fi, r) => Slide(p, fi, t, r));

    /// <summary>
    /// Moves the set by a plan map, keeping wall joins: <paramref name="apply"/> moves one element,
    /// <paramref name="hosted"/> handles a door or window whose wall is not in the set.
    /// </summary>
    private static ModifyResult Relocate(Project p, HashSet<Guid> set, Func<Vec2, Vec2> map, bool translation,
                                         Action<Element, ModifyResult> apply, Action<FamilyInstance, ModifyResult> hosted)
    {
        var r = new ModifyResult();

        // the joins as they are before anything moves
        var follow = new List<(Wall wall, bool atStart, Wall moved, bool corner)>();
        var stems = new List<(Wall stem, bool atStart, Wall host)>();
        foreach (var w in p.Elements.OfType<Wall>())
        {
            foreach (bool atStart in new[] { true, false })
                foreach (var (other, kind) in WallJoins.JoinedAt(w, p, atStart))
                {
                    bool wIn = set.Contains(w.Id), oIn = set.Contains(other.Id);
                    if (!wIn && oIn)
                    {
                        // a T whose stem runs along the moved wall stays a corner, not a slide
                        follow.Add((w, atStart, other, kind == WallJoins.JoinKind.L));
                    }
                    else if (wIn && !oIn && kind == WallJoins.JoinKind.T)
                        stems.Add((w, atStart, other));
                }
        }

        foreach (var id in set)
        {
            var e = p.Find(id);
            if (e != null)
            {
                if (e is FamilyInstance { HostId: { } host } fi)
                {
                    if (set.Contains(host)) continue; // goes with its wall
                    hosted(fi, r);
                    continue;
                }
                apply(e, r);
                r.Moved.Add(id);
            }
            else if (p.Grids.FirstOrDefault(g => g.Id == id) is { } grid)
            {
                grid.Start = map(grid.Start); grid.End = map(grid.End);
                r.Moved.Add(id);
            }
            else if (Annotation.Annotator.Apply(p, id, map, v => map(v) - map(new Vec2(0, 0))))
                r.Moved.Add(id);
        }

        // keep the joins: corners move with the moved end; a wall that meets a moved wall's run
        // slides its end along its own line to the moved wall's new line
        foreach (var (w, atStart, moved, corner) in follow)
        {
            var end = atStart ? w.Start : w.End;
            var other = atStart ? w.End : w.Start;
            Vec2 target;
            if (corner)
                target = map(end);
            else if (Seg2.Intersect(new Seg2(other, end), new Seg2(moved.Start, moved.End)) is { } x)
                target = x;
            else { r.Notes.Add($"{Label(w)} is parallel to the moved wall and was left where it is"); continue; }
            if (target.DistanceTo(other) < WallJoins.Tolerance)
            {
                r.Notes.Add($"{Label(w)} would have no length; it was left where it is");
                continue;
            }
            if (atStart) w.Start = target; else w.End = target;
            if (!r.Stretched.Contains(w.Id)) r.Stretched.Add(w.Id);
        }

        // a moved wall whose end landed on another wall's run keeps landing on it
        if (translation)
            foreach (var (stem, atStart, host) in stems)
            {
                var hostLine = new Seg2(host.Start, host.End);
                if (Seg2.Intersect(new Seg2(stem.Start, stem.End), hostLine) is not { } x) continue;
                var d = host.End - host.Start;
                double u = (x - host.Start).Dot(d) / d.Dot(d);
                if (u <= 0 || u >= 1) { r.Notes.Add($"{Label(stem)} moved off the end of {Label(host)} and is no longer joined to it"); continue; }
                var other = atStart ? stem.End : stem.Start;
                if (x.DistanceTo(other) < WallJoins.Tolerance) continue;
                if (atStart) stem.Start = x; else stem.End = x;
            }
        return r;
    }

    /// <summary>Moves one element by <paramref name="t"/>. Hosted openings are not handled here (see <see cref="Slide"/>).</summary>
    public static void Apply(Element e, Rigid2 t)
    {
        switch (e)
        {
            case Wall w: w.Start = t.Apply(w.Start); w.End = t.Apply(w.End); break;
            case Beam b: b.Start = t.Apply(b.Start); b.End = t.Apply(b.End); break;
            case Floor f: f.Boundary = f.Boundary.Select(t.Apply).ToList(); f.Holes = f.Holes.Select(h => h.Select(t.Apply).ToList()).ToList(); break;
            case Ceiling c: c.Boundary = c.Boundary.Select(t.Apply).ToList(); break;
            case Room rm: rm.Boundary = rm.Boundary.Select(t.Apply).ToList(); if (rm.Seed is { } sd) rm.Seed = t.Apply(sd); break;
            case Roof rf:
                rf.Footprint = rf.Footprint.Select(t.Apply).ToList();
                rf.Holes = rf.Holes.Select(h => h.Select(t.Apply).ToList()).ToList();
                foreach (var dm in rf.Dormers) dm.At = t.Apply(dm.At);
                break;
            case Stair s: s.Start = t.Apply(s.Start); s.Rotation = Norm(s.Rotation + t.Degrees); break;
            case Cabinet cb: cb.Location = t.Apply(cb.Location); cb.Rotation = Norm(cb.Rotation + t.Degrees); break;
            case ImportedElement ie:
            {
                var at = t.Apply(ie.Origin.XY);
                ie.Origin = new Vec3(at.X, at.Y, ie.Origin.Z);
                ie.Rotation = Norm(ie.Rotation + t.Degrees);
                break;
            }
            case FamilyInstance fi:
                var xy = t.Apply(fi.Location.XY);
                fi.Location = new Vec3(xy.X, xy.Y, fi.Location.Z);
                fi.Rotation = Norm(fi.Rotation + t.Degrees);
                break;
            default: throw new ArgumentException($"{e.Category} cannot be moved yet");
        }
    }

    private static double Norm(double deg)
    {
        deg %= 360;
        if (deg < 0) deg += 360;
        return Math.Abs(deg - 360) < 1e-9 ? 0 : deg;
    }

    /// <summary>A door or window moved without its wall slides along it by the part of the move along the wall.</summary>
    private static void Slide(Project p, FamilyInstance fi, Rigid2 t, ModifyResult r)
    {
        var wall = p.Find<Wall>(fi.HostId!.Value);
        if (wall == null) { r.Notes.Add($"{Label(fi)} has no wall and was not moved"); return; }
        if (!t.IsTranslation) { r.Notes.Add($"{Label(fi)} stays in its wall and was not rotated"); return; }
        double along = fi.OffsetAlongHost + t.Offset.Dot(wall.Direction);
        double half = OpeningWidth(p, fi) / 2;
        double clamped = Math.Clamp(along, Math.Min(half, wall.Length / 2), Math.Max(wall.Length - half, wall.Length / 2));
        if (Math.Abs(clamped - along) > 1e-9) r.Notes.Add($"{Label(fi)} was stopped at the end of its wall");
        fi.OffsetAlongHost = clamped;
        r.Moved.Add(fi.Id);
    }

    /// <summary>The rough opening width of a hosted door or window (0 if it has none).</summary>
    public static double OpeningWidth(Project p, FamilyInstance fi)
    {
        var fam = p.Library.Find(fi.Family);
        var wall = fi.HostId is { } h ? p.Find<Wall>(h) : null;
        if (fam?.Opening == null || wall == null) return 0;
        try
        {
            var rp = fam.Resolve(fi.TypeName, fi.Params, fi.HostContext(wall, p));
            return Families.FamilyGeometry.Num(fam.Opening.Width, rp);
        }
        catch (Exception e) when (e is Parameters.FormulaException or ArgumentException or InvalidOperationException) { return 0; }
    }

    // ------------------------------------------------------------------ mirror
    /// <summary>
    /// Mirrors the elements about the axis line, in place or as a mirrored copy (the original stays).
    /// Mirrored walls keep their exterior on the mirrored side, doors and windows swap hands, and
    /// rooms, floors and roofs keep their outline order. A door or window mirrored without its wall
    /// stays in the wall: across an axis square to the wall it swaps hands at the mirrored place; on
    /// the wall's own line it swaps the side it opens to; any other axis would take it off the wall,
    /// so it is left and reported.
    /// </summary>
    public static ModifyResult Mirror(Project p, IEnumerable<Guid> ids, Seg2 axis, bool copy)
    {
        if (axis.Length < 1e-6) throw new ArgumentException("the mirror axis needs two different points");
        var m = new Mirror2(axis.A, axis.B);
        var set = ids.ToHashSet();
        if (!copy)
            return Relocate(p, set, m.Apply, false, (e, r) => MirrorOne(p, e, m), (fi, r) => MirrorHosted(p, fi, m, r));

        var res = new ModifyResult();
        foreach (var src in p.Elements.Where(e => set.Contains(e.Id) && !(e is FamilyInstance { HostId: { } h } && set.Contains(h))).ToList())
        {
            var c = Clone(src);
            p.Elements.Add(c);
            Renumber(p, c);
            if (c is FamilyInstance { HostId: not null } opening)
            {
                var before = (opening.OffsetAlongHost, opening.HandFlipped, opening.FacingFlipped);
                if (!MirrorHosted(p, opening, m, res)) { p.Elements.Remove(opening); continue; }
                if (Math.Abs(opening.OffsetAlongHost - before.OffsetAlongHost) < 1e-6)
                    res.Notes.Add($"{Label(opening)} landed on the original (the axis runs through it)");
                res.Created.Add(opening.Id);
                continue;
            }
            if (src is Wall)
                foreach (var hosted in p.Elements.OfType<FamilyInstance>().Where(f => f.HostId == src.Id).ToList())
                {
                    var hc = (FamilyInstance)Clone(hosted);
                    hc.HostId = c.Id;
                    p.Elements.Add(hc);
                    Renumber(p, hc);
                    res.Created.Add(hc.Id);
                }
            MirrorOne(p, c, m);
            res.Created.Add(c.Id);
        }
        foreach (var g in p.Grids.Where(g => set.Contains(g.Id)).ToList())
        {
            var gc = new GridLine { Name = NextGridName(p), Start = m.Apply(g.Start), End = m.Apply(g.End) };
            p.Grids.Add(gc);
            res.Created.Add(gc.Id);
        }
        foreach (var aid in set.Where(p.Annotations.Contains).ToList())
            if (Annotation.Annotator.CopyOf(p, aid, m.Apply, m.ApplyDir) is { } ac) res.Created.Add(ac);
        return res;
    }

    /// <summary>Mirrors one element in place (hosted doors and windows of a wall go with it).</summary>
    private static void MirrorOne(Project p, Element e, Mirror2 m)
    {
        List<Vec2> Outline(List<Vec2> pts)
        {
            // reversed so the winding (and which edge comes first) is the mirror of the original
            if (pts.Count < 2) return pts.Select(m.Apply).ToList();
            var r = new List<Vec2> { m.Apply(pts[1]), m.Apply(pts[0]) };
            for (int i = pts.Count - 1; i >= 2; i--) r.Add(m.Apply(pts[i]));
            return r;
        }
        double Deg(Vec2 v) => Norm(Math.Atan2(v.Y, v.X) * 180 / Math.PI);
        Vec2 Dir(double deg) => new(Math.Cos(deg * Math.PI / 180), Math.Sin(deg * Math.PI / 180));
        switch (e)
        {
            case Wall w:
            {
                // drawn the other way, so the exterior (left of the drawn direction) is the mirrored side
                double len = w.Length;
                (w.Start, w.End) = (m.Apply(w.End), m.Apply(w.Start));
                foreach (var fi in p.Elements.OfType<FamilyInstance>().Where(f => f.HostId == w.Id))
                {
                    fi.OffsetAlongHost = len - fi.OffsetAlongHost;
                    fi.HandFlipped = !fi.HandFlipped;
                }
                break;
            }
            case Beam b: b.Start = m.Apply(b.Start); b.End = m.Apply(b.End); break;
            case Floor f: f.Boundary = Outline(f.Boundary); f.Holes = f.Holes.Select(Outline).ToList(); break;
            case Ceiling c: c.Boundary = Outline(c.Boundary); break;
            case Room rm: rm.Boundary = Outline(rm.Boundary); if (rm.Seed is { } sd) rm.Seed = m.Apply(sd); break;
            case Roof rf:
            {
                // the edges keep their settings: new edge 0 is old edge 0, new edge k is old edge n-k
                int n = rf.Footprint.Count;
                var edges = Enumerable.Range(0, n).Select(k => rf.EdgeAt(k == 0 ? 0 : n - k)).ToList();
                rf.Footprint = Outline(rf.Footprint);
                rf.Edges.Clear();
                for (int k = 0; k < n; k++) if (!edges[k].IsDefault) rf.SetEdge(k, edges[k]);
                rf.Holes = rf.Holes.Select(Outline).ToList();
                foreach (var dm in rf.Dormers) dm.At = m.Apply(dm.At);
                break;
            }
            case Stair s:
            {
                // same direction of travel, mirrored; the width moves to the other side of the start line
                var d = Dir(s.Rotation);
                s.Start = m.Apply(s.Start) + m.ApplyDir(d.Perp) * s.Width;
                s.Rotation = Deg(m.ApplyDir(d));
                break;
            }
            case Cabinet cb:
            {
                // the mirrored front-right corner is the new front-left; the back stays behind
                var d = Dir(cb.Rotation);
                cb.Location = m.Apply(cb.Location + d * cb.Width);
                cb.Rotation = Deg(-m.ApplyDir(d));
                break;
            }
            case FamilyInstance fi:
            {
                // a reflection is a turn and a flip across the local X axis
                var d = Dir(fi.Rotation);
                var xy = m.Apply(fi.Location.XY);
                fi.Location = new Vec3(xy.X, xy.Y, fi.Location.Z);
                fi.Rotation = Deg(m.ApplyDir(d));
                fi.FacingFlipped = !fi.FacingFlipped;
                break;
            }
            default: throw new ArgumentException($"{e.Category} cannot be mirrored yet");
        }
    }

    /// <summary>A door or window mirrored without its wall; false when the axis would take it off the wall.</summary>
    private static bool MirrorHosted(Project p, FamilyInstance fi, Mirror2 m, ModifyResult r)
    {
        var wall = p.Find<Wall>(fi.HostId!.Value);
        if (wall == null) { r.Notes.Add($"{Label(fi)} has no wall and was not mirrored"); return false; }
        var d = wall.Direction;
        var md = m.ApplyDir(d);
        var at = m.Apply(wall.Start + d * fi.OffsetAlongHost);
        var line = new Seg2(wall.Start, wall.End);
        bool square = md.Dot(d) < -1 + 1e-6, along = md.Dot(d) > 1 - 1e-6;
        if (!(square || along) || line.DistanceTo(at) > WallJoins.Tolerance)
        {
            r.Notes.Add($"{Label(fi)} stays in its wall; that axis would take it off the wall, so it was not mirrored");
            return false;
        }
        double off = (at - wall.Start).Dot(d);
        double half = OpeningWidth(p, fi) / 2;
        if (off - half < -1e-6 || off + half > wall.Length + 1e-6) r.Notes.Add($"{Label(fi)} now runs past the end of its wall");
        fi.OffsetAlongHost = off;
        if (square) fi.HandFlipped = !fi.HandFlipped; else fi.FacingFlipped = !fi.FacingFlipped;
        r.Moved.Add(fi.Id);
        return true;
    }

    // ------------------------------------------------------------------ ends (grips)
    /// <summary>
    /// Moves one end of a wall or beam to <paramref name="to"/> (a grip drag). Walls whose ends met
    /// the wall there move with it, so the corner stays closed; ending on another wall's run makes a
    /// T. Doors and windows stay where they are in the model while the wall grows or shrinks around
    /// them, and are reported if the wall no longer reaches them.
    /// </summary>
    public static ModifyResult MoveEnd(Project p, Guid id, bool atStart, Vec2 to)
    {
        var r = new ModifyResult();
        switch (p.Find(id))
        {
            case Wall w:
            {
                var fixedEnd = atStart ? w.End : w.Start;
                if (to.DistanceTo(fixedEnd) < WallJoins.Tolerance) throw new ArgumentException("a wall must be longer than 1/4\"");
                var old = atStart ? w.Start : w.End;
                var hosted = p.Elements.OfType<FamilyInstance>().Where(f => f.HostId == w.Id)
                    .Select(f => (f, at: w.Start + w.Direction * f.OffsetAlongHost)).ToList();
                foreach (var o in p.Elements.OfType<Wall>())
                {
                    if (o.Id == w.Id || o.LevelId != w.LevelId) continue;
                    if (o.Start.DistanceTo(old) < WallJoins.Tolerance && o.End.DistanceTo(to) >= WallJoins.Tolerance) { o.Start = to; r.Stretched.Add(o.Id); }
                    else if (o.End.DistanceTo(old) < WallJoins.Tolerance && o.Start.DistanceTo(to) >= WallJoins.Tolerance) { o.End = to; r.Stretched.Add(o.Id); }
                }
                if (atStart) w.Start = to; else w.End = to;
                foreach (var (f, at) in hosted)
                {
                    f.OffsetAlongHost = (at - w.Start).Dot(w.Direction);
                    double half = OpeningWidth(p, f) / 2;
                    if (f.OffsetAlongHost - half < -1e-6 || f.OffsetAlongHost + half > w.Length + 1e-6)
                        r.Notes.Add($"{Label(f)} is no longer inside its wall");
                }
                r.Moved.Add(w.Id);
                break;
            }
            case Beam b:
                if (to.DistanceTo(atStart ? b.End : b.Start) < 1e-3) throw new ArgumentException("a beam needs some length");
                if (atStart) b.Start = to; else b.End = to;
                r.Moved.Add(b.Id);
                break;
            default: throw new ArgumentException("only walls and beams have end grips");
        }
        return r;
    }

    /// <summary>
    /// The grips of an element or grid line: the two ends of a wall, beam or grid (index 0 start,
    /// 1 end); each corner of a floor, ceiling, room or roof outline; and a grip in the middle of each
    /// outline edge (index i is the edge from corner i) that adds a corner where it is dropped.
    /// </summary>
    public static IEnumerable<Grip> Grips(Project p, Guid id)
    {
        IEnumerable<Grip> Ends(Vec2 a, Vec2 b) => new[] { new Grip(GripKind.End, 0, a, b), new Grip(GripKind.End, 1, b, a) };
        IEnumerable<Grip> Corners(List<Vec2> pts)
        {
            int n = pts.Count;
            for (int i = 0; i < n; i++) yield return new Grip(GripKind.Corner, i, pts[i], pts[(i + n - 1) % n], pts[(i + 1) % n]);
            for (int i = 0; i < n; i++) yield return new Grip(GripKind.Edge, i, (pts[i] + pts[(i + 1) % n]) / 2, pts[i], pts[(i + 1) % n]);
            for (int i = 0; i < n; i++)
                yield return new Grip(GripKind.Offset, i, (pts[i] + pts[(i + 1) % n]) / 2, pts[i], pts[(i + 1) % n], Outward(pts, i));
        }
        return p.Find(id) switch
        {
            Wall w => Ends(w.Start, w.End),
            Beam b => Ends(b.Start, b.End),
            Element e when Outline(e) is { } o => Corners(o),
            null when p.Grids.FirstOrDefault(g => g.Id == id) is { } g => Ends(g.Start, g.End),
            null when p.Annotations.Contains(id) => Annotation.Annotator.Grips(p, id),
            _ => Array.Empty<Grip>(),
        };
    }

    private static List<Vec2>? Outline(Element? e) =>
        e switch { Floor f => f.Boundary, Ceiling c => c.Boundary, Room rm => rm.Boundary, Roof rf => rf.Footprint, _ => null };

    /// <summary>Applies a grip drag: an end or corner moves, an edge grip adds a corner at <paramref name="to"/>.</summary>
    public static ModifyResult DragGrip(Project p, Guid id, Grip grip, Vec2 to) => p.Annotations.Contains(id) ? MoveAnnotation(p, id, grip.Index, to) : grip.Kind switch
    {
        GripKind.Edge => AddCorner(p, id, grip.Index, to),
        GripKind.Offset => MoveEdge(p, id, grip.Index, to),
        _ => MoveGrip(p, id, grip.Index, to),
    };

    private static ModifyResult MoveAnnotation(Project p, Guid id, int index, Vec2 to)
    {
        var r = new ModifyResult();
        if (Annotation.Annotator.MoveGrip(p, id, index, to)) r.Moved.Add(id);
        return r;
    }

    /// <summary>The outward normal of edge <paramref name="i"/> (away from the inside of the outline).</summary>
    public static Vec2 Outward(IReadOnlyList<Vec2> pts, int i)
    {
        var d = (pts[(i + 1) % pts.Count] - pts[i]).Normalized();
        var left = d.Perp;
        return Polygon.SignedArea(pts) >= 0 ? -left : left; // counter-clockwise: the inside is on the left
    }

    /// <summary>
    /// Slides edge <paramref name="edge"/> square to itself so that it passes through
    /// <paramref name="to"/> (only the part of the drag across the edge counts). The corners at its
    /// ends move along the neighbouring edges, so those keep their direction; a neighbour in line with
    /// the edge has its corner carried straight across instead.
    /// </summary>
    public static ModifyResult MoveEdge(Project p, Guid id, int edge, Vec2 to)
    {
        var e = p.Find(id);
        var outline = Outline(e) ?? throw new ArgumentException("only floors, ceilings, rooms and roofs have edges to move");
        if (edge < 0 || edge >= outline.Count) throw new ArgumentException("no such edge");
        var moved = EdgeMoved(outline, edge, to);
        var r = new ModifyResult();
        if (moved.Zip(outline).All(x => x.First.DistanceTo(x.Second) < 1e-9)) { r.Notes.Add("the edge did not move"); return r; }
        if (Math.Sign(Polygon.SignedArea(moved)) != Math.Sign(Polygon.SignedArea(outline)))
            throw new ArgumentException("the edge would pass through the other side of the outline");
        Commit(e!, outline, moved, r);
        return r;
    }

    /// <summary>The outline with an edge slid through a point; nothing is checked.</summary>
    public static List<Vec2> EdgeMoved(IReadOnlyList<Vec2> pts, int edge, Vec2 to)
    {
        int n = pts.Count, a = edge, b = (edge + 1) % n;
        var n0 = Outward(pts, edge);
        double d = (to - pts[a]).Dot(n0);
        var shift = n0 * d;
        var line = new Seg2(pts[a] + shift, pts[b] + shift);
        Vec2 Slide(int corner, int neighbour)
        {
            var side = new Seg2(pts[neighbour], pts[corner]);
            return Seg2.Parallel(side, line) || side.Length < 1e-9 ? pts[corner] + shift : Seg2.Intersect(side, line)!.Value;
        }
        var result = pts.ToList();
        result[a] = Slide(a, (a + n - 1) % n);
        result[b] = Slide(b, (b + 1) % n);
        return result;
    }

    /// <summary>
    /// The outline a grip drag would give, for the view's preview (null for ends of lines). Nothing is
    /// checked; the drag itself may still be refused.
    /// </summary>
    public static List<Vec2>? Preview(Project p, Guid id, Grip grip, Vec2 to)
    {
        if (Outline(p.Find(id)) is not { } o || grip.Index < 0 || grip.Index >= o.Count) return null;
        var r = o.ToList();
        switch (grip.Kind)
        {
            case GripKind.Corner: r[grip.Index] = to; break;
            case GripKind.Edge: r.Insert(grip.Index + 1, to); break;
            case GripKind.Offset: return EdgeMoved(o, grip.Index, to);
            default: return null;
        }
        return r;
    }

    /// <summary>
    /// Moves one end or corner (see <see cref="Grips"/>). Wall ends take their corner with them
    /// (<see cref="MoveEnd"/>). A corner dropped on the corner next to it is removed; otherwise the
    /// move is refused if the outline would cross itself, lose its area or stack two corners.
    /// </summary>
    public static ModifyResult MoveGrip(Project p, Guid id, int index, Vec2 to)
    {
        var e = p.Find(id);
        if (e is Wall or Beam) return MoveEnd(p, id, index == 0, to);
        var r = new ModifyResult();
        if (e == null && p.Grids.FirstOrDefault(g => g.Id == id) is { } grid)
        {
            if (to.DistanceTo(index == 0 ? grid.End : grid.Start) < 1e-3) throw new ArgumentException("a grid line needs some length");
            if (index == 0) grid.Start = to; else grid.End = to;
            r.Moved.Add(id);
            return r;
        }
        var outline = Outline(e) ?? throw new ArgumentException("that has no grips");
        int n = outline.Count;
        if (index < 0 || index >= n) throw new ArgumentException("no such corner");
        if (outline[(index + 1) % n].DistanceTo(to) < WallJoins.Tolerance || outline[(index + n - 1) % n].DistanceTo(to) < WallJoins.Tolerance)
            return RemoveCorner(p, id, index);
        var moved = outline.ToList();
        moved[index] = to;
        if (moved.Where((q, i) => i != index).Any(q => q.DistanceTo(to) < WallJoins.Tolerance))
            throw new ArgumentException("two corners would be on top of each other");
        Commit(e!, outline, moved, r);
        return r;
    }

    /// <summary>Adds a corner on edge <paramref name="edge"/> (from corner edge to the next) at <paramref name="at"/>.</summary>
    public static ModifyResult AddCorner(Project p, Guid id, int edge, Vec2 at)
    {
        var e = p.Find(id);
        var outline = Outline(e) ?? throw new ArgumentException("only floors, ceilings, rooms and roofs have corners to add");
        if (edge < 0 || edge >= outline.Count) throw new ArgumentException("no such edge");
        if (outline.Any(q => q.DistanceTo(at) < WallJoins.Tolerance)) throw new ArgumentException("there is already a corner there");
        var moved = outline.ToList();
        moved.Insert(edge + 1, at);
        var r = new ModifyResult();
        Commit(e!, outline, moved, r);
        // both halves of a split roof edge keep its pitch or gable
        if (e is Roof rf && edge < rf.Edges.Count) rf.Edges.Insert(edge + 1, new RoofEdge { Pitch = rf.Edges[edge].Pitch, Gable = rf.Edges[edge].Gable });
        return r;
    }

    /// <summary>Removes a corner; an outline keeps at least three.</summary>
    public static ModifyResult RemoveCorner(Project p, Guid id, int index)
    {
        var e = p.Find(id);
        var outline = Outline(e) ?? throw new ArgumentException("only floors, ceilings, rooms and roofs have corners to remove");
        if (index < 0 || index >= outline.Count) throw new ArgumentException("no such corner");
        if (outline.Count <= 3) throw new ArgumentException("an outline needs at least three corners");
        var moved = outline.ToList();
        moved.RemoveAt(index);
        var r = new ModifyResult();
        Commit(e!, outline, moved, r);
        // the edge before the corner now runs on to the next one; the edge after it goes
        if (e is Roof rf && index < rf.Edges.Count) rf.Edges.RemoveAt(index);
        return r;
    }

    /// <summary>Checks a reshaped outline and writes it into the element's own list.</summary>
    private static void Commit(Element e, List<Vec2> outline, List<Vec2> moved, ModifyResult r)
    {
        if (Polygon.Area(moved) < 1e-4) throw new ArgumentException("the outline would have no area");
        if (SelfCrossing(moved)) throw new ArgumentException("the outline would cross itself");
        outline.Clear();
        outline.AddRange(moved);
        if (e is Room { Bounded: true } bounded)
        {
            bounded.Bounded = false; // drawn by hand now, so the walls no longer move it
            r.Notes.Add("the room is no longer bounded by its walls; set Bounded to find it from them again");
        }
        r.Moved.Add(e.Id);
    }

    private static bool SelfCrossing(List<Vec2> pts)
    {
        int n = pts.Count;
        for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++)
            {
                if (j == i + 1 || (i == 0 && j == n - 1)) continue; // neighbours share a corner
                Vec2 a = pts[i], b = pts[(i + 1) % n], c = pts[j], d = pts[(j + 1) % n];
                double d1 = (b - a).Cross(c - a), d2 = (b - a).Cross(d - a), d3 = (d - c).Cross(a - c), d4 = (d - c).Cross(b - c);
                if ((d1 > 1e-12 && d2 < -1e-12 || d1 < -1e-12 && d2 > 1e-12) && (d3 > 1e-12 && d4 < -1e-12 || d3 < -1e-12 && d4 > 1e-12)) return true;
            }
        return false;
    }

    // ------------------------------------------------------------------ copy
    /// <summary>
    /// Copies the elements <paramref name="count"/> times, each copy <paramref name="t"/> further on
    /// (count 1 is a single copy; more is a linear or radial array). Doors and windows in a copied wall
    /// are copied into the new wall; one copied on its own goes into the same wall. Copies get new ids
    /// and the next free marks.
    /// </summary>
    public static ModifyResult Copy(Project p, IEnumerable<Guid> ids, Rigid2 t, int count = 1)
    {
        if (count < 1 || count > 1000) throw new ArgumentException("the number of copies must be 1 to 1000");
        var r = new ModifyResult();
        var set = ids.ToHashSet();
        var sources = p.Elements.Where(e => set.Contains(e.Id) && !(e is FamilyInstance { HostId: { } h } && set.Contains(h))).ToList();
        var grids = p.Grids.Where(g => set.Contains(g.Id)).ToList();
        for (int k = 1; k <= count; k++)
        {
            var step = Power(t, k);
            foreach (var src in sources)
            {
                var copy = Clone(src);
                if (copy is FamilyInstance { HostId: not null } opening)
                {
                    p.Elements.Add(opening);
                    var before = opening.OffsetAlongHost;
                    Slide(p, opening, step, r);
                    r.Moved.Remove(opening.Id);
                    Renumber(p, opening);
                    r.Created.Add(opening.Id);
                    if (Math.Abs(opening.OffsetAlongHost - before) < 1e-9) r.Notes.Add($"{Label(opening)} landed on top of the original");
                    continue;
                }
                Apply(copy, step);
                p.Elements.Add(copy);
                Renumber(p, copy);
                r.Created.Add(copy.Id);
                if (src is Wall)
                    foreach (var hosted in p.Elements.OfType<FamilyInstance>().Where(f => f.HostId == src.Id).ToList())
                    {
                        var hc = (FamilyInstance)Clone(hosted);
                        hc.HostId = copy.Id;
                        p.Elements.Add(hc);
                        Renumber(p, hc);
                        r.Created.Add(hc.Id);
                    }
            }
            foreach (var g in grids)
            {
                var gc = new GridLine { Name = NextGridName(p), Start = step.Apply(g.Start), End = step.Apply(g.End) };
                p.Grids.Add(gc);
                r.Created.Add(gc.Id);
            }
            foreach (var aid in set.Where(p.Annotations.Contains).ToList())
                if (Annotation.Annotator.CopyOf(p, aid, step.Apply, step.ApplyDir) is { } ac) r.Created.Add(ac);
        }
        return r;
    }

    /// <summary><paramref name="t"/> applied <paramref name="k"/> times (same centre, so the turns add up).</summary>
    private static Rigid2 Power(Rigid2 t, int k)
    {
        Vec2 o = default;
        var turn = new Rigid2(t.Center, t.Degrees, default);
        for (int i = 0; i < k; i++) o = turn.ApplyDir(o) + t.Offset;
        return new Rigid2(t.Center, t.Degrees * k, o);
    }

    private static Element Clone(Element e)
    {
        var c = JsonSerializer.Deserialize<Element>(JsonSerializer.Serialize(e, Project.Json), Project.Json)!;
        c.Id = Guid.NewGuid();
        return c;
    }

    private static void Renumber(Project p, Element e)
    {
        if (e.Mark == null) return;
        e.Mark = e is Room room ? NextRoomNumber(p, room.LevelId, room) : NextMark(p, e.Category, e);
    }

    /// <summary>The next free mark: doors from 101, windows W1, lights L1, plumbing P1, others 1.</summary>
    public static string NextMark(Project p, Category cat, Element? except = null)
    {
        var used = p.Elements.Where(e => e != except && e.Category == cat && e.Mark != null).Select(e => e.Mark!).ToHashSet();
        string prefix = cat switch { Category.Windows => "W", Category.LightingFixtures => "L", Category.PlumbingFixtures => "P", _ => "" };
        for (int i = cat == Category.Doors ? 101 : 1; ; i++)
            if (!used.Contains(prefix + i)) return prefix + i;
    }

    /// <summary>The next free room number on a storey: 101, 102 on the first, 201 on the second.</summary>
    public static string NextRoomNumber(Project p, Guid levelId, Element? except = null)
    {
        int floor = p.Levels.Where(l => l.IsStorey).OrderBy(l => l.Elevation).ToList().FindIndex(l => l.Id == levelId) + 1;
        var used = p.Elements.OfType<Room>().Where(r => r != except).Select(r => r.Mark).ToHashSet();
        for (int i = 1; ; i++) { var m = $"{Math.Max(floor, 1)}{i:00}"; if (!used.Contains(m)) return m; }
    }

    public static string NextGridName(Project p)
    {
        for (char c = 'A'; c <= 'Z'; c++) if (p.Grids.All(g => g.Name != c.ToString())) return c.ToString();
        for (int i = 1; ; i++) if (p.Grids.All(g => g.Name != i.ToString())) return i.ToString();
    }

    // ------------------------------------------------------------------ align
    /// <summary>
    /// Moves an element so that its line <paramref name="target"/> lies on <paramref name="reference"/>
    /// (the two must be parallel). The move is square to the reference, so the element does not slide
    /// along it.
    /// </summary>
    public static ModifyResult Align(Project p, Seg2 reference, Guid elementId, Seg2 target)
    {
        if (!Seg2.Parallel(reference, target))
            throw new ArgumentException("the two lines are not parallel; align needs parallel lines (rotate first)");
        var n = reference.Dir.Perp;
        double d = (reference.A - target.A).Dot(n);
        if (Math.Abs(d) < 1e-9) { var none = new ModifyResult(); none.Notes.Add("already aligned"); return none; }
        return Move(p, new[] { elementId }, n * d);
    }

    // ------------------------------------------------------------------ linework
    /// <summary>
    /// Straight linework on a level that snapping, align and temporary dimensions measure from: each
    /// element's plan lines, wall centerlines, and grid lines (the grid's id stands for the element).
    /// </summary>
    public static IEnumerable<(Guid id, Seg2 seg, string what)> Lines(Document doc, Guid levelId)
    {
        foreach (var g in doc.Project.Grids) yield return (g.Id, new Seg2(g.Start, g.End), $"grid {g.Name}");
        foreach (var (e, geo) in doc.All())
        {
            if (e.LevelId != levelId) continue;
            if (e is Wall w) yield return (w.Id, new Seg2(w.Start, w.End), "wall centerline");
            foreach (var c in geo.Plan)
            {
                if (c.Style == PlanStyle.Swing) continue;
                int n = c.Points.Count;
                for (int i = 0; i < (c.Closed ? n : n - 1); i++)
                {
                    var s = new Seg2(c.Points[i], c.Points[(i + 1) % n]);
                    if (s.Length > 1e-6) yield return (e.Id, s, e is Wall ? "wall face" : e.Category.ToString());
                }
            }
        }
    }

    /// <summary>The line nearest the point, within <paramref name="tolerance"/>, optionally on one element only.</summary>
    public static (Guid id, Seg2 seg, string what)? NearestLine(Document doc, Guid levelId, Vec2 at, double tolerance, Guid? only = null)
    {
        (Guid, Seg2, string)? best = null;
        double bestD = tolerance;
        foreach (var l in Lines(doc, levelId))
        {
            if (only is { } o && l.id != o) continue;
            double d = l.seg.DistanceTo(at);
            if (d < bestD) { bestD = d; best = l; }
        }
        return best;
    }

    private static string Label(Element e) => string.IsNullOrEmpty(e.Mark) ? e.ToString() : $"{e.Category} {e.Mark}";
}
