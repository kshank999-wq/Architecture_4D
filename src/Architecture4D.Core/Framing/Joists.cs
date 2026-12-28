using System.Globalization;
using Architecture4D.Core.Geometry;

namespace Architecture4D.Core.Framing;

/// <summary>
/// Joists laid across an outline: a size (2x6 ... 2x12, or a depth in inches such as "9-1/2"), a spacing on
/// centre and a direction, with a rim round the edge. Used by ceilings (their joists) and floors (the joists
/// under the deck, which the level below sees as the structure above it).
/// </summary>
public static class Joists
{
    public sealed record Member(Vec2 A, Vec2 B, bool Rim);

    private static readonly Dictionary<string, double> Nominal = new(StringComparer.OrdinalIgnoreCase)
    {
        ["2x4"] = 3.5, ["2x6"] = 5.5, ["2x8"] = 7.25, ["2x10"] = 9.25, ["2x12"] = 11.25, ["2x14"] = 13.25,
    };

    /// <summary>Depth in inches of a joist size, or null when it is not one.</summary>
    public static double? Depth(string size)
    {
        size = size.Trim();
        if (size.Length == 0) return null;
        if (Nominal.TryGetValue(size, out var d)) return d;
        // an I-joist or engineered depth: "TJI 9-1/2", "11-7/8"
        var words = size.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var w in words.Reverse())
            if (Inches(w.TrimEnd('"')) is { } d2 && d2 > 0) return d2;
        return null;
    }

    /// <summary>"9-1/2", "11 7/8", "14", "9.25": inches.</summary>
    private static double? Inches(string w)
    {
        var inv = CultureInfo.InvariantCulture;
        var parts = w.Split('-', 2);
        if (parts.Length == 2 && double.TryParse(parts[0], NumberStyles.Float, inv, out var whole) && Fraction(parts[1]) is { } f) return whole + f;
        if (double.TryParse(w, NumberStyles.Float, inv, out var v)) return v;
        return Fraction(w);

        static double? Fraction(string t)
        {
            var nd = t.Split('/');
            return nd.Length == 2 && double.TryParse(nd[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.TryParse(nd[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d != 0 ? n / d : null;
        }
    }

    /// <summary>The nominal size whose depth is nearest (for a floor whose joists come from its assembly).</summary>
    public static string SizeFor(double depthInches) =>
        Nominal.OrderBy(kv => Math.Abs(kv.Value - depthInches)).First().Key;

    /// <summary>Joists run across the shorter way of the outline's bounding box unless a direction (degrees) is given.</summary>
    public static double AutoDirection(IReadOnlyList<Vec2> outline)
    {
        double w = outline.Max(p => p.X) - outline.Min(p => p.X), h = outline.Max(p => p.Y) - outline.Min(p => p.Y);
        return w <= h ? 0 : 90;
    }

    /// <summary>
    /// The joists across an outline at a spacing (inches on centre), running in a direction (degrees), each
    /// clipped to the outline and broken at holes; and the rim round the outline.
    /// </summary>
    public static List<Member> Lay(IReadOnlyList<Vec2> outline, IReadOnlyList<IReadOnlyList<Vec2>>? holes, double spacingIn, double directionDeg)
    {
        var list = new List<Member>();
        if (outline.Count < 3 || spacingIn <= 0) return list;
        double a = directionDeg * Math.PI / 180;
        var dir = new Vec2(Math.Cos(a), Math.Sin(a));
        var nrm = dir.Perp;
        var o = outline[0];
        Vec2 Local(Vec2 p) => new((p - o).Dot(dir), (p - o).Dot(nrm));
        var loops = new List<List<Vec2>> { outline.Select(Local).ToList() };
        if (holes != null) loops.AddRange(holes.Where(h => h.Count >= 3).Select(h => h.Select(Local).ToList()));
        double v0 = loops[0].Min(p => p.Y), v1 = loops[0].Max(p => p.Y), step = spacingIn / 12;
        // the first joist a half-step in, then on the spacing
        for (double v = v0 + Math.Min(step, (v1 - v0) / 2) ; v < v1 - 1e-6; v += step)
        {
            var xs = new List<double>();
            foreach (var loop in loops)
                for (int i = 0; i < loop.Count; i++)
                {
                    var p = loop[i]; var q = loop[(i + 1) % loop.Count];
                    if ((p.Y <= v) != (q.Y <= v)) xs.Add(p.X + (v - p.Y) / (q.Y - p.Y) * (q.X - p.X));
                }
            xs.Sort();
            for (int i = 0; i + 1 < xs.Count; i += 2)
                if (xs[i + 1] - xs[i] > 0.5)
                    list.Add(new Member(o + dir * xs[i] + nrm * v, o + dir * xs[i + 1] + nrm * v, false));
        }
        for (int i = 0; i < outline.Count; i++) list.Add(new Member(outline[i], outline[(i + 1) % outline.Count], true));
        return list;
    }

    /// <summary>"2x6 CLG. JOISTS @ 16" O.C." - the note a framing plan carries.</summary>
    public static string Note(string size, double spacingIn, string what) =>
        $"{size.ToUpperInvariant()} {what} @ {spacingIn.ToString("0.##", CultureInfo.InvariantCulture)}\" O.C.";

    /// <summary>A double-headed span arrow along the joists through a point, with its length, for the plan.</summary>
    public static List<List<Vec2>> SpanArrow(Vec2 at, double directionDeg, double length)
    {
        double a = directionDeg * Math.PI / 180;
        var d = new Vec2(Math.Cos(a), Math.Sin(a));
        var n = d.Perp;
        var p = at - d * (length / 2); var q = at + d * (length / 2);
        double h = Math.Min(1.0, length / 6);
        return new()
        {
            new() { p, q },
            new() { p + d * h + n * (h * 0.4), p, p + d * h - n * (h * 0.4) },
            new() { q - d * h + n * (h * 0.4), q, q - d * h - n * (h * 0.4) },
        };
    }
}
