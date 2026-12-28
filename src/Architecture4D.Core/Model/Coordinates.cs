using System.Globalization;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Units;

namespace Architecture4D.Core.Model;

/// <summary>How positions are shown: survey easting and northing, or distances from the project center along the building's axes.</summary>
public enum CoordinateMode { Survey, Project }

/// <summary>
/// The one coordinate system both programs share is the survey's: every position is shown as an
/// easting, northing and elevation on it. The project center is a working point on top of it: in
/// Project mode positions read as distances east/west and north/south of the center (along the
/// building's axes), which is easier to work in than seven-digit survey numbers.
/// </summary>
public static class Coordinates
{
    public static string N(double v) => v.ToString("#,##0.000", CultureInfo.InvariantCulture);

    /// <summary>
    /// The status bar's reading, the same in Civil Survey 4D: survey <c>E 5020.0560, N 10018.6740</c> (four places,
    /// no thousands separators), or project <c>P  x, y</c> - signed distances east and north of the project center
    /// along project north, in the program's length format.
    /// </summary>
    public static string Format(Project p, Vec2 model, CoordinateMode mode)
    {
        if (mode == CoordinateMode.Project)
        {
            var d = model - (p.Location.Center ?? new Vec2(0, 0));
            return $"P  {Length.Format(d.X, p.Units)}, {Length.Format(d.Y, p.Units)}";
        }
        var s = p.Location.ToSurvey(new Vec3(model.X, model.Y, 0));
        return $"E {F4(s.X)}, N {F4(s.Y)}";
    }

    public static string F4(double v) => v.ToString("F4", CultureInfo.InvariantCulture);

    /// <summary>Project north, degrees clockwise of true north (Civil Survey 4D's NorthOffset): the model's +Y turned back by the angle to north.</summary>
    public static double ProjectNorth(ProjectLocation loc) { double a = -loc.AngleToNorth % 360; return a < 0 ? a + 360 : a; }

    /// <summary>A direction, degrees clockwise of north, as a quadrant bearing: N 12°30'00" E.</summary>
    public static string Bearing(double clockwise)
    {
        double a = (clockwise % 360 + 360) % 360;
        if (a < 1e-9 || 360 - a < 1e-9) return "North";
        if (Math.Abs(a - 90) < 1e-9) return "East";
        if (Math.Abs(a - 180) < 1e-9) return "South";
        if (Math.Abs(a - 270) < 1e-9) return "West";
        (string ns, double d, string ew) = a < 90 ? ("N", a, "E") : a < 180 ? ("S", 180 - a, "E") : a < 270 ? ("S", a - 180, "W") : ("N", 360 - a, "W");
        long secs = (long)Math.Round(d * 3600);
        return $"{ns} {secs / 3600}°{secs / 60 % 60:00}'{secs % 60:00}\" {ew}";
    }

    /// <summary>A survey elevation for a model height.</summary>
    public static string Elevation(Project p, double modelZ) => N(p.Location.SurveyPointOfOrigin.Z + modelZ);

    /// <summary>
    /// Widens a view's extents so that a point sits at its middle: the drawing then lands with that
    /// point at the viewport's center, the same on every sheet.
    /// </summary>
    public static (Vec2 min, Vec2 max) CenterOn((Vec2 min, Vec2 max) e, Vec2 c, bool x = true, bool y = true)
    {
        double hx = Math.Max(c.X - e.min.X, e.max.X - c.X), hy = Math.Max(c.Y - e.min.Y, e.max.Y - c.Y);
        return (new Vec2(x ? c.X - hx : e.min.X, y ? c.Y - hy : e.min.Y), new Vec2(x ? c.X + hx : e.max.X, y ? c.Y + hy : e.max.Y));
    }

    /// <summary>The middle of the building: the floors and walls of its lowest storey, or of everything if it has none.</summary>
    public static Vec2? BuildingCenter(Document doc)
    {
        var p = doc.Project;
        var pts = doc.All().Where(x => x.element is Wall or Floor or Roof).SelectMany(x => x.geometry.Plan.SelectMany(c => c.Points)).ToList();
        if (pts.Count == 0) pts = doc.All().SelectMany(x => x.geometry.Plan.SelectMany(c => c.Points)).ToList();
        if (pts.Count == 0) return null;
        return new Vec2((pts.Min(q => q.X) + pts.Max(q => q.X)) / 2, (pts.Min(q => q.Y) + pts.Max(q => q.Y)) / 2);
    }
}
