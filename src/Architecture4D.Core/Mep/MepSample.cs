using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Mep;

/// <summary>The sample house's systems: the bath plumbed (supplies in the wall, waste under the slab, a vent through the roof), receptacles wired, a furnace with a supply.</summary>
public static class MepSample
{
    public static void AddTo(Project p)
    {
        var l1 = p.Levels.OrderBy(l => l.Elevation).First();
        Guid L = l1.Id;
        var fixtures = p.Elements.OfType<FamilyInstance>().Where(f => f.Category == Category.PlumbingFixtures && f.LevelId == L).ToList();
        if (fixtures.Count == 0) return;
        var cons = fixtures.SelectMany(f => FixtureConnectors.Placed(p, f)).ToList();
        double z0 = p.LevelElevation(L);
        Vec3 Rel(Vec3 q) => new(q.X, q.Y, q.Z - z0);

        // the water heater in the bath's corner
        var wh = new MepDevice { Name = "Water Heater", Mark = "WH-1", LevelId = L, Kind = DeviceKind.WaterHeater, Location = new Vec3(38.6, 18.2, 2.5) };
        p.Elements.Add(wh);
        var whc = wh.Placed(p).ToDictionary(c => c.Connector.Name, c => Rel(c.At));

        // supplies: mains in the north wall's stud cavity, cold 1-1/2" in, hot 4" in; a branch up to each stub-out
        double face = cons.Where(c => c.Connector.System != MepSystem.Sanitary).Select(c => c.At.Y).DefaultIfEmpty(27.6).Max();
        foreach (var (sys, depth, zMain, name, from) in new[] { (MepSystem.DomesticCold, 3.5 / 12, 1.0, "Cold Water Main", "Cold in"), (MepSystem.DomesticHot, 4.75 / 12, 0.75, "Hot Water Main", "Hot out") })
        {
            double y = face + depth;
            var stubs = cons.Where(c => c.Connector.System == sys).Select(c => Rel(c.At)).ToList();
            if (stubs.Count == 0) continue;
            double west = stubs.Min(q => q.X);
            var top = whc[from];
            p.Elements.Add(new MepRun
            {
                Name = name, LevelId = L, System = sys, Material = "PEX", Size = 0.75,
                Points = new() { top, new(top.X, top.Y, 8.4), new(top.X, y, 8.4), new(top.X, y, zMain), new(west, y, zMain) },
            });
            foreach (var s in stubs)
                p.Elements.Add(new MepRun { Name = $"{(sys == MepSystem.DomesticCold ? "Cold" : "Hot")} branch", LevelId = L, System = sys, Material = "PEX", Size = 0.5, Points = new() { s, new(s.X, y, s.Z), new(s.X, y, zMain) } });
        }

        // waste: each fixture down below the slab onto a 3" main falling west to a cleanout; the lavatory's arm in the wall
        var wastes = cons.Where(c => c.Connector.System == MepSystem.Sanitary).OrderByDescending(c => c.At.X).ToList();
        double yMain = face - 1.6;
        double east = wastes.Max(c => c.At.X) + 1.0, westEnd = wastes.Min(c => c.At.X) - 2.5;
        double zEast = -1.2, fall = 0.25 / 12 * (east - westEnd), zWest = zEast - fall;
        double ZAt(double x) => zEast - (east - x) * 0.25 / 12;
        p.Elements.Add(new MepRun { Name = "Building Drain", LevelId = L, System = MepSystem.Sanitary, Material = "PVC DWV", Size = 3, Slope = 0.25, Points = new() { new(east, yMain, zEast), new(westEnd, yMain, zWest) } });
        var co = new MepDevice { Name = "Cleanout", Mark = "CO-1", LevelId = L, Kind = DeviceKind.Cleanout, Location = new Vec3(westEnd, yMain, zWest + 2 / 12.0) };
        p.Elements.Add(co);
        p.Elements.Add(new MepDevice { Name = "Cleanout", Mark = "CO-2", LevelId = L, Kind = DeviceKind.Cleanout, Location = new Vec3(east, yMain, zEast + 2 / 12.0) });
        foreach (var w in wastes)
        {
            var q = Rel(w.At);
            double size = w.Connector.Size;
            if (w.Connector.Out.Z < -0.5)
                p.Elements.Add(new MepRun { Name = "Waste", LevelId = L, System = MepSystem.Sanitary, Material = "PVC DWV", Size = size, Points = new() { q, new(q.X, q.Y, ZAt(q.X) + 0.6), new(q.X, yMain, ZAt(q.X) + 0.6 - Math.Abs(q.Y - yMain) * 0.25 / 12), new(q.X, yMain, ZAt(q.X) + 0.01) } });
            else
            {
                // the trap arm into the wall, down inside it to below the slab, onto the main
                double inWall = face + 1.25 / 12;
                p.Elements.Add(new MepRun { Name = "Lavatory Waste", LevelId = L, System = MepSystem.Sanitary, Material = "PVC DWV", Size = size, Points = new() { q, new(q.X, inWall, q.Z), new(q.X, inWall, -0.6), new(q.X, yMain, -0.6), new(q.X, yMain, ZAt(q.X) + 0.01) } });
                // its vent: up the wall, through the floor above and out the roof
                p.Elements.Add(new MepRun { Name = "Vent", LevelId = L, System = MepSystem.Vent, Material = "PVC DWV", Size = 2, Points = new() { new(q.X, inWall, q.Z), new(q.X, inWall, 24.5) } });
            }
        }

        // receptacles on the bath side of the bath/kitchen partition, chained with 12/2 cable through the studs to the panel
        var part = p.Elements.OfType<Wall>().FirstOrDefault(w => w.LevelId == L && Math.Abs(w.Start.Y - w.End.Y) < 0.01 && Math.Abs(w.Start.Y - 16) < 0.5);
        var spine = p.Elements.OfType<Wall>().FirstOrDefault(w => w.LevelId == L && Math.Abs(w.Start.X - w.End.X) < 0.01 && Math.Abs(w.Start.X - 24) < 0.5);
        if (part != null && spine != null)
        {
            var panel = new MepDevice { Name = "Panel", Mark = "P-1", LevelId = L, Kind = DeviceKind.Panel, HostId = spine.Id, Location = new Vec3(24.4, 4, 5), MainAmps = 200, Spaces = 40 };
            p.Elements.Add(panel);
            var recs = new List<MepDevice>();
            foreach (double x in new[] { 27.0, 33.5 })
            {
                var rd = new MepDevice { Name = "Receptacle", Mark = "", LevelId = L, Kind = DeviceKind.GfciReceptacle, HostId = part.Id, Location = new Vec3(x, 16.4, 3.5), Circuit = "1" };
                recs.Add(rd); p.Elements.Add(rd);
            }
            var pc = panel.Placed(p).First(c => c.Connector.Name == "Branch circuits");
            var r0 = recs[0].Placed(p).First();
            var r1 = recs[1].Placed(p).First();
            var a = Rel(pc.At); var b = Rel(r0.At); var c2 = Rel(r1.At);
            double cy = part.Start.Y + part.CenterOffset(p);
            p.Elements.Add(new MepRun { Name = "Circuit 1 home run", LevelId = L, System = MepSystem.Power, Material = "NM Cable", Size = 12, Points = new() { a, new(a.X, a.Y, 8.3), new(a.X, cy, 8.3), new(b.X, cy, 8.3), new(b.X, cy, b.Z + 0.6), b } });
            p.Elements.Add(new MepRun { Name = "Circuit 1", LevelId = L, System = MepSystem.Power, Material = "NM Cable", Size = 12, Points = new() { b, new(b.X, cy, b.Z + 0.6), new(c2.X, cy, b.Z + 0.6), c2 } });
        }

        // a furnace in the kitchen corner, a supply up and across to a diffuser in the kitchen ceiling
        var furnace = new MepDevice { Name = "Furnace", Mark = "F-1", LevelId = L, Kind = DeviceKind.Furnace, Location = new Vec3(38.5, 2.2, 20 / 12.0) };
        p.Elements.Add(furnace);
        var diff = new MepDevice { Name = "Supply Diffuser", Mark = "SD-1", LevelId = L, Kind = DeviceKind.SupplyDiffuser, Location = new Vec3(31, 8, 8.85) };
        p.Elements.Add(diff);
        var fs = Rel(furnace.Placed(p).First(c => c.Connector.Name == "Supply").At);
        var ds = Rel(diff.Placed(p).First().At);
        p.Elements.Add(new MepRun { Name = "Supply Duct", LevelId = L, System = MepSystem.SupplyAir, Material = "Galvanized Duct", Size = 8, Points = new() { fs, new(fs.X, fs.Y, 8.2), new(fs.X, ds.Y, 8.2), new(ds.X, ds.Y, 8.2), ds } });
    }
}
