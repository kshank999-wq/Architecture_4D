using System.Text.Json;
using Architecture4D.Core.Geometry;

namespace Architecture4D.Core.Render;

/// <summary>A piece of a glTF model: its triangles (model feet, Z up) and what it is painted with.</summary>
public sealed record GltfPart(Mesh Mesh, string Color, string? Texture, bool Cutout);

/// <summary>
/// Reads the triangles of a glTF model (the photoscanned plants and rocks): every mesh of every node with the
/// node transforms applied, positions, normals and texture coordinates, and each material's base colour and
/// colour texture. glTF is metres with Y up; the parts come back in feet with Z up, standing on z = 0.
/// </summary>
public static class GltfReader
{
    public static List<GltfPart> Read(string path)
    {
        var dir = Path.GetDirectoryName(path)!;
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var root = doc.RootElement;
        var buffers = root.GetProperty("buffers").EnumerateArray().Select(b => File.ReadAllBytes(Path.Combine(dir, Uri.UnescapeDataString(b.GetProperty("uri").GetString()!)))).ToList();
        var views = root.GetProperty("bufferViews").EnumerateArray().ToList();
        var accessors = root.GetProperty("accessors").EnumerateArray().ToList();
        var meshes = root.GetProperty("meshes").EnumerateArray().ToList();
        var materials = root.TryGetProperty("materials", out var ms) ? ms.EnumerateArray().ToList() : new();
        var textures = root.TryGetProperty("textures", out var ts) ? ts.EnumerateArray().ToList() : new();
        var images = root.TryGetProperty("images", out var im) ? im.EnumerateArray().ToList() : new();
        var nodes = root.GetProperty("nodes").EnumerateArray().ToList();

        float[] Floats(int accessor, out int comps)
        {
            var a = accessors[accessor];
            int count = a.GetProperty("count").GetInt32();
            comps = a.GetProperty("type").GetString() switch { "VEC2" => 2, "VEC3" => 3, "VEC4" => 4, _ => 1 };
            var v = views[a.GetProperty("bufferView").GetInt32()];
            var buf = buffers[v.TryGetProperty("buffer", out var bb) ? bb.GetInt32() : 0];
            int off = (v.TryGetProperty("byteOffset", out var vo) ? vo.GetInt32() : 0) + (a.TryGetProperty("byteOffset", out var ao) ? ao.GetInt32() : 0);
            int stride = v.TryGetProperty("byteStride", out var st) ? st.GetInt32() : comps * 4;
            var r = new float[count * comps];
            for (int i = 0; i < count; i++)
                for (int c = 0; c < comps; c++) r[i * comps + c] = BitConverter.ToSingle(buf, off + i * stride + c * 4);
            return r;
        }
        int[] Ints(int accessor)
        {
            var a = accessors[accessor];
            int count = a.GetProperty("count").GetInt32(), type = a.GetProperty("componentType").GetInt32();
            var v = views[a.GetProperty("bufferView").GetInt32()];
            var buf = buffers[v.TryGetProperty("buffer", out var bb) ? bb.GetInt32() : 0];
            int off = (v.TryGetProperty("byteOffset", out var vo) ? vo.GetInt32() : 0) + (a.TryGetProperty("byteOffset", out var ao) ? ao.GetInt32() : 0);
            var r = new int[count];
            for (int i = 0; i < count; i++)
                r[i] = type switch { 5125 => (int)BitConverter.ToUInt32(buf, off + i * 4), 5123 => BitConverter.ToUInt16(buf, off + i * 2), _ => buf[off + i] };
            return r;
        }
        (string color, string? tex, bool cutout) Material(int? index)
        {
            if (index is not { } i || i >= materials.Count) return ("#7FA35A", null, false);
            var m = materials[i];
            string color = "#B0B0B0"; string? tex = null;
            if (m.TryGetProperty("pbrMetallicRoughness", out var pbr))
            {
                if (pbr.TryGetProperty("baseColorFactor", out var f))
                {
                    var c = f.EnumerateArray().Select(x => x.GetDouble()).ToArray();
                    color = $"#{(int)(Math.Pow(c[0], 1 / 2.2) * 255):X2}{(int)(Math.Pow(c[1], 1 / 2.2) * 255):X2}{(int)(Math.Pow(c[2], 1 / 2.2) * 255):X2}";
                }
                if (pbr.TryGetProperty("baseColorTexture", out var bt) && bt.GetProperty("index").GetInt32() is var ti && ti < textures.Count
                    && textures[ti].TryGetProperty("source", out var src) && src.GetInt32() < images.Count && images[src.GetInt32()].TryGetProperty("uri", out var uri))
                    tex = Path.Combine(dir, Uri.UnescapeDataString(uri.GetString()!));
            }
            bool cut = m.TryGetProperty("alphaMode", out var am) && am.GetString() is "MASK" or "BLEND";
            return (color, tex, cut);
        }

        var parts = new List<GltfPart>();
        void Walk(int ni, Mat4 parent)
        {
            var n = nodes[ni];
            var local = Mat4.Identity;
            if (n.TryGetProperty("matrix", out var mx))
            {
                var a = mx.EnumerateArray().Select(x => x.GetDouble()).ToArray();
                local = Mat4.FromColumnMajor(a);
            }
            else
            {
                var t = n.TryGetProperty("translation", out var tr) ? tr.EnumerateArray().Select(x => x.GetDouble()).ToArray() : new[] { 0.0, 0, 0 };
                var r = n.TryGetProperty("rotation", out var ro) ? ro.EnumerateArray().Select(x => x.GetDouble()).ToArray() : new[] { 0.0, 0, 0, 1 };
                var s = n.TryGetProperty("scale", out var sc) ? sc.EnumerateArray().Select(x => x.GetDouble()).ToArray() : new[] { 1.0, 1, 1 };
                local = Mat4.Translation(new Vec3(t[0], t[1], t[2])) * Mat4.FromQuaternion(r[0], r[1], r[2], r[3]) * Mat4.Scale(new Vec3(s[0], s[1], s[2]));
            }
            var world = parent * local;
            if (n.TryGetProperty("mesh", out var mi))
                foreach (var prim in meshes[mi.GetInt32()].GetProperty("primitives").EnumerateArray())
                {
                    if (prim.TryGetProperty("mode", out var mode) && mode.GetInt32() != 4) continue;
                    var at = prim.GetProperty("attributes");
                    var pos = Floats(at.GetProperty("POSITION").GetInt32(), out _);
                    float[]? nor = at.TryGetProperty("NORMAL", out var na) ? Floats(na.GetInt32(), out _) : null;
                    float[]? uv = at.TryGetProperty("TEXCOORD_0", out var ua) ? Floats(ua.GetInt32(), out _) : null;
                    int count = pos.Length / 3;
                    var idx = prim.TryGetProperty("indices", out var ia) ? Ints(ia.GetInt32()) : Enumerable.Range(0, count).ToArray();
                    var (color, tex, cut) = Material(prim.TryGetProperty("material", out var mat) ? mat.GetInt32() : null);
                    var mesh = new Mesh();
                    const double ft = 3.28084;
                    for (int i = 0; i < count; i++)
                    {
                        var p = world.TransformPoint(new Vec3(pos[i * 3], pos[i * 3 + 1], pos[i * 3 + 2]));
                        mesh.Positions.Add(new Vec3(p.X * ft, -p.Z * ft, p.Y * ft));   // Y-up metres to Z-up feet
                        if (nor != null) { var q = world.TransformDirection(new Vec3(nor[i * 3], nor[i * 3 + 1], nor[i * 3 + 2])).Normalized(); mesh.Normals.Add(new Vec3(q.X, -q.Z, q.Y)); }
                        else mesh.Normals.Add(new Vec3(0, 0, 1));
                        mesh.Uvs.Add(uv != null ? new Vec2(uv[i * 2], uv[i * 2 + 1]) : default);
                    }
                    mesh.Indices.AddRange(idx);
                    parts.Add(new GltfPart(mesh, color, tex, cut));
                }
            if (n.TryGetProperty("children", out var ch)) foreach (var c in ch.EnumerateArray()) Walk(c.GetInt32(), world);
        }
        var scene = root.TryGetProperty("scenes", out var sc0) ? sc0.EnumerateArray().ElementAt(root.TryGetProperty("scene", out var s0) ? s0.GetInt32() : 0) : default;
        var roots = scene.ValueKind == JsonValueKind.Object && scene.TryGetProperty("nodes", out var rn) ? rn.EnumerateArray().Select(x => x.GetInt32()).ToList() : Enumerable.Range(0, nodes.Count).ToList();
        foreach (var r in roots) Walk(r, Mat4.Identity);
        // stand it on z = 0, centred in plan
        var b = Box3.Empty;
        foreach (var p in parts) b = b.Union(p.Mesh.Bounds());
        if (!b.IsEmpty)
        {
            var shift = new Vec3(-(b.Min.X + b.Max.X) / 2, -(b.Min.Y + b.Max.Y) / 2, -b.Min.Z);
            foreach (var p in parts) for (int i = 0; i < p.Mesh.Positions.Count; i++) p.Mesh.Positions[i] += shift;
        }
        return parts;
    }
}

/// <summary>The photoscanned models in the 3D view: read once, split into the variants a file holds, kept for every plant of the species.</summary>
public static class PlantModels
{
    /// <summary>Models larger than this (MB on disk) stay stand-ins in the interactive view (the dense tree scans); renders use them all.</summary>
    public const double MaxViewMegabytes = 12;
    private static readonly Dictionary<string, List<List<GltfPart>>?> Cache = new();

    /// <summary>The model's file when it has been downloaded.</summary>
    public static string? Downloaded(string id)
    {
        var dir = Path.Combine(RenderAssets.CacheFolder, "models", id);
        var gltf = Path.Combine(dir, $"{id}_1k.gltf");
        return File.Exists(gltf) && File.Exists(Path.Combine(dir, ".complete")) ? gltf : null;
    }

    public static double Megabytes(string gltf) => new DirectoryInfo(Path.GetDirectoryName(gltf)!).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) / 1048576.0;

    /// <summary>The variants of a downloaded model small enough to show, each standing on z = 0 centred in plan; null when there is none.</summary>
    public static List<List<GltfPart>>? Variants(string id)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(id, out var v)) return v;
            List<List<GltfPart>>? result = null;
            try
            {
                if (Downloaded(id) is { } path && Megabytes(path) <= MaxViewMegabytes) result = Split(GltfReader.Read(path));
            }
            catch (Exception) { result = null; }
            Cache[id] = result;
            return result;
        }
    }

    public static void Forget(string id) { lock (Cache) Cache.Remove(id); }

    /// <summary>Parts grouped by where they stand: a file of four shrubs side by side is four variants.</summary>
    public static List<List<GltfPart>> Split(List<GltfPart> parts)
    {
        var clusters = new List<(List<GltfPart> parts, Box3 box)>();
        foreach (var p in parts)
        {
            var b = p.Mesh.Bounds();
            double m = 0.02 * Math.Max(Math.Max(b.Size.X, b.Size.Y), 0.01);
            int at = clusters.FindIndex(c => b.Min.X <= c.box.Max.X + m && b.Max.X >= c.box.Min.X - m && b.Min.Y <= c.box.Max.Y + m && b.Max.Y >= c.box.Min.Y - m);
            if (at < 0) clusters.Add((new List<GltfPart> { p }, b));
            else clusters[at] = (clusters[at].parts.Append(p).ToList(), clusters[at].box.Union(b));
        }
        // each variant recentred on its own footprint, standing on zero
        var list = new List<List<GltfPart>>();
        foreach (var (ps, box) in clusters)
        {
            var shift = new Vec3(-(box.Min.X + box.Max.X) / 2, -(box.Min.Y + box.Max.Y) / 2, -box.Min.Z);
            list.Add(ps.Select(p =>
            {
                var m = new Mesh();
                m.Positions.AddRange(p.Mesh.Positions.Select(q => q + shift)); m.Normals.AddRange(p.Mesh.Normals); m.Uvs.AddRange(p.Mesh.Uvs); m.Indices.AddRange(p.Mesh.Indices);
                return p with { Mesh = m };
            }).ToList());
        }
        return list;
    }
}
