using System.Text.Json.Serialization;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;
using Architecture4D.Core.Sheets;

namespace Architecture4D.Core.Annotation;

/// <summary>What a dimension's witness point is fixed to.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RefKind
{
    /// <summary>A point in the plan, fixed to nothing.</summary>
    Free,
    /// <summary>The middle of a wall's thickness, at a fraction along it.</summary>
    WallCenter,
    /// <summary>A wall's exterior face, at a fraction along it.</summary>
    WallExterior,
    /// <summary>A wall's interior face, at a fraction along it.</summary>
    WallInterior,
    /// <summary>A grid line, at a fraction along it.</summary>
    Grid,
    /// <summary>The insertion point of a door, window or component.</summary>
    Instance,
}

/// <summary>
/// One witness point of a dimension (DOC-02). When it is fixed to a wall face, a grid line or an
/// instance, the point is worked out from that element each time, so the dimension follows the
/// element as it moves. <see cref="At"/> is where it was last; it is used once the element is gone.
/// </summary>
public sealed class DimRef
{
    public Vec2 At { get; set; }
    public Guid? ElementId { get; set; }
    public RefKind Kind { get; set; }
    /// <summary>Fraction along the wall or grid line (0 start, 1 end).</summary>
    public double T { get; set; }

    public DimRef() { }
    public DimRef(Vec2 at) { At = at; }
}

/// <summary>
/// A dimension string placed by hand (DOC-02): two or more witness points measured along one
/// direction, with the dimension line passing through <see cref="LinePoint"/>. More than two points
/// make a chain of values.
/// </summary>
public sealed class Dimension
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LevelId { get; set; }
    public List<DimRef> Refs { get; set; } = new();
    /// <summary>The direction measured along, degrees counter-clockwise from +X.</summary>
    public double Angle { get; set; }
    /// <summary>A point the dimension line passes through.</summary>
    public Vec2 LinePoint { get; set; }
    /// <summary>Replaces the value of a single dimension (e.g. "EQ", "VERIFY"); empty shows the value.</summary>
    public string Text { get; set; } = "";
}

/// <summary>A text note on a plan (DOC-02), optionally with a leader to what it describes.</summary>
public sealed class TextNote
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LevelId { get; set; }
    /// <summary>The start of the first line's baseline.</summary>
    public Vec2 At { get; set; }
    public string Text { get; set; } = "NOTE";
    /// <summary>Printed size in points.</summary>
    public double Size { get; set; } = 8;
    /// <summary>Degrees counter-clockwise.</summary>
    public double Angle { get; set; }
    /// <summary>Where the leader arrow points, or null for none.</summary>
    public Vec2? Leader { get; set; }
}

/// <summary>What a tag shows.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TagShows { Default, Mark, Type, Name }

/// <summary>A tag placed by hand on an element (DOC-02): its type, mark or name in a box, with a leader.</summary>
public sealed class Tag
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LevelId { get; set; }
    public Guid ElementId { get; set; }
    /// <summary>The centre of the tag's box.</summary>
    public Vec2 At { get; set; }
    public bool Leader { get; set; } = true;
    public TagShows Shows { get; set; }
}

/// <summary>The hand-placed annotation of a project: dimensions, notes and tags, each on a level.</summary>
public sealed class AnnotationSet
{
    public List<Dimension> Dimensions { get; set; } = new();
    public List<TextNote> Notes { get; set; } = new();
    public List<Tag> Tags { get; set; } = new();

    [JsonIgnore] public int Count => Dimensions.Count + Notes.Count + Tags.Count;

    public bool Contains(Guid id) => Dimensions.Any(d => d.Id == id) || Notes.Any(n => n.Id == id) || Tags.Any(t => t.Id == id);

    public object? Find(Guid id) =>
        (object?)Dimensions.FirstOrDefault(d => d.Id == id) ?? (object?)Notes.FirstOrDefault(n => n.Id == id) ?? Tags.FirstOrDefault(t => t.Id == id);

    public int Remove(ICollection<Guid> ids) =>
        Dimensions.RemoveAll(d => ids.Contains(d.Id)) + Notes.RemoveAll(n => ids.Contains(n.Id)) + Tags.RemoveAll(t => ids.Contains(t.Id));
}

/// <summary>A line of annotation graphics in model feet. Weight is in points as printed.</summary>
public sealed record AnnoLine(Guid Owner, IReadOnlyList<Vec2> Points, bool Closed, double Weight, bool Filled = false);

/// <summary>
/// Annotation text in model feet: <see cref="At"/> is on the baseline at the alignment point,
/// <see cref="Height"/> is the font size in model feet and <see cref="Angle"/> is degrees
/// counter-clockwise. <see cref="Size"/> is the printed size in points.
/// </summary>
public sealed record AnnoText(Guid Owner, Vec2 At, string Text, double Height, double Size, double Angle, TextAlign Align, bool Bold = false);

/// <summary>The drawn form of a level's annotation at a scale.</summary>
public sealed class AnnotationGraphics
{
    public List<AnnoLine> Lines { get; } = new();
    public List<AnnoText> Texts { get; } = new();
}
