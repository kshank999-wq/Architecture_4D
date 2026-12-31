using Architecture4D.Core.Annotation;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;
using Architecture4D.Core.Sheets;

namespace Architecture4D.Core.Views;

/// <summary>
/// Section marks drawn on plans (DOC-03): for every section placed on a sheet, its cut line with a
/// head at each end showing the view number over the sheet number and an arrow the way it looks.
/// Sizes are on paper, so the graphics come back in model feet for a given scale.
/// </summary>
public static class ViewMarks
{
    /// <summary>Every section on the project's sheets, with the sheet it is on.</summary>
    public static IEnumerable<(Sheet sheet, Viewport view)> Sections(Project p) =>
        p.Sheets.SelectMany(s => s.Viewports.Where(v => v.Kind == ViewportKind.Section && v.SectionStart != null && v.SectionEnd != null).Select(v => (s, v)));

    public static AnnotationGraphics Draw(Project p, double feetPerInch)
    {
        var g = new AnnotationGraphics();
        foreach (var (sheet, vp) in Sections(p))
        {
            Vec2 a = vp.SectionStart!.Value, b = vp.SectionEnd!.Value;
            var d = b - a;
            if (d.Length < 1e-6) continue;
            var u = d.Normalized();
            var look = u.Perp;
            double r = 0.2 * feetPerInch;
            // the cut line, long dashes (drawn as pieces so every output can show it)
            double dash = 0.5 * feetPerInch, gap = 0.12 * feetPerInch, len = d.Length;
            for (double s = 0; s < len; s += dash + gap)
                g.Lines.Add(new AnnoLine(vp.Id, new[] { a + u * s, a + u * Math.Min(len, s + dash) }, false, 0.6));
            foreach (var (end, outward) in new[] { (a, -u), (b, u) })
            {
                var c = end + outward * r;
                g.Lines.Add(new AnnoLine(vp.Id, Circle(c, r), true, 0.6));
                // the arrow: a filled triangle standing on the circle, on the side the view looks to
                var tip = c + look * (r * 1.75);
                g.Lines.Add(new AnnoLine(vp.Id, new[] { c + u * (r * 0.714) + look * (r * 0.7), tip, c - u * (r * 0.714) + look * (r * 0.7) }, true, 0.4, Filled: true));
                g.Lines.Add(new AnnoLine(vp.Id, new[] { c - new Vec2(r, 0), c + new Vec2(r, 0) }, false, 0.4));
                double h = 7.0 / 72 * feetPerInch;
                g.Texts.Add(new AnnoText(vp.Id, c + new Vec2(0, 0.04 * feetPerInch), vp.Number.ToString(), h, 7, 0, TextAlign.Center, Bold: true));
                g.Texts.Add(new AnnoText(vp.Id, c - new Vec2(0, 0.04 * feetPerInch + h * 0.75), sheet.Number, h * 0.85, 6, 0, TextAlign.Center));
            }
        }
        return g;
    }

    private static List<Vec2> Circle(Vec2 c, double r)
    {
        var pts = new List<Vec2>();
        for (int i = 0; i < 32; i++) { double t = i * Math.PI * 2 / 32; pts.Add(c + new Vec2(Math.Cos(t), Math.Sin(t)) * r); }
        return pts;
    }
}
