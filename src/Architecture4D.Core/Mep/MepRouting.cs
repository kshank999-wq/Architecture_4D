using Architecture4D.Core.Geometry;

namespace Architecture4D.Core.Mep;

/// <summary>
/// Drawing a run the way it gets built: each new length leaves the last one only at a turn the material's
/// fittings make (straight on, or one of its bends either way), and the first length runs square to the
/// building or on a multiple of the material's smallest bend. Reaching a connector that is not on such a line
/// goes round a square corner rather than at an odd angle.
/// </summary>
public static class MepRouting
{
    /// <summary>The allowed point nearest the cursor from <paramref name="from"/>, coming in along <paramref name="lastDir"/> (null for the first length).</summary>
    public static Vec2 Next(MepMaterial m, Vec2 from, Vec2? lastDir, Vec2 cursor)
    {
        var want = cursor - from;
        double len = want.Length;
        if (len < 1e-6) return from;
        var dirs = Directions(m, lastDir);
        var best = dirs.MaxBy(d => d.Dot(want / len));
        double along = Math.Max(0, want.Dot(best));
        return from + best * along;
    }

    /// <summary>The directions a length may take: relative to the last length by the material's bends, or on a grid of its smallest bend.</summary>
    public static List<Vec2> Directions(MepMaterial m, Vec2? lastDir)
    {
        var list = new List<Vec2>();
        if (lastDir is { } d && d.Length > 1e-9)
        {
            double a0 = Math.Atan2(d.Y, d.X);
            list.Add(d.Normalized());
            if (m.Kind == MepKind.Cable) { for (int k = 1; k < 24; k++) list.Add(Dir(a0 + k * Math.PI / 12)); return list; }
            foreach (var b in m.Bends) { list.Add(Dir(a0 + b * Math.PI / 180)); list.Add(Dir(a0 - b * Math.PI / 180)); }
            return list;
        }
        double step = (m.Kind == MepKind.Cable ? 15 : Math.Max(m.Bends.Min(), 22.5)) * Math.PI / 180;
        for (double a = 0; a < 2 * Math.PI - 1e-9; a += step) list.Add(Dir(a));
        return list;
    }

    /// <summary>The points to reach a target exactly: straight on when it lies on an allowed line, else a square corner first.</summary>
    public static List<Vec2> Reach(MepMaterial m, Vec2 from, Vec2? lastDir, Vec2 target)
    {
        var want = target - from;
        if (want.Length < 1e-6) return new();
        var dirs = Directions(m, lastDir);
        if (dirs.Any(d => (want.Normalized() - d).Length < 1e-4)) return new() { target };
        // along the last length (or the nearest allowed direction), then square across to the target
        var d0 = lastDir is { } ld && ld.Length > 1e-9 ? ld.Normalized() : dirs.MaxBy(d => d.Dot(want.Normalized()));
        var corner = from + d0 * want.Dot(d0);
        if (want.Dot(d0) < 0.05) { d0 = d0.Perp; corner = from + d0 * want.Dot(d0); }
        return corner.DistanceTo(from) < 1e-6 || corner.DistanceTo(target) < 1e-6 ? new() { target } : new() { corner, target };
    }

    private static Vec2 Dir(double a) => new(Math.Cos(a), Math.Sin(a));
}
