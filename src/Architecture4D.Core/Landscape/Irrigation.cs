using System.Globalization;
using System.Text.Json.Serialization;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Editing;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Landscape;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum HeadKind { Spray, RotaryNozzle, Rotor, Bubbler, Emitter }

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PipeKind { Mainline, Lateral, DripLine }

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum EquipmentKind { Controller, ZoneValve, DripValveKit, Backflow, QuickCoupler }

/// <summary>
/// Generic (maker-neutral) performance of each kind of head: the radius range it throws, its
/// precipitation rate at head-to-head spacing (so flow scales with radius squared and arc, as
/// matched-precipitation nozzles do), the pressure it wants and how evenly it waters.
/// </summary>
public static class IrrigationCatalog
{
    public sealed record HeadSpec(HeadKind Kind, string Name, double MinRadius, double MaxRadius, double PrecipInHr, double Psi, double Efficiency, string Symbol);

    public static readonly IReadOnlyList<HeadSpec> Heads = new HeadSpec[]
    {
        new(HeadKind.Spray, "Pop-up spray", 4, 17, 1.6, 30, 0.65, "circle"),
        new(HeadKind.RotaryNozzle, "Rotary nozzle", 8, 30, 0.6, 40, 0.75, "circle with a dot"),
        new(HeadKind.Rotor, "Gear-drive rotor", 18, 55, 0.5, 45, 0.75, "circle with a cross"),
        new(HeadKind.Bubbler, "Bubbler", 0.5, 3, 0, 20, 0.85, "triangle"),
        new(HeadKind.Emitter, "Drip emitter", 0.25, 2, 0, 20, 0.9, "square"),
    };

    public static HeadSpec Spec(HeadKind k) => Heads.First(h => h.Kind == k);

    /// <summary>Gallons per minute for a head of a radius and arc (degrees).</summary>
    public static double Gpm(HeadKind kind, double radius, double arc)
    {
        double sweep = Math.Clamp(arc, 1, 360) / 360;
        return kind switch
        {
            HeadKind.Bubbler => 0.5,
            HeadKind.Emitter => 1.0 / 60,
            _ => Spec(kind).PrecipInHr * radius * radius / 96.3 * sweep,
        };
    }

    /// <summary>Class 200 PVC: the most a size should carry at 5 ft/s (gpm).</summary>
    public static readonly IReadOnlyList<(double size, double gpm)> PipeCapacity = new[]
    {
        (0.5, 4.0), (0.75, 8.0), (1.0, 13.0), (1.25, 22.0), (1.5, 30.0), (2.0, 50.0), (2.5, 75.0), (3.0, 110.0),
    };

    public static double SizeFor(double gpm) => PipeCapacity.FirstOrDefault(c => c.gpm >= gpm - 1e-9, PipeCapacity[^1]).size;

    /// <summary>Velocity in ft/s for a flow in a nominal size (inside diameter taken as the nominal size).</summary>
    public static double Velocity(double gpm, double size) => size <= 0 ? 0 : 0.408 * gpm / (size * size);

    public static string SizeLabel(double size) => size switch
    {
        0.5 => "1/2\"", 0.75 => "3/4\"", 1.25 => "1-1/4\"", 1.5 => "1-1/2\"", 2.5 => "2-1/2\"",
        _ => size.ToString("0.##", CultureInfo.InvariantCulture) + "\"",
    };
}

/// <summary>
/// A sprinkler head (SPRAY, ROTOR, BUBBLER): a kind, a throw radius and an arc that it waters,
/// on a zone. Drawn in plan with its symbol and its coverage; flow (gpm) follows from its kind,
/// radius and arc.
/// </summary>
public sealed class IrrigationHead : Element
{
    public HeadKind Kind { get; set; } = HeadKind.Spray;
    public Vec2 Location { get; set; }
    public double Radius { get; set; } = 12;
    /// <summary>Where the arc starts, degrees counter-clockwise from east.</summary>
    public double ArcStart { get; set; }
    /// <summary>How far it turns, degrees (90 a quarter, 180 a half, 360 full circle).</summary>
    public double Arc { get; set; } = 360;
    public int Zone { get; set; } = 1;

    public override Category Category => Category.Irrigation;
    public override IEnumerable<Guid> DependsOn(Project p) => SiteSurface.Inputs(p);

    public double Gpm => IrrigationCatalog.Gpm(Kind, Radius, Arc);

    public override ElementGeometry Generate(RegenContext ctx)
    {
        var g = new ElementGeometry();
        var spec = IrrigationCatalog.Spec(Kind);
        if (Radius < spec.MinRadius - 1e-9 || Radius > spec.MaxRadius + 1e-9)
            g.Warnings.Add($"a {spec.Name.ToLowerInvariant()} throws {spec.MinRadius:0.#}' to {spec.MaxRadius:0.#}', not {Radius:0.#}'");
        double z = SiteSurface.GroundAt(ctx.Project, LevelId, Location);
        double body = Kind is HeadKind.Rotor ? 0.12 : 0.08;
        g.For("Plastic - Black").AddCylinder(new Vec3(Location.X, Location.Y, z - 0.3), body, 0.32, 12);
        if (Kind is not (HeadKind.Bubbler or HeadKind.Emitter)) g.For("Plastic - Green").AddCylinder(new Vec3(Location.X, Location.Y, z + 0.02), body * 1.1, 0.01, 12);
        IrrigationSymbols.Head(g, Kind, Location);
        if (Kind is not HeadKind.Emitter && Radius > 0)
        {
            var arc = new List<Vec2>();
            bool full = Arc >= 359.9;
            if (!full) arc.Add(Location);
            int n = Math.Max(6, (int)(Arc / 6));
            for (int i = 0; i <= n; i++)
            {
                double a = (ArcStart + Arc * i / n) * Math.PI / 180;
                arc.Add(Location + new Vec2(Math.Cos(a), Math.Sin(a)) * Radius);
            }
            if (full) arc.RemoveAt(arc.Count - 1);
            g.Plan.Add(new PlanCurve(arc, true, PlanStyle.Hidden));
        }
        g.Quantities["Count"] = 1;
        g.Quantities["GPM"] = Gpm;
        g.Quantities["Zone"] = Zone;
        return g;
    }
}

/// <summary>
/// Irrigation pipe (MAINLINE, LATERAL, DRIPLINE) along a line: a size and a zone, buried at its
/// cover depth (drip line lies on the soil under the mulch, with emitters every so far).
/// </summary>
public sealed class IrrigationPipe : Element
{
    public List<Vec2> Path { get; set; } = new();
    public PipeKind Kind { get; set; } = PipeKind.Lateral;
    /// <summary>Nominal size, inches.</summary>
    public double Size { get; set; } = 1;
    public int Zone { get; set; } = 1;
    /// <summary>Drip line: feet between inline emitters, and gallons per hour each.</summary>
    public double EmitterSpacing { get; set; } = 1.5;
    public double EmitterGph { get; set; } = 0.6;

    public override Category Category => Category.Irrigation;
    public override IEnumerable<Guid> DependsOn(Project p) => SiteSurface.Inputs(p);

    public double Length => Path.Zip(Path.Skip(1), (a, b) => a.DistanceTo(b)).Sum();
    public double Cover => Kind switch { PipeKind.Mainline => 1.5, PipeKind.Lateral => 1.0, _ => 0.05 };
    /// <summary>Drip line's own flow; other pipes carry their heads'.</summary>
    public double DripGpm => Kind == PipeKind.DripLine && EmitterSpacing > 0 ? Math.Floor(Length / EmitterSpacing + 1) * EmitterGph / 60 : 0;

    public override ElementGeometry Generate(RegenContext ctx)
    {
        var g = new ElementGeometry();
        if (Path.Count < 2) { g.Warnings.Add("a pipe needs two points"); return g; }
        g.Plan.Add(new PlanCurve(Path, false, Kind switch { PipeKind.Mainline => PlanStyle.Cut, PipeKind.Lateral => PlanStyle.Projection, _ => PlanStyle.Hidden }));
        var mb = g.For(Kind == PipeKind.DripLine ? "Drip Tubing" : "PVC");
        double r = Kind == PipeKind.DripLine ? 0.03 : Math.Max(0.02, Size / 24);
        Vec3 At(Vec2 q) => new(q.X, q.Y, SiteSurface.GroundAt(ctx.Project, LevelId, q) - Cover + r);
        for (int i = 0; i + 1 < Path.Count; i++)
        {
            // follow the ground in short runs
            var a = Path[i]; var b = Path[i + 1];
            int k = Math.Max(1, (int)Math.Ceiling(a.DistanceTo(b) / 6));
            for (int j = 0; j < k; j++) Tube(mb, At(a + (b - a) * ((double)j / k)), At(a + (b - a) * ((double)(j + 1) / k)), r);
        }
        g.Quantities["Length"] = Length;
        g.Quantities["Size"] = Size;
        g.Quantities["Zone"] = Zone;
        if (Kind == PipeKind.DripLine) g.Quantities["GPM"] = DripGpm;
        return g;
    }

    internal static void Tube(MeshBuilder m, Vec3 a, Vec3 b, double r)
    {
        var axis = b - a;
        if (axis.Length < 1e-6) return;
        var d = axis.Normalized();
        var u = (Math.Abs(d.Z) < 0.9 ? new Vec3(0, 0, 1) : new Vec3(1, 0, 0)).Cross(d).Normalized();
        var v = d.Cross(u);
        const int n = 8;
        var ra = new Vec3[n]; var rb = new Vec3[n];
        for (int i = 0; i < n; i++)
        {
            double t = 2 * Math.PI * i / n;
            var off = (u * Math.Cos(t) + v * Math.Sin(t)) * r;
            ra[i] = a + off; rb[i] = b + off;
        }
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            m.AddFace(new[] { ra[i], ra[j], rb[j], rb[i] });
        }
    }
}

/// <summary>Irrigation equipment (VALVE, CONTROLLER, BACKFLOW): valves on zones, the controller, the backflow preventer at the point of connection.</summary>
public sealed class IrrigationEquipment : Element
{
    public EquipmentKind Kind { get; set; } = EquipmentKind.ZoneValve;
    public Vec2 Location { get; set; }
    public int Zone { get; set; } = 1;
    /// <summary>Valve size, inches.</summary>
    public double Size { get; set; } = 1;
    /// <summary>Controller: how many stations (zones) it runs.</summary>
    public int Stations { get; set; } = 8;
    /// <summary>Backflow / point of connection: what the supply gives.</summary>
    public double SupplyGpm { get; set; } = 12;
    public double StaticPsi { get; set; } = 60;

    public override Category Category => Category.Irrigation;
    public override IEnumerable<Guid> DependsOn(Project p) => SiteSurface.Inputs(p);

    public override ElementGeometry Generate(RegenContext ctx)
    {
        var g = new ElementGeometry();
        double z = SiteSurface.GroundAt(ctx.Project, LevelId, Location);
        var c = Location;
        switch (Kind)
        {
            case EquipmentKind.ZoneValve:
            case EquipmentKind.DripValveKit:
            case EquipmentKind.QuickCoupler:
            {
                // a valve box, its green lid flush with the grade
                double w = Kind == EquipmentKind.QuickCoupler ? 0.4 : 0.7, l = Kind == EquipmentKind.QuickCoupler ? 0.4 : 1.0;
                g.For("Plastic - Green").AddBox(new Vec3(c.X - l / 2, c.Y - w / 2, z - 0.05), new Vec3(c.X + l / 2, c.Y + w / 2, z + 0.03));
                g.Plan.Add(new PlanCurve(Rect(c, l, w), true, PlanStyle.Symbol));
                if (Kind == EquipmentKind.ZoneValve) g.Plan.Add(new PlanCurve(new[] { c + new Vec2(-l / 2, -w / 2), c + new Vec2(l / 2, w / 2) }, false, PlanStyle.Symbol));
                if (Kind == EquipmentKind.DripValveKit) g.Plan.Add(new PlanCurve(Rect(c, l * 0.4, w * 0.4), true, PlanStyle.Symbol));
                break;
            }
            case EquipmentKind.Controller:
                g.For("Plastic - Grey").AddBox(new Vec3(c.X - 0.5, c.Y - 0.2, z + 3.5), new Vec3(c.X + 0.5, c.Y + 0.2, z + 4.8));
                g.Plan.Add(new PlanCurve(Rect(c, 1.0, 0.4), true, PlanStyle.Symbol));
                g.Plan.Add(new PlanCurve(new[] { c + new Vec2(-0.5, 0.2), c + new Vec2(0, -0.2), c + new Vec2(0.5, 0.2) }, false, PlanStyle.Symbol));
                break;
            case EquipmentKind.Backflow:
            {
                var brass = g.For("Brass");
                IrrigationPipe.Tube(brass, new Vec3(c.X - 0.6, c.Y, z), new Vec3(c.X - 0.6, c.Y, z + 1.2), 0.08);
                IrrigationPipe.Tube(brass, new Vec3(c.X + 0.6, c.Y, z), new Vec3(c.X + 0.6, c.Y, z + 1.2), 0.08);
                IrrigationPipe.Tube(brass, new Vec3(c.X - 0.6, c.Y, z + 1.2), new Vec3(c.X + 0.6, c.Y, z + 1.2), 0.1);
                brass.AddBox(new Vec3(c.X - 0.25, c.Y - 0.15, z + 1.05), new Vec3(c.X + 0.25, c.Y + 0.15, z + 1.4));
                g.Plan.Add(new PlanCurve(Rect(c, 1.4, 0.4), true, PlanStyle.Symbol));
                g.Plan.Add(new PlanCurve(new[] { c + new Vec2(-0.7, 0), c + new Vec2(0.7, 0) }, false, PlanStyle.Symbol));
                g.Quantities["Supply GPM"] = SupplyGpm;
                break;
            }
        }
        g.Quantities["Count"] = 1;
        if (Kind is EquipmentKind.ZoneValve or EquipmentKind.DripValveKit) g.Quantities["Zone"] = Zone;
        return g;
    }

    internal static List<Vec2> Rect(Vec2 c, double l, double w) =>
        new() { c + new Vec2(-l / 2, -w / 2), c + new Vec2(l / 2, -w / 2), c + new Vec2(l / 2, w / 2), c + new Vec2(-l / 2, w / 2) };
}

internal static class IrrigationSymbols
{
    public static void Head(ElementGeometry g, HeadKind kind, Vec2 c)
    {
        List<Vec2> Circle(double r) => Enumerable.Range(0, 16).Select(i => c + new Vec2(Math.Cos(i * Math.PI / 8), Math.Sin(i * Math.PI / 8)) * r).ToList();
        switch (kind)
        {
            case HeadKind.Spray: g.Plan.Add(new PlanCurve(Circle(0.35), true, PlanStyle.Symbol)); break;
            case HeadKind.RotaryNozzle:
                g.Plan.Add(new PlanCurve(Circle(0.35), true, PlanStyle.Symbol));
                g.Plan.Add(new PlanCurve(Circle(0.1), true, PlanStyle.Symbol));
                break;
            case HeadKind.Rotor:
                g.Plan.Add(new PlanCurve(Circle(0.5), true, PlanStyle.Symbol));
                g.Plan.Add(new PlanCurve(new[] { c + new Vec2(-0.35, -0.35), c + new Vec2(0.35, 0.35) }, false, PlanStyle.Symbol));
                g.Plan.Add(new PlanCurve(new[] { c + new Vec2(-0.35, 0.35), c + new Vec2(0.35, -0.35) }, false, PlanStyle.Symbol));
                break;
            case HeadKind.Bubbler:
                g.Plan.Add(new PlanCurve(new[] { c + new Vec2(0, 0.35), c + new Vec2(-0.3, -0.2), c + new Vec2(0.3, -0.2) }, true, PlanStyle.Symbol));
                break;
            default:
                g.Plan.Add(new PlanCurve(IrrigationEquipment.Rect(c, 0.25, 0.25), true, PlanStyle.Symbol));
                break;
        }
    }
}

/// <summary>A zone's totals and the checks a designer makes on it.</summary>
public sealed record ZoneReport(int Zone, string Kinds, int Heads, double Gpm, double PrecipInHr, double MinutesPerWeek, bool HasValve, List<string> Warnings);

/// <summary>Automatic layouts and the zone and pipe calculations.</summary>
public static class IrrigationDesign
{
    /// <summary>
    /// Head-to-head layout of an area: a head on every corner turning through the corner's angle,
    /// half-circle heads along every edge no further apart than the radius, and full-circle heads
    /// on a grid inside, so each head throws to the next.
    /// </summary>
    public static List<(Vec2 at, double start, double arc)> HeadToHead(IReadOnlyList<Vec2> area, double radius)
    {
        var res = new List<(Vec2, double, double)>();
        if (area.Count < 3 || radius <= 0) return res;
        var poly = Polygon.SignedArea(area) < 0 ? area.Reverse().ToList() : area.ToList();
        double Ang(Vec2 v) => Math.Atan2(v.Y, v.X) * 180 / Math.PI;
        double Norm(double a) { a %= 360; return a < 0 ? a + 360 : a; }
        int n = poly.Count;
        for (int i = 0; i < n; i++)
        {
            var prev = poly[(i - 1 + n) % n]; var v = poly[i]; var next = poly[(i + 1) % n];
            double start = Ang(next - v), end = Ang(prev - v);
            double sweep = Norm(end - start);
            if (sweep < 1) continue;
            res.Add((v, Norm(start), sweep));
            // along the edge to the next corner
            double len = v.DistanceTo(next);
            int k = (int)Math.Ceiling(len / radius - 1e-9);
            for (int j = 1; j < k; j++) res.Add((v + (next - v) * ((double)j / k), Norm(start), 180));
        }
        double minX = poly.Min(p => p.X), minY = poly.Min(p => p.Y), maxX = poly.Max(p => p.X), maxY = poly.Max(p => p.Y);
        int nx = (int)Math.Ceiling((maxX - minX) / radius - 1e-9), ny = (int)Math.Ceiling((maxY - minY) / radius - 1e-9);
        double sx = (maxX - minX) / Math.Max(1, nx), sy = (maxY - minY) / Math.Max(1, ny);
        for (int i = 1; i < nx; i++)
            for (int j = 1; j < ny; j++)
            {
                var q = new Vec2(minX + i * sx, minY + j * sy);
                if (Editing.AreaSelection.Inside(poly, q) && SiteSurface.DistanceToLoop(poly, q) > radius * 0.5) res.Add((q, 0, 360));
            }
        return res;
    }

    /// <summary>Rows of inline drip tubing across a bed, a spacing apart and inset from its edge, running along its longest side.</summary>
    public static List<List<Vec2>> DripRows(IReadOnlyList<Vec2> bed, double spacing = 1.5, double inset = 0.5)
    {
        var rows = new List<List<Vec2>>();
        if (bed.Count < 3 || spacing <= 0) return rows;
        int li = Enumerable.Range(0, bed.Count).OrderByDescending(i => bed[i].DistanceTo(bed[(i + 1) % bed.Count])).First();
        var dir = (bed[(li + 1) % bed.Count] - bed[li]).Normalized();
        var nrm = dir.Perp;
        var o = bed[0];
        // in the row frame: u along the rows, v across them
        var local = bed.Select(p => new Vec2((p - o).Dot(dir), (p - o).Dot(nrm))).ToList();
        double v0 = local.Min(p => p.Y) + inset, v1 = local.Max(p => p.Y) - inset;
        if (v1 < v0) v0 = v1 = (v0 + v1) / 2;
        int count = (int)Math.Floor((v1 - v0) / spacing) + 1;
        double start = v0 + ((v1 - v0) - (count - 1) * spacing) / 2;
        for (int r = 0; r < count; r++)
        {
            double v = start + r * spacing;
            var xs = new List<double>();
            for (int i = 0; i < local.Count; i++)
            {
                var a = local[i]; var b = local[(i + 1) % local.Count];
                if ((a.Y <= v) != (b.Y <= v)) xs.Add(a.X + (v - a.Y) / (b.Y - a.Y) * (b.X - a.X));
            }
            xs.Sort();
            for (int i = 0; i + 1 < xs.Count; i += 2)
            {
                double u0 = xs[i] + inset, u1 = xs[i + 1] - inset;
                if (u1 - u0 < 1) continue;
                rows.Add(new List<Vec2> { o + dir * u0 + nrm * v, o + dir * u1 + nrm * v });
            }
        }
        return rows;
    }

    /// <summary>Two bubblers at each tree, either side of the trunk, a quarter of the way out to the drip line.</summary>
    public static List<Vec2> TreeBubblers(IEnumerable<Plant> trees)
    {
        var res = new List<Vec2>();
        foreach (var t in trees)
        {
            double off = Math.Clamp(t.Spread / 4, 1, 4), a = t.Rotation * Math.PI / 180;
            var d = new Vec2(Math.Cos(a), Math.Sin(a)) * off;
            res.Add(t.Location + d); res.Add(t.Location - d);
        }
        return res;
    }

    /// <summary>Weekly water need, inches (summer, a lawn in a warm climate).</summary>
    public const double WeeklyEtInches = 1.25;

    /// <summary>Every zone with its heads, flow, precipitation, weekly run time and problems.</summary>
    public static List<ZoneReport> Zones(Project p)
    {
        var heads = p.Elements.OfType<IrrigationHead>().ToList();
        var pipes = p.Elements.OfType<IrrigationPipe>().ToList();
        var valves = p.Elements.OfType<IrrigationEquipment>().Where(e => e.Kind is EquipmentKind.ZoneValve or EquipmentKind.DripValveKit).ToList();
        double supply = p.Elements.OfType<IrrigationEquipment>().FirstOrDefault(e => e.Kind == EquipmentKind.Backflow)?.SupplyGpm ?? 12;
        var zones = heads.Select(h => h.Zone).Concat(pipes.Where(x => x.Kind != PipeKind.Mainline).Select(x => x.Zone)).Concat(valves.Select(v => v.Zone)).Distinct().OrderBy(z => z);
        var list = new List<ZoneReport>();
        foreach (var z in zones)
        {
            var zh = heads.Where(h => h.Zone == z).ToList();
            var drip = pipes.Where(x => x.Zone == z && x.Kind == PipeKind.DripLine).ToList();
            double gpm = zh.Sum(h => h.Gpm) + drip.Sum(d => d.DripGpm);
            var kinds = zh.Select(h => h.Kind).Distinct().ToList();
            var warn = new List<string>();
            var sprinklers = kinds.Where(k => k is HeadKind.Spray or HeadKind.RotaryNozzle or HeadKind.Rotor).ToList();
            if (sprinklers.Count > 1) warn.Add($"mixes {string.Join(" and ", sprinklers.Select(k => IrrigationCatalog.Spec(k).Name.ToLowerInvariant()))}s, which water at different rates");
            if (sprinklers.Count > 0 && (drip.Count > 0 || kinds.Contains(HeadKind.Bubbler) || kinds.Contains(HeadKind.Emitter))) warn.Add("puts sprinklers and drip or bubblers on one valve");
            if (gpm > supply + 1e-9) warn.Add($"needs {gpm:0.0} gpm, more than the {supply:0.#} gpm supply");
            bool hasValve = valves.Any(v => v.Zone == z);
            if (!hasValve) warn.Add("has no valve");
            double pr = sprinklers.Count == 1 ? IrrigationCatalog.Spec(sprinklers[0]).PrecipInHr : sprinklers.Count > 1 ? sprinklers.Average(k => IrrigationCatalog.Spec(k).PrecipInHr) : 0;
            double eff = sprinklers.Count > 0 ? sprinklers.Min(k => IrrigationCatalog.Spec(k).Efficiency) : 0.9;
            double minutes = pr > 0 ? WeeklyEtInches / (pr * eff) * 60 : 0;
            string label = drip.Count > 0 && zh.Count == 0 ? "Drip" : string.Join(", ", kinds.Select(k => IrrigationCatalog.Spec(k).Name)) + (drip.Count > 0 ? ", drip" : "");
            list.Add(new ZoneReport(z, label, zh.Count, gpm, pr, minutes, hasValve, warn));
        }
        return list;
    }

    /// <summary>
    /// The flow each lateral and mainline carries and the size that carries it at no more than
    /// 5 ft/s. A head belongs to the nearest lateral of its zone; a lateral carries its own heads
    /// plus every lateral of the zone that starts on it (a branch). The mainline carries the
    /// largest zone, since one zone runs at a time.
    /// </summary>
    public static Dictionary<Guid, (double gpm, double size)> SizePipes(Project p)
    {
        var res = new Dictionary<Guid, (double, double)>();
        var heads = p.Elements.OfType<IrrigationHead>().ToList();
        var pipes = p.Elements.OfType<IrrigationPipe>().Where(x => x.Path.Count >= 2).ToList();
        double Dist(IrrigationPipe pipe, Vec2 q) => pipe.Path.Zip(pipe.Path.Skip(1), (a, b) => new Seg2(a, b).Closest(q).DistanceTo(q)).Min();
        foreach (var grp in pipes.Where(x => x.Kind == PipeKind.Lateral).GroupBy(x => x.Zone))
        {
            var lats = grp.ToList();
            var own = lats.ToDictionary(l => l.Id, _ => 0.0);
            foreach (var h in heads.Where(h => h.Zone == grp.Key))
                own[lats.OrderBy(l => Dist(l, h.Location)).First().Id] += h.Gpm;
            var memo = new Dictionary<Guid, double>();
            double Flow(IrrigationPipe l, HashSet<Guid> seen)
            {
                if (memo.TryGetValue(l.Id, out var f)) return f;
                if (!seen.Add(l.Id)) return 0;
                f = own[l.Id] + lats.Where(o => o.Id != l.Id && Dist(l, o.Path[0]) < 1.0 && Dist(o, l.Path[0]) >= 1.0).Sum(o => Flow(o, seen));
                memo[l.Id] = f;
                return f;
            }
            foreach (var l in lats) res[l.Id] = (Flow(l, new HashSet<Guid>()), 0);
        }
        foreach (var k in res.Keys.ToList()) res[k] = (res[k].Item1, IrrigationCatalog.SizeFor(res[k].Item1));
        double maxZone = Zones(p).Select(z => z.Gpm).DefaultIfEmpty(0).Max();
        foreach (var m in pipes.Where(x => x.Kind == PipeKind.Mainline)) res[m.Id] = (maxZone, Math.Max(1, IrrigationCatalog.SizeFor(maxZone)));
        return res;
    }
}
