using Architecture4D.Core.Geometry;
using Architecture4D.Core.Interiors;

namespace Architecture4D.Core.Model;

/// <summary>
/// A small two-storey house used by the tests, the demo and "New from sample": walls with doors and
/// windows, floors, a hip roof, columns, a stair, rooms, a kitchen run, furniture and lighting.
/// </summary>
public static class SampleProject
{
    /// <summary>
    /// The sample house's yard: a lawn, a front walk to the porch, planting beds with shrubs and
    /// grasses along the front, trees round the house, a row of cypress on the east line and a
    /// boulder, for trying the Landscape tab and photoreal renders.
    /// </summary>
    public static void Landscape(Project p)
    {
        var l1 = p.Levels.OrderBy(l => l.Elevation).First().Id;
        void Area(Landscape.Surface s, params (double x, double y)[] pts) =>
            p.Elements.Add(new Landscape.LandscapeArea { Name = s.ToString(), LevelId = l1, Surface = s, Thickness = Architecture4D.Core.Landscape.LandscapeArea.DefaultThickness(s),
                                                          Boundary = pts.Select(q => new Vec2(q.x, q.y)).ToList(), Edging = s == Architecture4D.Core.Landscape.Surface.PlantingBed });
        int seed = 1;
        void Plant(string species, double x, double y, double? h = null, double? spread = null)
        {
            var sp = Architecture4D.Core.Landscape.PlantLibrary.Find(species)!;
            p.Elements.Add(new Landscape.Plant { Name = sp.Common, LevelId = l1, Species = species, Location = new Vec2(x, y), Height = h ?? sp.Height, Spread = spread ?? sp.Spread, Seed = seed, Rotation = (seed * 47) % 360 });
            seed++;
        }
        Area(Architecture4D.Core.Landscape.Surface.Lawn, (-45, -45), (85, -45), (85, 70), (-45, 70));
        Area(Architecture4D.Core.Landscape.Surface.Concrete, (10, -7.25), (14, -7.25), (14, -45), (10, -45));
        Area(Architecture4D.Core.Landscape.Surface.PlantingBed, (-6, -12), (9, -12), (9, -1), (-6, -1));
        Area(Architecture4D.Core.Landscape.Surface.PlantingBed, (23, -10), (46, -10), (46, -1), (23, -1));
        foreach (var x in new[] { -3.0, 1.5, 6.0 }) Plant("boxwood", x, -9.5);
        foreach (var x in new[] { 26.0, 31.0, 36.0, 41.0 }) Plant("ornamental-grass", x, -7.5);
        Plant("hydrangea", 44, -4); Plant("lavender", 27, -3.5); Plant("lavender", 33, -3.5);
        Plant("oak", -22, 42); Plant("maple", 62, 44); Plant("jacaranda", 62, -20); Plant("small-tree", -20, -22);
        foreach (var y in new[] { 0.0, 8.0, 16.0, 24.0, 32.0 }) Plant("cypress", 72, y);
        Plant("spruce", -28, 10); Plant("boulder", 50, -30); Plant("agave", 48, -26);
    }

    /// <summary>
    /// Grades and irrigates the sample yard: a survey of ground falling gently to the south-east,
    /// a building pad under the house and porch, spot elevations and slope arrows; then a backflow,
    /// a controller, the lawn laid out head to head on two zones, drip in the front beds, bubblers
    /// at the trees, valves, laterals and a mainline, all sized.
    /// </summary>
    public static void GradeAndIrrigate(Project p)
    {
        var l1 = p.Levels.OrderBy(l => l.Elevation).First().Id;
        var terrain = new Architecture4D.Core.Landscape.Terrain { Name = "Existing ground", LevelId = l1, Datum = 100 };
        for (int x = -50; x <= 90; x += 14)
            for (int y = -50; y <= 75; y += 12)
                terrain.Points.Add(new Vec3(x, y, -0.6 + 0.012 * (y - 10) - 0.015 * (x - 20) + 0.4 * Math.Sin(x / 23.0) * Math.Cos(y / 19.0)));
        p.Elements.Add(terrain);
        p.Elements.Add(new Architecture4D.Core.Landscape.GradingPad { Name = "Building pad", LevelId = l1, Elevation = -0.5, CutSlope = 2, FillSlope = 3,
            Boundary = new() { new(-4, -11), new(44, -11), new(44, 32), new(-4, 32) } });
        foreach (var q in new[] { new Vec2(12, -20), new Vec2(60, -35), new Vec2(-30, 50), new Vec2(70, 60) })
            p.Elements.Add(new Architecture4D.Core.Landscape.SpotElevation { LevelId = l1, Location = q });
        p.Elements.Add(new Architecture4D.Core.Landscape.SlopeArrow { LevelId = l1, Start = new(20, -14), End = new(20, -30) });
        p.Elements.Add(new Architecture4D.Core.Landscape.SlopeArrow { LevelId = l1, Start = new(50, 10), End = new(66, 10) });

        p.Elements.Add(new Architecture4D.Core.Landscape.IrrigationEquipment { Name = "Backflow", LevelId = l1, Kind = Architecture4D.Core.Landscape.EquipmentKind.Backflow, Location = new(46, -3), SupplyGpm = 22 });
        p.Elements.Add(new Architecture4D.Core.Landscape.IrrigationEquipment { Name = "Controller", LevelId = l1, Kind = Architecture4D.Core.Landscape.EquipmentKind.Controller, Location = new(40.5, 4), Stations = 6 });
        void Lawn(int zone, List<Vec2> area, Vec2 valve)
        {
            foreach (var h in Architecture4D.Core.Landscape.IrrigationDesign.HeadToHead(area, 15))
                p.Elements.Add(new Architecture4D.Core.Landscape.IrrigationHead { LevelId = l1, Kind = Architecture4D.Core.Landscape.HeadKind.RotaryNozzle, Radius = 15, Location = h.at, ArcStart = h.start, Arc = h.arc, Zone = zone });
            p.Elements.Add(new Architecture4D.Core.Landscape.IrrigationEquipment { Name = $"Zone {zone}", LevelId = l1, Kind = Architecture4D.Core.Landscape.EquipmentKind.ZoneValve, Location = valve, Zone = zone });
            var minY = area.Min(q => q.Y); var maxY = area.Max(q => q.Y); var minX = area.Min(q => q.X); var maxX = area.Max(q => q.X);
            p.Elements.Add(new Architecture4D.Core.Landscape.IrrigationPipe { Name = $"Zone {zone} lateral", LevelId = l1, Zone = zone, Path = new() { valve, new((minX + maxX) / 2, valve.Y), new((minX + maxX) / 2, (minY + maxY) / 2) } });
        }
        Lawn(1, new() { new(50, -45), new(85, -45), new(85, 0), new(50, 0) }, new(48, -6));
        Lawn(2, new() { new(-45, 36), new(20, 36), new(20, 70), new(-45, 70) }, new(46, 34));
        Lawn(5, new() { new(20, 36), new(85, 36), new(85, 70), new(20, 70) }, new(50, 34));
        foreach (var bed in p.Elements.OfType<Architecture4D.Core.Landscape.LandscapeArea>().Where(a => a.Surface == Architecture4D.Core.Landscape.Surface.PlantingBed).ToList())
            foreach (var row in Architecture4D.Core.Landscape.IrrigationDesign.DripRows(bed.Boundary))
                p.Elements.Add(new Architecture4D.Core.Landscape.IrrigationPipe { Name = "Zone 3 drip", LevelId = l1, Kind = Architecture4D.Core.Landscape.PipeKind.DripLine, Zone = 3, Size = 0.5, Path = row });
        p.Elements.Add(new Architecture4D.Core.Landscape.IrrigationEquipment { Name = "Zone 3", LevelId = l1, Kind = Architecture4D.Core.Landscape.EquipmentKind.DripValveKit, Location = new(46, -13), Zone = 3 });
        var trees = p.Elements.OfType<Architecture4D.Core.Landscape.Plant>().Where(x => Architecture4D.Core.Landscape.PlantLibrary.Find(x.Species) is { } sp && Architecture4D.Core.Landscape.PlantLibrary.IsTree(sp.Form)).ToList();
        foreach (var b in Architecture4D.Core.Landscape.IrrigationDesign.TreeBubblers(trees))
            p.Elements.Add(new Architecture4D.Core.Landscape.IrrigationHead { LevelId = l1, Kind = Architecture4D.Core.Landscape.HeadKind.Bubbler, Radius = 1, Location = b, Zone = 4 });
        p.Elements.Add(new Architecture4D.Core.Landscape.IrrigationEquipment { Name = "Zone 4", LevelId = l1, Kind = Architecture4D.Core.Landscape.EquipmentKind.ZoneValve, Location = new(48, 30), Zone = 4 });
        p.Elements.Add(new Architecture4D.Core.Landscape.IrrigationPipe { Name = "Mainline", LevelId = l1, Kind = Architecture4D.Core.Landscape.PipeKind.Mainline, Zone = 0, Path = new() { new(46, -3), new(48, -3), new(48, 34) } });
        foreach (var (id, f) in Architecture4D.Core.Landscape.IrrigationDesign.SizePipes(p))
            if (p.Find<Architecture4D.Core.Landscape.IrrigationPipe>(id) is { } pipe) pipe.Size = f.size;
        var zones = Architecture4D.Core.Landscape.IrrigationDesign.Zones(p).ToDictionary(z => z.Zone);
        foreach (var v in p.Elements.OfType<Architecture4D.Core.Landscape.IrrigationEquipment>().Where(e => e.Kind is Architecture4D.Core.Landscape.EquipmentKind.ZoneValve or Architecture4D.Core.Landscape.EquipmentKind.DripValveKit))
            if (zones.TryGetValue(v.Zone, out var z)) v.Size = Math.Max(0.75, Math.Min(2, Architecture4D.Core.Landscape.IrrigationCatalog.SizeFor(z.Gpm)));
    }

    public static Project House()
    {
        var p = Project.CreateNew("Sample House");
        var l1 = p.Levels[0]; var l2 = p.Levels[1];
        l2.Elevation = 10;
        var roofLevel = new Level { Name = "Roof", Elevation = 19, IsStorey = false };
        p.Levels.Add(roofLevel);
        p.Location.CoordinateSystem = "Local survey (sample)";
        p.Location.SurveyPointOfOrigin = new Vec3(5000, 10000, 100);

        const double W = 40, D = 28;
        string ext = "Exterior - 2x6 Wood Stud, Fiber Cement";
        // exterior walls drawn clockwise so the exterior faces out; centrelines on the rectangle
        var corners = new[] { new Vec2(0, 0), new Vec2(0, D), new Vec2(W, D), new Vec2(W, 0) };
        foreach (var level in new[] { l1, l2 })
            for (int i = 0; i < 4; i++)
                p.Elements.Add(new Wall
                {
                    Name = "Exterior Wall", LevelId = level.Id, Start = corners[i], End = corners[(i + 1) % 4],
                    Assembly = ext, Height = 10, TopLevelId = level == l1 ? l2.Id : roofLevel.Id,
                });
        var walls1 = p.Elements.OfType<Wall>().Where(w => w.LevelId == l1.Id).ToList();
        var west = walls1[0]; var north = walls1[1]; var east = walls1[2]; var south = walls1[3];

        // interior partitions (T into the exterior walls)
        var part = "Interior - 2x4 Partition";
        var hall = new Wall { Name = "Partition", LevelId = l1.Id, Start = new Vec2(24, 0), End = new Vec2(24, D), Assembly = part, TopLevelId = l2.Id };
        var bath = new Wall { Name = "Partition", LevelId = l1.Id, Start = new Vec2(24, 16), End = new Vec2(W, 16), Assembly = part, TopLevelId = l2.Id };
        p.Elements.Add(hall); p.Elements.Add(bath);

        FamilyInstance Host(string fam, string type, Wall w, double along, string mark, double? sill = null)
        {
            var fi = FamilyInstance.Create(p, fam, type);
            fi.LevelId = w.LevelId; fi.HostId = w.Id; fi.OffsetAlongHost = along; fi.Mark = mark;
            if (sill is { } s) fi.Params["Sill Height"] = s;
            p.Elements.Add(fi);
            return fi;
        }
        // south wall runs (40,0)->(0,0), so "along" 24 is x = 16: entry and slider open onto the porch
        Host("Door - Single Flush", "36\" x 80\"", south, 24, "101");
        Host("Door - Sliding Glass", "96\" x 80\"", south, 32, "102");
        Host("Window - Casement", "48\" x 48\" Pair", south, 10, "W1");
        Host("Window - Fixed", "72\" x 60\" Grid", west, 14, "W2", 2.5);
        Host("Window - Double Hung", "36\" x 60\"", north, 6, "W3");
        Host("Window - Double Hung", "36\" x 60\"", north, 16, "W4");
        Host("Window - Horizontal Slider", "48\" x 36\"", east, 6, "W5", 4);
        Host("Door - Single Flush", "32\" x 80\"", hall, 8, "103");
        Host("Door - Pocket", "30\" x 80\"", bath, 8, "104");
        var walls2 = p.Elements.OfType<Wall>().Where(w => w.LevelId == l2.Id).ToList();
        Host("Window - Casement", "30\" x 60\"", walls2[3], 10, "W6");
        Host("Window - Casement", "30\" x 60\"", walls2[3], 30, "W7");
        Host("Window - Double Hung", "36\" x 72\"", walls2[1], 20, "W8", 2.5);

        // floors and roof
        var outline = new List<Vec2> { new(-0.25, -0.25), new(W + 0.25, -0.25), new(W + 0.25, D + 0.25), new(-0.25, D + 0.25) };
        p.Elements.Add(new Floor { Name = "Slab", LevelId = l1.Id, Boundary = outline, Assembly = "Slab on Grade - 4\" Concrete" });
        // the stair well: over the part of the run with less than 6'-8" of headroom under the floor
        var well = new List<Vec2> { new(17.5, 16 + 11.0 / 12), new(20.5, 16 + 11.0 / 12), new(20.5, 27), new(17.5, 27) };
        p.Elements.Add(new Floor { Name = "Floor", LevelId = l2.Id, Boundary = outline, Assembly = "Floor - Wood Joist, Oak", Holes = { well } });
        p.Elements.Add(new Roof
        {
            Name = "Main Roof", LevelId = roofLevel.Id, Footprint = outline, Shape = RoofShape.Hip, Pitch = 6, Overhang = 1.5,
            Assembly = "Roof - Standing Seam Metal",
        });

        // porch columns and beam
        foreach (double x in new[] { 3.0, 21.0 })
        {
            var c = FamilyInstance.Create(p, "Column - Timber Post", "6x6");
            c.LevelId = l1.Id; c.Location = new Vec3(x, -6, -0.5); c.TopLevelId = l2.Id; c.Params["Top Offset"] = "-1'"; // on the porch slab, 6" below the floor
            p.Elements.Add(c);
        }
        p.Elements.Add(new Beam { Name = "Porch Beam", LevelId = l2.Id, Start = new Vec2(2.5, -6), End = new Vec2(21.5, -6), TopOffset = -1, Width = 5.5 / 12, Depth = 11.25 / 12, Profile = BeamProfile.Glulam, Material = "Wood - Oak", Designation = "5-1/2 x 11-1/4 GL" });
        p.Elements.Add(new Roof { Name = "Porch Roof", LevelId = l2.Id, Footprint = new List<Vec2> { new(2, -7), new(22, -7), new(22, -0.25), new(2, -0.25) }, Shape = RoofShape.Shed, Pitch = 2, Overhang = 0.5, BaseOffset = -1, Assembly = "Roof - Standing Seam Metal" });
        p.Elements.Add(new Floor { Name = "Porch Slab", LevelId = l1.Id, Boundary = new List<Vec2> { new(2, -7), new(22, -7), new(22, -0.25), new(2, -0.25) }, Assembly = "Slab on Grade - 4\" Concrete", Offset = -0.5 });
        // gutters on both roofs, a rain barrel at the front corner and a rain garden it overflows to (LID)
        foreach (var r in p.Elements.OfType<Roof>()) r.Gutters = true;
        p.Elements.Add(new Landscape.RainwaterTank { Name = "Rain Barrel", LevelId = l1.Id, Location = new Vec2(39.5, -1.9), Size = "barrel-55" });
        p.Elements.Add(new Landscape.RainGarden { Name = "Rain Garden", LevelId = l1.Id, Boundary = new List<Vec2> { new(44, -12), new(52, -12), new(53, -6), new(45, -5) } });

        p.Elements.Add(new Stair { Name = "Main Stair", LevelId = l1.Id, Start = new Vec2(20.5, 14.5), Rotation = 90, Width = 3, TopLevelId = l2.Id });

        // rooms
        p.Elements.Add(new Room { Name = "Living / Dining", Mark = "101", LevelId = l1.Id, Height = 9, Boundary = Rect(0.35, 0.35, 23.8, 27.65), FloorFinish = "Wood - White Oak Floor", WallFinish = "Paint - Warm White", CeilingFinish = "Paint - Warm White" });
        p.Elements.Add(new Room { Name = "Kitchen", Mark = "102", LevelId = l1.Id, Height = 9, Boundary = Rect(24.2, 0.35, 39.65, 15.8), FloorFinish = "Tile - Porcelain Grey", WallFinish = "Paint - Sage", CeilingFinish = "Paint - Warm White" });
        p.Elements.Add(new Room { Name = "Bath", Mark = "103", LevelId = l1.Id, Height = 9, Boundary = Rect(24.2, 16.2, 39.65, 27.65), FloorFinish = "Tile - Porcelain Grey", WallFinish = "Tile - White Subway", CeilingFinish = "Paint - Warm White" });
        p.Elements.Add(new Room { Name = "Bedroom", Mark = "201", LevelId = l2.Id, Height = 8, Boundary = Rect(0.35, 0.35, 39.65, 27.65), FloorFinish = "Carpet - Charcoal", WallFinish = "Paint - Warm White", CeilingFinish = "Paint - Warm White" });

        // kitchen: base run against the east wall's interior face (x = 39.65), running south so the
        // cabinets' backs (local +Y) face the wall; uppers above; an island
        var (widths, _) = CaseworkLayout.Fill(15.0 - 0.5);
        foreach (var c in CaseworkLayout.Run(l1.Id, new Vec2(39.65 - 2, 15.4), -90, widths, CabinetKind.Base)) p.Elements.Add(c);
        foreach (var c in CaseworkLayout.Run(l1.Id, new Vec2(39.65 - 1, 15.4), -90, widths, CabinetKind.Wall)) p.Elements.Add(c);
        var island = Cabinet.Standard(CabinetKind.Island, 6);
        island.LevelId = l1.Id; island.Location = new Vec2(31.5, 4.5); island.Rotation = 90; island.Mark = "I1"; island.Doors = 4; island.Drawers = 1;
        p.Elements.Add(island);

        Place(p, l1, "Appliance - Refrigerator", "36\" French Door", new Vec3(26.5, 1.6, 0), 180);
        Place(p, l1, "Furniture - Dining Table", "72\" x 40\"", new Vec3(8, 20, 0), 0);
        for (int i = 0; i < 3; i++)
        {
            Place(p, l1, "Furniture - Dining Chair", "Upholstered Linen", new Vec3(6 + i * 2, 17.6, 0), 180);
            Place(p, l1, "Furniture - Dining Chair", "Upholstered Linen", new Vec3(6 + i * 2, 22.4, 0), 0);
        }
        Place(p, l1, "Furniture - Sofa", "84\" Three Seat", new Vec3(11, 4, 0), 180);
        Place(p, l1, "Furniture - Coffee Table", "48\" x 24\"", new Vec3(11, 8, 0), 0);
        Place(p, l1, "Furniture - Area Rug", "8' x 10'", new Vec3(11, 8, 0), 0);
        Place(p, l1, "Plumbing - Water Closet", "Elongated", new Vec3(37, 25.35, 0), 0);
        Place(p, l1, "Plumbing - Lavatory Wall-Hung", "20\" x 18\"", new Vec3(33, 26.8, 0), 0);
        Place(p, l1, "Plumbing - Bathtub", "60\" x 30\"", new Vec3(29, 26.35, 0), 0);
        Place(p, l2, "Furniture - Bed", "Queen", new Vec3(10, 22.5, 0), 0);
        Place(p, l2, "Furniture - Nightstand", "22\" Two Drawer", new Vec3(5.5, 26.5, 0), 0);
        Place(p, l2, "Furniture - Nightstand", "22\" Two Drawer", new Vec3(14.5, 26.5, 0), 0);
        Place(p, l2, "Furniture - Desk", "60\" x 30\"", new Vec3(34, 3, 0), 180);

        // lighting: downlights on a grid in the living room, pendants over the island and table
        for (int ix = 0; ix < 3; ix++)
            for (int iy = 0; iy < 2; iy++)
                Place(p, l1, "Light - Recessed Downlight", "4\" 900 lm 3000K", new Vec3(4 + ix * 7.5, 4 + iy * 8, 9), 0);
        foreach (double y in new[] { 6.0, 9.0 })
            Place(p, l1, "Light - Pendant", "12\" Dome Brass", new Vec3(30, y, 9), 0);
        Place(p, l1, "Light - Linear Suspended", "4' 4000 lm", new Vec3(8, 20, 9), 0);
        Place(p, l1, "Light - Recessed Downlight", "6\" 1200 lm 3000K", new Vec3(32, 22, 9), 0);
        Place(p, l2, "Light - Pendant", "10\" Globe", new Vec3(20, 14, 8), 0);

        p.Elements.Add(new Ceiling { Name = "Ceiling", LevelId = l1.Id, Height = 9, Boundary = Rect(0.35, 0.35, 39.65, 27.65) });
        Mep.MepSample.AddTo(p);
        return p;
    }

    private static FamilyInstance Place(Project p, Level level, string fam, string type, Vec3 at, double rot)
    {
        var fi = FamilyInstance.Create(p, fam, type);
        fi.LevelId = level.Id; fi.Location = at; fi.Rotation = rot;
        p.Elements.Add(fi);
        return fi;
    }

    private static List<Vec2> Rect(double x0, double y0, double x1, double y1) =>
        new() { new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1) };
}
