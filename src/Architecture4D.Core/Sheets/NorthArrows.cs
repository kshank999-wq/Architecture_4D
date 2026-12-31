using Architecture4D.Core.Geometry;

namespace Architecture4D.Core.Sheets;

/// <summary>The north arrows a sheet can carry - the same six Civil Survey 4D offers - chosen once in the office preferences.</summary>
public enum NorthArrowStyle { Survey, Classic, CompassRose, Needle, Modern, Star }

/// <summary>
/// North arrows drawn onto a sheet: north up, then turned as one - lettering and all - to where true north lies on
/// the sheet. A plan is drawn with the model's +Y (project north) up the paper, so true north lies the project's north
/// offset anticlockwise of up; the arrow is turned by exactly that and responds to every change of it.
/// </summary>
public static class NorthArrows
{
    /// <summary>Half the arrow's height on the paper, inches.</summary>
    public const double Half = 0.42;

    public static string Describe(NorthArrowStyle s) => s switch
    {
        NorthArrowStyle.Survey => "Survey arrow",
        NorthArrowStyle.Classic => "Classic ring and spear",
        NorthArrowStyle.CompassRose => "Compass rose",
        NorthArrowStyle.Needle => "Needle",
        NorthArrowStyle.Modern => "Modern band",
        NorthArrowStyle.Star => "Four-point star",
        _ => s.ToString(),
    };

    /// <summary>
    /// Draw an arrow centred at <paramref name="at"/> (sheet inches, Y up), turned anticlockwise by
    /// <paramref name="turnDegrees"/>, with the company's name in its middle.
    /// </summary>
    public static void Draw(SheetDrawing d, Vec2 at, double turnDegrees, NorthArrowStyle style, string? company, double half = Half)
    {
        double a = turnDegrees * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
        Vec2 P(double x, double y) => at + new Vec2((x * c - y * s) * half, (x * s + y * c) * half);
        void Poly(bool filled, params (double x, double y)[] pts) =>
            d.Lines.Add(new SheetLine(pts.Select(q => P(q.x, q.y)).ToList(), true, 0.5, Filled: filled));
        void Ring(double r, double weight = 0.5, bool fill = false, double gray = 0)
        {
            var pts = new List<Vec2>();
            for (int i = 0; i < 40; i++) { double t = i * Math.PI * 2 / 40; pts.Add(P(r * Math.Cos(t), r * Math.Sin(t))); }
            d.Lines.Add(new SheetLine(pts, true, weight, Gray: gray, Filled: fill));
        }
        void Point(double azimuth, double length, double width)
        {
            double b = azimuth * Math.PI / 180;
            (double, double) At(double along, double across) => (along * Math.Sin(b) + across * Math.Cos(b), along * Math.Cos(b) - across * Math.Sin(b));
            Poly(true, (0, 0), At(length, 0), At(width, width));
            Poly(false, (0, 0), At(length, 0), At(width, -width));
        }

        double disc;
        switch (style)
        {
            case NorthArrowStyle.Classic:
                Ring(0.75, 0.7);
                Poly(true, (0, 1.02), (0.17, 0.38), (0, 0.28));
                Poly(false, (0, 1.02), (-0.17, 0.38), (0, 0.28));
                disc = 0.40;
                break;
            case NorthArrowStyle.CompassRose:
                for (int i = 0; i < 4; i++) Point(45 + 90 * i, 0.62, 0.12);
                for (int i = 0; i < 4; i++) Point(90 * i, 1.0, 0.17);
                Ring(0.52);
                disc = 0.34;
                break;
            case NorthArrowStyle.Needle:
                Ring(0.80, 0.6); Ring(0.72, 0.4);
                Poly(true, (0, 1.0), (0.13, 0), (-0.13, 0));
                Poly(false, (0, -1.0), (0.13, 0), (-0.13, 0));
                disc = 0.36;
                break;
            case NorthArrowStyle.Modern:
                Ring(0.80, 0.5, fill: true);
                Ring(0.62, 0.3, fill: true, gray: 1);
                Poly(true, (0, 1.12), (0.26, 0.62), (-0.26, 0.62));
                disc = 0.58;
                break;
            case NorthArrowStyle.Star:
                for (int i = 0; i < 4; i++) Point(90 * i, 1.0, 0.22);
                disc = 0.30;
                break;
            default:
                Ring(0.775, 0.7);
                Poly(true, (0, 0.68), (0.26, -0.6), (0, -0.28));
                Poly(false, (0, 0.68), (-0.26, -0.6), (0, -0.28));
                disc = 0.24;
                break;
        }
        Text("N", 0, style == NorthArrowStyle.Modern ? 1.32 : 1.2, 0.17 * half / 0.75);

        if (!string.IsNullOrWhiteSpace(company))
        {
            Ring(disc, 0.1, fill: true, gray: 1);
            Ring(disc, 0.4);
            foreach (var (line, y, size) in Lines(company.Trim(), disc * half))
                Text(line, 0, y / half, size);
        }

        void Text(string text, double x, double y, double sizeIn)
        {
            // Centred on the point: the baseline a little below it, turned with the arrow.
            var baseline = P(x, y) + new Vec2(Math.Sin(a), -Math.Cos(a)) * (sizeIn * 0.35);
            d.Texts.Add(new SheetText(baseline, text, sizeIn * 72, TextAlign.Center, Bold: true, Angle: turnDegrees));
        }
    }

    /// <summary>
    /// The name in the middle, a line at a time with its height above the centre and its size, inches: on one line
    /// if it fits a disc this big, otherwise broken at the space nearest the middle and shrunk to fit.
    /// </summary>
    public static IEnumerable<(string Line, double Y, double Size)> Lines(string name, double discIn)
    {
        string[] lines = { name.ToUpperInvariant() };
        double Fit(string[] ls) => Math.Min(0.06, discIn * 1.7 / (Math.Max(1, ls.Max(l => l.Length)) * 0.6));
        if (Fit(lines) < 0.035 && name.Contains(' '))
        {
            int mid = name.Length / 2, best = -1;
            for (int i = 0; i < name.Length; i++)
                if (name[i] == ' ' && (best < 0 || Math.Abs(i - mid) < Math.Abs(best - mid))) best = i;
            lines = new[] { name[..best].Trim().ToUpperInvariant(), name[(best + 1)..].Trim().ToUpperInvariant() };
        }
        double size = Fit(lines);
        double top = (lines.Length - 1) * size * 0.6;
        for (int i = 0; i < lines.Length; i++) yield return (lines[i], top - i * size * 1.2, size);
    }
}
