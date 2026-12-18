using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Editing;

public enum TempDimKind
{
    /// <summary>A wall or beam's length; a new value moves its end.</summary>
    Length,
    /// <summary>A distance to something nearby; a new value moves the element along <see cref="TempDim.Direction"/>.</summary>
    Offset,
}

/// <summary>
/// A temporary dimension shown on a selected element (CORE-02): from <see cref="A"/> to
/// <see cref="B"/>, reading <see cref="Value"/> feet. Typing a new value moves the element so that
/// the dimension reads it; <see cref="Direction"/> is the way the element moves as the value grows.
/// </summary>
public sealed record TempDim(Vec2 A, Vec2 B, double Value, TempDimKind Kind, Guid ElementId, Vec2 Direction, string What);

/// <summary>Temporary dimensions for a selected element, and editing them.</summary>
public static class TempDimensions
{
    /// <summary>How far to look for something to dimension to (feet).</summary>
    public const double Reach = 40;

    public static List<TempDim> For(Document doc, Guid id)
    {
        var p = doc.Project;
        var list = new List<TempDim>();
        switch (p.Find(id))
        {
            case Wall w when w.Length > 1e-6:
            {
                list.Add(new TempDim(w.Start, w.End, w.Length, TempDimKind.Length, w.Id, w.Direction, "length"));
                // centerline to the nearest parallel wall on each side
                var n = w.Direction.Perp;
                foreach (int side in new[] { 1, -1 })
                {
                    Wall? best = null; double bestD = Reach;
                    foreach (var o in p.Elements.OfType<Wall>())
                    {
                        if (o.Id == w.Id || o.LevelId != w.LevelId || o.Length < 1e-6) continue;
                        if (!Seg2.Parallel(new Seg2(w.Start, w.End), new Seg2(o.Start, o.End))) continue;
                        double d = (o.Start - w.Start).Dot(n) * side;
                        if (d < 1e-6 || d >= bestD || !Overlaps(w, o)) continue;
                        bestD = d; best = o;
                    }
                    if (best == null) continue;
                    var from = Overlap(w, best);
                    var to = from + n * side * bestD;
                    list.Add(new TempDim(to, from, bestD, TempDimKind.Offset, w.Id, n * -side, "to the parallel wall"));
                }
                break;
            }
            case Beam b when b.Start.DistanceTo(b.End) > 1e-6:
                list.Add(new TempDim(b.Start, b.End, b.Start.DistanceTo(b.End), TempDimKind.Length, b.Id, (b.End - b.Start).Normalized(), "length"));
                break;
            case FamilyInstance { HostId: { } hid } fi when p.Find<Wall>(hid) is { } host && host.Length > 1e-6:
            {
                double half = Modify.OpeningWidth(p, fi) / 2;
                var d = host.Direction;
                var a = host.Start + d * (fi.OffsetAlongHost - half);
                var b = host.Start + d * (fi.OffsetAlongHost + half);
                list.Add(new TempDim(host.Start, a, fi.OffsetAlongHost - half, TempDimKind.Offset, fi.Id, d, "from the start of the wall"));
                list.Add(new TempDim(b, host.End, host.Length - fi.OffsetAlongHost - half, TempDimKind.Offset, fi.Id, -d, "to the end of the wall"));
                break;
            }
            case Element e when Anchor(e) is { } at:
                list.AddRange(ToWalls(p, e, at));
                break;
            case null when p.Grids.FirstOrDefault(g => g.Id == id) is { } grid && grid.Start.DistanceTo(grid.End) > 1e-6:
            {
                // to the nearest parallel grid on each side
                var line = new Seg2(grid.Start, grid.End);
                var n = line.Dir.Perp;
                foreach (int side in new[] { 1, -1 })
                {
                    GridLine? best = null; double bestD = 1000;
                    foreach (var o in p.Grids)
                    {
                        if (o.Id == grid.Id || !Seg2.Parallel(line, new Seg2(o.Start, o.End))) continue;
                        double d = (o.Start - grid.Start).Dot(n) * side;
                        if (d > 1e-6 && d < bestD) { bestD = d; best = o; }
                    }
                    if (best == null) continue;
                    var from = grid.Start;
                    list.Add(new TempDim(from + n * side * bestD, from, bestD, TempDimKind.Offset, grid.Id, n * -side, $"to grid {best.Name}"));
                }
                break;
            }
        }
        return list;
    }

    /// <summary>The point a freestanding element is placed by.</summary>
    public static Vec2? Anchor(Element e) => e switch
    {
        FamilyInstance { HostId: null } fi => fi.Location.XY,
        Cabinet c => c.Location,
        Stair s => s.Start,
        _ => null,
    };

    /// <summary>The nearest wall face, and the nearest one across it, measured square from the point.</summary>
    private static IEnumerable<TempDim> ToWalls(Project p, Element e, Vec2 at)
    {
        var faces = new List<(Seg2 face, double d, Vec2 foot)>();
        foreach (var w in p.Elements.OfType<Wall>())
        {
            if (w.LevelId != e.LevelId || w.Length < 1e-6) continue;
            var n = w.ExteriorNormal; double c = w.CenterOffset(p), t = w.Thickness(p);
            foreach (double off in new[] { c + t / 2, c - t / 2 })
            {
                var face = new Seg2(w.Start + n * off, w.End + n * off);
                var d = face.B - face.A; double u = (at - face.A).Dot(d) / d.Dot(d);
                if (u is < 0 or > 1) continue;
                var foot = face.A + d * u;
                double dist = foot.DistanceTo(at);
                if (dist < Reach && dist > 1e-6) faces.Add((face, dist, foot));
            }
        }
        var first = faces.OrderBy(f => f.d).FirstOrDefault();
        if (first.d == 0) yield break;
        yield return new TempDim(first.foot, at, first.d, TempDimKind.Offset, e.Id, (at - first.foot).Normalized(), "to the nearest wall");
        var second = faces.Where(f => !Seg2.Parallel(f.face, first.face)).OrderBy(f => f.d).FirstOrDefault();
        if (second.d > 0)
            yield return new TempDim(second.foot, at, second.d, TempDimKind.Offset, e.Id, (at - second.foot).Normalized(), "to the nearest cross wall");
    }

    private static bool Overlaps(Wall w, Wall o)
    {
        var d = w.Direction; double len = w.Length;
        double a = (o.Start - w.Start).Dot(d), b = (o.End - w.Start).Dot(d);
        return Math.Max(a, b) > 1e-6 && Math.Min(a, b) < len - 1e-6;
    }

    /// <summary>The middle of the stretch where <paramref name="o"/> runs alongside <paramref name="w"/>, on w's line.</summary>
    private static Vec2 Overlap(Wall w, Wall o)
    {
        var d = w.Direction; double len = w.Length;
        double a = (o.Start - w.Start).Dot(d), b = (o.End - w.Start).Dot(d);
        double lo = Math.Max(0, Math.Min(a, b)), hi = Math.Min(len, Math.Max(a, b));
        return w.Start + d * ((lo + hi) / 2);
    }

    /// <summary>
    /// Makes the dimension read <paramref name="value"/> feet by moving its element. Call inside
    /// <see cref="Document.Edit"/>. Joined walls follow as they do for <see cref="Modify.Move"/>.
    /// </summary>
    public static ModifyResult Set(Project p, TempDim dim, double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) throw new ArgumentException("not a number");
        if (dim.Kind == TempDimKind.Length)
        {
            if (value < WallJoins.Tolerance) throw new ArgumentException("a length must be more than 1/4\"");
            var r = new ModifyResult();
            switch (p.Find(dim.ElementId))
            {
                case Wall w: r = Modify.MoveEnd(p, w.Id, atStart: false, w.Start + w.Direction * value); break;
                case Beam b: b.End = b.Start + (b.End - b.Start).Normalized() * value; r.Moved.Add(b.Id); break;
                default: throw new ArgumentException("that element is gone");
            }
            return r;
        }
        if (value < 0) throw new ArgumentException("a distance cannot be negative");
        return Modify.Move(p, new[] { dim.ElementId }, dim.Direction * (value - dim.Value));
    }

}
