using System.ComponentModel;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Mep;

/// <summary>
/// The design conditions and assumptions for the heating and cooling loads. Saved with the project; set them
/// for the site (outdoor design temperatures from the local climate data, the 99% heating and 1% cooling figures).
/// </summary>
public sealed class HvacDesign
{
    [Description("Winter outdoor design temperature, °F (99%)")] public double HeatingOutdoor { get; set; } = 20;
    [Description("Summer outdoor design temperature, °F (1%)")] public double CoolingOutdoor { get; set; } = 95;
    [Description("Indoor heating set point, °F")] public double HeatingIndoor { get; set; } = 70;
    [Description("Indoor cooling set point, °F")] public double CoolingIndoor { get; set; } = 75;
    [Description("Moisture difference outdoor to indoor, grains per pound")] public double DesignGrains { get; set; } = 20;
    [Description("Air changes per hour by infiltration, heating")] public double HeatingAch { get; set; } = 0.5;
    [Description("Air changes per hour by infiltration, cooling")] public double CoolingAch { get; set; } = 0.25;
    [Description("Window U-factor, Btu/h·ft²·°F")] public double WindowU { get; set; } = 0.30;
    [Description("Window solar heat gain coefficient")] public double WindowShgc { get; set; } = 0.25;
    [Description("Door U-factor (opaque doors)")] public double DoorU { get; set; } = 0.20;
    [Description("Ceiling insulation under the attic, R")] public double AtticR { get; set; } = 38;
    [Description("Floor over an unheated space, R")] public double FloorR { get; set; } = 19;
    [Description("Slab edge F-factor, Btu/h·ft·°F (0.73 uninsulated)")] public double SlabF { get; set; } = 0.73;
    [Description("Duct loss and gain, fraction (0 with ducts inside)")] public double DuctLoss { get; set; } = 0.10;
    [Description("Supply air temperature difference, cooling, °F")] public double CoolingSupplyDelta { get; set; } = 20;
    [Description("Supply air temperature rise, heating, °F")] public double HeatingSupplyDelta { get; set; } = 50;
    [Description("Furnace efficiency (AFUE)")] public double Afue { get; set; } = 0.95;
}

/// <summary>One surface of a room that loses or gains heat.</summary>
public sealed record LoadSurface(string Kind, string Facing, double Area, double U, double Heat, double CoolSensible);

/// <summary>A room's heating and cooling loads, the surfaces they come from, and the air it needs.</summary>
public sealed record RoomLoad(Guid RoomId, string Room, string Level, double Area, double Volume, List<LoadSurface> Surfaces,
                              double Heating, double CoolSensible, double CoolLatent, double Cfm, int Diffusers, List<string> Notes)
{
    public double Cooling => CoolSensible + CoolLatent;
}

/// <summary>The whole house: every room, the totals with duct losses, and the equipment they call for.</summary>
public sealed record HouseLoad(List<RoomLoad> Rooms, double Heating, double CoolSensible, double CoolLatent, double Cfm,
                               double Tons, double FurnaceInput, List<string> Notes)
{
    public double Cooling => CoolSensible + CoolLatent;
}

/// <summary>
/// Room-by-room heating and cooling loads from the model: each room's exterior walls (found where nothing is
/// on the other side), their windows and doors, the ceiling under the attic where no room is above, the slab
/// edge or the floor over an unheated space where none is below, and infiltration; for cooling also the sun on
/// each window by the way it faces (true north from the project location), people and kitchen appliances, and
/// the lights. Walls use their assembly's R-value with air films. Room airflow follows the larger of the
/// heating and cooling need, and the totals size the furnace and the air conditioner.
/// A simplified method on the lines of ACCA Manual J with sample factors: check with a full calculation.
/// </summary>
public static class HvacLoads
{
    public const string Source = "Simplified room-by-room method on the lines of ACCA Manual J (sample cooling temperature differences, peak solar gains " +
                                 "at about 40° N, people 230/200 Btu/h, kitchen 1,200 Btu/h): confirm with a full calculation for permits and equipment.";

    /// <summary>Peak solar gain through glass with an SHGC of 1, Btu/h·ft², by the way it faces (N, NE, E, SE, S, SW, W, NW).</summary>
    public static readonly double[] Solar = { 35, 110, 180, 145, 90, 160, 190, 125 };
    public static readonly string[] Facings = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
    public static readonly double[] FurnaceSizes = { 40, 60, 80, 100, 120, 140 };
    private const double AirFilms = 0.68 + 0.17;

    /// <summary>The compass direction a horizontal direction in the model faces, with the project's angle to north.</summary>
    public static string Facing(Project p, Vec2 n)
    {
        double a = p.Location.AngleToNorth * Math.PI / 180;
        var north = new Vec2(-Math.Sin(a), Math.Cos(a));             // model +Y turned counter-clockwise by the angle
        var east = new Vec2(north.Y, -north.X);
        double bearing = Math.Atan2(n.Dot(east), n.Dot(north)) * 180 / Math.PI;
        if (bearing < 0) bearing += 360;
        return Facings[(int)Math.Round(bearing / 45) % 8];
    }

    public static double WallU(Project p, string assembly)
    {
        var asm = p.Assembly(assembly);
        double r = asm?.NominalR(p.Material) ?? 0;
        // studs bridge the cavity insulation: about 25% off a framed wall's insulation
        if (asm?.Framing != null || asm?.Name.Contains("Stud", StringComparison.OrdinalIgnoreCase) == true || asm?.Layers.Any(l => l.Material.Contains("Stud")) == true) r *= 0.75;
        return 1 / (r + AirFilms + 0.9);   // sheathing, gypsum and the other layers about R-0.9 together
    }

    private static Vec2 Outward(List<Vec2> poly, Vec2 a, Vec2 b)
    {
        var d = (b - a).Normalized();
        var n = new Vec2(d.Y, -d.X);
        var mid = (a + b) * 0.5;
        return Polygon.Contains(poly, mid + n * 0.05) ? n * -1 : n;
    }

    private static bool InAnyRoom(Project p, Guid level, Vec2 q, Guid except) =>
        p.Elements.OfType<Room>().Any(r => r.Id != except && r.LevelId == level && r.Boundary.Count >= 3 && Polygon.Contains(r.Boundary, q));

    private static (double w, double h) OpeningSize(Project p, FamilyInstance fi)
    {
        var fam = p.Library.Find(fi.Family);
        if (fam == null) return (0, 0);
        try { var r = fam.Resolve(fi.TypeName, fi.Params); return (r.Num("Width", 0), r.Num("Height", 0)); } catch { return (0, 0); }
    }

    /// <summary>The loads, room by room, and the house's totals and equipment.</summary>
    public static HouseLoad Calculate(Document doc)
    {
        var p = doc.Project;
        var d = p.Hvac;
        double dtH = d.HeatingIndoor - d.HeatingOutdoor, dtC = d.CoolingOutdoor - d.CoolingIndoor;
        var levels = p.Levels.OrderBy(l => l.Elevation).ToList();
        var rooms = doc.All().Where(x => x.element is Room r && r.Boundary.Count >= 3).Select(x => ((Room)x.element, x.geometry)).ToList();
        var walls = p.Elements.OfType<Wall>().ToList();
        var openings = p.Elements.OfType<FamilyInstance>().Where(f => f.Category is Category.Windows or Category.Doors && f.HostId != null).ToList();
        var diffusers = p.Elements.OfType<MepDevice>().Where(x => x.Kind == DeviceKind.SupplyDiffuser).ToList();
        var lights = p.Elements.OfType<FamilyInstance>().Where(f => f.Category == Category.LightingFixtures).ToList();
        int bedrooms = rooms.Count(r => r.Item1.Name.Contains("Bed", StringComparison.OrdinalIgnoreCase));
        int occupants = bedrooms + 1;
        var living = rooms.Where(r => new[] { "Living", "Family", "Great", "Dining" }.Any(k => r.Item1.Name.Contains(k, StringComparison.OrdinalIgnoreCase)))
                          .OrderByDescending(r => r.geometry.Quantities.GetValueOrDefault("Area")).Select(r => r.Item1.Id).FirstOrDefault();
        if (living == Guid.Empty) living = rooms.OrderByDescending(r => r.geometry.Quantities.GetValueOrDefault("Area")).Select(r => r.Item1.Id).FirstOrDefault();
        var kitchen = rooms.Where(r => r.Item1.Name.Contains("Kitchen", StringComparison.OrdinalIgnoreCase)).Select(r => r.Item1.Id).FirstOrDefault();

        var list = new List<RoomLoad>();
        foreach (var (room, g) in rooms)
        {
            var poly = room.Boundary;
            int li = levels.FindIndex(l => l.Id == room.LevelId);
            double area = g.Quantities.GetValueOrDefault("Area", Math.Abs(Polygon.Area(poly)));
            double height = room.Height;
            double volume = area * height;
            var surfaces = new List<LoadSurface>();
            var notes = new List<string>();
            double exposedPerimeter = 0;
            for (int i = 0; i < poly.Count; i++)
            {
                var a = poly[i]; var b = poly[(i + 1) % poly.Count];
                double len = a.DistanceTo(b);
                if (len < 0.5) continue;
                var dir = (b - a) / len;
                var n = Outward(poly, a, b);
                var mid = (a + b) * 0.5;
                // the wall along this edge: on this level, parallel and within its thickness of the edge
                var wall = walls.Where(w => w.LevelId == room.LevelId && Math.Abs(Math.Abs(w.Direction.Dot(dir)) - 1) < 0.01)
                                .Select(w => (w, dist: DistToSegment(w.Start, w.End, mid)))
                                .Where(x => x.dist <= x.w.Thickness(p) + 0.6).OrderBy(x => x.dist).Select(x => x.w).FirstOrDefault();
                if (wall == null) continue;
                // exterior when no room of this level is just beyond the wall
                if (InAnyRoom(p, room.LevelId, mid + n * (wall.Thickness(p) + 1.0), room.Id)) continue;
                exposedPerimeter += len;
                string facing = Facing(p, n);
                double gross = len * height;
                double glass = 0, door = 0, solar = 0;
                foreach (var fi in openings.Where(o => o.HostId == wall.Id && o.LevelId == room.LevelId))
                {
                    // a hosted opening sits at its offset along the wall from the wall's start
                    var at = wall.Start + wall.Direction * fi.OffsetAlongHost;
                    double t = (at - a).Dot(dir);
                    if (t < -0.01 || t > len + 0.01) continue;
                    var (w, h) = OpeningSize(p, fi);
                    double oa = w * h;
                    if (oa <= 0) continue;
                    bool glazed = fi.Category == Category.Windows || fi.Family.Contains("Glass", StringComparison.OrdinalIgnoreCase);
                    if (glazed) { glass += oa; solar += oa * d.WindowShgc * Solar[Array.IndexOf(Facings, facing)]; }
                    else door += oa;
                }
                double net = Math.Max(0, gross - glass - door);
                double uw = WallU(p, wall.Assembly);
                surfaces.Add(new LoadSurface("Wall", facing, net, uw, uw * net * dtH, uw * net * (dtC + 6)));
                if (glass > 0) surfaces.Add(new LoadSurface("Glass", facing, glass, d.WindowU, d.WindowU * glass * dtH, d.WindowU * glass * dtC + solar));
                if (door > 0) surfaces.Add(new LoadSurface("Door", facing, door, d.DoorU, d.DoorU * door * dtH, d.DoorU * door * (dtC + 6)));
            }
            var c = Polygon.Centroid(poly);
            // the ceiling: under the attic unless a room is above
            bool roomAbove = li >= 0 && li + 1 < levels.Count && InAnyRoom(p, levels[li + 1].Id, c, room.Id);
            if (!roomAbove)
            {
                double u = 1 / (d.AtticR + 1.2);
                surfaces.Add(new LoadSurface("Ceiling", "attic", area, u, u * area * dtH, u * area * (dtC + 40)));
            }
            // the floor: the slab edge on the lowest level, a floor over unheated space where no room is below
            if (li == 0)
            {
                if (exposedPerimeter > 0) surfaces.Add(new LoadSurface("Slab edge", $"{exposedPerimeter:0} LF", exposedPerimeter, d.SlabF, d.SlabF * exposedPerimeter * dtH, 0));
            }
            else if (li > 0 && !InAnyRoom(p, levels[li - 1].Id, c, room.Id))
            {
                double u = 1 / (d.FloorR + 1.2);
                surfaces.Add(new LoadSurface("Floor", "unheated below", area, u, u * area * dtH, 0));
            }
            // infiltration
            double cfmH = d.HeatingAch * volume / 60, cfmC = d.CoolingAch * volume / 60;
            if (exposedPerimeter > 0 || !roomAbove)
            {
                surfaces.Add(new LoadSurface("Infiltration", $"{d.HeatingAch:0.##}/{d.CoolingAch:0.##} ACH", volume, 0, 1.08 * cfmH * dtH, 1.08 * cfmC * dtC));
            }
            double latent = exposedPerimeter > 0 || !roomAbove ? 0.68 * cfmC * d.DesignGrains : 0;
            // people, kitchen and lights
            double internalS = 0;
            if (room.Id == living) { internalS += 230 * occupants; latent += 200 * occupants; notes.Add($"{occupants} occupants (bedrooms + 1)"); }
            if (room.Id == kitchen) { internalS += 1200; notes.Add("kitchen appliances 1,200 Btu/h"); }
            double watts = lights.Where(f => f.LevelId == room.LevelId && Polygon.Contains(poly, f.Location.XY)).Sum(f => Electrical.FixtureWatts(p, f));
            internalS += watts * 3.412;
            if (internalS > 0) surfaces.Add(new LoadSurface("Internal", "people, appliances, lights", 0, 0, 0, internalS));
            double heat = surfaces.Sum(s => s.Heat), sens = surfaces.Sum(s => s.CoolSensible);
            double cfm = Math.Max(sens / (1.08 * d.CoolingSupplyDelta), heat / (1.08 * d.HeatingSupplyDelta));
            int nd = diffusers.Count(x => x.LevelId == room.LevelId && Polygon.Contains(poly, x.Location.XY));
            if (nd == 0 && cfm > 0) notes.Add("no supply diffuser in the room");
            list.Add(new RoomLoad(room.Id, room.Name, p.Level(room.LevelId)?.Name ?? "", area, volume, surfaces, heat, sens, latent, cfm, nd, notes));
        }
        double f = 1 + d.DuctLoss;
        double H = list.Sum(r => r.Heating) * f, S = list.Sum(r => r.CoolSensible) * f, L = list.Sum(r => r.CoolLatent);
        double tons = Math.Ceiling((S + L) / 12000 * 2) / 2;
        double input = FurnaceSizes.FirstOrDefault(x => x * 1000 * d.Afue >= H, FurnaceSizes[^1]);
        var houseNotes = new List<string>
        {
            $"Design: {d.HeatingOutdoor:0}°F winter / {d.CoolingOutdoor:0}°F summer outdoors, {d.HeatingIndoor:0}°F / {d.CoolingIndoor:0}°F indoors",
            $"Heating {H:N0} Btu/h, cooling {S + L:N0} Btu/h ({S:N0} sensible, {L:N0} latent), including {d.DuctLoss:P0} for the ducts",
            $"Equipment: {tons:0.#} ton air conditioner, {input:0} MBH input furnace at {d.Afue:P0} AFUE ({input * d.Afue:0} MBH output); {list.Sum(r => r.Cfm):N0} CFM to the rooms",
        };
        if (list.Any(r => r.Notes.Contains("no supply diffuser in the room"))) houseNotes.Add("Rooms with no supply diffuser: " + string.Join(", ", list.Where(r => r.Notes.Contains("no supply diffuser in the room")).Select(r => r.Room)));
        if (list.Count == 0) houseNotes.Add("No rooms yet: loads are worked out room by room (ROOM or ROOMS).");
        return new HouseLoad(list, H, S, L, list.Sum(r => r.Cfm), tons, input, houseNotes);
    }

    private static double DistToSegment(Vec2 a, Vec2 b, Vec2 q)
    {
        var ab = b - a; double t = Math.Clamp((q - a).Dot(ab) / Math.Max(ab.Dot(ab), 1e-12), 0, 1);
        return (a + ab * t).DistanceTo(q);
    }

    /// <summary>
    /// Sets the equipment and diffusers from the loads in one undo step: each room's airflow split between its
    /// supply diffusers, the furnace or air handler's airflow and gas input, the condenser's load from its tons.
    /// Returns how many devices changed.
    /// </summary>
    public static int Apply(Document doc)
    {
        var p = doc.Project;
        var h = Calculate(doc);
        var set = new Dictionary<Guid, Action<MepDevice>>();
        foreach (var r in h.Rooms)
        {
            var room = p.Find<Room>(r.RoomId);
            if (room == null || r.Diffusers == 0) continue;
            double each = Math.Ceiling(r.Cfm / r.Diffusers / 5) * 5;
            foreach (var x in p.Elements.OfType<MepDevice>().Where(x => x.Kind == DeviceKind.SupplyDiffuser && x.LevelId == room.LevelId && Polygon.Contains(room.Boundary, x.Location.XY)))
                set[x.Id] = dev => dev.Cfm = each;
        }
        double cfm = Math.Ceiling(h.Cfm / 50) * 50;
        foreach (var x in p.Elements.OfType<MepDevice>())
        {
            if (x.Kind is DeviceKind.Furnace) { double mbh = h.FurnaceInput; set[x.Id] = dev => { dev.Cfm = cfm; dev.GasMbh = mbh; }; }
            if (x.Kind is DeviceKind.AirHandler) set[x.Id] = dev => dev.Cfm = cfm;
            if (x.Kind is DeviceKind.Condenser) { double va = h.Tons * 1200; set[x.Id] = dev => dev.LoadVA = va; }
        }
        if (set.Count == 0) return 0;
        doc.Edit("set airflow and equipment from the loads", q =>
        {
            foreach (var dev in q.Elements.OfType<MepDevice>()) if (set.TryGetValue(dev.Id, out var act)) act(dev);
        });
        return set.Count;
    }
}
