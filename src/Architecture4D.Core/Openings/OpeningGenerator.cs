using System.Globalization;
using Architecture4D.Core.Families;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;
using Architecture4D.Core.Parameters;

namespace Architecture4D.Core.Openings;

public enum Severity { Error, Warning, Info }

/// <summary>A problem found while regenerating, naming the component and, where there is one, the parameter at fault.</summary>
public sealed record OpeningDiagnostic(Severity Severity, string Component, string Message, string? Parameter = null)
{
    public override string ToString() => $"{Severity}: {Component}: {Message}" + (Parameter != null ? $" [{Parameter}]" : "");
}

/// <summary>How a piece is made solid from its elevation outline.</summary>
public enum PieceShape
{
    /// <summary><see cref="OpeningPiece.Outline"/> (X across, Z up) extruded through Y0..Y1.</summary>
    Slab,
    /// <summary>The band between <see cref="OpeningPiece.Outline"/> and <see cref="OpeningPiece.Inner"/> (same vertex count), through Y0..Y1, mitred at every corner.</summary>
    Ring,
    /// <summary><see cref="OpeningPiece.Outline"/> read as a section (Y across, Z up), run along X from X0 to X1.</summary>
    Prism,
}

/// <summary>One solid of a door or window, in the family's local frame: X across, Y toward the exterior, Z up.</summary>
public sealed record OpeningPiece(string Component, string Name, PieceShape Shape, IReadOnlyList<Vec2> Outline,
                                  IReadOnlyList<Vec2>? Inner, double Y0, double Y1, string Material, double X0 = 0, double X1 = 0);

/// <summary>Everything a door or window regenerates into, before it is meshed: the regeneration pipeline's output (§6).</summary>
public sealed class OpeningLayout
{
    public List<OpeningPiece> Pieces { get; } = new();
    public List<OpeningDiagnostic> Diagnostics { get; } = new();
    /// <summary>Derived measurements (panel width, glass area, rough opening...), as opposed to driving values.</summary>
    public Dictionary<string, double> Derived { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The unit's outer outline in elevation (X across, Z up).</summary>
    public List<Vec2> Outline { get; set; } = new();
    /// <summary>Every pane of glass in elevation.</summary>
    public List<List<Vec2>> Panes { get; } = new();
    /// <summary>Every grille bar in elevation, already clipped to its pane.</summary>
    public List<(int Pane, List<Vec2> Bar)> Grille { get; } = new();
    /// <summary>Plan marks in the local frame (Z ignored).</summary>
    public List<PlanCurve> Plan { get; } = new();
    /// <summary>Named points hardware is fixed to, for the inspector and for tests.</summary>
    public Dictionary<string, Vec3> Anchors { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool IsValid => Diagnostics.All(d => d.Severity != Severity.Error);

    /// <summary>The front elevation as an SVG drawing, 1 unit = 1 inch, for the creator's canvas and reports.</summary>
    public string ToSvg(double margin = 0.5)
    {
        var lines = Elevation().ToList();
        if (lines.Count == 0) return "<svg xmlns=\"http://www.w3.org/2000/svg\"/>";
        double x0 = lines.Min(l => l.Line.Min(q => q.X)) - margin, x1 = lines.Max(l => l.Line.Max(q => q.X)) + margin;
        double z0 = lines.Min(l => l.Line.Min(q => q.Y)) - margin, z1 = lines.Max(l => l.Line.Max(q => q.Y)) + margin;
        string F(double v) => (v * 12).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        var sb = new System.Text.StringBuilder();
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"{F(x0)} {F(-z1)} {F(x1 - x0)} {F(z1 - z0)}\" width=\"{F(x1 - x0)}in\" height=\"{F(z1 - z0)}in\">");
        sb.Append("<g fill=\"none\" stroke-linejoin=\"round\">");
        foreach (var (component, line, closed) in lines)
        {
            string colour = component switch { "Glazing" => "#3b82c4", "Grille" => "#555", "Hardware" => "#b45309", "Infill" => "#bbb", "Casing" or "Sill" or "Stool" => "#777", _ => "#111" };
            string pts = string.Join(" ", line.Select(q => $"{F(q.X)},{F(-q.Y)}"));
            sb.Append($"<{(closed ? "polygon" : "polyline")} points=\"{pts}\" stroke=\"{colour}\" stroke-width=\"0.15\"><title>{System.Net.WebUtility.HtmlEncode(component)}</title></{(closed ? "polygon" : "polyline")}>");
        }
        sb.Append("</g></svg>");
        return sb.ToString();
    }

    /// <summary>Front elevation linework (X across, Z up): what the creator's canvas and an elevation view draw.</summary>
    public IEnumerable<(string Component, List<Vec2> Line, bool Closed)> Elevation()
    {
        foreach (var p in Pieces)
        {
            switch (p.Shape)
            {
                case PieceShape.Slab: yield return (p.Component, p.Outline.ToList(), true); break;
                case PieceShape.Ring:
                    yield return (p.Component, p.Outline.ToList(), true);
                    yield return (p.Component, p.Inner!.ToList(), true);
                    break;
                case PieceShape.Prism:
                    double z0 = p.Outline.Min(q => q.Y), z1 = p.Outline.Max(q => q.Y);
                    yield return (p.Component, new List<Vec2> { new(p.X0, z0), new(p.X1, z0), new(p.X1, z1), new(p.X0, z1) }, true);
                    break;
            }
        }
    }
}

/// <summary>
/// Regenerates a door or window family from its <see cref="OpeningAssembly"/> and resolved parameters (§6
/// "Regeneration pipeline"): the outline, then the frame, leaves or sashes, panels, glazing, divisions and anchored
/// hardware, then checks, plan symbols and derived values.
///
/// Every component is rebuilt from the parameters each time; nothing is scaled. A request that cannot be built
/// (a stile wider than half the leaf, a rise taller than a semicircle) is an error naming the parameter, and the
/// caller keeps the last valid model.
/// </summary>
public static class OpeningGenerator
{
    private const double Inch = 1.0 / 12;

    // ------------------------------------------------------------------ entry points

    /// <summary>Lays the opening out without meshing it: for the creator, for checks and for tests.</summary>
    public static OpeningLayout Evaluate(FamilyDefinition fam, ResolvedParameters p)
    {
        var a = fam.Assembly ?? throw new InvalidOperationException($"{fam.Name} is not a door or window made in the creator");
        var L = new OpeningLayout();
        var ctx = new Ctx(a, p, L);
        try
        {
            if (a.Kind == OpeningKind.Door) Door(ctx);
            else Window(ctx);
        }
        catch (FormulaException e)
        {
            L.Diagnostics.Add(new OpeningDiagnostic(Severity.Error, "Parameters", e.Message));
        }
        return L;
    }

    /// <summary>Meshes the opening into <paramref name="g"/> at <paramref name="placement"/>.</summary>
    public static void Build(FamilyDefinition fam, ResolvedParameters p, Mat4 placement, ElementGeometry g)
    {
        var L = Evaluate(fam, p);
        foreach (var d in L.Diagnostics.Where(d => d.Severity != Severity.Info)) g.Warnings.Add($"{fam.Name}: {d.Component}: {d.Message}");
        if (!L.IsValid) return;

        foreach (var piece in L.Pieces) Mesh(piece, placement, g);
        foreach (var c in L.Plan)
            g.Plan.Add(c with { Points = c.Points.Select(q => placement.TransformPoint(q.At(0)).XY).ToList() });
        foreach (var (k, v) in L.Derived) g.Quantities[k] = v;
    }

    /// <summary>
    /// The opening meshed component by component (frame, leaf, glazing, hardware...), in drawing
    /// order, for exports that keep the parts apart (IFC). Empty when the layout has errors.
    /// </summary>
    public static List<(string Component, ElementGeometry Geometry)> BuildParts(FamilyDefinition fam, ResolvedParameters p, Mat4 placement)
    {
        var L = Evaluate(fam, p);
        var parts = new List<(string, ElementGeometry)>();
        if (!L.IsValid) return parts;
        foreach (var grp in L.Pieces.GroupBy(x => x.Component))
        {
            var g = new ElementGeometry();
            foreach (var piece in grp) Mesh(piece, placement, g);
            parts.Add((grp.Key, g));
        }
        return parts;
    }

    private static void Mesh(OpeningPiece piece, Mat4 m, ElementGeometry g)
    {
        var b = g.For(piece.Material);
        // elevation (x, z) extruded through y: profile y -> world z, extrusion -> world -y
        var elevation = m * Mat4.RotationX(Math.PI / 2);
        switch (piece.Shape)
        {
            case PieceShape.Slab:
                if (Polygon.Area(piece.Outline) > 1e-9) b.AddExtrusion(piece.Outline, -piece.Y1, -piece.Y0, elevation);
                break;
            case PieceShape.Ring:
                var o = piece.Outline; var i = piece.Inner!;
                for (int k = 0; k < o.Count; k++)
                {
                    var quad = new List<Vec2> { o[k], o[(k + 1) % o.Count], i[(k + 1) % i.Count], i[k] };
                    if (Polygon.Area(quad) > 1e-9) b.AddExtrusion(quad, -piece.Y1, -piece.Y0, elevation);
                }
                break;
            case PieceShape.Prism:
                // section (y, z) run along x: (a, b, e) -> (e, a, b)
                if (Polygon.Area(piece.Outline) > 1e-9)
                    b.AddExtrusion(piece.Outline, piece.X0, piece.X1, m * Mat4.RotationZ(Math.PI / 2) * Mat4.RotationX(Math.PI / 2));
                break;
        }
    }

    // ------------------------------------------------------------------ shared state

    private sealed class Ctx
    {
        public readonly OpeningAssembly A;
        public readonly ResolvedParameters P;
        public readonly OpeningLayout L;
        public Ctx(OpeningAssembly a, ResolvedParameters p, OpeningLayout l) { A = a; P = p; L = l; }

        public double N(string name, double fallback) => P.Values.ContainsKey(name) ? P.Num(name) : fallback;
        public int I(string name, int fallback) => (int)Math.Round(N(name, fallback));
        public string M(string name, string fallback) => P.Text(name, fallback) is { Length: > 0 } t ? t : fallback;
        public void Error(string component, string message, string? parameter = null) => L.Diagnostics.Add(new(Severity.Error, component, message, parameter));
        public void Warn(string component, string message, string? parameter = null) => L.Diagnostics.Add(new(Severity.Warning, component, message, parameter));
        public void Add(string component, string name, PieceShape shape, List<Vec2> outline, double y0, double y1, string material, List<Vec2>? inner = null, double x0 = 0, double x1 = 0)
        {
            if (outline.Count < 3) return;
            L.Pieces.Add(new OpeningPiece(component, name, shape, outline, inner, Math.Min(y0, y1), Math.Max(y0, y1), material, x0, x1));
        }
    }

    // ------------------------------------------------------------------ outline

    /// <summary>The unit outline at a size, from the assembly's shape. Z from <paramref name="z0"/> up; X centred.</summary>
    private static List<Vec2>? Outline(Ctx c, double width, double height, double z0, string component)
    {
        var a = c.A;
        double rise = 0;
        switch (a.Shape)
        {
            case OpeningShape.Rectangle:
                return Rect(-width / 2, width / 2, z0, z0 + height);
            case OpeningShape.Arch:
                rise = a.ArchRule == ArchRule.ProportionalRise ? c.N("Arch Rise Ratio", 0.2) * width : c.N("Arch Rise", width * 0.2);
                c.L.Derived["Arch Rise"] = rise;
                if (rise <= 1e-6) { c.Error(component, "the arch has no rise", a.ArchRule == ArchRule.ProportionalRise ? "Arch Rise Ratio" : "Arch Rise"); return null; }
                if (rise > width / 2 + 1e-9) { c.Error(component, $"an arch can rise at most half its width ({Fmt(width / 2)}); it was given {Fmt(rise)}. Use Round Top for a semicircle.", a.ArchRule == ArchRule.ProportionalRise ? "Arch Rise Ratio" : "Arch Rise"); return null; }
                if (rise >= height) { c.Error(component, $"the arch's rise ({Fmt(rise)}) is not less than the height ({Fmt(height)})", "Height"); return null; }
                break;
            case OpeningShape.RoundTop:
                rise = width / 2;
                c.L.Derived["Arch Rise"] = rise;
                if (rise >= height) { c.Error(component, $"a round top {Fmt(width)} wide needs more than {Fmt(rise)} of height", "Height"); return null; }
                break;
            case OpeningShape.Round:
                return SketchLoop.Circle(new Vec2(0, z0 + width / 2), width / 2).ToPolygon(6).Select(q => q).ToList();
            case OpeningShape.Custom:
                if (a.CustomOutline is not { Count: >= 2 }) { c.Error(component, "the traced outline is missing"); return null; }
                var loop = OpeningAssembly.FromUnit(a.CustomOutline, width, height).Map(q => new Vec2(q.X, q.Y + z0));
                var sketch = new Sketch { Outer = loop };
                foreach (var issue in sketch.Validate()) c.Error(component, issue.Message);
                if (a.TracedAspect is { } traced && loop.Segments.Any(s => s.IsArc) && Math.Abs(width / height / traced - 1) > 0.01)
                    c.Warn(component, $"the traced curves were drawn at {traced:0.###}:1 and are now {width / height:0.###}:1, so they keep their included angle but not their exact shape", "Width");
                return CCW(loop.ToPolygon(6));
        }
        return CCW(SketchLoop.Arch(width, height, rise).Map(q => new Vec2(q.X, q.Y + z0)).ToPolygon(6));
    }

    // ------------------------------------------------------------------ doors

    private static void Door(Ctx c)
    {
        var a = c.A; var L = c.L;
        double W = c.N("Width", 3), H = c.N("Height", 80 * Inch);
        double T = c.N("HostThickness", 0.5);
        double FW = c.N("Frame Width", 0.75 * Inch), FD = c.N("Frame Depth", T);
        double LT = c.N("Leaf Thickness", 1.75 * Inch), C = c.N("Clearance", 0.125 * Inch);
        double S = c.N("Stile Width", 4.5 * Inch), R = c.N("Rail Width", 4.5 * Inch), BR = c.N("Bottom Rail Width", 8 * Inch);
        double TH = c.N("Transom Height", 0), SW = c.N("Sidelight Width", 0);
        double thr = a.Threshold ? c.N("Threshold Height", 0.5 * Inch) : 0;
        string frameMat = c.M("Frame Material", "Paint - Warm White"), leafMat = c.M("Leaf Material", "Wood - Oak");
        string glassMat = c.M("Glass Material", "Glass"), hwMat = c.M("Hardware Material", "Stainless Steel");

        if (!PositiveAll(c, "Door", ("Width", W), ("Height", H), ("Frame Width", FW), ("Leaf Thickness", LT))) return;
        if (FD > T + 1e-6) c.Warn("Frame", $"the jamb ({Fmt(FD)}) is deeper than the wall ({Fmt(T)})", "Frame Depth");
        if ((TH > 0 || SW > 0) && a.Shape != OpeningShape.Rectangle)
        { c.Error("Frame", "transoms and sidelights are only built on rectangular doors", TH > 0 ? "Transom Height" : "Sidelight Width"); return; }

        // ---- the unit: door opening, sidelights, transom; frame around it all ----
        double side = SW > 0 ? SW + FW : 0, top = TH > 0 ? FW + TH : 0;
        var opening = Outline(c, W, H, 0, "Opening");
        if (opening == null) return;
        var unitOpening = side > 0 || top > 0 ? Rect(-W / 2 - side, W / 2 + side, 0, H + top) : opening;
        var frameOuter = OffsetEdges(unitOpening, n => n.Y < -0.7 ? 0 : FW);
        if (!Simple(frameOuter)) { c.Error("Frame", "the frame does not fit around the opening", "Frame Width"); return; }
        c.Add("Frame", "Jambs and head", PieceShape.Ring, frameOuter, -FD / 2, FD / 2, frameMat, unitOpening);
        L.Outline = frameOuter;
        double fow = Width(frameOuter), foh = Height(frameOuter);
        L.Derived["Frame Outside Width"] = fow;
        L.Derived["Frame Outside Height"] = foh;
        L.Derived["Rough Width"] = fow + c.N("Shim Space", 0.25 * Inch) * 2;
        L.Derived["Rough Height"] = foh + c.N("Shim Space", 0.25 * Inch);

        // sidelights and transom: mullions in the frame's material, glass behind a bead
        if (SW > 0)
            foreach (int s in new[] { -1, 1 })
            {
                double xi = s * (W / 2), xo = s * (W / 2 + FW);
                c.Add("Frame", "Sidelight mullion", PieceShape.Slab, Rect(Math.Min(xi, xo), Math.Max(xi, xo), 0, H), -FD / 2, FD / 2, frameMat);
                var lite = Rect(s < 0 ? -W / 2 - side : W / 2 + FW, s < 0 ? -W / 2 - FW : W / 2 + side, 0, H);
                Glaze(c, "Sidelight", lite, 0.25 * Inch, glassMat, frameMat, FD * 0.5);
            }
        if (TH > 0)
        {
            c.Add("Frame", "Transom bar", PieceShape.Slab, Rect(-W / 2 - side, W / 2 + side, H, H + FW), -FD / 2, FD / 2, frameMat);
            Glaze(c, "Transom", Rect(-W / 2 - side, W / 2 + side, H + FW, H + top), 0.25 * Inch, glassMat, frameMat, FD * 0.5);
        }

        // ---- casing, both faces; it runs to the floor ----
        if (a.Casing)
        {
            double cw = c.N("Casing Width", 3.5 * Inch), ct = c.N("Casing Thickness", 0.75 * Inch), rv = c.N("Reveal", 0.25 * Inch);
            var casingInner = OffsetEdges(unitOpening, n => n.Y < -0.7 ? 0 : FW - rv);
            var casingOuter = OffsetEdges(unitOpening, n => n.Y < -0.7 ? 0 : FW - rv + cw);
            string cm = c.M("Casing Material", frameMat);
            c.Add("Casing", "Interior casing", PieceShape.Ring, casingOuter, -T / 2 - ct, -T / 2, cm, casingInner);
            if (a.ExteriorCasing) c.Add("Casing", "Exterior casing", PieceShape.Ring, casingOuter, T / 2, T / 2 + ct, cm, casingInner);
        }

        if (thr > 0)
            c.Add("Threshold", "Threshold", PieceShape.Prism,
                  new List<Vec2> { new(-T / 2, 0), new(T / 2, 0), new(T / 2, thr * 0.3), new(0, thr), new(-T / 2, thr * 0.3) },
                  0, 0, c.M("Threshold Material", "Aluminum - Clear"), null, -W / 2, W / 2);

        // ---- leaves ----
        var clear = OffsetEdges(opening, n => n.Y < -0.7 ? 0 : -C);
        double zb = thr + C;
        var leaves = LeafSpans(c, W, C, S);
        if (leaves == null) return;

        double leafW = leaves.Max(l => l.x1 - l.x0);
        L.Derived["Leaf Width"] = leafW;
        L.Derived["Leaf Height"] = Height(clear) - zb;
        L.Derived["Clear Width"] = a.DoorOperation is DoorOperation.SingleHinged or DoorOperation.DoubleHinged
            ? W - (a.DoorOperation == DoorOperation.DoubleHinged ? 2 : 1) * LT
            : a.DoorOperation == DoorOperation.Sliding ? W / 2 - S : W;

        for (int k = 0; k < leaves.Count; k++)
        {
            var (x0, x1, y0, y1, hingeLeft, active) = leaves[k];
            var leaf = ClipRect(clear, x0, x1, zb, double.MaxValue);
            if (leaf.Count < 3 || Polygon.Area(leaf) < 1e-6) { c.Error("Leaf", "the leaf has no area", "Width"); return; }
            string leafName = leaves.Count > 1 ? $"Leaf {k + 1}" : "Leaf";
            Leaf(c, leafName, leaf, y0, y1, leafMat, glassMat, k == 0);
            Hardware(c, leafName, leaf, y0, y1, hingeLeft, active, hwMat);
        }

        DoorPlan(c, W, T, FW, leaves);
    }

    /// <summary>The leaves across the opening: x range, y range (track), which side the hinge is on, whether it is the active leaf.</summary>
    private static List<(double x0, double x1, double y0, double y1, bool hingeLeft, bool active)>? LeafSpans(Ctx c, double W, double C, double S)
    {
        double LT = c.N("Leaf Thickness", 1.75 * Inch);
        var r = new List<(double, double, double, double, bool, bool)>();
        switch (c.A.DoorOperation)
        {
            case DoorOperation.SingleHinged:
            case DoorOperation.Pocket:
            case DoorOperation.Fixed:
                r.Add((-W / 2 + C, W / 2 - C, -LT / 2, LT / 2, true, true));
                break;
            case DoorOperation.DoubleHinged:
            {
                double split = c.N("Leaf Split", 0.5);
                if (split <= 0.1 || split >= 0.9) { c.Error("Leaf", "the paired leaf split must leave each leaf at least a tenth of the width", "Leaf Split"); return null; }
                double xs = -W / 2 + W * split;
                r.Add((-W / 2 + C, xs - C / 2, -LT / 2, LT / 2, true, true));
                r.Add((xs + C / 2, W / 2 - C, -LT / 2, LT / 2, false, false));
                break;
            }
            case DoorOperation.Sliding:
            {
                double lap = S, gap = 0.25 * Inch;
                r.Add((-W / 2 + C, lap / 2, -LT - gap / 2, -gap / 2, true, false));   // interior track: fixed panel
                r.Add((-lap / 2, W / 2 - C, gap / 2, LT + gap / 2, true, true));      // exterior track: the one that slides
                break;
            }
            case DoorOperation.Bifold:
            {
                int n = Math.Max(2, c.I("Leaf Count", 4));
                if (n % 2 == 1) c.Warn("Leaf", "a bifold with an odd number of panels folds to one side", "Leaf Count");
                double each = (W - 2 * C - (n - 1) * C) / n;
                for (int k = 0; k < n; k++)
                {
                    double x0 = -W / 2 + C + k * (each + C);
                    r.Add((x0, x0 + each, -LT / 2, LT / 2, k < n / 2, k == n / 2 - 1));
                }
                break;
            }
        }
        foreach (var (x0, x1, _, _, _, _) in r)
            if (x1 - x0 < 2 * S + Inch)
            {
                c.Error("Leaf", $"a leaf {Fmt(x1 - x0)} wide cannot take two {Fmt(S)} stiles and a panel", "Stile Width");
                return null;
            }
        return r;
    }

    /// <summary>A leaf: flush slab, or stiles and rails with a grid of panels, glass or louvers.</summary>
    private static void Leaf(Ctx c, string name, List<Vec2> leaf, double y0, double y1, string leafMat, string glassMat, bool first)
    {
        var a = c.A; var L = c.L;
        double LT = y1 - y0, mid = (y0 + y1) / 2;
        if (a.Flush)
        {
            c.Add("Leaf", name, PieceShape.Slab, leaf, y0, y1, leafMat);
            return;
        }

        double S = c.N("Stile Width", 4.5 * Inch), R = c.N("Rail Width", 4.5 * Inch), BR = c.N("Bottom Rail Width", 8 * Inch);
        var inner = OffsetEdges(leaf, n => n.Y < -0.7 ? -BR : n.Y > 0.3 ? -R : -S);
        if (!Simple(inner) || Polygon.Area(inner) < 1e-6) { c.Error("Panels", "the stiles and rails leave no room for panels", "Stile Width"); return; }
        c.Add("Leaf", $"{name} stiles and rails", PieceShape.Ring, leaf, y0, y1, leafMat, inner);

        int rows = a.Cells.Count;
        double minX = inner.Min(q => q.X), maxX = inner.Max(q => q.X), minZ = inner.Min(q => q.Y), maxZ = inner.Max(q => q.Y);
        var weights = Enumerable.Range(0, rows).Select(r => r < a.RowWeights.Count && a.RowWeights[r] > 0 ? a.RowWeights[r] : 1).ToList();
        double avail = maxZ - minZ - (rows - 1) * R;
        if (avail <= Inch) { c.Error("Panels", $"{rows} rows of panels do not fit in a leaf this tall", "Height"); return; }

        double z = minZ;
        for (int r = 0; r < rows; r++)
        {
            double h = avail * weights[r] / weights.Sum();
            double zTop = r == rows - 1 ? double.MaxValue : z + h;
            var row = a.Cells[r];
            int cols = Math.Max(1, row.Count);
            double colW = (maxX - minX - (cols - 1) * S) / cols;
            if (colW < Inch) { c.Error("Panels", $"{cols} panels across leave each {Fmt(colW)} wide", "Stile Width"); return; }
            if (h < Inch) { c.Error("Panels", $"row {r + 1} is only {Fmt(h)} tall", "Rail Width"); return; }
            if (first)
            {
                if (r == 0) L.Derived["Panel Width"] = colW;
                L.Derived[$"Panel Height {r + 1}"] = h;
            }

            for (int k = 0; k < cols; k++)
            {
                double cx0 = minX + k * (colW + S);
                var cell = ClipRect(inner, cx0, cx0 + colW, z, zTop);
                if (cell.Count < 3) continue;
                var fill = row.Count > 0 ? row[k] : CellFill.Panel;
                string cellName = $"{name} r{r + 1}c{k + 1}";
                switch (fill)
                {
                    case CellFill.Panel: Panel(c, cellName, cell, mid, LT, leafMat); break;
                    case CellFill.Glass: Glaze(c, cellName, cell, 0.5 * Inch, glassMat, leafMat, LT); break;
                    case CellFill.Louver: Louvers(c, cellName, cell, mid, LT, leafMat); break;
                }
                if (k < cols - 1)
                {
                    var stile = ClipRect(inner, cx0 + colW, cx0 + colW + S, z, zTop);
                    if (stile.Count >= 3) c.Add("Leaf", $"{name} mid stile", PieceShape.Slab, stile, y0, y1, leafMat);
                }
            }
            if (r < rows - 1)
            {
                var rail = ClipRect(inner, minX, maxX, z + h, z + h + R);
                if (rail.Count >= 3) c.Add("Leaf", $"{name} mid rail", PieceShape.Slab, rail, y0, y1, leafMat);
            }
            z += h + R;
        }
    }

    private static void Panel(Ctx c, string name, List<Vec2> cell, double mid, double LT, string mat)
    {
        double recess = c.N("Panel Recess", 0.25 * Inch), bevel = c.N("Panel Bevel", 1.5 * Inch);
        switch (c.A.PanelStyle)
        {
            case PanelStyle.Flat:
                c.Add("Panels", name, PieceShape.Slab, cell, mid - LT / 2 + Inch / 8, mid + LT / 2 - Inch / 8, mat);
                break;
            case PanelStyle.Recessed:
                c.Add("Panels", name, PieceShape.Slab, cell, mid - LT / 2 + recess, mid + LT / 2 - recess, mat);
                break;
            case PanelStyle.Raised:
                c.Add("Panels", name, PieceShape.Slab, cell, mid - LT / 2 + recess, mid + LT / 2 - recess, mat);
                var field = OffsetEdges(cell, _ => -bevel);
                if (Simple(field) && Polygon.Area(field) > 1e-6)
                    c.Add("Panels", name + " field", PieceShape.Slab, field, mid - LT / 2 + recess / 3, mid + LT / 2 - recess / 3, mat);
                else c.Warn("Panels", $"{name} is too small for a {Fmt(bevel)} raised field; it is left flat", "Panel Bevel");
                break;
        }
    }

    private static void Louvers(Ctx c, string name, List<Vec2> cell, double mid, double LT, string mat)
    {
        double pitch = c.N("Louver Pitch", 1.5 * Inch), slat = 0.375 * Inch;
        double z0 = cell.Min(q => q.Y), z1 = cell.Max(q => q.Y);
        int n = (int)Math.Floor((z1 - z0) / pitch);
        if (n < 1) { c.Warn("Panels", $"{name} is too short for a louver", "Louver Pitch"); return; }
        double half = LT / 2 * 0.8;
        for (int k = 0; k < n; k++)
        {
            double zc = z0 + (k + 0.5) * (z1 - z0) / n;
            foreach (var (xa, xb) in Spans(cell, zc))
                c.Add("Panels", $"{name} louver {k + 1}", PieceShape.Prism,
                      new List<Vec2> { new(mid - half, zc - pitch * 0.4), new(mid - half, zc - pitch * 0.4 + slat), new(mid + half, zc + pitch * 0.4), new(mid + half, zc + pitch * 0.4 - slat) },
                      0, 0, mat, null, xa, xb);
        }
    }

    /// <summary>Glass in a pane with a bead round it on both faces.</summary>
    private static void Glaze(Ctx c, string name, List<Vec2> pane, double bead, string glassMat, string beadMat, double depth)
    {
        double gt = c.N("Glass Thickness", 0.25 * Inch);
        int layers = Math.Clamp(c.I("Glass Layers", 1), 1, 3);
        c.L.Panes.Add(pane);
        int paneIndex = c.L.Panes.Count - 1;
        double t = layers == 1 ? gt : Math.Min(gt / (2 * layers - 1), 0.125 * Inch);
        for (int k = 0; k < layers; k++)
        {
            double yc = layers == 1 ? 0 : -gt / 2 + t / 2 + k * (gt - t) / (layers - 1);
            c.Add("Glazing", layers == 1 ? name + " glass" : $"{name} glass {k + 1}", PieceShape.Slab, pane, yc - t / 2, yc + t / 2, glassMat);
        }
        var beadInner = OffsetEdges(pane, _ => -bead);
        if (Simple(beadInner) && Polygon.Area(beadInner) > 1e-6 && depth > gt)
        {
            double face = Math.Max(gt / 2 + Inch / 16, depth / 2 - Inch / 16);
            c.Add("Glazing", name + " bead", PieceShape.Ring, pane, gt / 2, face, beadMat, beadInner);
            c.Add("Glazing", name + " bead", PieceShape.Ring, pane, -face, -gt / 2, beadMat, beadInner);
        }
        c.L.Derived["Glass Area"] = c.L.Derived.GetValueOrDefault("Glass Area") + Polygon.Area(pane);
        Grille(c, paneIndex, pane, depth, beadMat);
    }

    // ------------------------------------------------------------------ windows

    private static void Window(Ctx c)
    {
        var a = c.A; var L = c.L;
        double W = c.N("Width", 3), H = c.N("Height", 4);
        double sill = c.N("Sill Height", 3);
        double T = c.N("HostThickness", 0.5);
        double FW = c.N("Frame Width", 2 * Inch), FD = Math.Min(c.N("Frame Depth", 4.5 * Inch), T);
        double SWd = c.N("Sash Width", 2 * Inch), MR = c.N("Meeting Rail Width", 1.25 * Inch), ST = c.N("Sash Thickness", 1.5 * Inch);
        double MW = c.N("Mullion Width", 2 * Inch), TH = c.N("Transom Height", 0);
        int units = Math.Max(1, c.I("Units", 1));
        string frameMat = c.M("Frame Material", "Paint - Warm White"), sashMat = c.M("Sash Material", frameMat);
        string glassMat = c.M("Glass Material", "Glass");

        if (!PositiveAll(c, "Window", ("Width", W), ("Height", H), ("Frame Width", FW), ("Frame Depth", FD))) return;

        var outer = Outline(c, W, H, sill, "Outline");
        if (outer == null) return;
        L.Outline = outer;
        var frameInner = OffsetEdges(outer, _ => -FW);
        if (!Simple(frameInner) || Polygon.Area(frameInner) < 1e-6) { c.Error("Frame", $"a {Fmt(FW)} frame does not fit inside the outline", "Frame Width"); return; }
        c.Add("Frame", "Frame", PieceShape.Ring, outer, -FD / 2, FD / 2, frameMat, frameInner);
        L.Derived["Frame Outside Width"] = Width(outer);
        L.Derived["Frame Outside Height"] = Height(outer);
        L.Derived["Rough Width"] = Width(outer) + 2 * c.N("Shim Space", 0.25 * Inch);
        L.Derived["Rough Height"] = Height(outer) + 2 * c.N("Shim Space", 0.25 * Inch);

        Infill(c, outer, T);
        Trim(c, outer, W, sill, T, FD, frameMat);

        // ---- traced panes replace the sash grid ----
        if (a.CustomPanes is { Count: > 0 })
        {
            var sk = new Sketch { Outer = new SketchLoop(SketchLoop.Polygon(frameInner).Segments) };
            foreach (var pane in a.CustomPanes)
                sk.Inner.Add(OpeningAssembly.FromUnit(pane, W, H).Map(q => new Vec2(q.X, q.Y + sill)));
            var issues = sk.Validate();
            foreach (var i in issues) c.Error("Glazing", i.Message);
            if (issues.Count > 0) return;
            foreach (var loop in sk.Inner) Glaze(c, "Pane", CCW(loop.ToPolygon(6)), 0.5 * Inch, glassMat, sashMat, FD);
            return;
        }

        // ---- transom across the top ----
        var body = frameInner;
        if (TH > 0)
        {
            double top = frameInner.Max(q => q.Y), tz = top - TH;
            if (tz - MW <= frameInner.Min(q => q.Y) + Inch) { c.Error("Transom", "the transom leaves no room below it", "Transom Height"); return; }
            var bar = ClipRect(frameInner, -W, W, tz - MW, tz);
            c.Add("Frame", "Transom bar", PieceShape.Slab, bar, -FD / 2, FD / 2, frameMat);
            var light = ClipRect(frameInner, -W, W, tz, double.MaxValue);
            Glaze(c, "Transom", light, 0.5 * Inch, glassMat, sashMat, FD);
            body = ClipRect(frameInner, -W, W, -double.MaxValue, tz - MW);
        }

        // ---- units side by side, mullions between ----
        double bx0 = body.Min(q => q.X), bx1 = body.Max(q => q.X);
        double unitW = (bx1 - bx0 - (units - 1) * MW) / units;
        if (unitW < 4 * Inch) { c.Error("Mullions", $"{units} units leave each {Fmt(unitW)} wide", "Units"); return; }
        L.Derived["Unit Width"] = unitW;
        for (int u = 0; u < units; u++)
        {
            double ux0 = bx0 + u * (unitW + MW);
            var region = ClipRect(body, ux0, ux0 + unitW, -double.MaxValue, double.MaxValue);
            if (u < units - 1)
                c.Add("Mullions", "Mullion", PieceShape.Slab, ClipRect(body, ux0 + unitW, ux0 + unitW + MW, -double.MaxValue, double.MaxValue), -FD / 2, FD / 2, frameMat);
            Sashes(c, $"Unit {u + 1}", region, SWd, MR, ST, FD, sashMat, glassMat);
        }

        WindowPlan(c, W, T, FD);
    }

    /// <summary>The sashes of one unit, by operation, each a frame of stiles and rails round its glass.</summary>
    private static void Sashes(Ctx c, string unit, List<Vec2> region, double SWd, double MR, double ST, double FD, string sashMat, string glassMat)
    {
        var op = c.A.WindowOperation;
        double x0 = region.Min(q => q.X), x1 = region.Max(q => q.X), z0 = region.Min(q => q.Y), z1 = region.Max(q => q.Y);
        var parts = new List<(List<Vec2> outline, double y0, double y1, string name, string anchor)>();

        switch (op)
        {
            case WindowOperation.Fixed:
            case WindowOperation.Picture:
                Glaze(c, $"{unit} pane", region, 0.5 * Inch, glassMat, sashMat, FD);
                return;
            case WindowOperation.SingleHung:
            case WindowOperation.DoubleHung:
            {
                double split = c.N("Meeting Rail Height", 0.5);
                double zm = z0 + (z1 - z0) * Math.Clamp(split, 0.2, 0.8);
                if (z1 - z0 < 2 * (2 * SWd) + MR) { c.Error("Sash", "the unit is too short for two sashes", "Height"); return; }
                parts.Add((ClipRect(region, x0, x1, -double.MaxValue, zm + MR / 2), -ST, 0, $"{unit} lower sash", "MeetingRail"));
                parts.Add((ClipRect(region, x0, x1, zm - MR / 2, double.MaxValue), 0, ST, $"{unit} upper sash", "Upper"));
                c.L.Anchors[$"{unit} meeting rail"] = new Vec3((x0 + x1) / 2, -ST / 2, zm);
                break;
            }
            case WindowOperation.Slider:
            {
                double xm = (x0 + x1) / 2;
                if (x1 - x0 < 2 * (2 * SWd) + MR) { c.Error("Sash", "the unit is too narrow for two sashes", "Width"); return; }
                parts.Add((ClipRect(region, x0, xm + MR / 2, -double.MaxValue, double.MaxValue), -ST, 0, $"{unit} fixed sash", "Fixed"));
                parts.Add((ClipRect(region, xm - MR / 2, x1, -double.MaxValue, double.MaxValue), 0, ST, $"{unit} sliding sash", "Sliding"));
                c.L.Anchors[$"{unit} meeting stile"] = new Vec3(xm, -ST / 2, (z0 + z1) / 2);
                break;
            }
            default: // casement, awning, hopper: one sash filling the unit
                parts.Add((region, -ST / 2, ST / 2, $"{unit} sash", op.ToString()));
                break;
        }

        foreach (var (outline, y0, y1, name, _) in parts)
        {
            var glass = OffsetEdges(outline, _ => -SWd);
            if (!Simple(glass) || Polygon.Area(glass) < 1e-6) { c.Error("Sash", $"{name}: {Fmt(SWd)} stiles and rails leave no glass", "Sash Width"); return; }
            c.Add("Sash", name, PieceShape.Ring, outline, y0, y1, sashMat, glass);
            Glaze(c, name, glass, 0.375 * Inch, glassMat, sashMat, y1 - y0);
            // glass sits in the sash's own plane
            var last = c.L.Pieces.Count;
        }

        WindowHardware(c, unit, region, parts.Select(p => (p.outline, p.y0, p.y1)).ToList());
    }

    /// <summary>Grille bars over a pane, clipped to it: they never cross its edge, whatever its shape.</summary>
    private static void Grille(Ctx c, int paneIndex, List<Vec2> pane, double depth, string mat)
    {
        var pattern = c.A.Grille;
        if (pattern == GrillePattern.None || c.A.Kind != OpeningKind.Window) return;
        int cols = Math.Max(1, c.I("Grille Columns", 2)), rows = Math.Max(1, c.I("Grille Rows", 1));
        double mw = c.N("Muntin Width", 0.75 * Inch);
        double x0 = pane.Min(q => q.X), x1 = pane.Max(q => q.X), z0 = pane.Min(q => q.Y), z1 = pane.Max(q => q.Y);
        var lines = new List<(Vec2 a, Vec2 b)>();
        double big = (x1 - x0) + (z1 - z0);

        switch (pattern)
        {
            case GrillePattern.Rectangular:
                for (int k = 1; k < cols; k++) { double x = x0 + (x1 - x0) * k / cols; lines.Add((new(x, z0 - 1), new(x, z1 + 1))); }
                for (int k = 1; k < rows; k++) { double z = z0 + (z1 - z0) * k / rows; lines.Add((new(x0 - 1, z), new(x1 + 1, z))); }
                break;
            case GrillePattern.Diagonal:
            {
                double step = (x1 - x0) / Math.Max(1, cols);
                for (double s = -big; s <= big; s += step)
                {
                    var o = new Vec2((x0 + x1) / 2 + s, (z0 + z1) / 2);
                    lines.Add((o + new Vec2(-big, -big), o + new Vec2(big, big)));
                    lines.Add((o + new Vec2(-big, big), o + new Vec2(big, -big)));
                }
                break;
            }
            case GrillePattern.Prairie:
            {
                double d = c.N("Prairie Offset", 4 * Inch);
                lines.Add((new(x0 + d, z0 - 1), new(x0 + d, z1 + 1)));
                lines.Add((new(x1 - d, z0 - 1), new(x1 - d, z1 + 1)));
                lines.Add((new(x0 - 1, z1 - d), new(x1 + 1, z1 - d)));
                lines.Add((new(x0 - 1, z0 + d), new(x1 + 1, z0 + d)));
                break;
            }
        }
        if (cols > 1 && (x1 - x0) / cols < mw * 2) c.Warn("Grille", $"{cols} grille columns leave lights narrower than two muntins", "Grille Columns");

        foreach (var (a, b) in lines)
        {
            var dir = (b - a).Normalized(); var nrm = dir.Perp * (mw / 2);
            var bar = new List<Vec2> { a - nrm, b - nrm, b + nrm, a + nrm };
            var piece = ClipConvex(pane, bar);
            if (piece.Count < 3 || Polygon.Area(piece) < 1e-9) continue;
            c.L.Grille.Add((paneIndex, piece));
            c.Add("Grille", "Muntin", PieceShape.Slab, piece, -depth / 2 + Inch / 16, depth / 2 - Inch / 16, mat);
        }
    }

    /// <summary>Casing, sill, stool and apron.</summary>
    private static void Trim(Ctx c, List<Vec2> outer, double W, double sill, double T, double FD, string frameMat)
    {
        var a = c.A;
        double cw = c.N("Casing Width", 3.5 * Inch), ct = c.N("Casing Thickness", 0.75 * Inch);
        string cm = c.M("Casing Material", frameMat), sm = c.M("Sill Material", frameMat);
        double x0 = outer.Min(q => q.X), x1 = outer.Max(q => q.X);

        if (a.Casing)
        {
            // On a stool the casing stands on it and has no bottom piece.
            var casingOuter = OffsetEdges(outer, n => a.Stool && n.Y < -0.7 ? 0 : cw);
            c.Add("Casing", "Interior casing", PieceShape.Ring, casingOuter, -T / 2 - ct, -T / 2, cm, outer);
            if (a.ExteriorCasing)
            {
                var ext = OffsetEdges(outer, n => a.Sill && n.Y < -0.7 ? 0 : cw);
                c.Add("Casing", "Exterior trim", PieceShape.Ring, ext, T / 2, T / 2 + ct, cm, outer);
            }
        }

        if (a.Sill)
        {
            double depth = c.N("Sill Depth", 1.5 * Inch), thick = c.N("Sill Thickness", 1.5 * Inch);
            double slope = c.N("Sill Slope", 8) * Math.PI / 180, horn = c.N("Sill Horn", 1 * Inch);
            double yi = -FD / 2, yo = T / 2 + depth;
            double drop = (yo - yi) * Math.Tan(slope);
            if (drop > thick * 0.8) c.Warn("Sill", "the sill slopes more than its thickness allows", "Sill Slope");
            c.Add("Sill", "Sill", PieceShape.Prism,
                  new List<Vec2> { new(yi, sill - thick), new(yo, sill - thick), new(yo, sill - Math.Min(drop, thick * 0.8)), new(yi, sill) },
                  0, 0, sm, null, x0 - (a.Casing && a.ExteriorCasing ? cw : 0) - horn, x1 + (a.Casing && a.ExteriorCasing ? cw : 0) + horn);
            c.L.Anchors["Sill"] = new Vec3(0, (yi + yo) / 2, sill);
        }

        if (a.Stool)
        {
            double depth = c.N("Stool Depth", 1.5 * Inch), thick = 0.75 * Inch, horn = c.N("Sill Horn", 1 * Inch);
            double xa = x0 - (a.Casing ? cw : 0) - horn, xb = x1 + (a.Casing ? cw : 0) + horn;
            c.Add("Stool", "Stool", PieceShape.Prism,
                  new List<Vec2> { new(-T / 2 - depth, sill - thick), new(-FD / 2, sill - thick), new(-FD / 2, sill), new(-T / 2 - depth, sill) },
                  0, 0, cm, null, xa, xb);
            if (a.Apron)
            {
                double ah = c.N("Apron Height", 3.5 * Inch);
                c.Add("Stool", "Apron", PieceShape.Slab, Rect(x0 - (a.Casing ? cw : 0), x1 + (a.Casing ? cw : 0), sill - thick - ah, sill - thick), -T / 2 - ct, -T / 2, cm);
            }
        }
        else if (a.Apron) c.Warn("Stool", "an apron hangs under a stool; there is no stool", null);
    }

    /// <summary>
    /// Where the unit is not rectangular, the wall's rectangular hole is filled back to the outline with the wall's
    /// own finish, so an arched window does not leave open corners.
    /// </summary>
    private static void Infill(Ctx c, List<Vec2> outer, double T)
    {
        if (c.A.Shape == OpeningShape.Rectangle) return;
        double x0 = outer.Min(q => q.X), x1 = outer.Max(q => q.X), z0 = outer.Min(q => q.Y), z1 = outer.Max(q => q.Y);
        double zc = (z0 + z1) / 2;
        string mat = c.M("HostMaterial", "Paint - Warm White");
        for (int k = 0; k < outer.Count; k++)
        {
            var a = outer[k]; var b = outer[(k + 1) % outer.Count];
            bool onBox = (Math.Abs(a.X - b.X) < 1e-9 && (Math.Abs(a.X - x0) < 1e-9 || Math.Abs(a.X - x1) < 1e-9)) ||
                         (Math.Abs(a.Y - b.Y) < 1e-9 && (Math.Abs(a.Y - z0) < 1e-9 || Math.Abs(a.Y - z1) < 1e-9));
            if (onBox) continue;
            double edge = (a.Y + b.Y) / 2 >= zc ? z1 : z0;
            var quad = new List<Vec2> { a, b, new(b.X, edge), new(a.X, edge) };
            if (Polygon.Area(quad) > 1e-9) c.Add("Infill", "Wall infill", PieceShape.Slab, CCW(quad), -T / 2, T / 2, mat);
        }
    }

    // ------------------------------------------------------------------ hardware

    private static void Hardware(Ctx c, string leafName, List<Vec2> leaf, double y0, double y1, bool hingeLeft, bool active, string mat)
    {
        double lx0 = leaf.Min(q => q.X), lx1 = leaf.Max(q => q.X), lz0 = leaf.Min(q => q.Y), lz1 = leaf.Max(q => q.Y);
        double latchX = hingeLeft ? lx1 : lx0, hingeX = hingeLeft ? lx0 : lx1, toHinge = hingeLeft ? -1 : 1;
        c.L.Anchors[$"{leafName} latch edge"] = new Vec3(latchX, (y0 + y1) / 2, lz0);
        c.L.Anchors[$"{leafName} hinge axis"] = new Vec3(hingeX, y1, lz0);

        foreach (var h in c.A.Hardware)
        {
            bool latchSide = h.Kind is HardwareKind.Lever or HardwareKind.Knob or HardwareKind.Lock or HardwareKind.Deadbolt or HardwareKind.Pull or HardwareKind.Handle;
            if (latchSide && !active && c.A.DoorOperation != DoorOperation.Sliding) continue; // the inactive leaf of a pair carries no latch set
            double along = Formula(c, h.Along), inset = Formula(c, h.Inset);
            int count = Math.Max(1, h.Count);

            for (int k = 0; k < count; k++)
            {
                double x, z;
                switch (h.Anchor)
                {
                    case HardwareAnchor.HingeEdge:
                        x = hingeX - toHinge * inset;
                        z = count == 1 ? lz0 + along : HingeHeight(lz0, lz1, k, count);
                        break;
                    case HardwareAnchor.LeafTop: x = h.Kind == HardwareKind.Closer ? hingeX - toHinge * (inset + 5 * Inch) : (lx0 + lx1) / 2; z = lz1 - along; break;
                    case HardwareAnchor.LeafBottom: x = (lx0 + lx1) / 2; z = lz0 + along; break;
                    case HardwareAnchor.LeafCenter: x = (lx0 + lx1) / 2; z = lz0 + along; break;
                    default: x = latchX + toHinge * inset; z = lz0 + along; break;
                }
                c.L.Anchors[$"{leafName} {h.Kind}{(count > 1 ? " " + (k + 1) : "")}"] = new Vec3(x, (y0 + y1) / 2, z);
                if (z < lz0 - 1e-6 || z > lz1 + 1e-6 || x < lx0 - 1e-6 || x > lx1 + 1e-6)
                {
                    c.Warn("Hardware", $"{leafName}: the {h.Kind.ToString().ToLowerInvariant()} at {Fmt(z - lz0)} up is off the leaf", h.Kind.ToString());
                    continue;
                }
                HardwarePiece(c, h, leafName, x, z, y0, y1, lx0, lx1, toHinge, mat);
            }
        }
    }

    private static double HingeHeight(double z0, double z1, int k, int n)
    {
        double bottom = z0 + 11 * Inch, top = z1 - 7 * Inch;
        return n == 1 ? top : bottom + (top - bottom) * (n - 1 - k) / (n - 1);
    }

    private static void HardwarePiece(Ctx c, HardwareItem h, string leaf, double x, double z, double y0, double y1, double lx0, double lx1, double toHinge, string mat)
    {
        var faces = h.Face switch { HardwareFace.Interior => new[] { -1 }, HardwareFace.Exterior => new[] { 1 }, _ => new[] { -1, 1 } };
        string name = $"{leaf} {h.Kind}";
        foreach (int f in faces)
        {
            double face = f < 0 ? y0 : y1;
            double Out(double d) => face + f * d;
            switch (h.Kind)
            {
                case HardwareKind.Lever:
                    c.Add("Hardware", name, PieceShape.Slab, Circle(x, z, 1.25 * Inch), Out(0), Out(0.4 * Inch), mat);
                    c.Add("Hardware", name, PieceShape.Slab, Rect(Math.Min(x, x + toHinge * 4.5 * Inch), Math.Max(x, x + toHinge * 4.5 * Inch), z - 0.4 * Inch, z + 0.4 * Inch), Out(1.6 * Inch), Out(2.3 * Inch), mat);
                    c.Add("Hardware", name, PieceShape.Slab, Circle(x, z, 0.4 * Inch), Out(0), Out(2.3 * Inch), mat);
                    break;
                case HardwareKind.Knob:
                    c.Add("Hardware", name, PieceShape.Slab, Circle(x, z, 1.25 * Inch), Out(0), Out(0.4 * Inch), mat);
                    c.Add("Hardware", name, PieceShape.Slab, Circle(x, z, 1.1 * Inch), Out(1.4 * Inch), Out(2.4 * Inch), mat);
                    c.Add("Hardware", name, PieceShape.Slab, Circle(x, z, 0.35 * Inch), Out(0), Out(1.5 * Inch), mat);
                    break;
                case HardwareKind.Pull:
                case HardwareKind.Handle:
                    c.Add("Hardware", name, PieceShape.Slab, Rect(x - 0.3 * Inch, x + 0.3 * Inch, z - 6 * Inch, z + 6 * Inch), Out(1.2 * Inch), Out(1.8 * Inch), mat);
                    c.Add("Hardware", name, PieceShape.Slab, Circle(x, z - 5 * Inch, 0.25 * Inch), Out(0), Out(1.2 * Inch), mat);
                    c.Add("Hardware", name, PieceShape.Slab, Circle(x, z + 5 * Inch, 0.25 * Inch), Out(0), Out(1.2 * Inch), mat);
                    break;
                case HardwareKind.Lock:
                case HardwareKind.Deadbolt:
                    c.Add("Hardware", name, PieceShape.Slab, Circle(x, z, 1.1 * Inch), Out(0), Out(0.6 * Inch), mat);
                    break;
                case HardwareKind.Hinge:
                    if (f > 0) c.Add("Hardware", name, PieceShape.Slab, Rect(x - 0.5 * Inch, x + 0.5 * Inch, z - 1.75 * Inch, z + 1.75 * Inch), y1 - 0.01, y1 + 0.15 * Inch, mat);
                    break;
                case HardwareKind.Closer:
                    if (f < 0) c.Add("Hardware", name, PieceShape.Slab, Rect(x - 5 * Inch, x + 5 * Inch, z - Inch, z + Inch), Out(0), Out(2 * Inch), mat);
                    break;
                case HardwareKind.PushBar:
                    if (f < 0) c.Add("Hardware", name, PieceShape.Prism, Circle(face - 2.5 * Inch, z, 0.75 * Inch), 0, 0, mat, null, lx0 + 3 * Inch, lx1 - 3 * Inch);
                    break;
                case HardwareKind.KickPlate:
                    c.Add("Hardware", name, PieceShape.Slab, Rect(lx0 + Inch, lx1 - Inch, z - Formula(c, h.Along), z), Out(0), Out(Inch / 16), mat);
                    break;
            }
        }
    }

    private static void WindowHardware(Ctx c, string unit, List<Vec2> region, List<(List<Vec2> outline, double y0, double y1)> sashes)
    {
        string mat = c.M("Hardware Material", "Aluminum - Anodized Black");
        double x0 = region.Min(q => q.X), x1 = region.Max(q => q.X), z0 = region.Min(q => q.Y), z1 = region.Max(q => q.Y);
        foreach (var h in c.A.Hardware)
        {
            Vec3 at;
            switch (h.Kind)
            {
                case HardwareKind.SashLock when c.L.Anchors.TryGetValue($"{unit} meeting rail", out var mr):
                    at = mr with { Y = -c.N("Sash Thickness", 1.5 * Inch) };
                    c.Add("Hardware", $"{unit} sash lock", PieceShape.Slab, Rect(at.X - Inch, at.X + Inch, at.Z, at.Z + 0.6 * Inch), at.Y - 0.6 * Inch, at.Y, mat);
                    break;
                case HardwareKind.Crank:
                    at = new Vec3((x0 + x1) / 2, -c.N("Frame Depth", 4.5 * Inch) / 2, z0);
                    c.Add("Hardware", $"{unit} crank", PieceShape.Slab, Rect(at.X - 1.5 * Inch, at.X + 1.5 * Inch, at.Z - 0.2 * Inch, at.Z + Inch), at.Y - 1.5 * Inch, at.Y, mat);
                    break;
                case HardwareKind.Handle:
                case HardwareKind.Lock:
                    at = new Vec3(x1 - Formula(c, h.Inset), -c.N("Sash Thickness", 1.5 * Inch) / 2, z0 + Formula(c, h.Along));
                    if (at.Z > z1) { c.Warn("Hardware", $"{unit}: the handle is above the sash", "Hardware"); continue; }
                    c.Add("Hardware", $"{unit} handle", PieceShape.Slab, Rect(at.X - 0.3 * Inch, at.X + 0.3 * Inch, at.Z - 2 * Inch, at.Z + 2 * Inch), at.Y - 1.2 * Inch, at.Y, mat);
                    break;
                case HardwareKind.Hinge:
                    at = new Vec3(x0, 0, z0);
                    break;
                case HardwareKind.Track:
                    at = new Vec3(0, 0, z0);
                    c.Add("Hardware", $"{unit} track", PieceShape.Slab, Rect(x0, x1, z0, z0 + 0.25 * Inch), -c.N("Sash Thickness", 1.5 * Inch), c.N("Sash Thickness", 1.5 * Inch), mat);
                    break;
                case HardwareKind.Screen:
                    double fd = Math.Min(c.N("Frame Depth", 4.5 * Inch), c.N("HostThickness", 0.5));
                    at = new Vec3(0, fd / 2 - 0.25 * Inch, z0);
                    c.Add("Hardware", $"{unit} screen", PieceShape.Slab, region, at.Y - Inch / 32, at.Y + Inch / 32, c.M("Screen Material", "Fabric - Slate"));
                    break;
                default:
                    continue;
            }
            c.L.Anchors[$"{unit} {h.Kind}"] = at;
        }
    }

    // ------------------------------------------------------------------ plan symbols

    private static void DoorPlan(Ctx c, double W, double T, double FW, List<(double x0, double x1, double y0, double y1, bool hingeLeft, bool active)> leaves)
    {
        var P = c.L.Plan;
        void Line(double xa, double ya, double xb, double yb, PlanStyle s) => P.Add(new PlanCurve(new List<Vec2> { new(xa, ya), new(xb, yb) }, false, s));
        // jambs, cut
        foreach (double s in new[] { -1.0, 1.0 })
        {
            double xi = s * W / 2, xo = s * (W / 2 + FW);
            P.Add(new PlanCurve(new List<Vec2> { new(xi, -T / 2), new(xo, -T / 2), new(xo, T / 2), new(xi, T / 2) }, true, PlanStyle.Cut));
        }
        bool swingOut = c.P.Flag("Swing Out");
        double dir = swingOut ? 1 : -1;
        double angle = Math.Clamp(c.N("Swing Angle", 90), 1, 180) * Math.PI / 180;

        switch (c.A.DoorOperation)
        {
            case DoorOperation.SingleHinged:
            case DoorOperation.DoubleHinged:
                foreach (var l in leaves)
                {
                    double hx = l.hingeLeft ? l.x0 : l.x1, len = l.x1 - l.x0, s = l.hingeLeft ? 1 : -1;
                    double faceY = dir * T / 2;
                    // the leaf drawn open, and the arc its latch edge sweeps
                    var tip = new Vec2(hx + s * len * Math.Cos(angle), faceY + dir * len * Math.Sin(angle));
                    Line(hx, faceY, tip.X, tip.Y, PlanStyle.Projection);
                    var arc = new List<Vec2>();
                    for (int k = 0; k <= 24; k++)
                    {
                        double t = angle * k / 24;
                        arc.Add(new Vec2(hx + s * len * Math.Cos(t), faceY + dir * len * Math.Sin(t)));
                    }
                    P.Add(new PlanCurve(arc, false, PlanStyle.Swing));
                }
                break;
            case DoorOperation.Sliding:
                foreach (var l in leaves) Line(l.x0, (l.y0 + l.y1) / 2, l.x1, (l.y0 + l.y1) / 2, PlanStyle.Projection);
                // which way it slides
                double ay = leaves[^1].y1 + 3 * Inch;
                Line(W * 0.1, ay, -W * 0.2, ay, PlanStyle.Symbol);
                Line(-W * 0.2, ay, -W * 0.2 + 3 * Inch, ay + 2 * Inch, PlanStyle.Symbol);
                Line(-W * 0.2, ay, -W * 0.2 + 3 * Inch, ay - 2 * Inch, PlanStyle.Symbol);
                break;
            case DoorOperation.Pocket:
                Line(-W / 2, 0, W / 2, 0, PlanStyle.Projection);
                P.Add(new PlanCurve(new List<Vec2> { new(-W / 2 - FW, -T / 4), new(-W * 1.5, -T / 4), new(-W * 1.5, T / 4), new(-W / 2 - FW, T / 4) }, true, PlanStyle.Hidden));
                break;
            case DoorOperation.Bifold:
                foreach (var l in leaves)
                {
                    double len = l.x1 - l.x0, depth = len * 0.5;
                    bool outward = (leaves.IndexOf(l) % 2 == 0) == l.hingeLeft;
                    var mid = new Vec2((l.x0 + l.x1) / 2, dir * (T / 2 + (outward ? depth : depth * 0.2)));
                    P.Add(new PlanCurve(new List<Vec2> { new(l.x0, dir * T / 2), mid, new(l.x1, dir * T / 2) }, false, PlanStyle.Projection));
                }
                break;
            case DoorOperation.Fixed:
                foreach (var l in leaves) Line(l.x0, 0, l.x1, 0, PlanStyle.Projection);
                break;
        }
    }

    private static void WindowPlan(Ctx c, double W, double T, double FD)
    {
        var P = c.L.Plan;
        var o = c.L.Outline;
        double x0 = o.Min(q => q.X), x1 = o.Max(q => q.X);
        double fw = c.N("Frame Width", 2 * Inch);
        foreach (var (xa, xb) in new[] { (x0, x0 + fw), (x1 - fw, x1) })
            P.Add(new PlanCurve(new List<Vec2> { new(xa, -FD / 2), new(xb, -FD / 2), new(xb, FD / 2), new(xa, FD / 2) }, true, PlanStyle.Cut));
        P.Add(new PlanCurve(new List<Vec2> { new(x0 + fw, 0), new(x1 - fw, 0) }, false, PlanStyle.Projection));
        if (c.A.Sill)
        {
            double y = T / 2 + c.N("Sill Depth", 1.5 * Inch);
            P.Add(new PlanCurve(new List<Vec2> { new(x0, T / 2), new(x0, y), new(x1, y), new(x1, T / 2) }, false, PlanStyle.Projection));
        }
        if (c.A.Stool)
        {
            double y = -T / 2 - c.N("Stool Depth", 1.5 * Inch);
            P.Add(new PlanCurve(new List<Vec2> { new(x0, -T / 2), new(x0, y), new(x1, y), new(x1, -T / 2) }, false, PlanStyle.Projection));
        }
    }

    // ------------------------------------------------------------------ geometry helpers

    private static double Formula(Ctx c, string expr) =>
        FamilyGeometry.Num(expr, c.P);

    private static bool PositiveAll(Ctx c, string component, params (string name, double value)[] values)
    {
        bool ok = true;
        foreach (var (name, v) in values)
            if (!double.IsFinite(v) || v <= 0) { c.Error(component, $"{name} must be more than zero; it is {Fmt(v)}", name); ok = false; }
        return ok;
    }

    public static List<Vec2> Rect(double x0, double x1, double z0, double z1) =>
        new() { new(x0, z0), new(x1, z0), new(x1, z1), new(x0, z1) };

    private static List<Vec2> Circle(double x, double z, double r) =>
        Enumerable.Range(0, 16).Select(k => new Vec2(x + r * Math.Cos(k * Math.PI / 8), z + r * Math.Sin(k * Math.PI / 8))).ToList();

    private static List<Vec2> CCW(List<Vec2> p) => Polygon.SignedArea(p) < 0 ? Enumerable.Reverse(p).ToList() : p;

    private static double Width(IReadOnlyList<Vec2> p) => p.Max(q => q.X) - p.Min(q => q.X);
    private static double Height(IReadOnlyList<Vec2> p) => p.Max(q => q.Y) - p.Min(q => q.Y);

    /// <summary>
    /// Moves each edge of a CCW polygon outward by its own distance (negative moves it in) and joins them where they
    /// meet: a mitred offset, one vertex for one vertex, so a ring between the two has a quad per edge.
    /// </summary>
    public static List<Vec2> OffsetEdges(IReadOnlyList<Vec2> poly, Func<Vec2, double> distanceForNormal)
    {
        var p = CCW(poly.ToList());
        int n = p.Count;
        var normals = new Vec2[n]; var dist = new double[n];
        for (int i = 0; i < n; i++)
        {
            var d = (p[(i + 1) % n] - p[i]).Normalized();
            normals[i] = -d.Perp;
            dist[i] = distanceForNormal(normals[i]);
        }
        var r = new List<Vec2>(n);
        for (int i = 0; i < n; i++)
        {
            int prev = (i + n - 1) % n;
            // lines: prev edge offset, this edge offset; both pass through p[i] shifted
            var a = p[i] + normals[prev] * dist[prev];
            var b = p[i] + normals[i] * dist[i];
            var da = (p[i] - p[prev]).Normalized();
            var db = (p[(i + 1) % n] - p[i]).Normalized();
            double cross = da.Cross(db);
            if (Math.Abs(cross) < 1e-6) { r.Add(b); continue; }
            double t = (b - a).Cross(db) / cross;
            r.Add(a + da * t);
        }
        return r;
    }

    /// <summary>A polygon with area and no crossing edges, wound counter-clockwise.</summary>
    private static bool Simple(List<Vec2> p) =>
        p.Count >= 3 && Polygon.SignedArea(p) > 1e-9 && Sketch.SelfIntersections(SketchLoop.Polygon(p)).Count == 0;

    /// <summary>A polygon clipped to an axis-aligned box (Sutherland–Hodgman).</summary>
    public static List<Vec2> ClipRect(IReadOnlyList<Vec2> poly, double x0, double x1, double z0, double z1)
    {
        var r = poly.ToList();
        r = ClipHalf(r, q => q.X - x0, (a, b) => Lerp(a, b, (x0 - a.X) / (b.X - a.X)));
        r = ClipHalf(r, q => x1 - q.X, (a, b) => Lerp(a, b, (x1 - a.X) / (b.X - a.X)));
        if (z0 > -double.MaxValue) r = ClipHalf(r, q => q.Y - z0, (a, b) => Lerp(a, b, (z0 - a.Y) / (b.Y - a.Y)));
        if (z1 < double.MaxValue) r = ClipHalf(r, q => z1 - q.Y, (a, b) => Lerp(a, b, (z1 - a.Y) / (b.Y - a.Y)));
        return Dedupe(r);
    }

    /// <summary>A polygon clipped to a convex polygon (Sutherland–Hodgman).</summary>
    public static List<Vec2> ClipConvex(IReadOnlyList<Vec2> subject, IReadOnlyList<Vec2> convex)
    {
        var w = CCW(convex.ToList());
        var r = subject.ToList();
        for (int i = 0; i < w.Count && r.Count > 0; i++)
        {
            var a = w[i]; var b = w[(i + 1) % w.Count];
            var e = b - a;
            r = ClipHalf(r, q => e.Cross(q - a), (p, q) =>
            {
                double dp = e.Cross(p - a), dq = e.Cross(q - a);
                return Lerp(p, q, dp / (dp - dq));
            });
        }
        return Dedupe(r);
    }

    private static List<Vec2> ClipHalf(List<Vec2> poly, Func<Vec2, double> inside, Func<Vec2, Vec2, Vec2> cross)
    {
        var r = new List<Vec2>();
        for (int i = 0; i < poly.Count; i++)
        {
            var a = poly[i]; var b = poly[(i + 1) % poly.Count];
            bool ain = inside(a) >= -1e-12, bin = inside(b) >= -1e-12;
            if (ain) r.Add(a);
            if (ain != bin) r.Add(cross(a, b));
        }
        return r;
    }

    private static Vec2 Lerp(Vec2 a, Vec2 b, double t) => a + (b - a) * t;

    private static List<Vec2> Dedupe(List<Vec2> p)
    {
        var r = new List<Vec2>();
        foreach (var q in p)
            if (r.Count == 0 || r[^1].DistanceTo(q) > 1e-9) r.Add(q);
        while (r.Count > 1 && r[0].DistanceTo(r[^1]) <= 1e-9) r.RemoveAt(r.Count - 1);
        return r;
    }

    /// <summary>Where a horizontal line at <paramref name="z"/> is inside a polygon, as x intervals.</summary>
    private static IEnumerable<(double, double)> Spans(IReadOnlyList<Vec2> poly, double z)
    {
        var xs = new List<double>();
        for (int i = 0; i < poly.Count; i++)
        {
            var a = poly[i]; var b = poly[(i + 1) % poly.Count];
            if ((a.Y <= z && b.Y > z) || (b.Y <= z && a.Y > z)) xs.Add(a.X + (z - a.Y) / (b.Y - a.Y) * (b.X - a.X));
        }
        xs.Sort();
        for (int i = 0; i + 1 < xs.Count; i += 2) yield return (xs[i], xs[i + 1]);
    }

    private static string Fmt(double feet) => double.IsFinite(feet) ? Units.Length.Format(feet, Units.UnitSystem.Imperial) : feet.ToString(CultureInfo.InvariantCulture);
}
