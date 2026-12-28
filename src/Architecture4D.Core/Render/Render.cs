using System.Diagnostics;
using System.Globalization;
using System.Text;
using Architecture4D.Core.Export;
using Architecture4D.Core.Geometry;

namespace Architecture4D.Core.Render;

public sealed class RenderSettings
{
    public int Width { get; set; } = 1920;
    public int Height { get; set; } = 1080;
    /// <summary>Path-tracing samples per pixel; denoising makes 128 look clean for most exteriors.</summary>
    public int Samples { get; set; } = 128;
    public bool Denoise { get; set; } = true;
    /// <summary>Camera name in the scene; the first camera when null.</summary>
    public string? Camera { get; set; }
    /// <summary>Exposure in stops.</summary>
    public double Exposure { get; set; }
    /// <summary>Use the physical sky and a sun placed from <see cref="Sun"/> (or the scene's sun direction).</summary>
    public bool Sky { get; set; } = true;
    public SunSettings? Sun { get; set; }
    /// <summary>"Cycles" (path traced, photoreal) or "Eevee" (fast preview).</summary>
    public string Engine { get; set; } = "Cycles";
    /// <summary>An HDRI environment (<see cref="RenderAssets.Skies"/>) instead of the physical sky: its image file on disk.</summary>
    public string? SkyImage { get; set; }
    /// <summary>What the HDRI is: night adds a moon light; interiors get more light bounces.</summary>
    public SkyKind SkyKind { get; set; } = SkyKind.Sunny;
    public double SkyStrength { get; set; } = 1;
    /// <summary>Turns the HDRI about the vertical, degrees, to put its light and horizon where they look best.</summary>
    public double SkyRotation { get; set; }
    /// <summary>With an HDRI, add the site's sun as well (crisp shadows from the real sun position).</summary>
    public bool SiteSun { get; set; } = true;
    /// <summary>Light bounces (more for interiors, where light reaches mostly by bouncing); 0 lets the sky kind decide.</summary>
    public int Bounces { get; set; }
    /// <summary>Photoscanned plant models by Poly Haven id (glTF path), swapped in for the plants' stand-ins.</summary>
    public Dictionary<string, string> PlantModels { get; set; } = new();
    /// <summary>Outdoors, stand the building on a lawn that runs to the horizon.</summary>
    public bool Ground { get; set; } = true;
    /// <summary>Photographed textures to put on materials, by material name (<see cref="RenderAssets.Textures"/>).</summary>
    public Dictionary<string, TextureMaps> Textures { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(30);
    /// <summary>A walkthrough: the camera at every frame (model feet), rendered as an MP4 at <see cref="Fps"/>; null for a still.</summary>
    public List<(Vec3 eye, Vec3 target)>? Path { get; set; }
    public int Fps { get; set; } = 30;
}

/// <summary>Sunlight study input: place, date and local clock time.</summary>
public sealed record SunSettings(double LatitudeDeg, double LongitudeDeg, DateTime LocalTime, double UtcOffsetHours, double ProjectNorthDeg = 0);

public sealed record RenderResult(bool Success, string? ImagePath, string Log, TimeSpan Elapsed);

/// <summary>
/// A renderer the model can be sent to. In-process preview is the viewport; photoreal output is
/// delegated to proven engines rather than re-implemented (VIS-01). Engines that only import
/// (Twinmotion, D5, Enscape, Unreal, V-Ray via a host) receive the same .glb through
/// <see cref="GltfExporter"/>.
/// </summary>
public interface IRenderEngine
{
    string Name { get; }
    /// <summary>Null when the engine is ready; otherwise why not (not installed, wrong version).</summary>
    string? Unavailable { get; }
    Task<RenderResult> RenderAsync(Scene scene, RenderSettings settings, string outputPng, CancellationToken ct = default);
}

/// <summary>
/// Photoreal rendering through Blender's Cycles path tracer, run headless. Blender is free and
/// GPL; it is launched as a separate program and never linked into Architecture 4D. The model goes
/// over as glTF with PBR materials, glass transmission, fixture lights and named cameras.
/// </summary>
public sealed class BlenderCyclesEngine : IRenderEngine
{
    public string Name => "Blender Cycles";
    public string? BlenderPath { get; }

    public BlenderCyclesEngine(string? blenderPath = null) { BlenderPath = blenderPath ?? Find(); }

    public string? Unavailable => BlenderPath == null
        ? "Blender was not found. Install Blender 3.6 or later (blender.org) or set its path in Preferences → Rendering."
        : null;

    public static string? Find()
    {
        var env = Environment.GetEnvironmentVariable("A4D_BLENDER");
        if (!string.IsNullOrEmpty(env) && File.Exists(env)) return env;
        var exe = OperatingSystem.IsWindows() ? "blender.exe" : "blender";
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            try { var c = Path.Combine(dir, exe); if (File.Exists(c)) return c; } catch (ArgumentException) { }
        }
        if (OperatingSystem.IsWindows())
        {
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Blender Foundation");
            if (Directory.Exists(root))
                return Directory.GetDirectories(root).OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase)
                    .Select(d => Path.Combine(d, "blender.exe")).FirstOrDefault(File.Exists);
        }
        if (OperatingSystem.IsMacOS() && File.Exists("/Applications/Blender.app/Contents/MacOS/Blender"))
            return "/Applications/Blender.app/Contents/MacOS/Blender";
        return null;
    }

    public async Task<RenderResult> RenderAsync(Scene scene, RenderSettings s, string outputPng, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        if (BlenderPath == null) return new RenderResult(false, null, Unavailable!, sw.Elapsed);
        var work = Path.Combine(Path.GetTempPath(), "a4d-render-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(work);
        var glb = Path.Combine(work, "scene.glb");
        // the export's origin (the ground centre), so the script can place the ground and the plants in the same frame
        var bb = scene.Bounds();
        var origin = bb.IsEmpty ? Vec3.Zero : new Vec3(bb.Center.X, bb.Center.Y, bb.Min.Z);
        await File.WriteAllBytesAsync(glb, GltfExporter.ToGlb(scene, origin), ct);
        var script = Path.Combine(work, "render.py");
        var sun = s.Sun != null ? SunPosition.Direction(s.Sun) : scene.SunDirection;
        await File.WriteAllTextAsync(script, Script(glb, Path.GetFullPath(outputPng), s, sun, origin), ct);

        var psi = new ProcessStartInfo(BlenderPath)
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
        };
        foreach (var a in new[] { "-b", "--factory-startup", "-noaudio", "--python-exit-code", "1", "-P", script }) psi.ArgumentList.Add(a);
        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Blender did not start");
        var log = new StringBuilder();
        var outTask = proc.StandardOutput.ReadToEndAsync(ct);
        var errTask = proc.StandardError.ReadToEndAsync(ct);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(s.Timeout);
        try { await proc.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException)
        {
            try { proc.Kill(true); } catch (InvalidOperationException) { }
            return new RenderResult(false, null, "render cancelled or timed out", sw.Elapsed);
        }
        log.Append(await outTask).Append(await errTask);
        bool ok = proc.ExitCode == 0 && File.Exists(outputPng);
        try { if (ok) Directory.Delete(work, true); } catch (IOException) { }
        return new RenderResult(ok, ok ? outputPng : null, log.ToString(), sw.Elapsed);
    }

    /// <summary>The texture table as a Python dict: material name to (colour, roughness, normal, tile feet).</summary>
    public static string TextureTable(IReadOnlyDictionary<string, TextureMaps> textures)
    {
        var ci = CultureInfo.InvariantCulture;
        string Q(string? x) => x == null ? "None" : "r'" + x.Replace("'", "") + "'";
        return string.Join(", ", textures.Select(t => $"{Q(t.Key)}: ({Q(t.Value.Color)}, {Q(t.Value.Roughness)}, {Q(t.Value.Normal)}, {t.Value.TileFeet.ToString("0.####", ci)}, {(t.Value.Tint ? "True" : "False")})"));
    }

    /// <summary>The Blender Python that builds and renders the scene. Public so it can be inspected and tested.</summary>
    public static string Script(string glbPath, string outputPng, RenderSettings s, Vec3? sunDirection, Vec3? origin = null)
    {
        var o = origin ?? Vec3.Zero;
        var ci = CultureInfo.InvariantCulture;
        string Q(string x) => "r'" + x.Replace("'", "") + "'";
        // Blender is Z-up like the model, and its glTF importer restores that orientation, so model axes pass straight through
        string sunVec = sunDirection is { } d
            ? string.Create(ci, $"({d.X:0.#####}, {d.Y:0.#####}, {d.Z:0.#####})")
            : "None";
        return $$"""
            import bpy, math, mathutils, sys
            GLB = {{Q(glbPath)}}
            OUT = {{Q(outputPng)}}
            CAMERA = {{(s.Camera == null ? "None" : Q(s.Camera))}}
            SUN = {{sunVec}}
            ORIGIN = ({{o.X.ToString("0.###", ci)}}, {{o.Y.ToString("0.###", ci)}}, {{o.Z.ToString("0.###", ci)}})   # model feet at Blender's origin
            GRADE = -ORIGIN[2] * 0.3048                                                                           # the level-zero floor, metres

            bpy.ops.wm.read_factory_settings(use_empty=True)
            bpy.ops.import_scene.gltf(filepath=GLB)
            scene = bpy.context.scene

            # cameras arrive from glTF; pick the named one or the first
            cams = [o for o in scene.objects if o.type == 'CAMERA']
            PATH = [{{string.Join(", ", (s.Path ?? new()).Select(k => string.Create(ci, $"(({k.eye.X - o.X:0.###}, {k.eye.Y - o.Y:0.###}, {k.eye.Z - o.Z:0.###}), ({k.target.X - o.X:0.###}, {k.target.Y - o.Y:0.###}, {k.target.Z - o.Z:0.###}))")))}}]   # model feet from ORIGIN
            if not cams and not PATH:
                print('A4D: the scene has no camera', file=sys.stderr); sys.exit(1)
            if cams:
                cam = next((c for c in cams if CAMERA and c.name.startswith(CAMERA)), cams[0])
            else:
                cam = bpy.data.objects.new('Walkthrough', bpy.data.cameras.new('Walkthrough'))
                scene.collection.objects.link(cam)
            scene.camera = cam
            if PATH:
                # the walkthrough: the camera keyed at every frame, looking at its target
                cam.data.lens = 24
                for i, (eye, target) in enumerate(PATH):
                    e = mathutils.Vector(eye) * 0.3048; t = mathutils.Vector(target) * 0.3048
                    cam.location = e
                    cam.rotation_mode = 'QUATERNION'
                    cam.rotation_quaternion = (t - e).to_track_quat('-Z', 'Y')
                    cam.keyframe_insert('location', frame=i + 1)
                    cam.keyframe_insert('rotation_quaternion', frame=i + 1)
                scene.frame_start = 1
                scene.frame_end = len(PATH)
                scene.render.fps = {{s.Fps}}

            # sky and sun: an HDRI environment, or the physical sky
            world = bpy.data.worlds.new('A4D Sky'); scene.world = world; world.use_nodes = True
            nt = world.node_tree; bg = nt.nodes['Background']
            HDRI = {{(s.SkyImage == null ? "None" : Q(s.SkyImage))}}
            SKYKIND = '{{s.SkyKind}}'
            if HDRI is not None:
                env = nt.nodes.new('ShaderNodeTexEnvironment')
                env.image = bpy.data.images.load(HDRI)
                tcw = nt.nodes.new('ShaderNodeTexCoord'); mpw = nt.nodes.new('ShaderNodeMapping')
                mpw.inputs['Rotation'].default_value = (0, 0, math.radians({{s.SkyRotation.ToString("0.###", ci)}}))
                nt.links.new(tcw.outputs['Generated'], mpw.inputs['Vector'])
                nt.links.new(mpw.outputs['Vector'], env.inputs['Vector'])
                nt.links.new(env.outputs['Color'], bg.inputs['Color'])
                bg.inputs['Strength'].default_value = {{s.SkyStrength.ToString("0.###", ci)}}
                if SKYKIND == 'Night':
                    # a moon: a dim, cool, sharp light high in the sky
                    moon = bpy.data.objects.new('A4D Moon', bpy.data.lights.new('A4D Moon', 'SUN'))
                    moon.data.energy = 0.12; moon.data.color = (0.72, 0.8, 1.0); moon.data.angle = math.radians(0.52)
                    moon.rotation_euler = (math.radians(50), 0, math.radians(35))
                    scene.collection.objects.link(moon)
                if not {{(s.SiteSun ? "True" : "False")}} or SKYKIND in ('Night', 'Interior', 'Overcast'):
                    SUN = None
            elif {{(s.Sky ? "True" : "False")}}:
                sky = nt.nodes.new('ShaderNodeTexSky')
                try: sky.sky_type = 'NISHITA'
                except Exception: pass
                nt.links.new(sky.outputs['Color'], bg.inputs['Color'])
                bg.inputs['Strength'].default_value = 0.35
            else:
                bg.inputs['Color'].default_value = (0.8, 0.82, 0.85, 1); bg.inputs['Strength'].default_value = 0.6
            if SUN is not None:
                d = mathutils.Vector(SUN).normalized()
                sun = bpy.data.objects.new('A4D Sun', bpy.data.lights.new('A4D Sun', 'SUN'))
                sun.data.energy = 3.0 if HDRI is not None else 4.0; sun.data.angle = math.radians(0.53)
                sun.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
                scene.collection.objects.link(sun)
                if HDRI is None and {{(s.Sky ? "True" : "False")}}:
                    try:
                        sky.sun_direction = -d
                    except Exception: pass

            r = scene.render
            r.engine = {{(s.Engine.Equals("Eevee", StringComparison.OrdinalIgnoreCase) ? "'BLENDER_EEVEE_NEXT' if 'BLENDER_EEVEE_NEXT' in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties['engine'].enum_items] else 'BLENDER_EEVEE'" : "'CYCLES'")}}
            r.resolution_x = {{s.Width}}; r.resolution_y = {{s.Height}}; r.resolution_percentage = 100
            r.image_settings.file_format = 'PNG'; r.filepath = OUT
            if r.engine == 'CYCLES':
                scene.cycles.samples = {{s.Samples}}
                scene.cycles.use_denoising = {{(s.Denoise ? "True" : "False")}}
                try:
                    prefs = bpy.context.preferences.addons['cycles'].preferences
                    for kind in ('OPTIX', 'CUDA', 'HIP', 'METAL', 'ONEAPI'):
                        try:
                            prefs.compute_device_type = kind; prefs.get_devices()
                            if any(dev.type == kind for dev in prefs.devices):
                                for dev in prefs.devices: dev.use = True
                                scene.cycles.device = 'GPU'; break
                        except Exception: continue
                except Exception: pass
            try: scene.view_settings.view_transform = 'AgX'
            except Exception:
                try: scene.view_settings.view_transform = 'Filmic'
                except Exception: pass
            scene.view_settings.exposure = {{s.Exposure.ToString("0.###", ci)}}
            cam.data.sensor_fit = 'HORIZONTAL'

            # light bounces: interiors are lit mostly by light bouncing round the room
            BOUNCES = {{(s.Bounces > 0 ? s.Bounces : s.SkyKind == SkyKind.Interior ? 16 : 8)}}
            if r.engine == 'CYCLES':
                c = scene.cycles
                c.max_bounces = BOUNCES; c.diffuse_bounces = max(2, BOUNCES // 2); c.glossy_bounces = max(2, BOUNCES // 2)
                c.transmission_bounces = BOUNCES; c.transparent_max_bounces = BOUNCES
                c.caustics_reflective = False; c.caustics_refractive = False

            # ground: a pure sky has nothing below the horizon, so outdoors the building stands on a lawn
            if {{(s.Ground ? "True" : "False")}} and SKYKIND != 'Interior':
                pts = [o.matrix_world @ mathutils.Vector(c) for o in scene.objects if o.type == 'MESH' for c in o.bound_box]
                if pts:
                    lo = mathutils.Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
                    hi = mathutils.Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
                    size = max(hi.x - lo.x, hi.y - lo.y) * 14 + 300
                    gz = GRADE - 0.0135   # just under a lawn's surface (lawns finish half an inch below grade), so no edge shows
                    for o in scene.objects:
                        if 'a4d:groundLow' in o.keys():   # graded terrain: the lawn to the horizon meets its lowest edge
                            gz = (float(o['a4d:groundLow']) - ORIGIN[2]) * 0.3048 - 0.02
                    bpy.ops.mesh.primitive_plane_add(size=size, location=((lo.x + hi.x) / 2, (lo.y + hi.y) / 2, gz))
                    ground = bpy.context.active_object; ground.name = 'A4D Ground'
                    for loop in ground.data.uv_layers.active.data: loop.uv = loop.uv * (size / 0.3048)   # Blender units are metres; UVs are feet, like the model's
                    gm = bpy.data.materials.new('Grass'); gm.use_nodes = True
                    gb = next(n for n in gm.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
                    gb.inputs['Base Color'].default_value = (0.20, 0.30, 0.12, 1); gb.inputs['Roughness'].default_value = 1.0
                    ground.data.materials.append(gm)

            # plants: swap each stand-in for its species' photoscanned model, scaled to the plant's height
            PLANTS = {{{string.Join(", ", s.PlantModels.Select(kv => $"'{kv.Key}': {Q(kv.Value)}"))}}}
            lib = {}
            for o in [o for o in list(scene.objects) if 'a4d:plantModel' in o.keys()]:
                mid = o['a4d:plantModel']; path = PLANTS.get(mid)
                if not path: continue
                if mid not in lib:
                    before = set(bpy.data.objects)
                    bpy.ops.import_scene.gltf(filepath=path)
                    new = [x for x in bpy.data.objects if x not in before]
                    for x in new:
                        for c in list(x.users_collection): c.objects.unlink(x)
                    # a file can hold several variants side by side: one collection each, by where they stand
                    def box(x):
                        pts = [x.matrix_world @ mathutils.Vector(c) for c in x.bound_box]
                        return [min(p.x for p in pts), max(p.x for p in pts), min(p.y for p in pts), max(p.y for p in pts), min(p.z for p in pts), max(p.z for p in pts)]
                    clusters = []
                    for x in [x for x in new if x.type == 'MESH']:
                        b = box(x); m = 0.02 * max(b[1] - b[0], b[3] - b[2], 0.01)
                        for cl in clusters:
                            cb = cl[1]
                            if b[0] <= cb[1] + m and b[1] >= cb[0] - m and b[2] <= cb[3] + m and b[3] >= cb[2] - m:
                                cl[0].append(x); cl[1] = [min(cb[0], b[0]), max(cb[1], b[1]), min(cb[2], b[2]), max(cb[3], b[3]), min(cb[4], b[4]), max(cb[5], b[5])]
                                break
                        else:
                            clusters.append([[x], b])
                    variants = []
                    for k, (objs, cb) in enumerate(clusters):
                        coll = bpy.data.collections.new('A4D Plant %s %d' % (mid, k))
                        for x in objs: coll.objects.link(x)
                        coll.instance_offset = ((cb[0] + cb[1]) / 2, (cb[2] + cb[3]) / 2, cb[4])
                        variants.append((coll, mathutils.Vector((cb[1] - cb[0], cb[3] - cb[2], cb[5] - cb[4]))))
                    if not variants: continue
                    lib[mid] = variants
                if mid not in lib: continue
                variants = lib[mid]
                coll, size = variants[int(o.get('a4d:plantSeed', '1')) % len(variants)]
                x, y, z = [(float(v) - ORIGIN[i]) * 0.3048 for i, v in enumerate(o['a4d:plantAt'].split(','))]
                h = float(o['a4d:plantHeight']) * 0.3048; w = float(o['a4d:plantSpread']) * 0.3048
                k = h / size.z if size.z > 1e-6 else 1.0
                if max(size.x, size.y) * k > w * 1.6 and max(size.x, size.y) > 1e-6: k = w * 1.6 / max(size.x, size.y)
                inst = bpy.data.objects.new('A4D Plant', None)
                inst.instance_type = 'COLLECTION'; inst.instance_collection = coll
                inst.location = (x, y, z); inst.scale = (k, k, k)
                inst.rotation_euler = (0, 0, math.radians(float(o.get('a4d:plantRotation', '0'))))
                scene.collection.objects.link(inst)
                o.hide_render = True

            # water: clear, refractive, with a light ripple on its surface
            for mat in bpy.data.materials:
                if not mat.name.startswith('Water') or not mat.use_nodes: continue
                nodes = mat.node_tree.nodes; links = mat.node_tree.links
                bsdf = next((n for n in nodes if n.type == 'BSDF_PRINCIPLED'), None)
                if bsdf is None: continue
                bsdf.inputs['Base Color'].default_value = (0.55, 0.75, 0.78, 1)
                bsdf.inputs['Roughness'].default_value = 0.02
                bsdf.inputs['IOR'].default_value = 1.333
                for key in ('Transmission Weight', 'Transmission'):
                    if key in bsdf.inputs: bsdf.inputs[key].default_value = 1.0
                if 'Alpha' in bsdf.inputs: bsdf.inputs['Alpha'].default_value = 1.0
                mat.blend_method = 'OPAQUE' if hasattr(mat, 'blend_method') else None
                noise = nodes.new('ShaderNodeTexNoise'); noise.inputs['Scale'].default_value = 40.0
                bump = nodes.new('ShaderNodeBump'); bump.inputs['Strength'].default_value = 0.08
                links.new(noise.outputs['Fac'], bump.inputs['Height'])
                links.new(bump.outputs['Normal'], bsdf.inputs['Normal'])

            # photographed textures on the materials that have them; UVs are in feet, so a tile is its real size
            TEX = {{{TextureTable(s.Textures)}}}
            for mat in bpy.data.materials:
                t = TEX.get(mat.name.split('.')[0])
                if not t or not mat.use_nodes: continue
                nodes = mat.node_tree.nodes; links = mat.node_tree.links
                bsdf = next((n for n in nodes if n.type == 'BSDF_PRINCIPLED'), None)
                if bsdf is None: continue
                diff, rough, nor, tile, tint = t
                own = tuple(bsdf.inputs['Base Color'].default_value)
                tc = nodes.new('ShaderNodeTexCoord'); mp = nodes.new('ShaderNodeMapping')
                mp.inputs['Scale'].default_value = (1.0 / tile, 1.0 / tile, 1.0)
                links.new(tc.outputs['UV'], mp.inputs['Vector'])
                def image(path, data):
                    n = nodes.new('ShaderNodeTexImage'); n.image = bpy.data.images.load(path, check_existing=True)
                    if data: n.image.colorspace_settings.name = 'Non-Color'
                    links.new(mp.outputs['Vector'], n.inputs['Vector'])
                    return n
                col = image(diff, False)
                if tint:
                    # painted: the material's colour, shaded by the photograph's grain
                    bw = nodes.new('ShaderNodeRGBToBW'); links.new(col.outputs['Color'], bw.inputs['Color'])
                    mr = nodes.new('ShaderNodeMapRange'); mr.inputs['To Min'].default_value = 0.7; mr.inputs['To Max'].default_value = 1.15
                    links.new(bw.outputs['Val'], mr.inputs['Value'])
                    mix = nodes.new('ShaderNodeMixRGB'); mix.blend_type = 'MULTIPLY'; mix.inputs['Fac'].default_value = 1.0
                    mix.inputs['Color1'].default_value = own
                    links.new(mr.outputs['Result'], mix.inputs['Color2'])
                    links.new(mix.outputs['Color'], bsdf.inputs['Base Color'])
                else:
                    links.new(col.outputs['Color'], bsdf.inputs['Base Color'])
                if rough: links.new(image(rough, True).outputs['Color'], bsdf.inputs['Roughness'])
                if nor:
                    nm = nodes.new('ShaderNodeNormalMap'); nm.inputs['Strength'].default_value = 0.8
                    links.new(image(nor, True).outputs['Color'], nm.inputs['Color'])
                    links.new(nm.outputs['Normal'], bsdf.inputs['Normal'])
            if PATH:
                r = scene.render
                r.image_settings.file_format = 'FFMPEG'
                r.ffmpeg.format = 'MPEG4'
                r.ffmpeg.codec = 'H264'
                r.ffmpeg.constant_rate_factor = 'HIGH'
                r.filepath = OUT
                r.use_file_extension = False
                bpy.ops.render.render(animation=True)
            else:
                bpy.ops.render.render(write_still=True)
            print('A4D: wrote', OUT)
            """;
    }
}


/// <summary>
/// Solar position (NOAA's simplified algorithm, about ±0.5° for 1950–2050) for sunlight and
/// shadow studies. Returns the direction the light travels, in model axes.
/// </summary>
public static class SunPosition
{
    public static (double azimuthDeg, double altitudeDeg) AzimuthAltitude(SunSettings s)
    {
        var utc = s.LocalTime.AddHours(-s.UtcOffsetHours);
        double jd = utc.ToOADate() + 2415018.5;
        double jc = (jd - 2451545) / 36525;
        double L0 = (280.46646 + jc * (36000.76983 + jc * 0.0003032)) % 360;
        double Mn = 357.52911 + jc * (35999.05029 - 0.0001537 * jc);
        double e = 0.016708634 - jc * (0.000042037 + 0.0000001267 * jc);
        double Mr = Mn * Math.PI / 180;
        double C = Math.Sin(Mr) * (1.914602 - jc * (0.004817 + 0.000014 * jc)) + Math.Sin(2 * Mr) * (0.019993 - 0.000101 * jc) + Math.Sin(3 * Mr) * 0.000289;
        double trueLong = L0 + C;
        double omega = 125.04 - 1934.136 * jc;
        double lambda = trueLong - 0.00569 - 0.00478 * Math.Sin(omega * Math.PI / 180);
        double eps0 = 23 + (26 + (21.448 - jc * (46.815 + jc * (0.00059 - jc * 0.001813))) / 60) / 60;
        double eps = eps0 + 0.00256 * Math.Cos(omega * Math.PI / 180);
        double decl = Math.Asin(Math.Sin(eps * Math.PI / 180) * Math.Sin(lambda * Math.PI / 180));
        double y = Math.Pow(Math.Tan(eps * Math.PI / 360), 2);
        double L0r = L0 * Math.PI / 180;
        double eqTime = 4 * 180 / Math.PI * (y * Math.Sin(2 * L0r) - 2 * e * Math.Sin(Mr) + 4 * e * y * Math.Sin(Mr) * Math.Cos(2 * L0r)
                        - 0.5 * y * y * Math.Sin(4 * L0r) - 1.25 * e * e * Math.Sin(2 * Mr));
        double minutes = utc.TimeOfDay.TotalMinutes;
        double tst = (minutes + eqTime + 4 * s.LongitudeDeg) % 1440;
        double ha = tst / 4 < 0 ? tst / 4 + 180 : tst / 4 - 180;
        double lat = s.LatitudeDeg * Math.PI / 180, har = ha * Math.PI / 180;
        double cosZen = Math.Sin(lat) * Math.Sin(decl) + Math.Cos(lat) * Math.Cos(decl) * Math.Cos(har);
        double zen = Math.Acos(Math.Clamp(cosZen, -1, 1));
        double az = Math.Atan2(Math.Sin(har), Math.Cos(har) * Math.Sin(lat) - Math.Tan(decl) * Math.Cos(lat)) * 180 / Math.PI + 180;
        return ((az + 360) % 360, 90 - zen * 180 / Math.PI);
    }

    /// <summary>Direction of sunlight (from the sun toward the ground) in model axes, or null when the sun is down.</summary>
    public static Vec3? Direction(SunSettings s)
    {
        var (az, alt) = AzimuthAltitude(s);
        if (alt <= 0) return null;
        // azimuth is clockwise from true north; model +Y is project north, rotated from true north
        double a = (az + s.ProjectNorthDeg) * Math.PI / 180, h = alt * Math.PI / 180;
        var toSun = new Vec3(Math.Sin(a) * Math.Cos(h), Math.Cos(a) * Math.Cos(h), Math.Sin(h));
        return -toSun;
    }
}
