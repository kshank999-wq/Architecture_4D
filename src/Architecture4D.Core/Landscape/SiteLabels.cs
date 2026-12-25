using System.Globalization;
using Architecture4D.Core.Annotation;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;
using Architecture4D.Core.Sheets;

namespace Architecture4D.Core.Landscape;

/// <summary>
/// The words a grading and irrigation plan carries without being placed by hand: spot elevations,
/// slope percentages, the elevation on each major contour, zone numbers at valves and the size of
/// each pipe.
/// </summary>
public static class SiteLabels
{
    private const double Size = 7;
    private static string F(double v, string fmt = "0.00") => v.ToString(fmt, CultureInfo.InvariantCulture);

    public static void Draw(Project p, Guid levelId, double fpi, AnnotationGraphics g)
    {
        double h = Size / 72 * fpi;
        var s = SiteSurface.For(p);
        var lowest = p.Levels.OrderBy(l => l.Elevation).FirstOrDefault()?.Id;
        if (s != null && levelId == lowest)
        {
            foreach (var c in s.ProposedContours.Concat(s.Terrain.ShowExisting ? s.ExistingContours.Where(x => !s.ProposedContours.Any()) : Enumerable.Empty<Contour>()).Where(c => c.Major && c.Points.Count >= 2))
            {
                var (at, ang) = Middle(c.Points);
                g.Texts.Add(new AnnoText(s.Terrain.Id, at, F(c.Level, "0.#"), h, Size, Upright(ang), TextAlign.Center));
            }
            if (s.Terrain.ShowExisting && s.ProposedContours.Count > 0)
                foreach (var c in s.ExistingContours.Where(c => c.Major && c.Points.Count >= 2))
                {
                    var (at, ang) = Middle(c.Points);
                    g.Texts.Add(new AnnoText(s.Terrain.Id, at, "(" + F(c.Level, "0.#") + ")", h * 0.9, Size * 0.9, Upright(ang), TextAlign.Center));
                }
        }
        foreach (var e in p.Elements.Where(e => e.LevelId == levelId))
        {
            switch (e)
            {
                case SpotElevation sp when s != null:
                {
                    var at = sp.Location + new Vec2(0.4 * fpi / 12, 0.4 * fpi / 12);
                    if (s.ProposedAt(sp.Location) is { } fg) g.Texts.Add(new AnnoText(sp.Id, at, "FG " + s.Terrain.Format(fg), h, Size, 0, TextAlign.Left, Bold: true));
                    if (s.ExistingAt(sp.Location) is { } eg && s.ProposedAt(sp.Location) is { } fg2 && Math.Abs(eg - fg2) > 0.005)
                        g.Texts.Add(new AnnoText(sp.Id, at - new Vec2(0, h * 1.3), "EG " + s.Terrain.Format(eg), h, Size, 0, TextAlign.Left));
                    break;
                }
                case SlopeArrow sa when sa.Slope(p) is { } v:
                {
                    var mid = (sa.Start + sa.End) / 2;
                    var d = sa.End - sa.Start;
                    double ang = Math.Atan2(d.Y, d.X) * 180 / Math.PI;
                    g.Texts.Add(new AnnoText(sa.Id, mid + d.Normalized().Perp * (h * 0.4), F(v.percent, "0.0") + "%", h, Size, Upright(ang), TextAlign.Center));
                    break;
                }
                case IrrigationEquipment eq when eq.Kind is EquipmentKind.ZoneValve or EquipmentKind.DripValveKit:
                    g.Texts.Add(new AnnoText(eq.Id, eq.Location + new Vec2(0.7, 0.5), $"Z{eq.Zone} {IrrigationCatalog.SizeLabel(eq.Size)}", h, Size, 0, TextAlign.Left, Bold: true));
                    break;
                case IrrigationEquipment { Kind: EquipmentKind.Controller } ctl:
                    g.Texts.Add(new AnnoText(ctl.Id, ctl.Location + new Vec2(0.7, 0.5), $"CONTROLLER ({ctl.Stations} STA.)", h, Size, 0, TextAlign.Left));
                    break;
                case IrrigationEquipment { Kind: EquipmentKind.Backflow } bf:
                    g.Texts.Add(new AnnoText(bf.Id, bf.Location + new Vec2(0.9, 0.5), $"BACKFLOW / POC {F(bf.SupplyGpm, "0.#")} GPM", h, Size, 0, TextAlign.Left));
                    break;
                case IrrigationPipe pipe when pipe.Kind != PipeKind.DripLine && pipe.Path.Count >= 2:
                {
                    var (at, ang) = Middle(pipe.Path);
                    var label = IrrigationCatalog.SizeLabel(pipe.Size) + (pipe.Kind == PipeKind.Mainline ? " MAIN" : "");
                    var a = Upright(ang) * Math.PI / 180;
                    g.Texts.Add(new AnnoText(pipe.Id, at + new Vec2(-Math.Sin(a), Math.Cos(a)) * (h * 0.3), label, h * 0.9, Size * 0.9, Upright(ang), TextAlign.Center));
                    break;
                }
            }
        }
    }

    /// <summary>Text never reads upside down.</summary>
    private static double Upright(double deg)
    {
        deg %= 360; if (deg < 0) deg += 360;
        return deg > 90 && deg <= 270 ? deg - 180 : deg;
    }

    /// <summary>The point halfway along a polyline and the direction there.</summary>
    private static (Vec2 at, double angle) Middle(IReadOnlyList<Vec2> pts)
    {
        double total = 0;
        for (int i = 0; i + 1 < pts.Count; i++) total += pts[i].DistanceTo(pts[i + 1]);
        double half = total / 2, run = 0;
        for (int i = 0; i + 1 < pts.Count; i++)
        {
            double l = pts[i].DistanceTo(pts[i + 1]);
            if (run + l >= half && l > 1e-9)
            {
                var d = pts[i + 1] - pts[i];
                return (pts[i] + d * ((half - run) / l), Math.Atan2(d.Y, d.X) * 180 / Math.PI);
            }
            run += l;
        }
        return (pts[0], 0);
    }
}
