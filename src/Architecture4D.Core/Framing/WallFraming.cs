using Architecture4D.Core.Model;

namespace Architecture4D.Core.Framing;

/// <summary>The parts of a stud wall's frame (WALL-03).</summary>
public enum MemberKind { BottomPlate, TopPlate, Stud, CornerStud, Backing, KingStud, JackStud, Header, Sill, Cripple }

/// <summary>
/// One framing member in wall coordinates: <see cref="U0"/>..<see cref="U1"/> along the wall from
/// its start, <see cref="Z0"/>..<see cref="Z1"/> above its base. Every member spans the stud layer's
/// depth across the wall. <see cref="Size"/> is the nominal lumber, such as "2x6" or "(2) 2x10".
/// </summary>
public sealed record FrameMember(MemberKind Kind, double U0, double U1, double Z0, double Z1, string Size)
{
    /// <summary>Plates, headers and sills lie along the wall; everything else stands up.</summary>
    public bool Horizontal => Kind is MemberKind.BottomPlate or MemberKind.TopPlate or MemberKind.Header or MemberKind.Sill;
    /// <summary>The length to cut.</summary>
    public double Length => Horizontal ? U1 - U0 : Z1 - Z0;
}

/// <summary>An opening to frame, in wall coordinates (the rough opening).</summary>
public readonly record struct FrameOpening(double U0, double U1, double Z0, double Z1);

/// <summary>The frame of one wall and what was noticed while laying it out.</summary>
public sealed class WallFrame
{
    public List<FrameMember> Members { get; } = new();
    public List<string> Warnings { get; } = new();
    /// <summary>Depth of the studs across the wall (feet).</summary>
    public double StudDepth { get; init; }
    public string Lumber { get; init; } = "2x4";
}

/// <summary>
/// Lays out the frame of a wood stud wall (WALL-03): a bottom plate and a double top plate; studs
/// at the wall's spacing measured from its start; a stud at each end, doubled where another wall
/// meets the corner; backing studs either side of a wall that tees in; and at each opening king and
/// jack studs, a header sized by the span, a rough sill under a window and cripples above and below
/// on the stud layout. Doors cut the bottom plate.
/// </summary>
public static class WallFraming
{
    /// <summary>Actual thickness of dimensional lumber, 1-1/2".</summary>
    public const double Ply = 1.5 / 12;

    /// <summary>
    /// The stud depth of a framed assembly, or null when it is not a wood stud wall. A wall is
    /// framed when its structure layer is wood studs, or the insulation filling a stud cavity in an
    /// assembly named for its studs (such as "2x6").
    /// </summary>
    public static double? StudDepth(AssemblyType? asm)
    {
        var layer = asm?.Layers.FirstOrDefault(l => l.Function == LayerFunction.Structure);
        if (layer == null || layer.Thickness < 2.0 / 12) return null;
        if (layer.Material.Equals("Wood Stud", StringComparison.OrdinalIgnoreCase)) return layer.Thickness;
        if (layer.Material.StartsWith("Insulation", StringComparison.OrdinalIgnoreCase) &&
            System.Text.RegularExpressions.Regex.IsMatch(asm!.Name, @"\b2x\d+\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            return layer.Thickness;
        return null;
    }

    /// <summary>The nominal size of a member this deep: 3-1/2" is a 2x4, 5-1/2" a 2x6 and so on.</summary>
    public static string Nominal(double depth)
    {
        double inches = depth * 12;
        var sizes = new (double actual, string name)[] { (3.5, "2x4"), (5.5, "2x6"), (7.25, "2x8"), (9.25, "2x10"), (11.25, "2x12") };
        var best = sizes.OrderBy(s => Math.Abs(s.actual - inches)).First();
        return Math.Abs(best.actual - inches) < 0.3 ? best.name : $"2x {inches:0.##}\"";
    }

    /// <summary>
    /// Header depth for a span: up to 3' a 2x6, 4' a 2x8, 6' a 2x10, longer a 2x12. A simple rule of
    /// thumb for a bearing wall of a light house; real headers are sized for their loads.
    /// </summary>
    public static double HeaderDepth(double span) =>
        span <= 3 + 1e-9 ? 5.5 / 12 : span <= 4 + 1e-9 ? 7.25 / 12 : span <= 6 + 1e-9 ? 9.25 / 12 : 11.25 / 12;

    /// <summary>
    /// The frame of a wall <paramref name="height"/> tall whose stud layer runs from
    /// <paramref name="uStart"/> to <paramref name="uEnd"/> along it. <paramref name="cornerStart"/>
    /// and <paramref name="cornerEnd"/> double the end studs where another wall meets the corner;
    /// <paramref name="tees"/> are the centres and depths of walls that tee into this one's run.
    /// </summary>
    public static WallFrame Layout(double uStart, double uEnd, double height, double studDepth, double spacing,
                                   IReadOnlyList<FrameOpening> openings, bool cornerStart, bool cornerEnd,
                                   IReadOnlyList<(double u, double depth)> tees)
    {
        var f = new WallFrame { StudDepth = studDepth, Lumber = Nominal(studDepth) };
        string lumber = f.Lumber;
        const double t = Ply;
        if (uEnd - uStart < 3 * t || height < 4 * t) { f.Warnings.Add("the wall is too small to frame"); return f; }
        if (spacing < 4.0 / 12) { spacing = 16.0 / 12; f.Warnings.Add("stud spacing under 4\" is not used; framed at 16\""); }
        double zStud0 = t, zStud1 = height - 2 * t;

        // plates: doors cut the bottom plate
        var cuts = openings.Where(o => o.Z0 < 1e-6).Select(o => (o.U0, o.U1)).OrderBy(x => x.U0).ToList();
        double from = uStart;
        foreach (var (c0, c1) in cuts)
        {
            if (c0 - from > 1e-6) f.Members.Add(new(MemberKind.BottomPlate, from, Math.Min(c0, uEnd), 0, t, lumber));
            from = Math.Max(from, c1);
        }
        if (uEnd - from > 1e-6) f.Members.Add(new(MemberKind.BottomPlate, from, uEnd, 0, t, lumber));
        f.Members.Add(new(MemberKind.TopPlate, uStart, uEnd, height - 2 * t, height - t, lumber));
        f.Members.Add(new(MemberKind.TopPlate, uStart, uEnd, height - t, height, lumber));

        // the members that the stud layout must not land on
        var taken = new List<(double u0, double u1)>();
        void Stand(MemberKind kind, double u0, double z0, double z1)
        {
            if (z1 - z0 < 1e-6) return;
            f.Members.Add(new(kind, u0, u0 + t, z0, z1, lumber));
            taken.Add((u0, u0 + t));
        }
        Stand(MemberKind.Stud, uStart, zStud0, zStud1);
        Stand(MemberKind.Stud, uEnd - t, zStud0, zStud1);
        if (cornerStart) Stand(MemberKind.CornerStud, uStart + t, zStud0, zStud1);
        if (cornerEnd) Stand(MemberKind.CornerStud, uEnd - 2 * t, zStud0, zStud1);
        foreach (var (u, depth) in tees)
        {
            double a = u - depth / 2 - t, b = u + depth / 2;
            if (a > uStart + t && a + t < uEnd - t) Stand(MemberKind.Backing, a, zStud0, zStud1);
            if (b > uStart + t && b + t < uEnd - t) Stand(MemberKind.Backing, b, zStud0, zStud1);
        }

        // openings: kings, jacks, header, sill
        var framedOpenings = new List<(double k0, double k1, double headTop, double sill)>();
        foreach (var o in openings.OrderBy(o => o.U0))
        {
            double span = o.U1 - o.U0;
            if (span < 1e-6) continue;
            double hd = HeaderDepth(span);
            double headTop = o.Z1 + hd;
            string? flat = null;
            if (headTop > zStud1 + 1e-6)
            {
                // too close to the plates for an upright header: a 2x laid flat if it fits, else nothing
                hd = zStud1 - o.Z1;
                if (hd < 3.5 / 12 && hd >= t - 1e-9) { flat = $"flat {lumber}"; hd = t; }
                else if (hd < t - 1e-9) { f.Warnings.Add($"the opening at {o.U0:0.##}' runs up into the top plates; there is no room for a header"); hd = Math.Max(hd, 0); }
                headTop = o.Z1 + hd;
            }
            Stand(MemberKind.KingStud, o.U0 - 2 * t, zStud0, zStud1);
            Stand(MemberKind.KingStud, o.U1 + t, zStud0, zStud1);
            Stand(MemberKind.JackStud, o.U0 - t, zStud0, o.Z1);
            Stand(MemberKind.JackStud, o.U1, zStud0, o.Z1);
            if (hd > 1e-6)
            {
                int plies = studDepth <= 4.0 / 12 ? 2 : 3;
                f.Members.Add(new(MemberKind.Header, o.U0 - t, o.U1 + t, o.Z1, headTop, flat ?? $"({plies}) {Nominal(Math.Max(hd, 3.5 / 12))}"));
            }
            double sill = o.Z0 > zStud0 + 1e-6 ? o.Z0 : 0;
            if (sill > 0) f.Members.Add(new(MemberKind.Sill, o.U0, o.U1, sill - t, sill, lumber));
            framedOpenings.Add((o.U0 - 2 * t, o.U1 + 2 * t, headTop, sill));
        }

        // the stud layout, on centres from the start of the wall; inside an opening it becomes cripples
        for (double c = uStart + spacing; c < uEnd - 1e-6; c += spacing)
        {
            double u0 = c - t / 2;
            if (u0 < uStart + t - 1e-6 || u0 + t > uEnd - t + 1e-6) continue;
            var inOpening = framedOpenings.FirstOrDefault(o => u0 + t > o.k0 + 1e-6 && u0 < o.k1 - 1e-6);
            if (inOpening != default)
            {
                // cripples only fall between the jacks
                if (u0 < inOpening.k0 + 2 * t - 1e-6 || u0 + t > inOpening.k1 - 2 * t + 1e-6) continue;
                if (zStud1 - inOpening.headTop > 1.0 / 12) f.Members.Add(new(MemberKind.Cripple, u0, u0 + t, inOpening.headTop, zStud1, lumber));
                if (inOpening.sill > 0 && inOpening.sill - t - zStud0 > 1.0 / 12) f.Members.Add(new(MemberKind.Cripple, u0, u0 + t, zStud0, inOpening.sill - t, lumber));
                continue;
            }
            if (taken.Any(x => u0 < x.u1 - 1e-6 && u0 + t > x.u0 + 1e-6)) continue;
            Stand(MemberKind.Stud, u0, zStud0, zStud1);
        }
        return f;
    }

    /// <summary>The name a member goes by on a cut list.</summary>
    public static string PartName(MemberKind k) => k switch
    {
        MemberKind.BottomPlate => "Bottom plate",
        MemberKind.TopPlate => "Top plate",
        MemberKind.CornerStud => "Corner stud",
        MemberKind.Backing => "Backing stud",
        MemberKind.KingStud => "King stud",
        MemberKind.JackStud => "Jack stud",
        MemberKind.Sill => "Rough sill",
        _ => k.ToString(),
    };

    /// <summary>Board feet of a member: nominal thickness x width (inches) x length (feet) / 12.</summary>
    public static double BoardFeet(FrameMember m, double studDepth)
    {
        // nominal width from the actual: 3-1/2 → 4, 5-1/2 → 6, 7-1/4 → 8, 9-1/4 → 10, 11-1/4 → 12
        double Nom(double actualInches) => actualInches < 4 ? 4 : actualInches < 6 ? 6 : actualInches < 8 ? 8 : actualInches < 10 ? 10 : 12;
        if (m.Kind == MemberKind.Header && !m.Size.StartsWith("flat"))
        {
            int plies = m.Size.StartsWith("(3)") ? 3 : 2;
            return plies * 2 * Nom((m.Z1 - m.Z0) * 12) * m.Length / 12;
        }
        return 2 * Nom(studDepth * 12) * m.Length / 12;
    }

    /// <summary>The stock lengths lumber comes in (feet).</summary>
    public static readonly double[] Stock = { 8, 10, 12, 14, 16, 20 };

    /// <summary>
    /// The stock pieces a member is cut from: the shortest stock that holds it, or for a plate
    /// longer than the longest stock, as many full pieces as it needs.
    /// </summary>
    public static IEnumerable<double> StockFor(double length)
    {
        double longest = Stock[^1];
        while (length > longest + 1e-6) { yield return longest; length -= longest; }
        if (length > 1e-6) yield return Stock.First(s => s >= length - 1e-6);
    }
}
