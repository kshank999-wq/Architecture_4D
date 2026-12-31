using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Editing;

public enum SnapKind { None, Endpoint, Intersection, Midpoint, Perpendicular, Nearest, Angle, Ortho }

/// <summary>Where a pick landed after snapping, and why (shown next to the cursor).</summary>
public sealed record SnapResult(Vec2 Point, SnapKind Kind, string Label, Seg2? Line = null)
{
    public static SnapResult Free(Vec2 p) => new(p, SnapKind.None, "");
}

/// <summary>
/// Object snaps for picks in plan (CORE-02). The cursor is pulled onto the nearest endpoint,
/// intersection, midpoint, perpendicular foot or line within the tolerance, in that order of
/// preference; failing that, a pick made from a previous point is held to 15° steps (or to 0/90°
/// with ortho) and its length is rounded to the increment. Tolerances are in model feet: the
/// view passes a few pixels divided by its scale.
/// </summary>
public sealed class Snapper
{
    public bool Enabled { get; set; } = true;
    public double AngleStep { get; set; } = 15;
    /// <summary>Lengths from the previous point round to this (feet); 0 for no rounding.</summary>
    public double LengthIncrement { get; set; } = 1.0 / 12;

    public SnapResult Snap(Document doc, Guid levelId, Vec2 cursor, double tolerance, Vec2? from = null, bool ortho = false,
                           IReadOnlySet<Guid>? ignore = null)
    {
        if (!Enabled && !ortho) return SnapResult.Free(cursor);
        if (Enabled)
        {
            var near = Modify.Lines(doc, levelId)
                .Where(l => (ignore == null || !ignore.Contains(l.id)) && l.seg.DistanceTo(cursor) < tolerance * 2)
                .Select(l => l.seg).ToList();
            if (Best(near, cursor, tolerance, from) is { } hit) return hit;
        }
        if (from is not { } f || f.DistanceTo(cursor) < 1e-9) return SnapResult.Free(cursor);
        return Polar(f, cursor, tolerance, ortho);
    }

    /// <summary>The best point snap among <paramref name="lines"/>, or null.</summary>
    public static SnapResult? Best(IReadOnlyList<Seg2> lines, Vec2 cursor, double tolerance, Vec2? from = null)
    {
        SnapResult? Pick(IEnumerable<(Vec2 p, Seg2? line)> pts, SnapKind kind, string label)
        {
            (Vec2 p, Seg2? line)? best = null; double bestD = tolerance;
            foreach (var c in pts)
            {
                double d = c.p.DistanceTo(cursor);
                if (d < bestD) { bestD = d; best = c; }
            }
            return best is { } b ? new SnapResult(b.p, kind, label, b.line) : null;
        }

        return Pick(lines.SelectMany(l => new[] { (l.A, (Seg2?)l), (l.B, (Seg2?)l) }), SnapKind.Endpoint, "Endpoint")
            ?? Pick(Crossings(lines), SnapKind.Intersection, "Intersection")
            ?? Pick(lines.Select(l => (l.Mid, (Seg2?)l)), SnapKind.Midpoint, "Midpoint")
            ?? (from is { } f ? Pick(lines.Select(l => (Foot(l, f), (Seg2?)l)).Where(x => x.Item1 != null).Select(x => (x.Item1!.Value, x.Item2)), SnapKind.Perpendicular, "Perpendicular") : null)
            ?? Pick(lines.Select(l => (l.Closest(cursor), (Seg2?)l)), SnapKind.Nearest, "Nearest");
    }

    private static IEnumerable<(Vec2, Seg2?)> Crossings(IReadOnlyList<Seg2> lines)
    {
        for (int i = 0; i < lines.Count; i++)
            for (int j = i + 1; j < lines.Count; j++)
            {
                if (Seg2.Intersect(lines[i], lines[j]) is not { } x) continue;
                // on both pieces (ends included), so a corner of two lines that stop short does not count
                if (lines[i].DistanceTo(x) < 1e-6 && lines[j].DistanceTo(x) < 1e-6) yield return (x, lines[i]);
            }
    }

    private static Vec2? Foot(Seg2 l, Vec2 from)
    {
        var d = l.B - l.A; double l2 = d.Dot(d);
        if (l2 < 1e-18) return null;
        double u = (from - l.A).Dot(d) / l2;
        return u is > 0 and < 1 ? l.A + d * u : null;
    }

    private SnapResult Polar(Vec2 from, Vec2 cursor, double tolerance, bool ortho)
    {
        var v = cursor - from;
        double len = v.Length, ang = Math.Atan2(v.Y, v.X) * 180 / Math.PI;
        double step = ortho ? 90 : AngleStep;
        double snapped = Math.Round(ang / step) * step;
        // close enough to the step, measured as the cursor's distance off the snapped ray
        bool onRay = ortho || Math.Abs(Math.Sin((ang - snapped) * Math.PI / 180)) * len < tolerance;
        if (!onRay)
            return SnapResult.Free(cursor);
        if (LengthIncrement > 0) len = Math.Max(LengthIncrement, Math.Round(len / LengthIncrement) * LengthIncrement);
        double rad = snapped * Math.PI / 180;
        var p = from + new Vec2(Math.Cos(rad), Math.Sin(rad)) * len;
        double shown = ((snapped % 360) + 360) % 360;
        return new SnapResult(p, ortho ? SnapKind.Ortho : SnapKind.Angle, $"{shown:0}°");
    }
}
