using System.Text.Json.Serialization;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Editing;

namespace Architecture4D.Core.Model;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RoofShape { Flat, Shed, Gable, Hip, Mansard, Gambrel }

/// <summary>What one footprint edge of a pitched roof does: its own pitch, or a gable (ROOF-03).</summary>
public sealed class RoofEdge
{
    /// <summary>Rise per 12 of this edge's roof plane; null takes the roof's pitch.</summary>
    public double? Pitch { get; set; }
    /// <summary>The edge ends in an upright gable instead of a sloped plane.</summary>
    public bool Gable { get; set; }
    [JsonIgnore] public bool IsDefault => Pitch == null && !Gable;
}

/// <summary>
/// A gable dormer on a sloped roof plane (ROOF-03): a front wall with a window, two cheek walls and
/// a small gable roof that dies into the main roof, which is cut open beneath it.
/// </summary>
public sealed class Dormer
{
    /// <summary>The middle of the dormer's front wall, in plan; the plane under it hosts the dormer.</summary>
    public Vec2 At { get; set; }
    /// <summary>Outside width across the cheek walls.</summary>
    public double Width { get; set; } = 6;
    /// <summary>Height of the front wall from where it meets the roof up to the dormer's eave.</summary>
    public double WallHeight { get; set; } = 4.5;
    /// <summary>The dormer roof's rise per 12.</summary>
    public double Pitch { get; set; } = 8;
    public double Overhang { get; set; } = 0.75;
    public double WindowWidth { get; set; } = 3;
    public double WindowHeight { get; set; } = 3;
}

/// <summary>
/// A roof generated from a footprint (ROOF-01..03). Flat roofs take any polygon. Pitched roofs take
/// any simple footprint: hips and valleys come from its straight skeleton, a rectangle with nothing
/// special set uses the direct construction (the first edge sets the ridge direction). Each edge can
/// have its own pitch or be a gable (<see cref="Edges"/>), the footprint can have courtyards
/// (<see cref="Holes"/>), and sloped planes can carry <see cref="Dormers"/>.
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
    /// <summary>
    /// Per-edge settings, index i for the footprint edge from corner i to i+1. Missing entries take
    /// the roof's defaults. Hip and gable roofs read them; a gable roof with none set finds its gable
    /// ends itself.
    /// </summary>
    public List<RoofEdge> Edges { get; set; } = new();
    /// <summary>Courtyards: openings through the roof, each a polygon inside the footprint (wall line).</summary>
    public List<List<Vec2>> Holes { get; set; } = new();
    public List<Dormer> Dormers { get; set; } = new();
    /// <summary>Ridge and hip caps along the ridges and hips.</summary>
    public bool RidgeCaps { get; set; } = true;
    /// <summary>Gutters along every eave.</summary>
    public bool Gutters { get; set; }
    public GutterProfile GutterProfile { get; set; } = GutterProfile.KStyle5;
    public string GutterMaterial { get; set; } = "Gutter - Aluminum White";
    /// <summary>Downspouts: none listed puts one at each end of every eave and more so no run is over <see cref="DownspoutSpacing"/>.</summary>
    public List<Downspout> Downspouts { get; set; } = new();
    /// <summary>The longest gutter run one downspout drains, feet (a rule of thumb, not a sizing check).</summary>
    public double DownspoutSpacing { get; set; } = 35;
    /// <summary>Downspout size: 2x3 or 3x4 inches.</summary>
    public string DownspoutSize { get; set; } = "2x3";
    /// <summary>Where downspouts end, above the lowest level (grade at the building).</summary>
    public double DownspoutBottom { get; set; }
    public override Category Category => Category.Roofs;

    /// <summary>Rain barrels and cisterns its downspouts may feed.</summary>
    public override IEnumerable<Guid> DependsOn(Project p) =>
        Gutters ? p.Elements.OfType<Landscape.RainwaterTank>().Select(t => t.Id).ToList() : Enumerable.Empty<Guid>();

    /// <summary>The roof's lines - eaves, rakes, ridges, hips, valleys - from its last regeneration.</summary>
    [JsonIgnore] public List<RoofLine> Lines { get; private set; } = new();
    /// <summary>The downspouts as placed: on the eave, at its gutter, and down at the bottom.</summary>
    [JsonIgnore] public List<(Vec3 top, Vec3 bottom, Downspout spec)> PlacedDownspouts { get; private set; } = new();

    public override void KeepRuntimeFrom(Element previous)
    {
        if (previous is not Roof r) return;
        Lines = r.Lines;
        PlacedDownspouts = r.PlacedDownspouts;
    }

    /// <summary>The settings of footprint edge <paramref name="i"/>.</summary>
    public RoofEdge EdgeAt(int i) => i >= 0 && i < Edges.Count ? Edges[i] : new RoofEdge();

    /// <summary>Sets footprint edge <paramref name="i"/>, padding the list with defaults.</summary>
    public void SetEdge(int i, RoofEdge e)
    {
        while (Edges.Count <= i) Edges.Add(new RoofEdge());
        Edges[i] = e;
        while (Edges.Count > 0 && Edges[^1].IsDefault) Edges.RemoveAt(Edges.Count - 1);
    }

    private const string DormerWall = "Siding - Fiber Cement";

    /// <summary>One sloped (or flat) roof plane: the underside loop and any openings in it.</summary>
    private sealed class Face
    {
        public List<Vec3> Loop = new();
        public List<List<Vec3>> Holes = new();
        public Face(List<Vec3> loop) { Loop = loop; }
    }

    public override ElementGeometry Generate(RegenContext ctx)
    {
        var g = new ElementGeometry();
        var asm = ctx.Project.Assembly(Assembly);
        double t = asm?.Thickness ?? 0.85;
        string mat = asm?.Layers.FirstOrDefault()?.Material ?? "Roofing - Asphalt Shingle";
        double zEave = ctx.Elevation(LevelId) + BaseOffset;
        if (Footprint.Count < 3) { g.Warnings.Add("a roof needs a footprint"); return g; }
        var holes = Courtyards(g);
        double o = Math.Max(Overhang, 0);

        if (Shape == RoofShape.Flat)
        {
            var outline = o > 0 ? Polygon.Offset(Footprint, o) : Footprint;
            var open = holes.Select(h => Shrunk(h, o)).Where(h => h != null).Select(h => (IReadOnlyList<Vec2>)h!).ToList();
            g.For(mat).AddExtrusion(outline, open, zEave, zEave + t);
            g.Plan.Add(new PlanCurve(outline, true, PlanStyle.Projection));
            foreach (var h in open) g.Plan.Add(new PlanCurve(h.ToList(), true, PlanStyle.Projection));
            g.Quantities["Roof Area"] = Polygon.Area(outline) - open.Sum(Polygon.Area);
            g.Quantities["Footprint Area"] = Polygon.Area(Footprint) - holes.Sum(Polygon.Area);
            if (Dormers.Count > 0) g.Warnings.Add("dormers need a sloped roof; they are left off this flat one");
            return g;
        }

        List<Face>? faces;
        if (Shape == RoofShape.Shed) faces = Shed(holes, zEave, o);
        else if (holes.Count == 0 && Edges.All(e => e.IsDefault) && TryRectangle(Footprint, out var origin, out var ax, out var ay, out double a, out double b))
            faces = Rectangular(origin, ax, ay, a, b, zEave);
        else faces = Skeletal(g, holes, zEave, o);
        if (faces == null)
        {
            g.Warnings.Add("could not work out the roof planes on this footprint (does it cross itself?); drawn flat instead");
            g.For(mat).AddExtrusion(Footprint, holes.Select(h => (IReadOnlyList<Vec2>)h).ToList(), zEave, zEave + t);
            return g;
        }

        int dormers = AddDormers(g, faces, t, mat);

        double area = 0;
        foreach (var f in faces)
        {
            var clean = Dedupe(f.Loop);
            if (clean.Count < 3) continue;
            var hs = f.Holes.Select(Dedupe).Where(h => h.Count >= 3).ToList();
            AddSlab(g.For(mat), clean, hs, t);
            area += FaceArea(clean) - hs.Sum(FaceArea);
            g.Plan.Add(new PlanCurve(clean.Select(q => q.XY).ToList(), true, PlanStyle.Projection));
            foreach (var h in hs) g.Plan.Add(new PlanCurve(h.Select(q => q.XY).ToList(), true, PlanStyle.Projection));
        }
        Lines = RoofLines.Find(faces.Select(f => (IReadOnlyList<Vec3>)Dedupe(f.Loop)).Where(l => l.Count >= 3).ToList());
        Drainage(ctx, g, faces, t);
        g.Quantities["Roof Area"] = area;
        g.Quantities["Footprint Area"] = Polygon.Area(Footprint) - holes.Sum(Polygon.Area);
        g.Quantities["Ridge Height"] = faces.SelectMany(f => f.Loop).Max(q => q.Z) - ctx.Elevation(LevelId);
        if (dormers > 0) g.Quantities["Dormers"] = dormers;
        return g;
    }

    /// <summary>Ridge and hip caps on top of the roofing; the lines in plan; gutters on the eaves and the downspouts from them.</summary>
    private void Drainage(RegenContext ctx, ElementGeometry g, List<Face> faces, double t)
    {
        foreach (var kind in new[] { RoofEdgeKind.Ridge, RoofEdgeKind.Hip, RoofEdgeKind.Valley, RoofEdgeKind.Eave, RoofEdgeKind.Rake })
            g.Quantities[$"{kind} LF"] = Lines.Where(l => l.Kind == kind).Sum(l => l.Length);
        // the top of the roofing over a line: the underside raised by the thickness, measured plumb
        double slope = Math.Sqrt(1 + Math.Pow(Pitch / 12, 2));
        Vec3 Up(Vec3 q) => q + new Vec3(0, 0, t * slope);
        foreach (var l in Lines)
        {
            if (l.Kind is RoofEdgeKind.Ridge or RoofEdgeKind.Hip && RidgeCaps)
                RoofLines.Prism(g.For("Ridge Cap"), Up(l.A), Up(l.B), new Vec3(0, 0, 1), 10.0 / 12, 1.5 / 12);
            // plan: ridges and hips drawn heavier than the plane edges, valleys dashed
            if (l.Kind is RoofEdgeKind.Ridge or RoofEdgeKind.Hip) g.Plan.Add(new PlanCurve(new[] { l.A.XY, l.B.XY }, false, PlanStyle.Cut));
            else if (l.Kind == RoofEdgeKind.Valley) g.Plan.Add(new PlanCurve(new[] { l.A.XY, l.B.XY }, false, PlanStyle.Hidden));
        }
        PlacedDownspouts = new();
        if (!Gutters) return;
        var eaves = Lines.Where(l => l.Kind == RoofEdgeKind.Eave && l.Length > 0.5).ToList();
        var section = RoofLines.Section(GutterProfile);
        double gh = section.Max(q => q.Y) / 12, gw = section.Max(q => q.X) / 12;
        var gm = g.For(GutterMaterial);
        var centre = Polygon.Centroid(Footprint);
        double grade = ctx.Project.Levels.Count > 0 ? ctx.Project.Levels.Min(lv => lv.Elevation) : 0;
        double bottom = grade + DownspoutBottom;
        double ds = DownspoutSize.StartsWith("3") ? 3 : 2, dd = DownspoutSize.StartsWith("3") ? 4 : 3;
        foreach (var e in eaves)
        {
            var dir = (e.B.XY - e.A.XY).Normalized();
            var outward = dir.Perp;
            if ((e.A.XY + outward - centre).Length < (e.A.XY - centre).Length) outward = -outward;
            // the gutter hangs on the fascia, its top just under the roofing's edge
            double top = e.A.Z + t * slope - 0.5 / 12;
            RoofLines.Sweep(gm, section, e.A, e.B, outward, top);
            g.Plan.Add(new PlanCurve(new[] { e.A.XY + outward * gw, e.B.XY + outward * gw }, false, PlanStyle.Projection));
        }
        g.Quantities["Gutter LF"] = eaves.Sum(e => e.Length);
        // downspouts: as listed, on their nearest eave; else at the ends of each eave and between, no run longer than the spacing
        var spots = new List<(RoofLine eave, double along, Downspout spec)>();
        if (Downspouts.Count > 0)
            foreach (var d in Downspouts)
            {
                if (eaves.Count == 0) break;
                var best = eaves.MinBy(e => SegDistance(e.A.XY, e.B.XY, d.At))!;
                double along = Math.Clamp((d.At - best.A.XY).Dot((best.B.XY - best.A.XY).Normalized()), 0.5, best.Length - 0.5);
                spots.Add((best, along, d));
            }
        else
            foreach (var e in eaves)
            {
                // inside the wall corners (the eave runs past them by the overhang)
                double inset = Math.Max(Overhang, 0) + 0.75, run = e.Length - 2 * inset;
                if (run < 0.5) continue;
                int n = Math.Max(1, (int)Math.Ceiling(run / Math.Max(5, DownspoutSpacing)) + (run > 20 ? 1 : 0));
                for (int i = 0; i < n; i++)
                {
                    double along = n == 1 ? e.Length - inset : inset + i * run / (n - 1);
                    var at = e.A.XY + (e.B.XY - e.A.XY).Normalized() * along;
                    // one downspout at a corner where two eaves meet
                    if (spots.Any(q => (q.eave.A.XY + (q.eave.B.XY - q.eave.A.XY).Normalized() * q.along).DistanceTo(at) < 2 * inset + 0.5)) continue;
                    spots.Add((e, along, new Downspout { At = at }));
                }
            }
        var dm = g.For(GutterMaterial);
        foreach (var (e, along, spec) in spots)
        {
            var dir = (e.B.XY - e.A.XY).Normalized();
            var outward = dir.Perp;
            if ((e.A.XY + outward - centre).Length < (e.A.XY - centre).Length) outward = -outward;
            var at = e.A.XY + dir * along;
            double top = e.A.Z + t * slope - 0.5 / 12 - gh;
            // from the gutter outlet back to the wall (the overhang), then down the wall
            var outlet = at + outward * (gw / 2);
            var wall = at - outward * (Math.Max(Overhang, 0) - (ds / 24 + 1.0 / 12));
            double kneeZ = top - Math.Max(0.6, Overhang * 0.9);
            var w = new Vec2(ds / 12, dd / 12);
            RoofLines.Prism(dm, outlet.At(top), outlet.At(top - 0.25), outward.At(0), w.X, w.Y);
            RoofLines.Prism(dm, outlet.At(top - 0.25), wall.At(kneeZ), outward.At(0), w.X, w.Y);
            var foot = wall + outward * 1.0;
            // a rain barrel or cistern beside it: the downspout turns into its inlet instead of the splash block
            var tank = ctx.Project.Elements.OfType<Landscape.RainwaterTank>()
                .Select(tk => (tk, size: Landscape.LowImpact.Size(tk.Size)))
                .Where(x => x.size != null && x.tk.Location.DistanceTo(wall) < x.size.Diameter / 2 + 3)
                .OrderBy(x => x.tk.Location.DistanceTo(wall)).FirstOrDefault();
            double legBottom = bottom + 0.5;
            if (tank.tk != null)
                legBottom = Landscape.SiteSurface.GroundAt(ctx.Project, tank.tk.LevelId, tank.tk.Location) + (tank.size!.Kind == Landscape.StorageKind.Cistern ? 0.5 : tank.tk.StandHeight) + tank.size.Height + 0.08 + 0.9;
            RoofLines.Prism(dm, wall.At(kneeZ), wall.At(legBottom), outward.At(0), w.X, w.Y);
            if (tank.tk != null)
            {
                double ground = Landscape.SiteSurface.GroundAt(ctx.Project, tank.tk.LevelId, tank.tk.Location);
                double tankTop = ground + (tank.size!.Kind == Landscape.StorageKind.Cistern ? 0.5 : tank.tk.StandHeight) + tank.size.Height + 0.08;
                var inlet = tank.tk.Location;
                g.Quantities["Downspouts to storage"] = g.Quantities.GetValueOrDefault("Downspouts to storage") + 1;
                // the leg down the wall stops above the tank and elbows over to its inlet
                PlacedDownspouts.Add((outlet.At(top), inlet.At(tankTop), new Downspout { At = at, To = tank.size.Kind == Landscape.StorageKind.Cistern ? Discharge.Cistern : Discharge.RainBarrel, TargetId = tank.tk.Id }));
                RoofLines.Prism(dm, wall.At(tankTop + 0.9), inlet.At(tankTop + 0.4), outward.At(0), w.X, w.Y);
                RoofLines.Prism(dm, inlet.At(tankTop + 0.4), inlet.At(tankTop), outward.At(0), w.X, w.Y);
                g.Plan.Add(new PlanCurve(Box2(wall, ds / 24, dd / 24), true, PlanStyle.Projection));
                continue;
            }
            RoofLines.Prism(dm, wall.At(bottom + 0.5), foot.At(bottom + 0.15), outward.At(0), w.X, w.Y);
            if (spec.To == Discharge.SplashBlock)
                g.For("Splash Block - Concrete").AddBox(new Vec3(foot.X - 0.6, foot.Y - 0.6, bottom), new Vec3(foot.X + 0.6, foot.Y + 0.6, bottom + 0.1));
            g.Plan.Add(new PlanCurve(Box2(wall, ds / 24, dd / 24), true, PlanStyle.Projection));
            PlacedDownspouts.Add((outlet.At(top), wall.At(bottom), spec));
        }
        g.Quantities["Downspouts"] = spots.Count;
        g.Quantities["Downspout LF"] = PlacedDownspouts.Sum(p => p.top.Z - p.bottom.Z + Math.Max(Overhang, 0));

        static double SegDistance(Vec2 a, Vec2 b, Vec2 p)
        {
            var ab = b - a; double tt = Math.Clamp((p - a).Dot(ab) / Math.Max(ab.Dot(ab), 1e-12), 0, 1);
            return (a + ab * tt - p).Length;
        }
        static List<Vec2> Box2(Vec2 c, double hx, double hy) => new() { c + new Vec2(-hx, -hy), c + new Vec2(hx, -hy), c + new Vec2(hx, hy), c + new Vec2(-hx, hy) };
    }

    /// <summary>The direct construction on a rectangle (the shapes as they always were).</summary>
    private List<Face> Rectangular(Vec2 origin, Vec2 ax, Vec2 ay, double a, double b, double zEave)
    {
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

        return planes.Select(q => new Face(q.ToList())).ToList();
    }

    /// <summary>One plane rising from the first edge as drawn, over the whole outline less its courtyards.</summary>
    private List<Face> Shed(List<List<Vec2>> holes, double zEave, double o)
    {
        double slope = Pitch / 12.0;
        var foot = Clean(Footprint).pts;
        var e0 = Footprint[0]; var e1 = Footprint[1];
        var inward = (e1 - e0).Normalized().Perp * (Polygon.SignedArea(Footprint) > 0 ? 1 : -1);
        Vec3 Z(Vec2 q) => q.At(zEave + slope * (q - e0).Dot(inward));
        var outline = o > 0 ? Polygon.Offset(foot, o) : foot;
        var face = new Face(outline.Select(Z).ToList());
        foreach (var h in holes)
            if (Shrunk(h, o) is { } open) face.Holes.Add(open.Select(Z).ToList());
        return new List<Face> { face };
    }

    /// <summary>
    /// A pitched roof on any footprint (ROOF-02, ROOF-03): hips and valleys from the straight
    /// skeleton of the wall line, each edge moving in at a speed that gives it its own pitch, gables
    /// standing still. Every plane passes through its wall line at the bearing height; the overhang
    /// then extends each plane outward to the eave line, split at each corner along the line where
    /// the two planes meet, and a gable's neighbours run past it as a rake. A mansard or gambrel cuts
    /// each plane where it is <see cref="LowerRun"/> in from its edge: steep below, <see cref="Pitch"/>
    /// above (a gambrel with gable ends, a mansard hipped all round). A gable roof with no edge set
    /// turns the hipped end of each wing into a gable.
    /// </summary>
    private List<Face>? Skeletal(ElementGeometry g, List<List<Vec2>> holes, double zEave, double o)
    {
        var (foot, src) = Clean(Footprint);
        if (foot.Count < 3) { g.Warnings.Add("the roof footprint has no area"); return null; }
        var rings = new List<IReadOnlyList<Vec2>> { foot };
        rings.AddRange(holes);
        int nOut = foot.Count, n = rings.Sum(r => r.Count);
        bool banded = Shape is RoofShape.Mansard or RoofShape.Gambrel;
        double sBase = (banded ? LowerPitch : Pitch) / 12.0;
        if (sBase <= 0) { g.Warnings.Add("the pitch must be more than 0"); return null; }

        // edge lines, ring after ring
        var A = new Vec2[n]; var D = new Vec2[n]; var N = new Vec2[n];
        var prev = new int[n]; var next = new int[n];
        for (int r = 0, first = 0; r < rings.Count; first += rings[r].Count, r++)
        {
            int m = rings[r].Count;
            for (int i = 0; i < m; i++)
            {
                int k = first + i;
                A[k] = rings[r][i];
                D[k] = (rings[r][(i + 1) % m] - A[k]).Normalized();
                N[k] = D[k].Perp; // the inside is on the left
                prev[k] = first + (i + m - 1) % m;
                next[k] = first + (i + 1) % m;
            }
        }
        var slope = Enumerable.Repeat(sBase, n).ToArray();
        var gable = new bool[n];
        if (!banded)
            for (int k = 0; k < nOut; k++)
            {
                var e = EdgeAt(src[k]);
                if (e.Pitch is { } pp) slope[k] = pp / 12.0;
                gable[k] = e.Gable || slope[k] <= 0;
            }
        double[] Weights() => Enumerable.Range(0, n).Select(k => gable[k] ? 0.0 : sBase / slope[k]).ToArray();

        var faces = StraightSkeleton.Faces(rings, Weights());
        if (faces == null) return null;
        if (Shape == RoofShape.Gambrel || (Shape == RoofShape.Gable && !gable.Any(x => x)))
        {
            var ends = Enumerable.Range(0, nOut).Where(k => !gable[k] && GableEnd(faces, faces[k], nOut)).ToList();
            foreach (int k in ends) gable[k] = true;
            if (ends.Count > 0 && StraightSkeleton.Faces(rings, Weights()) is { } gabled) faces = gabled;
            else
            {
                foreach (int k in ends) gable[k] = false;
                g.Warnings.Add($"no wing of this footprint ends in a gable; drawn {(banded ? "as a mansard" : "as a hip")}");
            }
        }

        // where each corner's hip or valley line leaves the overhang: on which eave line, and the
        // corner of the eave lines (corner k is where edge prev[k] meets edge k)
        var exitAt = new Vec2[n]; var cornerAt = new Vec2[n]; var onNext = new bool[n];
        for (int k = 0; k < n; k++)
        {
            int e1 = prev[k], e2 = k;
            var q = A[k];
            exitAt[k] = cornerAt[k] = q; onNext[k] = true;
            if (o <= 0 || (gable[e1] && gable[e2])) continue;
            Vec2 u;
            if (gable[e2]) u = -D[e2];
            else if (gable[e1]) u = D[e1];
            else
            {
                var gv = N[e1] * slope[e1] - N[e2] * slope[e2];
                u = gv.Length < 1e-9 ? -N[e1] : gv.Perp.Normalized();
                if (u.Dot(N[e1]) > 1e-12 || u.Dot(N[e2]) > 1e-12) u = -u;
            }
            double T(int e) { double c = u.Dot(N[e]); return c < -1e-9 ? o / -c : double.PositiveInfinity; }
            double t1 = T(e1), t2 = T(e2);
            if (double.IsInfinity(t1) && double.IsInfinity(t2)) continue;
            bool convex = D[e1].Cross(D[e2]) > 0;
            bool second = double.IsInfinity(t1) || (!double.IsInfinity(t2) && (convex ? t2 <= t1 : t2 >= t1));
            onNext[k] = second;
            exitAt[k] = q + u * (second ? t2 : t1);
            var c1 = new Seg2(A[e1] - N[e1] * o, A[e1] - N[e1] * o + D[e1]);
            var c2 = new Seg2(A[e2] - N[e2] * o, A[e2] - N[e2] * o + D[e2]);
            cornerAt[k] = LineMeet(c1, c2) ?? exitAt[k];
        }

        double sUp = Pitch / 12.0, run = Math.Max(LowerRun, 0);
        var result = new List<Face>();
        for (int k = 0; k < n; k++)
        {
            if (gable[k]) continue;
            var pts = faces[k].Points.ToList();
            if (o > 0)
            {
                var ext = new List<Vec2> { pts[0] };
                ext.AddRange(onNext[k] ? new[] { exitAt[k] } : new[] { exitAt[k], cornerAt[k] });
                int kb = next[k];
                ext.AddRange(onNext[kb] ? new[] { cornerAt[kb], exitAt[kb] } : new[] { exitAt[kb] });
                ext.AddRange(pts.Skip(1));
                // a rake: the plane runs on past its gable neighbour by the overhang
                foreach (int gg in new[] { prev[k], next[k] }.Distinct())
                    if (gable[gg])
                        for (int j = 0; j < ext.Count; j++)
                            if (Math.Abs((ext[j] - A[gg]).Dot(N[gg])) < 1e-6) ext[j] -= N[gg] * o;
                pts = Dedupe2(ext);
            }
            if (pts.Count < 3 || Polygon.Area(pts) < 1e-9) continue;
            double Dist(Vec2 p) => (p - A[k]).Dot(N[k]);
            if (!banded)
            {
                result.Add(new Face(pts.Select(p => p.At(zEave + slope[k] * Dist(p))).ToList()));
                continue;
            }
            var lower = ClipHalf(pts, p => run - Dist(p));
            var upper = ClipHalf(pts, p => Dist(p) - run);
            if (lower.Count >= 3) result.Add(new Face(lower.Select(p => p.At(zEave + sBase * Dist(p))).ToList()));
            if (upper.Count >= 3) result.Add(new Face(upper.Select(p => p.At(zEave + sBase * run + sUp * (Dist(p) - run))).ToList()));
        }
        return result;
    }

    /// <summary>
    /// The courtyards that can be used, clockwise and cleaned; the rest are reported and left out.
    /// </summary>
    private List<List<Vec2>> Courtyards(ElementGeometry g)
    {
        var r = new List<List<Vec2>>();
        for (int i = 0; i < Holes.Count; i++)
        {
            var h = Clean(Holes[i]).pts;
            if (h.Count < 3 || Polygon.Area(h) < 0.25) { g.Warnings.Add($"courtyard {i + 1} has no area; left out"); continue; }
            if (!h.All(q => Polygon.Contains(Footprint, q)) || r.Any(o => o.Any(q => Polygon.Contains(h, q)) || h.Any(q => Polygon.Contains(o, q))))
            { g.Warnings.Add($"courtyard {i + 1} is not inside the roof on its own; left out"); continue; }
            h.Reverse();
            r.Add(h);
        }
        return r;
    }

    /// <summary>A courtyard made smaller by the overhang reaching into it, or null if that closes it.</summary>
    private static List<Vec2>? Shrunk(List<Vec2> hole, double o)
    {
        var ccw = Polygon.SignedArea(hole) < 0 ? hole.AsEnumerable().Reverse().ToList() : hole.ToList();
        if (o <= 0) return ccw;
        var s = Polygon.Offset(ccw, -o);
        return Polygon.SignedArea(s) > 0.01 && s.All(q => Polygon.Contains(ccw, q)) ? s : null;
    }

    /// <summary>
    /// Builds each dormer on the plane under it and cuts the plane open beneath it. Returns how many
    /// were built; one that does not fit is reported and left off.
    /// </summary>
    private int AddDormers(ElementGeometry g, List<Face> faces, double t, string mat)
    {
        int built = 0;
        for (int i = 0; i < Dormers.Count; i++)
        {
            var dm = Dormers[i];
            string label = $"dormer {i + 1}";
            Face? host = null; Vec2 grad = default; Vec3 p0 = default;
            foreach (var f in faces)
            {
                var n = Polygon.Normal(f.Loop);
                if (n.Length < 1e-12) continue;
                n = n.Normalized();
                if (n.Z < 0) n = -n;
                if (n.Z < 1e-6) continue;
                var gr = new Vec2(-n.X / n.Z, -n.Y / n.Z);
                if (gr.Length < 0.05) continue;
                var plan = f.Loop.Select(q => q.XY).ToList();
                if (!Polygon.Contains(plan, dm.At + gr.Normalized() * 0.05)) continue;
                host = f; grad = gr; p0 = f.Loop[0];
                break;
            }
            if (host == null) { g.Warnings.Add($"{label} is not on a sloped part of the roof; left off"); continue; }
            double S = grad.Length;
            var Dn = grad / S;            // up the slope
            var U = Dn.Perp;              // across it
            double ZM(Vec2 q) => p0.Z + grad.Dot(q - p0.XY);
            double w2 = Math.Max(dm.Width, 1) / 2, sd = Math.Max(dm.Pitch, 0.5) / 12, ov = Math.Max(dm.Overhang, 0);
            double hWall = dm.WallHeight;
            if (hWall < 1 || hWall <= ov * sd + 0.1) { g.Warnings.Add($"{label}: its wall is too low; left off"); continue; }
            double zF = ZM(dm.At), zDe = zF + hWall, zR = zDe + w2 * sd, zEo = zDe - ov * sd;
            double dE = hWall / S, dR = (zR - zF) / S, dEo = (zEo - zF) / S;
            Vec2 P(double uu, double dd) => dm.At + U * uu + Dn * dd;
            Vec3 PZ(double uu, double dd, double z) => P(uu, dd).At(z);
            var hostPlan = host.Loop.Select(q => q.XY).ToList();
            var reach = new[] { P(-w2, 0.01), P(w2, 0.01), P(-w2, dE), P(w2, dE), P(0, dR), P(-(w2 + ov), dEo), P(w2 + ov, dEo) };
            if (!reach.All(q => Polygon.Contains(hostPlan, q)))
            { g.Warnings.Add($"{label} runs past the edge of its roof plane; make it narrower or move it down the slope"); continue; }

            // the opening in the main roof: the dormer's walls and the valleys at its back
            host.Holes.Add(new[] { P(-w2, 0), P(w2, 0), P(w2, dE), P(0, dR), P(-w2, dE) }.Select(q => q.At(ZM(q))).ToList());
            // the dormer's own roof, dying into the main roof along the valleys
            var left = new List<Vec3> { PZ(-(w2 + ov), -ov, zEo), PZ(0, -ov, zR), PZ(0, dR, zR), PZ(-(w2 + ov), dEo, zEo) };
            var right = new List<Vec3> { PZ(w2 + ov, dEo, zEo), PZ(0, dR, zR), PZ(0, -ov, zR), PZ(w2 + ov, -ov, zEo) };
            AddSlab(g.For(mat), left, new(), t);
            AddSlab(g.For(mat), right, new(), t);
            g.Plan.Add(new PlanCurve(left.Select(q => q.XY).ToList(), true, PlanStyle.Projection));
            g.Plan.Add(new PlanCurve(right.Select(q => q.XY).ToList(), true, PlanStyle.Projection));

            // the front wall, with its window
            const double tw = 0.4;
            var front = new List<Vec2> { new(-w2, zF), new(w2, zF), new(w2, zDe), new(0, zR), new(-w2, zDe) };
            var openings = new List<List<Vec2>>();
            double ww = Math.Min(dm.WindowWidth, 2 * w2 - 2 * tw - 0.5);
            double sill = zF + Math.Max(0.5, (hWall - dm.WindowHeight) / 2), head = Math.Min(sill + dm.WindowHeight, zDe - 0.25);
            if (ww >= 0.5 && head - sill >= 0.5)
            {
                openings.Add(new List<Vec2> { new(-ww / 2, sill), new(-ww / 2, head), new(ww / 2, head), new(ww / 2, sill) });
                var glass = g.For("Glass");
                Panel(glass, new List<Vec2> { new(-ww / 2, sill), new(ww / 2, sill), new(ww / 2, head), new(-ww / 2, head) }, new(),
                      (q, d) => PZ(q.X, tw / 2 + d, q.Y), 0.04);
            }
            var wall = g.For(DormerWall);
            Panel(wall, front, openings, (q, d) => PZ(q.X, d, q.Y), tw);
            // the cheek walls, from the front back to where the eave meets the roof
            var cheek = new List<Vec2> { new(0, zF), new(dE, zDe), new(0, zDe) };
            Panel(wall, cheek, new(), (q, d) => PZ(-w2 + d, q.X, q.Y), tw);
            Panel(wall, cheek, new(), (q, d) => PZ(w2 - d, q.X, q.Y), tw);
            g.Plan.Add(new PlanCurve(new List<Vec2> { P(-w2, 0), P(w2, 0) }, false, PlanStyle.Projection));
            built++;
        }
        return built;
    }

    /// <summary>
    /// A flat panel of thickness <paramref name="depth"/>: <paramref name="outline"/> and its openings
    /// are drawn in the panel's own 2D coordinates and <paramref name="map"/> places a point at a depth.
    /// </summary>
    private static void Panel(MeshBuilder b, List<Vec2> outline, List<List<Vec2>> openings, Func<Vec2, double, Vec3> map, double depth)
    {
        if (outline.Count < 3) return;
        var o = Polygon.SignedArea(outline) > 0 ? outline : outline.AsEnumerable().Reverse().ToList();
        var hs = openings.Select(h => Polygon.SignedArea(h) < 0 ? h : h.AsEnumerable().Reverse().ToList()).ToList();
        var c = Polygon.Centroid(o);
        var outward = map(c, 0) - map(c, depth); // the face at depth 0 looks this way
        List<Vec3> At(IEnumerable<Vec2> pts, double d) => pts.Select(q => map(q, d)).ToList();
        var f0 = At(o, 0); var h0 = hs.Select(h => (IReadOnlyList<Vec3>)At(h, 0)).ToList();
        if (Polygon.Normal(f0).Dot(outward) < 0) { f0.Reverse(); h0 = h0.Select(h => (IReadOnlyList<Vec3>)h.Reverse().ToList()).ToList(); }
        b.AddFace(f0, h0);
        var f1 = At(o, depth); var h1 = hs.Select(h => (IReadOnlyList<Vec3>)At(h, depth)).ToList();
        if (Polygon.Normal(f1).Dot(outward) > 0) { f1.Reverse(); h1 = h1.Select(h => (IReadOnlyList<Vec3>)h.Reverse().ToList()).ToList(); }
        b.AddFace(f1, h1);
        foreach (var (ring, hole) in hs.Select(h => (h, true)).Prepend((o, false)))
        {
            var rc = Polygon.Centroid(ring);
            for (int i = 0; i < ring.Count; i++)
            {
                var a = ring[i]; var e = ring[(i + 1) % ring.Count];
                var quad = new List<Vec3> { map(a, 0), map(e, 0), map(e, depth), map(a, depth) };
                var mid = (a + e) / 2;
                var away = map(mid, depth / 2) - map(rc, depth / 2);
                if (hole) away = -away;
                if (Polygon.Normal(quad).Dot(away) < 0) quad.Reverse();
                b.AddFace(quad);
            }
        }
    }

    /// <summary>Thickens a roof plane upward from its underside by the assembly thickness, measured square to the slope.</summary>
    private static void AddSlab(MeshBuilder b, List<Vec3> bottom, List<List<Vec3>> holes, double thickness)
    {
        var n = Polygon.Normal(bottom);
        if (n.Z < 0) { bottom.Reverse(); n = -n; }
        // the holes run the other way to the outline
        var hs = holes.Select(h => Polygon.Normal(h).Dot(n) > 0 ? h.AsEnumerable().Reverse().ToList() : h.ToList()).ToList();
        double rise = thickness / Math.Max(n.Normalized().Z, 0.2);
        var up = new Vec3(0, 0, rise);
        var top = bottom.Select(q => q + up).ToList();
        var topHoles = hs.Select(h => (IReadOnlyList<Vec3>)h.Select(q => q + up).ToList()).ToList();
        b.AddFace(top, topHoles);
        b.AddFace(bottom.AsEnumerable().Reverse().ToList(), hs.Select(h => (IReadOnlyList<Vec3>)h.AsEnumerable().Reverse().ToList()).ToList());
        foreach (var ring in hs.Prepend(bottom))
            for (int i = 0; i < ring.Count; i++)
            {
                int j = (i + 1) % ring.Count;
                b.AddQuad(ring[i], ring[j], ring[j] + up, ring[i] + up);
            }
    }

    /// <summary>The part of a polygon where <paramref name="f"/> is at least 0 (one half-plane).</summary>
    private static List<Vec2> ClipHalf(List<Vec2> pts, Func<Vec2, double> f)
    {
        var r = new List<Vec2>();
        for (int i = 0; i < pts.Count; i++)
        {
            var a = pts[i]; var c = pts[(i + 1) % pts.Count];
            double fa = f(a), fc = f(c);
            if (fa >= 0) r.Add(a);
            if ((fa >= 0) != (fc >= 0) && Math.Abs(fa - fc) > 1e-15) r.Add(a + (c - a) * (fa / (fa - fc)));
        }
        return Dedupe2(r);
    }

    private static Vec2? LineMeet(Seg2 a, Seg2 b)
    {
        var d1 = a.B - a.A; var d2 = b.B - b.A;
        double den = d1.Cross(d2);
        if (Math.Abs(den) < 1e-12) return null;
        return a.A + d1 * ((b.A - a.A).Cross(d2) / den);
    }

    private static List<Vec2> Dedupe2(List<Vec2> pts)
    {
        var r = new List<Vec2>();
        foreach (var q in pts)
            if (r.Count == 0 || r[^1].DistanceTo(q) > 1e-7) r.Add(q);
        if (r.Count > 1 && r[0].DistanceTo(r[^1]) < 1e-7) r.RemoveAt(r.Count - 1);
        return r;
    }

    /// <summary>
    /// The footprint counter-clockwise, without repeated points or corners in a straight line, with
    /// the index of the drawn edge each of its edges came from (for the per-edge settings).
    /// </summary>
    private static (List<Vec2> pts, List<int> src) Clean(IReadOnlyList<Vec2> pts)
    {
        int n = pts.Count;
        bool reverse = Polygon.SignedArea(pts) < 0;
        var p = new List<Vec2>(); var src = new List<int>();
        for (int j = 0; j < n; j++)
        {
            p.Add(reverse ? pts[n - 1 - j] : pts[j]);
            src.Add(reverse ? ((n - 2 - j) % n + n) % n : j);
        }
        bool changed = true;
        while (changed && p.Count >= 3)
        {
            changed = false;
            for (int i = 0; i < p.Count; i++)
            {
                int ip = (i - 1 + p.Count) % p.Count;
                var prev = p[ip]; var cur = p[i]; var next = p[(i + 1) % p.Count];
                if (cur.DistanceTo(prev) < 1e-6)
                {
                    src[ip] = src[i]; // the zero-length edge goes; the real one starts here
                    p.RemoveAt(i); src.RemoveAt(i); changed = true; break;
                }
                if (Math.Abs((cur - prev).Cross(next - cur)) < 1e-9 * Math.Max(1, (cur - prev).Length * (next - cur).Length))
                { p.RemoveAt(i); src.RemoveAt(i); changed = true; break; }
            }
        }
        return (p, src);
    }

    /// <summary>A hip face that is the end of a wing: a triangle whose peak is the end of a level ridge.</summary>
    private static bool GableEnd(List<SkeletonFace> faces, SkeletonFace f, int n)
    {
        if (f.Points.Count != 3) return false;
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
