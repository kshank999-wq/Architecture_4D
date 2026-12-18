using System.Text.Json.Serialization;
using Architecture4D.Core.Geometry;

namespace Architecture4D.Core.Sheets;

/// <summary>A paper size, landscape, in inches.</summary>
public sealed record SheetSize(string Name, double Width, double Height)
{
    public static readonly SheetSize[] Standard =
    {
        new("ARCH D (36 x 24)", 36, 24),
        new("ARCH C (24 x 18)", 24, 18),
        new("ARCH E (48 x 36)", 48, 36),
        new("ARCH B (18 x 12)", 18, 12),
        new("Tabloid (17 x 11)", 17, 11),
        new("Letter (11 x 8.5)", 11, 8.5),
        new("ISO A1 (841 x 594 mm)", 841 / 25.4, 594 / 25.4),
        new("ISO A3 (420 x 297 mm)", 420 / 25.4, 297 / 25.4),
    };

    public static SheetSize Find(string name) =>
        Standard.FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase)
                                     || s.Name.StartsWith(name + " ", StringComparison.OrdinalIgnoreCase))
        ?? throw new ArgumentException($"unknown sheet size '{name}' (sizes: {string.Join(", ", Standard.Select(s => s.Name))})");
}

/// <summary>A drawing scale: model feet per inch of paper, with its usual label.</summary>
public sealed record DrawingScale(string Label, double FeetPerInch)
{
    /// <summary>Architectural scales, largest first.</summary>
    public static readonly DrawingScale[] Standard =
    {
        new("3\" = 1'-0\"", 1.0 / 3),
        new("1 1/2\" = 1'-0\"", 2.0 / 3),
        new("1\" = 1'-0\"", 1),
        new("3/4\" = 1'-0\"", 4.0 / 3),
        new("1/2\" = 1'-0\"", 2),
        new("3/8\" = 1'-0\"", 8.0 / 3),
        new("1/4\" = 1'-0\"", 4),
        new("3/16\" = 1'-0\"", 16.0 / 3),
        new("1/8\" = 1'-0\"", 8),
        new("3/32\" = 1'-0\"", 32.0 / 3),
        new("1/16\" = 1'-0\"", 16),
        new("1\" = 20'", 20),
        new("1\" = 40'", 40),
        new("1\" = 100'", 100),
    };

    /// <summary>The scales a site plan is drawn at: architectural, then the engineer's scales a civil drawing uses.</summary>
    public static readonly IReadOnlyList<DrawingScale> Site = new DrawingScale[]
    {
        new("1/8\" = 1'-0\"", 8),
        new("1/16\" = 1'-0\"", 16),
        new("1\" = 20'", 20),
        new("1\" = 30'", 30),
        new("1/32\" = 1'-0\"", 32),
        new("1\" = 40'", 40),
        new("1\" = 50'", 50),
        new("1\" = 60'", 60),
        new("1\" = 100'", 100),
    };

    public static string LabelFor(double feetPerInch) =>
        Standard.Concat(Site).FirstOrDefault(s => Math.Abs(s.FeetPerInch - feetPerInch) < 1e-9)?.Label ?? $"1\" = {feetPerInch:0.##}'";
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ViewportKind { Plan, Schedule, Elevation, Section, SitePlan }

/// <summary>What a schedule viewport shows.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ScheduleKind { Doors, Windows, Rooms, Lighting, Furniture, Framing }

/// <summary>
/// A view placed on a sheet (DOC-01, DOC-03): a floor plan of a level, an exterior elevation, a
/// section along a line drawn in plan, at a scale; or a schedule.
/// </summary>
public sealed class Viewport
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public ViewportKind Kind { get; set; }
    /// <summary>Plan: the level shown.</summary>
    public Guid? LevelId { get; set; }
    public ScheduleKind? Schedule { get; set; }
    /// <summary>Elevation: the side of the building shown.</summary>
    public Views.ViewDirection? Direction { get; set; }
    /// <summary>Section: the cut line in plan; the view looks to its left (from start toward end).</summary>
    public Vec2? SectionStart { get; set; }
    public Vec2? SectionEnd { get; set; }
    /// <summary>Section: how far beyond the cut is shown, in feet.</summary>
    public double FarClip { get; set; } = 30;
    /// <summary>Plan, elevation, section: model feet per inch of paper (4 is 1/4" = 1'-0").</summary>
    public double FeetPerInch { get; set; } = 4;
    /// <summary>The centre of the viewport on the sheet, in inches from the bottom-left corner.</summary>
    public Vec2 Center { get; set; }
    /// <summary>The view title shown under it; empty uses the level or schedule name.</summary>
    public string Title { get; set; } = "";
    /// <summary>The number in the view title's bubble, unique on the sheet.</summary>
    public int Number { get; set; } = 1;
}

/// <summary>A drawing sheet with a title block and viewports (DOC-01).</summary>
public sealed class Sheet
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = "A-101";
    public string Title { get; set; } = "Floor Plan";
    public string Size { get; set; } = "ARCH D (36 x 24)";
    public string DrawnBy { get; set; } = "";
    public string CheckedBy { get; set; } = "";
    /// <summary>The issue date as printed (free text, e.g. 2026-12-08).</summary>
    public string Date { get; set; } = "";
    public string Revision { get; set; } = "";
    public List<Viewport> Viewports { get; set; } = new();

    [JsonIgnore] public SheetSize Paper => SheetSize.Find(Size);
}
