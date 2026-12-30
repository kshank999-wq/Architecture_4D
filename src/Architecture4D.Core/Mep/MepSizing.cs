using System.Globalization;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Mep;

/// <summary>One run's size check: the load it carries, the size it has and the size that load needs.</summary>
public sealed record MepSize(Guid RunId, string Run, MepSystem System, double Load, string Unit, double Current, double Required,
                             string CurrentName, string RequiredName, bool Undersized, string Basis);

/// <summary>Fixture units for a plumbing fixture: drainage (DFU), cold and hot water supply (WSFU), and the smallest trap and drain it takes.</summary>
public sealed record FixtureUnits(string Fixture, double Dfu, double Cold, double Hot, double MinDrain);

/// <summary>
/// Sizes the MEP runs from what they serve. Each system is traced from its source - the water heater's hot outlet,
/// the water service, the building drain's outlet, the furnace's supply and return, the gas meter - and every run
/// carries the load of everything beyond it: drainage fixture units for waste, water supply fixture units for cold
/// and hot water, airflow for duct, gas input over the longest length for gas pipe, and the circuit's breaker for
/// cable. The tables are the common code tables given as samples (see <see cref="Source"/>); check the code adopted.
/// </summary>
public static class MepSizing
{
    public const string Source = "Sample tables: drainage fixture units IPC 709.1 and 710.1, vents IPC 906.1, water supply fixture units IPC Table E103.3(2) " +
                                 "with Hunter's demand (flush tanks), duct at 0.10 in. w.c. per 100 ft, gas IFGC Table 402.4(2) (Schedule 40, 0.5 in. w.c. drop), " +
                                 "wire NEC 240.4(D). Check the code adopted.";

    // ---------------------------------------------------------------- tables
    /// <summary>Fixture units by fixture (private dwelling).</summary>
    public static FixtureUnits Units(string family)
    {
        string f = family.ToLowerInvariant();
        if (f.Contains("water closet") || f.Contains("toilet")) return new("Water closet (tank)", 3, 2.2, 0, 3);
        if (f.Contains("lavatory") || f.Contains("vanity")) return new("Lavatory", 1, 0.5, 0.5, 1.25);
        if (f.Contains("bathtub") || f.Contains("tub")) return new("Bathtub", 2, 1.0, 1.0, 1.5);
        if (f.Contains("shower")) return new("Shower", 2, 1.0, 1.0, 2);
        if (f.Contains("dishwasher")) return new("Dishwasher", 2, 0, 1.4, 1.5);
        if (f.Contains("sink")) return new("Kitchen sink", 2, 1.0, 1.0, 1.5);
        if (f.Contains("washer")) return new("Clothes washer", 2, 1.0, 1.0, 2);
        return new(family, 0, 0, 0, 0);
    }

    /// <summary>Horizontal fixture branches: the most DFU a size carries (IPC 710.1(2)).</summary>
    public static readonly (double size, double dfu)[] BranchDfu = { (1.25, 1), (1.5, 3), (2, 6), (2.5, 12), (3, 20), (4, 160), (5, 360), (6, 620) };
    /// <summary>Building drains at 1/4" per foot (IPC 710.1(1)).</summary>
    public static readonly (double size, double dfu)[] DrainDfuQuarter = { (2, 21), (2.5, 24), (3, 42), (4, 216), (5, 480), (6, 840) };
    /// <summary>Building drains at 1/8" per foot.</summary>
    public static readonly (double size, double dfu)[] DrainDfuEighth = { (3, 36), (4, 180), (5, 390), (6, 700) };
    /// <summary>Water supply pipe by fixture units, roughly 8 ft/s at 46-60 psi.</summary>
    public static readonly (double size, double wsfu)[] SupplyWsfu = { (0.5, 4), (0.75, 11), (1, 22), (1.25, 38), (1.5, 60), (2, 130) };
    /// <summary>Hunter's curve for flush tank systems: gallons per minute at a fixture unit count (IPC Table E103.3(3)).</summary>
    public static readonly (double wsfu, double gpm)[] Hunter =
    {
        (1, 3.0), (2, 5.0), (3, 6.5), (4, 8.0), (5, 9.4), (6, 10.7), (7, 11.8), (8, 12.8), (9, 13.7), (10, 14.6), (12, 16.0), (14, 17.0),
        (16, 18.0), (18, 18.8), (20, 19.6), (25, 21.5), (30, 23.3), (35, 24.9), (40, 26.3), (45, 27.7), (50, 29.1), (60, 32.0), (80, 38.0), (100, 43.5),
    };
    /// <summary>Round duct: the most airflow (CFM) a diameter carries at 0.10 in. w.c. per 100 ft.</summary>
    public static readonly (double size, double cfm)[] DuctCfm = { (4, 35), (5, 65), (6, 100), (7, 145), (8, 205), (9, 280), (10, 365), (12, 590), (14, 890), (16, 1270), (18, 1730), (20, 2270) };
    /// <summary>Gas pipe capacity, cubic feet per hour (about MBH), by length (IFGC Table 402.4(2), Schedule 40, 0.5 in. w.c. drop).</summary>
    public static readonly (double length, double[] cfh)[] GasCfh =
    {
        (10, new double[] { 172, 360, 678, 1390, 2090 }), (20, new double[] { 118, 247, 466, 957, 1430 }), (30, new double[] { 95, 199, 374, 768, 1150 }),
        (40, new double[] { 81, 170, 320, 657, 985 }), (50, new double[] { 72, 151, 284, 583, 873 }), (60, new double[] { 65, 137, 257, 528, 791 }),
        (80, new double[] { 56, 117, 220, 452, 677 }), (100, new double[] { 50, 104, 195, 400, 600 }), (150, new double[] { 40, 83, 157, 322, 482 }),
        (200, new double[] { 34, 71, 134, 275, 412 }),
    };
    public static readonly double[] GasSizes = { 0.5, 0.75, 1, 1.25, 1.5 };

    public static double Gpm(double wsfu)
    {
        if (wsfu <= 0) return 0;
        if (wsfu <= Hunter[0].wsfu) return Hunter[0].gpm * wsfu / Hunter[0].wsfu;
        for (int i = 1; i < Hunter.Length; i++)
            if (wsfu <= Hunter[i].wsfu)
            {
                var (a, ga) = Hunter[i - 1]; var (b, gb) = Hunter[i];
                return ga + (gb - ga) * (wsfu - a) / (b - a);
            }
        return Hunter[^1].gpm * Math.Sqrt(wsfu / Hunter[^1].wsfu);
    }

    private static double? Smallest((double size, double cap)[] table, double load) =>
        table.Where(t => t.cap >= load - 1e-9).Select(t => (double?)t.size).FirstOrDefault();

    /// <summary>A rectangular duct's equivalent round diameter (Huebscher): 1.30 (ab)^0.625 / (a+b)^0.25.</summary>
    public static double EquivalentRound(double a, double b) => a <= 0 || b <= 0 ? 0 : 1.30 * Math.Pow(a * b, 0.625) / Math.Pow(a + b, 0.25);

    /// <summary>The wire a breaker needs in copper NM cable (NEC 240.4(D) and 310.16 at 60 °C).</summary>
    public static int WireGauge(int breaker) => breaker switch { <= 15 => 14, <= 20 => 12, <= 30 => 10, <= 40 => 8, <= 55 => 6, <= 70 => 4, <= 85 => 3, <= 95 => 2, _ => 1 };

    // ---------------------------------------------------------------- the network
    private sealed class Terminal
    {
        public required PlacedConnector Connector;
        public required Element Element;
    }

    private sealed class Node
    {
        public required MepRun Run;
        public required List<Vec3> Pts;
        public readonly List<Node> Links = new();
        public readonly List<Terminal> Terminals = new();
        public double Length => Enumerable.Range(1, Pts.Count - 1).Sum(i => Pts[i].DistanceTo(Pts[i - 1]));
    }

    private static double SegDist(Vec3 a, Vec3 b, Vec3 q)
    {
        var ab = b - a; double t = Math.Clamp((q - a).Dot(ab) / Math.Max(ab.Dot(ab), 1e-12), 0, 1);
        return (a + ab * t).DistanceTo(q);
    }

    private static double PathDist(List<Vec3> pts, Vec3 q) => Enumerable.Range(1, pts.Count - 1).Min(i => SegDist(pts[i - 1], pts[i], q));

    private static List<Node> Build(Project p)
    {
        var nodes = p.Elements.OfType<MepRun>().Select(r => new Node { Run = r, Pts = r.ModelPoints(p) }).Where(n => n.Pts.Count >= 2).ToList();
        var byId = p.Elements.ToDictionary(e => e.Id);
        var connectors = MepNetwork.Connectors(p).ToList();
        foreach (var a in nodes)
        {
            foreach (var end in new[] { a.Pts[0], a.Pts[^1] })
            {
                foreach (var b in nodes)
                    if (b != a && b.Run.System == a.Run.System && !a.Links.Contains(b) && PathDist(b.Pts, end) <= Math.Max(MepNetwork.Reach, b.Run.Radius + 1.0 / 12))
                    { a.Links.Add(b); b.Links.Add(a); }
                foreach (var c in connectors)
                    if (c.Connector.System == a.Run.System && c.At.DistanceTo(end) <= MepNetwork.Reach && byId.TryGetValue(c.ElementId, out var el)
                        && !a.Terminals.Any(t => t.Connector.ElementId == c.ElementId && t.Connector.Connector.Name == c.Connector.Name))
                        a.Terminals.Add(new Terminal { Connector = c, Element = el });
            }
        }
        return nodes;
    }

    private static List<List<Node>> Components(List<Node> nodes)
    {
        var seen = new HashSet<Node>();
        var list = new List<List<Node>>();
        foreach (var n in nodes)
        {
            if (!seen.Add(n)) continue;
            var comp = new List<Node> { n };
            for (int i = 0; i < comp.Count; i++)
                foreach (var m in comp[i].Links) if (seen.Add(m)) comp.Add(m);
            list.Add(comp);
        }
        return list;
    }

    /// <summary>Is the connector a source of its system (where the load comes from)?</summary>
    private static bool IsSource(Terminal t) => t.Element is MepDevice d && (d.Kind, t.Connector.Connector.Name) switch
    {
        (DeviceKind.WaterHeater or DeviceKind.TanklessWaterHeater, "Hot out") => true,
        (DeviceKind.Furnace or DeviceKind.AirHandler, "Supply" or "Return") => true,
        (DeviceKind.GasMeter, _) => true,
        (DeviceKind.Panel, _) => true,
        _ => false,
    };

    /// <summary>The load a connector puts on its run.</summary>
    private static double TerminalLoad(Terminal t, MepSystem sys, IReadOnlyDictionary<Guid, double> hotByHeater)
    {
        var name = t.Connector.Connector.Name;
        switch (t.Element)
        {
            case FamilyInstance fi when fi.Category == Category.PlumbingFixtures:
            {
                var u = Units(fi.Family);
                return sys switch { MepSystem.Sanitary => u.Dfu, MepSystem.DomesticCold => u.Cold, MepSystem.DomesticHot => u.Hot, _ => 0 };
            }
            case MepDevice d:
                return (d.Kind, sys) switch
                {
                    (DeviceKind.FloorDrain, MepSystem.Sanitary) => 2,
                    (DeviceKind.HoseBibb, MepSystem.DomesticCold) => 2.5,
                    (DeviceKind.WaterHeater or DeviceKind.TanklessWaterHeater, MepSystem.DomesticCold) when name == "Cold in" => hotByHeater.GetValueOrDefault(d.Id),
                    (DeviceKind.SupplyDiffuser, MepSystem.SupplyAir) or (DeviceKind.ReturnGrille, MepSystem.ReturnAir) => d.Airflow,
                    (DeviceKind.Furnace or DeviceKind.WaterHeater or DeviceKind.TanklessWaterHeater, MepSystem.Gas) => d.Gas,
                    _ => 0,
                };
        }
        return 0;
    }

    private static string Unit(MepSystem s) => s switch
    {
        MepSystem.Sanitary => "DFU", MepSystem.DomesticCold or MepSystem.DomesticHot or MepSystem.HotReturn => "WSFU",
        MepSystem.SupplyAir or MepSystem.ReturnAir or MepSystem.ExhaustAir or MepSystem.OutsideAir => "CFM",
        MepSystem.Gas => "MBH", MepSystem.Power or MepSystem.Lighting => "A", _ => "",
    };

    /// <summary>Every run checked: its load and the size it needs, undersized ones first.</summary>
    public static List<MepSize> Check(Document doc)
    {
        var p = doc.Project;
        var nodes = Build(p);
        var result = new List<MepSize>();
        var hotByHeater = new Dictionary<Guid, double>();
        var requiredBy = new Dictionary<Guid, double>();
        // hot water first, so a water heater's cold inlet carries what its hot side serves
        var order = new[] { MepSystem.DomesticHot, MepSystem.HotReturn, MepSystem.DomesticCold, MepSystem.Sanitary, MepSystem.SupplyAir, MepSystem.ReturnAir, MepSystem.ExhaustAir, MepSystem.OutsideAir, MepSystem.Gas, MepSystem.Storm };
        var comps = Components(nodes);
        foreach (var sys in order)
            foreach (var comp in comps.Where(c => c[0].Run.System == sys))
                SizeComponent(p, comp, sys, hotByHeater, requiredBy, result);
        // vents: half the drain they serve, never under 1-1/4"
        foreach (var comp in comps.Where(c => c[0].Run.System == MepSystem.Vent))
        {
            double drain = 0;
            foreach (var n in comp)
                foreach (var end in new[] { n.Pts[0], n.Pts[^1] })
                    foreach (var s in nodes.Where(m => m.Run.System == MepSystem.Sanitary && PathDist(m.Pts, end) <= Math.Max(MepNetwork.Reach, m.Run.Radius + 1.0 / 12)))
                        drain = Math.Max(drain, requiredBy.GetValueOrDefault(s.Run.Id, s.Run.Size));
            double need = Math.Max(1.25, drain / 2);
            foreach (var n in comp)
                result.Add(Row(n.Run, drain, "in. drain", need, drain > 0 ? $"vent: half the {MepCatalog.SizeName(drain, MepKind.Pipe)} drain it serves, at least 1-1/4\"" : "vent: no drain found; at least 1-1/4\""));
        }
        // cable: the wire the circuit's breaker needs
        foreach (var (run, breaker, circuits) in Electrical.CableCircuits(doc))
        {
            int gauge = WireGauge(breaker);
            bool under = run.Size > gauge + 1e-9;   // a bigger gauge number is a thinner wire
            result.Add(new MepSize(run.Id, run.Name, run.System, breaker, "A", run.Size, gauge, MepCatalog.SizeName(run.Size, MepKind.Cable), MepCatalog.SizeName(gauge, MepKind.Cable),
                under, $"circuit {circuits} on a {breaker} A breaker"));
        }
        return result.OrderByDescending(r => r.Undersized).ThenBy(r => r.System).ThenBy(r => r.Run).ToList();
    }

    private static MepSize Row(MepRun r, double load, string unit, double need, string basis)
    {
        var spec = r.Spec;
        double have = r.Rectangular ? EquivalentRound(r.DuctWidth, r.DuctHeight) : r.Size;
        double snapped = spec.Sizes.Where(s => s >= need - 1e-9).DefaultIfEmpty(spec.Sizes.Max()).Min();
        string name;
        if (r.Rectangular)
        {
            double h = r.DuctHeight;
            double w = 4; while (EquivalentRound(w, h) < need - 1e-9 && w < 60) w += 2;
            name = $"{w:0}x{h:0} (≈{need:0.#}\" round)";
            snapped = need;
        }
        else name = MepCatalog.SizeName(snapped, spec.Kind) + (need > spec.Sizes.Max() + 1e-9 ? $" - needs {MepCatalog.SizeName(need, spec.Kind)}, beyond {spec.Name}'s largest" : "");
        string cur = r.Rectangular ? $"{r.DuctWidth:0}x{r.DuctHeight:0}" : MepCatalog.SizeName(r.Size, spec.Kind);
        return new MepSize(r.Id, r.Name, r.System, load, unit, have, snapped, cur, name, have < need - 0.05, basis);
    }

    private static void SizeComponent(Project p, List<Node> comp, MepSystem sys, Dictionary<Guid, double> hotByHeater, Dictionary<Guid, double> requiredBy, List<MepSize> result)
    {
        // the root: a source connector, else an open end (the service), else the system's own fallback
        Node? root = comp.FirstOrDefault(n => n.Terminals.Any(IsSource));
        string rootNote = "";
        if (root == null)
        {
            bool Open(Node n, Vec3 end) => !n.Terminals.Any(t => t.Connector.At.DistanceTo(end) <= MepNetwork.Reach)
                                           && !n.Links.Any(m => PathDist(m.Pts, end) <= Math.Max(MepNetwork.Reach, m.Run.Radius + 1.0 / 12));
            var ends = comp.SelectMany(n => new[] { (n, e: n.Pts[0]), (n, e: n.Pts[^1]) }).ToList();
            if (sys is MepSystem.Sanitary or MepSystem.Storm)
            {
                // the building drain's outlet: the lowest end that is open or on a cleanout
                var outlet = ends.Where(x => Open(x.n, x.e) || x.n.Terminals.Any(t => t.Element is MepDevice { Kind: DeviceKind.Cleanout } && t.Connector.At.DistanceTo(x.e) <= MepNetwork.Reach))
                                 .OrderBy(x => x.e.Z).Select(x => x.n).FirstOrDefault();
                root = outlet ?? ends.OrderBy(x => x.e.Z).First().n;
            }
            else
            {
                root = ends.Where(x => Open(x.n, x.e)).Select(x => x.n).FirstOrDefault();
                if (root != null && sys == MepSystem.DomesticCold) rootNote = "fed from the open end (the water service)";
                if (root == null && sys == MepSystem.DomesticCold)
                {
                    root = comp.FirstOrDefault(n => n.Terminals.Any(t => t.Element is MepDevice { Kind: DeviceKind.WaterHeater or DeviceKind.TanklessWaterHeater }));
                    if (root != null) rootNote = "no water service drawn: sized as if fed at the water heater, carrying its load too";
                }
            }
        }
        // a tree from the root: each run's children are the runs further from the source
        var parent = new Dictionary<Node, Node?>();
        var bfs = new List<Node>();
        if (root != null) { parent[root] = null; bfs.Add(root); }
        for (int i = 0; i < bfs.Count; i++)
            foreach (var m in bfs[i].Links) if (!parent.ContainsKey(m)) { parent[m] = bfs[i]; bfs.Add(m); }
        bool exhaust = sys is MepSystem.ExhaustAir or MepSystem.OutsideAir;
        var load = new Dictionary<Node, double>();
        double Own(Node n) => n.Terminals.Where(t => !IsSource(t) || exhaust).Sum(t => exhaust ? (t.Element is MepDevice d ? d.Airflow : 0) : TerminalLoad(t, sys, hotByHeater));
        if (root == null || exhaust)
        {
            double all = comp.Sum(Own);
            foreach (var n in comp) load[n] = all;
        }
        else
        {
            for (int i = bfs.Count - 1; i >= 0; i--)
            {
                var n = bfs[i];
                load[n] = Own(n) + bfs.Where(m => parent[m] == n).Sum(m => load[m]);
            }
            foreach (var n in comp.Where(n => !load.ContainsKey(n))) load[n] = Own(n);
        }
        // record what each water heater's hot side serves
        if (sys == MepSystem.DomesticHot && root != null)
            foreach (var t in root.Terminals.Where(IsSource)) hotByHeater[t.Element.Id] = hotByHeater.GetValueOrDefault(t.Element.Id) + load[root];
        // gas: the longest length from the meter to the farthest appliance
        double longest = 0;
        if (sys == MepSystem.Gas && root != null)
        {
            var dist = new Dictionary<Node, double>();
            foreach (var n in bfs) dist[n] = (parent[n] is { } pn ? dist[pn] : 0) + n.Length;
            longest = dist.Values.DefaultIfEmpty(0).Max();
        }
        // the size each load needs; drainage and supply never get smaller toward the source
        var need = new Dictionary<Node, (double size, string basis)>();
        var walk = root == null ? comp : bfs.Concat(comp.Where(n => !parent.ContainsKey(n))).ToList();
        for (int i = walk.Count - 1; i >= 0; i--)
        {
            var n = walk[i]; var r = n.Run; double L = load[n];
            double size; string basis;
            switch (sys)
            {
                case MepSystem.Sanitary or MepSystem.Storm:
                {
                    bool drain = n == root;
                    var table = drain ? (r.Slope >= 0.25 - 1e-9 ? DrainDfuQuarter : DrainDfuEighth) : BranchDfu;
                    size = Smallest(table, L) ?? table[^1].size;
                    double minTrap = n.Terminals.Select(t => t.Element is FamilyInstance fi ? Units(fi.Family).MinDrain : 0).DefaultIfEmpty(0).Max();
                    size = Math.Max(size, minTrap);
                    basis = drain ? $"building drain at {(r.Slope >= 0.25 - 1e-9 ? "1/4" : "1/8")}\"/ft: {L:0.#} DFU" : $"horizontal branch: {L:0.#} DFU";
                    if (minTrap >= 3) basis += "; a water closet needs 3\"";
                    break;
                }
                case MepSystem.DomesticCold or MepSystem.DomesticHot or MepSystem.HotReturn:
                    size = Smallest(SupplyWsfu, L) ?? SupplyWsfu[^1].size;
                    basis = $"{L:0.#} WSFU, {Gpm(L):0.#} gpm";
                    break;
                case MepSystem.Gas:
                {
                    var row = GasCfh.FirstOrDefault(g => g.length >= longest - 1e-9);
                    if (row.cfh == null) row = GasCfh[^1];
                    int k = Array.FindIndex(row.cfh, c => c >= L - 1e-9);
                    size = k >= 0 ? GasSizes[k] : GasSizes[^1];
                    basis = $"{L:0} MBH over the longest run, {longest:0} ft (table column {row.length:0} ft)";
                    break;
                }
                default:
                    size = Smallest(DuctCfm, L) ?? DuctCfm[^1].size;
                    basis = $"{L:0} CFM at 0.10 in. w.c./100 ft";
                    break;
            }
            if (sys is not (MepSystem.SupplyAir or MepSystem.ReturnAir or MepSystem.ExhaustAir or MepSystem.OutsideAir))
                foreach (var child in walk.Where(m => parent.TryGetValue(m, out var pm) && pm == n && need.ContainsKey(m))) size = Math.Max(size, need[child].size);
            // a supply never smaller than the stub-outs it feeds
            if (sys is MepSystem.DomesticCold or MepSystem.DomesticHot)
                size = Math.Max(size, n.Terminals.Where(t => !IsSource(t)).Select(t => t.Connector.Connector.Size).DefaultIfEmpty(0).Max());
            if (root == null) basis += "; no source found, so it carries its whole system";
            else if (n == root && rootNote.Length > 0) basis += "; " + rootNote;
            need[n] = (size, basis);
        }
        foreach (var n in comp)
        {
            var (size, basis) = need[n];
            var row = Row(n.Run, load[n], Unit(sys), size, basis);
            requiredBy[n.Run.Id] = n.Run.Rectangular ? size : row.Required;
            result.Add(row);
        }
    }

    /// <summary>Resizes each undersized run to the size it needs, in one undo step. Returns how many changed.</summary>
    public static int Apply(Document doc, string label = "size MEP runs")
    {
        var under = Check(doc).Where(r => r.Undersized).ToList();
        if (under.Count == 0) return 0;
        doc.Edit(label, p =>
        {
            foreach (var u in under)
            {
                if (p.Find<MepRun>(u.RunId) is not { } r) continue;
                if (r.Rectangular)
                {
                    double w = 4; while (EquivalentRound(w, r.DuctHeight) < u.Required - 1e-9 && w < 60) w += 2;
                    r.DuctWidth = w;
                }
                else r.Size = u.Required;
            }
        });
        return under.Count;
    }

    public static string Format(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}
