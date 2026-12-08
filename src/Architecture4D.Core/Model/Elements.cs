using System.Text.Json.Serialization;
using Architecture4D.Core.Geometry;

namespace Architecture4D.Core.Model;

/// <summary>A floor or slab by boundary (ENV-01, BLD-02). The top of the assembly is at level + offset.</summary>
public sealed class Floor : Element
{
    public List<Vec2> Boundary { get; set; } = new();
    public string Assembly { get; set; } = "Floor - Wood Joist, Oak";
    public double Offset { get; set; }
    public override Category Category => Category.Floors;

    public override ElementGeometry Generate(RegenContext ctx)
    {
        var g = new ElementGeometry();
        if (Boundary.Count < 3) { g.Warnings.Add("a floor needs at least three boundary points"); return g; }
        var asm = ctx.Project.Assembly(Assembly);
        var layers = asm?.Layers ?? new List<AssemblyLayer> { new("Concrete", 1.0 / 3, LayerFunction.Structure) };
        if (asm == null) g.Warnings.Add($"assembly '{Assembly}' not found; a 4\" slab is shown");
        double z = ctx.Elevation(LevelId) + Offset;
        foreach (var l in layers)
        {
            if (l.Thickness > 1e-9) g.For(l.Material).AddExtrusion(Boundary, z - l.Thickness, z);
            g.AddQuantity($"Volume: {l.Material}", Polygon.Area(Boundary) * l.Thickness);
            z -= l.Thickness;
        }
        g.Plan.Add(new PlanCurve(Boundary, true, PlanStyle.Projection));
        g.Quantities["Area"] = Polygon.Area(Boundary);
        g.Quantities["Perimeter"] = Polygon.Perimeter(Boundary);
        g.Quantities["Volume"] = Polygon.Area(Boundary) * layers.Sum(l => l.Thickness);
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
public enum RoofShape { Flat, Shed, Gable, Hip, Mansard, Gambrel }

/// <summary>
/// A roof generated from a footprint (ROOF-01). Flat roofs take any polygon; pitched shapes take a
/// rectangle (the first edge sets the ridge direction) — general footprints need a straight-skeleton
/// solver, which is on the roadmap rather than faked here.
/// </summary>
public sealed class Roof : Element
{
    public List<Vec2> Footprint { get; set; } = new();
    public RoofShape Shape { get; set; } = RoofShape.Hip;
    /// <summary>Rise in inches per 12 inches of run.</summary>
    public double Pitch { get; set; } = 6;
    /// <summary>Mansard/gambrel lower slope, rise per 12.</summary>
    public double LowerPitch { get; set; } = 24;
    /// <summary>Mansard/gambrel: horizontal depth of the lower slope.</summary>
    public double LowerRun { get; set; } = 3;
    public double Overhang { get; set; } = 1.5;
    /// <summary>
    /// Height above the level of the roof's underside where it crosses the footprint line: the bearing
    /// on the wall plate or beam. The assembly is built upward from that plane, as a flat roof is.
    /// </summary>
    public double BaseOffset { get; set; }
    public string Assembly { get; set; } = "Roof - Asphalt Shingle on Rafters";
    /// <summary>Ridge runs across the first edge instead of along it.</summary>
    public bool RidgeAcross { get; set; }
    public override Category Category => Category.Roofs;

    public override ElementGeometry Generate(RegenContext ctx)
    {
        var g = new ElementGeometry();
        var asm = ctx.Project.Assembly(Assembly);
        double t = asm?.Thickness ?? 0.85;
        string mat = asm?.Layers.FirstOrDefault()?.Material ?? "Roofing - Asphalt Shingle";
        double zEave = ctx.Elevation(LevelId) + BaseOffset;
        if (Footprint.Count < 3) { g.Warnings.Add("a roof needs a footprint"); return g; }

        if (Shape == RoofShape.Flat)
        {
            var outline = Overhang > 0 ? Polygon.Offset(Footprint, Overhang) : Footprint;
            g.For(mat).AddExtrusion(outline, zEave, zEave + t);
            g.Plan.Add(new PlanCurve(outline, true, PlanStyle.Projection));
            g.Quantities["Roof Area"] = Polygon.Area(outline);
            g.Quantities["Footprint Area"] = Polygon.Area(Footprint);
            return g;
        }

        if (!TryRectangle(Footprint, out var origin, out var ax, out var ay, out double a, out double b))
            return AnyOutline(ctx, g, mat, t, zEave);
        if (RidgeAcross) { origin += ax * a; (ax, ay, a, b) = (ay, -ax, b, a); }

        double slope = Pitch / 12.0, o = Overhang, w = b / 2;
        // local frame: x along the ridge, y across, z up; footprint spans x∈[0,a], y∈[-w,w]
        Vec3 L(double x, double y, double z) => (origin + ax * x + ay * (y + w)).At(z);
        var planes = new List<Vec3[]>();
        double zOut = zEave - o * slope;            // eave at the overhang edge
        switch (Shape)
        {
            case RoofShape.Shed:
            {
                double zHigh = zEave + b * slope;
                planes.Add(new[] { L(-o, -w - o, zOut), L(a + o, -w - o, zOut), L(a + o, w + o, zHigh + o * slope), L(-o, w + o, zHigh + o * slope) });
                break;
            }
            case RoofShape.Gable:
            {
                double zR = zEave + w * slope;
                planes.Add(new[] { L(-o, -w - o, zOut), L(a + o, -w - o, zOut), L(a + o, 0, zR), L(-o, 0, zR) });
                planes.Add(new[] { L(a + o, w + o, zOut), L(-o, w + o, zOut), L(-o, 0, zR), L(a + o, 0, zR) });
                break;
            }
            case RoofShape.Hip:
                AddHip(planes, L, -o, a + o, w + o, zOut, slope);
                break;
            case RoofShape.Mansard:
            case RoofShape.Gambrel:
            {
                double lower = LowerPitch / 12.0, run = Math.Min(LowerRun, w * 0.9);
                double zBreak = zEave + run * lower;
                double ib = w - run; // half-width at the break
                if (Shape == RoofShape.Mansard)
                {
                    // four steep trapezoids, then a hip on the inset rectangle
                    double x0 = -o, x1 = a + o, bx0 = run, bx1 = a - run;
                    planes.Add(new[] { L(x0, -w - o, zOut), L(x1, -w - o, zOut), L(bx1, -ib, zBreak), L(bx0, -ib, zBreak) });
                    planes.Add(new[] { L(x1, w + o, zOut), L(x0, w + o, zOut), L(bx0, ib, zBreak), L(bx1, ib, zBreak) });
                    planes.Add(new[] { L(x1, -w - o, zOut), L(x1, w + o, zOut), L(bx1, ib, zBreak), L(bx1, -ib, zBreak) });
                    planes.Add(new[] { L(x0, w + o, zOut), L(x0, -w - o, zOut), L(bx0, -ib, zBreak), L(bx0, ib, zBreak) });
                    AddHip(planes, L, bx0, bx1, ib, zBreak, slope);
                }
                else
                {
                    double zR = zBreak + ib * slope;
                    planes.Add(new[] { L(-o, -w - o, zOut), L(a + o, -w - o, zOut), L(a + o, -ib, zBreak), L(-o, -ib, zBreak) });
                    planes.Add(new[] { L(-o, -ib, zBreak), L(a + o, -ib, zBreak), L(a + o, 0, zR), L(-o, 0, zR) });
                    planes.Add(new[] { L(a + o, w + o, zOut), L(-o, w + o, zOut), L(-o, ib, zBreak), L(a + o, ib, zBreak) });
                    planes.Add(new[] { L(a + o, ib, zBreak), L(-o, ib, zBreak), L(-o, 0, zR), L(a + o, 0, zR) });
                }
                break;
            }
        }

        double area = 0;
        foreach (var top in planes)
        {
            var clean = Dedupe(top);
            if (clean.Count < 3) continue;
            AddSlab(g.For(mat), clean, t);
            area += FaceArea(clean);
            g.Plan.Add(new PlanCurve(clean.Select(q => q.XY).ToList(), true, PlanStyle.Projection));
        }
        g.Quantities["Roof Area"] = area;
        g.Quantities["Footprint Area"] = a * b;
        g.Quantities["Ridge Height"] = planes.SelectMany(q => q).Max(q => q.Z) - ctx.Elevation(LevelId);
        return g;
    }

    /// <summary>
    /// A pitched roof on a footprint that is not a rectangle (ROOF-02): hips and valleys from the
    /// straight skeleton of the eave line. A gable roof turns the hipped ends of its wings into gables;
    /// a shed is one plane rising from the first edge. Mansard and gambrel are drawn as hips here.
    /// </summary>
    private ElementGeometry AnyOutline(RegenContext ctx, ElementGeometry g, string mat, double t, double zEave)
    {
        var foot = Clean(Footprint);
        if (foot.Count < 3) { g.Warnings.Add("the roof footprint has no area"); return g; }
        double slope = Pitch / 12.0, o = Math.Max(Overhang, 0);
        var planes = new List<List<Vec3>>();

        if (Shape == RoofShape.Shed)
        {
            // low along the first edge as drawn, rising across it
            var e0 = Footprint[0]; var e1 = Footprint[1];
            var inward = (e1 - e0).Normalized().Perp * (Polygon.SignedArea(Footprint) > 0 ? 1 : -1);
            var outline = o > 0 ? Polygon.Offset(foot, o) : foot;
            planes.Add(outline.Select(q => q.At(zEave + slope * (q - e0).Dot(inward))).ToList());
        }
        else
        {
            if (Shape is RoofShape.Mansard or RoofShape.Gambrel)
                g.Warnings.Add($"a {Shape.ToString().ToLowerInvariant()} roof needs a rectangular footprint; drawn as a hip on this one");
            var outline = o > 0 ? Polygon.Offset(foot, o) : foot;
            double zOut = zEave - o * slope;
            var faces = StraightSkeleton.Faces(outline);
            if (faces == null && o > 0) { outline = foot; zOut = zEave; faces = StraightSkeleton.Faces(outline); }
            if (faces == null)
            {
                g.Warnings.Add("could not work out the roof planes on this footprint (does it cross itself?); drawn flat instead");
                g.For(mat).AddExtrusion(Footprint, zEave, zEave + t);
                return g;
            }
            if (Shape == RoofShape.Gable)
            {
                // the hipped end of each wing (a triangle at the end of a ridge) becomes a gable
                var weights = faces.Select(f => GableEnd(faces, f) ? 0.0 : 1.0).ToList();
                if (weights.Any(w => w == 0) && StraightSkeleton.Faces(outline, weights) is { } gabled) faces = gabled;
                else g.Warnings.Add("no wing of this footprint ends in a gable; drawn as a hip");
            }
            foreach (var f in faces)
            {
                if (Polygon.Area(f.Points) < 1e-9) continue; // a gable stands upright: no roof plane
                planes.Add(f.Points.Select((q, i) => q.At(zOut + f.Times[i] * slope)).ToList());
            }
        }

        double area = 0;
        foreach (var top in planes)
        {
            var clean = Dedupe(top);
            if (clean.Count < 3) continue;
            AddSlab(g.For(mat), clean, t);
            area += FaceArea(clean);
            g.Plan.Add(new PlanCurve(clean.Select(q => q.XY).ToList(), true, PlanStyle.Projection));
        }
        g.Quantities["Roof Area"] = area;
        g.Quantities["Footprint Area"] = Polygon.Area(Footprint);
        g.Quantities["Ridge Height"] = planes.SelectMany(q => q).Max(q => q.Z) - ctx.Elevation(LevelId);
        return g;
    }

    /// <summary>A hip face that is the end of a wing: a triangle whose peak is the end of a level ridge.</summary>
    private static bool GableEnd(List<SkeletonFace> faces, SkeletonFace f)
    {
        if (f.Points.Count != 3) return false;
        int n = faces.Count;
        var peak = f.Points[2]; double tp = f.Times[2];
        foreach (var side in new[] { faces[(f.Edge + n - 1) % n], faces[(f.Edge + 1) % n] })
        {
            int at = side.Points.FindIndex(q => q.DistanceTo(peak) < 1e-6);
            if (at < 0) return false;
            bool ridge = side.Points.Where((q, i) => i != at && Math.Abs(side.Times[i] - tp) < 1e-6 && q.DistanceTo(peak) > 1e-3).Any();
            if (!ridge) return false;
        }
        return true;
    }

    /// <summary>The footprint counter-clockwise, without repeated points or corners in a straight line.</summary>
    private static List<Vec2> Clean(IReadOnlyList<Vec2> pts)
    {
        var p = (Polygon.SignedArea(pts) < 0 ? pts.Reverse() : pts).ToList();
        bool changed = true;
        while (changed && p.Count >= 3)
        {
            changed = false;
            for (int i = 0; i < p.Count; i++)
            {
                var prev = p[(i - 1 + p.Count) % p.Count]; var cur = p[i]; var next = p[(i + 1) % p.Count];
                if (cur.DistanceTo(prev) < 1e-6 || Math.Abs((cur - prev).Cross(next - cur)) < 1e-9 * Math.Max(1, (cur - prev).Length * (next - cur).Length))
                { p.RemoveAt(i); changed = true; break; }
            }
        }
        return p;
    }

    private static void AddHip(List<Vec3[]> planes, Func<double, double, double, Vec3> L, double x0, double x1, double hw, double zE, double slope)
    {
        double len = x1 - x0;
        if (len < 2 * hw)
        {
            // ridge runs the other way when the rectangle is deeper than long: swap by symmetry
            double cx = (x0 + x1) / 2, hl = len / 2;
            double zR = zE + hl * slope;
            // hips meet on a ridge along y
            planes.Add(new[] { L(x0, -hw, zE), L(x0 + hl, -hw + hl, zR), L(x0 + hl, hw - hl, zR), L(x0, hw, zE) }.Reverse().ToArray());
            planes.Add(new[] { L(x1, hw, zE), L(cx, hw - hl, zR), L(cx, -hw + hl, zR), L(x1, -hw, zE) }.Reverse().ToArray());
            planes.Add(new[] { L(x0, -hw, zE), L(x1, -hw, zE), L(cx, -hw + hl, zR), L(x0 + hl, -hw + hl, zR) });
            planes.Add(new[] { L(x1, hw, zE), L(x0, hw, zE), L(x0 + hl, hw - hl, zR), L(cx, hw - hl, zR) });
            return;
        }
        double z = zE + hw * slope;
        planes.Add(new[] { L(x0, -hw, zE), L(x1, -hw, zE), L(x1 - hw, 0, z), L(x0 + hw, 0, z) });
        planes.Add(new[] { L(x1, hw, zE), L(x0, hw, zE), L(x0 + hw, 0, z), L(x1 - hw, 0, z) });
        planes.Add(new[] { L(x1, -hw, zE), L(x1, hw, zE), L(x1 - hw, 0, z) });
        planes.Add(new[] { L(x0, hw, zE), L(x0, -hw, zE), L(x0 + hw, 0, z) });
    }

    private static List<Vec3> Dedupe(IReadOnlyList<Vec3> pts)
    {
        var r = new List<Vec3>();
        foreach (var q in pts)
            if (r.Count == 0 || (r[^1] - q).Length > 1e-6) r.Add(q);
        if (r.Count > 1 && (r[0] - r[^1]).Length < 1e-6) r.RemoveAt(r.Count - 1);
        return r;
    }

    private static double FaceArea(IReadOnlyList<Vec3> loop)
    {
        var s = Vec3.Zero;
        for (int i = 0; i < loop.Count; i++) s += loop[i].Cross(loop[(i + 1) % loop.Count]);
        return s.Length / 2;
    }

    /// <summary>A roof plane thickened straight down by the assembly depth measured square to the slope.</summary>
    /// <summary>Thickens a roof plane upward from its underside by the assembly thickness, measured square to the slope.</summary>
    private static void AddSlab(MeshBuilder b, List<Vec3> bottom, double thickness)
    {
        var n = Polygon.Normal(bottom);
        if (n.Z < 0) { bottom.Reverse(); n = -n; }
        double rise = thickness / Math.Max(n.Z, 0.2);
        var top = bottom.Select(q => q + new Vec3(0, 0, rise)).ToList();
        b.AddFace(top);
        b.AddFace(bottom.AsEnumerable().Reverse().ToList());
        for (int i = 0; i < top.Count; i++)
        {
            int j = (i + 1) % top.Count;
            b.AddQuad(bottom[i], bottom[j], top[j], top[i]);
        }
    }

    /// <summary>Reads a 4-point footprint as a rectangle (within 1/4").</summary>
    public static bool TryRectangle(IReadOnlyList<Vec2> f, out Vec2 origin, out Vec2 ax, out Vec2 ay, out double a, out double b)
    {
        origin = default; ax = default; ay = default; a = b = 0;
        if (f.Count != 4) return false;
        var pts = Polygon.SignedArea(f) < 0 ? f.Reverse().ToList() : f.ToList();
        origin = pts[0];
        var e1 = pts[1] - pts[0]; var e2 = pts[3] - pts[0];
        a = e1.Length; b = e2.Length;
        if (a < 1e-6 || b < 1e-6) return false;
        ax = e1 / a; ay = e2 / b;
        if (Math.Abs(ax.Dot(ay)) > 1e-3) return false;
        return (pts[0] + e1 + e2).DistanceTo(pts[2]) < 1.0 / 48;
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
