using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;
using Architecture4D.Core.Sheets;

namespace Architecture4D.Core.Annotation;

/// <summary>
/// The notes a framing plan carries, lettered as drafters letter them: the ceiling joists over a room
/// ("2X6 CLG. JOISTS @ 16" O.C."), and over a floor the structure above it - the floor joists of the level
/// above and the beams that carry them ("BEAM ABOVE").
/// </summary>
public static class FramingLabels
{
    private const double Size = 7;

    public static void Draw(Project p, Guid levelId, double fpi, AnnotationGraphics g)
    {
        double h = Size / 72 * fpi;
        if (p.LayerShown(DrawingLayers.CeilingFraming))
            foreach (var c in p.Elements.OfType<Ceiling>().Where(c => c.LevelId == levelId && c.JoistSize.Trim().Length > 0 && c.Boundary.Count >= 3))
                if (Framing.Joists.Depth(c.JoistSize) != null)
                {
                    var at = Polygon.Centroid(c.Boundary) + new Vec2(0, -h * 2.2);
                    g.Texts.Add(new AnnoText(c.Id, at, Framing.Joists.Note(c.JoistSize, c.JoistSpacing, "CLG. JOISTS"), h, Size, 0, TextAlign.Center));
                }
        if (!p.LayerShown(DrawingLayers.StructureAbove)) return;
        var levels = p.Levels.OrderBy(l => l.Elevation).ToList();
        int i = levels.FindIndex(l => l.Id == levelId);
        if (i < 0 || i + 1 >= levels.Count) return;
        var above = levels[i + 1].Id;
        foreach (var f in p.Elements.OfType<Floor>().Where(f => f.LevelId == above && f.Boundary.Count >= 3))
            if (f.Joists(p) is { } size)
            {
                var at = Polygon.Centroid(f.Boundary) + new Vec2(0, h * 4.5);
                g.Texts.Add(new AnnoText(f.Id, at, Framing.Joists.Note(size, f.JoistSpacing, "FLOOR JOISTS ABOVE"), h, Size, 0, TextAlign.Center));
            }
        foreach (var b in p.Elements.OfType<Beam>().Where(b => b.LevelId == above))
        {
            var d = b.End - b.Start;
            if (d.Length < 1e-6) continue;
            double ang = Math.Atan2(d.Y, d.X) * 180 / Math.PI;
            if (ang > 90 || ang <= -90) ang += 180;
            var mid = (b.Start + b.End) / 2 + d.Normalized().Perp * (h * 1.1);
            string what = string.IsNullOrWhiteSpace(b.Designation) ? "BEAM ABOVE" : $"{b.Designation} BEAM ABOVE";
            g.Texts.Add(new AnnoText(b.Id, mid, what.ToUpperInvariant(), h, Size, ang, TextAlign.Center));
        }
    }
}

/// <summary>Rain barrels and cisterns labelled with their capacity; rain gardens with their area.</summary>
public static class StormLabels
{
    public static void Draw(Project p, Guid levelId, double fpi, AnnotationGraphics g)
    {
        if (!p.LayerShown("C-STRM")) return;
        double h = 6.5 / 72 * fpi;
        foreach (var t in p.Elements.OfType<Landscape.RainwaterTank>().Where(t => t.LevelId == levelId))
            if (Landscape.LowImpact.Size(t.Size) is { } s)
                g.Texts.Add(new AnnoText(t.Id, t.Location + new Vec2(0, -s.Diameter / 2 - h * 1.6), $"{(s.Kind == Landscape.StorageKind.Cistern ? "CISTERN" : "RAIN BARREL")} {s.Gallons * Math.Max(1, t.Count):0} GAL", h, 6.5, 0, TextAlign.Center));
        foreach (var r in p.Elements.OfType<Landscape.RainGarden>().Where(r => r.LevelId == levelId && r.Boundary.Count >= 3))
            g.Texts.Add(new AnnoText(r.Id, Polygon.Centroid(r.Boundary), $"RAIN GARDEN, {r.PondingDepth * 12:0}\" PONDING", h, 6.5, 0, TextAlign.Center));
    }
}

/// <summary>Pipes and ducts labelled at their longest length: size and system ("3/4\" CW", "8\"Ø SA").</summary>
public static class MepLabels
{
    public static void Draw(Project p, Guid levelId, double fpi, AnnotationGraphics g)
    {
        double h = 6 / 72.0 * fpi;
        foreach (var r in p.Elements.OfType<Mep.MepRun>().Where(r => r.LevelId == levelId && r.Points.Count >= 2))
        {
            if (!p.LayerShown(DrawingLayers.Of(r)) || r.Spec.Kind == Mep.MepKind.Cable) continue;
            int best = 1; double len = 0;
            for (int i = 1; i < r.Points.Count; i++) { double l = r.Points[i].XY.DistanceTo(r.Points[i - 1].XY); if (l > len) { len = l; best = i; } }
            if (len < 2) continue;
            var a = r.Points[best - 1].XY; var b = r.Points[best].XY;
            var d = (b - a).Normalized();
            double ang = Math.Atan2(d.Y, d.X) * 180 / Math.PI;
            if (ang > 90 || ang <= -90) ang += 180;
            string size = r.Rectangular ? $"{r.DuctWidth:0}x{r.DuctHeight:0}" : r.Spec.Kind == Mep.MepKind.Duct ? $"{r.Size:0}\"Ø" : Mep.MepCatalog.SizeName(r.Size, r.Spec.Kind);
            g.Texts.Add(new AnnoText(r.Id, (a + b) / 2 + d.Perp * (r.Radius + h * 0.8), $"{size} {Mep.MepCatalog.Abbrev(r.System)}", h, 6, ang, TextAlign.Center));
        }
    }
}

/// <summary>"UP 16R" at the foot of a stair on its own floor, "DN 16R" at its head on the floor above.</summary>
public static class StairLabels
{
    private const double Size = 8;

    public static void Draw(Project p, Guid levelId, double fpi, AnnotationGraphics g)
    {
        if (!p.LayerShown("A-FLOR-STRS")) return;
        double h = Size / 72 * fpi;
        var levels = p.Levels.OrderBy(l => l.Elevation).ToList();
        int i = levels.FindIndex(l => l.Id == levelId);
        foreach (var s in p.Elements.OfType<Stair>())
        {
            bool own = s.LevelId == levelId, fromBelow = i > 0 && s.LevelId == levels[i - 1].Id;
            if (!own && !fromBelow) continue;
            var (n, _, run) = s.Layout(p);
            double a = s.Rotation * Math.PI / 180;
            var along = new Vec2(Math.Cos(a), Math.Sin(a)); var across = along.Perp;
            var centre = s.Start + across * (s.Width / 2);
            var at = own ? centre - along * (h * 1.6) : centre + along * (run + h * 1.6);
            double ang = s.Rotation;
            if (ang > 90 && ang <= 270) ang -= 180;
            g.Texts.Add(new AnnoText(s.Id, at - new Vec2(0, h * 0.4), $"{(own ? "UP" : "DN")} {n}R", h, Size, 0, TextAlign.Center, Bold: true));
        }
    }
}
