using System.Globalization;
using System.Text.RegularExpressions;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Units;

namespace Architecture4D.Core.Interop;

/// <summary>A note or dimension of a Civil Survey 4D drawing, as its data file keeps it: kind, defining points (survey feet), text.</summary>
public sealed record CivilNote(string Kind, IReadOnlyList<Vec3> Points, string Text, double Rotation, string Layer, string Color);

/// <summary>
/// Civil Survey 4D's notes and dimensions, drawn in architectural units (Link CAD).
///
/// Civil keeps a dimension as its points and works its figure out every time it draws it, in
/// decimal feet. Its DXF carries only a picture of it (lines and text marked VXNOTE), which is
/// skipped. Here each dimension is measured again from its points, the way Civil measures it,
/// and lettered in feet and inches. So a 125.43' lot line reads 125'-5 3/16" in this program and
/// 125.43' in Civil, from the same two points in the same survey coordinates. Typed notes are
/// translated by <see cref="CivilLabels"/>.
/// </summary>
public static class CivilNotes
{
    /// <summary>The measured figure of a dimension, in feet, as Civil measures it; null for kinds that do not measure a length.</summary>
    public static double? Length(CivilNote n)
    {
        var p = n.Points;
        switch (n.Kind)
        {
            case "LinearDim" or "AlignedDim" when p.Count >= 2:
            {
                var d = p[1].XY - p[0].XY;
                var axis = n.Kind == "AlignedDim" ? d.Normalized() : Math.Abs(d.X) >= Math.Abs(d.Y) ? new Vec2(1, 0) : new Vec2(0, 1);
                return Math.Abs(d.Dot(axis));
            }
            case "RadialDim" when p.Count >= 2: return (p[1].XY - p[0].XY).Length;
            case "DiameterDim" when p.Count >= 2: return (p[1].XY - p[0].XY).Length * 2;
            case "BearingDistance" when p.Count >= 2: return (p[1].XY - p[0].XY).Length;
            default: return null;
        }
    }

    /// <summary>A quadrant bearing between two survey points (N 45°12'30" E).</summary>
    public static string Bearing(Vec2 a, Vec2 b)
    {
        var d = b - a;
        double az = Math.Atan2(d.X, d.Y) * 180 / Math.PI; // from north, clockwise
        if (az < 0) az += 360;
        string ns = az <= 90 || az >= 270 ? "N" : "S", ew = az < 180 ? "E" : "W";
        double q = az <= 90 ? az : az < 180 ? 180 - az : az < 270 ? az - 180 : 360 - az;
        int deg = (int)q; double mf = (q - deg) * 60; int min = (int)mf; int sec = (int)Math.Round((mf - min) * 60);
        if (sec == 60) { sec = 0; min++; }
        if (min == 60) { min = 0; deg++; }
        return $"{ns} {deg:00}°{min:00}'{sec:00}\" {ew}";
    }

    /// <summary>The lines and labels a civil note draws as, in survey feet, with civil and architectural texts.</summary>
    public static (List<CivilLine> lines, List<CivilLabel> labels) Draw(CivilNote n, UnitSystem system)
    {
        var lines = new List<CivilLine>();
        var labels = new List<CivilLabel>();
        string F(double ft) => Units.Length.Format(ft, system);
        string Dec(double ft) => ft.ToString("0.00", CultureInfo.InvariantCulture) + "'";
        var p = n.Points;
        if (p.Count == 0) return (lines, labels);

        if (n.Kind is "LinearDim" or "AlignedDim" && p.Count >= 3 && Length(n) is { } len)
        {
            var d = p[1].XY - p[0].XY;
            var axis = n.Kind == "AlignedDim" ? d.Normalized() : Math.Abs(d.X) >= Math.Abs(d.Y) ? new Vec2(1, 0) : new Vec2(0, 1);
            var normal = axis.Perp;
            // the dimension line passes through the third point, along the axis
            Vec2 OnLine(Vec2 q) => q + normal * (p[2].XY - q).Dot(normal);
            var a = OnLine(p[0].XY); var b = OnLine(p[1].XY);
            double z = p[0].Z;
            lines.Add(new CivilLine(n.Layer, n.Color, new[] { p[0].XY.At(z), a.At(z) }, false));
            lines.Add(new CivilLine(n.Layer, n.Color, new[] { p[1].XY.At(z), b.At(z) }, false));
            lines.Add(new CivilLine(n.Layer, n.Color, new[] { a.At(z), b.At(z) }, false));
            // ticks at the ends, as architecture draws them
            var tick = (axis + normal).Normalized() * 0.75;
            foreach (var e in new[] { a, b }) lines.Add(new CivilLine(n.Layer, n.Color, new[] { (e - tick).At(z), (e + tick).At(z) }, false));
            double rot = Math.Atan2(axis.Y, axis.X) * 180 / Math.PI;
            if (rot > 90.0001 || rot < -89.9999) rot += 180;
            labels.Add(new CivilLabel(n.Layer, n.Color, ((a + b) * 0.5 + normal * 0.4).At(z), rot, Dec(len), F(len)));
            return (lines, labels);
        }
        if (n.Kind == "BearingDistance" && p.Count >= 2)
        {
            double run = (p[1].XY - p[0].XY).Length;
            var mid = (p[0].XY + p[1].XY) * 0.5;
            var u = (p[1].XY - p[0].XY).Normalized();
            double rot = Math.Atan2(u.Y, u.X) * 180 / Math.PI;
            if (rot > 90.0001 || rot < -89.9999) rot += 180;
            string bearing = Bearing(p[0].XY, p[1].XY);
            labels.Add(new CivilLabel(n.Layer, n.Color, mid.At(p[0].Z), rot, $"{bearing}  {Dec(run)}", $"{bearing}  {F(run)}"));
            return (lines, labels);
        }
        if (n.Kind is "RadialDim" or "DiameterDim" && Length(n) is { } r)
        {
            lines.Add(new CivilLine(n.Layer, n.Color, new[] { p[0], p[1] }, false));
            string pre = n.Kind == "RadialDim" ? "R" : "Ø";
            labels.Add(new CivilLabel(n.Layer, n.Color, p[1], 0, pre + Dec(r), pre + F(r)));
            return (lines, labels);
        }
        // a leader runs from its first point to the text at its last
        if (n.Kind is "Leader" or "ConstructionNote" or "PointLabel" && p.Count >= 2)
            lines.Add(new CivilLine(n.Layer, n.Color, p.ToList(), false));
        if (n.Text.Trim().Length > 0)
        {
            var at = n.Kind is "Leader" or "ConstructionNote" or "PointLabel" ? p[^1] : p[0];
            labels.Add(new CivilLabel(n.Layer, n.Color, at, n.Rotation, n.Text, CivilLabels.Architectural(n.Text, 1, system)));
        }
        return (lines, labels);
    }
}
