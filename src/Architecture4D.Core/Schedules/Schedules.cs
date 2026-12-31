using System.Globalization;
using System.Text;
using Architecture4D.Core.Model;
using Architecture4D.Core.Units;

namespace Architecture4D.Core.Schedules;

/// <summary>A live schedule: rows regenerated from the model every time it is read (SCH-01).</summary>
public sealed class Schedule
{
    public string Title { get; init; } = "";
    public List<string> Columns { get; } = new();
    public List<List<string>> Rows { get; } = new();
    /// <summary>The element behind each row, so a row can select or edit it (SCH-02).</summary>
    public List<Guid?> RowElements { get; } = new();
    public List<string> Totals { get; } = new();

    public string ToCsv()
    {
        static string Q(string s) => s.IndexOfAny(new[] { ',', '"', '\n' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", Columns.Select(Q)));
        foreach (var r in Rows) sb.AppendLine(string.Join(",", r.Select(Q)));
        if (Totals.Count > 0) sb.AppendLine(string.Join(",", Totals.Select(Q)));
        return sb.ToString();
    }

    public override string ToString()
    {
        var all = new List<List<string>> { Columns };
        all.AddRange(Rows);
        if (Totals.Count > 0) all.Add(Totals);
        var widths = Columns.Select((_, i) => all.Max(r => i < r.Count ? r[i].Length : 0)).ToArray();
        var sb = new StringBuilder(Title).AppendLine();
        foreach (var r in all) sb.AppendLine(string.Join("  ", r.Select((c, i) => c.PadRight(widths[i]))));
        return sb.ToString();
    }
}

/// <summary>The standard schedules. Each reads only regenerated geometry and resolved parameters.</summary>
public static class Schedules
{
    private static string L(double ft, Project p) => Length.Format(ft, p.Units);
    private static string N(double v, string fmt = "0.##") => v.ToString(fmt, CultureInfo.InvariantCulture);

    private static string Param(Document doc, FamilyInstance fi, string name)
    {
        var fam = doc.Project.Library.Find(fi.Family);
        if (fam == null) return "";
        var def = fam.Parameters.FirstOrDefault(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (def == null) return "";
        var r = fam.Resolve(fi.TypeName, fi.Params);
        var v = r.Get(name);
        return v == null ? "" : def.Format(v, doc.Project.Units);
    }

    public static Schedule Openings(Document doc, Category cat)
    {
        var p = doc.Project;
        var s = new Schedule { Title = cat == Category.Doors ? "Door Schedule" : "Window Schedule" };
        s.Columns.AddRange(new[] { "Mark", "Level", "Family", "Type", "Width", "Height", cat == Category.Doors ? "Fire Rating" : "Sill", "Host" });
        doc.RegenerateAll();
        foreach (var fi in p.Elements.OfType<FamilyInstance>().Where(f => f.Category == cat)
                     .OrderBy(f => p.LevelElevation(f.LevelId)).ThenBy(f => f.Mark, StringComparer.OrdinalIgnoreCase))
        {
            var host = fi.HostId is { } h ? p.Find<Wall>(h) : null;
            s.Rows.Add(new List<string>
            {
                fi.Mark ?? "", p.Level(fi.LevelId)?.Name ?? "", fi.Family, fi.TypeName ?? "",
                Param(doc, fi, "Width"), Param(doc, fi, "Height"),
                cat == Category.Doors ? Param(doc, fi, "Fire Rating") : Param(doc, fi, "Sill Height"),
                host?.Assembly ?? "(no host)",
            });
            s.RowElements.Add(fi.Id);
        }
        s.Totals.AddRange(new[] { $"Total: {s.Rows.Count}" });
        return s;
    }

    public static Schedule Rooms(Document doc)
    {
        var p = doc.Project;
        var s = new Schedule { Title = "Room Finish Schedule" };
        s.Columns.AddRange(new[] { "Number", "Name", "Level", "Area", "Perimeter", "Volume", "Floor", "Walls", "Ceiling" });
        double total = 0;
        foreach (var (e, g) in doc.All().Where(x => x.element is Room).OrderBy(x => x.element.Mark, StringComparer.OrdinalIgnoreCase))
        {
            var r = (Room)e;
            double a = g.Quantities.GetValueOrDefault("Area");
            total += a;
            s.Rows.Add(new List<string>
            {
                r.Mark ?? "", r.Name, p.Level(r.LevelId)?.Name ?? "", Area(a, p), L(g.Quantities.GetValueOrDefault("Perimeter"), p),
                Volume(g.Quantities.GetValueOrDefault("Volume"), p), r.FloorFinish, r.WallFinish, r.CeilingFinish,
            });
            s.RowElements.Add(r.Id);
        }
        s.Totals.AddRange(new[] { "", "Total", "", Area(total, p) });
        return s;
    }

    public static Schedule Lighting(Document doc)
    {
        var p = doc.Project;
        var s = new Schedule { Title = "Lighting Fixture Schedule" };
        s.Columns.AddRange(new[] { "Type Mark", "Family", "Type", "Count", "Lumens (each)", "Watts (each)", "CCT", "Total Watts" });
        doc.RegenerateAll();
        double watts = 0;
        foreach (var grp in p.Elements.OfType<FamilyInstance>().Where(f => f.Category == Category.LightingFixtures)
                     .GroupBy(f => (f.Family, f.TypeName)).OrderBy(g => g.Key.Family))
        {
            var first = grp.First();
            var fam = p.Library.Find(first.Family);
            var r = fam?.Resolve(first.TypeName, first.Params);
            double w = r?.Num("Watts", 0) ?? 0;
            watts += w * grp.Count();
            s.Rows.Add(new List<string>
            {
                r?.Text("Type Mark") ?? "", grp.Key.Family, grp.Key.TypeName ?? "", grp.Count().ToString(CultureInfo.InvariantCulture),
                N(r?.Num("Lumens", 0) ?? 0, "0"), N(w, "0.#"), N(r?.Num("CCT", 0) ?? 0, "0") + "K", N(w * grp.Count(), "0.#"),
            });
            s.RowElements.Add(null);
        }
        double area = doc.All().Where(x => x.element is Room).Sum(x => x.geometry.Quantities.GetValueOrDefault("Area"));
        s.Totals.AddRange(new[] { "", "", "Total", "", "", "", area > 0 ? $"LPD {N(watts / area, "0.00")} W/SF" : "", N(watts, "0.#") });
        return s;
    }

    public static Schedule Furniture(Document doc)
    {
        var p = doc.Project;
        var s = new Schedule { Title = "Furniture & Equipment Schedule" };
        s.Columns.AddRange(new[] { "Category", "Family", "Type", "Count", "Manufacturer" });
        foreach (var grp in p.Elements.OfType<FamilyInstance>()
                     .Where(f => f.Category is Category.Furniture or Category.PlumbingFixtures or Category.SpecialtyEquipment)
                     .GroupBy(f => (f.Category, f.Family, f.TypeName)).OrderBy(g => g.Key.Category).ThenBy(g => g.Key.Family))
        {
            var fam = p.Library.Find(grp.Key.Family);
            s.Rows.Add(new List<string> { grp.Key.Category.ToString(), grp.Key.Family, grp.Key.TypeName ?? "", grp.Count().ToString(CultureInfo.InvariantCulture), fam?.Manufacturer ?? "" });
            s.RowElements.Add(null);
        }
        return s;
    }

    /// <summary>Casework list with every panel to cut, grouped by material and size (QTO-03).</summary>
    public static Schedule CaseworkCutList(Document doc)
    {
        var p = doc.Project;
        var s = new Schedule { Title = "Casework Cut List" };
        s.Columns.AddRange(new[] { "Material", "Part", "Length", "Width", "Thickness", "Qty", "Cabinets" });
        var parts = new List<(CutPart part, string mark)>();
        foreach (var (e, g) in doc.All().Where(x => x.element is Cabinet || x.element.Category == Category.Casework || x.element.Category == Category.Furniture))
            foreach (var c in g.CutList) parts.Add((c, e.Mark ?? e.Name));
        foreach (var grp in parts.GroupBy(x => (x.part.Material, x.part.Part, Math.Round(x.part.Length * 192), Math.Round(x.part.Width * 192), Math.Round(x.part.Thickness * 192)))
                     .OrderBy(g => g.Key.Material).ThenBy(g => g.Key.Part).ThenByDescending(g => g.Key.Item3))
        {
            var c = grp.First().part;
            s.Rows.Add(new List<string>
            {
                c.Material, c.Part, L(c.Length, p), L(c.Width, p), L(c.Thickness, p),
                grp.Sum(x => x.part.Count).ToString(CultureInfo.InvariantCulture),
                string.Join(" ", grp.Select(x => x.mark).Distinct().Take(12)),
            });
            s.RowElements.Add(null);
        }
        // sheet-goods estimate: 4x8 sheets by area with a waste factor
        foreach (var mat in parts.GroupBy(x => x.part.Material).OrderBy(g => g.Key))
        {
            double area = mat.Sum(x => x.part.Length * x.part.Width * x.part.Count);
            double sheets = Math.Ceiling(area * 1.15 / 32);
            s.Totals.Add($"{mat.Key}: {N(area, "0.#")} SF ≈ {sheets} sheets 4x8 (15% waste)");
        }
        return s;
    }

    /// <summary>
    /// The framing takeoff (QTO-03): every member of every framed wall, grouped by size, part and
    /// cut length, with board feet; the totals give the stock lengths to order for each size.
    /// </summary>
    public static Schedule FramingTakeoff(Document doc)
    {
        var p = doc.Project;
        var s = new Schedule { Title = "Framing Takeoff" };
        s.Columns.AddRange(new[] { "Size", "Part", "Cut Length", "Qty", "Board Feet", "Walls" });
        var parts = new List<(CutPart part, double depth)>();
        foreach (var (e, g) in doc.All().Where(x => x.element is Wall))
        {
            var w = (Wall)e;
            if (Framing.WallFraming.StudDepth(p.Assembly(w.Assembly)) is not { } depth) continue;
            foreach (var c in g.CutList) parts.Add((c, depth));
        }
        double totalBf = 0;
        foreach (var grp in parts.GroupBy(x => (x.part.Material, x.part.Part, Math.Round(x.part.Length * 192)))
                     .OrderBy(g => g.Key.Material).ThenBy(g => PartOrder(g.Key.Part)).ThenByDescending(g => g.Key.Item3))
        {
            var c = grp.First().part;
            double bf = grp.Sum(x => BoardFeet(x.part, x.depth));
            totalBf += bf;
            s.Rows.Add(new List<string>
            {
                c.Material, c.Part, L(c.Length, p), grp.Sum(x => x.part.Count).ToString(CultureInfo.InvariantCulture), N(bf, "0.#"),
                string.Join(" ", grp.Select(x => x.part.Note).Where(n => n != null).Distinct().Take(12)),
            });
            s.RowElements.Add(null);
        }
        // what to order: each piece from the shortest stock length that holds it (headers by their ply)
        foreach (var size in parts.GroupBy(x => Stock(x.part.Material)).OrderBy(g => g.Key))
        {
            var pieces = size.SelectMany(x => Enumerable.Repeat(0, Plies(x.part.Material) * x.part.Count).SelectMany(_ => Framing.WallFraming.StockFor(x.part.Length))).ToList();
            s.Totals.Add($"{size.Key}: {pieces.Count} pcs — " + string.Join(", ", pieces.GroupBy(l => l).OrderBy(g => g.Key).Select(g => $"{N(g.Key)}' × {g.Count()}")));
        }
        if (parts.Count > 0)
            s.Totals.Add($"{parts.Count(x => x.part.Part.Contains("stud", StringComparison.OrdinalIgnoreCase) || x.part.Part is "Stud" or "Cripple")} studs, " +
                         $"{N(parts.Where(x => x.part.Part.EndsWith("plate")).Sum(x => x.part.Length), "0.#")} LF of plate, {N(totalBf, "0")} board feet");
        else s.Totals.Add("No framed walls: framing comes from wood stud assemblies.");
        return s;

        static int PartOrder(string part) => part switch
        {
            "Bottom plate" => 0, "Top plate" => 1, "Stud" => 2, "Corner stud" => 3, "Backing stud" => 4,
            "King stud" => 5, "Jack stud" => 6, "Header" => 7, "Rough sill" => 8, _ => 9,
        };
        // "(2) 2x10" is two 2x10s
        static int Plies(string size) => size.StartsWith("(") && int.TryParse(size[1..size.IndexOf(')')], out var n) ? n : 1;
        static string Stock(string size) => size.StartsWith("(") ? size[(size.IndexOf(')') + 1)..].Trim() : size.StartsWith("flat ") ? size[5..] : size;
        static double BoardFeet(CutPart c, double depth)
        {
            static double Nom(double inches) => inches < 4 ? 4 : inches < 6 ? 6 : inches < 8 ? 8 : inches < 10 ? 10 : 12;
            double width = c.Part == "Header" && !c.Material.StartsWith("flat") ? c.Width : depth;
            return Plies(c.Material) * 2 * Nom(width * 12) * c.Length / 12 * c.Count;
        }
    }

    /// <summary>
    /// The planting schedule: every species with its botanical name, form, size (height and spread,
    /// or nursery size), quantity and water use; then each kind of landscape area with its square
    /// feet and the cubic yards of material to order.
    /// </summary>
    public static Schedule Earthwork(Document doc)
    {
        var p = doc.Project;
        var s = new Schedule { Title = "Earthwork" };
        s.Columns.AddRange(new[] { "Item", "Elevation", "Area (SF)", "Cut (CY)", "Fill (CY)", "Slopes (H:V)", "Notes" });
        var surface = Landscape.SiteSurface.For(p);
        if (surface == null) { s.Totals.Add("No terrain yet: Landscape ▸ Grading ▸ Terrain places the survey points."); return s; }
        foreach (var pad in p.Elements.OfType<Landscape.GradingPad>())
        {
            var g = doc.Geometry(pad);
            s.Rows.Add(new List<string>
            {
                string.IsNullOrWhiteSpace(pad.Name) ? "Pad" : pad.Name, surface.Terrain.Format(pad.Elevation), N(g.Quantities.GetValueOrDefault("Area"), "0"),
                N(g.Quantities.GetValueOrDefault("Cut (CY)"), "0.0"), N(g.Quantities.GetValueOrDefault("Fill (CY)"), "0.0"),
                $"{N(pad.CutSlope, "0.#")}:1 cut, {N(pad.FillSlope, "0.#")}:1 fill", string.Join("; ", g.Warnings),
            });
            s.RowElements.Add(pad.Id);
        }
        double net = surface.FillCY - surface.CutCY;
        s.Rows.Add(new List<string> { "Whole site", "", N(Geometry.Polygon.Area(surface.Hull), "0"), N(surface.CutCY, "0.0"), N(surface.FillCY, "0.0"), "",
            Math.Abs(net) < 0.5 ? "balanced" : net > 0 ? $"import {N(net, "0.0")} CY" : $"export {N(-net, "0.0")} CY" });
        s.RowElements.Add(surface.Terrain.Id);
        s.Totals.Add($"Cut {N(surface.CutCY, "0.0")} CY, fill {N(surface.FillCY, "0.0")} CY, net {(net >= 0 ? "fill" : "cut")} {N(Math.Abs(net), "0.0")} CY (bank volumes, before shrink and swell)");
        s.Totals.Add($"Finished grade from {surface.Terrain.Format(surface.Verts.Min(v => v.Z))} to {surface.Terrain.Format(surface.Verts.Max(v => v.Z))}; contours every {N(surface.Terrain.ContourInterval, "0.##")}'");
        return s;
    }

    /// <summary>
    /// The irrigation schedule: the legend of heads (kind, radius, arc, flow, how many), every zone
    /// with its flow, precipitation and weekly run time, the pipe by kind and size, and the equipment.
    /// </summary>
    public static Schedule Irrigation(Document doc)
    {
        var p = doc.Project;
        var s = new Schedule { Title = "Irrigation Schedule" };
        s.Columns.AddRange(new[] { "Item", "Description", "Size / Radius", "Arc / Zone", "GPM", "Qty", "Notes" });
        var heads = p.Elements.OfType<Landscape.IrrigationHead>().ToList();
        foreach (var grp in heads.GroupBy(h => (h.Kind, R: Math.Round(h.Radius, 1), A: Math.Round(h.Arc))).OrderBy(g => g.Key.Kind).ThenBy(g => g.Key.R).ThenByDescending(g => g.Key.A))
        {
            var spec = Landscape.IrrigationCatalog.Spec(grp.Key.Kind);
            s.Rows.Add(new List<string> { spec.Name, $"{spec.Symbol}, {N(spec.Psi, "0")} psi", grp.Key.Kind is Landscape.HeadKind.Bubbler or Landscape.HeadKind.Emitter ? "" : $"{N(grp.Key.R, "0.#")}'",
                $"{N(grp.Key.A, "0")}°", N(grp.First().Gpm, "0.00"), grp.Count().ToString(CultureInfo.InvariantCulture), spec.PrecipInHr > 0 ? $"{N(spec.PrecipInHr, "0.0#")} in/hr" : "" });
            s.RowElements.Add(null);
        }
        var zones = Landscape.IrrigationDesign.Zones(p);
        foreach (var z in zones)
        {
            s.Rows.Add(new List<string> { $"Zone {z.Zone}", z.Kinds, z.Heads > 0 ? $"{z.Heads} heads" : "", z.MinutesPerWeek > 0 ? $"{N(z.MinutesPerWeek, "0")} min/week" : "",
                N(z.Gpm, "0.0"), "", z.Warnings.Count == 0 ? "ok" : string.Join("; ", z.Warnings) });
            s.RowElements.Add(null);
        }
        foreach (var grp in p.Elements.OfType<Landscape.IrrigationPipe>().GroupBy(x => (x.Kind, x.Size)).OrderBy(g => g.Key.Kind).ThenByDescending(g => g.Key.Size))
        {
            s.Rows.Add(new List<string> { grp.Key.Kind switch { Landscape.PipeKind.Mainline => "Mainline", Landscape.PipeKind.Lateral => "Lateral", _ => "Drip line" },
                grp.Key.Kind == Landscape.PipeKind.DripLine ? $"inline emitters {N(grp.First().EmitterGph, "0.0#")} gph at {N(grp.First().EmitterSpacing * 12, "0")}\"" : "Class 200 PVC",
                grp.Key.Kind == Landscape.PipeKind.DripLine ? "" : Landscape.IrrigationCatalog.SizeLabel(grp.Key.Size), "", "",
                $"{N(grp.Sum(x => x.Length), "0")} LF", grp.Key.Kind == Landscape.PipeKind.DripLine ? "" : $"{N(grp.First().Cover * 12, "0")}\" cover" });
            s.RowElements.Add(null);
        }
        foreach (var grp in p.Elements.OfType<Landscape.IrrigationEquipment>().GroupBy(e => e.Kind).OrderBy(g => g.Key))
        {
            s.Rows.Add(new List<string> { grp.Key switch { Landscape.EquipmentKind.ZoneValve => "Zone valve", Landscape.EquipmentKind.DripValveKit => "Drip valve kit", Landscape.EquipmentKind.QuickCoupler => "Quick coupler", Landscape.EquipmentKind.Backflow => "Backflow preventer / POC", _ => "Controller" },
                grp.Key == Landscape.EquipmentKind.Controller ? $"{grp.First().Stations} stations" : grp.Key == Landscape.EquipmentKind.Backflow ? $"{N(grp.First().SupplyGpm, "0.#")} gpm at {N(grp.First().StaticPsi, "0")} psi" : "",
                grp.Key is Landscape.EquipmentKind.ZoneValve or Landscape.EquipmentKind.DripValveKit ? string.Join(", ", grp.Select(e => Landscape.IrrigationCatalog.SizeLabel(e.Size)).Distinct()) : "",
                grp.Key is Landscape.EquipmentKind.ZoneValve or Landscape.EquipmentKind.DripValveKit ? string.Join(", ", grp.Select(e => e.Zone).OrderBy(z => z)) : "", "", grp.Count().ToString(CultureInfo.InvariantCulture), "" });
            s.RowElements.Add(null);
        }
        int stations = p.Elements.OfType<Landscape.IrrigationEquipment>().Where(e => e.Kind == Landscape.EquipmentKind.Controller).Sum(e => e.Stations);
        s.Totals.Add($"{zones.Count} zones, {heads.Count} heads, largest zone {N(zones.Select(z => z.Gpm).DefaultIfEmpty(0).Max(), "0.0")} gpm; run times for {N(Landscape.IrrigationDesign.WeeklyEtInches, "0.##")}\" of water a week");
        int problems = zones.Sum(z => z.Warnings.Count);
        if (stations > 0 && stations < zones.Count) s.Totals.Add($"the controller has {stations} stations for {zones.Count} zones");
        if (problems > 0) s.Totals.Add($"{problems} zone problem{(problems == 1 ? "" : "s")} to look at (see Notes)");
        if (heads.Count == 0 && zones.Count == 0) s.Totals.Add("No irrigation yet: Landscape ▸ Irrigation places heads, pipe and valves.");
        return s;
    }

    public static Schedule Planting(Document doc)
    {
        var p = doc.Project;
        var s = new Schedule { Title = "Planting Schedule" };
        s.Columns.AddRange(new[] { "Common Name", "Botanical Name", "Form", "Size", "Qty", "Water Use", "Notes" });
        var plants = p.Elements.OfType<Landscape.Plant>().ToList();
        foreach (var grp in plants.GroupBy(x => (x.Species, Size: x.Size ?? $"{L(x.Height, p)} × {L(x.Spread, p)}"))
                     .OrderBy(g => Landscape.PlantLibrary.Find(g.Key.Species) is { } sp ? (int)sp.Form : 99).ThenBy(g => g.Key.Species))
        {
            var sp = Landscape.PlantLibrary.Find(grp.Key.Species);
            s.Rows.Add(new List<string>
            {
                sp?.Common ?? grp.Key.Species, sp?.Botanical ?? "", sp == null ? "" : Landscape.PlantLibrary.FormLabel(sp.Form), grp.Key.Size,
                grp.Count().ToString(CultureInfo.InvariantCulture), sp?.Water.ToString() ?? "", sp?.Evergreen == true ? "Evergreen" : sp == null ? "" : "Deciduous",
            });
            s.RowElements.Add(null);
        }
        var areas = p.Elements.OfType<Landscape.LandscapeArea>().ToList();
        foreach (var grp in areas.GroupBy(a => a.Surface).OrderBy(g => g.Key))
        {
            double sf = grp.Sum(a => doc.Geometry(a).Quantities.GetValueOrDefault("Area"));
            double cy = grp.Sum(a => doc.Geometry(a).Quantities.GetValueOrDefault("Volume (CY)"));
            s.Rows.Add(new List<string> { grp.Key.ToString(), Landscape.LandscapeArea.MaterialFor(grp.Key), "Area", $"{N(sf, "0")} SF", grp.Count().ToString(CultureInfo.InvariantCulture), "", grp.Key == Landscape.Surface.Lawn ? "Sod or seed" : $"{N(cy, "0.#")} CY" });
            s.RowElements.Add(null);
        }
        int trees = plants.Count(x => Landscape.PlantLibrary.Find(x.Species) is { } sp && Landscape.PlantLibrary.IsTree(sp.Form));
        s.Totals.Add($"{plants.Count} plants: {trees} trees, {plants.Count - trees} shrubs, grasses, groundcovers and other plants");
        if (areas.Count > 0) s.Totals.Add($"{N(areas.Where(a => a.Surface == Landscape.Surface.Lawn).Sum(a => doc.Geometry(a).Quantities.GetValueOrDefault("Area")), "0")} SF of lawn, " +
                                          $"{N(areas.Where(a => a.Surface != Landscape.Surface.Lawn).Sum(a => doc.Geometry(a).Quantities.GetValueOrDefault("Area")), "0")} SF of beds and paving");
        if (plants.Count == 0 && areas.Count == 0) s.Totals.Add("No planting yet: the Landscape tab places plants and areas.");
        return s;
    }

    /// <summary>The framing cut list: every piece by mark with its cut length to 1/16" and the stock board it comes from; the boards to order below.</summary>
    public static Schedule FramingCutList(Document doc, Guid? onlyWall = null)
    {
        var s = new Schedule { Title = "Framing Cut List" };
        s.Columns.AddRange(new[] { "Mark", "Wall", "Part", "Size", "Cut Length", "From Board" });
        var pieces = Framing.CutList.Build(doc, onlyWall);
        foreach (var c in pieces)
        {
            s.Rows.Add(new List<string> { c.Mark, c.Wall, c.Part, c.Size, Framing.CutList.Length16(c.Length), $"{c.Size} x {N(c.BoardLength, "0")}' #{c.Board}" });
            s.RowElements.Add(c.WallId);
        }
        foreach (var (size, len, count) in Framing.CutList.Order(pieces)) s.Totals.Add($"Order {count} {size} x {N(len, "0")}'");
        if (pieces.Count == 0) s.Totals.Add("No framed walls: framing comes from wood or steel stud wall types.");
        return s;
    }

    /// <summary>Every MEP joint by system: bends, tees and wyes, couplings, stub-outs on fixtures, boots on diffusers, box connectors, with how many and what they join; open ends and odd angles first.</summary>
    public static Schedule MepConnections(Document doc)
    {
        var s = new Schedule { Title = "MEP Connections & Fittings" };
        s.Columns.AddRange(new[] { "System", "Joint", "Size", "Qty", "Joins", "Note" });
        var joints = Mep.MepNetwork.Joints(doc);
        foreach (var grp in joints.GroupBy(j => (j.System, j.Type, j.Size, j.Problem, j.Note)).OrderByDescending(g => g.Key.Problem).ThenBy(g => g.Key.System).ThenBy(g => g.Key.Type))
        {
            s.Rows.Add(new List<string> { Mep.MepCatalog.Abbrev(grp.Key.System) + " " + grp.Key.System, grp.Key.Type, grp.Key.Size, grp.Count().ToString(CultureInfo.InvariantCulture),
                string.Join(", ", grp.Select(j => j.Other).Where(o => o.Length > 0).Distinct().Take(4)), grp.Key.Note });
            s.RowElements.Add(grp.First().RunId == Guid.Empty ? grp.First().OtherId : grp.First().RunId);
        }
        int problems = joints.Count(j => j.Problem);
        s.Totals.Add(joints.Count == 0 ? "No MEP yet: the MEP tab draws pipe, duct and cable and places devices and equipment."
            : $"{joints.Count(j => j.Type.Contains("bend") || j.Type.Contains("elbow"))} bends, {joints.Count(j => j.Type.Contains("tee") || j.Type.Contains("wye") || j.Type == "takeoff")} tees and wyes, {joints.Count(j => j.OtherId != null && j.Type is not ("coupling" or "reducer"))} connections; {problems} to fix");
        return s;
    }

    /// <summary>Every pipe, duct and cable run against the size its load needs: drainage and supply fixture units, airflow, gas input, the circuit's breaker.</summary>
    public static Schedule MepSizing(Document doc)
    {
        var s = new Schedule { Title = "MEP Sizing" };
        s.Columns.AddRange(new[] { "Status", "System", "Run", "Load", "Size", "Needs", "Basis" });
        var rows = Mep.MepSizing.Check(doc);
        foreach (var r in rows)
        {
            s.Rows.Add(new List<string> { r.Undersized ? "UNDERSIZED" : "ok", Mep.MepCatalog.Abbrev(r.System) + " " + r.System, r.Run, r.Unit.Length > 0 ? $"{N(r.Load, "0.#")} {r.Unit}" : "", r.CurrentName, r.RequiredName, r.Basis });
            s.RowElements.Add(r.RunId);
        }
        s.Totals.Add(rows.Count == 0 ? "No MEP runs yet: the MEP tab draws pipe, duct and cable."
            : $"{rows.Count(r => r.Undersized)} undersized of {rows.Count} runs" + (rows.Any(r => r.Undersized) ? " - RESIZEMEP sets each to the size it needs" : ""));
        s.Totals.Add(Mep.MepSizing.Source);
        return s;
    }

    /// <summary>Heating and cooling loads room by room: what each loses and gains and the air it needs, then the house's totals and the equipment.</summary>
    public static Schedule HvacLoads(Document doc)
    {
        var h = Mep.HvacLoads.Calculate(doc);
        var s = new Schedule { Title = "Heating & Cooling Loads" };
        s.Columns.AddRange(new[] { "Room", "Level", "Area", "Heating (Btu/h)", "Cooling sensible", "Latent", "Cooling total", "Airflow (CFM)", "Diffusers", "Largest parts" });
        foreach (var r in h.Rooms)
        {
            string parts = string.Join(", ", r.Surfaces.OrderByDescending(x => x.Heat + x.CoolSensible).Take(3).Select(x => $"{x.Kind.ToLowerInvariant()} {x.Facing}".Trim()));
            s.Rows.Add(new List<string> { r.Room, r.Level, Area(r.Area, doc.Project), N(r.Heating, "#,0"), N(r.CoolSensible, "#,0"), N(r.CoolLatent, "#,0"), N(r.Cooling, "#,0"),
                N(r.Cfm, "0"), r.Diffusers == 0 ? "none" : r.Diffusers.ToString(CultureInfo.InvariantCulture), parts + (r.Notes.Count > 0 ? "; " + string.Join("; ", r.Notes) : "") });
            s.RowElements.Add(r.RoomId);
        }
        s.Totals.AddRange(h.Notes);
        s.Totals.Add(Mep.HvacLoads.Source);
        return s;
    }

    /// <summary>A panel's schedule: circuits by breaker space, odd on the left and even on the right, with their phase, then the phase loads, connected and demand load and service.</summary>
    public static Schedule PanelSchedule(Document doc, int panelIndex = 0)
    {
        var all = Mep.Electrical.Schedules(doc);
        string[] cols = { "Ckt", "Description", "Brkr", "Wire", "VA", "Ph", "VA", "Wire", "Brkr", "Description", "Ckt" };
        if (all.Count == 0)
        {
            var none = new Schedule { Title = "Panel Schedule" };
            none.Columns.AddRange(cols);
            none.Totals.Add("No panel or loads yet: place a Panel from the MEP tab, then receptacles, equipment and lights, and run AUTOCIRCUIT.");
            return none;
        }
        var ps = all[Math.Clamp(panelIndex, 0, all.Count - 1)];
        var s = new Schedule { Title = $"Panel Schedule - {ps.Name}" + (ps.MainAmps > 0 ? $", {ps.MainAmps} A main, 120/240 V 1Ø 3W, {ps.Spaces} spaces" : "") };
        s.Columns.AddRange(cols);
        int used = ps.Circuits.SelectMany(c => c.Poles).DefaultIfEmpty(0).Max();
        int last = Math.Max(ps.Spaces, used);
        if (last % 2 == 1) last++;
        string[] Side(int space)
        {
            var (c, first) = ps.At(space);
            if (c == null) return new[] { space.ToString(CultureInfo.InvariantCulture), "SPACE", "", "", "" };
            string va = N(c.VA / c.Poles.Length, "0");
            return first ? new[] { space.ToString(CultureInfo.InvariantCulture), c.Description, $"{c.Breaker}/{c.Poles.Length}", $"#{c.Wire}", va }
                         : new[] { space.ToString(CultureInfo.InvariantCulture), $"  (circuit {c.Name}, 2nd pole)", "", "", va };
        }
        for (int odd = 1; odd <= last; odd += 2)
        {
            var l = Side(odd); var r = Side(odd + 1);
            s.Rows.Add(new List<string> { l[0], l[1], l[2], l[3], l[4], PanelSchedule_Phase(odd), r[4], r[3], r[2], r[1], r[0] });
            s.RowElements.Add(ps.At(odd).circuit?.Loads.FirstOrDefault()?.Id ?? ps.At(odd + 1).circuit?.Loads.FirstOrDefault()?.Id);
        }
        s.Totals.Add($"Phase A {N(ps.PhaseA, "0")} VA ({N(ps.PhaseA / 120, "0.#")} A), phase B {N(ps.PhaseB, "0")} VA ({N(ps.PhaseB / 120, "0.#")} A); connected {N(ps.Connected, "0")} VA");
        s.Totals.AddRange(ps.Notes);
        s.Totals.Add(Mep.Electrical.Source);
        return s;
    }

    private static string PanelSchedule_Phase(int space) => Mep.PanelSchedule.Phase(space).ToString();

    /// <summary>Where MEP meets the building: holes bored through framing (and whether they are within the limits) and every conflict.</summary>
    public static Schedule MepConflicts(Document doc)
    {
        var p = doc.Project;
        var s = new Schedule { Title = "MEP Conflicts & Penetrations" };
        s.Columns.AddRange(new[] { "Status", "Kind", "Run", "With", "Description" });
        var issues = Mep.MepNetwork.Check(doc);
        foreach (var i in issues.OrderByDescending(i => i.Conflict).ThenBy(i => i.Kind))
        {
            s.Rows.Add(new List<string> { i.Conflict ? "CONFLICT" : "ok", i.Kind, p.Find<Element>(i.ElementId)?.Name ?? "", i.Other, i.Description });
            s.RowElements.Add(i.ElementId);
        }
        s.Totals.Add(issues.Count == 0 ? "Nothing runs through the structure yet." : $"{issues.Count(i => i.Conflict)} conflicts, {issues.Count(i => !i.Conflict)} holes and straps within the limits (sample framing rules - IRC R602.6, R502.8 - check the code adopted)");
        return s;
    }

    /// <summary>
    /// Stormwater and LID: each roof's gutters and downspouts with the area it drains; each rain barrel and
    /// cistern with the roof area reaching it, the runoff of the design storm and how much it keeps; each rain
    /// garden with its storage. Runoff = roof plan area x inches x 0.623 gal per SF-inch.
    /// </summary>
    public static Schedule Stormwater(Document doc)
    {
        var p = doc.Project;
        var s = new Schedule { Title = "Stormwater & LID" };
        s.Columns.AddRange(new[] { "Item", "Size", "Product", "Roof Area Draining", "Design Storm", "Runoff (gal)", "Capacity (gal)", "Kept" });
        foreach (var (e, g) in doc.All())
        {
            switch (e)
            {
                case Roof r when r.Gutters:
                    s.Rows.Add(new List<string> { $"{r.Name}: gutters", RoofLines.Name(r.GutterProfile) + ", " + r.GutterMaterial.Replace("Gutter - ", ""), $"{N(g.Quantities.GetValueOrDefault("Gutter LF"), "0")} LF, {N(g.Quantities.GetValueOrDefault("Downspouts"), "0")} downspouts {r.DownspoutSize}",
                        Area(g.Quantities.GetValueOrDefault("Footprint Area"), p), "", "", "", "" });
                    s.RowElements.Add(r.Id);
                    break;
                case Landscape.RainwaterTank t when Landscape.LowImpact.Size(t.Size) is { } size:
                {
                    double area = Landscape.LowImpact.Catchment(doc, t.Location, size.Diameter / 2 + 3);
                    double runoff = Landscape.LowImpact.Gallons(area, t.DesignStorm), cap = size.Gallons * Math.Max(1, t.Count);
                    string kept = area <= 0 ? "no downspout reaches it" : runoff <= cap ? "all of it" : $"{N(cap / runoff * 100, "0")}%, {N(runoff - cap, "0")} gal overflow";
                    s.Rows.Add(new List<string> { (size.Kind == Landscape.StorageKind.Cistern ? "Cistern" : "Rain barrel") + (t.Count > 1 ? $" x{t.Count}" : ""), $"{N(size.Gallons, "0")} gal",
                        string.Join(" ", new[] { t.Manufacturer, t.Model }.Where(x => !string.IsNullOrWhiteSpace(x))) is { Length: > 0 } prod ? prod : "(choose a product)",
                        Area(area, p), $"{N(t.DesignStorm, "0.##")}\"", N(runoff, "0"), N(cap, "0"), kept });
                    s.RowElements.Add(t.Id);
                    break;
                }
                case Landscape.RainGarden rg:
                {
                    var c = Geometry.Polygon.Centroid(rg.Boundary);
                    double area = Landscape.LowImpact.Downspouts(doc).Where(d => d.bottom.XY.DistanceTo(c) < Math.Sqrt(Geometry.Polygon.Area(rg.Boundary)) + 10).Sum(d => d.area);
                    double runoff = Landscape.LowImpact.Gallons(area, rg.DesignStorm), cap = g.Quantities.GetValueOrDefault("Storage (gal)");
                    s.Rows.Add(new List<string> { "Rain garden", Area(g.Quantities.GetValueOrDefault("Area"), p), $"{N(rg.PondingDepth * 12, "0")}\" ponding", Area(area, p), $"{N(rg.DesignStorm, "0.##")}\"", N(runoff, "0"), N(cap, "0"),
                        area <= 0 ? "no downspout near it" : runoff <= cap ? "all of it" : $"{N(cap / runoff * 100, "0")}%" });
                    s.RowElements.Add(rg.Id);
                    break;
                }
            }
        }
        if (s.Rows.Count == 0) s.Totals.Add("No gutters or LID yet: select a roof and tick Gutters, then place rain barrels, cisterns or rain gardens from the Landscape tab.");
        else s.Totals.Add("Runoff = roof plan area x design storm (in) x 0.623 gal/SF-in. Sizes are planning figures; confirm with the local stormwater manual.");
        return s;
    }

    /// <summary>Wall areas and the paint they take (QTO-02): net area × coats ÷ coverage, rounded up to the container.</summary>
    public static Schedule WallsAndPaint(Document doc, double coverageSfPerGallon = 350, int coats = 2, double waste = 0.10)
    {
        var p = doc.Project;
        var s = new Schedule { Title = "Wall Quantities & Paint" };
        s.Columns.AddRange(new[] { "Assembly", "Count", "Length", "Gross Area", "Openings", "Net Area", "Volume", "Paint (gal, both faces)" });
        double gallonsTotal = 0;
        foreach (var grp in doc.All().Where(x => x.element is Wall).GroupBy(x => ((Wall)x.element).Assembly).OrderBy(g => g.Key))
        {
            double len = grp.Sum(x => x.geometry.Quantities.GetValueOrDefault("Length"));
            double gross = grp.Sum(x => x.geometry.Quantities.GetValueOrDefault("Gross Area"));
            double open = grp.Sum(x => x.geometry.Quantities.GetValueOrDefault("Opening Area"));
            double net = grp.Sum(x => x.geometry.Quantities.GetValueOrDefault("Net Area"));
            double vol = grp.Sum(x => x.geometry.Quantities.GetValueOrDefault("Volume"));
            // only gypsum-board faces are painted
            var asm = p.Assembly(grp.Key);
            int paintedFaces = asm == null ? 0 : new[] { asm.Layers.FirstOrDefault(), asm.Layers.LastOrDefault() }
                .Count(l => l != null && l.Material.Contains("Gypsum", StringComparison.OrdinalIgnoreCase));
            double gallons = PaintGallons(net * paintedFaces, coats, coverageSfPerGallon, waste);
            gallonsTotal += gallons;
            s.Rows.Add(new List<string>
            {
                grp.Key, grp.Count().ToString(CultureInfo.InvariantCulture), L(len, p), Area(gross, p), Area(open, p), Area(net, p),
                Volume(vol, p), N(gallons, "0"),
            });
            s.RowElements.Add(null);
        }
        s.Totals.AddRange(new[] { "Total", "", "", "", "", "", "", N(gallonsTotal, "0") });
        return s;
    }

    /// <summary>Gallons to buy: area × coats ÷ coverage, plus waste, rounded up to whole gallons.</summary>
    public static double PaintGallons(double area, int coats, double coverage, double waste) =>
        area <= 0 ? 0 : Math.Ceiling(area * coats / coverage * (1 + waste) - 1e-9);

    private static string Area(double sf, Project p) => p.Units == UnitSystem.Metric
        ? N(sf / (Length.FeetPerMetre * Length.FeetPerMetre), "0.00") + " m²"
        : N(sf, "0.0") + " SF";

    private static string Volume(double cf, Project p) => p.Units == UnitSystem.Metric
        ? N(cf / Math.Pow(Length.FeetPerMetre, 3), "0.000") + " m³"
        : N(cf, "0.0") + " CF";
}
