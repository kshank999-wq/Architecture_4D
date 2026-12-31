using System.Globalization;
using System.Text;

namespace Architecture4D.Core.Export;

/// <summary>
/// Wavefront OBJ + MTL, for tools that read nothing newer (older renderers, CNC and 3D-printing
/// software). Mesh only — names survive as groups, BIM data does not (XCH-02: never labelled BIM).
/// Units are feet; Z stays up (most OBJ importers offer "Z up" on import).
/// </summary>
public static class ObjExporter
{
    public static (string obj, string mtl) Write(Scene scene, string mtlFileName)
    {
        var ci = CultureInfo.InvariantCulture;
        var obj = new StringBuilder();
        var mtl = new StringBuilder();
        obj.AppendLine("# Architecture 4D — units: feet, Z up. Mesh only; use IFC for BIM data.");
        obj.AppendLine($"mtllib {mtlFileName}");
        int vBase = 1;
        var usedMats = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var o in scene.Objects)
        {
            obj.AppendLine($"g {Safe(o.Name)}_{o.Id.ToString()[..8]}");
            foreach (var (matName, mesh) in o.Meshes)
            {
                usedMats.Add(matName);
                obj.AppendLine($"usemtl {Safe(matName)}");
                foreach (var p in mesh.Positions) obj.AppendLine(string.Create(ci, $"v {p.X:0.######} {p.Y:0.######} {p.Z:0.######}"));
                foreach (var n in mesh.Normals) obj.AppendLine(string.Create(ci, $"vn {n.X:0.####} {n.Y:0.####} {n.Z:0.####}"));
                for (int i = 0; i < mesh.Indices.Count; i += 3)
                {
                    int a = mesh.Indices[i] + vBase, b = mesh.Indices[i + 1] + vBase, c = mesh.Indices[i + 2] + vBase;
                    obj.AppendLine($"f {a}//{a} {b}//{b} {c}//{c}");
                }
                vBase += mesh.Positions.Count;
            }
        }
        foreach (var name in usedMats)
        {
            scene.Materials.TryGetValue(name, out var m);
            var (r, g, b) = m?.Rgb() ?? (0.75, 0.75, 0.75);
            mtl.AppendLine($"newmtl {Safe(name)}");
            mtl.AppendLine(string.Create(ci, $"Kd {r:0.###} {g:0.###} {b:0.###}"));
            mtl.AppendLine(string.Create(ci, $"d {m?.Opacity ?? 1:0.###}"));
            mtl.AppendLine(string.Create(ci, $"Ns {(1 - (m?.Roughness ?? 0.7)) * 900 + 10:0}"));
            if (m?.Texture != null) mtl.AppendLine($"map_Kd {m.Texture}");
            mtl.AppendLine();
        }
        return (obj.ToString(), mtl.ToString());
    }

    private static string Safe(string s) => new(s.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
}
