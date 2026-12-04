using System.Text.Json.Serialization;
using Architecture4D.Core.Geometry;

namespace Architecture4D.Core.Openings;

public enum OpeningKind { Door, Window }

/// <summary>How a door's leaves move (Door Creator §4).</summary>
public enum DoorOperation { SingleHinged, DoubleHinged, Sliding, Pocket, Bifold, Fixed }

/// <summary>How a window's sashes move (Window Creator §5).</summary>
public enum WindowOperation { Fixed, SingleHung, DoubleHung, Casement, Awning, Hopper, Slider, Picture }

/// <summary>The outline of the unit, which every component is fitted inside.</summary>
public enum OpeningShape
{
    Rectangle,
    /// <summary>A rectangle with a segmental arch on top; "Arch Rise" is the rise.</summary>
    Arch,
    /// <summary>A semicircular head: the rise is always half the width.</summary>
    RoundTop,
    /// <summary>A circle of diameter Width (Height follows Width).</summary>
    Round,
    /// <summary>A traced outline, held as fractions of Width and Height (<see cref="OpeningAssembly.CustomOutline"/>).</summary>
    Custom,
}

/// <summary>What happens to an arch's rise when the width changes (Window acceptance example).</summary>
public enum ArchRule
{
    /// <summary>The rise stays the "Arch Rise" it was given.</summary>
    FixedRise,
    /// <summary>The rise is "Arch Rise Ratio" × Width.</summary>
    ProportionalRise,
}

public enum PanelStyle { Flat, Recessed, Raised }

/// <summary>What one cell of a door's panel grid is filled with.</summary>
public enum CellFill { Panel, Glass, Louver }

public enum GrillePattern { None, Rectangular, Diagonal, Prairie }

public enum HardwareKind { Lever, Knob, Pull, Lock, Deadbolt, Hinge, Closer, PushBar, KickPlate, Crank, SashLock, Handle, Track, Screen }

/// <summary>
/// Where hardware is fixed: places on a leaf or sash that move with it when it is resized or handed, never world
/// coordinates (Door Creator §4).
/// </summary>
public enum HardwareAnchor { LatchEdge, HingeEdge, LeafTop, LeafBottom, LeafCenter, MeetingRail, Sill, Head }

public enum HardwareFace { Both, Interior, Exterior }

/// <summary>How a component follows a resize (§6 "Resizing rules"). Recorded per component so it can be shown.</summary>
public enum ResizeRule { Fixed, Proportional, EdgeAnchored, Centered, Repeated, Formula }

/// <summary>
/// One piece of hardware. <see cref="Along"/> is the distance from the anchor's reference along the leaf
/// (for LatchEdge and HingeEdge: above the bottom of the leaf), <see cref="Inset"/> the distance in from the edge.
/// Both are formulas, so a lever at "36\"" stays at 36" when the door is made taller.
/// </summary>
public sealed class HardwareItem
{
    public HardwareKind Kind { get; set; }
    public HardwareAnchor Anchor { get; set; } = HardwareAnchor.LatchEdge;
    public string Along { get; set; } = "36\"";
    public string Inset { get; set; } = "2 3/4\"";
    public HardwareFace Face { get; set; } = HardwareFace.Both;
    /// <summary>How many, spread along the anchor (hinges); 1 for everything else.</summary>
    public int Count { get; set; } = 1;
    public string? Model { get; set; }
    public ResizeRule Resize { get; set; } = ResizeRule.EdgeAnchored;
}

/// <summary>A point of a traced outline as fractions of the unit: U from the left edge, V from the bottom.</summary>
public readonly record struct UnitPoint(double U, double V);

/// <summary>A traced edge in unit fractions; <see cref="Bulge"/> as in <see cref="SketchSegment"/>.</summary>
public sealed record UnitSegment(UnitPoint Start, UnitPoint End, double Bulge = 0);

/// <summary>
/// The door or window a family is: its kind, operation, shape and components. The numbers live in the family's
/// parameters (Width, Height, Stile Width...), so types and instances size it the way they size any family; this
/// says what is built from them. Serialized inside the family, so the design is the family.
/// </summary>
public sealed class OpeningAssembly
{
    public OpeningKind Kind { get; set; }
    public DoorOperation DoorOperation { get; set; } = DoorOperation.SingleHinged;
    public WindowOperation WindowOperation { get; set; } = WindowOperation.Fixed;
    public OpeningShape Shape { get; set; } = OpeningShape.Rectangle;
    public ArchRule ArchRule { get; set; } = ArchRule.FixedRise;

    // ---- frame and trim ----
    public bool Casing { get; set; } = true;
    /// <summary>Casing on the exterior face too (doors: always when exterior; windows: exterior trim).</summary>
    public bool ExteriorCasing { get; set; } = true;
    public bool Threshold { get; set; }
    public bool Sill { get; set; }
    public bool Stool { get; set; }
    public bool Apron { get; set; }

    // ---- door leaf ----
    public PanelStyle PanelStyle { get; set; } = PanelStyle.Flat;
    /// <summary>
    /// The leaf's panel grid, bottom row first: each row lists its cells left to right. Relative heights of the rows
    /// are <see cref="RowWeights"/>. An empty grid is a flush leaf.
    /// </summary>
    public List<List<CellFill>> Cells { get; set; } = new();
    public List<double> RowWeights { get; set; } = new();
    /// <summary>A leaf with no panels at all: one flat slab (flush door).</summary>
    [JsonIgnore] public bool Flush => Cells.Count == 0;

    // ---- window glazing ----
    public GrillePattern Grille { get; set; } = GrillePattern.None;

    public List<HardwareItem> Hardware { get; set; } = new();

    /// <summary>For <see cref="OpeningShape.Custom"/>: the traced outer outline, in fractions of Width and Height.</summary>
    public List<UnitSegment>? CustomOutline { get; set; }
    /// <summary>The aspect (width / height) the custom outline was traced at, to tell when a resize distorts it.</summary>
    public double? TracedAspect { get; set; }
    /// <summary>Individual pane boundaries traced inside the outline (fractions), replacing the sash/pane grid.</summary>
    public List<List<UnitSegment>>? CustomPanes { get; set; }

    /// <summary>How each component follows a resize, by component name; shown in the inspector.</summary>
    public Dictionary<string, ResizeRule> ResizeRules { get; set; } = new();

    public OpeningAssembly Clone() =>
        System.Text.Json.JsonSerializer.Deserialize<OpeningAssembly>(
            System.Text.Json.JsonSerializer.Serialize(this, Families.FamilyJson.Options), Families.FamilyJson.Options)!;

    /// <summary>The traced outline at a size, in local coordinates (X centred, Y up from the bottom).</summary>
    public static SketchLoop FromUnit(IReadOnlyList<UnitSegment> segs, double width, double height) =>
        new(segs.Select(s => new SketchSegment(new Vec2((s.Start.U - 0.5) * width, s.Start.V * height),
                                               new Vec2((s.End.U - 0.5) * width, s.End.V * height), s.Bulge)));

    /// <summary>A traced loop (local feet, X centred) as fractions of a width and height.</summary>
    public static List<UnitSegment> ToUnit(SketchLoop loop, double width, double height) =>
        loop.Segments.Select(s => new UnitSegment(new UnitPoint(s.Start.X / width + 0.5, s.Start.Y / height),
                                                  new UnitPoint(s.End.X / width + 0.5, s.End.Y / height), s.Bulge)).ToList();
}
