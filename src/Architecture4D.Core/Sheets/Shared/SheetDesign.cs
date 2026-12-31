using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Architecture4D.Core.Sheets.Shared;

/// <summary>How the sheet's border is ruled.</summary>
public enum SheetBorder
{
    None,
    Thin,
    Single,
    Heavy,

    /// <summary>Two thin lines.</summary>
    Double,

    /// <summary>A heavy line with a thin one just inside it, the usual engineering border.</summary>
    HeavyThin,
}

/// <summary>The weight a line is drawn at.</summary>
public enum InkWeight
{
    Thin,
    Medium,
    Heavy,
}

/// <summary>How dark a box is filled.</summary>
public enum InkShade
{
    None,
    Light,
    Medium,
    Dark,
    Black,
}

public enum DesignShapeKind
{
    Line,
    Box,
    Text,
}

/// <summary>
/// Something drawn on a template in the sheet designer: a line, a box or a piece of standing lettering.
///
/// Plain numbers and enums only, so it goes into the drawing file, a standards file and the template library
/// as it is, without a translation layer for each.
/// </summary>
public sealed class DesignShape
{
    /// <summary>Stable within its template, so a sheet can leave this one out by name.</summary>
    public string Id { get; set; } = "";

    public DesignShapeKind Kind { get; set; } = DesignShapeKind.Line;

    /// <summary>A line's two ends, or a box's or a text's opposite corners, in sheet inches.</summary>
    public double X1 { get; set; }
    public double Y1 { get; set; }
    public double X2 { get; set; }
    public double Y2 { get; set; }

    public InkWeight Weight { get; set; } = InkWeight.Thin;

    /// <summary>A box's fill. None leaves it open.</summary>
    public InkShade Fill { get; set; } = InkShade.None;

    /// <summary>Whether a box is outlined at all, so a box can be shading on its own.</summary>
    public bool Outline { get; set; } = true;

    /// <summary>A text's words.</summary>
    public string Text { get; set; } = "";

    public double TextHeight { get; set; } = 0.12;

    public bool Bold { get; set; }

    public FieldJustify Justify { get; set; } = FieldJustify.Left;

    /// <summary>What the new-sheet dialog calls it. Blank means it is not offered there to leave out.</summary>
    public string Name { get; set; } = "";

    public Rect Bounds => new(new Point(X1, Y1), new Point(X2, Y2));

    public DesignShape Copy() => (DesignShape)MemberwiseClone();
}

/// <summary>
/// The reference grid round the edge of a sheet: numbers one way, letters the other.
/// </summary>
public sealed class ZoneGrid
{
    public bool On { get; set; }

    /// <summary>How many zones along the top and bottom, which carry the numbers.</summary>
    public int Across { get; set; } = 8;

    /// <summary>How many zones down each side, which carry the letters.</summary>
    public int Down { get; set; } = 6;

    /// <summary>How deep the band the marks sit in is, in inches.</summary>
    public double Band { get; set; } = 0.25;

    /// <summary>Alternate zones shaded, so a reader can run a finger along them.</summary>
    public InkShade Shade { get; set; } = InkShade.None;

    public double TextHeight { get; set; } = 0.12;

    public bool Bold { get; set; }

    /// <summary>Numbers counting from the right, which is the ASME way round.</summary>
    public bool NumbersFromRight { get; set; }

    /// <summary>Letters counting up from the bottom, which is also the ASME way round.</summary>
    public bool LettersFromBottom { get; set; }

    /// <summary>Letters along the top instead of numbers.</summary>
    public bool Swap { get; set; }

    public ZoneGrid Copy() => (ZoneGrid)MemberwiseClone();
}

/// <summary>
/// Everything the sheet designer adds to a template: the border, the zone grid, the linework and the
/// standing lettering, and where the north arrow and scale bar go.
///
/// A template with a design draws all of its own furniture, the way an imported one does, so the program's
/// fixed title block strip is not drawn over it.
/// </summary>
public sealed class SheetDesign
{
    public SheetBorder Border { get; set; } = SheetBorder.HeavyThin;

    /// <summary>How far the border sits in from the paper edge, in inches.</summary>
    public double Inset { get; set; } = 0.5;

    public ZoneGrid Zones { get; set; } = new();

    public List<DesignShape> Shapes { get; set; } = new();

    /// <summary>Where a new sheet's north arrow goes, in sheet inches. Null for none.</summary>
    public double[]? NorthArrow { get; set; }

    /// <summary>Where a new sheet's scale bar goes, in sheet inches. Null for none.</summary>
    public double[]? ScaleBar { get; set; }

    /// <summary>The inside edge of the border and zone band: what a viewport fills.</summary>
    public Rect Inner(SheetSize size)
    {
        double i = Math.Max(Inset, 0) + (Zones.On ? Math.Max(Zones.Band, 0) : 0);

        return new Rect(i, i, Math.Max(size.WidthIn - i * 2, 0), Math.Max(size.HeightIn - i * 2, 0));
    }

    public string NextId(string stem)
    {
        for (int n = 1; ; n++)
        {
            string id = stem + n.ToString(CultureInfo.InvariantCulture);

            if (!Shapes.Any(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase)))
                return id;
        }
    }

    public SheetDesign Copy() => new()
    {
        Border = Border, Inset = Inset, Zones = Zones.Copy(),
        Shapes = Shapes.Select(s => s.Copy()).ToList(),
        NorthArrow = NorthArrow?.ToArray(), ScaleBar = ScaleBar?.ToArray(),
    };
}

/// <summary>
/// What can be left off one sheet of a template, by name.
///
/// A sheet holds a list of these and nothing else of the choice, so a title sheet made without a scale bar
/// stays without one however the template is edited later.
/// </summary>
public static class SheetParts
{
    public static string Field(string key) => "field:" + key.ToUpperInvariant();
    public static string Shape(string id) => "shape:" + id;
    public static string Frame(string name) => "frame:" + name;
    public static string Map(string name) => "map:" + name;
    public const string Revisions = "revisions";
    public const string NorthArrow = "northarrow";
    public const string ScaleBar = "scalebar";
    public const string Zones = "zones";

    public static bool Shows(Sheet sheet, string part) => !sheet.Omitted.Contains(part);
}

// ================= ink =================

/// <summary>A straight line of ink, in sheet inches, with its weight in inches.</summary>
public readonly record struct ArtLine(Point A, Point B, double Weight);

/// <summary>A filled rectangle, in sheet inches. Grey is nought for black and one for white.</summary>
public readonly record struct ArtFill(Rect Region, double Grey);

/// <summary>
/// A line of lettering. Anchored at the top of the line, at the left, middle or right of it according to
/// the justification.
/// </summary>
public readonly record struct ArtText(string Text, Point At, double Height, bool Bold, FieldJustify Justify);

/// <summary>Ink for a sheet: the fills first, then the lines, then the lettering.</summary>
public sealed class SheetArt
{
    public List<ArtFill> Fills { get; } = new();
    public List<ArtLine> Lines { get; } = new();
    public List<ArtText> Texts { get; } = new();

    public const double ThinWeight = 0.007;
    public const double MediumWeight = 0.014;
    public const double HeavyWeight = 0.028;

    public static double WeightOf(InkWeight w) => w switch
    {
        InkWeight.Heavy => HeavyWeight,
        InkWeight.Medium => MediumWeight,
        _ => ThinWeight,
    };

    /// <summary>Nought is black, one is white.</summary>
    public static double GreyOf(InkShade s) => s switch
    {
        InkShade.Light => 0.92,
        InkShade.Medium => 0.82,
        InkShade.Dark => 0.62,
        InkShade.Black => 0,
        _ => 1,
    };

    private void Box(Rect r, double weight)
    {
        Lines.Add(new ArtLine(r.TopLeft, r.TopRight, weight));
        Lines.Add(new ArtLine(r.TopRight, r.BottomRight, weight));
        Lines.Add(new ArtLine(r.BottomRight, r.BottomLeft, weight));
        Lines.Add(new ArtLine(r.BottomLeft, r.TopLeft, weight));
    }

    private static Rect Shrink(Rect r, double by) =>
        new(r.X + by, r.Y + by, Math.Max(r.Width - by * 2, 0), Math.Max(r.Height - by * 2, 0));

    /// <summary>
    /// The design's border, zones and shapes, for a sheet of this size, leaving out whatever the sheet
    /// leaves out. A null sheet draws everything, which is what the designer shows.
    /// </summary>
    public static SheetArt Of(SheetDesign design, SheetSize size, Sheet? sheet = null)
    {
        var art = new SheetArt();
        bool Shows(string part) => sheet == null || SheetParts.Shows(sheet, part);

        var paper = new Rect(0, 0, size.WidthIn, size.HeightIn);
        var outer = Shrink(paper, Math.Max(design.Inset, 0));

        // ---- the zone band, outside the border's inner line ----
        var z = design.Zones;
        var inner = design.Inner(size);

        if (z.On && z.Band > 0 && Shows(SheetParts.Zones) && outer.Width > 0 && outer.Height > 0)
            art.ZoneBand(z, outer, inner);

        // ---- the border ----
        // With a zone band, the second line of a double border goes on the band's inner edge rather than
        // just inside the outer one, where it would run through the numbers and letters.
        bool band = z.On && z.Band > 0 && Shows(SheetParts.Zones);

        switch (design.Border)
        {
            case SheetBorder.Thin: art.Box(outer, ThinWeight); break;
            case SheetBorder.Single: art.Box(outer, MediumWeight); break;
            case SheetBorder.Heavy: art.Box(outer, HeavyWeight); break;
            case SheetBorder.Double:
                art.Box(outer, ThinWeight);
                if (!band) art.Box(Shrink(outer, 0.06), ThinWeight);
                break;
            case SheetBorder.HeavyThin:
                art.Box(outer, HeavyWeight);
                if (!band) art.Box(Shrink(outer, 0.08), ThinWeight);
                break;
        }

        // With a zone band, its inner edge is ruled too, which is where the drawing area starts.
        if (band && design.Border != SheetBorder.None)
            art.Box(inner, design.Border is SheetBorder.Single or SheetBorder.Heavy ? MediumWeight : ThinWeight);

        // ---- the drafter's own ----
        foreach (var s in design.Shapes)
        {
            if (s.Name.Length > 0 && !Shows(SheetParts.Shape(s.Id))) continue;

            art.Shape(s);
        }

        return art;
    }

    private void Shape(DesignShape s)
    {
        switch (s.Kind)
        {
            case DesignShapeKind.Line:
                Lines.Add(new ArtLine(new Point(s.X1, s.Y1), new Point(s.X2, s.Y2), WeightOf(s.Weight)));
                break;

            case DesignShapeKind.Box:
            {
                var r = s.Bounds;

                if (s.Fill != InkShade.None) Fills.Add(new ArtFill(r, GreyOf(s.Fill)));
                if (s.Outline) Box(r, WeightOf(s.Weight));
                break;
            }

            case DesignShapeKind.Text:
            {
                var r = s.Bounds;

                if (s.Fill != InkShade.None) Fills.Add(new ArtFill(r, GreyOf(s.Fill)));

                double x = s.Justify switch
                {
                    FieldJustify.Centre => r.X + r.Width / 2,
                    FieldJustify.Right => r.Right - 0.04,
                    _ => r.X + 0.04,
                };

                var lines = (s.Text ?? "").Replace("\r", "").Split('\n');
                double step = s.TextHeight * 1.25;
                double y = r.Y + Math.Max((r.Height - step * lines.Length) / 2, 0);

                foreach (string line in lines)
                {
                    if (line.Length > 0)
                        Texts.Add(new ArtText(line, new Point(x, y), s.TextHeight, s.Bold, s.Justify));

                    y += step;
                }

                break;
            }
        }
    }

    private void ZoneBand(ZoneGrid z, Rect outer, Rect inner)
    {
        int across = Math.Clamp(z.Across, 1, 52);
        int down = Math.Clamp(z.Down, 1, 26);

        double w = inner.Width / across;
        double h = inner.Height / down;

        string Across(int i) => z.Swap ? Letter(i) : (i + 1).ToString(CultureInfo.InvariantCulture);
        string Down(int i) => z.Swap ? (i + 1).ToString(CultureInfo.InvariantCulture) : Letter(i);

        // ---- along the top and the bottom ----
        for (int i = 0; i < across; i++)
        {
            int n = z.NumbersFromRight ? across - 1 - i : i;
            double x0 = inner.X + i * w;

            var top = new Rect(x0, outer.Y, w, inner.Y - outer.Y);
            var bottom = new Rect(x0, inner.Bottom, w, outer.Bottom - inner.Bottom);

            if (z.Shade != InkShade.None && i % 2 == 1)
            {
                Fills.Add(new ArtFill(top, GreyOf(z.Shade)));
                Fills.Add(new ArtFill(bottom, GreyOf(z.Shade)));
            }

            if (i > 0)
            {
                Lines.Add(new ArtLine(new Point(x0, outer.Y), new Point(x0, inner.Y), ThinWeight));
                Lines.Add(new ArtLine(new Point(x0, inner.Bottom), new Point(x0, outer.Bottom), ThinWeight));
            }

            Mark(Across(n), top, z);
            Mark(Across(n), bottom, z);
        }

        // ---- down the sides ----
        for (int i = 0; i < down; i++)
        {
            int n = z.LettersFromBottom ? down - 1 - i : i;
            double y0 = inner.Y + i * h;

            var left = new Rect(outer.X, y0, inner.X - outer.X, h);
            var right = new Rect(inner.Right, y0, outer.Right - inner.Right, h);

            if (z.Shade != InkShade.None && i % 2 == 1)
            {
                Fills.Add(new ArtFill(left, GreyOf(z.Shade)));
                Fills.Add(new ArtFill(right, GreyOf(z.Shade)));
            }

            if (i > 0)
            {
                Lines.Add(new ArtLine(new Point(outer.X, y0), new Point(inner.X, y0), ThinWeight));
                Lines.Add(new ArtLine(new Point(inner.Right, y0), new Point(outer.Right, y0), ThinWeight));
            }

            Mark(Down(n), left, z);
            Mark(Down(n), right, z);
        }
    }

    private void Mark(string text, Rect cell, ZoneGrid z)
    {
        double height = Math.Min(z.TextHeight, Math.Max(Math.Min(cell.Width, cell.Height) * 0.8, 0.04));

        Texts.Add(new ArtText(text,
                              new Point(cell.X + cell.Width / 2, cell.Y + (cell.Height - height) / 2),
                              height, z.Bold, FieldJustify.Centre));
    }

    /// <summary>A, B … Z, then AA, AB, skipping I and O the way drawing zones do.</summary>
    public static string Letter(int index)
    {
        const string letters = "ABCDEFGHJKLMNPQRSTUVWXYZ";

        return index < letters.Length
            ? letters[index].ToString()
            : letters[index / letters.Length - 1].ToString() + letters[index % letters.Length];
    }

    // ================= fields =================

    /// <summary>
    /// What a field reads on a sheet, including the ones a sheet works out for itself.
    /// </summary>
    /// <summary>What the program itself knows for a field the sheet's values leave blank (Architecture 4D: the sheet's title, who drew it, the date, the firm).</summary>
    public static Func<Sheet, string, string>? Fallback { get; set; }

    public static string FieldValue(Sheet sheet, string key)
    {
        string value = ProjectData.Value(key, sheet.Name);

        if (value.Length > 0) return value;

        if (Fallback?.Invoke(sheet, key) is { Length: > 0 } known) return known;

        if (string.Equals(key, "SCALE", StringComparison.OrdinalIgnoreCase))
            return ScaleCaption(sheet);

        if (string.Equals(key, "SHEET_NO", StringComparison.OrdinalIgnoreCase))
            return sheet.Name;

        if (string.Equals(key, "REVISION", StringComparison.OrdinalIgnoreCase))
            return Revisions.Current(sheet.Name);

        // The set counts itself.
        if (string.Equals(key, "SHEET_OF", StringComparison.OrdinalIgnoreCase))
            return SheetStore.Sheets.Count > 0
                ? SheetStore.Sheets.Count.ToString(CultureInfo.InvariantCulture)
                : "";

        return "";
    }

    public static string ScaleCaption(Sheet sheet) =>
        sheet.Viewports.Count == 0 ? "—"
        : sheet.Viewports.Count == 1 ? sheet.Viewports[0].ScaleName
        : "AS SHOWN";

    /// <summary>
    /// A field as ink: its rule, its label, and its value fitted to the region. The plotter's half of what
    /// the renderer draws on screen.
    /// </summary>
    public static void Field(SheetArt art, Sheet sheet, FieldPlacement placed)
    {
        var r = placed.Region;

        if (r.Width <= 0 || r.Height <= 0) return;

        const double pad = 0.06;

        if (placed.Ruled)
            art.Lines.Add(new ArtLine(r.TopLeft, r.TopRight, ThinWeight));

        double labelRoom = 0;

        if (placed.ShowLabel)
        {
            string label = placed.Label.Length > 0
                ? placed.Label
                : (SmartFields.Find(placed.Key)?.Label ?? placed.Key).ToUpperInvariant();

            art.Texts.Add(new ArtText(label, new Point(r.X + pad, r.Y + 0.02), 0.075, false, FieldJustify.Left));
            labelRoom = 0.13;
        }

        string value = FieldValue(sheet, placed.Key);

        if (value.Trim().Length == 0) return;

        var fit = FieldFit.Of(value, r.Width - pad * 2, Math.Max(r.Height - labelRoom - 0.02, 0.02),
                              placed.TextHeight, placed.LeastHeight, placed.Wrap);

        double x = placed.Justify switch
        {
            FieldJustify.Centre => r.X + r.Width / 2,
            FieldJustify.Right => r.Right - pad,
            _ => r.X + pad,
        };

        double y = r.Y + labelRoom;

        foreach (string line in fit.Lines)
        {
            if (line.Length > 0)
                art.Texts.Add(new ArtText(line, new Point(x, y), fit.Height, placed.Heavy, placed.Justify));

            y += fit.Height * 1.15;
        }
    }

    /// <summary>Grey as a colour, for the screen and the PDF alike.</summary>
    public static Color Colour(double grey)
    {
        byte b = (byte)Math.Round(Math.Clamp(grey, 0, 1) * 255);
        return Color.FromRgb(b, b, b);
    }
}
