using System.Globalization;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Schedules;

/// <summary>
/// The bid schedule: everything the drawings show, measured from the model and grouped by trade in
/// MasterFormat order - concrete, masonry, wood framing and sheathing, insulation and roofing, doors and
/// windows, gypsum board, flooring and paint, fixtures, lighting, landscape and irrigation - each with the
/// quantity drawn and what to order (sheets, gallons, cubic yards, squares, pieces) with waste.
/// </summary>
public static class BidSchedule
{
    public const double PaintCoverage = 350, Waste = 0.10, ConcreteWaste = 0.05;

    private sealed class Line
    {
        public string Division = "", Item = "", Unit = "";
        public double Qty;
        public readonly HashSet<string> From = new();
    }

    public static Schedule Build(Document doc)
    {
        var p = doc.Project;
        var lines = new Dictionary<(string div, string item, string unit), Line>();
        void Add(string div, string item, double qty, string unit, string? from)
        {
            if (qty <= 1e-9) return;
            var key = (div, item, unit);
            if (!lines.TryGetValue(key, out var l)) lines[key] = l = new Line { Division = div, Item = item, Unit = unit };
            l.Qty += qty;
            if (!string.IsNullOrWhiteSpace(from)) l.From.Add(from!);
        }
        // a layer of an assembly over an area: concrete by volume, paint by coats, the rest by area
        void Layer(AssemblyLayer l, double area, string from)
        {
            string m = l.Material;
            if (Is(m, "Concrete")) { Add(Division(m), $"{m}, {Inches(l.Thickness)}", area * l.Thickness / 27, "CY", from); return; }
            if (l.Function == LayerFunction.AirSpace) return;
            if (l.Coats > 0 || Is(m, "Paint") || Is(m, "Primer") || Is(m, "Stain") || Is(m, "Coating"))
            {
                int coats = Math.Max(1, l.Coats == 0 ? 2 : l.Coats);
                Add("09 91 00 Painting", $"{m}, {coats} coat{(coats == 1 ? "" : "s")}", area, "SF", from);
                return;
            }
            if (l.Function == LayerFunction.Structure && (Is(m, "Wood Stud") || Is(m, "Steel Stud"))) return; // the framing is counted piece by piece
            Add(Division(m), $"{m}{(l.Thickness > 0.002 ? ", " + Inches(l.Thickness) : "")}", area, "SF", from);
        }

        foreach (var (e, g) in doc.All())
        {
            string from = string.IsNullOrWhiteSpace(e.Mark) ? e.Name : e.Mark!;
            var q = g.Quantities;
            switch (e)
            {
                case Wall w when p.Assembly(w.Assembly) is { } wa:
                    foreach (var l in wa.Layers) Layer(l, q.GetValueOrDefault("Net Area"), from);
                    // gypsum board faces with no paint layer of their own are painted, two coats, as the paint schedule takes them
                    if (!wa.Layers.Any(l => l.Coats > 0 || Is(l.Material, "Paint")))
                    {
                        int faces = new[] { wa.Layers.FirstOrDefault(), wa.Layers.LastOrDefault() }.Count(l => l != null && Is(l.Material, "Gypsum"));
                        if (wa.Layers.Count == 1) faces = Math.Min(faces, 1);
                        Add("09 91 00 Painting", "Paint - interior walls (gypsum board faces), 2 coats", q.GetValueOrDefault("Net Area") * faces, "SF", from);
                    }
                    var size = Framing.WallFraming.StudDepth(wa) is { } sd ? Framing.WallFraming.Nominal(sd) : null;
                    if (q.GetValueOrDefault("Studs") > 0)
                    {
                        string what = wa.Framing?.IsSteel == true ? "Steel studs" : $"{size} studs";
                        Add("06 11 00 Wood Framing", what, q["Studs"], "EA", from);
                        Add("06 11 00 Wood Framing", wa.Framing?.IsSteel == true ? "Steel track" : $"{size} plates", q.GetValueOrDefault("Plates (LF)"), "LF", from);
                        Add("06 11 00 Wood Framing", "Wall framing lumber", q.GetValueOrDefault("Framing (BF)"), "BF", from);
                        Add("03 15 00 Concrete Accessories", "Anchor bolts, 1/2\"", q.GetValueOrDefault("Anchor bolts"), "EA", from);
                    }
                    break;
                case Floor f:
                    var fa = p.Assembly(f.Assembly);
                    double area = q.GetValueOrDefault("Area");
                    foreach (var l in fa?.Layers ?? new()) if (!(l.Function == LayerFunction.Structure && f.Joists(p) != null)) Layer(l, area, from);
                    Joists(f.Joists(p), "floor joists", q, from);
                    break;
                case Ceiling c:
                    foreach (var l in p.Assembly(c.Assembly)?.Layers ?? new())
                    {
                        Layer(l, q.GetValueOrDefault("Area"), from);
                        // a painted ceiling is gypsum board under the paint
                        if (l.Coats > 0 || Is(l.Material, "Paint")) Add("09 29 00 Gypsum Board", "Gypsum board ceiling, 5/8\"", q.GetValueOrDefault("Area"), "SF", from);
                    }
                    Joists(c.JoistSize.Trim().Length > 0 ? c.JoistSize.Trim() : null, "ceiling joists", q, from);
                    break;
                case Roof r:
                    double ra = q.GetValueOrDefault("Roof Area");
                    if (r.RidgeCaps) Add("07 30 00 Roofing", "Ridge and hip cap", q.GetValueOrDefault("Ridge LF") + q.GetValueOrDefault("Hip LF"), "LF", from);
                    Add("07 62 00 Flashing", "Valley flashing", q.GetValueOrDefault("Valley LF"), "LF", from);
                    if (r.Gutters)
                    {
                        Add("07 71 23 Gutters and Downspouts", $"Gutter, {RoofLines.Name(r.GutterProfile)}, {r.GutterMaterial.Replace("Gutter - ", "")}", q.GetValueOrDefault("Gutter LF"), "LF", from);
                        Add("07 71 23 Gutters and Downspouts", $"Downspout, {r.DownspoutSize}", q.GetValueOrDefault("Downspouts"), "EA", from);
                        Add("07 71 23 Gutters and Downspouts", $"Downspout pipe, {r.DownspoutSize}", q.GetValueOrDefault("Downspout LF"), "LF", from);
                        Add("07 71 23 Gutters and Downspouts", "Splash block", q.GetValueOrDefault("Downspouts") - q.GetValueOrDefault("Downspouts to storage"), "EA", from);
                    }
                    foreach (var l in p.Assembly(r.Assembly)?.Layers ?? new())
                    {
                        if (l.Function == LayerFunction.Structure && Is(l.Material, "Wood")) { Add("06 11 00 Wood Framing", $"Rafters, {Framing.Joists.SizeFor(l.Thickness * 12)}, roof area", ra, "SF", from); continue; }
                        Layer(l, ra, from);
                    }
                    break;
                case Room: break;
                case Mep.MepRun mr:
                {
                    var spec = mr.Spec;
                    string mdiv = spec.Kind switch
                    {
                        Mep.MepKind.Duct => "23 31 00 HVAC Ducts",
                        Mep.MepKind.Conduit => "26 05 33 Raceways",
                        Mep.MepKind.Cable => "26 05 19 Wire and Cable",
                        _ => mr.System is Mep.MepSystem.Sanitary or Mep.MepSystem.Vent or Mep.MepSystem.Storm ? "22 13 00 Sanitary Waste and Vent" : mr.System == Mep.MepSystem.Gas ? "22 11 23 Fuel Gas Piping" : "22 11 16 Domestic Water Piping",
                    };
                    string msize = mr.Rectangular ? $"{mr.DuctWidth:0}x{mr.DuctHeight:0}" : Mep.MepCatalog.SizeName(mr.Size, spec.Kind);
                    Add(mdiv, $"{spec.Name} {msize}" + (spec.Kind == Mep.MepKind.Cable ? "/2 with ground" : ""), q.GetValueOrDefault("Length"), "LF", from);
                    break;
                }
                case Mep.MepDevice md:
                {
                    string mdiv = md.Kind switch
                    {
                        Mep.DeviceKind.Receptacle or Mep.DeviceKind.GfciReceptacle or Mep.DeviceKind.Switch or Mep.DeviceKind.ThreeWaySwitch or Mep.DeviceKind.JunctionBox => "26 27 26 Wiring Devices",
                        Mep.DeviceKind.Panel => "26 24 16 Panelboards",
                        Mep.DeviceKind.Furnace or Mep.DeviceKind.AirHandler => "23 54 00 Furnaces and Air Handlers",
                        Mep.DeviceKind.Condenser => "23 62 00 Condensing Units",
                        Mep.DeviceKind.WaterHeater or Mep.DeviceKind.TanklessWaterHeater => "22 33 00 Water Heaters",
                        Mep.DeviceKind.SupplyDiffuser or Mep.DeviceKind.ReturnGrille => "23 37 13 Diffusers and Grilles",
                        Mep.DeviceKind.ExhaustFan => "23 34 00 Fans",
                        Mep.DeviceKind.Thermostat => "23 09 00 Controls",
                        _ => "22 05 00 Plumbing Specialties",
                    };
                    Add(mdiv, Words(md.Kind.ToString()), 1, "EA", md.Mark);
                    break;
                }
                case Landscape.RainwaterTank tk when Landscape.LowImpact.Size(tk.Size) is { } ts:
                    Add("33 46 00 Stormwater - LID", $"{(ts.Kind == Landscape.StorageKind.Cistern ? "Cistern" : "Rain barrel")}, {ts.Gallons:0} gal{(string.IsNullOrWhiteSpace(tk.Manufacturer) ? "" : $", {tk.Manufacturer} {tk.Model}")}", Math.Max(1, tk.Count), "EA", from);
                    break;
                case Landscape.RainGarden rg:
                    Add("33 46 00 Stormwater - LID", "Rain garden", q.GetValueOrDefault("Area"), "SF", from);
                    Add("33 46 00 Stormwater - LID", "Bioretention soil mix", q.GetValueOrDefault("Soil Mix (CY)"), "CY", from);
                    Add("33 46 00 Stormwater - LID", "Drain rock", q.GetValueOrDefault("Drain Rock (CY)"), "CY", from);
                    break;
                case Landscape.Plant pl:
                    var sp = Landscape.PlantLibrary.Find(pl.Species);
                    Add("32 93 00 Plants", sp != null ? $"{sp.Common} ({sp.Botanical})" : pl.Species, 1, "EA", null);
                    break;
                case Landscape.LandscapeArea la:
                    Add("32 90 00 Planting and Paving", $"{Words(la.Surface.ToString())}", q.GetValueOrDefault("Area"), "SF", from);
                    Add("32 90 00 Planting and Paving", $"{Words(la.Surface.ToString())} material", q.GetValueOrDefault("Volume (CY)"), "CY", from);
                    Add("32 90 00 Planting and Paving", "Landscape edging", q.GetValueOrDefault("Edging (LF)"), "LF", from);
                    break;
                case Landscape.IrrigationHead h:
                    Add("32 84 00 Irrigation", $"{Words(h.Kind.ToString())} head", 1, "EA", null);
                    break;
                case Landscape.IrrigationPipe ip:
                    Add("32 84 00 Irrigation", $"{Words(ip.Kind.ToString())} pipe, {Inches(ip.Size / 12)}", q.GetValueOrDefault("Length"), "LF", null);
                    break;
                case Landscape.IrrigationEquipment ie:
                    Add("32 84 00 Irrigation", Words(ie.Kind.ToString()), 1, "EA", null);
                    break;
                case FamilyInstance fi:
                    string fdiv = fi.Category switch
                    {
                        Category.Doors => "08 10 00 Doors and Frames",
                        Category.Windows => "08 50 00 Windows",
                        Category.Casework => "12 30 00 Casework",
                        Category.Columns => "06 17 00 Structural Lumber",
                        Category.Furniture => "12 50 00 Furniture",
                        Category.LightingFixtures => "26 50 00 Lighting",
                        Category.PlumbingFixtures => "22 40 00 Plumbing Fixtures",
                        Category.SpecialtyEquipment => "11 00 00 Equipment",
                        _ => "10 00 00 Specialties",
                    };
                    Add(fdiv, $"{fi.Family}{(string.IsNullOrWhiteSpace(fi.TypeName) ? "" : " - " + fi.TypeName)}", 1, "EA", fi.Mark);
                    break;
                case Storefront sf:
                    Add("08 41 00 Storefront", sf.Name, q.GetValueOrDefault("Area") > 0 ? q["Area"] : 1, q.GetValueOrDefault("Area") > 0 ? "SF" : "EA", from);
                    break;
                case Stair st:
                    Add("06 43 00 Stairs", $"Stair, {Words(st.Material)}", 1, "EA", from);
                    Add("06 43 00 Stairs", "Risers", q.GetValueOrDefault("Risers"), "EA", from);
                    break;
                default:
                    // beams, columns, railings and the rest: by length when they have one, else each
                    string item = $"{Words(e.Category.ToString())}: {(string.IsNullOrWhiteSpace(e.Name) ? e.Mark ?? "" : e.Name)}".TrimEnd(' ', ':');
                    string d2 = e.Category switch { Category.Casework => "12 30 00 Casework", Category.StructuralFraming or Category.Columns => "06 17 00 Structural Lumber", Category.Railings => "05 52 00 Railings", Category.Topography => "31 00 00 Earthwork", _ => "01 00 00 General" };
                    if (e.Category == Category.Topography) break;
                    if (q.GetValueOrDefault("Length") > 0) Add(d2, item, q["Length"], "LF", from);
                    else Add(d2, item, 1, "EA", from);
                    break;
            }
        }

        void Joists(string? size, string what, Dictionary<string, double> q, string from)
        {
            if (size == null || q.GetValueOrDefault("Joists") <= 0) return;
            Add("06 11 00 Wood Framing", $"{size} {what}", q["Joists"], "EA", from);
            Add("06 11 00 Wood Framing", $"{size} rim and blocking", q.GetValueOrDefault("Rim LF"), "LF", from);
            Add("06 11 00 Wood Framing", "Joist lumber", q.GetValueOrDefault("Joist board feet"), "BF", from);
        }

        // MEP fittings, counted from the joints
        foreach (var j in Mep.MepNetwork.Joints(doc).Where(j => j.Type is not ("open end" or "connector not connected")))
        {
            var kind = Mep.MepCatalog.KindOf(j.System);
            string div = kind switch { Mep.MepKind.Duct => "23 31 00 HVAC Ducts", Mep.MepKind.Conduit => "26 05 33 Raceways", _ => j.System is Mep.MepSystem.Sanitary or Mep.MepSystem.Vent ? "22 13 00 Sanitary Waste and Vent" : "22 11 16 Domestic Water Piping" };
            if (j.Type == "cable bend") continue;
            Add(div, $"{j.Type}, {j.Size}", 1, "EA", null);
        }

        // breakers, from the circuits
        foreach (var c in Mep.Electrical.Circuits(p))
            Add("26 24 16 Panelboards", $"Circuit breaker {c.Breaker} A {c.Poles.Length}-pole", 1, "EA", c.Panel.Length > 0 ? c.Panel : null);

        var s = new Schedule { Title = "Bid Schedule" };
        s.Columns.AddRange(new[] { "Division", "Item", "Quantity", "Unit", "Order", "Where" });
        foreach (var l in lines.Values.OrderBy(l => l.Division, StringComparer.Ordinal).ThenBy(l => l.Item))
        {
            s.Rows.Add(new List<string> { l.Division, l.Item, N(l.Qty, l.Unit is "EA" ? "0" : "0.#"), l.Unit, Order(l), Where(l.From) });
            s.RowElements.Add(null);
        }
        int trades = lines.Values.Select(l => l.Division).Distinct().Count();
        s.Totals.AddRange(new[] { $"{trades} trades", $"{lines.Count} items", "", "", $"waste {Waste:P0} (concrete {ConcreteWaste:P0}), paint {PaintCoverage} SF/gal per coat", "" });
        return s;
    }

    /// <summary>What to buy for a line: sheets of board, gallons of paint, squares of roofing, rolls, yards.</summary>
    private static string Order(Line l)
    {
        string m = l.Item;
        double q = l.Qty;
        if (l.Unit == "CY") return $"{N(Math.Ceiling(q * (1 + ConcreteWaste) * 4) / 4, "0.##")} CY";
        if (l.Unit != "SF") return l.Unit == "LF" ? $"{N(Math.Ceiling(q * (1 + Waste)), "0")} LF" : "";
        if (l.Division.StartsWith("09 91"))
        {
            int coats = m.Contains(" 3 coats") ? 3 : m.Contains(" 1 coat") ? 1 : 2;
            return $"{N(Schedules.PaintGallons(q, coats, PaintCoverage, Waste), "0")} gal";
        }
        if (Is(m, "Gypsum") || Is(m, "Sheathing") || m.Contains("Plywood") || m.Contains("OSB") || Is(m, "Cement Board"))
            return $"{N(Math.Ceiling(q * (1 + Waste) / 32), "0")} sheets 4x8";
        if (Is(m, "Roofing")) return $"{N(Math.Ceiling(q * (1 + Waste) / 100 * 3) / 3, "0.#")} squares";
        if (Is(m, "Insulation - Batt") || Is(m, "Insulation")) return $"{N(Math.Ceiling(q * (1 + Waste)), "0")} SF";
        if (Is(m, "House Wrap") || Is(m, "Building Paper") || Is(m, "Membrane")) return $"{N(Math.Ceiling(q * (1 + Waste) / 1000), "0")} rolls (1,000 SF)";
        return $"{N(Math.Ceiling(q * (1 + Waste)), "0")} SF";
    }

    /// <summary>The MasterFormat division a material is bid under.</summary>
    public static string Division(string m) =>
        Is(m, "Concrete") ? "03 30 00 Cast-in-Place Concrete"
        : Is(m, "Brick") || Is(m, "CMU") || Is(m, "Stone") || Is(m, "Masonry") ? "04 20 00 Unit Masonry"
        : Is(m, "Steel") || Is(m, "Metal") || Is(m, "Aluminum") ? "05 40 00 Cold-Formed Metal Framing"
        : Is(m, "Sheathing") || m.Contains("Plywood") || m.Contains("OSB") ? "06 16 00 Sheathing"
        : Is(m, "Wood - ") && (m.Contains("Floor") || m.Contains("Oak") || m.Contains("Maple")) ? "09 64 00 Wood Flooring"
        : Is(m, "Wood") || Is(m, "Siding - Wood") ? "06 20 00 Finish Carpentry"
        : Is(m, "Insulation") ? "07 21 00 Thermal Insulation"
        : Is(m, "House Wrap") || Is(m, "Building Paper") || Is(m, "Membrane") || Is(m, "Vapor") ? "07 25 00 Weather Barriers"
        : Is(m, "Roofing") ? "07 30 00 Roofing"
        : Is(m, "Siding") || Is(m, "Fiber Cement") ? "07 46 00 Siding"
        : Is(m, "Stucco") || Is(m, "Plaster") ? "09 24 00 Cement Plaster"
        : Is(m, "Gypsum") ? "09 29 00 Gypsum Board"
        : Is(m, "Tile") || Is(m, "Porcelain") || Is(m, "Ceramic") ? "09 30 00 Tiling"
        : Is(m, "Carpet") ? "09 68 00 Carpeting"
        : Is(m, "Vinyl") || Is(m, "Resilient") || Is(m, "LVT") ? "09 65 00 Resilient Flooring"
        : Is(m, "Glass") ? "08 80 00 Glazing"
        : "09 00 00 Finishes";

    private static bool Is(string m, string start) => m.StartsWith(start, StringComparison.OrdinalIgnoreCase);
    private static string N(double v, string fmt) => v.ToString(fmt, CultureInfo.InvariantCulture);
    private static string Inches(double ft) => Views.WallSection.Inches(ft * 12);
    private static string Words(string s) => string.Concat(s.Select((c, i) => i > 0 && char.IsUpper(c) && char.IsLower(s[i - 1]) ? " " + char.ToLowerInvariant(c) : c.ToString()));
    private static string Where(HashSet<string> from) => from.Count == 0 ? "" : from.Count <= 4 ? string.Join(", ", from.OrderBy(x => x)) : $"{string.Join(", ", from.OrderBy(x => x).Take(3))} +{from.Count - 3}";
}
