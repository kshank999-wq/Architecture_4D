using System.Globalization;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Views;

/// <summary>Something to draw on a wall section, in inches (x across the drawing, y up).</summary>
public abstract record SectionPrim;
public sealed record SectionRect(double X0, double Y0, double X1, double Y1, string Fill, string Stroke = "#202020") : SectionPrim;
public sealed record SectionLine(double X0, double Y0, double X1, double Y1, string Stroke = "#202020", double Weight = 1, bool Dashed = false) : SectionPrim;
public enum TextAnchor { Left, Right, Center }
public sealed record SectionText(double X, double Y, string Text, double Size = 9, TextAnchor Anchor = TextAnchor.Left, bool Bold = false) : SectionPrim;

/// <summary>A drawing: its shapes and the box they fill, inches.</summary>
public sealed class SectionDrawing
{
    public List<SectionPrim> Items { get; } = new();
    public double MinX = double.MaxValue, MinY = double.MaxValue, MaxX = double.MinValue, MaxY = double.MinValue;
    /// <summary>The layers drawn, exterior first, with the band each fills across the drawing.</summary>
    public List<(AssemblyLayer layer, double x0, double x1)> Bands { get; } = new();

    internal void Add(SectionPrim p)
    {
        Items.Add(p);
        switch (p)
        {
            case SectionRect r: Grow(r.X0, r.Y0); Grow(r.X1, r.Y1); break;
            case SectionLine l: Grow(l.X0, l.Y0); Grow(l.X1, l.Y1); break;
            case SectionText t:
                double w = t.Text.Length * t.Size * 0.55 / 7.2; // rough width at the drawing's 7.2 px/in
                Grow(t.Anchor == TextAnchor.Right ? t.X - w : t.Anchor == TextAnchor.Center ? t.X - w / 2 : t.X, t.Y - t.Size / 7.2);
                Grow(t.Anchor == TextAnchor.Left ? t.X + w : t.Anchor == TextAnchor.Center ? t.X + w / 2 : t.X, t.Y + t.Size / 7.2);
                break;
        }
    }

    private void Grow(double x, double y)
    {
        MinX = Math.Min(MinX, x); MinY = Math.Min(MinY, y);
        MaxX = Math.Max(MaxX, x); MaxY = Math.Max(MaxY, y);
    }
}

/// <summary>
/// Drawings of a wall assembly (WALL-01): its profile (cut across, as in plan, with the studs at
/// their spacing) and its section (cut vertically, the bottom of the wall on what it sits on and
/// the top at its plates), each layer labelled with its real thickness. Layers too thin to see at
/// the drawing's scale (membranes, paint) are drawn at a minimum width so they can be told apart.
/// </summary>
public static class WallSection
{
    /// <summary>The narrowest a layer is drawn, inches.</summary>
    public const double MinBand = 0.18;

    /// <summary>Feet-and-inches for a thickness in inches: 7/8", 5-1/2", 0.004".</summary>
    public static string Inches(double inches)
    {
        if (inches < 1.0 / 32 - 1e-9) return inches.ToString("0.###", CultureInfo.InvariantCulture) + "\"";
        double whole = Math.Floor(inches + 1e-9);
        int n = (int)Math.Round((inches - whole) * 32);
        if (n == 32) { whole += 1; n = 0; }
        string frac = "";
        if (n > 0)
        {
            int d = 32;
            while (n % 2 == 0) { n /= 2; d /= 2; }
            frac = $"{n}/{d}";
        }
        if (whole == 0) return (frac.Length > 0 ? frac : "0") + "\"";
        string feet = whole >= 12 ? $"{(int)(whole / 12)}'-" : "";
        double inch = whole % 12;
        return feet + inch.ToString("0", CultureInfo.InvariantCulture) + (frac.Length > 0 ? "-" + frac : "") + "\"";
    }

    /// <summary>Stud spacing as it is said: 16", 19.2", 24".</summary>
    public static string Spacing(double inches) => inches.ToString("0.#", CultureInfo.InvariantCulture) + "\"";

    private static (List<(AssemblyLayer layer, double x0, double x1)> bands, double width) Bands(AssemblyType a)
    {
        var bands = new List<(AssemblyLayer, double, double)>();
        double x = 0;
        foreach (var l in a.Layers)
        {
            double w = Math.Max(l.Thickness * 12, MinBand);
            bands.Add((l, x, x + w));
            x += w;
        }
        return (bands, x);
    }

    /// <summary>
    /// The wall cut across, as in plan: a length of wall with the exterior face at the top, every
    /// layer a band, the studs at their spacing in the stud layer, and each layer named at the side.
    /// </summary>
    public static SectionDrawing Profile(AssemblyType a, Func<string, string> color, double lengthInches = 40, Func<AssemblyLayer, string>? layerColor = null)
    {
        _layerColor = layerColor;
        var d = new SectionDrawing();
        var (bands, width) = Bands(a);
        var spec = a.Framing;
        double? studDepth = Framing.WallFraming.StudDepth(a);
        int studLayer = a.Layers.FindIndex(l => l.Function == LayerFunction.Structure);
        // y across the wall: the exterior face at y = width, the interior face at 0
        for (int i = 0; i < bands.Count; i++)
        {
            var (l, x0, x1) = bands[i];
            double y1 = width - x0, y0 = width - x1;
            d.Bands.Add((l, x0, x1));
            d.Add(new SectionRect(0, y0, lengthInches, y1, Fill(l, color), "#303030"));
            if (i == studLayer && studDepth != null)
            {
                if (l.Material.StartsWith("Insulation", StringComparison.OrdinalIgnoreCase)) Batt(d, 0, y0, lengthInches, y1);
                double spacing = spec?.Spacing ?? 16, w = spec?.IsSteel == true ? 1.625 : 1.5;
                for (double c = 0; c <= lengthInches + 1e-6; c += spacing)
                {
                    double s0 = Math.Max(0, c - w / 2), s1 = Math.Min(lengthInches, c + w / 2);
                    if (s1 - s0 < 0.2) continue;
                    if (spec?.IsSteel == true)
                    {
                        // a C-stud: web across the wall and two flanges
                        d.Add(new SectionRect(s0, y0, s1, y1, "#FFFFFF", "#FFFFFF"));
                        d.Add(new SectionLine(s0, y0, s0, y1, "#404850", 1.6));
                        d.Add(new SectionLine(s0, y0, s1, y0, "#404850", 1.6));
                        d.Add(new SectionLine(s0, y1, s1, y1, "#404850", 1.6));
                    }
                    else
                    {
                        d.Add(new SectionRect(s0, y0, s1, y1, color("Wood Stud"), "#303030"));
                        d.Add(new SectionLine(s0, y0, s1, y1, "#6B5030", 0.6));
                        d.Add(new SectionLine(s0, y1, s1, y0, "#6B5030", 0.6));
                    }
                }
            }
            else Hatch(d, l, 0, y0, lengthInches, y1);
        }
        d.Add(new SectionText(-1.5, width + 1.2, "EXTERIOR", 8, TextAnchor.Left, true));
        d.Add(new SectionText(-1.5, -1.6, "INTERIOR", 8, TextAnchor.Left, true));
        Labels(d, bands, lengthInches + 3, l => width - (l.x0 + l.x1) / 2, width, horizontal: true, a);
        d.Add(new SectionText(lengthInches / 2, width + 3.2, $"{Inches(a.Thickness * 12)} overall", 9, TextAnchor.Center, true));
        return d;
    }

    /// <summary>
    /// The wall cut vertically, exterior on the left: the bottom 30" of the wall on its base
    /// (slab and footing with an anchored sill; a raised floor on a stem wall; or the floor below),
    /// a break, and the top 16" at its plates. Layers are labelled on the right.
    /// </summary>
    public static SectionDrawing Section(AssemblyType a, Func<string, string> color, Func<AssemblyLayer, string>? layerColor = null)
    {
        _layerColor = layerColor;
        var d = new SectionDrawing();
        var (bands, width) = Bands(a);
        var spec = a.Framing;
        bool stud = Framing.WallFraming.StudDepth(a) != null;
        bool steel = spec?.IsSteel == true;
        var on = spec?.Base ?? BaseConnection.SlabOnGrade;
        int studLayer = a.Layers.FindIndex(l => l.Function == LayerFunction.Structure);
        double fx0 = studLayer >= 0 ? bands[studLayer].x0 : 0, fx1 = studLayer >= 0 ? bands[studLayer].x1 : width;
        double pz = steel ? 1.25 : 1.5;
        string size = spec?.Size ?? (stud ? Framing.WallFraming.Nominal(a.Layers[studLayer].Thickness) : "");
        const double bottom = 30, topH = 16, gap = 6;
        double topY0 = bottom + gap, topY1 = topY0 + topH;
        string concrete = color("Concrete");

        // ---- what the wall sits on
        double wallFoot = 0;   // where the exterior layers stop below the floor line
        var notes = new List<(double x, double y, string text)>();
        switch (on)
        {
            case BaseConnection.SlabOnGrade:
            {
                double slab = 4, footW = Math.Max(12, fx1 - fx0 + 6), footD = 18;
                d.Add(new SectionRect(fx0, -slab, width + 30, 0, concrete));
                d.Add(new SectionRect(fx0, -footD, fx0 + footW, -slab, concrete));
                Stipple(d, fx0, -footD, width + 30, 0, -slab, fx0 + footW);
                d.Add(new SectionLine(fx0 + footW, -slab - 0.4, width + 30, -slab - 0.4, "#3F6E8C", 1, true));
                Grade(d, -30, fx0, -6);
                notes.Add((width + 20, -2, "4\" concrete slab on vapor retarder"));
                notes.Add((fx0 + 6, -12, $"Footing, {Inches(footW)} wide, {Inches(footD)} below slab"));
                notes.Add((-20, -6, "Finish grade, 6\" min. below slab"));
                if (stud)
                {
                    double bolt = (fx0 + fx1) / 2;
                    d.Add(new SectionLine(bolt, pz + 0.6, bolt, -9, "#202020", 1.4));
                    d.Add(new SectionLine(bolt - 1, -9, bolt + 0.4, -9, "#202020", 1.4));
                    notes.Add(((fx0 + fx1) / 2, pz / 2, steel ? $"Bottom track {Framing.WallFraming.SteelSize(Math.Max(fx1 - fx0, 2.5) / 12).Replace("S162", "T125")}, pinned to slab"
                                             : $"PT {size} sill plate, 1/2\" anchor bolts at {Inches(spec?.AnchorSpacing ?? 72)} o.c."));
                }
                break;
            }
            case BaseConnection.RaisedFloor:
            {
                double sub = 0.75, joist = 9.25, mud = 1.5, stem = 8, stemH = 24;
                double yJ1 = -sub, yJ0 = yJ1 - joist, yM0 = yJ0 - mud, yS0 = yM0 - stemH;
                d.Add(new SectionRect(fx0, yJ1, width + 30, 0, color("Sheathing - Plywood")));
                d.Add(new SectionRect(fx0, yJ0, fx0 + 1.5, yJ1, color("Wood Stud")));               // rim joist
                d.Add(new SectionRect(fx0 + 1.5, yJ0, width + 30, yJ1, Fade(color("Wood Stud"))));   // joist beyond
                d.Add(new SectionRect(fx0, yM0, fx0 + 5.5, yJ0, color("Wood - Pressure Treated")));  // mudsill
                X(d, fx0, yM0, fx0 + 5.5, yJ0);
                d.Add(new SectionRect(fx0, yS0, fx0 + stem, yM0, concrete));
                d.Add(new SectionRect(fx0 - 4, yS0 - 10, fx0 + stem + 4, yS0, concrete));
                Stipple(d, fx0 - 4, yS0 - 10, fx0 + stem + 4, yM0, yS0, fx0 + stem);
                Grade(d, -30, fx0, yM0 - 8);
                Grade(d, fx0 + stem, width + 30, yM0 - 18);
                d.Add(new SectionText(width + 14, yM0 - 14, "CRAWL SPACE", 7, TextAnchor.Center, true));
                double bolt = fx0 + 2.75;
                d.Add(new SectionLine(bolt, yJ0 + 0.6, bolt, yM0 - 8, "#202020", 1.4));
                wallFoot = yM0 + 0.5;   // sheathing and cladding lap the rim and mudsill
                notes.Add((width + 20, -sub / 2, "3/4\" plywood subfloor"));
                notes.Add((width + 20, (yJ0 + yJ1) / 2, "2x10 floor joists and rim joist"));
                notes.Add((fx0 + 3, (yM0 + yJ0) / 2, "PT 2x6 mudsill, 1/2\" anchor bolts at 6'-0\" o.c."));
                notes.Add((fx0 + 4, (yS0 + yM0) / 2, $"{Inches(stem)} concrete stem wall on footing"));
                notes.Add((-20, yM0 - 8, "Grade, 8\" min. below wood"));
                if (stud) notes.Add(((fx0 + fx1) / 2, pz / 2, steel ? "Bottom track on subfloor" : $"{size} bottom plate on subfloor"));
                break;
            }
            default:
            {
                double sub = 0.75, joist = 11.25;
                d.Add(new SectionRect(fx0, -sub, width + 30, 0, color("Sheathing - Plywood")));
                d.Add(new SectionRect(fx0, -sub - joist, fx0 + 1.5, -sub, color("Wood Stud")));
                d.Add(new SectionRect(fx0 + 1.5, -sub - joist, width + 30, -sub, Fade(color("Wood Stud"))));
                // the wall below, at its top plates
                double below = -sub - joist;
                foreach (var (l, x0, x1) in bands) d.Add(new SectionRect(x0, below - 10, x1, below, Fill(l, color), "#303030"));
                if (stud) for (int i = 0; i < 2; i++) { d.Add(new SectionRect(fx0, below - (i + 1) * pz, fx1, below - i * pz, color("Wood Stud"))); X(d, fx0, below - (i + 1) * pz, fx1, below - i * pz); }
                Break(d, -1, width + 1, below - 10);
                wallFoot = below - 10;
                notes.Add((width + 20, -sub / 2, "3/4\" subfloor"));
                notes.Add((width + 20, -sub - joist / 2, "2x12 floor joists and rim joist"));
                notes.Add(((fx0 + fx1) / 2, below - 2, "Wall below, at its top plates"));
                if (stud) notes.Add(((fx0 + fx1) / 2, pz / 2, steel ? "Bottom track on subfloor" : $"{size} bottom plate on subfloor"));
                break;
            }
        }

        // ---- the wall: bottom part and top part, every layer
        for (int i = 0; i < bands.Count; i++)
        {
            var (l, x0, x1) = bands[i];
            bool exterior = i < studLayer;
            double b0 = exterior ? Math.Min(0, wallFoot) : 0;
            d.Add(new SectionRect(x0, b0, x1, bottom, Fill(l, color), "#303030"));
            d.Add(new SectionRect(x0, topY0, x1, topY1, Fill(l, color), "#303030"));
            if (i == studLayer && stud)
            {
                if (l.Material.StartsWith("Insulation", StringComparison.OrdinalIgnoreCase)) { Batt(d, x0, pz, x1, bottom); Batt(d, x0, topY0, x1, topY1 - pz * (steel ? 1 : 2)); }
            }
            else { Hatch(d, l, x0, b0, x1, bottom); Hatch(d, l, x0, topY0, x1, topY1); }
        }
        if (stud)
        {
            // bottom plate (or track) and top plates, cut, with the lumber X
            string plateFill = on == BaseConnection.SlabOnGrade && !steel ? color("Wood - Pressure Treated") : steel ? color("Steel Stud") : color("Wood Stud");
            d.Add(new SectionRect(fx0, 0, fx1, pz, plateFill)); if (!steel) X(d, fx0, 0, fx1, pz);
            int tops = steel ? 1 : Math.Clamp(spec?.TopPlates ?? 2, 1, 2);
            for (int i = 0; i < tops; i++)
            {
                double t1 = topY1 - i * pz, t0 = t1 - pz;
                d.Add(new SectionRect(fx0, t0, fx1, t1, steel ? color("Steel Stud") : color("Wood Stud")));
                if (!steel) X(d, fx0, t0, fx1, t1);
            }
            notes.Add(((fx0 + fx1) / 2, topY1 - pz * tops / 2, steel ? "Top track" : tops == 2 ? $"Double {size} top plate" : $"{size} top plate"));
            string studNote = steel ? $"{size} steel studs at {Spacing(spec?.Spacing ?? 16)} o.c." : $"{size} studs at {Spacing(spec?.Spacing ?? 16)} o.c.";
            notes.Add(((fx0 + fx1) / 2, bottom - 4, studNote));
        }
        Break(d, -1, width + 1, bottom);
        Break(d, -1, width + 1, topY0);

        // ---- labels: the layers above the wall, exterior first; what it sits on down the right
        double labelX = width + 34;
        for (int i = 0; i < bands.Count; i++)
        {
            var (l, x0, x1) = bands[i];
            double x = (x0 + x1) / 2, ty = topY1 + 12 + (bands.Count - 1 - i) * 3.4;
            d.Add(new SectionLine(x, topY1, x, ty, "#9A9A9A", 0.5, true));
            d.Add(new SectionLine(x, ty, labelX - 1, ty, "#9A9A9A", 0.5, true));
            d.Add(new SectionText(labelX, ty, $"{l.DisplayName} — {Inches(l.Thickness * 12)}", 8));
        }
        double ny = bottom - 2;
        foreach (var (x, y, text) in notes.OrderByDescending(n => n.y))
        {
            d.Add(new SectionLine(x, y, labelX - 1, ny, "#707070", 0.6));
            d.Add(new SectionText(labelX, ny, text, 8));
            ny -= 3.4;
        }
        d.Add(new SectionText(-30, topY1 + 3, "EXTERIOR", 8, TextAnchor.Left, true));
        d.Add(new SectionText(width + 2, topY1 + 3, "INTERIOR", 8, TextAnchor.Left, true));
        d.Add(new SectionLine(0, topY1 + 6, width, topY1 + 6, "#202020", 0.8));
        d.Add(new SectionLine(0, topY1 + 5, 0, topY1 + 7, "#202020", 0.8));
        d.Add(new SectionLine(width, topY1 + 5, width, topY1 + 7, "#202020", 0.8));
        d.Add(new SectionText(width / 2, topY1 + 8.5, Inches(a.Thickness * 12), 9, TextAnchor.Center, true));
        return d;
    }

    // ---------------------------------------------------------------- labels and hatching

    private static void Labels(SectionDrawing d, List<(AssemblyLayer layer, double x0, double x1)> bands, double labelX,
                               Func<(AssemblyLayer layer, double x0, double x1), double> across, double width, bool horizontal,
                               AssemblyType a, double yTop = 0, Func<AssemblyLayer, double>? yAt = null)
    {
        if (horizontal)
        {
            // profile: labels down the right side, one per layer, exterior at the top
            double y = width + 0.8;
            double step = Math.Max(1.8, (width + 1.6) / Math.Max(1, bands.Count));
            foreach (var b in bands)
            {
                double at = across(b);
                d.Add(new SectionLine(labelX - 3, at, labelX - 0.5, y, "#707070", 0.6));
                d.Add(new SectionText(labelX, y, $"{b.layer.DisplayName} — {Inches(b.layer.Thickness * 12)}", 7.5));
                y -= step;
            }
            return;
        }
        double ty = yTop;
        foreach (var b in bands)
        {
            double x = (b.x0 + b.x1) / 2, y = yAt?.Invoke(b.layer) ?? 0;
            d.Add(new SectionLine(x, y, x, ty, "#9A9A9A", 0.5, true));
            d.Add(new SectionLine(x, ty, labelX - 1, ty, "#9A9A9A", 0.5, true));
            d.Add(new SectionText(labelX, ty, $"{b.layer.DisplayName} — {Inches(b.layer.Thickness * 12)}", 8));
            ty -= 3.4;
        }
    }

    /// <summary>When set, layers are filled by kind (the colours set in the wall builder) rather than by material.</summary>
    [ThreadStatic] private static Func<AssemblyLayer, string>? _layerColor;

    private static string Fill(AssemblyLayer l, Func<string, string> color) =>
        _layerColor?.Invoke(l) ?? (l.Function == LayerFunction.AirSpace ? "#FFFFFF" : color(l.Material));

    private static string Fade(string hex)
    {
        var h = hex.TrimStart('#');
        if (h.Length != 6) return "#E0E0E0";
        int r = Convert.ToInt32(h[..2], 16), g = Convert.ToInt32(h[2..4], 16), b = Convert.ToInt32(h[4..], 16);
        return $"#{(r + 255 * 2) / 3:X2}{(g + 255 * 2) / 3:X2}{(b + 255 * 2) / 3:X2}";
    }

    private static void Hatch(SectionDrawing d, AssemblyLayer l, double x0, double y0, double x1, double y1)
    {
        string m = l.Material;
        if (m.StartsWith("Insulation", StringComparison.OrdinalIgnoreCase))
        {
            if (m.Contains("Rigid")) Diagonal(d, x0, y0, x1, y1, 1.2, "#7090A8");
            else Batt(d, x0, y0, x1, y1);
        }
        else if (m.StartsWith("Brick", StringComparison.OrdinalIgnoreCase) || m.StartsWith("CMU", StringComparison.OrdinalIgnoreCase) || m.StartsWith("Stone", StringComparison.OrdinalIgnoreCase))
            Diagonal(d, x0, y0, x1, y1, 2.0, "#5A3A30");
        else if (m.StartsWith("Concrete", StringComparison.OrdinalIgnoreCase))
            Stipple(d, x0, y0, x1, y1, double.NaN, double.NaN);
        else if (m.StartsWith("Membrane") || m.StartsWith("Building Paper") || m.StartsWith("House Wrap") || m.StartsWith("Vapor"))
            d.Add(new SectionLine((x0 + x1) / 2, y0, (x0 + x1) / 2, y1, "#1E1E1E", 1.4, m.StartsWith("Vapor")));
    }

    /// <summary>Batt insulation's zigzag, across the band whichever way it runs.</summary>
    internal static void Batt(SectionDrawing d, double x0, double y0, double x1, double y1)
    {
        double w = x1 - x0, h = y1 - y0;
        bool vertical = h >= w;
        double across = vertical ? w : h, along = vertical ? h : w, step = Math.Max(across * 0.5, 0.6);
        double a = 0; bool side = false;
        while (a + step <= along + 1e-6)
        {
            double c0 = side ? 0.1 : 0.9, c1 = side ? 0.9 : 0.1;
            if (vertical) d.Add(new SectionLine(x0 + w * c0, y0 + a, x0 + w * c1, y0 + a + step, "#B06A50", 0.6));
            else d.Add(new SectionLine(x0 + a, y0 + h * c0, x0 + a + step, y0 + h * c1, "#B06A50", 0.6));
            a += step; side = !side;
        }
    }

    internal static void Diagonal(SectionDrawing d, double x0, double y0, double x1, double y1, double spacing, string stroke)
    {
        double w = x1 - x0, h = y1 - y0;
        for (double k = -h; k < w; k += spacing)
        {
            // the line x - y = k (from the rectangle's corner), clipped to it
            double ax = Math.Max(0, k), ay = ax - k, bx = Math.Min(w, k + h), by = bx - k;
            if (ay < 0 || by > h + 1e-9 || bx - ax < 1e-6) continue;
            d.Add(new SectionLine(x0 + ax, y0 + ay, x0 + bx, y0 + by, stroke, 0.5));
        }
    }

    /// <summary>Concrete's aggregate dots, kept out of a notch (the slab beside a footing) when one is given.</summary>
    internal static void Stipple(SectionDrawing d, double x0, double y0, double x1, double y1, double notchY, double notchX)
    {
        var rnd = new Random(7);
        int n = (int)Math.Clamp((x1 - x0) * (y1 - y0) / 9, 6, 400);
        for (int i = 0; i < n; i++)
        {
            double x = x0 + rnd.NextDouble() * (x1 - x0), y = y0 + rnd.NextDouble() * (y1 - y0);
            if (!double.IsNaN(notchY) && y < notchY && x > notchX) continue;
            d.Add(new SectionLine(x, y, x + 0.25, y + 0.2, "#6E6A62", 0.8));
        }
    }

    internal static void X(SectionDrawing d, double x0, double y0, double x1, double y1)
    {
        d.Add(new SectionLine(x0, y0, x1, y1, "#6B5030", 0.6));
        d.Add(new SectionLine(x0, y1, x1, y0, "#6B5030", 0.6));
    }

    internal static void Grade(SectionDrawing d, double x0, double x1, double y)
    {
        d.Add(new SectionLine(x0, y, x1, y, "#5A4A30", 1.6));
        for (double x = x0; x + 2 <= x1; x += 3) d.Add(new SectionLine(x, y, x + 2, y - 2, "#8A7A5A", 0.6));
    }

    internal static void Break(SectionDrawing d, double x0, double x1, double y)
    {
        double m = (x0 + x1) / 2;
        d.Add(new SectionLine(x0 - 2, y, m - 1, y, "#202020", 0.8));
        d.Add(new SectionLine(m - 1, y, m - 0.3, y + 1.5, "#202020", 0.8));
        d.Add(new SectionLine(m - 0.3, y + 1.5, m + 0.3, y - 1.5, "#202020", 0.8));
        d.Add(new SectionLine(m + 0.3, y - 1.5, m + 1, y, "#202020", 0.8));
        d.Add(new SectionLine(m + 1, y, x1 + 2, y, "#202020", 0.8));
    }
}

/// <summary>Writes a wall drawing as SVG, at a scale in pixels per inch.</summary>
public static class SectionSvg
{
    public static string Write(SectionDrawing d, double pxPerInch = 7.2, double margin = 2)
    {
        var ci = CultureInfo.InvariantCulture;
        double x0 = d.MinX - margin, y1 = d.MaxY + margin, w = (d.MaxX - d.MinX + 2 * margin) * pxPerInch, h = (d.MaxY - d.MinY + 2 * margin) * pxPerInch;
        string X(double x) => ((x - x0) * pxPerInch).ToString("0.##", ci);
        string Y(double y) => ((y1 - y) * pxPerInch).ToString("0.##", ci);
        var sb = new System.Text.StringBuilder();
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{w.ToString("0", ci)}\" height=\"{h.ToString("0", ci)}\" viewBox=\"0 0 {w.ToString("0", ci)} {h.ToString("0", ci)}\" font-family=\"Segoe UI, Arial, sans-serif\">\n");
        sb.Append("<rect width=\"100%\" height=\"100%\" fill=\"#ffffff\"/>\n");
        foreach (var p in d.Items)
            switch (p)
            {
                case SectionRect r:
                    sb.Append($"<rect x=\"{X(Math.Min(r.X0, r.X1))}\" y=\"{Y(Math.Max(r.Y0, r.Y1))}\" width=\"{(Math.Abs(r.X1 - r.X0) * pxPerInch).ToString("0.##", ci)}\" height=\"{(Math.Abs(r.Y1 - r.Y0) * pxPerInch).ToString("0.##", ci)}\" fill=\"{r.Fill}\" stroke=\"{r.Stroke}\" stroke-width=\"0.6\"/>\n");
                    break;
                case SectionLine l:
                    sb.Append($"<line x1=\"{X(l.X0)}\" y1=\"{Y(l.Y0)}\" x2=\"{X(l.X1)}\" y2=\"{Y(l.Y1)}\" stroke=\"{l.Stroke}\" stroke-width=\"{l.Weight.ToString("0.##", ci)}\"{(l.Dashed ? " stroke-dasharray=\"3 2\"" : "")}/>\n");
                    break;
                case SectionText t:
                    string anchor = t.Anchor switch { TextAnchor.Right => "end", TextAnchor.Center => "middle", _ => "start" };
                    sb.Append($"<text x=\"{X(t.X)}\" y=\"{Y(t.Y)}\" font-size=\"{(t.Size * 1.2).ToString("0.#", ci)}\" text-anchor=\"{anchor}\" dominant-baseline=\"middle\"{(t.Bold ? " font-weight=\"600\"" : "")}>{System.Security.SecurityElement.Escape(t.Text)}</text>\n");
                    break;
            }
        sb.Append("</svg>\n");
        return sb.ToString();
    }
}
