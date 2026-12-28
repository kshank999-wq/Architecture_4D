namespace Architecture4D.Core.Model;

/// <summary>
/// A material: how it looks (for the viewport and for render engines) kept apart from what it is
/// (for quantities and costs), as ID-02 requires. Appearance values follow the glTF / Disney
/// metallic-roughness model, which every target renderer reads.
/// </summary>
public sealed class Material
{
    public string Name { get; set; } = "";
    public string Category { get; set; } = "Generic";

    // ---- appearance
    /// <summary>Base colour as #RRGGBB (sRGB).</summary>
    public string Color { get; set; } = "#BFBFBF";
    public double Roughness { get; set; } = 0.7;
    public double Metallic { get; set; }
    /// <summary>1 = opaque. Below 1 the material is blended (glass, sheer fabric).</summary>
    public double Opacity { get; set; } = 1;
    /// <summary>Light passing through, for glass in physically based renderers (KHR_materials_transmission).</summary>
    public double Transmission { get; set; }
    public double IndexOfRefraction { get; set; } = 1.5;
    /// <summary>Optional image (PNG/JPG) tiled at <see cref="TileWidth"/> × <see cref="TileHeight"/> feet.</summary>
    public string? Texture { get; set; }
    public double TileWidth { get; set; } = 4;
    public double TileHeight { get; set; } = 4;
    /// <summary>Self-illumination in candela/m² equivalent for lamp lenses; 0 for everything else.</summary>
    public double Emissive { get; set; }

    // ---- physical
    /// <summary>Pounds per cubic foot; 0 when unknown.</summary>
    public double Density { get; set; }
    /// <summary>Thermal resistance per inch of thickness (h·ft²·°F/Btu·in); 0 when unknown.</summary>
    public double RPerInch { get; set; }
    public string? Manufacturer { get; set; }
    public string? Product { get; set; }

    public (double r, double g, double b) Rgb()
    {
        var h = Color.TrimStart('#');
        if (h.Length != 6) return (0.75, 0.75, 0.75);
        return (Convert.ToInt32(h[..2], 16) / 255.0, Convert.ToInt32(h[2..4], 16) / 255.0, Convert.ToInt32(h[4..], 16) / 255.0);
    }
}

/// <summary>The materials a new project starts with.</summary>
public static class StandardMaterials
{
    public static IEnumerable<Material> All() => new[]
    {
        M("Default", "Generic", "#BFBFBF", 0.7),
        M("Concrete", "Concrete", "#A7A49D", 0.85, density: 150),
        M("Concrete - Polished", "Concrete", "#B8B5AE", 0.25, density: 150),
        M("Brick - Red", "Masonry", "#9A4B36", 0.9, density: 120, tile: (8.0 / 12, 2.67 / 12)),
        M("CMU", "Masonry", "#9C9C96", 0.9, density: 105),
        M("Stone - Limestone", "Masonry", "#D6CDB8", 0.8, density: 160),
        M("Stucco - White", "Finish", "#ECE9E1", 0.9),
        M("Siding - Fiber Cement", "Finish", "#6E7B83", 0.75),
        M("Wood Stud", "Wood", "#D8B98A", 0.8, density: 32),
        M("Sheathing - OSB", "Wood", "#C9A66B", 0.85, density: 40),
        M("Insulation - Batt", "Insulation", "#F2D6C9", 1.0, density: 1, rPerInch: 3.5),
        M("Insulation - Rigid", "Insulation", "#C8E0F0", 0.9, density: 2, rPerInch: 5.0),
        M("Gypsum Board", "Finish", "#F4F3EF", 0.9, density: 43),
        M("Paint - Warm White", "Finish", "#EFEBE2", 0.85),
        M("Paint - Sage", "Finish", "#A9B79E", 0.85),
        M("Paint - Charcoal", "Finish", "#3D4043", 0.8),
        M("Wood - Oak", "Wood", "#B78A57", 0.55, density: 47),
        M("Wood - Walnut", "Wood", "#5E4030", 0.5, density: 38),
        M("Wood - Maple", "Wood", "#D9B98A", 0.5, density: 44),
        M("Wood - Pine", "Wood", "#D6B27A", 0.6, density: 28),
        M("Fiberglass - Smooth", "Composite", "#E9E4D8", 0.55, density: 110),
        M("Steel - Painted", "Metal", "#E4E2DC", 0.45, metallic: 0.6, density: 490),
        M("Wood - White Oak Floor", "Flooring", "#C9A97C", 0.45),
        M("Tile - Porcelain Grey", "Flooring", "#9FA3A6", 0.35, tile: (2, 2)),
        M("Tile - White Subway", "Finish", "#F4F4F0", 0.2, tile: (0.25, 0.125)),
        M("Carpet - Charcoal", "Flooring", "#4A4C50", 1.0),
        M("Glass", "Glass", "#DDEFF5", 0.02, opacity: 0.25, transmission: 0.95),
        M("Glass - Frosted", "Glass", "#E8F0F2", 0.35, opacity: 0.6, transmission: 0.7),
        M("Aluminum - Anodized Black", "Metal", "#2A2B2D", 0.35, metallic: 1),
        M("Aluminum - Clear", "Metal", "#C4C7CA", 0.3, metallic: 1),
        M("Steel", "Metal", "#8A8F94", 0.4, metallic: 1, density: 490),
        M("Stainless Steel", "Metal", "#C9CCCE", 0.25, metallic: 1, density: 500),
        M("Brass", "Metal", "#B5964E", 0.3, metallic: 1),
        M("Copper", "Metal", "#B87333", 0.3, metallic: 1),
        M("Cast Iron", "Metal", "#2B2C2E", 0.7, metallic: 0.6),
        M("Steel - Black", "Metal", "#2F3236", 0.5, metallic: 0.8),
        M("Steel - Painted White", "Metal", "#EDEDEA", 0.45, metallic: 0.2),
        M("Galvanized Steel", "Metal", "#B7BCC0", 0.4, metallic: 0.9),
        M("Flex Duct", "Plastic", "#C9C4B8", 0.6),
        M("Plastic - PEX", "Plastic", "#E8E4DA", 0.4),
        M("Plastic - CPVC", "Plastic", "#E8DDB5", 0.45),
        M("Plastic - PVC White", "Plastic", "#F2F2EE", 0.35),
        M("Plastic - Yellow", "Plastic", "#E8C547", 0.5),
        M("Plastic - Red", "Plastic", "#C0392B", 0.4),
        M("Plastic - Blue Box", "Plastic", "#2F6FD0", 0.5),
        M("Plastic - White Device", "Plastic", "#F4F3EE", 0.35),
        M("MEP - DomesticCold", "MEP", "#2E86DE", 0.4),
        M("MEP - DomesticHot", "MEP", "#E74C3C", 0.4),
        M("MEP - HotReturn", "MEP", "#E67E22", 0.4),
        M("MEP - Sanitary", "MEP", "#6D4C41", 0.4),
        M("MEP - Vent", "MEP", "#7F8C8D", 0.4),
        M("MEP - Storm", "MEP", "#16A085", 0.4),
        M("MEP - Gas", "MEP", "#F1C40F", 0.4),
        M("MEP - SupplyAir", "MEP", "#3498DB", 0.4),
        M("MEP - ReturnAir", "MEP", "#9B59B6", 0.4),
        M("MEP - ExhaustAir", "MEP", "#95A5A6", 0.4),
        M("MEP - OutsideAir", "MEP", "#1ABC9C", 0.4),
        M("MEP - Power", "MEP", "#E8C547", 0.4),
        M("MEP - Lighting", "MEP", "#F39C12", 0.4),
        M("MEP - LowVoltage", "MEP", "#8E44AD", 0.4),
        M("Roofing - Asphalt Shingle", "Roofing", "#4B4A48", 0.95),
        M("Roofing - Standing Seam", "Roofing", "#3E4447", 0.4, metallic: 0.8),
        M("Roofing - TPO White", "Roofing", "#E6E6E2", 0.7),
        M("Roofing - Clay Tile", "Roofing", "#A0502E", 0.75),
        M("Roofing - Concrete Tile", "Roofing", "#9A6A4C", 0.8),
        M("Roofing - Slate", "Roofing", "#4C5358", 0.6),
        M("Roofing - Corrugated Metal", "Roofing", "#9AA0A4", 0.45, metallic: 0.8),
        M("Roofing - Modified Bitumen", "Roofing", "#2E2E30", 0.85),
        M("Ridge Cap", "Roofing", "#38383A", 0.8),
        M("Gutter - Aluminum White", "Metal", "#ECECE8", 0.35, metallic: 0.3),
        M("Gutter - Copper", "Metal", "#B87333", 0.3, metallic: 1),
        M("Gutter - Galvanized", "Metal", "#A7ACAF", 0.4, metallic: 0.9),
        M("Splash Block - Concrete", "Concrete", "#B8B4AC", 0.9),
        M("Quartz - White", "Countertop", "#F1EFEA", 0.2),
        M("Granite - Black", "Countertop", "#202022", 0.25),
        M("Laminate - Maple", "Casework", "#D9BF94", 0.6),
        M("Melamine - White", "Casework", "#F3F2EE", 0.5),
        M("Plywood - Birch", "Casework", "#E0C9A0", 0.7, density: 42),
        M("MDF - Painted Navy", "Casework", "#243447", 0.55, density: 48),
        M("Fabric - Linen", "Fabric", "#CFC6B6", 1.0),
        M("Fabric - Slate", "Fabric", "#5B6670", 1.0),
        M("Leather - Cognac", "Fabric", "#8A4E2B", 0.6),
        M("Porcelain - White", "Fixture", "#FAFAFA", 0.1),
        M("Lamp Lens", "Lighting", "#FFF8E8", 0.2, opacity: 0.9, emissive: 1),
        M("Grass", "Site", "#6E8B4B", 1.0),
        M("Terrain", "Site", "#8C7F68", 1.0),
        // wall builder: framing, sheathing, water and vapour control, cladding and coatings
        M("Steel Stud", "Metal", "#B9BEC3", 0.35, metallic: 0.8, density: 490),
        M("Wood - Pressure Treated", "Wood", "#A8A068", 0.75, density: 36),
        M("Sheathing - Plywood", "Wood", "#D2B07A", 0.8, density: 36),
        M("Sheathing - Gypsum", "Finish", "#E9D98A", 0.85, density: 45),
        M("Building Paper", "Membrane", "#5B4A3A", 0.9),
        M("House Wrap", "Membrane", "#E8EEF2", 0.6),
        M("Membrane - Self-Adhered", "Membrane", "#2F3A44", 0.6),
        M("Membrane - Underlayment", "Membrane", "#3A3F44", 0.7),
        M("Membrane - Fluid-Applied", "Membrane", "#3F6E8C", 0.5),
        M("Vapor Retarder - Poly", "Membrane", "#DCE8EE", 0.3, opacity: 0.7),
        M("Metal Lath", "Metal", "#8E9398", 0.5, metallic: 0.7),
        M("Stucco - Scratch Coat", "Finish", "#B9B4A8", 0.95),
        M("Stucco - Brown Coat", "Finish", "#A99F8E", 0.95),
        M("Stucco - Finish Coat", "Finish", "#ECE9E1", 0.9),
        M("Stone Veneer", "Masonry", "#B3A891", 0.9, density: 110, tile: (1.5, 1)),
        M("Brick - Thin", "Masonry", "#9A4B36", 0.9, density: 120, tile: (8.0 / 12, 2.67 / 12)),
        M("Siding - Wood Lap", "Finish", "#9C7A55", 0.7),
        M("Siding - Vinyl", "Finish", "#E3E1DA", 0.5),
        M("Cement Board", "Finish", "#C9C6BE", 0.9, density: 72),
        M("Gypsum Board - Type X", "Finish", "#F1EFE9", 0.9, density: 45),
        M("Gypsum Board - Moisture Resistant", "Finish", "#BFD9B5", 0.9, density: 43),
        M("Insulation - Mineral Wool", "Insulation", "#C9B98B", 1.0, density: 4, rPerInch: 4.2),
        M("Insulation - Spray Foam Open Cell", "Insulation", "#F3E9C6", 1.0, density: 0.5, rPerInch: 3.7),
        M("Insulation - Spray Foam Closed Cell", "Insulation", "#E9D27A", 1.0, density: 2, rPerInch: 6.5),
        M("Air Space", "Generic", "#FFFFFF", 1.0, opacity: 0.05),
        M("Primer", "Finish", "#F7F6F2", 0.85),
        // landscape
        M("Bark", "Plant", "#5A4636", 0.95),
        M("Foliage - Green", "Plant", "#4E7A35", 0.9),
        M("Foliage - Dark Green", "Plant", "#2F5527", 0.9),
        M("Foliage - Grey Green", "Plant", "#7F9473", 0.9),
        M("Foliage - Blue Grey", "Plant", "#7E9AA0", 0.8),
        M("Foliage - Conifer", "Plant", "#2E4A2C", 0.95),
        M("Foliage - Grass", "Plant", "#7C9A48", 0.9),
        M("Flower - Purple", "Plant", "#8A62C9", 0.8),
        M("Flower - Pink", "Plant", "#E07AA8", 0.8),
        M("Flower - Orange", "Plant", "#F08A24", 0.8),
        M("Flower - Yellow", "Plant", "#F2C94C", 0.8),
        M("Flower - White", "Plant", "#F2F0EA", 0.8),
        M("Flower - Blue", "Plant", "#6C8FD8", 0.8),
        M("Terracotta", "Site", "#B5603B", 0.9),
        M("PVC", "Site", "#ECEDEA", 0.5),
        M("Drip Tubing", "Site", "#3A2E28", 0.7),
        M("Plastic - Black", "Site", "#1E1F21", 0.6),
        M("Plastic - Green", "Site", "#3F6B3A", 0.6),
        M("Plastic - Grey", "Site", "#8C9196", 0.5),
        M("Plastic - Charcoal", "Site", "#3A3C3F", 0.55),
        M("Plastic - Terracotta", "Site", "#A65A3A", 0.6),
        M("Water", "Water", "#2F6F86", 0.03, opacity: 0.55, transmission: 0.85),
        M("Rock - Granite", "Site", "#8D8A84", 0.8),
        M("Rock - Sandstone", "Site", "#B08B62", 0.85),
        M("Mulch", "Site", "#5B4232", 1.0),
        M("Gravel", "Site", "#A8A196", 1.0),
        M("Decomposed Granite", "Site", "#C9A97C", 1.0),
        M("Pavers - Brick", "Site", "#9C5A45", 0.9),
        M("Concrete Paving", "Site", "#B8B5AE", 0.85),
        M("Flagstone", "Site", "#A3998A", 0.85),
        M("Cobblestone", "Site", "#8D877E", 0.9),
        M("Soil", "Site", "#6B5240", 1.0),
        M("Paint - Elastomeric", "Finish", "#EDEAE3", 0.85),
    };

    /// <summary>Adds any of these standard materials the project does not have yet (projects saved before they existed).</summary>
    public static void EnsureIn(Project p, IEnumerable<string> names)
    {
        foreach (var name in names.Distinct(StringComparer.OrdinalIgnoreCase))
            if (p.Material(name) == null && All().FirstOrDefault(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } m)
                p.Materials.Add(m);
    }

    private static Material M(string name, string cat, string color, double rough, double metallic = 0,
                              double opacity = 1, double transmission = 0, double density = 0, double rPerInch = 0,
                              (double w, double h)? tile = null, double emissive = 0) => new()
    {
        Name = name, Category = cat, Color = color, Roughness = rough, Metallic = metallic, Opacity = opacity,
        Transmission = transmission, Density = density, RPerInch = rPerInch,
        TileWidth = tile?.w ?? 4, TileHeight = tile?.h ?? 4, Emissive = emissive,
    };
}
