using System.Text;
using System.Text.Json.Nodes;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Export;

/// <summary>
/// Writes a scene as binary glTF 2.0 (.glb): the hand-off format for photoreal rendering in
/// Blender/Cycles, Unreal, Twinmotion, D5 Render, Omniverse, Enscape and V-Ray (via Blender, 3ds Max
/// or SketchUp importers). Units are converted to metres and axes to glTF's Y-up. Each element is a
/// named node carrying its BIM id and properties in "extras", so renderers keep the link to the
/// model. Glass uses KHR_materials_transmission/ior; fixtures become KHR_lights_punctual lights with
/// intensities from their lumen output.
/// </summary>
public static class GltfExporter
{
    private const double M = 1 / Units.Length.FeetPerMetre;

    private static float[] ToGltf(Vec3 p, Vec3 origin) =>
        new[] { (float)((p.X - origin.X) * M), (float)((p.Z - origin.Z) * M), (float)(-(p.Y - origin.Y) * M) };
    private static float[] DirToGltf(Vec3 d) => new[] { (float)d.X, (float)d.Z, (float)-d.Y };

    /// <param name="origin">Model point placed at glTF (0,0,0); defaults to the scene's ground centre so survey-sized coordinates don't lose precision.</param>
    public static byte[] ToGlb(Scene scene, Vec3? origin = null, Func<string, byte[]?>? readTexture = null)
    {
        var bb = scene.Bounds();
        var o = origin ?? (bb.IsEmpty ? Vec3.Zero : new Vec3(bb.Center.X, bb.Center.Y, bb.Min.Z));
        var bin = new MemoryStream();
        var bufferViews = new JsonArray();
        var accessors = new JsonArray();
        var meshes = new JsonArray();
        var nodes = new JsonArray();
        var materials = new JsonArray();
        var images = new JsonArray();
        var textures = new JsonArray();
        var samplers = new JsonArray();
        var lights = new JsonArray();
        var rootNodes = new JsonArray();
        var matIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<string>();

        int AddView(byte[] data, int? target)
        {
            while (bin.Length % 4 != 0) bin.WriteByte(0);
            long offset = bin.Length;
            bin.Write(data);
            var v = new JsonObject { ["buffer"] = 0, ["byteOffset"] = offset, ["byteLength"] = data.Length };
            if (target is { } t) v["target"] = t;
            bufferViews.Add(v);
            return bufferViews.Count - 1;
        }

        int Material(string name)
        {
            if (matIndex.TryGetValue(name, out var i)) return i;
            scene.Materials.TryGetValue(name, out var mat);
            mat ??= new Material { Name = name };
            var (r, g, b) = mat.Rgb();
            var pbr = new JsonObject
            {
                ["baseColorFactor"] = new JsonArray(Lin(r), Lin(g), Lin(b), mat.Opacity),
                ["metallicFactor"] = mat.Metallic,
                ["roughnessFactor"] = mat.Roughness,
            };
            var jm = new JsonObject { ["name"] = name, ["pbrMetallicRoughness"] = pbr, ["doubleSided"] = mat.Opacity < 1 };
            if (mat.Opacity < 1 && mat.Transmission <= 0) jm["alphaMode"] = "BLEND";
            var ext = new JsonObject();
            if (mat.Transmission > 0)
            {
                ext["KHR_materials_transmission"] = new JsonObject { ["transmissionFactor"] = mat.Transmission };
                ext["KHR_materials_ior"] = new JsonObject { ["ior"] = mat.IndexOfRefraction };
                used.Add("KHR_materials_transmission"); used.Add("KHR_materials_ior");
                pbr["baseColorFactor"] = new JsonArray(Lin(r), Lin(g), Lin(b), 1.0);
            }
            if (mat.Emissive > 0) jm["emissiveFactor"] = new JsonArray(Lin(r), Lin(g), Lin(b));
            if (mat.Texture != null && readTexture?.Invoke(mat.Texture) is { } img)
            {
                int view = AddView(img, null);
                images.Add(new JsonObject { ["bufferView"] = view, ["mimeType"] = mat.Texture.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/jpeg" });
                if (samplers.Count == 0) samplers.Add(new JsonObject { ["wrapS"] = 10497, ["wrapT"] = 10497 });
                textures.Add(new JsonObject { ["sampler"] = 0, ["source"] = images.Count - 1 });
                pbr["baseColorTexture"] = new JsonObject { ["index"] = textures.Count - 1 };
                pbr["baseColorFactor"] = new JsonArray(1.0, 1.0, 1.0, mat.Opacity);
            }
            if (ext.Count > 0) jm["extensions"] = ext;
            materials.Add(jm);
            return matIndex[name] = materials.Count - 1;
        }

        foreach (var obj in scene.Objects)
        {
            var prims = new JsonArray();
            foreach (var (matName, mesh) in obj.Meshes)
            {
                if (mesh.IsEmpty) continue;
                scene.Materials.TryGetValue(matName, out var mat);
                double tw = mat?.TileWidth ?? 4, th = mat?.TileHeight ?? 4;
                var pos = new byte[mesh.Positions.Count * 12];
                var nrm = new byte[mesh.Positions.Count * 12];
                var uv = new byte[mesh.Positions.Count * 8];
                float[] min = { float.MaxValue, float.MaxValue, float.MaxValue }, max = { float.MinValue, float.MinValue, float.MinValue };
                for (int i = 0; i < mesh.Positions.Count; i++)
                {
                    var p = ToGltf(mesh.Positions[i], o);
                    var n = DirToGltf(mesh.Normals[i]);
                    for (int k = 0; k < 3; k++)
                    {
                        BitConverter.TryWriteBytes(pos.AsSpan(i * 12 + k * 4), p[k]);
                        BitConverter.TryWriteBytes(nrm.AsSpan(i * 12 + k * 4), n[k]);
                        min[k] = Math.Min(min[k], p[k]); max[k] = Math.Max(max[k], p[k]);
                    }
                    var t = i < mesh.Uvs.Count ? mesh.Uvs[i] : default;
                    BitConverter.TryWriteBytes(uv.AsSpan(i * 8), (float)(t.X / tw));
                    BitConverter.TryWriteBytes(uv.AsSpan(i * 8 + 4), (float)(-t.Y / th));
                }
                var idx = new byte[mesh.Indices.Count * 4];
                for (int i = 0; i < mesh.Indices.Count; i++) BitConverter.TryWriteBytes(idx.AsSpan(i * 4), (uint)mesh.Indices[i]);

                int Acc(int view, int count, string type, int compType, JsonArray? mn = null, JsonArray? mx = null)
                {
                    var a = new JsonObject { ["bufferView"] = view, ["componentType"] = compType, ["count"] = count, ["type"] = type };
                    if (mn != null) { a["min"] = mn; a["max"] = mx; }
                    accessors.Add(a);
                    return accessors.Count - 1;
                }
                int aPos = Acc(AddView(pos, 34962), mesh.Positions.Count, "VEC3", 5126,
                    new JsonArray(min[0], min[1], min[2]), new JsonArray(max[0], max[1], max[2]));
                int aNrm = Acc(AddView(nrm, 34962), mesh.Positions.Count, "VEC3", 5126);
                int aUv = Acc(AddView(uv, 34962), mesh.Positions.Count, "VEC2", 5126);
                int aIdx = Acc(AddView(idx, 34963), mesh.Indices.Count, "SCALAR", 5125);
                prims.Add(new JsonObject
                {
                    ["attributes"] = new JsonObject { ["POSITION"] = aPos, ["NORMAL"] = aNrm, ["TEXCOORD_0"] = aUv },
                    ["indices"] = aIdx,
                    ["material"] = Material(matName),
                });
            }
            if (prims.Count == 0) continue;
            meshes.Add(new JsonObject { ["name"] = obj.Name, ["primitives"] = prims });
            var extras = new JsonObject();
            foreach (var (k, v) in obj.Properties) extras[k] = v;
            nodes.Add(new JsonObject { ["name"] = $"{obj.Name} [{obj.Id.ToString()[..8]}]", ["mesh"] = meshes.Count - 1, ["extras"] = extras });
            rootNodes.Add(nodes.Count - 1);
        }

        foreach (var l in scene.Lights)
        {
            double halfAngle = Math.Clamp(l.BeamAngleDeg, 1, 179) / 2 * Math.PI / 180;
            bool spot = l.Shape != LightShape.Point && l.BeamAngleDeg < 179;
            double solid = spot ? 2 * Math.PI * (1 - Math.Cos(halfAngle)) : 4 * Math.PI;
            var jl = new JsonObject
            {
                ["type"] = spot ? "spot" : "point",
                ["color"] = Kelvin(l.ColorTemperatureK),
                ["intensity"] = l.Lumens / solid, // candela
            };
            if (spot) jl["spot"] = new JsonObject { ["innerConeAngle"] = halfAngle * 0.6, ["outerConeAngle"] = halfAngle };
            lights.Add(jl);
            var p = ToGltf(l.Position, o);
            nodes.Add(new JsonObject
            {
                ["name"] = $"Light [{l.ElementId.ToString()[..8]}]",
                ["translation"] = new JsonArray(p[0], p[1], p[2]),
                ["rotation"] = QuatFromMinusZ(DirToGltf(l.Direction)),
                ["extensions"] = new JsonObject { ["KHR_lights_punctual"] = new JsonObject { ["light"] = lights.Count - 1 } },
                ["extras"] = new JsonObject { ["a4d:id"] = l.ElementId.ToString(), ["lumens"] = l.Lumens, ["cct"] = l.ColorTemperatureK },
            });
            rootNodes.Add(nodes.Count - 1);
            used.Add("KHR_lights_punctual");
        }

        var cameras = new JsonArray();
        foreach (var c in scene.Cameras)
        {
            cameras.Add(new JsonObject
            {
                ["name"] = c.Name, ["type"] = "perspective",
                ["perspective"] = new JsonObject { ["yfov"] = c.FovDeg * Math.PI / 180, ["znear"] = 0.05, ["aspectRatio"] = 16.0 / 9 },
            });
            var e = ToGltf(c.Eye, o);
            var d = DirToGltf((c.Target - c.Eye).Normalized());
            nodes.Add(new JsonObject
            {
                ["name"] = c.Name, ["camera"] = cameras.Count - 1,
                ["translation"] = new JsonArray(e[0], e[1], e[2]), ["rotation"] = LookRotation(d),
            });
            rootNodes.Add(nodes.Count - 1);
        }

        var root = new JsonObject
        {
            ["asset"] = new JsonObject { ["version"] = "2.0", ["generator"] = "Architecture 4D" },
            ["scene"] = 0,
            ["scenes"] = new JsonArray(new JsonObject { ["name"] = scene.Name, ["nodes"] = rootNodes,
                ["extras"] = new JsonObject { ["a4d:originFeet"] = new JsonArray(o.X, o.Y, o.Z), ["units"] = "metres, Y up" } }),
            ["nodes"] = nodes, ["meshes"] = meshes, ["materials"] = materials,
            ["accessors"] = accessors, ["bufferViews"] = bufferViews,
            ["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = 0 }),
        };
        if (cameras.Count > 0) root["cameras"] = cameras;
        if (images.Count > 0) { root["images"] = images; root["textures"] = textures; root["samplers"] = samplers; }
        if (lights.Count > 0) root["extensions"] = new JsonObject { ["KHR_lights_punctual"] = new JsonObject { ["lights"] = lights } };
        if (used.Count > 0) root["extensionsUsed"] = new JsonArray(used.Select(u => (JsonNode)JsonValue.Create(u)!).ToArray());

        while (bin.Length % 4 != 0) bin.WriteByte(0);
        root["buffers"]![0]!["byteLength"] = bin.Length;
        var json = Encoding.UTF8.GetBytes(root.ToJsonString());
        int jsonPad = (4 - json.Length % 4) % 4;
        var outMs = new MemoryStream();
        var w = new BinaryWriter(outMs);
        int total = 12 + 8 + json.Length + jsonPad + 8 + (int)bin.Length;
        w.Write(0x46546C67u); w.Write(2u); w.Write((uint)total);
        w.Write((uint)(json.Length + jsonPad)); w.Write(0x4E4F534Au); w.Write(json);
        for (int i = 0; i < jsonPad; i++) w.Write((byte)0x20);
        w.Write((uint)bin.Length); w.Write(0x004E4942u); w.Write(bin.ToArray());
        w.Flush();
        return outMs.ToArray();
    }

    private static double Lin(double c) => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);

    /// <summary>Approximate linear RGB of a black body (Tanner Helland's fit), for light colour.</summary>
    public static JsonArray Kelvin(double k)
    {
        double t = Math.Clamp(k, 1000, 40000) / 100, r, g, b;
        r = t <= 66 ? 255 : 329.698727446 * Math.Pow(t - 60, -0.1332047592);
        g = t <= 66 ? 99.4708025861 * Math.Log(t) - 161.1195681661 : 288.1221695283 * Math.Pow(t - 60, -0.0755148492);
        b = t >= 66 ? 255 : t <= 19 ? 0 : 138.5177312231 * Math.Log(t - 10) - 305.0447927307;
        double C(double v) => Lin(Math.Clamp(v, 0, 255) / 255);
        return new JsonArray(C(r), C(g), C(b));
    }

    /// <summary>Quaternion turning -Z (glTF lights' and cameras' forward) onto <paramref name="d"/>.</summary>
    private static JsonArray QuatFromMinusZ(float[] d)
    {
        var from = new Vec3(0, 0, -1); var to = new Vec3(d[0], d[1], d[2]).Normalized();
        double dot = from.Dot(to);
        if (dot > 0.999999) return new JsonArray(0.0, 0.0, 0.0, 1.0);
        if (dot < -0.999999) return new JsonArray(1.0, 0.0, 0.0, 0.0);
        var axis = from.Cross(to);
        var q = new[] { axis.X, axis.Y, axis.Z, 1 + dot };
        double n = Math.Sqrt(q.Sum(x => x * x));
        return new JsonArray(q[0] / n, q[1] / n, q[2] / n, q[3] / n);
    }

    /// <summary>Camera rotation looking along <paramref name="d"/> with +Y up.</summary>
    private static JsonArray LookRotation(float[] d)
    {
        var f = new Vec3(d[0], d[1], d[2]).Normalized();
        var z = -f; // camera looks down -Z
        var x = new Vec3(0, 1, 0).Cross(z).Normalized();
        if (x.Length < 1e-6) x = new Vec3(1, 0, 0);
        var y = z.Cross(x);
        double m00 = x.X, m01 = y.X, m02 = z.X, m10 = x.Y, m11 = y.Y, m12 = z.Y, m20 = x.Z, m21 = y.Z, m22 = z.Z;
        double tr = m00 + m11 + m22, qw, qx, qy, qz;
        if (tr > 0) { double s = Math.Sqrt(tr + 1) * 2; qw = s / 4; qx = (m21 - m12) / s; qy = (m02 - m20) / s; qz = (m10 - m01) / s; }
        else if (m00 > m11 && m00 > m22) { double s = Math.Sqrt(1 + m00 - m11 - m22) * 2; qw = (m21 - m12) / s; qx = s / 4; qy = (m01 + m10) / s; qz = (m02 + m20) / s; }
        else if (m11 > m22) { double s = Math.Sqrt(1 + m11 - m00 - m22) * 2; qw = (m02 - m20) / s; qx = (m01 + m10) / s; qy = s / 4; qz = (m12 + m21) / s; }
        else { double s = Math.Sqrt(1 + m22 - m00 - m11) * 2; qw = (m10 - m01) / s; qx = (m02 + m20) / s; qy = (m12 + m21) / s; qz = s / 4; }
        return new JsonArray(qx, qy, qz, qw);
    }
}
