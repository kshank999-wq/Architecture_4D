using Architecture4D.Core.Families;
using Architecture4D.Core.Parameters;

namespace Architecture4D.Core.Openings;

/// <summary>A catalog entry in the creator's right-hand panel (§3): what it is, and how to make a fresh design from it.</summary>
public sealed record OpeningPreset(string Id, string Name, OpeningKind Kind, string Group, string[] Tags, Func<OpeningAssembly> Assembly,
                                   IReadOnlyDictionary<string, string> Values)
{
    public bool Matches(string text) =>
        text.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w =>
            Name.Contains(w, StringComparison.OrdinalIgnoreCase) || Group.Contains(w, StringComparison.OrdinalIgnoreCase) ||
            Tags.Any(t => t.Contains(w, StringComparison.OrdinalIgnoreCase)));
}

/// <summary>
/// The parameters every creator-made door or window carries, and the built-in presets (§4, §5). Lengths are feet,
/// the program's canonical unit (the spec's "canonical metres" is met by the units layer converting on display);
/// defaults are typed the way a user types them.
/// </summary>
public static class OpeningPresets
{
    private const string Frame = "Frame", Leaf = "Leaf", Glazing = "Glazing", Trim = "Trim", Mat = "Materials", Cons = "Constraints";

    /// <summary>The parameter set for a kind, with the creator's defaults. Type parameters unless noted.</summary>
    public static List<ParameterDef> Parameters(OpeningKind kind)
    {
        var p = new List<ParameterDef>();
        void L(string n, string d, string g = "Dimensions", double? min = null, double? max = null, bool type = true) =>
            p.Add(new ParameterDef(n, ParamKind.Length, d, type, null, g, min, max));
        void N(string n, ParamKind k, string d, string g, double? min = null, double? max = null, bool type = true) =>
            p.Add(new ParameterDef(n, k, d, type, null, g, min, max));
        void M(string n, string d) => p.Add(new ParameterDef(n, ParamKind.Material, d, true, null, Mat));

        if (kind == OpeningKind.Door)
        {
            L("Width", "36\"", min: 1, max: 12);
            L("Height", "80\"", min: 4, max: 12);
            L("Frame Width", "3/4\"", Frame, 1.0 / 48, 1);
            L("Frame Depth", "4 9/16\"", Frame, 1.0 / 12, 2);
            L("Casing Width", "3 1/2\"", Trim, 0, 1);
            L("Casing Thickness", "11/16\"", Trim, 0, 0.25);
            L("Reveal", "1/4\"", Trim, 0, 0.1);
            L("Threshold Height", "1/2\"", Frame, 0, 0.25);
            L("Transom Height", "0", Frame, 0, 4);
            L("Sidelight Width", "0", Frame, 0, 3);
            L("Leaf Thickness", "1 3/4\"", Leaf, 1.0 / 12, 0.5);
            L("Clearance", "1/8\"", Leaf, 0, 0.1);
            L("Stile Width", "4 1/2\"", Leaf, 1.0 / 12, 1);
            L("Rail Width", "4 1/2\"", Leaf, 1.0 / 12, 1);
            L("Bottom Rail Width", "8\"", Leaf, 1.0 / 12, 2);
            L("Panel Recess", "1/4\"", Leaf, 0, 0.1);
            L("Panel Bevel", "1 1/2\"", Leaf, 0, 0.5);
            L("Louver Pitch", "1 1/2\"", Leaf, 0.05, 0.5);
            N("Leaf Split", ParamKind.Number, "0.5", Leaf, 0.1, 0.9);
            N("Leaf Count", ParamKind.Integer, "4", Leaf, 2, 8);
            N("Swing Angle", ParamKind.Angle, "90", Cons, 1, 180, type: false);
            N("Swing Out", ParamKind.Boolean, "false", Cons, type: false);
            M("Frame Material", "Paint - Warm White");
            M("Casing Material", "Paint - Warm White");
            M("Leaf Material", "Wood - Oak");
            M("Glass Material", "Glass");
            M("Hardware Material", "Stainless Steel");
            M("Threshold Material", "Aluminum - Clear");
            p.Add(new ParameterDef("Rough Width", ParamKind.Length, null, true,
                "Width + 2*[Frame Width] + if([Sidelight Width] > 0, 2*([Sidelight Width] + [Frame Width]), 0) + 1/2\"", Frame));
            p.Add(new ParameterDef("Rough Height", ParamKind.Length, null, true,
                "Height + [Frame Width] + if([Transom Height] > 0, [Frame Width] + [Transom Height], 0) + 1/4\"", Frame));
        }
        else
        {
            L("Width", "36\"", min: 0.5, max: 16);
            L("Height", "48\"", min: 0.5, max: 12);
            L("Sill Height", "36\"", Cons, -1, 20, type: false);
            L("Frame Width", "2\"", Frame, 1.0 / 24, 1);
            L("Frame Depth", "4 1/2\"", Frame, 1.0 / 12, 2);
            L("Sash Width", "2\"", Frame, 1.0 / 24, 1);
            L("Meeting Rail Width", "1 1/4\"", Frame, 1.0 / 24, 0.5);
            L("Sash Thickness", "1 1/2\"", Frame, 1.0 / 24, 0.3);
            L("Mullion Width", "2\"", Frame, 1.0 / 24, 1);
            L("Transom Height", "0", Frame, 0, 6);
            N("Units", ParamKind.Integer, "1", Frame, 1, 8);
            N("Meeting Rail Height", ParamKind.Number, "0.5", Frame, 0.2, 0.8);
            L("Arch Rise", "8\"", Frame, 0, 8);
            N("Arch Rise Ratio", ParamKind.Number, "0.2", Frame, 0, 0.5);
            N("Grille Columns", ParamKind.Integer, "3", Glazing, 1, 20);
            N("Grille Rows", ParamKind.Integer, "1", Glazing, 1, 20);
            L("Muntin Width", "3/4\"", Glazing, 1.0 / 48, 0.25);
            L("Prairie Offset", "4\"", Glazing, 0, 1);
            L("Glass Thickness", "7/8\"", Glazing, 1.0 / 48, 0.2);
            N("Glass Layers", ParamKind.Integer, "2", Glazing, 1, 3);
            L("Casing Width", "3 1/2\"", Trim, 0, 1);
            L("Casing Thickness", "11/16\"", Trim, 0, 0.25);
            L("Sill Depth", "1 1/2\"", Trim, 0, 1);
            L("Sill Thickness", "1 1/2\"", Trim, 1.0 / 24, 0.5);
            N("Sill Slope", ParamKind.Angle, "8", Trim, 0, 30);
            L("Sill Horn", "1\"", Trim, 0, 0.5);
            L("Stool Depth", "1 1/2\"", Trim, 0, 1);
            L("Apron Height", "3 1/2\"", Trim, 0, 1);
            M("Frame Material", "Paint - Warm White");
            M("Sash Material", "Paint - Warm White");
            M("Casing Material", "Paint - Warm White");
            M("Sill Material", "Paint - Warm White");
            M("Glass Material", "Glass");
            M("Hardware Material", "Aluminum - Anodized Black");
            p.Add(new ParameterDef("Head Height", ParamKind.Length, null, false, "[Sill Height] + Height", Cons));
        }
        return p;
    }

    private static Dictionary<string, string> V(params (string k, string v)[] kv) =>
        kv.ToDictionary(x => x.k, x => x.v, StringComparer.OrdinalIgnoreCase);

    private static List<List<CellFill>> Grid(params CellFill[][] rows) => rows.Select(r => r.ToList()).ToList();
    private static CellFill[] Row(CellFill f, int n) => Enumerable.Repeat(f, n).ToArray();

    /// <summary>A full-glass aluminum storefront door: push bar or pull, closer, pivots or butt hinges, threshold, no casing.</summary>
    private static OpeningAssembly StorefrontDoor(HardwareKind latch, bool pair = false) => new()
    {
        Kind = OpeningKind.Door, DoorOperation = pair ? DoorOperation.DoubleHinged : DoorOperation.SingleHinged,
        Casing = false, ExteriorCasing = false, Threshold = true, Cells = Grid(Row(CellFill.Glass, 1)),
        Hardware = new()
        {
            latch == HardwareKind.PushBar
                ? new HardwareItem { Kind = HardwareKind.PushBar, Anchor = HardwareAnchor.LatchEdge, Along = "40\"", Inset = "0", Face = HardwareFace.Interior }
                : new HardwareItem { Kind = HardwareKind.Pull, Anchor = HardwareAnchor.LatchEdge, Along = "40\"", Inset = "1 1/2\"" },
            new HardwareItem { Kind = HardwareKind.Pull, Anchor = HardwareAnchor.LatchEdge, Along = "40\"", Inset = "1 1/2\"", Face = HardwareFace.Exterior },
            new HardwareItem { Kind = HardwareKind.Closer, Anchor = HardwareAnchor.LeafTop, Along = "3\"", Inset = "0", Face = HardwareFace.Interior },
            new HardwareItem { Kind = HardwareKind.Lock, Anchor = HardwareAnchor.LatchEdge, Along = "44\"", Inset = "1\"" },
            new HardwareItem { Kind = HardwareKind.Hinge, Anchor = HardwareAnchor.HingeEdge, Along = "0", Inset = "0", Count = 3, Face = HardwareFace.Exterior },
        },
    };

    private static Dictionary<string, string> StorefrontValues(string stile, string rail, string bottomRail, string width = "36\"", string transom = "0") => V(
        ("Width", width), ("Height", "84\""), ("Frame Width", "2\""), ("Frame Depth", "4 1/2\""), ("Stile Width", stile), ("Rail Width", rail),
        ("Bottom Rail Width", bottomRail), ("Leaf Thickness", "1 3/4\""), ("Transom Height", transom), ("Casing Width", "0"),
        ("Leaf Material", "Aluminum - Clear"), ("Frame Material", "Aluminum - Clear"), ("Hardware Material", "Stainless Steel"), ("Threshold Material", "Aluminum - Clear"));

    private static List<HardwareItem> DoorHardware(HardwareKind latch = HardwareKind.Lever, int hinges = 3) => new()
    {
        new HardwareItem { Kind = latch, Anchor = HardwareAnchor.LatchEdge, Along = "36\"", Inset = "2 3/4\"" },
        new HardwareItem { Kind = HardwareKind.Hinge, Anchor = HardwareAnchor.HingeEdge, Along = "0", Inset = "0", Count = hinges, Face = HardwareFace.Exterior },
    };

    public static IReadOnlyList<OpeningPreset> All { get; } = new List<OpeningPreset>
    {
        // ---- doors ----
        new("door-flush", "Flush", OpeningKind.Door, "Doors", new[] { "slab", "hinged", "interior" },
            () => new OpeningAssembly { Kind = OpeningKind.Door, Hardware = DoorHardware() }, V()),
        new("door-2-panel", "Two Panel", OpeningKind.Door, "Doors", new[] { "panel", "hinged", "traditional" },
            () => new OpeningAssembly { Kind = OpeningKind.Door, PanelStyle = PanelStyle.Raised, Cells = Grid(Row(CellFill.Panel, 1), Row(CellFill.Panel, 1)), RowWeights = new() { 1, 1 }, Hardware = DoorHardware() }, V()),
        new("door-4-panel", "Four Panel", OpeningKind.Door, "Doors", new[] { "panel", "hinged", "traditional" },
            () => new OpeningAssembly { Kind = OpeningKind.Door, PanelStyle = PanelStyle.Raised, Cells = Grid(Row(CellFill.Panel, 2), Row(CellFill.Panel, 2)), RowWeights = new() { 1, 1 }, Hardware = DoorHardware() }, V()),
        new("door-6-panel", "Six Panel", OpeningKind.Door, "Doors", new[] { "panel", "hinged", "colonial", "traditional" },
            () => new OpeningAssembly { Kind = OpeningKind.Door, PanelStyle = PanelStyle.Raised, Cells = Grid(Row(CellFill.Panel, 2), Row(CellFill.Panel, 2), Row(CellFill.Panel, 2)), RowWeights = new() { 1.6, 1.6, 1 }, Hardware = DoorHardware() }, V()),
        new("door-half-glass", "Half Glass", OpeningKind.Door, "Doors", new[] { "glazed", "hinged", "exterior" },
            () => new OpeningAssembly { Kind = OpeningKind.Door, PanelStyle = PanelStyle.Raised, Threshold = true, Cells = Grid(Row(CellFill.Panel, 2), Row(CellFill.Glass, 1)), RowWeights = new() { 1, 1.2 }, Hardware = DoorHardware(HardwareKind.Lever) }, V()),
        new("door-full-glass", "Full Glass", OpeningKind.Door, "Doors", new[] { "glazed", "hinged", "exterior", "lite" },
            () => new OpeningAssembly { Kind = OpeningKind.Door, Threshold = true, Cells = Grid(Row(CellFill.Glass, 1)), Hardware = DoorHardware() }, V()),
        new("door-french", "French Pair", OpeningKind.Door, "Doors", new[] { "glazed", "double", "pair", "french" },
            () => new OpeningAssembly { Kind = OpeningKind.Door, DoorOperation = DoorOperation.DoubleHinged, Threshold = true, Cells = Grid(Row(CellFill.Glass, 1)), Hardware = DoorHardware() }, V(("Width", "60\""), ("Stile Width", "4\""))),
        new("door-double-panel", "Double Panel Pair", OpeningKind.Door, "Doors", new[] { "panel", "double", "pair" },
            () => new OpeningAssembly { Kind = OpeningKind.Door, DoorOperation = DoorOperation.DoubleHinged, PanelStyle = PanelStyle.Raised, Cells = Grid(Row(CellFill.Panel, 1), Row(CellFill.Panel, 1)), RowWeights = new() { 1, 1 }, Hardware = DoorHardware() }, V(("Width", "60\""))),
        new("door-louvered", "Louvered", OpeningKind.Door, "Doors", new[] { "louver", "closet", "hinged" },
            () => new OpeningAssembly { Kind = OpeningKind.Door, Cells = Grid(Row(CellFill.Louver, 1), Row(CellFill.Louver, 1)), RowWeights = new() { 1, 1 }, Hardware = DoorHardware(HardwareKind.Knob, 2) }, V(("Width", "30\""))),
        new("door-sliding-glass", "Sliding Glass", OpeningKind.Door, "Doors", new[] { "sliding", "patio", "glazed", "exterior" },
            () => new OpeningAssembly { Kind = OpeningKind.Door, DoorOperation = DoorOperation.Sliding, Threshold = true, Cells = Grid(Row(CellFill.Glass, 1)), Hardware = new() { new HardwareItem { Kind = HardwareKind.Pull, Along = "38\"", Inset = "2\"" } } },
            V(("Width", "72\""), ("Stile Width", "3\""), ("Rail Width", "3\""), ("Bottom Rail Width", "4\""), ("Leaf Material", "Aluminum - Clear"))),
        new("door-pocket", "Pocket", OpeningKind.Door, "Doors", new[] { "pocket", "sliding", "interior" },
            () => new OpeningAssembly { Kind = OpeningKind.Door, DoorOperation = DoorOperation.Pocket, Hardware = new() { new HardwareItem { Kind = HardwareKind.Pull, Along = "36\"", Inset = "1 1/2\"" } } }, V(("Width", "32\""))),
        new("door-bifold", "Bifold", OpeningKind.Door, "Doors", new[] { "bifold", "closet", "folding" },
            () => new OpeningAssembly { Kind = OpeningKind.Door, DoorOperation = DoorOperation.Bifold, Casing = true, Cells = Grid(Row(CellFill.Panel, 1), Row(CellFill.Panel, 1)), RowWeights = new() { 1, 1 } },
            V(("Width", "48\""), ("Leaf Count", "4"), ("Stile Width", "2 1/2\""), ("Rail Width", "2 1/2\""), ("Bottom Rail Width", "3\""), ("Leaf Thickness", "1 1/8\""))),
        new("door-arched-entry", "Arched Entry", OpeningKind.Door, "Doors", new[] { "arched", "entry", "exterior" },
            () => new OpeningAssembly { Kind = OpeningKind.Door, Shape = OpeningShape.RoundTop, PanelStyle = PanelStyle.Raised, Threshold = true, Cells = Grid(Row(CellFill.Panel, 2), Row(CellFill.Glass, 1)), RowWeights = new() { 1, 1.4 }, Hardware = DoorHardware(HardwareKind.Handle) },
            V(("Height", "96\""))),

        // ---- storefront and commercial doors: aluminum stiles, full glass, push bar or pull, closer, no casing ----
        new("door-sf-narrow", "Storefront Narrow Stile", OpeningKind.Door, "Storefront", new[] { "storefront", "commercial", "aluminum", "glazed", "narrow" },
            () => StorefrontDoor(HardwareKind.Pull), StorefrontValues("2 1/8\"", "2 1/4\"", "4\"")),
        new("door-sf-medium", "Storefront Medium Stile", OpeningKind.Door, "Storefront", new[] { "storefront", "commercial", "aluminum", "glazed", "medium" },
            () => StorefrontDoor(HardwareKind.PushBar), StorefrontValues("3 1/2\"", "3 1/2\"", "6 1/2\"")),
        new("door-sf-wide", "Storefront Wide Stile", OpeningKind.Door, "Storefront", new[] { "storefront", "commercial", "aluminum", "glazed", "wide", "ada" },
            () => StorefrontDoor(HardwareKind.PushBar), StorefrontValues("5\"", "5\"", "10\"")),
        new("door-sf-pair", "Storefront Pair", OpeningKind.Door, "Storefront", new[] { "storefront", "commercial", "aluminum", "pair", "double" },
            () => StorefrontDoor(HardwareKind.PushBar, pair: true), StorefrontValues("3 1/2\"", "3 1/2\"", "6 1/2\"", width: "72\"")),
        new("door-sf-transom", "Storefront with Transom", OpeningKind.Door, "Storefront", new[] { "storefront", "commercial", "aluminum", "transom" },
            () => StorefrontDoor(HardwareKind.PushBar), StorefrontValues("3 1/2\"", "3 1/2\"", "6 1/2\"", transom: "24\"")),
        new("door-sf-pair-transom", "Storefront Pair with Transom", OpeningKind.Door, "Storefront", new[] { "storefront", "commercial", "aluminum", "pair", "transom" },
            () => StorefrontDoor(HardwareKind.PushBar, pair: true), StorefrontValues("3 1/2\"", "3 1/2\"", "6 1/2\"", width: "72\"", transom: "24\"")),
        new("door-hollow-metal", "Hollow Metal", OpeningKind.Door, "Storefront", new[] { "commercial", "steel", "hollow metal", "service" },
            () => new OpeningAssembly { Kind = OpeningKind.Door, Casing = false, ExteriorCasing = false, Threshold = true,
                Hardware = new() { new HardwareItem { Kind = HardwareKind.Lever, Along = "38\"", Inset = "2 3/4\"" }, new HardwareItem { Kind = HardwareKind.Closer, Anchor = HardwareAnchor.LeafTop, Along = "3\"", Inset = "0", Face = HardwareFace.Interior },
                                   new HardwareItem { Kind = HardwareKind.Hinge, Anchor = HardwareAnchor.HingeEdge, Along = "0", Inset = "0", Count = 3, Face = HardwareFace.Exterior }, new HardwareItem { Kind = HardwareKind.KickPlate, Anchor = HardwareAnchor.LeafBottom, Along = "0", Inset = "0" } } },
            V(("Frame Width", "2\""), ("Frame Depth", "5 3/4\""), ("Leaf Material", "Steel - Painted"), ("Frame Material", "Steel - Painted"))),

        // ---- windows ----
        new("win-fixed", "Fixed", OpeningKind.Window, "Windows", new[] { "fixed", "picture" },
            () => new OpeningAssembly { Kind = OpeningKind.Window, WindowOperation = WindowOperation.Fixed, Sill = true, Stool = true, Apron = true }, V()),
        new("win-picture", "Picture", OpeningKind.Window, "Windows", new[] { "picture", "fixed", "large" },
            () => new OpeningAssembly { Kind = OpeningKind.Window, WindowOperation = WindowOperation.Picture, Sill = true, Stool = true, Apron = true }, V(("Width", "72\""), ("Height", "60\""), ("Sill Height", "24\""))),
        new("win-single-hung", "Single Hung", OpeningKind.Window, "Windows", new[] { "hung", "operable" },
            () => new OpeningAssembly { Kind = OpeningKind.Window, WindowOperation = WindowOperation.SingleHung, Sill = true, Stool = true, Apron = true, Hardware = new() { new HardwareItem { Kind = HardwareKind.SashLock } } }, V()),
        new("win-double-hung", "Double Hung", OpeningKind.Window, "Windows", new[] { "hung", "operable", "traditional" },
            () => new OpeningAssembly { Kind = OpeningKind.Window, WindowOperation = WindowOperation.DoubleHung, Sill = true, Stool = true, Apron = true, Hardware = new() { new HardwareItem { Kind = HardwareKind.SashLock } } }, V(("Height", "60\""))),
        new("win-double-hung-colonial", "Double Hung Colonial", OpeningKind.Window, "Windows", new[] { "hung", "grille", "colonial" },
            () => new OpeningAssembly { Kind = OpeningKind.Window, WindowOperation = WindowOperation.DoubleHung, Grille = GrillePattern.Rectangular, Sill = true, Stool = true, Apron = true, Hardware = new() { new HardwareItem { Kind = HardwareKind.SashLock } } },
            V(("Height", "60\""), ("Grille Columns", "3"), ("Grille Rows", "2"))),
        new("win-casement", "Casement", OpeningKind.Window, "Windows", new[] { "casement", "crank", "operable" },
            () => new OpeningAssembly { Kind = OpeningKind.Window, WindowOperation = WindowOperation.Casement, Sill = true, Stool = true, Apron = true, Hardware = new() { new HardwareItem { Kind = HardwareKind.Crank }, new HardwareItem { Kind = HardwareKind.Screen } } }, V(("Width", "24\""))),
        new("win-awning", "Awning", OpeningKind.Window, "Windows", new[] { "awning", "crank" },
            () => new OpeningAssembly { Kind = OpeningKind.Window, WindowOperation = WindowOperation.Awning, Sill = true, Hardware = new() { new HardwareItem { Kind = HardwareKind.Crank } } }, V(("Height", "24\""), ("Sill Height", "60\""))),
        new("win-hopper", "Hopper", OpeningKind.Window, "Windows", new[] { "hopper", "basement" },
            () => new OpeningAssembly { Kind = OpeningKind.Window, WindowOperation = WindowOperation.Hopper, Sill = true }, V(("Width", "32\""), ("Height", "16\""), ("Sill Height", "84\""))),
        new("win-slider", "Slider", OpeningKind.Window, "Windows", new[] { "slider", "sliding", "operable" },
            () => new OpeningAssembly { Kind = OpeningKind.Window, WindowOperation = WindowOperation.Slider, Sill = true, Stool = true, Apron = true, Hardware = new() { new HardwareItem { Kind = HardwareKind.Track } } }, V(("Width", "60\""), ("Height", "36\""), ("Sill Height", "42\""))),
        new("win-twin-casement", "Twin Casement", OpeningKind.Window, "Windows", new[] { "casement", "mulled", "assembly" },
            () => new OpeningAssembly { Kind = OpeningKind.Window, WindowOperation = WindowOperation.Casement, Sill = true, Stool = true, Apron = true, Hardware = new() { new HardwareItem { Kind = HardwareKind.Crank } } }, V(("Width", "48\""), ("Units", "2"))),
        new("win-transom", "Transom", OpeningKind.Window, "Windows", new[] { "transom", "fixed" },
            () => new OpeningAssembly { Kind = OpeningKind.Window, WindowOperation = WindowOperation.Fixed, Casing = true }, V(("Height", "12\""), ("Sill Height", "84\""))),
        new("win-arched", "Arched", OpeningKind.Window, "Windows", new[] { "arched", "segmental", "fixed" },
            () => new OpeningAssembly { Kind = OpeningKind.Window, Shape = OpeningShape.Arch, WindowOperation = WindowOperation.Fixed, Sill = true, Stool = true, Apron = true }, V(("Height", "60\""))),
        new("win-round-top", "Round Top", OpeningKind.Window, "Windows", new[] { "arched", "half round", "fixed" },
            () => new OpeningAssembly { Kind = OpeningKind.Window, Shape = OpeningShape.RoundTop, WindowOperation = WindowOperation.Fixed, Sill = true }, V(("Height", "60\""))),
        new("win-round", "Round", OpeningKind.Window, "Windows", new[] { "round", "circle", "oculus" },
            () => new OpeningAssembly { Kind = OpeningKind.Window, Shape = OpeningShape.Round, WindowOperation = WindowOperation.Fixed, Casing = true }, V(("Width", "30\""), ("Sill Height", "60\""))),
    };

    public static OpeningPreset? Find(string idOrName) =>
        All.FirstOrDefault(p => p.Id.Equals(idOrName, StringComparison.OrdinalIgnoreCase) || p.Name.Equals(idOrName, StringComparison.OrdinalIgnoreCase));

    public static IEnumerable<OpeningPreset> Search(string text, OpeningKind? kind = null) =>
        All.Where(p => (kind == null || p.Kind == kind) && p.Matches(text));

    /// <summary>The materials the catalog offers (§4 "Materials"), all in <c>StandardMaterials</c>.</summary>
    public static IReadOnlyList<string> DoorMaterials { get; } = new[]
    {
        "Wood - Oak", "Wood - Maple", "Wood - Walnut", "Wood - Pine", "Steel - Painted", "Aluminum - Clear", "Fiberglass - Smooth", "Paint - Warm White",
    };
}
