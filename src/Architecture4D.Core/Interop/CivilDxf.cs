using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Architecture4D.Core.Geometry;

namespace Architecture4D.Core.Interop;

/// <summary>The units a linked drawing is read in. Auto believes the drawing's own $INSUNITS.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
public enum LinkUnits { Auto, Feet, UsSurveyFeet, Inches, Metres, Millimetres }

/// <summary>A line of a linked drawing, in survey feet (easting, northing, elevation).</summary>
public sealed record CivilLine(string Layer, string Color, IReadOnlyList<Vec3> Points, bool Closed);

/// <summary>
/// A label of a linked drawing: where it is in survey feet, its turn in degrees, the text as the
/// civil drawing has it, and as architecture reads it (decimal feet in feet and inches).
/// </summary>
public sealed record CivilLabel(string Layer, string Color, Vec3 At, double Rotation, string Text, string Architectural);

/// <summary>
/// The linework and labels of a Civil Survey 4D drawing, read from its DXF: inside the single-file
/// .cs4d (drawing.dxf), or beside an older drawing's .cs4d.
///
/// Civil Survey 4D writes the DXF in survey coordinates (easting, northing; it flips its own screen
/// Y on the way out) and says what one unit is on $INSUNITS: a foot for an imperial drawing, a
/// metre for a metric one. Architecture 4D's model unit is also the foot, shown as feet and inches,
/// so one civil foot is twelve architectural inches: the ×12 an architect's CAD program needs is
/// exactly what reading a foot drawing as feet does here. A drawing in inches (from an architect's
/// program) is divided by twelve; metres and US survey feet are converted. Nothing is assumed when
/// the file says, and the units used are reported.
/// </summary>
public static class CivilDxf
{
    public const int InsInches = 1, InsFeet = 2, InsMillimetres = 4, InsCentimetres = 5, InsMetres = 6, InsUsSurveyFeet = 21;

    /// <summary>How many feet one unit of a $INSUNITS code is; null for unitless or unknown.</summary>
    public static double? FeetPerInsUnit(int code) => code switch
    {
        InsInches => 1.0 / 12,
        InsFeet => 1,
        InsMillimetres => 1 / 304.8,
        InsCentimetres => 1 / 30.48,
        InsMetres => 1 / 0.3048,
        InsUsSurveyFeet => 1200.0 / 3937 / 0.3048,
        _ => null,
    };

    public static double FeetPer(LinkUnits u) => u switch
    {
        LinkUnits.Inches => 1.0 / 12,
        LinkUnits.Metres => 1 / 0.3048,
        LinkUnits.Millimetres => 1 / 304.8,
        LinkUnits.UsSurveyFeet => 1200.0 / 3937 / 0.3048,
        _ => 1,
    };

    public static string Describe(double feetPerUnit) => Math.Abs(feetPerUnit - 1) < 1e-12 ? "feet (one civil foot is 12 architectural inches, ×12)"
        : Math.Abs(feetPerUnit - 1.0 / 12) < 1e-12 ? "inches (÷12 to feet)"
        : Math.Abs(feetPerUnit - 1 / 0.3048) < 1e-9 ? "metres (×3.28084 to feet)"
        : Math.Abs(feetPerUnit - 1 / 304.8) < 1e-12 ? "millimetres"
        : Math.Abs(feetPerUnit - 1200.0 / 3937 / 0.3048) < 1e-12 ? "US survey feet (×1.000002 to feet)"
        : $"{feetPerUnit:0.######} ft per unit";

    /// <summary>The DXF of a drawing: from the single-file .cs4d, the .dxf beside an older one, or the .dxf itself. Null if there is none.</summary>
    public static string? ReadText(string path)
    {
        if (!File.Exists(path)) return null;
        if (Path.GetExtension(path).Equals(".dxf", StringComparison.OrdinalIgnoreCase)) return File.ReadAllText(path);
        using (var f = File.OpenRead(path))
        {
            Span<byte> head = stackalloc byte[4];
            bool zip = f.Read(head) == 4 && head[0] == (byte)'P' && head[1] == (byte)'K';
            if (!zip)
            {
                var beside = Path.ChangeExtension(path, ".dxf");
                return File.Exists(beside) ? File.ReadAllText(beside) : null;
            }
        }
        using var archive = ZipFile.OpenRead(path);
        var entry = archive.GetEntry("drawing.dxf");
        if (entry == null) return null;
        using var r = new StreamReader(entry.Open(), Encoding.UTF8);
        return r.ReadToEnd();
    }

    /// <summary>What a DXF holds, in its own units.</summary>
    public sealed class Drawing
    {
        public int? InsUnits;
        public readonly List<(string layer, int color, List<Vec3> pts, bool closed)> Lines = new();
        public readonly List<(string layer, int color, Vec3 at, double height, double rotation, string text)> Texts = new();
        public int Skipped;
        /// <summary>Civil's own picture of its notes and dimensions, skipped (they are read from its data instead).</summary>
        public int Notes;
    }

    /// <summary>Reads LINE, LWPOLYLINE, POLYLINE, ARC, CIRCLE, TEXT and MTEXT from the ENTITIES section. Blocks are counted, not drawn.</summary>
    public static Drawing Parse(string dxf)
    {
        var d = new Drawing();
        var lines = dxf.Replace("\r\n", "\n").Split('\n');
        int i = 0;
        (int code, string value)? Next()
        {
            if (i + 1 >= lines.Length) return null;
            int.TryParse(lines[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int c);
            var v = lines[i + 1].TrimEnd();
            i += 2;
            return (c, v);
        }
        static double N(string s) => double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : 0;

        // the header: $INSUNITS
        string section = "";
        var pairs = new List<(int code, string value)>();
        while (Next() is { } p) pairs.Add(p);
        for (int k = 0; k < pairs.Count; k++)
        {
            var (c, v) = pairs[k];
            if (c == 0 && v == "SECTION" && k + 1 < pairs.Count && pairs[k + 1].code == 2) { section = pairs[k + 1].value; k++; continue; }
            if (c == 0 && v == "ENDSEC") { section = ""; continue; }
            if (section == "HEADER" && c == 9 && v == "$INSUNITS" && k + 1 < pairs.Count && pairs[k + 1].code == 70)
                d.InsUnits = int.TryParse(pairs[k + 1].value.Trim(), out int u) ? u : null;
            if (section != "ENTITIES" || c != 0) continue;

            // gather this entity's group codes up to the next 0
            int start = k + 1, end = start;
            while (end < pairs.Count && pairs[end].code != 0) end++;
            var g = pairs.GetRange(start, end - start);
            string Get(int code, string def = "") { foreach (var x in g) if (x.code == code) return x.value; return def; }
            double Num(int code, double def = 0) => g.Any(x => x.code == code) ? N(Get(code)) : def;
            // Civil Survey 4D's notes and dimensions are in its data file as what they are; the DXF has
            // only a picture of them, marked VXNOTE, which would be a second copy here
            if (g.Any(x => x.code == 1001 && x.value.Trim() == "VXNOTE")) { d.Notes++; continue; }
            string layer = Get(8, "0");
            int color = (int)Num(62, 256);

            switch (v)
            {
                case "LINE":
                    d.Lines.Add((layer, color, new List<Vec3> { new(Num(10), Num(20), Num(30)), new(Num(11), Num(21), Num(31)) }, false));
                    break;
                case "LWPOLYLINE":
                {
                    var pts = new List<(double x, double y, double bulge)>();
                    double elev = Num(38);
                    foreach (var (gc, gv) in g)
                    {
                        if (gc == 10) pts.Add((N(gv), 0, 0));
                        else if (gc == 20 && pts.Count > 0) pts[^1] = (pts[^1].x, N(gv), pts[^1].bulge);
                        else if (gc == 42 && pts.Count > 0) pts[^1] = (pts[^1].x, pts[^1].y, N(gv));
                    }
                    bool closed = ((int)Num(70) & 1) == 1;
                    if (pts.Count >= 2) d.Lines.Add((layer, color, Bulged(pts, closed, elev), closed));
                    break;
                }
                case "POLYLINE":
                {
                    bool closed = ((int)Num(70) & 1) == 1;
                    var pts = new List<(double x, double y, double bulge)>();
                    double z = 0;
                    // VERTEX entities follow until SEQEND
                    int q = end;
                    while (q < pairs.Count && !(pairs[q].code == 0 && pairs[q].value == "SEQEND"))
                    {
                        if (pairs[q].code == 0 && pairs[q].value == "VERTEX")
                        {
                            int s2 = q + 1, e2 = s2;
                            while (e2 < pairs.Count && pairs[e2].code != 0) e2++;
                            var vg = pairs.GetRange(s2, e2 - s2);
                            double V(int code) => vg.Any(x => x.code == code) ? N(vg.First(x => x.code == code).value) : 0;
                            pts.Add((V(10), V(20), V(42)));
                            z = V(30);
                            q = e2;
                            continue;
                        }
                        q++;
                    }
                    if (pts.Count >= 2) d.Lines.Add((layer, color, Bulged(pts, closed, z), closed));
                    k = q;
                    continue;
                }
                case "ARC":
                case "CIRCLE":
                {
                    var c0 = new Vec3(Num(10), Num(20), Num(30));
                    double r = Num(40);
                    double a0 = v == "ARC" ? Num(50) : 0, a1 = v == "ARC" ? Num(51) : 360;
                    if (a1 <= a0) a1 += 360;
                    int n = Math.Clamp((int)Math.Ceiling((a1 - a0) / 7.5), 4, 96);
                    var pts = new List<Vec3>();
                    for (int s = 0; s <= n; s++)
                    {
                        double a = (a0 + (a1 - a0) * s / n) * Math.PI / 180;
                        pts.Add(new Vec3(c0.X + r * Math.Cos(a), c0.Y + r * Math.Sin(a), c0.Z));
                    }
                    if (v == "CIRCLE") pts.RemoveAt(pts.Count - 1);
                    d.Lines.Add((layer, color, pts, v == "CIRCLE"));
                    break;
                }
                case "TEXT":
                case "MTEXT":
                {
                    string text = v == "MTEXT"
                        ? CleanMText(string.Concat(g.Where(x => x.code == 3).Select(x => x.value)) + Get(1))
                        : Get(1);
                    double rot = v == "MTEXT" && g.Any(x => x.code == 11) ? Math.Atan2(Num(21), Num(11)) * 180 / Math.PI : Num(50);
                    // TEXT that is not left-aligned keeps its anchor on 11/21
                    bool aligned = v == "TEXT" && (Num(72) != 0 || Num(73) != 0) && g.Any(x => x.code == 11);
                    var at = aligned ? new Vec3(Num(11), Num(21), Num(31)) : new Vec3(Num(10), Num(20), Num(30));
                    if (text.Trim().Length > 0) d.Texts.Add((layer, color, at, Num(40, 1), rot, text.Trim()));
                    break;
                }
                case "INSERT": case "HATCH": case "DIMENSION": case "SOLID": case "SPLINE":
                    d.Skipped++;
                    break;
            }
        }
        return d;
    }

    /// <summary>A polyline with its bulges (arcs) drawn as short chords.</summary>
    private static List<Vec3> Bulged(List<(double x, double y, double bulge)> pts, bool closed, double z)
    {
        var o = new List<Vec3>();
        int n = pts.Count;
        for (int k = 0; k < n; k++)
        {
            var (x, y, b) = pts[k];
            o.Add(new Vec3(x, y, z));
            if (Math.Abs(b) < 1e-9 || (!closed && k == n - 1)) continue;
            var (x2, y2, _) = pts[(k + 1) % n];
            double theta = 4 * Math.Atan(b), chord = Math.Sqrt((x2 - x) * (x2 - x) + (y2 - y) * (y2 - y));
            if (chord < 1e-12) continue;
            double r = chord / (2 * Math.Sin(Math.Abs(theta) / 2));
            double mx = (x + x2) / 2, my = (y + y2) / 2, h = Math.Sqrt(Math.Max(r * r - chord * chord / 4, 0));
            double ux = (x2 - x) / chord, uy = (y2 - y) / chord;
            double side = (b > 0) == (Math.Abs(theta) < Math.PI) ? 1 : -1;
            double cx = mx - uy * h * side, cy = my + ux * h * side;
            double a0 = Math.Atan2(y - cy, x - cx);
            int steps = Math.Clamp((int)Math.Ceiling(Math.Abs(theta) / (Math.PI / 24)), 2, 48);
            for (int s = 1; s < steps; s++)
            {
                double a = a0 + theta * s / steps;
                o.Add(new Vec3(cx + r * Math.Cos(a), cy + r * Math.Sin(a), z));
            }
        }
        return o;
    }

    /// <summary>MTEXT with its formatting codes taken out: \P is a new line, {\f...;} and the like go.</summary>
    public static string CleanMText(string s)
    {
        s = s.Replace("\\P", "\n").Replace("\\~", " ");
        s = Regex.Replace(s, @"\\[ACcFfHhLlOoQqTtWw][^;\\]*;", "");
        s = Regex.Replace(s, @"\\[LlOoKk]", "");
        s = s.Replace("{", "").Replace("}", "");
        s = s.Replace("%%d", "°").Replace("%%D", "°").Replace("%%c", "Ø").Replace("%%p", "±");
        return s;
    }

    private static readonly string[] Aci = { "#000000", "#FF0000", "#FFFF00", "#00FF00", "#00FFFF", "#0000FF", "#FF00FF", "#FFFFFF", "#808080", "#C0C0C0" };

    /// <summary>A DXF colour number as a colour; by-layer and white read as the drawing's grey.</summary>
    public static string Color(int aci) => aci is > 0 and < 7 ? Aci[aci] : aci is 8 or 9 ? Aci[aci] : "#A8B4C0";

    /// <summary>
    /// Reads a drawing's linework into survey feet: the drawing's units by <paramref name="units"/>
    /// (Auto believes $INSUNITS, then the companion's units), labels rewritten for architecture.
    /// Returns what was used, for the notes.
    /// </summary>
    public static (List<CivilLine> lines, List<CivilLabel> labels, double feetPerUnit, string note) ToSurvey(
        Drawing d, LinkUnits units, string companionUnits, Units.UnitSystem labelsIn)
    {
        double f;
        string how;
        if (units != LinkUnits.Auto) { f = FeetPer(units); how = "set on the link"; }
        else if (d.InsUnits is { } code && FeetPerInsUnit(code) is { } byFile) { f = byFile; how = "from the drawing ($INSUNITS)"; }
        else if (companionUnits.StartsWith("Met", StringComparison.OrdinalIgnoreCase)) { f = 1 / 0.3048; how = "from the drawing's metric setting"; }
        else { f = 1; how = "assumed: the drawing does not say"; }
        Vec3 S(Vec3 v) => v * f;
        var lines = d.Lines.Select(l => new CivilLine(l.layer, Color(l.color), l.pts.Select(S).ToList(), l.closed)).ToList();
        var labels = d.Texts.Select(t => new CivilLabel(t.layer, Color(t.color), S(t.at), t.rotation, t.text,
                                                        CivilLabels.Architectural(t.text, f, labelsIn))).ToList();
        return (lines, labels, f, $"linework in {Describe(f)}, {how}");
    }
}

/// <summary>
/// Civil labels as an architect reads them: decimal feet become feet and inches (125.43' →
/// 125'-5 1/8"), elevations too (FF 100.25 → FF 100'-3"); metric figures are converted on an
/// imperial project. Bearings, stations and plain numbers are left as they are.
/// </summary>
public static class CivilLabels
{
    private static readonly Regex Feet = new(@"(?<![\d.+])(\d+\.\d+)\s*(?:'|FT\b|LF\b|ft\b)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex Elevation = new(@"\b(EL|ELEV|FF|FFE|FG|TC|TW|BW|INV|TOC|TOP|BOT|GR)(\.?\s*[:=]?\s*)(\d+\.\d+)(?!\s*['%])", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex Metres = new(@"(?<![\d.])(\d+(?:\.\d+)?)\s*m\b", RegexOptions.Compiled);

    // feet and inches (12'-6 1/2"), never a bearing's minutes and seconds (45°12'30"), which follow a degree sign
    private static readonly Regex FeetInches = new(@"(?<![°\d.])(\d+)'\s*-\s*(\d+)(?:\s+(\d+)/(\d+))?""", RegexOptions.Compiled);
    private static readonly Regex FeetOnly = new(@"(?<![°\d.])(\d+)'(?![\d""])", RegexOptions.Compiled);
    private static readonly Regex InchesOnly = new(@"(?<![°'\d/.])(\d+)(?:\s+(\d+)/(\d+))?""", RegexOptions.Compiled);

    /// <summary>
    /// The other way: an architectural figure as Civil letters it, in decimal feet to two places
    /// (12'-6" → 12.50'), or metres for a metric drawing. Bearings are left alone. Inches alone
    /// are a size or a spacing on a civil drawing ("6" PVC", "16" O.C.") and stay inches, unless
    /// the text is a dimension or nothing but a length ("6"" → 0.50'), as Civil Survey 4D rules it.
    /// </summary>
    public static string ToCivil(string text, bool metricDrawing = false, bool dimension = false)
    {
        string D(double ft) => metricDrawing
            ? (ft * 0.3048).ToString("0.000", CultureInfo.InvariantCulture) + " m"
            : ft.ToString("0.00", CultureInfo.InvariantCulture) + "'";
        double Frac(Group n, Group d) => n.Success && double.TryParse(d.Value, out var dd) && dd > 0 ? double.Parse(n.Value, CultureInfo.InvariantCulture) / dd : 0;
        var o = FeetInches.Replace(text, m => D(int.Parse(m.Groups[1].Value) + (int.Parse(m.Groups[2].Value) + Frac(m.Groups[3], m.Groups[4])) / 12.0));
        o = FeetOnly.Replace(o, m => D(int.Parse(m.Groups[1].Value)));
        if (dimension || InchesOnly.Match(o) is { Success: true } only && only.Value.Trim() == o.Trim())
            o = InchesOnly.Replace(o, m => D((int.Parse(m.Groups[1].Value) + Frac(m.Groups[2], m.Groups[3])) / 12.0));
        return o;
    }

    /// <param name="feetPerUnit">What one unit of the drawing's numbers is, so a metric drawing's bare figures are metres.</param>
    public static string Architectural(string text, double feetPerUnit, Units.UnitSystem system)
    {
        if (system == Units.UnitSystem.Metric) return text;
        string F(double ft) => Units.Length.Format(ft, Units.UnitSystem.Imperial);
        bool metricDrawing = Math.Abs(feetPerUnit - 1 / 0.3048) < 1e-9;
        double Unit(string s) => double.Parse(s, CultureInfo.InvariantCulture) * (metricDrawing ? feetPerUnit : 1);
        var o = Elevation.Replace(text, m => m.Groups[1].Value + m.Groups[2].Value + F(Unit(m.Groups[3].Value)));
        o = Feet.Replace(o, m => F(double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)));
        o = Metres.Replace(o, m => F(double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) / 0.3048));
        return o;
    }
}
