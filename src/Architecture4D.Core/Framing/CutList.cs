using System.Globalization;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Framing;

/// <summary>One piece to cut: its mark (wall and number), what it is, the lumber, the length, and the stock board it comes out of.</summary>
public sealed record CutPiece(string Mark, Guid WallId, string Wall, string Part, string Size, double Length, int Board, double BoardLength);

/// <summary>
/// The framing cut list: every stud, plate, header, sill, jack, king and cripple of every framed wall as a piece
/// with its mark (W1-07), cut to the 1/16", and the stock board it is cut from. Pieces are packed into stock
/// lengths longest first (each piece into the first board it fits, a 1/8" saw kerf between cuts), so the list is
/// also the lumber order.
/// </summary>
public static class CutList
{
    public const double Kerf = 0.125 / 12;

    public static List<CutPiece> Build(Document doc, Guid? onlyWall = null)
    {
        var p = doc.Project;
        var raw = new List<(string mark, Guid wall, string wallName, string part, string size, double len)>();
        int wi = 0;
        foreach (var (e, _) in doc.All())
        {
            if (e is not Wall w || w.LastFrame is not { } fr) continue;
            wi++;
            if (onlyWall is { } ow && w.Id != ow) continue;
            string wm = string.IsNullOrWhiteSpace(w.Mark) ? $"W{wi}" : w.Mark!;
            int n = 0;
            foreach (var m in fr.Frame.Members.OrderBy(m => m.Kind).ThenBy(m => m.U0))
            {
                double len = m.U1 - m.U0 > m.Z1 - m.Z0 + 1e-9 && m.Kind is not (MemberKind.Stud or MemberKind.KingStud or MemberKind.JackStud or MemberKind.Cripple or MemberKind.CornerStud or MemberKind.Backing) ? m.U1 - m.U0 : m.Z1 - m.Z0;
                // a header of (2) 2x10 is two pieces of 2x10
                int plies = m.Size.StartsWith("(") && int.TryParse(m.Size[1..m.Size.IndexOf(')')], out var k) ? k : 1;
                string size = plies > 1 ? m.Size[(m.Size.IndexOf(')') + 1)..].Trim() : m.Size;
                for (int i = 0; i < plies; i++) raw.Add(($"{wm}-{++n:00}", w.Id, w.Name, WallFraming.PartName(m.Kind), size, len));
            }
        }
        // pack each size into stock boards, longest pieces first
        var result = new List<CutPiece>();
        foreach (var grp in raw.GroupBy(r => r.size))
        {
            var boards = new List<(double length, double left)>();
            foreach (var r in grp.OrderByDescending(r => r.len))
            {
                double need = r.len;
                // a piece longer than the longest stock is spliced from more than one
                if (need > WallFraming.Stock[^1] + 1e-6)
                {
                    foreach (var part in WallFraming.StockFor(need)) { boards.Add((part, 0)); result.Add(new CutPiece(r.mark, r.wall, r.wallName, r.part + " (spliced)", r.size, part, boards.Count, part)); }
                    continue;
                }
                int at = boards.FindIndex(b => b.left >= need - 1e-9);
                if (at < 0)
                {
                    double stock = WallFraming.Stock.First(s => s >= need - 1e-9);
                    boards.Add((stock, stock));
                    at = boards.Count - 1;
                }
                boards[at] = (boards[at].length, boards[at].left - need - Kerf);
                result.Add(new CutPiece(r.mark, r.wall, r.wallName, r.part, r.size, r.len, at + 1, boards[at].length));
            }
        }
        return result.OrderBy(c => c.Mark, StringComparer.Ordinal).ToList();
    }

    /// <summary>What to order: boards of each size and length.</summary>
    public static List<(string size, double length, int count)> Order(IEnumerable<CutPiece> pieces)
    {
        var list = new List<(string, double, int)>();
        foreach (var g in pieces.GroupBy(c => c.Size).OrderBy(g => g.Key))
            foreach (var l in g.GroupBy(c => c.Board).Select(b => b.First().BoardLength).GroupBy(x => x).OrderBy(x => x.Key))
                list.Add((g.Key, l.Key, l.Count()));
        return list;
    }

    /// <summary>Feet-inches to the 1/16": 7'-8 5/8".</summary>
    public static string Length16(double ft)
    {
        double inches = Math.Round(ft * 12 * 16) / 16;
        int whole = (int)Math.Floor(inches / 12);
        double rest = inches - whole * 12;
        int ri = (int)Math.Floor(rest + 1e-9);
        int sixteenths = (int)Math.Round((rest - ri) * 16);
        string frac = "";
        if (sixteenths > 0) { int num = sixteenths, den = 16; while (num % 2 == 0) { num /= 2; den /= 2; } frac = $" {num}/{den}"; }
        return $"{whole}'-{ri}{frac}\"";
    }
}
