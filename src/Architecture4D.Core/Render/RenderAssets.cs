using System.Net.Http;

namespace Architecture4D.Core.Render;

/// <summary>What light an environment gives.</summary>
public enum SkyKind { Sunny, PartlyCloudy, Overcast, Sunset, Night, City, Interior }

/// <summary>An HDRI environment: a real sky (or room) photographed in every direction, which lights the scene and shows behind it.</summary>
public sealed record HdriAsset(string Id, string Name, SkyKind Kind, double Strength, bool KeepSun, string Note);

/// <summary>A tiling PBR texture: colour, roughness and a normal map, photographed at <see cref="TileFeet"/> across.</summary>
/// <remarks>A tinted texture keeps the material's own colour and takes only its grain and relief from the photograph (painted surfaces).</remarks>
public sealed record TextureAsset(string Id, string Name, double TileFeet, string[] Materials, bool Tint = false);

/// <summary>The image files of a texture once downloaded.</summary>
public sealed record TextureMaps(string Color, string? Roughness, string? Normal, double TileFeet, bool Tint = false);

/// <summary>
/// The sky and texture library for photoreal renders: HDRI environments for sun and sky, overcast,
/// sunset, night (with a moon light added) and interiors, and PBR textures for the materials a
/// building is made of. Every asset is from Poly Haven (polyhaven.com), CC0: free for any use,
/// including commercial, with no attribution required. Assets download once, the first time a render
/// uses them, and are kept under %LOCALAPPDATA%\Architecture4D\Assets.
/// </summary>
public static class RenderAssets
{
    public const string Source = "Poly Haven (polyhaven.com), CC0";

    public static readonly IReadOnlyList<HdriAsset> Skies = new HdriAsset[]
    {
        new("kloofendal_48d_partly_cloudy_puresky", "Clear day, a few clouds", SkyKind.Sunny, 1.0, true, "Bright midday sky with a crisp sun: the everyday exterior."),
        new("citrus_orchard_road_puresky", "Clear blue sky", SkyKind.Sunny, 1.0, true, "Deep blue, cloudless."),
        new("autumn_field_puresky", "Soft sunny afternoon", SkyKind.Sunny, 1.0, true, "Warm afternoon light."),
        new("kloppenheim_06_puresky", "Partly cloudy, late afternoon", SkyKind.PartlyCloudy, 1.0, true, "Broken cloud, long light."),
        new("lilienstein", "Partly cloudy, landscape", SkyKind.PartlyCloudy, 1.0, true, "Hills and cloud on the horizon."),
        new("meadow_2", "Meadow, scattered cloud", SkyKind.PartlyCloudy, 1.0, true, "Green ground and soft cloud."),
        new("overcast_soil_puresky", "Overcast, even light", SkyKind.Overcast, 1.2, false, "No hard shadows: good for materials and colour."),
        new("mud_road_puresky", "Overcast, bright", SkyKind.Overcast, 1.2, false, "Bright grey day."),
        new("cannon", "Overcast, cool", SkyKind.Overcast, 1.2, false, "Cool, flat light."),
        new("belfast_sunset_puresky", "Sunset", SkyKind.Sunset, 1.0, false, "Low warm sun at the horizon."),
        new("spruit_sunrise", "Sunrise", SkyKind.Sunset, 1.0, false, "Golden morning."),
        new("kiara_1_dawn", "Dawn", SkyKind.Sunset, 1.0, false, "Blue hour into first light."),
        new("the_sky_is_on_fire", "Dramatic sunset clouds", SkyKind.Sunset, 1.0, false, "Fiery clouds for a showpiece."),
        new("dikhololo_night", "Night, starry sky", SkyKind.Night, 1.0, false, "Stars and a dark horizon; a moon light is added."),
        new("satara_night_no_lamps", "Night, open land", SkyKind.Night, 1.0, false, "Deep night, no artificial light."),
        new("moonless_golf", "Moonless night", SkyKind.Night, 1.0, false, "Very dark: the building's own lights carry the scene."),
        new("shanghai_bund", "City at night", SkyKind.City, 1.0, false, "City lights all round."),
        new("canary_wharf", "City, daytime", SkyKind.City, 1.0, false, "Towers and street reflections."),
        new("brown_photostudio_02", "Interior, warm studio", SkyKind.Interior, 1.0, false, "Soft warm room light for interiors and products."),
        new("studio_small_09", "Interior, bright studio", SkyKind.Interior, 1.0, false, "Even white light."),
        new("fireplace", "Interior, living room by the fire", SkyKind.Interior, 1.0, false, "Warm, low interior light."),
    };

    /// <summary>Textures for the program's materials; tile sizes are the photographed size, so bricks come out brick-sized.</summary>
    public static readonly IReadOnlyList<TextureAsset> Textures = new TextureAsset[]
    {
        new("red_brick", "Red brick", 1.4 / 0.3048, new[] { "Brick - Red" }),
        new("red_brick_03", "Thin brick", 1.0 / 0.3048, new[] { "Brick - Thin" }),
        new("white_stucco", "White stucco", 2.0 / 0.3048, new[] { "Stucco - White", "Stucco - Finish Coat" }),
        new("beige_wall_001", "Plaster", 3.0 / 0.3048, new[] { "Stucco - Scratch Coat", "Stucco - Brown Coat" }),
        new("concrete_wall_003", "Concrete wall", 3.0 / 0.3048, new[] { "Concrete", "CMU" }),
        new("concrete_floor_02", "Polished concrete", 2.0 / 0.3048, new[] { "Concrete - Polished" }),
        new("rustic_stone_wall_02", "Stone wall", 2.0 / 0.3048, new[] { "Stone Veneer", "Stone - Limestone" }),
        new("laminate_floor_02", "Wood plank floor", 1.7 / 0.3048, new[] { "Wood - White Oak Floor" }),
        new("oak_veneer_01", "Oak", 1.83 / 0.3048, new[] { "Wood - Oak", "Wood - Maple" }),
        new("plywood", "Plywood", 0.5 / 0.3048, new[] { "Sheathing - Plywood", "Plywood - Birch" }),
        new("floor_tiles_06", "Floor tile", 2.0 / 0.3048, new[] { "Tile - Porcelain Grey" }),
        new("interior_tiles", "Wall tile", 1.9 / 0.3048, new[] { "Tile - White Subway" }),
        new("marble_01", "Marble", 1.5 / 0.3048, new[] { "Quartz - White" }),
        new("granite_tile", "Granite", 2.0 / 0.3048, new[] { "Granite - Black" }),
        new("grey_roof_01", "Asphalt shingles", 2.0 / 0.3048, new[] { "Roofing - Asphalt Shingle" }),
        new("grey_roof_tiles_02", "Slate", 2.0 / 0.3048, new[] { "Roofing - Slate" }),
        new("clay_roof_tiles", "Clay tile", 2.0 / 0.3048, new[] { "Roofing - Clay Tile" }),
        new("roof_tiles", "Concrete tile", 2.0 / 0.3048, new[] { "Roofing - Concrete Tile" }),
        new("box_profile_metal_sheet", "Standing seam", 2.0 / 0.3048, new[] { "Roofing - Standing Seam" }, Tint: true),
        new("corrugated_iron", "Corrugated metal", 1.12 / 0.3048, new[] { "Roofing - Corrugated Metal" }),
        new("bitumen", "Modified bitumen", 2.0 / 0.3048, new[] { "Roofing - Modified Bitumen" }),
        new("leafy_grass", "Lawn", 2.0 / 0.3048, new[] { "Grass" }, Tint: true),
        new("brown_mud_leaves_01", "Earth and leaves", 1.3 / 0.3048, new[] { "Terrain" }),
        new("gravelly_sand", "Gravel", 2.48 / 0.3048, new[] { "Gravel" }),
        new("bark_brown_02", "Tree bark", 1.0 / 0.3048, new[] { "Bark" }),
        new("forest_ground_04", "Mulch", 2.0 / 0.3048, new[] { "Mulch" }),
        new("sandy_gravel_02", "Decomposed granite", 2.53 / 0.3048, new[] { "Decomposed Granite" }),
        new("brick_pavement_02", "Brick pavers", 2.0 / 0.3048, new[] { "Pavers - Brick" }),
        new("concrete_pavement", "Concrete paving", 2.0 / 0.3048, new[] { "Concrete Paving" }),
        new("stone_tiles_02", "Flagstone", 2.0 / 0.3048, new[] { "Flagstone" }),
        new("cobblestone_floor_04", "Cobblestone", 2.0 / 0.3048, new[] { "Cobblestone" }),
        new("farm_soil", "Soil", 2.0 / 0.3048, new[] { "Soil" }),
        new("asphalt_02", "Asphalt", 3.0 / 0.3048, new[] { "Asphalt" }),
        new("weathered_plank_siding", "Wood lap siding", 1.57 / 0.3048, new[] { "Siding - Wood Lap" }),
        new("weathered_plank_siding", "Painted lap siding", 1.57 / 0.3048, new[] { "Siding - Fiber Cement", "Siding - Vinyl" }, Tint: true),
        new("oriented_strand_board", "OSB", 2.51 / 0.3048, new[] { "Sheathing - OSB" }),
        new("painted_plaster_wall", "Painted wall", 2.0 / 0.3048, new[] { "Gypsum Board", "Paint - Warm White", "Paint - Sage", "Paint - Charcoal", "Paint - Elastomeric" }, Tint: true),
    };

    public static HdriAsset? Sky(string id) => Skies.FirstOrDefault(s => s.Id == id);

    /// <summary>The texture for a material, if there is one.</summary>
    public static TextureAsset? TextureFor(string material) =>
        Textures.FirstOrDefault(t => t.Materials.Any(m => m.Equals(material, StringComparison.OrdinalIgnoreCase)));

    public static string HdriUrl(string id) => $"https://dl.polyhaven.org/file/ph-assets/HDRIs/hdr/2k/{id}_2k.hdr";
    public static string TextureUrl(string id, string map) => $"https://dl.polyhaven.org/file/ph-assets/Textures/jpg/2k/{id}/{id}_{map}_2k.jpg";

    public static string CacheFolder { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Architecture4D", "Assets");

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(5) };

    /// <summary>The sky's image on disk, downloading it the first time.</summary>
    public static async Task<string> EnsureSkyAsync(string id, CancellationToken ct = default)
    {
        var file = Path.Combine(CacheFolder, "hdri", $"{id}_2k.hdr");
        await Download(HdriUrl(id), file, ct);
        return file;
    }

    /// <summary>A texture's maps on disk (colour, roughness, OpenGL normal), downloading them the first time.</summary>
    public static async Task<TextureMaps> EnsureTextureAsync(TextureAsset t, CancellationToken ct = default)
    {
        var dir = Path.Combine(CacheFolder, "textures", t.Id);
        string F(string map) => Path.Combine(dir, $"{t.Id}_{map}_2k.jpg");
        await Download(TextureUrl(t.Id, "diff"), F("diff"), ct);
        string? rough = F("rough"), normal = F("nor_gl");
        try { await Download(TextureUrl(t.Id, "rough"), rough, ct); } catch (HttpRequestException) { rough = null; }
        try { await Download(TextureUrl(t.Id, "nor_gl"), normal, ct); } catch (HttpRequestException) { normal = null; }
        return new TextureMaps(F("diff"), rough, normal, t.TileFeet, t.Tint);
    }

    /// <summary>
    /// A plant's photoscanned model (glTF with its buffers and textures) on disk, downloading it the
    /// first time: the file list comes from Poly Haven's API.
    /// </summary>
    public static async Task<string> EnsurePlantModelAsync(string id, CancellationToken ct = default)
    {
        var dir = Path.Combine(CacheFolder, "models", id);
        var gltf = Path.Combine(dir, $"{id}_1k.gltf");
        if (File.Exists(gltf) && File.Exists(Path.Combine(dir, ".complete"))) return gltf;
        using var doc = System.Text.Json.JsonDocument.Parse(await Http.GetStringAsync($"https://api.polyhaven.com/files/{id}", ct));
        var entry = doc.RootElement.GetProperty("gltf").GetProperty("1k").GetProperty("gltf");
        await Download(entry.GetProperty("url").GetString()!, gltf, ct);
        foreach (var inc in entry.GetProperty("include").EnumerateObject())
        {
            var rel = inc.Name.Replace('/', Path.DirectorySeparatorChar);
            if (rel.Contains("..")) continue;
            await Download(inc.Value.GetProperty("url").GetString()!, Path.Combine(dir, rel), ct);
        }
        await File.WriteAllTextAsync(Path.Combine(dir, ".complete"), DateTime.UtcNow.ToString("o"), ct);
        return gltf;
    }

    private static async Task Download(string url, string file, CancellationToken ct)
    {
        if (File.Exists(file) && new FileInfo(file).Length > 0) return;
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var tmp = file + ".part";
        using (var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            response.EnsureSuccessStatusCode();
            await using var input = await response.Content.ReadAsStreamAsync(ct);
            await using var output = File.Create(tmp);
            await input.CopyToAsync(output, ct);
        }
        File.Move(tmp, file, overwrite: true);
    }
}
