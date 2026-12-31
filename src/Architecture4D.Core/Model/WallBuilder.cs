namespace Architecture4D.Core.Model;

/// <summary>Which face of the frame a layer goes on.</summary>
public enum WallSide { Exterior, Interior }

/// <summary>
/// A layer the wall builder offers: what it is, its material and its standard thickness. A coating
/// (<see cref="PerCoatInches"/> above zero) is laid in coats; its thickness is the dry film of all
/// of them, so two coats of paint are twice as thick as one.
/// </summary>
public sealed record LayerOption(string Group, string Label, string Material, double Inches, LayerFunction Function,
                                 WallSide[] Sides, double PerCoatInches = 0, int DefaultCoats = 0)
{
    public bool IsCoating => PerCoatInches > 0;

    public AssemblyLayer ToLayer(int? coats = null)
    {
        int c = IsCoating ? Math.Max(1, coats ?? DefaultCoats) : 0;
        return new AssemblyLayer(Material, (IsCoating ? c * PerCoatInches : Inches) / 12, Function)
        {
            Coats = c,
            Label = IsCoating || Label == Material ? null : WallBuilder.WithoutSize(Label),
        };
    }
}

/// <summary>
/// What a wall is built from, as the wall builder edits it: the frame (or solid core) and what sits
/// on it, from the exterior face in to the frame and from the frame in to the interior face.
/// <see cref="Build"/> turns it into the layered assembly walls are drawn with.
/// </summary>
public sealed class WallSpec
{
    public string Name { get; set; } = "";
    public FramingSpec Framing { get; set; } = new();
    /// <summary>What fills a stud cavity: an insulation material, or null for an empty cavity.</summary>
    public string? Cavity { get; set; } = "Insulation - Batt";
    /// <summary>Thickness of a block or concrete core, inches.</summary>
    public double CoreInches { get; set; } = 7.625;
    /// <summary>From the exterior face inward to the frame.</summary>
    public List<AssemblyLayer> Exterior { get; set; } = new();
    /// <summary>From the frame inward to the interior face.</summary>
    public List<AssemblyLayer> Interior { get; set; } = new();

    /// <summary>The core layer: the stud cavity (its insulation, or the studs), or the block or concrete.</summary>
    public AssemblyLayer Core()
    {
        switch (Framing.System)
        {
            case FramingSystem.WoodStud:
            case FramingSystem.SteelStud:
            {
                double depth = FramingSpec.DepthInches(Framing.System, Framing.Size) ?? 3.5;
                string fill = Cavity ?? (Framing.IsSteel ? "Steel Stud" : "Wood Stud");
                return new AssemblyLayer(fill, depth / 12, LayerFunction.Structure);
            }
            case FramingSystem.Masonry: return new AssemblyLayer("CMU", CoreInches / 12, LayerFunction.Structure);
            case FramingSystem.Concrete: return new AssemblyLayer("Concrete", CoreInches / 12, LayerFunction.Structure);
            default: return new AssemblyLayer("Default", CoreInches / 12, LayerFunction.Structure);
        }
    }

    public double ThicknessInches => (Exterior.Sum(l => l.Thickness) + Core().Thickness + Interior.Sum(l => l.Thickness)) * 12;

    public AssemblyType Build()
    {
        var a = new AssemblyType
        {
            Name = string.IsNullOrWhiteSpace(Name) ? WallBuilder.SuggestName(this) : Name.Trim(),
            Category = Category.Walls,
            Source = "Wall builder",
            Framing = Framing.Clone(),
        };
        foreach (var l in Exterior) a.Layers.Add(Copy(l));
        a.Layers.Add(Core());
        foreach (var l in Interior) a.Layers.Add(Copy(l));
        return a;
    }

    public WallSpec Clone() => new()
    {
        Name = Name, Framing = Framing.Clone(), Cavity = Cavity, CoreInches = CoreInches,
        Exterior = Exterior.Select(Copy).ToList(), Interior = Interior.Select(Copy).ToList(),
    };

    private static AssemblyLayer Copy(AssemblyLayer l) => new(l.Material, l.Thickness, l.Function) { Coats = l.Coats, Label = l.Label };
}

/// <summary>
/// The wall builder (WALL-01, WALL-03): a catalog of every layer a wall section can have, with
/// standard thicknesses, and presets to start from. Thicknesses are typical installed thicknesses;
/// paint and primer are dry film per coat.
/// </summary>
public static class WallBuilder
{
    private static readonly WallSide[] Ext = { WallSide.Exterior };
    private static readonly WallSide[] Int = { WallSide.Interior };
    private static readonly WallSide[] Both = { WallSide.Exterior, WallSide.Interior };

    /// <summary>Dry film of one coat of paint or primer (about 2 mils), inches.</summary>
    public const double PaintCoat = 0.002;

    public static readonly IReadOnlyList<LayerOption> Catalog = new LayerOption[]
    {
        // ---- sheathing
        new("Sheathing", "OSB 7/16\"", "Sheathing - OSB", 7.0 / 16, LayerFunction.Substrate, Ext),
        new("Sheathing", "OSB 1/2\"", "Sheathing - OSB", 0.5, LayerFunction.Substrate, Ext),
        new("Sheathing", "Plywood 1/2\"", "Sheathing - Plywood", 0.5, LayerFunction.Substrate, Ext),
        new("Sheathing", "Plywood 5/8\"", "Sheathing - Plywood", 5.0 / 8, LayerFunction.Substrate, Ext),
        new("Sheathing", "Gypsum sheathing 1/2\"", "Sheathing - Gypsum", 0.5, LayerFunction.Substrate, Ext),
        // ---- water and air
        new("Waterproofing", "Building paper, 2 layers Grade D", "Building Paper", 0.02, LayerFunction.Membrane, Ext),
        new("Waterproofing", "House wrap (WRB)", "House Wrap", 0.01, LayerFunction.AirBarrier, Ext),
        new("Waterproofing", "Self-adhered membrane", "Membrane - Self-Adhered", 0.04, LayerFunction.Membrane, Ext),
        new("Waterproofing", "Fluid-applied membrane", "Membrane - Fluid-Applied", 0.03, LayerFunction.Membrane, Ext),
        new("Waterproofing", "Vapor retarder, 6 mil poly", "Vapor Retarder - Poly", 0.006, LayerFunction.VaporBarrier, Both),
        // ---- continuous insulation
        new("Insulation", "Rigid foam 1\"", "Insulation - Rigid", 1, LayerFunction.Insulation, Both),
        new("Insulation", "Rigid foam 1-1/2\"", "Insulation - Rigid", 1.5, LayerFunction.Insulation, Both),
        new("Insulation", "Rigid foam 2\"", "Insulation - Rigid", 2, LayerFunction.Insulation, Both),
        new("Insulation", "Mineral wool board 1-1/2\"", "Insulation - Mineral Wool", 1.5, LayerFunction.Insulation, Both),
        // ---- gaps
        new("Air space", "Rainscreen gap 3/8\"", "Air Space", 3.0 / 8, LayerFunction.AirSpace, Ext),
        new("Air space", "Brick air space 1\"", "Air Space", 1, LayerFunction.AirSpace, Ext),
        new("Air space", "Furring space 3/4\"", "Air Space", 0.75, LayerFunction.AirSpace, Both),
        // ---- stucco
        new("Stucco", "Metal lath", "Metal Lath", 1.0 / 16, LayerFunction.Substrate, Ext),
        new("Stucco", "Stucco, 3-coat 7/8\"", "Stucco - White", 7.0 / 8, LayerFunction.Finish, Ext),
        new("Stucco", "Scratch coat 3/8\"", "Stucco - Scratch Coat", 3.0 / 8, LayerFunction.Finish, Ext),
        new("Stucco", "Brown coat 3/8\"", "Stucco - Brown Coat", 3.0 / 8, LayerFunction.Finish, Ext),
        new("Stucco", "Finish coat 1/8\"", "Stucco - Finish Coat", 1.0 / 8, LayerFunction.Finish, Ext),
        new("Stucco", "One-coat stucco 3/8\"", "Stucco - White", 3.0 / 8, LayerFunction.Finish, Ext),
        // ---- masonry
        new("Masonry", "Brick veneer 3-5/8\"", "Brick - Red", 3.625, LayerFunction.Finish, Ext),
        new("Masonry", "Thin brick 1/2\"", "Brick - Thin", 0.5, LayerFunction.Finish, Ext),
        new("Masonry", "Adhered stone veneer 1-1/2\"", "Stone Veneer", 1.5, LayerFunction.Finish, Ext),
        new("Masonry", "Full stone veneer 4\"", "Stone - Limestone", 4, LayerFunction.Finish, Ext),
        // ---- siding
        new("Siding", "Fiber cement lap 5/16\"", "Siding - Fiber Cement", 5.0 / 16, LayerFunction.Finish, Ext),
        new("Siding", "Wood lap siding 3/4\"", "Siding - Wood Lap", 0.75, LayerFunction.Finish, Ext),
        new("Siding", "Vinyl siding 1/2\"", "Siding - Vinyl", 0.5, LayerFunction.Finish, Ext),
        // ---- boards and tile
        new("Board", "Drywall 1/2\"", "Gypsum Board", 0.5, LayerFunction.Finish, Both),
        new("Board", "Drywall 5/8\" Type X", "Gypsum Board - Type X", 5.0 / 8, LayerFunction.Finish, Both),
        new("Board", "Moisture-resistant drywall 1/2\"", "Gypsum Board - Moisture Resistant", 0.5, LayerFunction.Finish, Int),
        new("Board", "Cement board 1/2\"", "Cement Board", 0.5, LayerFunction.Substrate, Both),
        new("Board", "Tile, subway 3/8\" set", "Tile - White Subway", 3.0 / 8, LayerFunction.Finish, Int),
        // ---- coatings, in coats
        new("Paint", "Primer", "Primer", 0, LayerFunction.Finish, Both, PaintCoat, 1),
        new("Paint", "Paint - Warm White", "Paint - Warm White", 0, LayerFunction.Finish, Both, PaintCoat, 2),
        new("Paint", "Paint - Sage", "Paint - Sage", 0, LayerFunction.Finish, Both, PaintCoat, 2),
        new("Paint", "Paint - Charcoal", "Paint - Charcoal", 0, LayerFunction.Finish, Both, PaintCoat, 2),
        new("Paint", "Elastomeric coating", "Paint - Elastomeric", 0, LayerFunction.Finish, Ext, 0.008, 2),
    };

    /// <summary>A label without its thickness, which is shown beside it: "Stucco, 3-coat 7/8\"" is "Stucco, 3-coat".</summary>
    public static string WithoutSize(string label) =>
        System.Text.RegularExpressions.Regex.Replace(label, @"\s*\d+(?:-\d+/\d+|/\d+|\.\d+)?""", "").Trim().TrimEnd(',');

    public static IEnumerable<LayerOption> For(WallSide side) => Catalog.Where(o => o.Sides.Contains(side));
    public static LayerOption Option(string label) => Catalog.First(o => o.Label == label);

    /// <summary>What can fill a stud cavity (null: left empty).</summary>
    public static readonly IReadOnlyList<(string label, string? material)> Cavities = new (string, string?)[]
    {
        ("Empty", null),
        ("Fiberglass batt", "Insulation - Batt"),
        ("Mineral wool batt", "Insulation - Mineral Wool"),
        ("Open-cell spray foam", "Insulation - Spray Foam Open Cell"),
        ("Closed-cell spray foam", "Insulation - Spray Foam Closed Cell"),
    };

    /// <summary>A name from what the wall is: "2x6 Wood Stud, Stucco — Slab".</summary>
    public static string SuggestName(WallSpec s)
    {
        string frame = s.Framing.System switch
        {
            FramingSystem.WoodStud => $"{s.Framing.Size} Wood Stud",
            FramingSystem.SteelStud => $"{s.Framing.Size} Steel Stud",
            FramingSystem.Masonry => $"{Views.WallSection.Inches(s.CoreInches)} CMU",
            FramingSystem.Concrete => $"{Views.WallSection.Inches(s.CoreInches)} Concrete",
            _ => "Wall",
        };
        var face = s.Exterior.FirstOrDefault(l => l.Coats == 0 && l.Function == LayerFunction.Finish) ?? s.Exterior.FirstOrDefault(l => l.Coats == 0);
        string cladding = face == null ? "" : ", " + Short(face.Label ?? face.Material);
        if (face?.Material.StartsWith("Gypsum") == true) cladding = "";
        string sits = s.Framing.IsStud ? s.Framing.Base switch
        {
            BaseConnection.SlabOnGrade => " — Slab",
            BaseConnection.RaisedFloor => " — Raised Floor",
            _ => " — Upper Floor",
        } : "";
        string kind = s.Exterior.Count == 0 || s.Exterior.All(l => l.Material.StartsWith("Gypsum") || l.Coats > 0) ? "Interior" : "Exterior";
        return $"{kind} - {frame}{cladding}{sits}";

        static string Short(string m) => m.Contains(" - ") ? m[..m.IndexOf(" - ", StringComparison.Ordinal)] : m;
    }

    /// <summary>
    /// The builder's view of an assembly: its frame (from the assembly, or recognised from its stud
    /// layer), the layers outside the core and those inside it.
    /// </summary>
    public static WallSpec FromAssembly(AssemblyType a)
    {
        var s = new WallSpec { Name = a.Name };
        int core = a.Layers.FindIndex(l => l.Function == LayerFunction.Structure);
        if (core < 0) core = a.Layers.Count > 0 ? a.Layers.Count / 2 : 0;
        var c = core < a.Layers.Count ? a.Layers[core] : new AssemblyLayer("Default", 0.5, LayerFunction.Structure);
        if (a.Framing != null) s.Framing = a.Framing.Clone();
        else if (Framing.WallFraming.StudDepth(a) is { } depth)
            s.Framing = new FramingSpec { System = FramingSystem.WoodStud, Size = Framing.WallFraming.Nominal(depth), Base = BaseConnection.SlabOnGrade };
        else
            s.Framing = new FramingSpec
            {
                System = c.Material.StartsWith("CMU", StringComparison.OrdinalIgnoreCase) || c.Material.StartsWith("Brick", StringComparison.OrdinalIgnoreCase) ? FramingSystem.Masonry
                       : c.Material.StartsWith("Concrete", StringComparison.OrdinalIgnoreCase) ? FramingSystem.Concrete : FramingSystem.None,
                Size = "",
            };
        if (s.Framing.IsStud)
            s.Cavity = c.Material.StartsWith("Insulation", StringComparison.OrdinalIgnoreCase) ? c.Material : null;
        s.CoreInches = c.Thickness * 12;
        s.Exterior = a.Layers.Take(core).Select(l => new AssemblyLayer(l.Material, l.Thickness, l.Function) { Coats = l.Coats, Label = l.Label }).ToList();
        s.Interior = a.Layers.Skip(core + 1).Select(l => new AssemblyLayer(l.Material, l.Thickness, l.Function) { Coats = l.Coats, Label = l.Label }).ToList();
        return s;
    }

    /// <summary>Changes the coats of a coating layer, keeping its thickness per coat.</summary>
    public static void SetCoats(AssemblyLayer layer, int coats)
    {
        if (layer.Coats <= 0 || coats < 1) return;
        double per = layer.Thickness / layer.Coats;
        layer.Coats = coats;
        layer.Thickness = per * coats;
    }

    /// <summary>Walls to start from.</summary>
    public static IReadOnlyList<(string name, Func<WallSpec> make)> Presets => new (string, Func<WallSpec>)[]
    {
        ("2x6 wood, 3-coat stucco, on slab", () => Spec(FramingSystem.WoodStud, "2x6", BaseConnection.SlabOnGrade, "Insulation - Batt",
            new[] { ("Stucco, 3-coat 7/8\"", 0), ("Metal lath", 0), ("Building paper, 2 layers Grade D", 0), ("OSB 7/16\"", 0) },
            new[] { ("Drywall 1/2\"", 0), ("Primer", 1), ("Paint - Warm White", 2) })),
        ("2x6 wood, fiber cement siding, raised floor", () => Spec(FramingSystem.WoodStud, "2x6", BaseConnection.RaisedFloor, "Insulation - Batt",
            new[] { ("Paint - Warm White", 2), ("Fiber cement lap 5/16\"", 0), ("Rainscreen gap 3/8\"", 0), ("House wrap (WRB)", 0), ("OSB 7/16\"", 0) },
            new[] { ("Drywall 1/2\"", 0), ("Primer", 1), ("Paint - Warm White", 2) })),
        ("2x4 wood, brick veneer, on slab", () => Spec(FramingSystem.WoodStud, "2x4", BaseConnection.SlabOnGrade, "Insulation - Batt",
            new[] { ("Brick veneer 3-5/8\"", 0), ("Brick air space 1\"", 0), ("House wrap (WRB)", 0), ("OSB 7/16\"", 0) },
            new[] { ("Drywall 1/2\"", 0), ("Primer", 1), ("Paint - Warm White", 2) })),
        ("2x4 wood interior partition", () => Spec(FramingSystem.WoodStud, "2x4", BaseConnection.SlabOnGrade, null,
            new[] { ("Paint - Warm White", 2), ("Primer", 1), ("Drywall 1/2\"", 0) },
            new[] { ("Drywall 1/2\"", 0), ("Primer", 1), ("Paint - Warm White", 2) })),
        ("3-5/8\" steel stud partition", () => Spec(FramingSystem.SteelStud, "362S162-33", BaseConnection.SlabOnGrade, "Insulation - Mineral Wool",
            new[] { ("Paint - Warm White", 2), ("Primer", 1), ("Drywall 5/8\" Type X", 0) },
            new[] { ("Drywall 5/8\" Type X", 0), ("Primer", 1), ("Paint - Warm White", 2) }, spacing: 16, topPlates: 1)),
        ("6\" steel stud, stucco, continuous insulation", () => Spec(FramingSystem.SteelStud, "600S162-43", BaseConnection.SlabOnGrade, "Insulation - Batt",
            new[] { ("Elastomeric coating", 2), ("Stucco, 3-coat 7/8\"", 0), ("Metal lath", 0), ("Rigid foam 1-1/2\"", 0), ("Fluid-applied membrane", 0), ("Gypsum sheathing 1/2\"", 0) },
            new[] { ("Drywall 5/8\" Type X", 0), ("Primer", 1), ("Paint - Warm White", 2) }, spacing: 16, topPlates: 1)),
        ("8\" CMU, stucco", () =>
        {
            var s = Spec(FramingSystem.Masonry, "", BaseConnection.SlabOnGrade, null,
                new[] { ("Elastomeric coating", 2), ("Stucco, 3-coat 7/8\"", 0) },
                new[] { ("Rigid foam 1-1/2\"", 0), ("Drywall 1/2\"", 0), ("Primer", 1), ("Paint - Warm White", 2) });
            s.CoreInches = 7.625;
            return s;
        }),
    };

    private static WallSpec Spec(FramingSystem system, string size, BaseConnection on, string? cavity,
                                 (string option, int coats)[] exterior, (string option, int coats)[] interior,
                                 double spacing = 16, int topPlates = 2)
    {
        var s = new WallSpec
        {
            Framing = new FramingSpec { System = system, Size = size, Base = on, Spacing = spacing, TopPlates = topPlates },
            Cavity = cavity,
            CoreInches = system == FramingSystem.Concrete ? 8 : 7.625,
        };
        s.Exterior = exterior.Select(x => Option(x.option).ToLayer(x.coats == 0 ? null : x.coats)).ToList();
        s.Interior = interior.Select(x => Option(x.option).ToLayer(x.coats == 0 ? null : x.coats)).ToList();
        s.Name = SuggestName(s);
        return s;
    }

    /// <summary>
    /// Saves a built assembly into the project, replacing one of the same name, and adds any
    /// materials it uses that the project does not have yet.
    /// </summary>
    public static AssemblyType SaveTo(Project p, WallSpec spec)
    {
        var a = spec.Build();
        int i = p.Assemblies.FindIndex(x => x.Name.Equals(a.Name, StringComparison.OrdinalIgnoreCase));
        if (i >= 0) p.Assemblies[i] = a; else p.Assemblies.Add(a);
        StandardMaterials.EnsureIn(p, a.Layers.Select(l => l.Material).Concat(new[] { "Steel Stud", "Wood Stud", "Wood - Pressure Treated", "Wood - Pine" }));
        return a;
    }
}
