using System.Globalization;
using System.Text.Json.Serialization;

namespace Architecture4D.Core.Mep;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MepKind { Pipe, Duct, Conduit, Cable }

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MepSystem
{
    DomesticCold, DomesticHot, HotReturn, Sanitary, Vent, Storm, Gas,
    SupplyAir, ReturnAir, ExhaustAir, OutsideAir,
    Power, Lighting, LowVoltage,
}

/// <summary>A pipe, duct or conduit material: what sizes it comes in, what fittings bend it, how it looks.</summary>
public sealed record MepMaterial(string Name, MepKind Kind, string RenderMaterial, string Color, double[] Sizes, double[] Bends, bool Hubs, double StockLength, string Note);

/// <summary>
/// The MEP catalogue: systems with their colours and abbreviations, and the materials pipes, ducts and conduit
/// are made of with their standard sizes and the bends their fittings come in. A run may only turn at one of its
/// material's bends - a quarter bend, an eighth bend, a sixteenth bend - as the fitting that would be bought.
/// </summary>
public static class MepCatalog
{
    public static readonly IReadOnlyList<MepMaterial> Materials = new MepMaterial[]
    {
        new("Copper Type L", MepKind.Pipe, "Copper", "#B87333", new[] { 0.5, 0.75, 1, 1.25, 1.5, 2 }, new[] { 45.0, 90 }, true, 20, "Sweat fittings"),
        new("PEX", MepKind.Pipe, "Plastic - PEX", "#C0392B", new[] { 0.5, 0.75, 1 }, new[] { 45.0, 90 }, true, 100, "Crimp or expansion fittings; blue for cold, red for hot"),
        new("CPVC", MepKind.Pipe, "Plastic - CPVC", "#E8DDB5", new[] { 0.5, 0.75, 1 }, new[] { 45.0, 90 }, true, 10, ""),
        new("PVC DWV", MepKind.Pipe, "Plastic - PVC White", "#F2F2EE", new[] { 1.5, 2, 3, 4, 6 }, new[] { 22.5, 45, 90 }, true, 10, "Solvent-weld; long sweep 1/4 bends where flow turns horizontal"),
        new("ABS DWV", MepKind.Pipe, "Plastic - Black", "#1E1F21", new[] { 1.5, 2, 3, 4 }, new[] { 22.5, 45, 90 }, true, 10, ""),
        new("Cast Iron No-Hub", MepKind.Pipe, "Cast Iron", "#2B2C2E", new[] { 2.0, 3, 4, 6 }, new[] { 11.25, 22.5, 45, 90 }, true, 10, "Banded couplings"),
        new("Black Steel Gas", MepKind.Pipe, "Steel - Black", "#2F3236", new[] { 0.5, 0.75, 1, 1.25 }, new[] { 45.0, 90 }, true, 21, "Threaded"),
        new("Galvanized Duct", MepKind.Duct, "Galvanized Steel", "#B7BCC0", new[] { 4.0, 5, 6, 7, 8, 10, 12, 14, 16 }, new[] { 45.0, 90 }, false, 5, "Round or rectangular sheet metal"),
        new("Flex Duct", MepKind.Duct, "Flex Duct", "#C9C4B8", new[] { 4.0, 5, 6, 8, 10 }, new[] { 22.5, 45, 90 }, false, 25, "Short runs to diffusers only"),
        new("EMT Conduit", MepKind.Conduit, "Steel", "#A9AEB2", new[] { 0.5, 0.75, 1, 1.25, 1.5, 2 }, new[] { 22.5, 30, 45, 90 }, true, 10, "Bent in the field: 90s, offsets, kicks"),
        new("PVC Conduit", MepKind.Conduit, "Plastic - Grey", "#8C9196", new[] { 0.5, 0.75, 1, 1.5, 2 }, new[] { 22.5, 30, 45, 90 }, true, 10, ""),
        new("NM Cable", MepKind.Cable, "Plastic - Yellow", "#E8C547", new[] { 14.0, 12, 10 }, new[] { 30.0, 45, 60, 90 }, false, 250, "Romex in the stud cavities; size is the wire gauge"),
    };

    public static MepMaterial Material(string name) => Materials.FirstOrDefault(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? Materials[0];

    public static MepKind KindOf(MepSystem s) => s switch
    {
        MepSystem.SupplyAir or MepSystem.ReturnAir or MepSystem.ExhaustAir or MepSystem.OutsideAir => MepKind.Duct,
        MepSystem.Power or MepSystem.Lighting or MepSystem.LowVoltage => MepKind.Conduit,
        _ => MepKind.Pipe,
    };

    /// <summary>The system's colour in plan and 3D (PEX and cable take theirs from the system).</summary>
    public static string Color(MepSystem s) => s switch
    {
        MepSystem.DomesticCold => "#2E86DE", MepSystem.DomesticHot => "#E74C3C", MepSystem.HotReturn => "#E67E22",
        MepSystem.Sanitary => "#6D4C41", MepSystem.Vent => "#7F8C8D", MepSystem.Storm => "#16A085", MepSystem.Gas => "#F1C40F",
        MepSystem.SupplyAir => "#3498DB", MepSystem.ReturnAir => "#9B59B6", MepSystem.ExhaustAir => "#95A5A6", MepSystem.OutsideAir => "#1ABC9C",
        MepSystem.Power => "#E67E22", MepSystem.Lighting => "#F39C12", _ => "#8E44AD",
    };

    public static string Abbrev(MepSystem s) => s switch
    {
        MepSystem.DomesticCold => "CW", MepSystem.DomesticHot => "HW", MepSystem.HotReturn => "HWR", MepSystem.Sanitary => "SAN",
        MepSystem.Vent => "V", MepSystem.Storm => "ST", MepSystem.Gas => "G", MepSystem.SupplyAir => "SA", MepSystem.ReturnAir => "RA",
        MepSystem.ExhaustAir => "EA", MepSystem.OutsideAir => "OA", MepSystem.Power => "P", MepSystem.Lighting => "LTG", _ => "LV",
    };

    public static MepSystem[] Systems(MepKind k) => Enum.GetValues<MepSystem>().Where(s => KindOf(s) == k || (k == MepKind.Cable && KindOf(s) == MepKind.Conduit)).ToArray();

    /// <summary>The usual material for a system.</summary>
    public static string DefaultMaterial(MepSystem s) => s switch
    {
        MepSystem.DomesticCold or MepSystem.DomesticHot or MepSystem.HotReturn => "PEX",
        MepSystem.Sanitary or MepSystem.Vent or MepSystem.Storm => "PVC DWV",
        MepSystem.Gas => "Black Steel Gas",
        MepSystem.SupplyAir or MepSystem.ReturnAir or MepSystem.ExhaustAir or MepSystem.OutsideAir => "Galvanized Duct",
        _ => "NM Cable",
    };

    public static double DefaultSize(MepSystem s) => s switch
    {
        MepSystem.DomesticCold or MepSystem.DomesticHot or MepSystem.HotReturn => 0.75,
        MepSystem.Sanitary => 3, MepSystem.Vent => 2, MepSystem.Storm => 3, MepSystem.Gas => 0.75,
        MepSystem.SupplyAir or MepSystem.ReturnAir => 8, MepSystem.ExhaustAir or MepSystem.OutsideAir => 6,
        _ => 12,
    };

    /// <summary>Outside diameter (inches) of a nominal size in a material (plastic and copper pipe sizes are not their ODs).</summary>
    public static double OutsideDiameter(MepMaterial m, double nominal)
    {
        if (m.Kind == MepKind.Duct) return nominal;
        if (m.Kind == MepKind.Cable) return nominal switch { 14 => 0.45, 12 => 0.5, _ => 0.6 };
        if (m.Name.StartsWith("Copper") || m.Name is "PEX" or "CPVC") return nominal + 0.125;
        return nominal switch { 0.5 => 0.84, 0.75 => 1.05, 1 => 1.315, 1.25 => 1.66, 1.5 => 1.9, 2 => 2.375, 3 => 3.5, 4 => 4.5, 6 => 6.625, _ => nominal * 1.1 };
    }

    /// <summary>The bend a turn of <paramref name="degrees"/> needs, or null when no fitting of the material turns that much.</summary>
    public static double? Bend(MepMaterial m, double degrees) =>
        m.Bends.Where(b => Math.Abs(b - degrees) <= 1.5).Cast<double?>().FirstOrDefault();

    /// <summary>"1/8 bend (45°)", "1/4 bend (90°)": what a plumber calls the fitting.</summary>
    public static string BendName(MepKind k, double degrees)
    {
        string turn = Math.Abs(degrees - 90) < 0.1 ? "1/4" : Math.Abs(degrees - 45) < 0.1 ? "1/8" : Math.Abs(degrees - 22.5) < 0.1 ? "1/16" : Math.Abs(degrees - 11.25) < 0.1 ? "1/32" : "";
        string what = k == MepKind.Duct ? "elbow" : k == MepKind.Pipe ? (turn.Length > 0 ? "bend" : "elbow") : "bend";
        return turn.Length > 0 && k == MepKind.Pipe ? $"{turn} {what} ({degrees.ToString("0.##", CultureInfo.InvariantCulture)}°)" : $"{degrees.ToString("0.##", CultureInfo.InvariantCulture)}° {what}";
    }

    public static string SizeName(double inches, MepKind k) => k == MepKind.Cable ? $"{inches:0} AWG"
        : inches switch { 0.5 => "1/2\"", 0.75 => "3/4\"", 1.25 => "1-1/4\"", 1.5 => "1-1/2\"", _ => inches.ToString("0.##", CultureInfo.InvariantCulture) + "\"" };
}
