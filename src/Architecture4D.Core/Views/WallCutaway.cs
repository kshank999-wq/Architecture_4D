using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Views;

/// <summary>One solid of a wall cutaway: its mesh, the colour it is shown in and the layer it belongs to (-1 for the frame).</summary>
public sealed record CutawayPart(Mesh Mesh, string Color, int Layer, string Name);

/// <summary>
/// A short piece of wall standing upright, each layer stepped back from the one outside it so all
/// of them show — the frame with its studs and plates, the cavity insulation, sheathing, paper,
/// lath, stucco, drywall and coats of paint — in each layer kind's colour. Shown in a wall's
/// Properties. Layers too thin to see are drawn a little thicker; the stepping shows every layer
/// whatever its thickness.
/// </summary>
public static class WallCutaway
{
    /// <summary>Feet each layer steps back from the next.</summary>
    public const double Step = 0.4;
    /// <summary>Thinnest a layer is drawn, feet (1/4").</summary>
    public const double MinThickness = 0.25 / 12;

    /// <param name="hidden">Layers left out, as on the wall.</param>
    /// <param name="showFrame">Draw studs and plates in the stud layer (with the cavity fill between them).</param>
    public static List<CutawayPart> Build(AssemblyType asm, LayerColors colors, ICollection<int>? hidden = null, bool showFrame = true, double height = 4)
    {
        var parts = new List<CutawayPart>();
        int n = asm.Layers.Count;
        double length = 1.6 + n * Step;
        int stud = asm.Layers.FindIndex(l => l.Function == LayerFunction.Structure);
        bool framed = Framing.WallFraming.StudDepth(asm) != null;
        double y = 0; // across the wall: exterior face at y = 0, going in
        for (int i = 0; i < n; i++)
        {
            var l = asm.Layers[i];
            double t = Math.Max(l.Thickness, MinThickness);
            double y0 = y, y1 = y + t;
            y = y1;
            // the exterior layer is cut back the most, so each layer inside it shows in a strip
            double x0 = (n - 1 - i) * Step, x1 = length;
            bool off = hidden?.Contains(i) == true;
            // the frame is its own choice: shown with the stud layer hidden it stands alone, without the cavity fill
            if (i == stud && framed && showFrame)
            {
                Frame(parts, asm, colors, l, i, x0, x1, y0, y1, height, cavityFill: !off);
                continue;
            }
            if (off) continue;
            var m = new MeshBuilder();
            m.AddExtrusion(Rect(x0, x1, y0, y1), 0, height);
            parts.Add(new CutawayPart(m.Mesh, colors.For(l), i, l.DisplayName));
        }
        return parts;
    }

    private static void Frame(List<CutawayPart> parts, AssemblyType asm, LayerColors colors, AssemblyLayer cavity, int index,
                              double x0, double x1, double y0, double y1, double height, bool cavityFill = true)
    {
        var spec = asm.Framing;
        bool steel = spec?.IsSteel == true;
        double w = (steel ? 1.625 : 1.5) / 12, pz = (steel ? 1.25 : 1.5) / 12;
        int tops = steel ? 1 : Math.Clamp(spec?.TopPlates ?? 2, 1, 2);
        double spacing = (spec?.Spacing ?? 16) / 12;
        string frameColor = colors.Colors.GetValueOrDefault(LayerKind.Framing, "#D8A85E");
        string sillColor = spec?.Base == BaseConnection.SlabOnGrade && !steel ? "#8FA05A" : frameColor;
        var frame = new MeshBuilder();
        var sill = new MeshBuilder();
        sill.AddExtrusion(Rect(x0, x1, y0, y1), 0, pz);
        frame.AddExtrusion(Rect(x0, x1, y0, y1), height - tops * pz, height);
        var studs = new List<double>();
        for (double c = x0; c < x1 - w; c += spacing) studs.Add(c);
        studs.Add(x1 - w);
        foreach (var s in studs) frame.AddExtrusion(Rect(s, s + w, y0, y1), pz, height - tops * pz);
        parts.Add(new CutawayPart(sill.Mesh, sillColor, -1, spec?.Base == BaseConnection.SlabOnGrade && !steel ? "PT sill plate" : steel ? "Bottom track" : "Bottom plate"));
        parts.Add(new CutawayPart(frame.Mesh, frameColor, -1, steel ? "Steel studs and track" : "Studs and top plates"));
        if (!cavityFill || !cavity.Material.StartsWith("Insulation", StringComparison.OrdinalIgnoreCase)) return;
        var fill = new MeshBuilder();
        var edges = studs.OrderBy(s => s).ToList();
        for (int k = 0; k + 1 < edges.Count; k++)
        {
            double a = edges[k] + w, b = edges[k + 1];
            if (b - a > 0.02) fill.AddExtrusion(Rect(a, b, y0 + 0.002, y1 - 0.002), pz, height - tops * pz);
        }
        parts.Add(new CutawayPart(fill.Mesh, colors.For(cavity), index, cavity.DisplayName));
    }

    private static List<Vec2> Rect(double x0, double x1, double y0, double y1) =>
        new() { new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1) };
}
