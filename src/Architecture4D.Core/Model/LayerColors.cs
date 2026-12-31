using System.Text.Json;

namespace Architecture4D.Core.Model;

/// <summary>What kind of thing a wall layer is, for colouring layers so each can be told apart.</summary>
public enum LayerKind { Framing, CavityInsulation, Sheathing, Waterproofing, Insulation, Lath, Stucco, Masonry, Siding, Drywall, Tile, Paint, AirSpace, Concrete, Other }

/// <summary>
/// The colours wall layers are shown in by kind — in a wall's Properties, its 3D cutaway and the
/// wall builder's drawings — so the frame, the waterproofing, the stucco and the paint are each
/// obvious at a glance. Set in the wall builder's preferences; kept per person, not per project.
/// </summary>
public sealed class LayerColors
{
    public Dictionary<LayerKind, string> Colors { get; set; } = Defaults();

    public static Dictionary<LayerKind, string> Defaults() => new()
    {
        [LayerKind.Framing] = "#D8A85E",
        [LayerKind.CavityInsulation] = "#F4A6B8",
        [LayerKind.Sheathing] = "#B9813F",
        [LayerKind.Waterproofing] = "#2F6FD6",
        [LayerKind.Insulation] = "#F2D23C",
        [LayerKind.Lath] = "#7E8790",
        [LayerKind.Stucco] = "#E8DCC0",
        [LayerKind.Masonry] = "#B4533A",
        [LayerKind.Siding] = "#3FA7A0",
        [LayerKind.Drywall] = "#E6E8EB",
        [LayerKind.Tile] = "#8EC6E8",
        [LayerKind.Paint] = "#9C5BD0",
        [LayerKind.AirSpace] = "#CFF2FF",
        [LayerKind.Concrete] = "#A7A49D",
        [LayerKind.Other] = "#BFBFBF",
    };

    public string For(AssemblyLayer l) => Colors.TryGetValue(Kind(l), out var c) ? c : Defaults()[Kind(l)];

    /// <summary>The colour a material's layer is shown in (for drawings that only know the material).</summary>
    public string ForMaterial(string material, LayerFunction function = LayerFunction.Finish) => For(new AssemblyLayer(material, 0, function));

    public static string Label(LayerKind k) => k switch
    {
        LayerKind.CavityInsulation => "Cavity insulation",
        LayerKind.AirSpace => "Air space",
        _ => k.ToString(),
    };

    /// <summary>What kind of layer this is, from its material and function.</summary>
    public static LayerKind Kind(AssemblyLayer l)
    {
        string m = l.Material;
        bool Is(string s) => m.StartsWith(s, StringComparison.OrdinalIgnoreCase);
        if (l.Coats > 0 || Is("Paint") || Is("Primer")) return LayerKind.Paint;
        if (l.Function == LayerFunction.AirSpace || Is("Air Space")) return LayerKind.AirSpace;
        if (Is("Wood Stud") || Is("Steel Stud") || Is("Wood - Pressure")) return LayerKind.Framing;
        if (Is("Insulation")) return l.Function == LayerFunction.Structure ? LayerKind.CavityInsulation : LayerKind.Insulation;
        if (l.Function is LayerFunction.Membrane or LayerFunction.AirBarrier or LayerFunction.VaporBarrier
            || Is("Membrane") || Is("Building Paper") || Is("House Wrap") || Is("Vapor")) return LayerKind.Waterproofing;
        if (Is("Sheathing")) return LayerKind.Sheathing;
        if (Is("Metal Lath")) return LayerKind.Lath;
        if (Is("Stucco")) return LayerKind.Stucco;
        if (Is("Brick") || Is("Stone") || Is("CMU")) return LayerKind.Masonry;
        if (Is("Siding")) return LayerKind.Siding;
        if (Is("Gypsum") || Is("Cement Board")) return LayerKind.Drywall;
        if (Is("Tile")) return LayerKind.Tile;
        if (Is("Concrete")) return LayerKind.Concrete;
        return LayerKind.Other;
    }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Architecture4D", "layer-colors.json");

    private static LayerColors? _current;
    /// <summary>This person's colours, read once.</summary>
    public static LayerColors Current => _current ??= Load(DefaultPath);

    public static LayerColors Load(string path)
    {
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<LayerColors>(File.ReadAllText(path), Project.Json) is { } c)
            {
                foreach (var (k, v) in Defaults()) c.Colors.TryAdd(k, v);
                return c;
            }
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        return new LayerColors();
    }

    public void Save(string? path = null)
    {
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, Project.Json));
        if (path == DefaultPath) _current = this;
    }
}
