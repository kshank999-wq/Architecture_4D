using System.Text.Json.Serialization;
using Architecture4D.Core.Geometry;

namespace Architecture4D.Core.Model;

/// <summary>A floor or slab by boundary (ENV-01, BLD-02). The top of the assembly is at level + offset.</summary>
public sealed class Floor : Element
{
    public List<Vec2> Boundary { get; set; } = new();
    public string Assembly { get; set; } = "Floor - Wood Joist, Oak";
    public double Offset { get; set; }
    /// <summary>Openings cut through the floor: stair wells, shafts, chases.</summary>
    public List<List<Vec2>> Holes { get; set; } = new();
    /// <summary>Joist size ("2x12", "TJI 11-7/8"); blank takes it from the assembly's structure layer (wood floors only).</summary>
    public string JoistSize { get; set; } = "";
    /// <summary>Inches on centre.</summary>
    public double JoistSpacing { get; set; } = 16;
    /// <summary>Degrees the joists run; below zero runs them the short way.</summary>
    public double JoistDirection { get; set; } = -1;
    /// <summary>The joists in 3D in place of the solid structure layer.</summary>
    public bool ShowFraming { get; set; }
    public override Category Category => Category.Floors;

    /// <summary>The joists' size, or null when the floor has none (a slab).</summary>
    public string? Joists(Project p)
    {
        if (JoistSize.Trim().Length > 0) return Framing.Joists.Depth(JoistSize) != null ? JoistSize.Trim() : null;
        var structure = p.Assembly(Assembly)?.Layers.FirstOrDefault(l => l.Function == LayerFunction.Structure);
        return structure != null && structure.Material.StartsWith("Wood", StringComparison.OrdinalIgnoreCase) ? Framing.Joists.SizeFor(structure.Thickness * 12) : null;
    }

    /// <summary>Joists as solids, 1-1/2" wide, between two heights.</summary>
    internal static void AddJoists(ElementGeometry g, List<Framing.Joists.Member> members, double z0, double z1, string material)
    {
        var mb = g.For(material);
        foreach (var m in members)
        {
            var d = (m.B - m.A).Normalized();
            if (d.Length < 1e-9) continue;
            var n = d.Perp * (0.75 / 12);
            mb.AddExtrusion(new List<Vec2> { m.A - n, m.B - n, m.B + n, m.A + n }, z0, z1);
        }
    }

    /// <summary>How many, how long, how much lumber, and the cut list.</summary>
    internal static void JoistQuantities(ElementGeometry g, List<Framing.Joists.Member> members, string size, string what)
    {
        double depth = Framing.Joists.Depth(size) ?? 0;
        var joists = members.Where(m => !m.Rim).ToList();
        double lf = joists.Sum(m => m.A.DistanceTo(m.B)), rim = members.Where(m => m.Rim).Sum(m => m.A.DistanceTo(m.B));
        g.Quantities["Joists"] = joists.Count;
        g.Quantities[$"{what} LF"] = lf;
        g.Quantities["Rim LF"] = rim;
        g.Quantities["Joist board feet"] = (lf + rim) * 1.5 * depth / 12;
        foreach (var grp in joists.GroupBy(m => Math.Ceiling(m.A.DistanceTo(m.B) / 2) * 2))
            g.CutList.Add(new CutPart(what, size, grp.Key, depth / 12, 1.5 / 12, grp.Count(), ""));
    }

    public override ElementGeometry Generate(RegenContext ctx)
    {
        var g = new ElementGeometry();
        if (Boundary.Count < 3) { g.Warnings.Add("a floor needs at least three boundary points"); return g; }
        var asm = ctx.Project.Assembly(Assembly);
        var layers = asm?.Layers ?? new List<AssemblyLayer> { new("Concrete", 1.0 / 3, LayerFunction.Structure) };
        if (asm == null) g.Warnings.Add($"assembly '{Assembly}' not found; a 4\" slab is shown");
        double z = ctx.Elevation(LevelId) + Offset;
        var holes = Holes.Where(h => h.Count >= 3).Select(h => (IReadOnlyList<Vec2>)h).ToList();
        double area = Polygon.Area(Boundary) - holes.Sum(h => Polygon.Area(h));
        var size = Joists(ctx.Project);
        double dir = JoistDirection >= 0 ? JoistDirection : Framing.Joists.AutoDirection(Boundary);
        var members = size != null ? Framing.Joists.Lay(Boundary, holes, JoistSpacing, dir) : new();
        foreach (var l in layers)
        {
            bool framed = ShowFraming && size != null && l.Function == LayerFunction.Structure;
            if (framed) AddJoists(g, members, z - l.Thickness, z, "Wood Stud");
            else if (l.Thickness > 1e-9) g.For(l.Material).AddExtrusion(Boundary, holes, z - l.Thickness, z);
            g.AddQuantity($"Volume: {l.Material}", area * l.Thickness);
            z -= l.Thickness;
        }
        if (size != null)
        {
            // what the level below sees over it: the joists dashed, the rim, a span arrow
            foreach (var m in members) g.Above.Add(new PlanCurve(new[] { m.A, m.B }, false, PlanStyle.Hidden));
            var c = Polygon.Centroid(Boundary);
            foreach (var arrow in Framing.Joists.SpanArrow(c, dir, 8))
                g.Above.Add(new PlanCurve(arrow, false, PlanStyle.Symbol));
            JoistQuantities(g, members, size, "Floor joist");
        }
        g.Plan.Add(new PlanCurve(Boundary, true, PlanStyle.Projection));
        foreach (var h in holes) g.Plan.Add(new PlanCurve(h.ToList(), true, PlanStyle.Projection));
        g.Quantities["Area"] = area;
        g.Quantities["Perimeter"] = Polygon.Perimeter(Boundary);
        g.Quantities["Volume"] = area * layers.Sum(l => l.Thickness);
        return g;
    }
}

/// <summary>A ceiling by boundary at a height above its level (ENV-01).</summary>
public sealed class Ceiling : Element
{
    public List<Vec2> Boundary { get; set; } = new();
    public string Assembly { get; set; } = "Ceiling - 5/8\" Gypsum";
    /// <summary>The underside of the ceiling above its own floor (its level).</summary>
    public double Height { get; set; } = 9;
    /// <summary>Hung from the floor above: the ceiling goes on the underside of that floor's structure, whatever the height says.</summary>
    public bool HangFromFloorAbove { get; set; }
    /// <summary>Ceiling joist size ("2x6"); blank for none (a ceiling hung from the floor above uses that floor's joists).</summary>
    public string JoistSize { get; set; } = "";
    /// <summary>Inches on centre.</summary>
    public double JoistSpacing { get; set; } = 16;
    /// <summary>Degrees the joists run; below zero runs them the short way.</summary>
    public double JoistDirection { get; set; } = -1;
    /// <summary>The ceiling joists in 3D.</summary>
    public bool ShowFraming { get; set; }
    public override Category Category => Category.Ceilings;

    /// <summary>The floors on the level above, when it hangs from them.</summary>
    public override IEnumerable<Guid> DependsOn(Project p)
    {
        if (!HangFromFloorAbove || LevelAbove(p) is not { } above) return Array.Empty<Guid>();
        return p.Elements.Where(e => e.LevelId == above.Id && e is Floor).Select(e => e.Id).ToList();
    }

    private Level? LevelAbove(Project p)
    {
        var levels = p.Levels.OrderBy(l => l.Elevation).ToList();
        int i = levels.FindIndex(l => l.Id == LevelId);
        return i >= 0 && i + 1 < levels.Count ? levels[i + 1] : null;
    }

    /// <summary>The underside of the floor above at the middle of this ceiling, or null when there is no level above.</summary>
    public double? UndersideAbove(Project p)
    {
        if (LevelAbove(p) is not { } above || Boundary.Count < 3) return null;
        var c = Polygon.Centroid(Boundary);
        var floor = p.Elements.OfType<Floor>().FirstOrDefault(f => f.LevelId == above.Id && f.Boundary.Count >= 3 && Editing.AreaSelection.Inside(f.Boundary, c));
        if (floor == null) return above.Elevation;
        return above.Elevation + floor.Offset - (p.Assembly(floor.Assembly)?.Thickness ?? 0);
    }

    public override ElementGeometry Generate(RegenContext ctx)
    {
        var g = new ElementGeometry();
        if (Boundary.Count < 3) { g.Warnings.Add("a ceiling needs at least three boundary points"); return g; }
        var asm = ctx.Project.Assembly(Assembly);
        double t = asm?.Thickness ?? 0.052;
        string mat = asm?.Layers.FirstOrDefault()?.Material ?? "Gypsum Board";
        double z = ctx.Elevation(LevelId) + Height;
        if (HangFromFloorAbove)
        {
            if (UndersideAbove(ctx.Project) is { } under) z = under - t;
            else g.Warnings.Add("there is no floor above to hang from; the ceiling is at its height");
        }
        g.For(mat).AddExtrusion(Boundary, z, z + t);
        g.Plan.Add(new PlanCurve(Boundary, true, PlanStyle.Hidden));
        g.Quantities["Area"] = Polygon.Area(Boundary);
        g.Quantities["Height"] = z - ctx.Elevation(LevelId);
        if (JoistSize.Trim().Length > 0)
        {
            if (Framing.Joists.Depth(JoistSize) is not { } depth) g.Warnings.Add($"'{JoistSize}' is not a joist size (2x4 to 2x14, or a depth like 9-1/2)");
            else
            {
                double dir = JoistDirection >= 0 ? JoistDirection : Framing.Joists.AutoDirection(Boundary);
                var members = Framing.Joists.Lay(Boundary, null, JoistSpacing, dir);
                if (ShowFraming) Floor.AddJoists(g, members, z + t, z + t + depth / 12, "Wood Stud");
                foreach (var m in members.Where(m => !m.Rim))
                    g.Plan.Add(new PlanCurve(new[] { m.A, m.B }, false, PlanStyle.Hidden, DrawingLayers.CeilingFraming));
                foreach (var arrow in Framing.Joists.SpanArrow(Polygon.Centroid(Boundary), dir, 6))
                    g.Plan.Add(new PlanCurve(arrow, false, PlanStyle.Symbol, DrawingLayers.CeilingFraming));
                Floor.JoistQuantities(g, members, JoistSize.Trim(), "Ceiling joist");
            }
        }
        return g;
    }
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum BeamProfile { Rectangular, WideFlange, Glulam }

/// <summary>A straight structural member between two plan points, top at level + offset (BLD-03).</summary>
public sealed class Beam : Element
{
    public Vec2 Start { get; set; }
    public Vec2 End { get; set; }
    /// <summary>Elevation of the top of the member relative to the level.</summary>
    public double TopOffset { get; set; }
    public BeamProfile Profile { get; set; } = BeamProfile.Rectangular;
    public double Width { get; set; } = 3.5 / 12;
    public double Depth { get; set; } = 11.25 / 12;
    public double FlangeThickness { get; set; } = 0.5 / 12;
    public double WebThickness { get; set; } = 0.3 / 12;
    public string Material { get; set; } = "Wood - Oak";
    /// <summary>Section designation as the engineer gave it, e.g. "W10x22" or "5-1/8 x 12 GL"; descriptive only.</summary>
    public string? Designation { get; set; }
    public override Category Category => Category.StructuralFraming;

    public override ElementGeometry Generate(RegenContext ctx)
    {
        var g = new ElementGeometry();
        double len = Start.DistanceTo(End);
        if (len < 1e-3) { g.Warnings.Add("a beam needs two different points"); return g; }
        var d = (End - Start) / len;
        double top = ctx.Elevation(LevelId) + TopOffset;
        var m = Mat4.Translation(Start.At(top - Depth)) * Mat4.RotationZ(Math.Atan2(d.Y, d.X));
        var b = g.For(Material);
        double hw = Width / 2;
        if (Profile == BeamProfile.WideFlange)
        {
            b.AddBox(new Vec3(0, -hw, 0), new Vec3(len, hw, FlangeThickness), m);
            b.AddBox(new Vec3(0, -hw, Depth - FlangeThickness), new Vec3(len, hw, Depth), m);
            b.AddBox(new Vec3(0, -WebThickness / 2, FlangeThickness), new Vec3(len, WebThickness / 2, Depth - FlangeThickness), m);
        }
        else b.AddBox(new Vec3(0, -hw, 0), new Vec3(len, hw, Depth), m);
        var n = d.Perp * hw;
        g.Plan.Add(new PlanCurve(new[] { Start + n, End + n, End - n, Start - n }, true, PlanStyle.Hidden));
        g.Quantities["Length"] = len;
        g.Quantities["Volume"] = g.Meshes.Values.Sum(x => x.Volume());
        g.CutList.Add(new CutPart(Designation ?? $"{Profile} {Width * 12:0.##}x{Depth * 12:0.##}", Material, len, Width, Depth));
        // the level below sees a beam as the structure over it
        g.Above.AddRange(g.Plan);
        return g;
    }
}

/// <summary>
/// A straight run of stairs between two levels (BLD-04). Riser count and size come from the
/// floor-to-floor height and the maximum riser; the results are checked against the configured
/// limits and reported, never silently adjusted.
/// </summary>
public sealed class Stair : Element
{
    public Vec2 Start { get; set; }
    /// <summary>Degrees; the direction of travel going up.</summary>
    public double Rotation { get; set; }
    public double Width { get; set; } = 3;
    public Guid? TopLevelId { get; set; }
    public double MaxRiser { get; set; } = 7.75 / 12;
    public double Tread { get; set; } = 10.0 / 12;
    public double MinTread { get; set; } = 10.0 / 12;
    public double MinWidth { get; set; } = 3;
    /// <summary>Where the limits came from. The default limits are a sample and are not a code check.</summary>
    public string RuleSource { get; set; } = "Sample limits (7 3/4\" max riser, 10\" min tread, 36\" min width) — not verified against an adopted code";
    public string Material { get; set; } = "Wood - Oak";
    public override Category Category => Category.Stairs;

    public override IEnumerable<Guid> DependsOn(Project p) { if (TopLevelId is { } t) yield return t; }

    public (int risers, double riser, double run) Layout(Project p)
    {
        double rise = (TopLevelId is { } t ? p.LevelElevation(t) : p.LevelAbove(LevelId)?.Elevation ?? p.LevelElevation(LevelId) + 10) - p.LevelElevation(LevelId);
        int n = Math.Max(1, (int)Math.Ceiling(rise / MaxRiser - 1e-9));
        return (n, rise / n, (n - 1) * Tread);
    }

    public override ElementGeometry Generate(RegenContext ctx)
    {
        var g = new ElementGeometry();
        var (n, riser, run) = Layout(ctx.Project);
        double z0 = ctx.Elevation(LevelId);
        var m = Mat4.Translation(Start.At(z0)) * Mat4.RotationZ(Rotation * Math.PI / 180);
        var b = g.For(Material);
        double nosing = 1.0 / 12, tt = 1.0 / 12;
        for (int i = 0; i < n - 1; i++)
        {
            double x = i * Tread;
            b.AddBox(new Vec3(x - nosing, 0, (i + 1) * riser - tt), new Vec3(x + Tread, Width, (i + 1) * riser), m);
            b.AddBox(new Vec3(x, 0, i * riser), new Vec3(x + 0.75 / 12, Width, (i + 1) * riser - tt), m);
        }
        // stringers
        double sw = 1.5 / 12, sd = 11.25 / 12;
        foreach (double y in new[] { 0.0, Width - sw })
        {
            var prof = new List<Vec2> { new(0, 0), new(run, n * riser - riser), new(run, n * riser - riser + sd), new(0, sd) };
            b.AddExtrusion(prof, 0, sw, m * Mat4.Translation(new Vec3(0, y + sw, 0)) * Mat4.RotationX(Math.PI / 2));
        }
        Vec2 P(double x, double y) => m.TransformPoint(new Vec3(x, y, 0)).XY;
        // ---- the plan, as drafters draw a stair (the plan is cut 4' above the floor) ----
        // its own floor: the treads up to the cut solid, a break line across the flight at the cut, the treads
        // beyond it dashed, and the walk line from a dot at the bottom to an arrow at the break ("UP")
        double xCut = StairPlan.CutAt(n, riser, Tread, run);
        g.Plan.Add(new PlanCurve(new[] { P(0, 0), P(Math.Min(xCut, run), 0) }, false, PlanStyle.Projection));
        g.Plan.Add(new PlanCurve(new[] { P(0, Width), P(Math.Min(xCut, run), Width) }, false, PlanStyle.Projection));
        g.Plan.Add(new PlanCurve(new[] { P(0, 0), P(0, Width) }, false, PlanStyle.Projection));
        if (xCut < run)
        {
            g.Plan.Add(new PlanCurve(new[] { P(xCut, 0), P(run, 0), P(run, Width), P(xCut, Width) }, false, PlanStyle.Hidden));
            g.Plan.Add(new PlanCurve(StairPlan.BreakLine(xCut, Width).Select(q => P(q.X, q.Y)).ToList(), false, PlanStyle.Projection));
        }
        for (int i = 1; i < n - 1; i++)
        {
            double x = i * Tread;
            if (x < xCut - Width * 0.35 - 1e-6) g.Plan.Add(new PlanCurve(new[] { P(x, 0), P(x, Width) }, false, PlanStyle.Projection));
            else if (x > xCut + Width * 0.35 + 1e-6) g.Plan.Add(new PlanCurve(new[] { P(x, 0), P(x, Width) }, false, PlanStyle.Hidden));
            else
            {
                // a tread the break line crosses: solid to the line, dashed past it
                double yb = StairPlan.BreakY(x, xCut, Width);
                g.Plan.Add(new PlanCurve(new[] { P(x, 0), P(x, yb) }, false, PlanStyle.Projection));
                g.Plan.Add(new PlanCurve(new[] { P(x, yb), P(x, Width) }, false, PlanStyle.Hidden));
            }
        }
        double walkEnd = Math.Min(xCut, run) - 0.15;
        foreach (var c in StairPlan.WalkLine(new Vec2(Tread * 0.4, Width / 2), new Vec2(walkEnd, Width / 2), dotAtStart: true))
            g.Plan.Add(new PlanCurve(c.Select(q => P(q.X, q.Y)).ToList(), c.Count > 2 && c[0] == c[^1], PlanStyle.Symbol));
        // the floor above: the whole flight below it, solid, with the walk line pointing down ("DN")
        g.FromAbove.Add(new PlanCurve(new[] { P(0, 0), P(run, 0), P(run, Width), P(0, Width) }, true, PlanStyle.Projection));
        for (int i = 1; i < n - 1; i++) g.FromAbove.Add(new PlanCurve(new[] { P(i * Tread, 0), P(i * Tread, Width) }, false, PlanStyle.Projection));
        foreach (var c in StairPlan.WalkLine(new Vec2(run - Tread * 0.4, Width / 2), new Vec2(Tread * 0.6, Width / 2), dotAtStart: true))
            g.FromAbove.Add(new PlanCurve(c.Select(q => P(q.X, q.Y)).ToList(), c.Count > 2 && c[0] == c[^1], PlanStyle.Symbol));

        g.Quantities["Risers"] = n;
        g.Quantities["Riser Height"] = riser;
        g.Quantities["Run"] = run;
        if (riser > MaxRiser + 1e-9) g.Warnings.Add($"riser {riser * 12:0.##}\" exceeds {MaxRiser * 12:0.##}\" ({RuleSource})");
        if (Tread < MinTread - 1e-9) g.Warnings.Add($"tread {Tread * 12:0.##}\" is under {MinTread * 12:0.##}\" ({RuleSource})");
        if (Width < MinWidth - 1e-9) g.Warnings.Add($"width {Width * 12:0.##}\" is under {MinWidth * 12:0.##}\" ({RuleSource})");
        return g;
    }
}

/// <summary>A room: a named, numbered, bounded space with finishes (ID-01).</summary>
public sealed class Room : Element
{
    public List<Vec2> Boundary { get; set; } = new();
    public double Height { get; set; } = 9;
    public string FloorFinish { get; set; } = "";
    public string WallFinish { get; set; } = "";
    public string CeilingFinish { get; set; } = "";
    /// <summary>
    /// Bounded by walls: the boundary is found from the walls around <see cref="Seed"/> and found
    /// again whenever walls change (<see cref="RoomFinder"/>). Reshaping the outline by hand clears it.
    /// </summary>
    public bool Bounded { get; set; }
    /// <summary>The point the room was placed at, inside it.</summary>
    public Vec2? Seed { get; set; }
    public override Category Category => Category.Rooms;

    public override IEnumerable<Guid> DependsOn(Project p) =>
        Bounded ? p.Elements.OfType<Wall>().Where(w => w.LevelId == LevelId).Select(w => w.Id) : Enumerable.Empty<Guid>();

    public override ElementGeometry Generate(RegenContext ctx)
    {
        var g = new ElementGeometry();
        if (Boundary.Count < 3) { g.Warnings.Add("room is not enclosed"); return g; }
        double area = Polygon.Area(Boundary), per = Polygon.Perimeter(Boundary);
        g.Quantities["Area"] = area;
        g.Quantities["Perimeter"] = per;
        g.Quantities["Volume"] = area * Height;
        g.Quantities["Wall Finish Area"] = per * Height; // gross: openings deducted by the takeoff (QTO-01)
        g.Plan.Add(new PlanCurve(Boundary, true, PlanStyle.Symbol));
        if (Bounded && Seed is { } seed && RoomFinder.Find(ctx.Project, LevelId, seed) == null)
            g.Warnings.Add("the walls around this room no longer enclose it; it keeps its last boundary");
        foreach (var other in ctx.Project.Elements.OfType<Room>())
        {
            if (other.Id == Id || other.LevelId != LevelId || other.Boundary.Count < 3) continue;
            if (Polygon.Contains(other.Boundary, Polygon.Centroid(Boundary)))
                g.Warnings.Add($"overlaps room {other.Mark} {other.Name}".Trim());
        }
        return g;
    }
}

/// <summary>The drafting conventions of a stair in plan: where the cut falls, the break line, the walk line and its arrow.</summary>
public static class StairPlan
{
    /// <summary>The plan's cut plane, above the floor.</summary>
    public const double CutHeight = 4.0;

    /// <summary>How far along the flight the 4' cut plane meets the stair: the riser that passes it.</summary>
    public static double CutAt(int risers, double riser, double tread, double run)
    {
        int k = (int)Math.Ceiling(CutHeight / Math.Max(riser, 1e-6));
        return Math.Min(run + 1, Math.Max(tread, (k - 0.5) * tread));
    }

    /// <summary>The break line: a diagonal across the width with the zig-zag at its middle, in the stair's own frame (x along it, y across).</summary>
    public static List<Vec2> BreakLine(double xCut, double width)
    {
        Vec2 A = new(xCut - width * 0.35, 0), B = new(xCut + width * 0.35, width);
        var d = B - A; var n = d.Normalized().Perp;
        double z = Math.Min(0.35, width * 0.12);
        return new() { A, A + d * 0.44, A + d * 0.48 + n * z, A + d * 0.52 - n * z, A + d * 0.56, B };
    }

    /// <summary>Where the break line crosses a tread at x.</summary>
    public static double BreakY(double x, double xCut, double width)
    {
        double t = (x - (xCut - width * 0.35)) / (width * 0.7);
        return Math.Clamp(t, 0, 1) * width;
    }

    /// <summary>The walk line: a small circle at its start, the line, and an open arrowhead at its end.</summary>
    public static List<List<Vec2>> WalkLine(Vec2 from, Vec2 to, bool dotAtStart)
    {
        var d = (to - from).Normalized();
        var n = d.Perp;
        double h = 0.45;
        var list = new List<List<Vec2>> { new() { from, to }, new() { to - d * h + n * (h * 0.45), to, to - d * h - n * (h * 0.45) } };
        if (dotAtStart)
            list.Add(Enumerable.Range(0, 13).Select(i => from + new Vec2(Math.Cos(i * Math.PI / 6), Math.Sin(i * Math.PI / 6)) * 0.18).ToList());
        return list;
    }
}
