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
    public TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(30);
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
        await File.WriteAllBytesAsync(glb, GltfExporter.ToGlb(scene), ct);
        var script = Path.Combine(work, "render.py");
        var sun = s.Sun != null ? SunPosition.Direction(s.Sun) : scene.SunDirection;
        await File.WriteAllTextAsync(script, Script(glb, Path.GetFullPath(outputPng), s, sun), ct);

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

    /// <summary>The Blender Python that builds and renders the scene. Public so it can be inspected and tested.</summary>
    public static string Script(string glbPath, string outputPng, RenderSettings s, Vec3? sunDirection)
    {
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

            bpy.ops.wm.read_factory_settings(use_empty=True)
            bpy.ops.import_scene.gltf(filepath=GLB)
            scene = bpy.context.scene

            # cameras arrive from glTF; pick the named one or the first
            cams = [o for o in scene.objects if o.type == 'CAMERA']
            if not cams:
                print('A4D: the scene has no camera', file=sys.stderr); sys.exit(1)
            cam = next((c for c in cams if CAMERA and c.name.startswith(CAMERA)), cams[0])
            scene.camera = cam

            # sky and sun
            world = bpy.data.worlds.new('A4D Sky'); scene.world = world; world.use_nodes = True
            nt = world.node_tree; bg = nt.nodes['Background']
            if {{(s.Sky ? "True" : "False")}}:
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
                sun.data.energy = 4.0; sun.data.angle = math.radians(0.53)
                sun.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
                scene.collection.objects.link(sun)
                if {{(s.Sky ? "True" : "False")}}:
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
