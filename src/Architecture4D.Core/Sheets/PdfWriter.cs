using System.Globalization;
using System.Text;

namespace Architecture4D.Core.Sheets;

/// <summary>
/// Writes sheets as a vector PDF (PDF 1.4), one page per sheet at full size: lines as strokes with
/// their weights and dashes, text in the standard Helvetica fonts (every PDF reader has them, so
/// nothing is embedded). Streams are not compressed, which keeps the writer small and the output
/// easy to check.
/// </summary>
public static class PdfWriter
{
    private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

    public static byte[] Write(IEnumerable<SheetDrawing> sheets, string title = "Sheets")
    {
        var pages = sheets.ToList();
        if (pages.Count == 0) throw new ArgumentException("there are no sheets to print");
        var objects = new List<string>();
        int Add(string body) { objects.Add(body); return objects.Count; }

        int catalog = Add(""), pagesObj = Add("");
        int font = Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        int bold = Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>");
        var kids = new List<int>();
        foreach (var s in pages)
        {
            var content = Content(s);
            int stream = Add($"<< /Length {Encoding.Latin1.GetByteCount(content)} >>\nstream\n{content}\nendstream");
            kids.Add(Add($"<< /Type /Page /Parent {pagesObj} 0 R /MediaBox [0 0 {N(s.Width * 72)} {N(s.Height * 72)}] " +
                         $"/Resources << /Font << /F1 {font} 0 R /F2 {bold} 0 R >> >> /Contents {stream} 0 R >>"));
        }
        objects[catalog - 1] = $"<< /Type /Catalog /Pages {pagesObj} 0 R >>";
        objects[pagesObj - 1] = $"<< /Type /Pages /Kids [{string.Join(" ", kids.Select(k => $"{k} 0 R"))}] /Count {kids.Count} >>";
        int info = Add($"<< /Title {Literal(title)} /Producer (Architecture 4D) /CreationDate (D:{DateTime.UtcNow:yyyyMMddHHmmss}Z) >>");

        var sb = new StringBuilder("%PDF-1.4\n%âãÏÓ\n");
        var offsets = new List<int>();
        for (int i = 0; i < objects.Count; i++)
        {
            offsets.Add(Encoding.Latin1.GetByteCount(sb.ToString()));
            sb.Append(i + 1).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n");
        }
        int xref = Encoding.Latin1.GetByteCount(sb.ToString());
        sb.Append("xref\n0 ").Append(objects.Count + 1).Append("\n0000000000 65535 f \n");
        foreach (var o in offsets) sb.Append(o.ToString("D10", Ci)).Append(" 00000 n \n");
        sb.Append($"trailer\n<< /Size {objects.Count + 1} /Root {catalog} 0 R /Info {info} 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(sb.ToString());
    }

    private static string N(double v) => Math.Round(v, 3).ToString("0.###", Ci);

    private static string Content(SheetDrawing s)
    {
        var c = new StringBuilder("1 J 1 j\n");
        foreach (var l in s.Lines)
        {
            if (l.Points.Count < 2) continue;
            c.Append(N(l.Gray)).Append(" G ").Append(N(l.Gray)).Append(" g ").Append(N(l.Weight)).Append(" w ");
            c.Append(l.Dashed ? "[3 2] 0 d\n" : "[] 0 d\n");
            c.Append(N(l.Points[0].X * 72)).Append(' ').Append(N(l.Points[0].Y * 72)).Append(" m");
            for (int i = 1; i < l.Points.Count; i++) c.Append(' ').Append(N(l.Points[i].X * 72)).Append(' ').Append(N(l.Points[i].Y * 72)).Append(" l");
            c.Append(l.Filled ? " h B\n" : l.Closed ? " h S\n" : " S\n");
        }
        foreach (var t in s.Texts)
        {
            if (string.IsNullOrEmpty(t.Text)) continue;
            double w = SheetRenderer.TextWidth(t.Text, t.Size, t.Bold);
            double dx = t.Align switch { TextAlign.Center => -w / 2, TextAlign.Right => -w, _ => 0 };
            c.Append(N(t.Gray)).Append(" g BT /").Append(t.Bold ? "F2 " : "F1 ").Append(N(t.Size)).Append(" Tf ");
            if (Math.Abs(t.Angle) < 1e-9)
                c.Append(N((t.At.X + dx) * 72)).Append(' ').Append(N(t.At.Y * 72)).Append(" Td ");
            else
            {
                // rotate about the anchor, then step back along the baseline for the alignment
                double a = t.Angle * Math.PI / 180, cs = Math.Cos(a), sn = Math.Sin(a);
                double x = t.At.X + dx * cs, y = t.At.Y + dx * sn;
                c.Append(N(cs)).Append(' ').Append(N(sn)).Append(' ').Append(N(-sn)).Append(' ').Append(N(cs)).Append(' ')
                 .Append(N(x * 72)).Append(' ').Append(N(y * 72)).Append(" Tm ");
            }
            c.Append(Literal(t.Text)).Append(" Tj ET\n");
        }
        return c.ToString();
    }

    /// <summary>A PDF string in WinAnsi: brackets and backslashes escaped, typographic marks mapped.</summary>
    public static string Literal(string s)
    {
        var b = new StringBuilder("(");
        foreach (char ch in s)
        {
            char c = ch switch { '″' => '"', '′' => '\'', '−' => '-', '’' => '\'', '‘' => '\'', '“' or '”' => '"', _ => ch };
            if (c is '(' or ')' or '\\') b.Append('\\').Append(c);
            else if (c is >= ' ' and <= '~') b.Append(c);
            else
            {
                int code = c switch { '°' => 0xB0, '·' => 0xB7, '×' => 0xD7, '½' => 0xBD, '¼' => 0xBC, '¾' => 0xBE, '—' => 0x97, '–' => 0x96, _ => '?' };
                if (code == '?') b.Append('?'); else b.Append('\\').Append(Convert.ToString(code, 8).PadLeft(3, '0'));
            }
        }
        return b.Append(')').ToString();
    }
}
