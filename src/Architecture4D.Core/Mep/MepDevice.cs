using System.Text.Json.Serialization;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Mep;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DeviceKind
{
    Receptacle, GfciReceptacle, Switch, ThreeWaySwitch, JunctionBox, Panel,
    Furnace, AirHandler, WaterHeater, TanklessWaterHeater, Condenser,
    SupplyDiffuser, ReturnGrille, ExhaustFan, Thermostat,
    HoseBibb, FloorDrain, Cleanout, GasMeter,
}

/// <summary>Where a run joins a device or fixture: a point (local, feet), the way out, the system and the size.</summary>
public sealed record MepConnector(string Name, Vec3 At, Vec3 Out, MepSystem System, double Size);

/// <summary>A connector placed in the model, on the element it belongs to.</summary>
public sealed record PlacedConnector(Guid ElementId, string Element, MepConnector Connector, Vec3 At, Vec3 Out);

/// <summary>
/// An MEP device or piece of equipment: receptacles and switches in their boxes in a wall, the panel, a furnace
/// or air handler, a water heater, the condenser outside, diffusers and grilles in the ceiling, drains and
/// cleanouts. Each has the connectors its runs join at; a device set in a wall sits in the stud cavity.
/// </summary>
public sealed class MepDevice : Element
{
    public DeviceKind Kind { get; set; } = DeviceKind.Receptacle;
    /// <summary>Plan position and the height of its centre above the level.</summary>
    public Vec3 Location { get; set; }
    /// <summary>Degrees: which way it faces (its front) in plan.</summary>
    public double Rotation { get; set; }
    /// <summary>The wall it is in (receptacles, switches, panels, hose bibbs).</summary>
    public Guid? HostId { get; set; }
    /// <summary>The breaker it is on: "1", or "3,5" for a two-pole circuit; blank until circuited (AUTOCIRCUIT).</summary>
    public string Circuit { get; set; } = "";
    /// <summary>The panel it is fed from, by its mark; blank for the project's first panel.</summary>
    public string Panel { get; set; } = "";
    /// <summary>Its electrical load, volt-amperes; 0 takes the usual figure for its kind (<see cref="DefaultLoad"/>).</summary>
    public double LoadVA { get; set; }
    /// <summary>120 or 240; 0 takes the usual voltage for its kind (condensers are 240 V).</summary>
    public int Volts { get; set; }
    /// <summary>Breaker amps for its circuit; 0 sizes it from the load.</summary>
    public int Breaker { get; set; }
    /// <summary>Airflow, cubic feet per minute, of a diffuser, grille, fan or air handler; 0 takes the usual figure.</summary>
    public double Cfm { get; set; }
    /// <summary>Gas input, thousand Btu per hour (MBH), of a furnace or water heater; 0 takes the usual figure.</summary>
    public double GasMbh { get; set; }
    /// <summary>A panel's main breaker, amps.</summary>
    public int MainAmps { get; set; } = 200;
    /// <summary>A panel's breaker spaces.</summary>
    public int Spaces { get; set; } = 40;

    /// <summary>The usual load of a device or piece of equipment, VA (receptacle outlets at 180 VA each, NEC 220.14(I)).</summary>
    public static double DefaultLoad(DeviceKind k) => k switch
    {
        DeviceKind.Receptacle or DeviceKind.GfciReceptacle => 180,
        DeviceKind.Furnace => 600, DeviceKind.AirHandler => 1200, DeviceKind.Condenser => 3600,
        DeviceKind.ExhaustFan => 60, DeviceKind.TanklessWaterHeater => 120,
        _ => 0,
    };
    public static double DefaultCfm(DeviceKind k) => k switch
    {
        DeviceKind.SupplyDiffuser => 100, DeviceKind.ReturnGrille => 200, DeviceKind.ExhaustFan => 80,
        DeviceKind.Furnace or DeviceKind.AirHandler => 1200, _ => 0,
    };
    public static double DefaultGas(DeviceKind k) => k switch { DeviceKind.Furnace => 80, DeviceKind.WaterHeater => 40, DeviceKind.TanklessWaterHeater => 199, _ => 0 };

    [JsonIgnore] public double Load => LoadVA > 0 ? LoadVA : DefaultLoad(Kind);
    [JsonIgnore] public int Voltage => Volts is 120 or 240 ? Volts : Kind == DeviceKind.Condenser ? 240 : 120;
    [JsonIgnore] public double Airflow => Cfm > 0 ? Cfm : DefaultCfm(Kind);
    [JsonIgnore] public double Gas => GasMbh > 0 ? GasMbh : DefaultGas(Kind);
    public override Category Category => Kind switch
    {
        DeviceKind.Receptacle or DeviceKind.GfciReceptacle or DeviceKind.Switch or DeviceKind.ThreeWaySwitch or DeviceKind.JunctionBox or DeviceKind.Thermostat => Category.ElectricalDevices,
        DeviceKind.Panel => Category.ElectricalEquipment,
        DeviceKind.HoseBibb or DeviceKind.FloorDrain or DeviceKind.Cleanout => Category.Piping,
        _ => Category.MechanicalEquipment,
    };

    /// <summary>The usual height of a device's centre above the floor.</summary>
    public static double MountingHeight(DeviceKind k) => k switch
    {
        DeviceKind.Receptacle or DeviceKind.GfciReceptacle => 16 / 12.0,
        DeviceKind.Switch or DeviceKind.ThreeWaySwitch => 48 / 12.0,
        DeviceKind.Thermostat => 60 / 12.0,
        DeviceKind.Panel => 60 / 12.0,
        DeviceKind.HoseBibb => 18 / 12.0,
        DeviceKind.SupplyDiffuser or DeviceKind.ReturnGrille or DeviceKind.ExhaustFan => 8.95,
        _ => 0,
    };

    /// <summary>Its box (width across, depth out, height), feet, in its own axes: x across its face, y out of it, z up.</summary>
    public (double w, double d, double h) Box => Kind switch
    {
        DeviceKind.Receptacle or DeviceKind.GfciReceptacle or DeviceKind.Switch or DeviceKind.ThreeWaySwitch => (2.75 / 12, 2.5 / 12, 4.5 / 12),
        DeviceKind.JunctionBox => (4 / 12.0, 2.125 / 12, 4 / 12.0),
        DeviceKind.Thermostat => (4 / 12.0, 1 / 12.0, 3 / 12.0),
        DeviceKind.Panel => (14.25 / 12, 3.75 / 12, 30 / 12.0),
        DeviceKind.Furnace => (17.5 / 12, 28.5 / 12, 40 / 12.0),
        DeviceKind.AirHandler => (21 / 12.0, 21 / 12.0, 50 / 12.0),
        DeviceKind.WaterHeater => (22 / 12.0, 22 / 12.0, 60 / 12.0),
        DeviceKind.TanklessWaterHeater => (14 / 12.0, 9 / 12.0, 24 / 12.0),
        DeviceKind.Condenser => (30 / 12.0, 30 / 12.0, 30 / 12.0),
        DeviceKind.SupplyDiffuser or DeviceKind.ReturnGrille => (12 / 12.0, 12 / 12.0, 1 / 12.0),
        DeviceKind.ExhaustFan => (10 / 12.0, 6 / 12.0, 10 / 12.0),
        DeviceKind.HoseBibb => (3 / 12.0, 4 / 12.0, 3 / 12.0),
        DeviceKind.FloorDrain => (4 / 12.0, 4 / 12.0, 0.5 / 12),
        DeviceKind.Cleanout => (4 / 12.0, 4 / 12.0, 4 / 12.0),
        DeviceKind.GasMeter => (10 / 12.0, 8 / 12.0, 12 / 12.0),
        _ => (0.5, 0.5, 0.5),
    };

    /// <summary>Its connectors, in its own axes (origin at its centre, y out of its face, z up).</summary>
    public List<MepConnector> Connectors()
    {
        var (w, d, h) = Box;
        Vec3 Back(double z = 0) => new(0, -d / 2, z);
        return Kind switch
        {
            DeviceKind.Receptacle or DeviceKind.GfciReceptacle or DeviceKind.Switch or DeviceKind.ThreeWaySwitch or DeviceKind.JunctionBox or DeviceKind.Thermostat
                => new() { new("Cable", new Vec3(0, -d / 2, h / 2), new Vec3(0, 0, 1), Kind == DeviceKind.Thermostat ? MepSystem.LowVoltage : MepSystem.Power, 12) },
            DeviceKind.Panel => new() { new("Feeder", new Vec3(0, 0, -h / 2), new Vec3(0, 0, -1), MepSystem.Power, 2), new("Branch circuits", new Vec3(0, 0, h / 2), new Vec3(0, 0, 1), MepSystem.Power, 12) },
            DeviceKind.Furnace => new() { new("Supply", new Vec3(0, 0, h / 2), new Vec3(0, 0, 1), MepSystem.SupplyAir, 12), new("Return", new Vec3(0, 0, -h / 2 + 0.3), new Vec3(-1, 0, 0), MepSystem.ReturnAir, 14), new("Gas", new Vec3(w / 2, 0, 0), new Vec3(1, 0, 0), MepSystem.Gas, 0.5) },
            DeviceKind.AirHandler => new() { new("Supply", new Vec3(0, 0, h / 2), new Vec3(0, 0, 1), MepSystem.SupplyAir, 12), new("Return", new Vec3(0, 0, -h / 2), new Vec3(0, 0, -1), MepSystem.ReturnAir, 14) },
            DeviceKind.WaterHeater => new() { new("Cold in", new Vec3(-w / 4, 0, h / 2), new Vec3(0, 0, 1), MepSystem.DomesticCold, 0.75), new("Hot out", new Vec3(w / 4, 0, h / 2), new Vec3(0, 0, 1), MepSystem.DomesticHot, 0.75), new("Gas", new Vec3(0, -d / 2, -h / 2 + 0.6), new Vec3(0, -1, 0), MepSystem.Gas, 0.5) },
            DeviceKind.TanklessWaterHeater => new() { new("Cold in", new Vec3(-w / 4, 0, -h / 2), new Vec3(0, 0, -1), MepSystem.DomesticCold, 0.75), new("Hot out", new Vec3(w / 4, 0, -h / 2), new Vec3(0, 0, -1), MepSystem.DomesticHot, 0.75) },
            DeviceKind.Condenser => new() { new("Power", new Vec3(w / 2, 0, 0), new Vec3(1, 0, 0), MepSystem.Power, 10) },
            DeviceKind.SupplyDiffuser => new() { new("Duct", new Vec3(0, 0, h / 2), new Vec3(0, 0, 1), MepSystem.SupplyAir, 6) },
            DeviceKind.ReturnGrille => new() { new("Duct", new Vec3(0, 0, h / 2), new Vec3(0, 0, 1), MepSystem.ReturnAir, 10) },
            DeviceKind.ExhaustFan => new() { new("Duct", new Vec3(0, 0, h / 2), new Vec3(0, 0, 1), MepSystem.ExhaustAir, 4), new("Power", new Vec3(w / 2, 0, 0), new Vec3(1, 0, 0), MepSystem.Power, 14) },
            DeviceKind.HoseBibb => new() { new("Supply", Back(), new Vec3(0, -1, 0), MepSystem.DomesticCold, 0.5) },
            DeviceKind.FloorDrain => new() { new("Drain", new Vec3(0, 0, -h / 2), new Vec3(0, 0, -1), MepSystem.Sanitary, 2) },
            DeviceKind.Cleanout => new() { new("Line", new Vec3(0, 0, -h / 2), new Vec3(0, 0, -1), MepSystem.Sanitary, 3) },
            DeviceKind.GasMeter => new() { new("Gas", new Vec3(0, -d / 2, 0), new Vec3(0, -1, 0), MepSystem.Gas, 0.75) },
            _ => new(),
        };
    }

    /// <summary>Where it is: at its location, or on its wall's face, set into the stud cavity when it is a box.</summary>
    public Mat4 Placement(Project p)
    {
        double z = p.LevelElevation(LevelId) + Location.Z;
        var at = Location.XY;
        double rot = Rotation * Math.PI / 180;
        if (HostId is { } hid && p.Find<Wall>(hid) is { } wall)
        {
            var dir = wall.Direction;
            double along = Math.Clamp((Location.XY - wall.Start).Dot(dir), 0, wall.Length);
            // which face: the side of the wall the location is on
            double side = (Location.XY - wall.Start).Dot(wall.ExteriorNormal) >= wall.CenterOffset(p) ? 1 : -1;
            double face = side > 0 ? wall.ExteriorFaceOffset(p) : wall.ExteriorFaceOffset(p) - wall.Thickness(p);
            var n = wall.ExteriorNormal * side;
            var (_, d, _) = Box;
            bool inCavity = Kind is DeviceKind.Receptacle or DeviceKind.GfciReceptacle or DeviceKind.Switch or DeviceKind.ThreeWaySwitch or DeviceKind.JunctionBox or DeviceKind.Panel or DeviceKind.HoseBibb;
            at = wall.Start + dir * along + wall.ExteriorNormal * face + n * (inCavity ? -d / 2 + 0.05 / 12 : d / 2);
            rot = Math.Atan2(n.Y, n.X) - Math.PI / 2;
        }
        return Mat4.Translation(new Vec3(at.X, at.Y, z)) * Mat4.RotationZ(rot);
    }

    public IEnumerable<PlacedConnector> Placed(Project p)
    {
        var m = Placement(p);
        foreach (var c in Connectors()) yield return new PlacedConnector(Id, $"{Kind}{(string.IsNullOrEmpty(Mark) ? "" : " " + Mark)}", c, m.TransformPoint(c.At), m.TransformDirection(c.Out).Normalized());
    }

    public override IEnumerable<Guid> DependsOn(Project p) { if (HostId is { } h) yield return h; }

    public override ElementGeometry Generate(RegenContext ctx)
    {
        var g = new ElementGeometry();
        var m = Placement(ctx.Project);
        var (w, d, h) = Box;
        var b = g.For(BodyMaterial());
        Vec3 V(double x, double y, double z) => new(x, y, z);
        switch (Kind)
        {
            case DeviceKind.Receptacle or DeviceKind.GfciReceptacle or DeviceKind.Switch or DeviceKind.ThreeWaySwitch:
            {
                // the box in the wall, the device and its cover plate on the face
                g.For("Plastic - Blue Box").AddBox(V(-w / 2, -d / 2, -h / 2), V(w / 2, d / 2, h / 2), m);
                var plate = g.For("Plastic - White Device");
                plate.AddBox(V(-1.4 / 12, d / 2, -2.25 / 12), V(1.4 / 12, d / 2 + 0.08 / 12, 2.25 / 12), m);
                var dark = g.For("Plastic - Black");
                if (Kind is DeviceKind.Receptacle or DeviceKind.GfciReceptacle)
                {
                    foreach (double z0 in Kind == DeviceKind.GfciReceptacle ? new[] { 0.0 } : new[] { -0.6 / 12, 0.6 / 12 })
                    {
                        dark.AddBox(V(-0.3 / 12, d / 2 + 0.08 / 12, z0 + 0.05 / 12), V(-0.22 / 12, d / 2 + 0.1 / 12, z0 + 0.3 / 12), m);
                        dark.AddBox(V(0.22 / 12, d / 2 + 0.08 / 12, z0 + 0.05 / 12), V(0.3 / 12, d / 2 + 0.1 / 12, z0 + 0.3 / 12), m);
                        dark.AddBox(V(-0.06 / 12, d / 2 + 0.08 / 12, z0 - 0.3 / 12), V(0.06 / 12, d / 2 + 0.1 / 12, z0 - 0.15 / 12), m);
                    }
                    if (Kind == DeviceKind.GfciReceptacle) { g.For("Plastic - Red").AddBox(V(-0.25 / 12, d / 2 + 0.08 / 12, -1.0 / 12), V(0.25 / 12, d / 2 + 0.12 / 12, -0.75 / 12), m); }
                }
                else plate.AddBox(V(-0.18 / 12, d / 2 + 0.08 / 12, -0.4 / 12), V(0.18 / 12, d / 2 + 0.4 / 12, 0.4 / 12), m);
                break;
            }
            case DeviceKind.WaterHeater:
                b.AddCylinder(V(0, 0, -h / 2), w / 2, h, 28, m);
                g.For("Brass").AddCylinder(V(w / 3, -w / 4, h / 2 - 0.4), 0.05, 0.25, 8, m);   // T&P valve
                g.For("Steel").AddCylinder(V(0, 0, h / 2), 0.17, 0.5, 16, m);               // flue
                break;
            case DeviceKind.Condenser:
                b.AddBox(V(-w / 2, -d / 2, -h / 2), V(w / 2, d / 2, h / 2), m);
                g.For("Plastic - Black").AddCylinder(V(0, 0, h / 2), w * 0.38, 0.05, 24, m);
                break;
            case DeviceKind.SupplyDiffuser or DeviceKind.ReturnGrille:
                b.AddBox(V(-w / 2, -w / 2, -0.04), V(w / 2, w / 2, 0), m);
                for (double x = -w / 2 + 0.1; x < w / 2 - 0.05; x += Kind == DeviceKind.SupplyDiffuser ? 0.12 : 0.06)
                    g.For("Plastic - Black").AddBox(V(x, -w / 2 + 0.06, -0.05), V(x + 0.015, w / 2 - 0.06, -0.04), m);
                break;
            case DeviceKind.FloorDrain:
                g.For("Stainless Steel").AddCylinder(V(0, 0, -0.01), w / 2, 0.02, 20, m);
                break;
            default:
                b.AddBox(V(-w / 2, -d / 2, -h / 2), V(w / 2, d / 2, h / 2), m);
                if (Kind == DeviceKind.Panel) g.For("Steel").AddBox(V(-w / 2 + 0.05, d / 2, -h / 2 + 0.05), V(w / 2 - 0.05, d / 2 + 0.02, h / 2 - 0.05), m);
                break;
        }
        // plan symbol: the device's outline, and the circle-and-lines of a receptacle or the S of a switch
        var o = m.TransformPoint(Vec3.Zero).XY;
        var box = new[] { V(-w / 2, -d / 2, 0), V(w / 2, -d / 2, 0), V(w / 2, d / 2, 0), V(-w / 2, d / 2, 0) }.Select(q => m.TransformPoint(q).XY).ToList();
        g.Plan.Add(new PlanCurve(box, true, PlanStyle.Symbol));
        if (Kind is DeviceKind.Receptacle or DeviceKind.GfciReceptacle)
        {
            var face = m.TransformPoint(V(0, d / 2 + 0.35, 0)).XY;
            g.Plan.Add(new PlanCurve(Enumerable.Range(0, 17).Select(k => face + new Vec2(Math.Cos(k * Math.PI / 8), Math.Sin(k * Math.PI / 8)) * 0.25).ToList(), true, PlanStyle.Symbol));
        }
        foreach (var c in Placed(ctx.Project)) g.Plan.Add(new PlanCurve(Enumerable.Range(0, 9).Select(k => c.At.XY + new Vec2(Math.Cos(k * Math.PI / 4), Math.Sin(k * Math.PI / 4)) * 0.06).ToList(), true, PlanStyle.Symbol, "E-POWR"));
        g.Quantities["Count"] = 1;
        return g;
    }

    private string BodyMaterial() => Kind switch
    {
        DeviceKind.Furnace or DeviceKind.AirHandler or DeviceKind.Condenser or DeviceKind.WaterHeater or DeviceKind.TanklessWaterHeater => "Steel - Painted White",
        DeviceKind.Panel or DeviceKind.GasMeter => "Steel",
        DeviceKind.SupplyDiffuser or DeviceKind.ReturnGrille or DeviceKind.ExhaustFan or DeviceKind.Thermostat => "Plastic - White Device",
        DeviceKind.HoseBibb => "Brass",
        DeviceKind.Cleanout => "Plastic - PVC White",
        _ => "Plastic - Blue Box",
    };
}

/// <summary>The connectors plumbing fixtures have, by kind: supplies and the trap arm at the standard rough-in.</summary>
public static class FixtureConnectors
{
    public static List<MepConnector> For(string family)
    {
        string f = family.ToLowerInvariant();
        MepConnector Cold(double x, double z) => new("Cold", new Vec3(x, 0, z), new Vec3(0, -1, 0), MepSystem.DomesticCold, 0.5);
        MepConnector Hot(double x, double z) => new("Hot", new Vec3(x, 0, z), new Vec3(0, -1, 0), MepSystem.DomesticHot, 0.5);
        MepConnector Waste(double x, double y, double z, double size, bool down) => new("Waste", new Vec3(x, y, z), down ? new Vec3(0, 0, -1) : new Vec3(0, -1, 0), MepSystem.Sanitary, size);
        if (f.Contains("water closet") || f.Contains("toilet")) return new() { Cold(-0.5, 8 / 12.0), Waste(0, 12 / 12.0, 0, 3, true) };
        if (f.Contains("lavatory") || f.Contains("vanity")) return new() { Hot(-4 / 12.0, 21 / 12.0), Cold(4 / 12.0, 21 / 12.0), Waste(0, 0, 18 / 12.0, 1.5, false) };
        if (f.Contains("bathtub") || f.Contains("tub")) return new() { Hot(-4 / 12.0, 28 / 12.0), Cold(4 / 12.0, 28 / 12.0), Waste(1.0, 0.5, 0, 1.5, true) };
        if (f.Contains("shower")) return new() { Hot(-4 / 12.0, 48 / 12.0), Cold(4 / 12.0, 48 / 12.0), Waste(0, 1.5, 0, 2, true) };
        if (f.Contains("sink")) return new() { Hot(-4 / 12.0, 20 / 12.0), Cold(4 / 12.0, 20 / 12.0), Waste(0, 0, 16 / 12.0, 1.5, false) };
        if (f.Contains("dishwasher")) return new() { Hot(0, 4 / 12.0) };
        if (f.Contains("washer")) return new() { Hot(-4 / 12.0, 42 / 12.0), Cold(4 / 12.0, 42 / 12.0), Waste(0, 0, 36 / 12.0, 2, false) };
        return new();
    }

    /// <summary>
    /// A plumbing fixture's connectors in the model, from the wall behind it as rough-ins are given: x along the
    /// wall from the fixture's centre, y out from the wall's finished face, z up from the floor.
    /// </summary>
    public static IEnumerable<PlacedConnector> Placed(Project p, FamilyInstance fi)
    {
        if (fi.Category != Category.PlumbingFixtures) yield break;
        var at = fi.Location.XY;
        Wall? wall = null; double best = 3.5;
        foreach (var w in p.Elements.OfType<Wall>().Where(w => w.LevelId == fi.LevelId))
        {
            var ab = w.End - w.Start; double t = Math.Clamp((at - w.Start).Dot(ab) / Math.Max(ab.Dot(ab), 1e-12), 0, 1);
            double d = (w.Start + ab * t - at).Length;
            if (d < best) { best = d; wall = w; }
        }
        if (wall == null) yield break;
        var dir = wall.Direction;
        double side = (at - wall.Start).Dot(wall.ExteriorNormal) >= wall.CenterOffset(p) ? 1 : -1;
        double face = side > 0 ? wall.ExteriorFaceOffset(p) : wall.ExteriorFaceOffset(p) - wall.Thickness(p);
        var n = wall.ExteriorNormal * side;
        var onFace = wall.Start + dir * (at - wall.Start).Dot(dir) + wall.ExteriorNormal * face;
        double z0 = p.LevelElevation(fi.LevelId);
        foreach (var c in For(fi.Family))
        {
            var q = onFace + dir * c.At.X + n * c.At.Y;
            var outward = c.Out.Z < -0.5 ? new Vec3(0, 0, -1) : new Vec3(-n.X, -n.Y, 0);
            yield return new PlacedConnector(fi.Id, $"{fi.Family}{(string.IsNullOrEmpty(fi.Mark) ? "" : " " + fi.Mark)}", c, q.At(z0 + c.At.Z), outward);
        }
    }
}
