using System.Text.Json.Serialization;

namespace Architecture4D.Core.Model;

/// <summary>What holds a wall up: a stud frame, or a solid core of block or concrete.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FramingSystem { None, WoodStud, SteelStud, Masonry, Concrete }

/// <summary>What the bottom of a framed wall sits on.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum BaseConnection
{
    /// <summary>On a concrete slab or footing: a pressure-treated sill plate held down with anchor bolts.</summary>
    SlabOnGrade,
    /// <summary>On a raised floor over a crawl space: the floor framing bears on a mudsill on a concrete stem wall.</summary>
    RaisedFloor,
    /// <summary>On the floor of the storey below.</summary>
    FloorAbove,
}

/// <summary>
/// How a wall assembly is framed (WALL-03): the system, the member size and spacing, the number of
/// top plates and what the wall sits on. Stored with the assembly; walls of that type are framed
/// from it. Assemblies without one are framed when their structure layer is wood studs.
/// </summary>
public sealed class FramingSpec
{
    public FramingSystem System { get; set; } = FramingSystem.WoodStud;
    /// <summary>Nominal size: "2x4", "2x6" … for wood; "362S162-33", "600S162-43" … for steel.</summary>
    public string Size { get; set; } = "2x6";
    /// <summary>Studs on centres, inches.</summary>
    public double Spacing { get; set; } = 16;
    /// <summary>1 or 2 top plates (steel uses a single track).</summary>
    public int TopPlates { get; set; } = 2;
    public BaseConnection Base { get; set; } = BaseConnection.SlabOnGrade;
    /// <summary>Anchor bolts (or powder-actuated pins for steel) on a slab, at most this far apart, inches.</summary>
    public double AnchorSpacing { get; set; } = 72;

    [JsonIgnore] public bool IsStud => System is FramingSystem.WoodStud or FramingSystem.SteelStud;
    [JsonIgnore] public bool IsSteel => System == FramingSystem.SteelStud;

    /// <summary>The actual depth of a member of <see cref="Size"/>, in inches, or null when the size is not known.</summary>
    public static double? DepthInches(FramingSystem system, string size)
    {
        if (system == FramingSystem.SteelStud)
        {
            // SSMA designation: web depth in hundredths of an inch, then S, flange, gauge: 362S162-33 is 3-5/8"
            var m = global::System.Text.RegularExpressions.Regex.Match(size ?? "", @"^(\d{3,4})S");
            return m.Success ? int.Parse(m.Groups[1].Value) / 100.0 : null;
        }
        return (size ?? "").Trim().ToLowerInvariant() switch
        {
            "2x3" => 2.5, "2x4" => 3.5, "2x6" => 5.5, "2x8" => 7.25, "2x10" => 9.25, "2x12" => 11.25,
            _ => null,
        };
    }

    public static readonly string[] WoodSizes = { "2x4", "2x6", "2x8", "2x10", "2x12" };
    public static readonly string[] SteelSizes = { "250S162-33", "362S162-33", "362S162-43", "400S162-33", "600S162-33", "600S162-43", "800S162-43" };
    public static readonly double[] Spacings = { 12, 16, 19.2, 24 };

    public FramingSpec Clone() => (FramingSpec)MemberwiseClone();
}
