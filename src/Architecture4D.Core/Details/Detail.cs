using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Architecture4D.Core.Model;
using Architecture4D.Core.Views;

namespace Architecture4D.Core.Details;

/// <summary>A line of a detail, in real inches. Weight is the pen in points: 0.7 cut, 0.35 beyond, 0.18 hatching.</summary>
public sealed record DetailLine(double X0, double Y0, double X1, double Y1, double Weight = 0.35, bool Dashed = false);

/// <summary>A note of a detail, in real inches; its size is in points on paper, whatever the scale.</summary>
public sealed record DetailText(double X, double Y, string Text, double Size = 6.5, TextAnchor Anchor = TextAnchor.Left, bool Bold = false);

/// <summary>
/// A detail: labelled linework - a wall section, a connection, a footing, a head or sill - drawn in real
/// inches at a scale, in standard lettering. Kept in the project (and placed on detail sheets) and in the
/// office details library, a folder of .a4ddetail files; exported as DXF, SVG or a picture.
/// </summary>
public sealed class Detail
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    /// <summary>Wall Sections, Foundations, Floor Framing, Roof and Eave, Openings, Stairs, Ceilings, Connections...</summary>
    public string Category { get; set; } = "Connections";
    /// <summary>Where it came from: "Standard", "Wall: Exterior - 2x6 Wood Stud, Stucco", "Library", "Imported".</summary>
    public string Source { get; set; } = "";
    /// <summary>Model feet per inch of paper: 2/3 is 1 1/2" = 1'-0", 1 is 1" = 1'-0".</summary>
    public double FeetPerInch { get; set; } = 2.0 / 3;
    public List<DetailLine> Lines { get; set; } = new();
    public List<DetailText> Texts { get; set; } = new();

    [JsonIgnore] public string ScaleName => Sheets.DrawingScale.LabelFor(FeetPerInch);

    /// <summary>The box the linework and notes take, real inches (notes measured at their paper size).</summary>
    public (double x0, double y0, double x1, double y1) Extents()
    {
        double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
        void G(double x, double y) { x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y); }
        foreach (var l in Lines) { G(l.X0, l.Y0); G(l.X1, l.Y1); }
        double perPt = FeetPerInch * 12 / 72; // real inches per point of paper
        foreach (var t in Texts)
        {
            double w = Sheets.SheetRenderer.TextWidth(t.Text, t.Size, t.Bold) * FeetPerInch * 12, h = t.Size * perPt;
            double left = t.Anchor switch { TextAnchor.Right => t.X - w, TextAnchor.Center => t.X - w / 2, _ => t.X };
            G(left, t.Y - h * 0.3); G(left + w, t.Y + h);
        }
        return x0 > x1 ? (0, 0, 1, 1) : (x0, y0, x1, y1);
    }

    public Detail Copy()
    {
        var d = JsonSerializer.Deserialize<Detail>(JsonSerializer.Serialize(this, DetailFiles.Json), DetailFiles.Json)!;
        d.Id = Guid.NewGuid();
        return d;
    }

    /// <summary>
    /// A drawing made for the screen (filled layers, colours) as a detail's linework: every filled band as its
    /// outline, cut edges heavy, hatching light, notes in capitals.
    /// </summary>
    public static Detail FromDrawing(SectionDrawing s, string name, string category, string source, double feetPerInch)
    {
        var d = new Detail { Name = name, Category = category, Source = source, FeetPerInch = feetPerInch };
        foreach (var item in s.Items)
            switch (item)
            {
                case SectionRect r:
                    if (r.Fill.Equals("#FFFFFF", StringComparison.OrdinalIgnoreCase) && r.Stroke == "none") break;
                    d.Lines.Add(new DetailLine(r.X0, r.Y0, r.X1, r.Y0, 0.5));
                    d.Lines.Add(new DetailLine(r.X1, r.Y0, r.X1, r.Y1, 0.5));
                    d.Lines.Add(new DetailLine(r.X1, r.Y1, r.X0, r.Y1, 0.5));
                    d.Lines.Add(new DetailLine(r.X0, r.Y1, r.X0, r.Y0, 0.5));
                    break;
                case SectionLine l:
                    // hatching and leaders are thin, membranes and grade heavy
                    double w = l.Weight >= 1.3 ? 0.7 : l.Weight >= 0.75 ? 0.35 : 0.18;
                    d.Lines.Add(new DetailLine(l.X0, l.Y0, l.X1, l.Y1, w, l.Dashed));
                    break;
                case SectionText t:
                    d.Texts.Add(new DetailText(t.X, t.Y, Standard(t.Text), t.Bold ? 7 : 6.5, t.Anchor, t.Bold));
                    break;
            }
        return d;
    }

    /// <summary>Drafting lettering: capitals, plain dashes.</summary>
    public static string Standard(string text) => text.Replace("—", "-").ToUpperInvariant();
}

/// <summary>Detail files (.a4ddetail, JSON) and the office details library folder.</summary>
public static class DetailFiles
{
    public const string Extension = ".a4ddetail";
    internal static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    /// <summary>Documents\Architecture 4D\Library\Details (the office can point everyone at a shared one).</summary>
    public static string Folder
    {
        get
        {
            var shared = Preferences.OfficePreferences.Current.DetailsFolder;
            if (!string.IsNullOrWhiteSpace(shared)) return shared;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Architecture 4D", "Library", "Details");
        }
    }

    public static string ToJson(Detail d) => JsonSerializer.Serialize(d, Json);
    public static Detail FromJson(string json) => JsonSerializer.Deserialize<Detail>(json, Json) ?? throw new InvalidDataException("not a detail");

    public static string FileName(Detail d)
    {
        var bad = Path.GetInvalidFileNameChars();
        return new string(d.Name.Select(c => bad.Contains(c) ? '-' : c).ToArray()).Trim() + Extension;
    }

    /// <summary>Saves a detail to a library folder; returns its path.</summary>
    public static string Save(Detail d, string? folder = null)
    {
        folder ??= Folder;
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, FileName(d));
        File.WriteAllText(path, ToJson(d));
        return path;
    }

    /// <summary>The details in a library folder (unreadable files skipped).</summary>
    public static List<Detail> Library(string? folder = null)
    {
        folder ??= Folder;
        var list = new List<Detail>();
        if (!Directory.Exists(folder)) return list;
        foreach (var f in Directory.GetFiles(folder, "*" + Extension).OrderBy(f => f))
            try { list.Add(FromJson(File.ReadAllText(f))); } catch (Exception) { }
        return list;
    }
}

/// <summary>Detail linework out to CAD (DXF, in real inches with notes at plotted size) and SVG.</summary>
public static class DetailExport
{
    private static string F(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);

    /// <summary>
    /// An AutoCAD R12 DXF of the detail: real inches, lines on A-DETL-MCUT (heavy), A-DETL-MBND (medium),
    /// A-DETL-HTCH (hatching) and A-DETL-HIDD (dashed), notes on A-DETL-NOTE at the height that plots right at the detail's scale.
    /// </summary>
    public static string Dxf(Detail d)
    {
        var sb = new StringBuilder();
        void G(int code, string v) { sb.Append(code).Append('\n').Append(v).Append('\n'); }
        var (x0, y0, x1, y1) = d.Extents();
        G(0, "SECTION"); G(2, "HEADER");
        G(9, "$ACADVER"); G(1, "AC1009");
        G(9, "$INSUNITS"); G(70, "1");
        G(9, "$EXTMIN"); G(10, F(x0)); G(20, F(y0));
        G(9, "$EXTMAX"); G(10, F(x1)); G(20, F(y1));
        G(9, "$LTSCALE"); G(40, F(d.FeetPerInch * 12));
        G(0, "ENDSEC");
        G(0, "SECTION"); G(2, "TABLES");
        G(0, "TABLE"); G(2, "LTYPE"); G(70, "2");
        G(0, "LTYPE"); G(2, "CONTINUOUS"); G(70, "0"); G(3, "Solid line"); G(72, "65"); G(73, "0"); G(40, "0.0");
        G(0, "LTYPE"); G(2, "DASHED"); G(70, "0"); G(3, "__ __ __"); G(72, "65"); G(73, "2"); G(40, "0.1875"); G(49, "0.125"); G(49, "-0.0625");
        G(0, "ENDTAB");
        var layers = new (string name, int color, string lt)[] { ("A-DETL-MCUT", 7, "CONTINUOUS"), ("A-DETL-MBND", 3, "CONTINUOUS"), ("A-DETL-HTCH", 8, "CONTINUOUS"), ("A-DETL-HIDD", 1, "DASHED"), ("A-DETL-NOTE", 2, "CONTINUOUS") };
        G(0, "TABLE"); G(2, "LAYER"); G(70, layers.Length.ToString(CultureInfo.InvariantCulture));
        foreach (var (name, color, lt) in layers) { G(0, "LAYER"); G(2, name); G(70, "0"); G(62, color.ToString(CultureInfo.InvariantCulture)); G(6, lt); }
        G(0, "ENDTAB");
        G(0, "TABLE"); G(2, "STYLE"); G(70, "1");
        G(0, "STYLE"); G(2, "STANDARD"); G(70, "0"); G(40, "0"); G(41, "1"); G(50, "0"); G(71, "0"); G(42, "0.2"); G(3, "romans.shx"); G(4, "");
        G(0, "ENDTAB");
        G(0, "ENDSEC");
        G(0, "SECTION"); G(2, "ENTITIES");
        foreach (var l in d.Lines)
        {
            string layer = l.Dashed ? "A-DETL-HIDD" : l.Weight >= 0.6 ? "A-DETL-MCUT" : l.Weight >= 0.3 ? "A-DETL-MBND" : "A-DETL-HTCH";
            G(0, "LINE"); G(8, layer); G(10, F(l.X0)); G(20, F(l.Y0)); G(30, "0"); G(11, F(l.X1)); G(21, F(l.Y1)); G(31, "0");
        }
        double perPt = d.FeetPerInch * 12 / 72;
        foreach (var t in d.Texts)
        {
            double h = t.Size * perPt * 0.72; // cap height of the point size
            G(0, "TEXT"); G(8, "A-DETL-NOTE"); G(10, F(t.X)); G(20, F(t.Y)); G(30, "0"); G(40, F(h)); G(1, t.Text); G(7, "STANDARD");
            if (t.Anchor != TextAnchor.Left) { G(72, t.Anchor == TextAnchor.Center ? "1" : "2"); G(11, F(t.X)); G(21, F(t.Y)); G(31, "0"); }
        }
        G(0, "ENDSEC");
        G(0, "EOF");
        return sb.ToString();
    }

    /// <summary>The detail as SVG at its scale (1 user unit = 1/96" of paper), black linework, notes and a title.</summary>
    public static string Svg(Detail d)
    {
        var (x0, y0, x1, y1) = d.Extents();
        double k = 96 / (d.FeetPerInch * 12), m = 24, titleH = 40; // px per real inch
        double w = (x1 - x0) * k + 2 * m, h = (y1 - y0) * k + 2 * m + titleH;
        double X(double x) => (x - x0) * k + m;
        double Y(double y) => (y1 - y) * k + m;
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{F(w)}\" height=\"{F(h)}\" viewBox=\"0 0 {F(w)} {F(h)}\" font-family=\"Arial, Helvetica, sans-serif\">\n");
        sb.Append(CultureInfo.InvariantCulture, $"<rect width=\"{F(w)}\" height=\"{F(h)}\" fill=\"#FFFFFF\"/>\n");
        foreach (var l in d.Lines)
            sb.Append(CultureInfo.InvariantCulture, $"<line x1=\"{F(X(l.X0))}\" y1=\"{F(Y(l.Y0))}\" x2=\"{F(X(l.X1))}\" y2=\"{F(Y(l.Y1))}\" stroke=\"#000\" stroke-width=\"{F(l.Weight * 96 / 72)}\" stroke-linecap=\"round\"{(l.Dashed ? " stroke-dasharray=\"6 4\"" : "")}/>\n");
        foreach (var t in d.Texts)
        {
            string anchor = t.Anchor switch { TextAnchor.Right => "end", TextAnchor.Center => "middle", _ => "start" };
            sb.Append(CultureInfo.InvariantCulture, $"<text x=\"{F(X(t.X))}\" y=\"{F(Y(t.Y))}\" font-size=\"{F(t.Size * 96 / 72)}\" text-anchor=\"{anchor}\"{(t.Bold ? " font-weight=\"bold\"" : "")}>{System.Security.SecurityElement.Escape(t.Text)}</text>\n");
        }
        double ty = h - titleH + 14;
        sb.Append(CultureInfo.InvariantCulture, $"<line x1=\"{F(m)}\" y1=\"{F(ty + 4)}\" x2=\"{F(Math.Min(w - m, m + 360))}\" y2=\"{F(ty + 4)}\" stroke=\"#000\" stroke-width=\"1.3\"/>\n");
        sb.Append(CultureInfo.InvariantCulture, $"<text x=\"{F(m)}\" y=\"{F(ty)}\" font-size=\"13\" font-weight=\"bold\">{System.Security.SecurityElement.Escape(d.Name.ToUpperInvariant())}</text>\n");
        sb.Append(CultureInfo.InvariantCulture, $"<text x=\"{F(m)}\" y=\"{F(ty + 17)}\" font-size=\"9\">SCALE: {System.Security.SecurityElement.Escape(d.ScaleName)}</text>\n");
        sb.Append("</svg>\n");
        return sb.ToString();
    }
}
