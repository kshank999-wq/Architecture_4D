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
    public override Category Category => Category.Floors;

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
        foreach (var l in layers)
        {
            if (l.Thickness > 1e-9) g.For(l.Material).AddExtrusion(Boundary, holes, z - l.Thickness, z);
            g.AddQuantity($"Volume: {l.Material}", area * l.Thickness);
            z -= l.Thickness;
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
    public double Height { get; set; } = 9;
    public override Category Category => Category.Ceilings;

    public override ElementGeometry Generate(RegenContext ctx)
    {
        var g = new ElementGeometry();
        if (Boundary.Count < 3) { g.Warnings.Add("a ceiling needs at least three boundary points"); return g; }
        var asm = ctx.Project.Assembly(Assembly);
        double t = asm?.Thickness ?? 0.052;
        string mat = asm?.Layers.FirstOrDefault()?.Material ?? "Gypsum Board";
        double z = ctx.Elevation(LevelId) + Height;
        g.For(mat).AddExtrusion(Boundary, z, z + t);
        g.Plan.Add(new PlanCurve(Boundary, true, PlanStyle.Hidden));
        g.Quantities["Area"] = Polygon.Area(Boundary);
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
        g.Plan.Add(new PlanCurve(new[] { P(0, 0), P(run, 0), P(run, Width), P(0, Width) }, true, PlanStyle.Projection));
        for (int i = 1; i < n - 1; i++) g.Plan.Add(new PlanCurve(new[] { P(i * Tread, 0), P(i * Tread, Width) }, false, PlanStyle.Projection));
        g.Plan.Add(new PlanCurve(new[] { P(0, Width / 2), P(run, Width / 2) }, false, PlanStyle.Symbol));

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
