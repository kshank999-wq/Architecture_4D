using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Interop;

/// <summary>
/// Putting the model where the civil drawing says it is (Link CAD alignment).
///
/// The two programs share survey coordinates through the project's survey point and angle to
/// north (<see cref="ProjectLocation"/>). ALIGNCIVIL sets them from two pairs of points: a point
/// on the civil drawing and the model point that should sit on it, twice. The fit is rigid (a
/// move and a turn), never a stretch, because both sides are in true feet. The two distances are
/// compared instead, and a difference says the units are wrong: a drawing read in inches that is
/// in feet comes out twelve times too small, and the check says so rather than scaling to hide it.
/// </summary>
public static class LinkAlignment
{
    public sealed record Fit(Vec3 SurveyPointOfOrigin, double AngleToNorth, double Ratio, string? UnitsHint);

    /// <param name="s1">First point on the civil drawing, survey feet (easting, northing).</param>
    /// <param name="m1">The model point that belongs there.</param>
    /// <param name="offset">The link's additional offset, which is kept and allowed for.</param>
    public static Fit Solve(Vec2 s1, Vec2 s2, Vec2 m1, Vec2 m2, double originElevation, Vec3 offset = default)
    {
        // FromSurvey(s) + offset = m, so FromSurvey(s) = m - offset
        var a1 = m1 - offset.XY; var a2 = m2 - offset.XY;
        var ds = s2 - s1; var dm = a2 - a1;
        if (ds.Length < 1e-6 || dm.Length < 1e-6) throw new ArgumentException("the two points of each pair must be apart");
        double turn = Math.Atan2(ds.Y, ds.X) - Math.Atan2(dm.Y, dm.X);
        double c = Math.Cos(turn), s = Math.Sin(turn);
        // ToSurvey(m) = O + R(turn) m
        var r1 = new Vec2(a1.X * c - a1.Y * s, a1.X * s + a1.Y * c);
        var o = s1 - r1;
        double deg = turn * 180 / Math.PI;
        deg %= 360; if (deg < 0) deg += 360;
        if (Math.Abs(deg - 360) < 1e-9) deg = 0;
        double ratio = ds.Length / dm.Length;
        return new Fit(new Vec3(o.X, o.Y, originElevation), deg, ratio, UnitsHint(ratio));
    }

    /// <summary>What a distance ratio (civil over model) says about the units, or null if they agree (within 0.5%).</summary>
    public static string? UnitsHint(double ratio)
    {
        if (Math.Abs(ratio - 1) < 0.005) return null;
        bool Near(double target) => Math.Abs(ratio / target - 1) < 0.02;
        if (Near(12)) return "the civil distances are 12 times the model's: the drawing is being read in feet but is drawn in inches (set its units to Inches)";
        if (Near(1.0 / 12)) return "the civil distances are 1/12 of the model's: the drawing is being read in inches but is drawn in feet (set its units to Feet)";
        if (Near(3.28084)) return "the civil distances are 3.28 times the model's: the drawing is in feet but is being read as metres (set its units to Feet)";
        if (Near(1 / 3.28084)) return "the civil distances are 0.305 times the model's: the drawing is in metres but is being read as feet (set its units to Metres)";
        if (Near(304.8)) return "the civil distances are 304.8 times the model's: the drawing is in millimetres (set its units to Millimetres)";
        return $"the civil distance is {ratio:0.###} times the model's: the picks do not match, or the drawing is not at full size";
    }

    /// <summary>
    /// Whether a linked drawing lands on the model: null when it does, otherwise what is wrong. A
    /// drawing whose nearest line is a mile from the building was linked before the survey point
    /// was set (ALIGNCIVIL sets it).
    /// </summary>
    public static string? Check(Project p, CivilLink link, CivilData data, Box3 model)
    {
        if (model.IsEmpty || data.Linework.Count == 0 && data.Points.Count == 0) return null;
        var box = Box3.Empty;
        foreach (var l in data.Linework) foreach (var v in l.Points) box = box.Include(CivilOverlay.ToModel(p, link, v));
        foreach (var (_, pos, _) in data.Points) box = box.Include(CivilOverlay.ToModel(p, link, pos));
        if (box.IsEmpty) return null;
        double dx = Math.Max(0, Math.Max(box.Min.X - model.Max.X, model.Min.X - box.Max.X));
        double dy = Math.Max(0, Math.Max(box.Min.Y - model.Max.Y, model.Min.Y - box.Max.Y));
        double gap = Math.Sqrt(dx * dx + dy * dy);
        if (gap < 1000) return null;
        return $"{System.IO.Path.GetFileName(link.Path)} lands {gap:N0} ft from the building: the project's survey point is not set to the site. ALIGNCIVIL lines them up from two points.";
    }
}
