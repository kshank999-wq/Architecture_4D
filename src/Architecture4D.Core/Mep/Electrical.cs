using System.Globalization;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Mep;

/// <summary>An electrical load: a device, a piece of equipment or a light fixture, with the circuit it is on.</summary>
public sealed record ElecLoad(Guid Id, string Name, string Kind, double VA, int Volts, string Panel, string Circuit, int Breaker, Guid LevelId, Vec2 At, bool Hvac, bool General);

/// <summary>A branch circuit: its breaker spaces (two for 240 V), what is on it, its load, breaker and wire.</summary>
public sealed record BranchCircuit(string Panel, int Number, int[] Poles, string Description, double VA, int Breaker, int Wire, List<ElecLoad> Loads, List<string> Warnings)
{
    public string Name => string.Join(",", Poles);
    public int Volts => Poles.Length > 1 ? 240 : 120;
}

/// <summary>A panel's schedule: its circuits space by space, the load on each phase, the connected and demand loads and the service they need.</summary>
public sealed record PanelSchedule(Guid? PanelId, string Name, int MainAmps, int Spaces, List<BranchCircuit> Circuits, double PhaseA, double PhaseB,
                                   double Connected, double Demand, double ServiceAmps, List<string> Notes)
{
    /// <summary>The circuit in a space, and whether that space is its first pole.</summary>
    public (BranchCircuit? circuit, bool first) At(int space)
    {
        var c = Circuits.FirstOrDefault(x => x.Poles.Contains(space));
        return (c, c != null && c.Poles[0] == space);
    }

    /// <summary>A/B: spaces 1-2 are on phase A, 3-4 on B, and so on.</summary>
    public static char Phase(int space) => ((space - 1) / 2) % 2 == 0 ? 'A' : 'B';
}

/// <summary>
/// Circuits and panels. Every device, piece of equipment and light fixture has a load (receptacle outlets 180 VA
/// each, equipment by its kind, fixtures by their watts) and a breaker it is on. AUTOCIRCUIT puts what has none on
/// circuits - equipment on its own, GFCI receptacles four to a 20 A circuit, other receptacles eight to a 20 A
/// circuit, lighting and fans up to 1,440 VA on 15 A - and the panel schedule lists them space by space, phase by
/// phase, with the dwelling demand load (NEC 220.82, the optional method) against the main breaker.
/// Rules and figures are common practice given as samples: check the code adopted.
/// </summary>
public static class Electrical
{
    public const string Source = "Sample figures: receptacles 180 VA (NEC 220.14(I)), 80% continuous loading, wire NEC 240.4(D), dwelling demand NEC 220.82. Check the code adopted.";
    public static readonly int[] Breakers = { 15, 20, 25, 30, 35, 40, 45, 50, 60, 70, 80, 90, 100, 110, 125, 150, 175, 200 };

    public static List<MepDevice> Panels(Project p) => p.Elements.OfType<MepDevice>().Where(d => d.Kind == DeviceKind.Panel).OrderBy(d => d.Mark, StringComparer.OrdinalIgnoreCase).ToList();

    private static string PanelName(MepDevice d) => string.IsNullOrWhiteSpace(d.Mark) ? d.Name : d.Mark;

    /// <summary>The panel a load's panel mark names: the named one, else the first.</summary>
    public static MepDevice? PanelFor(Project p, string mark)
    {
        var panels = Panels(p);
        return panels.FirstOrDefault(x => !string.IsNullOrWhiteSpace(mark) && ((x.Mark ?? "").Equals(mark, StringComparison.OrdinalIgnoreCase) || x.Name.Equals(mark, StringComparison.OrdinalIgnoreCase))) ?? panels.FirstOrDefault();
    }

    public static double FixtureWatts(Project p, FamilyInstance fi)
    {
        var fam = p.Library.Find(fi.Family);
        if (fam == null) return 0;
        try { return fam.Resolve(fi.TypeName, fi.Params).Num("Watts", 0); } catch { return 0; }
    }

    /// <summary>Every load in the project.</summary>
    public static List<ElecLoad> Loads(Project p)
    {
        var list = new List<ElecLoad>();
        foreach (var d in p.Elements.OfType<MepDevice>().Where(d => d.Kind != DeviceKind.Panel && d.Load > 0))
        {
            bool hvac = d.Kind is DeviceKind.Furnace or DeviceKind.AirHandler or DeviceKind.Condenser;
            bool general = d.Kind is DeviceKind.Receptacle or DeviceKind.GfciReceptacle;
            list.Add(new ElecLoad(d.Id, string.IsNullOrWhiteSpace(d.Mark) ? d.Name : $"{d.Name} {d.Mark}", d.Kind.ToString(), d.Load, d.Voltage, d.Panel, d.Circuit, d.Breaker, d.LevelId, d.Location.XY, hvac, general));
        }
        foreach (var fi in p.Elements.OfType<FamilyInstance>().Where(f => f.Category == Category.LightingFixtures))
        {
            double w = FixtureWatts(p, fi);
            if (w <= 0) continue;
            list.Add(new ElecLoad(fi.Id, string.IsNullOrWhiteSpace(fi.Mark) ? fi.Family : $"{fi.Family} {fi.Mark}", "Lighting", w, 120, fi.Panel, fi.Circuit, 0, fi.LevelId, fi.Location.XY, false, true));
        }
        return list;
    }

    /// <summary>"3,5", "3-5" or "3" (with 240 V: 3 and 5) as its breaker spaces.</summary>
    public static int[] Poles(string circuit, int volts)
    {
        var parts = circuit.Split(new[] { ',', '-', '/', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                           .Select(s => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0).Where(n => n > 0).ToArray();
        if (parts.Length == 0) return Array.Empty<int>();
        if (parts.Length == 1 && volts == 240) return new[] { parts[0], parts[0] + 2 };
        return parts;
    }

    public static int NextBreaker(double amps) => Breakers.FirstOrDefault(b => b >= amps - 1e-9, Breakers[^1]);

    private static string RoomOf(Project p, Guid level, Vec2 at) =>
        p.Elements.OfType<Room>().FirstOrDefault(r => r.LevelId == level && r.Boundary.Count >= 3 && Polygon.Contains(r.Boundary, at))?.Name ?? "";

    private static string Plural(string kind, int n) => kind switch
    {
        "Receptacle" => n == 1 ? "Receptacle" : "Receptacles",
        "GfciReceptacle" => n == 1 ? "GFCI receptacle" : "GFCI receptacles",
        "Lighting" => "Lighting",
        "ExhaustFan" => n == 1 ? "Exhaust fan" : "Exhaust fans",
        "AirHandler" => "Air handler",
        "TanklessWaterHeater" => "Tankless water heater",
        _ => kind,
    };

    /// <summary>The circuits on every panel (and loads not on one, under the panel name "").</summary>
    public static List<BranchCircuit> Circuits(Project p)
    {
        var result = new List<BranchCircuit>();
        foreach (var grp in Loads(p).Where(l => l.Circuit.Trim().Length > 0).GroupBy(l => (panel: PanelFor(p, l.Panel) is { } pn ? PanelName(pn) : "", first: Poles(l.Circuit, l.Volts).FirstOrDefault())))
        {
            var loads = grp.ToList();
            var poles = loads.Select(l => Poles(l.Circuit, l.Volts)).OrderByDescending(x => x.Length).First();
            if (poles.Length == 0) continue;
            double va = loads.Sum(l => l.VA);
            int volts = poles.Length > 1 ? 240 : 120;
            int breaker = loads.Select(l => l.Breaker).DefaultIfEmpty(0).Max();
            if (breaker == 0)
                breaker = volts == 240 ? NextBreaker(Math.Max(15, va / 240 * 1.25))
                        // receptacle circuits are 20 A (a bigger breaker would not protect the receptacles); lighting 15 A, or 20 A when it needs it
                        : loads.Any(l => l.Kind is "Receptacle" or "GfciReceptacle") ? 20
                        : loads.All(l => l.Kind is "Lighting" or "ExhaustFan") ? (va <= 1440 ? 15 : 20)
                        : Math.Max(15, NextBreaker(va / 120 / 0.8));
            var warnings = new List<string>();
            if (va > 0.8 * breaker * volts + 1e-6) warnings.Add($"{va:0} VA is over 80% of a {breaker} A breaker ({0.8 * breaker * volts:0} VA)");
            if (loads.Any(l => l.Volts == 240) && poles.Length == 1) warnings.Add("a 240 V load on a single-pole breaker");
            string room = loads.Select(l => RoomOf(p, l.LevelId, l.At)).Where(r => r.Length > 0).GroupBy(r => r).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault() ?? "";
            string what = string.Join(", ", loads.GroupBy(l => l.Kind).Select(g => Plural(g.Key, g.Count()) + (g.Count() > 1 && g.Key != "Lighting" ? $" ({g.Count()})" : g.Key == "Lighting" ? $" ({g.Count()})" : "")));
            result.Add(new BranchCircuit(grp.Key.panel, poles[0], poles, room.Length > 0 ? $"{what} - {room}" : what, va, breaker, MepSizing.WireGauge(breaker), loads, warnings));
        }
        return result.OrderBy(c => c.Panel).ThenBy(c => c.Number).ToList();
    }

    /// <summary>Each panel's schedule; a project with loads but no panel gets one schedule named "(no panel)".</summary>
    public static List<PanelSchedule> Schedules(Document doc)
    {
        var p = doc.Project;
        var circuits = Circuits(p);
        var loads = Loads(p);
        var list = new List<PanelSchedule>();
        var panels = Panels(p);
        foreach (var panel in panels.Cast<MepDevice?>().DefaultIfEmpty(null))
        {
            string name = panel != null ? PanelName(panel) : "";
            var mine = circuits.Where(c => c.Panel == name).ToList();
            int spaces = Math.Max(panel?.Spaces ?? 40, mine.SelectMany(c => c.Poles).DefaultIfEmpty(0).Max());
            double a = 0, b = 0;
            foreach (var c in mine)
                foreach (var pole in c.Poles)
                    if (PanelSchedule.Phase(pole) == 'A') a += c.VA / c.Poles.Length; else b += c.VA / c.Poles.Length;
            var notes = new List<string>();
            // which loads count toward this panel's demand: those circuited to it, or every load when it is the only panel
            var served = loads.Where(l => (PanelFor(p, l.Panel) is { } pn ? PanelName(pn) : "") == name).ToList();
            var (demand, steps) = DemandLoad(doc, served, panels.Count <= 1);
            notes.AddRange(steps);
            double amps = demand / 240;
            int main = panel?.MainAmps ?? 0;
            if (panel != null) notes.Add(amps <= main ? $"Service: {amps:0} A of demand on a {main} A main - within it" : $"Service: {amps:0} A of demand is over the {main} A main");
            if (mine.SelectMany(c => c.Poles).GroupBy(x => x).Any(g => g.Count() > 1))
                notes.Add("Two circuits share a breaker space: " + string.Join(", ", mine.SelectMany(c => c.Poles).GroupBy(x => x).Where(g => g.Count() > 1).Select(g => g.Key)));
            if (mine.SelectMany(c => c.Poles).Any(x => x > (panel?.Spaces ?? 40))) notes.Add($"More circuits than the panel's {panel?.Spaces ?? 40} spaces");
            int unassigned = loads.Count(l => l.Circuit.Trim().Length == 0);
            if (unassigned > 0 && panel == panels.FirstOrDefault()) notes.Add($"{unassigned} loads are not on a circuit yet - AUTOCIRCUIT puts them on circuits");
            foreach (var c in mine.Where(c => c.Warnings.Count > 0)) notes.Add($"Circuit {c.Name}: {string.Join("; ", c.Warnings)}");
            if (panel == null && loads.Count == 0) continue;
            list.Add(new PanelSchedule(panel?.Id, panel != null ? name : "(no panel)", main, spaces, mine, a, b, mine.Sum(c => c.VA), demand, amps, notes));
        }
        return list;
    }

    /// <summary>
    /// The dwelling demand load by the optional method (NEC 220.82): 3 VA per square foot of floor, 1,500 VA for each
    /// of two small-appliance circuits and the laundry, and the fixed appliances' nameplates, the first 10 kVA at 100%
    /// and the rest at 40%; plus the larger of heating and cooling at 100%.
    /// </summary>
    public static (double va, List<string> steps) DemandLoad(Document doc, List<ElecLoad> loads, bool wholeHouse)
    {
        var steps = new List<string>();
        double area = 0;
        if (wholeHouse)
        {
            area = doc.All().Where(x => x.element is Room).Sum(x => x.geometry.Quantities.GetValueOrDefault("Area"));
            if (area <= 0) area = doc.All().Where(x => x.element is Floor).Sum(x => x.geometry.Quantities.GetValueOrDefault("Area"));
        }
        double general = area * 3 + (wholeHouse ? 3 * 1500 : 0);
        double fixedApp = loads.Where(l => !l.Hvac && !l.General).Sum(l => l.VA);
        if (!wholeHouse) general += loads.Where(l => l.General).Sum(l => l.VA);
        double other = general + fixedApp;
        double otherDemand = Math.Min(other, 10000) + Math.Max(0, other - 10000) * 0.4;
        double cooling = loads.Where(l => l.Kind is "Condenser" or "AirHandler" or "Furnace").Sum(l => l.VA);
        double heating = loads.Where(l => l.Kind is "Furnace" or "AirHandler").Sum(l => l.VA);
        double hvac = Math.Max(cooling, heating);
        if (wholeHouse) steps.Add($"General: {area:0} SF x 3 VA = {area * 3:0} VA, small-appliance and laundry circuits 4,500 VA");
        steps.Add($"Fixed appliances {fixedApp:0} VA; {other:0} VA in all, first 10 kVA at 100% and the rest at 40% = {otherDemand:0} VA");
        steps.Add($"Heating or cooling, the larger, at 100%: {hvac:0} VA");
        double total = otherDemand + hvac;
        steps.Add($"Demand load {total:0} VA = {total / 240:0} A at 240 V (NEC 220.82, sample)");
        return (total, steps);
    }

    /// <summary>
    /// Puts every load not yet on a circuit onto one, on its panel's next free spaces: equipment on its own breaker
    /// (240 V two-pole when it is a 240 V load), GFCI receptacles four to a 20 A circuit, other receptacles eight to a
    /// 20 A circuit, lighting and fans up to 1,440 VA on a 15 A circuit, grouped by level and room. One undo step.
    /// </summary>
    public static int AutoCircuit(Document doc)
    {
        var p = doc.Project;
        var panel = Panels(p).FirstOrDefault();
        var loads = Loads(p).Where(l => l.Circuit.Trim().Length == 0).ToList();
        if (loads.Count == 0) return 0;
        string panelName = panel != null ? PanelName(panel) : "";
        var used = new HashSet<int>(Circuits(p).Where(c => c.Panel == panelName).SelectMany(c => c.Poles));
        int spaces = panel?.Spaces ?? 40;
        int Next(int poles)
        {
            for (int n = 1; n < 400; n++)
            {
                if (used.Contains(n) || (poles == 2 && used.Contains(n + 2))) continue;
                used.Add(n); if (poles == 2) used.Add(n + 2);
                return n;
            }
            return 0;
        }
        var assign = new Dictionary<Guid, string>();
        string Key(ElecLoad l) => $"{p.Levels.FirstOrDefault(v => v.Id == l.LevelId)?.Elevation:0000.00}|{RoomOf(p, l.LevelId, l.At)}";
        IEnumerable<ElecLoad> Ordered(IEnumerable<ElecLoad> x) => x.OrderBy(Key).ThenBy(l => Math.Round(l.At.Y, 1)).ThenBy(l => l.At.X);
        // equipment on its own breaker
        foreach (var l in Ordered(loads.Where(l => l.Kind is "Furnace" or "AirHandler" or "Condenser" or "TanklessWaterHeater" or "WaterHeater")))
        {
            int n = Next(l.Volts == 240 ? 2 : 1);
            assign[l.Id] = l.Volts == 240 ? $"{n},{n + 2}" : $"{n}";
        }
        void Groups(IEnumerable<ElecLoad> set, Func<List<ElecLoad>, ElecLoad, bool> fits)
        {
            var group = new List<ElecLoad>();
            void Flush() { if (group.Count == 0) return; int n = Next(1); foreach (var g in group) assign[g.Id] = $"{n}"; group.Clear(); }
            string? key = null;
            foreach (var l in Ordered(set))
            {
                string k = Key(l).Split('|')[0];
                if (group.Count > 0 && (k != key || !fits(group, l))) Flush();
                key = k; group.Add(l);
            }
            Flush();
        }
        Groups(loads.Where(l => l.Kind == "GfciReceptacle"), (g, _) => g.Count < 4);
        Groups(loads.Where(l => l.Kind == "Receptacle"), (g, _) => g.Count < 8);
        Groups(loads.Where(l => l.Kind is "Lighting" or "ExhaustFan"), (g, l) => g.Sum(x => x.VA) + l.VA <= 1440);
        foreach (var l in loads.Where(l => !assign.ContainsKey(l.Id))) assign[l.Id] = $"{Next(l.Volts == 240 ? 2 : 1)}";
        if (assign.Values.Any(a => Poles(a, 120).Any(x => x > spaces))) { /* listed in the panel schedule's notes */ }
        string mark = panel?.Mark ?? "";
        doc.Edit("put loads on circuits", q =>
        {
            foreach (var (id, c) in assign)
                switch (q.Elements.FirstOrDefault(e => e.Id == id))
                {
                    case MepDevice d: d.Circuit = c; if (d.Panel.Length == 0) d.Panel = mark; break;
                    case FamilyInstance fi: fi.Circuit = c; if (fi.Panel.Length == 0) fi.Panel = mark; break;
                }
        });
        return assign.Count;
    }

    /// <summary>Each cable or conduit run with the breaker of the circuits its devices are on: what its wire must carry.</summary>
    public static IEnumerable<(MepRun run, int breaker, string circuits)> CableCircuits(Document doc)
    {
        var p = doc.Project;
        var runs = p.Elements.OfType<MepRun>().Where(r => r.System is MepSystem.Power or MepSystem.Lighting && r.Spec.Kind == MepKind.Cable).ToList();
        if (runs.Count == 0) yield break;
        var pts = runs.ToDictionary(r => r.Id, r => r.ModelPoints(p));
        var devices = p.Elements.OfType<MepDevice>().Where(d => d.Kind != DeviceKind.Panel).ToList();
        var placed = devices.SelectMany(d => d.Placed(p).Select(c => (d, c))).ToList();
        var circuits = Circuits(p);
        // cable runs that touch form one circuit's wiring
        var groupOf = new Dictionary<Guid, int>();
        int g = 0;
        foreach (var r in runs)
        {
            if (groupOf.ContainsKey(r.Id)) continue;
            var stack = new Stack<MepRun>(); stack.Push(r); groupOf[r.Id] = g;
            while (stack.Count > 0)
            {
                var a = stack.Pop();
                foreach (var b in runs.Where(b => !groupOf.ContainsKey(b.Id)))
                {
                    var pa = pts[a.Id]; var pb = pts[b.Id];
                    bool touch = new[] { pa[0], pa[^1] }.Any(e => pb.Any(q => q.DistanceTo(e) <= MepNetwork.Reach)) || new[] { pb[0], pb[^1] }.Any(e => pa.Any(q => q.DistanceTo(e) <= MepNetwork.Reach));
                    if (touch) { groupOf[b.Id] = g; stack.Push(b); }
                }
            }
            g++;
        }
        foreach (var grp in runs.GroupBy(r => groupOf[r.Id]))
        {
            var on = new HashSet<string>();
            int breaker = 0;
            foreach (var r in grp)
                foreach (var end in new[] { pts[r.Id][0], pts[r.Id][^1] })
                    foreach (var (d, c) in placed.Where(x => x.c.At.DistanceTo(end) <= MepNetwork.Reach && x.d.Circuit.Trim().Length > 0))
                    {
                        var poles = Poles(d.Circuit, d.Voltage);
                        var bc = circuits.FirstOrDefault(x => poles.Length > 0 && x.Poles.SequenceEqual(poles));
                        on.Add(d.Circuit);
                        breaker = Math.Max(breaker, d.Breaker > 0 ? d.Breaker : bc?.Breaker ?? 20);
                    }
            if (breaker == 0) continue;
            foreach (var r in grp) yield return (r, breaker, string.Join(", ", on.OrderBy(x => x)));
        }
    }
}
