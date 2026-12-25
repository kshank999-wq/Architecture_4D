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

    public static string Format(Project p, Vec2 model, CoordinateMode mode)
    {
        if (mode == CoordinateMode.Project)
        {
            var c = p.Location.Center ?? new Vec2(0, 0);
            var d = model - c;
            return $"{(d.X < 0 ? "W" : "E")} {Length.Format(Math.Abs(d.X), p.Units)}   {(d.Y < 0 ? "S" : "N")} {Length.Format(Math.Abs(d.Y), p.Units)}"
                   + (p.Location.Center == null ? "  (from the model origin: set a project center)" : $"  from {p.Location.CenterName}");
        }
        var s = p.Location.ToSurvey(new Vec3(model.X, model.Y, 0));
        return $"E {N(s.X)}   N {N(s.Y)}";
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
