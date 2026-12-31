using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Landscape;

/// <summary>What shape a plant grows in: how it is drawn in 3D and in plan.</summary>
public enum PlantForm { ShadeTree, FloweringTree, Conifer, Palm, Shrub, Hedge, Grass, Groundcover, Flower, Succulent, Potted, Boulder }

/// <summary>How much water a plant needs, for the planting schedule (WUCOLS-style).</summary>
public enum WaterUse { VeryLow, Low, Moderate, High }

/// <summary>
/// A plant in the library: its names, form, typical mature size, foliage and water use, and — where
/// there is one — the photoscanned model (Poly Haven, CC0) a photoreal render swaps in for it.
/// </summary>
public sealed record PlantSpecies(string Id, string Common, string Botanical, PlantForm Form, double Height, double Spread,
                                  string Foliage, bool Evergreen, WaterUse Water, string? Model = null, string Flower = "", string Note = "");

/// <summary>
/// The landscape plant library: trees, conifers and palms; shrubs and hedges; grasses, groundcovers
/// and flowers; succulents, pots and boulders. Sizes are typical mature sizes in feet; each placed
/// plant can be set to its own height and spread.
/// </summary>
public static class PlantLibrary
{
    public static readonly IReadOnlyList<PlantSpecies> All = new PlantSpecies[]
    {
        // ---- trees
        new("oak", "Coast live oak", "Quercus agrifolia", PlantForm.ShadeTree, 30, 35, "Foliage - Dark Green", true, WaterUse.Low, "island_tree_01", Note: "Broad evergreen shade tree."),
        new("shade-tree", "Shade tree", "Ulmus / Zelkova", PlantForm.ShadeTree, 35, 35, "Foliage - Green", false, WaterUse.Moderate, "island_tree_02", Note: "Deciduous street and yard tree."),
        new("maple", "Red maple", "Acer rubrum", PlantForm.ShadeTree, 40, 30, "Foliage - Green", false, WaterUse.Moderate, "island_tree_03", Note: "Brilliant red in autumn."),
        new("small-tree", "Small ornamental tree", "Cercis / Prunus", PlantForm.ShadeTree, 18, 16, "Foliage - Green", false, WaterUse.Moderate, "tree_small_02"),
        new("jacaranda", "Jacaranda", "Jacaranda mimosifolia", PlantForm.FloweringTree, 30, 30, "Foliage - Green", false, WaterUse.Moderate, "jacaranda_tree", "Flower - Purple", "Purple flowers in late spring."),
        new("crape-myrtle", "Crape myrtle", "Lagerstroemia indica", PlantForm.FloweringTree, 18, 14, "Foliage - Green", false, WaterUse.Low, null, "Flower - Pink", "Summer flowers, smooth bark."),
        new("olive", "Olive", "Olea europaea", PlantForm.ShadeTree, 22, 22, "Foliage - Grey Green", true, WaterUse.Low, null, Note: "Silvery, drought tolerant."),
        new("sumac", "African sumac", "Searsia lancea", PlantForm.ShadeTree, 22, 25, "Foliage - Dark Green", true, WaterUse.Low, "searsia_lucida"),
        new("pine", "Pine", "Pinus", PlantForm.Conifer, 50, 25, "Foliage - Conifer", true, WaterUse.Low),
        new("spruce", "Spruce / fir", "Picea / Abies", PlantForm.Conifer, 40, 15, "Foliage - Conifer", true, WaterUse.Moderate, "fir_sapling_medium"),
        new("pine-sapling", "Young pine", "Pinus (nursery size)", PlantForm.Conifer, 5, 3, "Foliage - Conifer", true, WaterUse.Low),
        new("quiver-tree", "Quiver tree", "Aloidendron dichotomum", PlantForm.Succulent, 15, 10, "Foliage - Blue Grey", true, WaterUse.VeryLow, "quiver_tree_01", Note: "Sculptural tree aloe for dry gardens."),
        new("money-tree", "Money tree", "Pachira aquatica", PlantForm.Potted, 6, 3, "Foliage - Green", true, WaterUse.Moderate, "pachira_aquatica_01"),
        new("cypress", "Italian cypress", "Cupressus sempervirens", PlantForm.Conifer, 35, 5, "Foliage - Conifer", true, WaterUse.Low, Note: "Narrow column."),
        new("fan-palm", "Mexican fan palm", "Washingtonia robusta", PlantForm.Palm, 50, 12, "Foliage - Green", true, WaterUse.Low),
        new("queen-palm", "Queen palm", "Syagrus romanzoffiana", PlantForm.Palm, 35, 20, "Foliage - Green", true, WaterUse.Moderate),
        // ---- shrubs and hedges
        new("boxwood", "Boxwood", "Buxus", PlantForm.Shrub, 3, 3, "Foliage - Dark Green", true, WaterUse.Moderate, Note: "Clips into balls and hedges."),
        new("flowering-shrub", "Flowering shrub", "Escallonia / Abelia", PlantForm.Shrub, 5, 6, "Foliage - Green", true, WaterUse.Moderate, "shrub_04", "Flower - White"),
        new("rosemary", "Rosemary", "Salvia rosmarinus", PlantForm.Shrub, 3, 4, "Foliage - Grey Green", true, WaterUse.Low, null, "Flower - Blue"),
        new("hydrangea", "Hydrangea", "Hydrangea macrophylla", PlantForm.Shrub, 5, 5, "Foliage - Green", false, WaterUse.High, "shrub_01", "Flower - Blue"),
        new("fern", "Fern", "Polystichum", PlantForm.Shrub, 2.5, 3, "Foliage - Green", true, WaterUse.High, "fern_02", Note: "Shade."),
        new("shrub-rounded", "Rounded shrub", "Pittosporum / Viburnum", PlantForm.Shrub, 4, 5, "Foliage - Green", true, WaterUse.Moderate, "shrub_02"),
        new("shrub-open", "Open shrub", "Searsia burchellii", PlantForm.Shrub, 6, 6, "Foliage - Dark Green", true, WaterUse.Low, "searsia_burchellii"),
        new("rooibos", "Wild rooibos", "Aspalathus", PlantForm.Shrub, 4, 4, "Foliage - Grey Green", true, WaterUse.Low, "wild_rooibos_bush"),
        new("shrub-dense", "Dense shrub", "Rhaphiolepis / Ligustrum", PlantForm.Shrub, 5, 5, "Foliage - Dark Green", true, WaterUse.Moderate, "shrub_03"),
        new("hedge", "Hedge (privet / laurel)", "Ligustrum / Prunus", PlantForm.Hedge, 6, 3, "Foliage - Dark Green", true, WaterUse.Moderate, Note: "Clipped; plant in rows."),
        // ---- grasses, groundcovers and flowers
        new("ornamental-grass", "Ornamental grass", "Pennisetum / Miscanthus", PlantForm.Grass, 3, 3, "Foliage - Grass", false, WaterUse.Low, "grass_medium_02"),
        new("blue-fescue", "Blue fescue", "Festuca glauca", PlantForm.Grass, 1, 1, "Foliage - Grey Green", true, WaterUse.Low),
        new("lawn-clump", "Turf grass clump", "Cynodon dactylon", PlantForm.Grass, 0.5, 1.5, "Foliage - Grass", true, WaterUse.High, "grass_bermuda_01"),
        new("lavender", "Lavender", "Lavandula", PlantForm.Flower, 2, 2.5, "Foliage - Grey Green", true, WaterUse.Low, null, "Flower - Purple"),
        new("wildflowers", "Wildflowers", "Heliophila / mixed", PlantForm.Flower, 1.5, 2, "Foliage - Green", false, WaterUse.Low, "flower_heliophila", "Flower - Blue"),
        new("gazania", "Gazania", "Gazania rigens", PlantForm.Flower, 0.8, 1, "Foliage - Grey Green", true, WaterUse.Low, "flower_gazania", "Flower - Orange"),
        new("ursinia", "Ursinia daisy", "Ursinia", PlantForm.Flower, 1, 1, "Foliage - Green", false, WaterUse.Low, "flower_ursinia", "Flower - Yellow"),
        new("dandelion", "Dandelion", "Taraxacum", PlantForm.Flower, 0.5, 0.6, "Foliage - Green", false, WaterUse.Moderate, "dandelion_01", "Flower - Yellow"),
        new("iceplant", "Iceplant", "Mesembryanthemum crystallinum", PlantForm.Groundcover, 0.4, 2, "Foliage - Grey Green", true, WaterUse.VeryLow, "crystalline_iceplant"),
        new("moss", "Moss", "Bryophyta", PlantForm.Groundcover, 0.15, 1.5, "Foliage - Green", true, WaterUse.High, "moss_01"),
        new("periwinkle", "Periwinkle", "Vinca minor", PlantForm.Groundcover, 0.5, 3, "Foliage - Dark Green", true, WaterUse.Moderate, "periwinkle_plant", "Flower - Purple"),
        new("creeping-thyme", "Creeping thyme", "Thymus serpyllum", PlantForm.Groundcover, 0.25, 1.5, "Foliage - Green", true, WaterUse.Low, null, "Flower - Pink"),
        // ---- succulents, pots, rocks
        new("agave", "Agave", "Agave americana", PlantForm.Succulent, 4, 6, "Foliage - Blue Grey", true, WaterUse.VeryLow),
        new("succulent-shrub", "Succulent shrub", "Othonna / Portulacaria", PlantForm.Succulent, 3, 4, "Foliage - Grey Green", true, WaterUse.VeryLow, "othonna_cerarioides"),
        new("potted-palm", "Potted plant, large", "Ficus / Dracaena", PlantForm.Potted, 5, 2.5, "Foliage - Green", true, WaterUse.Moderate, "potted_plant_01"),
        new("potted-plant", "Potted plant", "Spathiphyllum", PlantForm.Potted, 2.5, 2, "Foliage - Green", true, WaterUse.Moderate, "potted_plant_02"),
        new("potted-succulent", "Potted succulent", "Echeveria", PlantForm.Potted, 0.8, 0.6, "Foliage - Blue Grey", true, WaterUse.VeryLow, "potted_plant_04"),
        new("boulder", "Boulder", "—", PlantForm.Boulder, 3, 4, "Stone - Limestone", true, WaterUse.VeryLow, "boulder_01"),
        new("mossy-rocks", "Mossy rocks", "—", PlantForm.Boulder, 1.5, 6, "Stone - Limestone", true, WaterUse.VeryLow, "rock_moss_set_01"),
        new("granite-boulder", "Granite boulder", "—", PlantForm.Boulder, 4, 5, "Stone - Limestone", true, WaterUse.VeryLow, "namaqualand_boulder_02", Note: "Photoscanned weathered granite."),
        new("flat-boulder", "Flat boulder (seat)", "—", PlantForm.Boulder, 2, 5, "Stone - Limestone", true, WaterUse.VeryLow, "namaqualand_boulder_05"),
        new("boulder-group", "Boulder group", "—", PlantForm.Boulder, 3, 8, "Stone - Limestone", true, WaterUse.VeryLow, "namaqualand_boulders_01"),
        new("stones", "Stones and cobbles", "—", PlantForm.Boulder, 0.6, 4, "Stone - Limestone", true, WaterUse.VeryLow, "namaqualand_stones_01"),
        new("small-rocks", "Small rocks scatter", "—", PlantForm.Boulder, 0.4, 3, "Stone - Limestone", true, WaterUse.VeryLow, "sand_rocks_small_01"),
        new("river-rock", "Rounded stone", "—", PlantForm.Boulder, 1.2, 2, "Stone - Limestone", true, WaterUse.VeryLow, "stone_01"),
        new("rock", "Rock", "—", PlantForm.Boulder, 2, 3, "Stone - Limestone", true, WaterUse.VeryLow, "rock_07"),
        new("stump", "Tree stump", "—", PlantForm.Boulder, 1.5, 2.5, "Bark", true, WaterUse.VeryLow, "tree_stump_01"),
    };

    public static PlantSpecies? Find(string id) => All.FirstOrDefault(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    public static string FormLabel(PlantForm f) => f switch
    {
        PlantForm.ShadeTree => "Tree", PlantForm.FloweringTree => "Flowering tree", PlantForm.Conifer => "Conifer", PlantForm.Palm => "Palm",
        PlantForm.Shrub => "Shrub", PlantForm.Hedge => "Hedge", PlantForm.Grass => "Grass", PlantForm.Groundcover => "Groundcover",
        PlantForm.Flower => "Perennial", PlantForm.Succulent => "Succulent", PlantForm.Potted => "Potted", _ => "Boulder",
    };

    public static bool IsTree(PlantForm f) => f is PlantForm.ShadeTree or PlantForm.FloweringTree or PlantForm.Conifer or PlantForm.Palm;

    /// <summary>Points along a line at a spacing, for a row or hedge: the first at the start, the last no further than the end.</summary>
    public static List<Vec2> Row(Vec2 a, Vec2 b, double spacing)
    {
        var pts = new List<Vec2>();
        double len = a.DistanceTo(b);
        if (spacing <= 0.1) spacing = 0.1;
        int n = Math.Max(1, (int)Math.Floor(len / spacing + 1e-9) + 1);
        var d = len < 1e-9 ? new Vec2(1, 0) : (b - a) * (1 / len);
        for (int i = 0; i < n; i++) pts.Add(a + d * (i * spacing));
        return pts;
    }

    /// <summary>
    /// Points scattered over an area at about a spacing, none closer than 0.8 of it (dart throwing,
    /// seeded so the same area plants the same way), for mass planting.
    /// </summary>
    public static List<Vec2> Scatter(IReadOnlyList<Vec2> area, double spacing, int seed = 1, int maxPoints = 2000)
    {
        var pts = new List<Vec2>();
        if (area.Count < 3 || spacing <= 0.1) return pts;
        double x0 = area.Min(p => p.X), x1 = area.Max(p => p.X), y0 = area.Min(p => p.Y), y1 = area.Max(p => p.Y);
        double areaSf = Math.Abs(Polygon.SignedArea(area));
        int target = Math.Min(maxPoints, (int)Math.Ceiling(areaSf / (spacing * spacing * 0.866)));
        var rnd = new Random(seed);
        double min2 = (spacing * 0.8) * (spacing * 0.8);
        for (int tries = 0; tries < target * 30 && pts.Count < target; tries++)
        {
            var q = new Vec2(x0 + rnd.NextDouble() * (x1 - x0), y0 + rnd.NextDouble() * (y1 - y0));
            if (!Editing.AreaSelection.Inside(area, q)) continue;
            if (pts.Any(p => (p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y) < min2)) continue;
            pts.Add(q);
        }
        return pts;
    }
}
