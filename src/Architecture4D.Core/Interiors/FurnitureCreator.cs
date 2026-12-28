using Architecture4D.Core.Families;
using Architecture4D.Core.Model;
using Architecture4D.Core.Parameters;

namespace Architecture4D.Core.Interiors;

/// <summary>
/// Builds custom furniture, millwork and equipment families on the fly (ID-03). The result is an
/// ordinary <see cref="FamilyDefinition"/>: it schedules, exports to IFC and glTF, and can be saved
/// to the office library or kept in the project, exactly like a shipped family.
///
/// <code>
/// var bench = FurnitureCreator.Start("Entry Bench", Category.Furniture)
///     .Length("Length", "48\"").Length("Depth", "16\"").Length("Height", "18\"")
///     .Material("Wood", "Wood - Oak")
///     .Box("Seat", "=Wood", x: "-Length/2", y: "-Depth/2", z: "Height - 1.5\"", sx: "Length", sy: "Depth", sz: "1.5\"", cut: true)
///     .Box("Leg", "=Wood", x: "-Length/2 + 2\" + i*(Length - 5.5\")", y: "-Depth/2 + 1\"", z: "0", sx: "1.5\"", sy: "Depth - 2\"", sz: "Height - 1.5\"", repeat: "2")
///     .Type("48\"").Type("60\"", ("Length", "60\""))
///     .Build();
/// </code>
/// </summary>
public sealed class FurnitureCreator
{
    private readonly FamilyDefinition _f;

    private FurnitureCreator(string name, Category cat)
    {
        _f = new FamilyDefinition { Name = name, Category = cat, Source = "Created in Architecture 4D", Status = "Draft" };
    }

    public static FurnitureCreator Start(string name, Category category = Category.Furniture) => new(name, category);

    /// <summary>Starts from a copy of an existing family, to customise it without touching the original (FAM-02).</summary>
    public static FurnitureCreator From(FamilyDefinition source, string newName)
    {
        var copy = FamilyDefinition.FromJson(source.ToJson());
        copy.Name = newName;
        copy.Source = $"Derived from {source.Name} v{source.Version}";
        copy.Status = "Draft";
        copy.Version = 1;
        var fc = new FurnitureCreator(newName, copy.Category);
        fc._f.Parameters = copy.Parameters; fc._f.Types = copy.Types; fc._f.Parts = copy.Parts; fc._f.Plan = copy.Plan;
        fc._f.Light = copy.Light; fc._f.Opening = copy.Opening; fc._f.Host = copy.Host; fc._f.Tags = copy.Tags;
        fc._f.Description = copy.Description; fc._f.Source = copy.Source;
        return fc;
    }

    public FurnitureCreator Describe(string text, params string[] tags) { _f.Description = text; _f.Tags.AddRange(tags); return this; }
    public FurnitureCreator Manufacturer(string name) { _f.Manufacturer = name; return this; }

    public FurnitureCreator Param(string name, ParamKind kind, string @default, bool isType = true, string group = "Dimensions")
    {
        _f.Parameters.RemoveAll(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        _f.Parameters.Add(new ParameterDef(name, kind, @default, isType, group: group));
        return this;
    }
    public FurnitureCreator Length(string name, string @default, bool isType = true) => Param(name, ParamKind.Length, @default, isType);
    public FurnitureCreator Material(string name, string @default) => Param(name, ParamKind.Material, @default, true, "Materials");
    public FurnitureCreator Count(string name, int @default) => Param(name, ParamKind.Integer, @default.ToString(), true, "Construction");
    public FurnitureCreator Flag(string name, bool @default) => Param(name, ParamKind.Boolean, @default ? "true" : "false", true, "Construction");
    public FurnitureCreator Computed(string name, ParamKind kind, string formula)
    {
        _f.Parameters.RemoveAll(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        _f.Parameters.Add(new ParameterDef(name, kind, formula: formula, group: "Computed"));
        return this;
    }

    public FurnitureCreator Box(string name, string material, string x, string y, string z, string sx, string sy, string sz,
                                string? repeat = null, string? visible = null, string? rotZ = null, bool cut = false)
    {
        _f.Parts.Add(new FamilyPart
        {
            Name = name, Shape = "box", Material = material, X = x, Y = y, Z = z, Sx = sx, Sy = sy, Sz = sz,
            Repeat = repeat, Visible = visible, RotZ = rotZ, Cut = cut,
        });
        return this;
    }

    public FurnitureCreator Cylinder(string name, string material, string x, string y, string z, string radius, string height,
                                     string axis = "z", string? repeat = null, string? visible = null)
    {
        _f.Parts.Add(new FamilyPart { Name = name, Shape = "cylinder", Material = material, X = x, Y = y, Z = z, Radius = radius, Height = height, Axis = axis, Repeat = repeat, Visible = visible });
        return this;
    }

    public FurnitureCreator Type(string name, params (string param, string value)[] values)
    {
        _f.Types[name] = values.ToDictionary(v => v.param, v => (object?)v.value, StringComparer.OrdinalIgnoreCase);
        return this;
    }

    /// <summary>
    /// Checks every type: all formulas resolve, no circular references, every part has a size. A
    /// family that fails is not returned (FAM-02 validation).
    /// </summary>
    public FamilyDefinition Build()
    {
        if (_f.Types.Count == 0) _f.Types["Default"] = new Dictionary<string, object?>();
        var problems = Validate(_f);
        if (problems.Count > 0) throw new InvalidOperationException($"component '{_f.Name}' is not valid: " + string.Join("; ", problems));
        return _f;
    }

    public static List<string> Validate(FamilyDefinition f)
    {
        var problems = new List<string>();
        if (string.IsNullOrWhiteSpace(f.Name)) problems.Add("it has no name");
        if (f.Parts.Count == 0) problems.Add("it has no parts");
        foreach (var (typeName, _) in f.Types)
        {
            var ctx = new Dictionary<string, object> { ["HostThickness"] = 0.5, ["HostHeight"] = 9.0, ["LevelHeight"] = 10.0 };
            var r = f.Resolve(typeName, null, ctx);
            foreach (var i in r.Issues) problems.Add($"type '{typeName}': {i.Parameter}: {i.Message}");
            var g = new ElementGeometry();
            FamilyGeometry.Build(f, r, Geometry.Mat4.Identity, g, Guid.Empty);
            foreach (var w in g.Warnings) problems.Add($"type '{typeName}': {w}");
            if (g.Meshes.Count == 0) problems.Add($"type '{typeName}' produces no solid");
        }
        return problems;
    }

    // ----------------------------------------------------------------- templates

    /// <summary>A parametric table: any size, leg inset, top thickness and materials.</summary>
    public static FamilyDefinition Table(string name, string length = "60\"", string width = "30\"", string height = "30\"", string top = "Wood - Oak", string legs = "Wood - Oak") =>
        Start(name).Describe("Custom table", "table", "custom")
            .Length("Length", length).Length("Width", width).Length("Height", height)
            .Length("Top Thickness", "1 1/4\"").Length("Leg Size", "2 1/2\"").Length("Leg Inset", "2\"")
            .Material("Top Material", top).Material("Leg Material", legs)
            .Box("Top", "=Top Material", "-Length/2", "-Width/2", "Height - [Top Thickness]", "Length", "Width", "[Top Thickness]", cut: true)
            .Box("Leg", "=Leg Material", "-Length/2 + [Leg Inset] + mod(i,2)*(Length - 2*[Leg Inset] - [Leg Size])",
                 "-Width/2 + [Leg Inset] + rounddown(i/2)*(Width - 2*[Leg Inset] - [Leg Size])", "0",
                 "[Leg Size]", "[Leg Size]", "Height - [Top Thickness]", repeat: "4", cut: true)
            .Build();

    /// <summary>Built-in shelving or a media wall: bays across, shelves up, optional doors on the lower section.</summary>
    public static FamilyDefinition BuiltIn(string name, string width = "96\"", string height = "96\"", string depth = "16\"", int bays = 3, int shelves = 5,
                                           string material = "Melamine - White", bool lowerDoors = true) =>
        Start(name, Category.Casework).Describe("Custom built-in shelving", "built-in", "millwork", "shelving", "custom")
            .Length("Width", width).Length("Height", height).Length("Depth", depth).Length("Board", "3/4\"")
            .Length("Base Height", "30\"")
            .Count("Bays", bays).Count("Shelves", shelves).Flag("Lower Doors", lowerDoors)
            .Material("Material", material).Material("Door Material", "MDF - Painted Navy")
            .Computed("Bay Width", ParamKind.Length, "(Width - Board) / Bays")
            .Computed("Shelf Spacing", ParamKind.Length, "(Height - [Base Height] - Board) / (Shelves + 1)")
            .Box("Divider", "=Material", "-Width/2 + i*[Bay Width]", "-Depth/2", "0", "Board", "Depth", "Height", repeat: "Bays + 1", cut: true)
            .Box("Top", "=Material", "-Width/2", "-Depth/2", "Height - Board", "Width", "Depth", "Board", cut: true)
            .Box("Base Deck", "=Material", "-Width/2", "-Depth/2", "[Base Height]", "Width", "Depth", "Board", cut: true)
            .Box("Shelf", "=Material", "-Width/2 + Board + mod(i, Bays)*[Bay Width]", "-Depth/2 + 1/4\"",
                 "[Base Height] + (rounddown(i / Bays) + 1)*[Shelf Spacing]", "[Bay Width] - Board", "Depth - 1/2\"", "Board",
                 repeat: "Bays * Shelves", cut: true)
            .Box("Back", "=Material", "-Width/2", "Depth/2 - 1/4\"", "0", "Width", "1/4\"", "Height", cut: true)
            .Box("Door", "=Door Material", "-Width/2 + 1/8\" + i*[Bay Width]", "-Depth/2 - 3/4\"", "4\"", "[Bay Width] - 1/8\"", "3/4\"", "[Base Height] - 4\"",
                 repeat: "Bays", visible: "[Lower Doors]", cut: true)
            .Build();

    /// <summary>An upholstered bench or banquette with a given seat height and depth.</summary>
    public static FamilyDefinition Banquette(string name, string length = "72\"", string depth = "22\"", string fabric = "Fabric - Slate") =>
        Start(name).Describe("Custom banquette", "bench", "banquette", "seating", "custom")
            .Length("Length", length).Length("Depth", depth).Length("Seat Height", "18\"").Length("Back Height", "36\"")
            .Material("Fabric", fabric).Material("Base", "Wood - Walnut")
            .Box("Plinth", "=Base", "-Length/2", "-Depth/2 + 2\"", "0", "Length", "Depth - 2\"", "4\"")
            .Box("Seat Box", "=Fabric", "-Length/2", "-Depth/2", "4\"", "Length", "Depth", "[Seat Height] - 4\"")
            .Box("Back", "=Fabric", "-Length/2", "Depth/2 - 4\"", "[Seat Height]", "Length", "4\"", "[Back Height] - [Seat Height]")
            .Build();
}
