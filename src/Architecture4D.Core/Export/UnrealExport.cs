using System.Globalization;
using System.Text;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Export;

/// <summary>
/// A folder for Unreal Engine, Twinmotion or any engine that imports glTF: the building and site as one GLB
/// (real-world scale, materials and lights), the photoscanned plant and rock models the project uses (Poly Haven,
/// CC0, as downloaded), a placement list of every plant - where, which way, how big - and a README.
/// </summary>
public static class UnrealExport
{
    public sealed record Result(string Folder, int Plants, int Models, List<string> Missing);

    public static Result Write(Document doc, string folder)
    {
        Directory.CreateDirectory(folder);
        var p = doc.Project;
        var scene = Scene.From(doc);
        var bb = scene.Bounds();
        var origin = bb.IsEmpty ? Vec3.Zero : new Vec3(bb.Center.X, bb.Center.Y, bb.Min.Z);
        File.WriteAllBytes(Path.Combine(folder, Safe(p.Name) + ".glb"), GltfExporter.ToGlb(scene, origin));
        var ci = CultureInfo.InvariantCulture;
        var csv = new StringBuilder("name,species,model,model_file,x_ft,y_ft,z_ft,x_cm,y_cm,z_cm,yaw_deg,height_ft,spread_ft,seed\n");
        var copied = new HashSet<string>(); var missing = new List<string>();
        int plants = 0;
        foreach (var (e, g) in doc.All())
        {
            if (e is not Landscape.Plant pl) continue;
            var sp = Landscape.PlantLibrary.Find(pl.Species);
            var b = g.Bounds();
            double z = b.IsEmpty ? 0 : b.Min.Z;
            string file = "";
            if (sp?.Model is { } id)
            {
                if (Render.PlantModels.Downloaded(id) is { } gltf)
                {
                    var dest = Path.Combine(folder, "plants", id);
                    if (copied.Add(id)) Copy(Path.GetDirectoryName(gltf)!, dest);
                    file = $"plants/{id}/{Path.GetFileName(gltf)}";
                }
                else if (!missing.Contains(id)) missing.Add(id);
            }
            // centimetres from the GLB's origin, Unreal's way round: X forward, Y to the right (the model's Y mirrored), Z up
            double x = (pl.Location.X - origin.X) * 30.48, y = -(pl.Location.Y - origin.Y) * 30.48, zc = (z - origin.Z) * 30.48;
            csv.Append(string.Join(",", Csv(pl.Name), Csv(sp?.Common ?? pl.Species), sp?.Model ?? "", file,
                pl.Location.X.ToString("0.###", ci), pl.Location.Y.ToString("0.###", ci), z.ToString("0.###", ci),
                x.ToString("0.#", ci), y.ToString("0.#", ci), zc.ToString("0.#", ci), (-pl.Rotation).ToString("0.#", ci),
                pl.Height.ToString("0.##", ci), pl.Spread.ToString("0.##", ci), pl.Seed.ToString(ci))).Append('\n');
            plants++;
        }
        File.WriteAllText(Path.Combine(folder, "plant_placements.csv"), csv.ToString());
        File.WriteAllText(Path.Combine(folder, "README.txt"), $"""
            {p.Name} - for Unreal Engine, Twinmotion and other real-time engines
            =====================================================================

            {Safe(p.Name)}.glb     The building and site: walls, roofs, floors, openings, MEP, furniture, landscape
                                stand-ins, materials and lights, at real-world scale. Unreal Engine 5: drag it into
                                the Content Browser (or File > Import Into Level) - the glTF importer brings it in
                                Z-up in centimetres. Twinmotion: Import > glTF.
            plants/             The photoscanned plant and rock models the project uses, from Poly Haven
                                (polyhaven.com), CC0: free for any use. Import each .gltf the same way.
            plant_placements.csv  Every plant: species, model file, position (feet, and centimetres from the GLB's
                                origin with Y mirrored the way Unreal's importer does), yaw, height and spread.
                                Some model files hold several variants side by side: pick one per plant by seed
                                (seed modulo the number of variants).

            In Unreal, replace the stand-ins with the scanned models (select the stand-in actors and use Replace
            Selected Actors, or paint them with the Foliage tool), or place them from the CSV with a Python or
            Blueprint script. Sun and sky: add a Sun and Sky actor (or an HDRI Backdrop) and set its location.
            {(missing.Count > 0 ? $"\nNot yet downloaded (Landscape > Photoreal Plants downloads them): {string.Join(", ", missing)}" : "")}
            """);
        return new Result(folder, plants, copied.Count, missing);
    }

    private static void Copy(string from, string to)
    {
        foreach (var f in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(from, f);
            if (rel.StartsWith(".")) continue;
            var dest = Path.Combine(to, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(f, dest, overwrite: true);
        }
    }

    private static string Csv(string s) => s.Contains(',') || s.Contains('"') ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    private static string Safe(string s) => string.Concat(s.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c)).Trim();
}
