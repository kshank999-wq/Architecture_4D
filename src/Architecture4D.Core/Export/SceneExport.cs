using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Export;

/// <summary>One object to export: an element (or linked context like terrain) with meshes by material.</summary>
public sealed record SceneObject(Guid Id, string Name, string Category, IReadOnlyDictionary<string, Mesh> Meshes,
                                 IReadOnlyDictionary<string, string> Properties);

/// <summary>A camera for renders: eye, target, vertical field of view in degrees (model feet, Z up).</summary>
public sealed record SceneCamera(string Name, Vec3 Eye, Vec3 Target, double FovDeg = 50);

/// <summary>
/// A snapshot of the model ready for export or rendering: objects, materials, lights and cameras.
/// Visualisation never writes back into the model (VIS-01).
/// </summary>
public sealed class Scene
{
    public string Name { get; set; } = "Architecture 4D";
    public List<SceneObject> Objects { get; } = new();
    public Dictionary<string, Material> Materials { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<LightEmitter> Lights { get; } = new();
    public List<SceneCamera> Cameras { get; } = new();
    /// <summary>Sun direction (pointing from the sun toward the ground), or null for no sun.</summary>
    public Vec3? SunDirection { get; set; } = new Vec3(-0.45, 0.35, -0.82).Normalized();

    public Box3 Bounds()
    {
        var b = Box3.Empty;
        foreach (var o in Objects) foreach (var m in o.Meshes.Values) b = b.Union(m.Bounds());
        return b;
    }

    /// <summary>Builds a scene from a document. Rooms are left out (they are spaces, not solids).</summary>
    public static Scene From(Document doc, bool includeLinkedTerrain = true)
    {
        var p = doc.Project;
        var s = new Scene { Name = p.Name };
        foreach (var m in p.Materials) s.Materials[m.Name] = m;
        foreach (var (e, g) in doc.All())
        {
            if (e is Room) continue;
            var props = new Dictionary<string, string>
            {
                ["a4d:id"] = e.Id.ToString(),
                ["category"] = e.Category.ToString(),
                ["level"] = p.Level(e.LevelId)?.Name ?? "",
                ["phase"] = e.Phase,
            };
            if (e.Mark != null) props["mark"] = e.Mark;
            if (e is FamilyInstance fi) { props["family"] = fi.Family; props["type"] = fi.TypeName ?? ""; }
            if (e is Wall w) props["assembly"] = w.Assembly;
            if (e is Landscape.Terrain && Landscape.SiteSurface.For(p) is { } ground)
                props["a4d:groundLow"] = ground.Hull.Select(q => ground.ProposedAt(q) ?? 0).Min().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            if (e is Landscape.Plant plant && Landscape.PlantLibrary.Find(plant.Species) is { } sp)
            {
                // a render can swap the stand-in for the species' photoscanned model
                var ci = System.Globalization.CultureInfo.InvariantCulture;
                props["a4d:species"] = sp.Id;
                if (sp.Model != null) props["a4d:plantModel"] = sp.Model;
                props["a4d:plantAt"] = string.Create(ci, $"{plant.Location.X:0.###},{plant.Location.Y:0.###},{p.LevelElevation(plant.LevelId):0.###}");
                props["a4d:plantHeight"] = plant.Height.ToString("0.###", ci);
                props["a4d:plantSpread"] = plant.Spread.ToString("0.###", ci);
                props["a4d:plantRotation"] = plant.Rotation.ToString("0.#", ci);
                props["a4d:plantSeed"] = plant.Seed.ToString(ci);
            }
            foreach (var (k, v) in g.Quantities) props["qty:" + k] = v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            if (g.Meshes.Count > 0)
                s.Objects.Add(new SceneObject(e.Id, string.IsNullOrEmpty(e.Name) ? e.Category.ToString() : e.Name, e.Category.ToString(), g.Meshes, props));
            s.Lights.AddRange(g.Lights);
        }
        if (includeLinkedTerrain)
        {
            foreach (var link in p.CivilLinks.Where(l => l.Visible))
            {
                try
                {
                    var data = Interop.CivilSurveyReader.Read(link.CompanionPath);
                    var surf = data.Surfaces.FirstOrDefault(x => link.SiteSurface == null || x.Name == link.SiteSurface);
                    if (surf?.Tin is { } tin)
                    {
                        var mesh = tin.ToMesh(v => p.Location.FromSurvey(v) + link.AdditionalOffset);
                        s.Objects.Add(new SceneObject(link.Id, "Terrain: " + surf.Name, "Topography",
                            new Dictionary<string, Mesh> { ["Terrain"] = mesh }, new Dictionary<string, string> { ["source"] = link.Path }));
                    }
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException)
                {
                    // a missing or unreadable link leaves the terrain out of this export; the link panel reports why
                }
            }
        }
        var bb = s.Bounds();
        if (!bb.IsEmpty)
        {
            var c = bb.Center; var size = bb.Size;
            double r = Math.Max(size.X, Math.Max(size.Y, size.Z));
            s.Cameras.Add(new SceneCamera("Exterior SW", c + new Vec3(-r * 0.9, -r * 1.1, r * 0.45), c, 45));
            s.Cameras.Add(new SceneCamera("Exterior NE", c + new Vec3(r * 1.0, r * 0.9, r * 0.5), c, 45));
        }
        return s;
    }
}
