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
