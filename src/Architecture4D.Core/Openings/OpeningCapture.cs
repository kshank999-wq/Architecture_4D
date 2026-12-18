using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text.Json.Serialization;
using Architecture4D.Core.AsBuilt;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Interop;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Openings;

/// <summary>A scan point with what the scanner recorded beside its position.</summary>
public readonly record struct ScanPoint(Vec3 Position, byte R = 0, byte G = 0, byte B = 0, bool HasColor = false, ushort Intensity = 0, bool HasIntensity = false);

/// <summary>Where a value came from (§9 "Provenance"): it is shown beside the value and kept when the value is edited.</summary>
public enum Provenance { Measured, Inferred, Preset, Manual }

/// <summary>What the two picked corners are the corners of (§3 "Opening classification").</summary>
public enum BoundaryKind
{
    /// <summary>The outside of what could be seen; not yet classified. The default.</summary>
    Observed,
    RoughOpening,
    FrameOutside,
    ClearOpening,
    CasingOutside,
}

public enum SnapshotMode { Color, Intensity, Depth }

public enum EvidenceStatus { Verified, Unverified }

/// <summary>The box, in the wall's frame, that the snapshot was cut from: enough to ask the scan for the same points again.</summary>
public sealed class SpatialQuery
{
    public Vec3 Origin { get; set; }
    /// <summary>Along the wall, up, and out of the wall toward the exterior.</summary>
    public Vec3 AxisU { get; set; }
    public Vec3 AxisV { get; set; } = Vec3.UnitZ;
    public Vec3 AxisW { get; set; }
    public double U0 { get; set; }
    public double U1 { get; set; }
    public double V0 { get; set; }
    public double V1 { get; set; }
    public double W0 { get; set; }
    public double W1 { get; set; }

    public (double u, double v, double w) ToLocal(Vec3 p)
    {
        var d = p - Origin;
        return (d.Dot(AxisU), d.Dot(AxisV), d.Dot(AxisW));
    }

    public bool Contains(Vec3 p)
    {
        var (u, v, w) = ToLocal(p);
        return u >= U0 && u <= U1 && v >= V0 && v <= V1 && w >= W0 && w <= W1;
    }
}

/// <summary>
/// The elevation image the creator traces over (§3 "Reference snapshot"): an orthographic view of the cropped scan
/// looking at the wall face, with what is needed to turn a pixel back into a point on the wall.
/// </summary>
public sealed class ReferenceSnapshot
{
    public SnapshotMode Mode { get; set; }
    public int PixelWidth { get; set; }
    public int PixelHeight { get; set; }
    /// <summary>Pixels per foot, the same both ways (orthographic).</summary>
    public double PixelsPerFoot { get; set; }
    /// <summary>The crop in the wall frame: pixel (0,0) is the top-left corner (U0, V1).</summary>
    public SpatialQuery Crop { get; set; } = new();
    /// <summary>Row-major 4×4: wall-frame (u, v, w, 1) to model coordinates.</summary>
    public double[] ViewToModel { get; set; } = Array.Empty<double>();
    /// <summary>True where the view looks at the exterior face (the viewer is on the +W side).</summary>
    public bool FromExterior { get; set; } = true;
    public int PointsDrawn { get; set; }
    /// <summary>The PNG, kept with the evidence so a trace can always be checked against what it was traced over.</summary>
    public byte[]? Png { get; set; }

    /// <summary>The wall-frame (u, v) under a pixel centre.</summary>
    public Vec2 PixelToWall(double px, double py) =>
        new(Crop.U0 + (px + 0.5) / PixelsPerFoot, Crop.V1 - (py + 0.5) / PixelsPerFoot);

    public Vec2 WallToPixel(double u, double v) =>
        new((u - Crop.U0) * PixelsPerFoot - 0.5, (Crop.V1 - v) * PixelsPerFoot - 0.5);

    public Vec3 PixelToModel(double px, double py, double w = 0)
    {
        var uv = PixelToWall(px, py);
        var m = ViewToModel;
        double u = uv.X, v = uv.Y;
        return new Vec3(m[0] * u + m[1] * v + m[2] * w + m[3], m[4] * u + m[5] * v + m[6] * w + m[7], m[8] * u + m[9] * v + m[10] * w + m[11]);
    }
}

/// <summary>
/// What a capture measured and from where (§3, §9): the record a family keeps of its scan, linked to the source,
/// never a copy of it. The original measurements stay here however the family is edited afterwards.
/// </summary>
public sealed class OpeningEvidence
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime CapturedUtc { get; set; } = DateTime.UtcNow;
    public Guid WallId { get; set; }
    public Guid? ScanId { get; set; }
    public string? ScanName { get; set; }
    public string? ScanChecksum { get; set; }
    public Vec3 PickA { get; set; }
    public Vec3 PickB { get; set; }
    /// <summary>The picks on the wall: along, up from the wall base, and out from the centre plane.</summary>
    public double U0 { get; set; }
    public double U1 { get; set; }
    public double V0 { get; set; }
    public double V1 { get; set; }
    public double Width => U1 - U0;
    public double Height => V1 - V0;
    public double Sill => V0;
    public double Center => (U0 + U1) / 2;
    public double WallThickness { get; set; }
    /// <summary>Which face the picks were on: +1 exterior, -1 interior.</summary>
    public int Face { get; set; }
    public BoundaryKind Boundary { get; set; } = BoundaryKind.Observed;
    public EvidenceStatus Status { get; set; }
    /// <summary>0 (no support) to 1 (every edge well supported by points).</summary>
    public double Confidence { get; set; }
    /// <summary>± on each edge, feet.</summary>
    public double Uncertainty { get; set; }
    public double PointDensity { get; set; }
    /// <summary>Support for each edge: left, right, bottom, top.</summary>
    public double[] EdgeSupport { get; set; } = new double[4];
    public List<string> Warnings { get; set; } = new();
    /// <summary>Where each driving value of the family came from.</summary>
    public Dictionary<string, Provenance> Provenance { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public SpatialQuery Query { get; set; } = new();
    public ReferenceSnapshot? Snapshot { get; set; }

    /// <summary>True when the linked scan has changed since the capture (its checksum differs), so the trace may not match it.</summary>
    public bool IsStale(Project p)
    {
        if (ScanId is not { } id) return false;
        var scan = p.Scans.FirstOrDefault(s => s.Id == id);
        return scan == null || !string.Equals(scan.Checksum, ScanChecksum, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>A capture's outcome: the evidence, or the reasons it was refused.</summary>
public sealed record CaptureResult(OpeningEvidence? Evidence, IReadOnlyList<string> Errors)
{
    public bool Ok => Evidence != null;
}

/// <summary>
/// Phase 1 of the creator (§3, §10): two diagonal corner picks on a wall become a measured opening with a cropped,
/// calibrated elevation snapshot of the scan and an honest account of how well the points support it. Hidden
/// geometry is never invented: what the scan does not show is reported, and a capture without points is marked
/// unverified.
/// </summary>
public static class OpeningCapture
{
    private const double Inch = 1.0 / 12;

    public sealed class Options
    {
        /// <summary>Margin added round the opening for the snapshot and the point query.</summary>
        public double Margin { get; set; } = 6 * Inch;
        /// <summary>Snapshot resolution; the image is capped at <see cref="MaxPixels"/> on its long side.</summary>
        public double PixelsPerFoot { get; set; } = 48;
        public int MaxPixels { get; set; } = 2048;
        public SnapshotMode Mode { get; set; } = SnapshotMode.Color;
        /// <summary>Points per square foot below which the scan is called sparse.</summary>
        public double SparseDensity { get; set; } = 100;
        /// <summary>The half-width of the band each edge is checked in.</summary>
        public double EdgeBand { get; set; } = 1 * Inch;
        /// <summary>A pick further than this off the wall's faces is refused as not on this wall.</summary>
        public double PlaneTolerance { get; set; } = 6 * Inch;
        public bool MakeSnapshot { get; set; } = true;
    }

    /// <summary>The wall's frame: origin at the start of its centre plane at its base; U along, V up, W toward the exterior.</summary>
    public static SpatialQuery WallFrame(Wall wall, Project p)
    {
        var n = wall.ExteriorNormal;
        var origin = (wall.Start + n * wall.CenterOffset(p)).At(wall.BaseElevation(p));
        return new SpatialQuery { Origin = origin, AxisU = wall.Direction.At(0), AxisV = Vec3.UnitZ, AxisW = n.At(0) };
    }

    /// <summary>Scan points in model coordinates, through the scan's registration.</summary>
    public static Vec3 Register(ScanLink scan, Vec3 p)
    {
        double a = scan.RotationDeg * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
        return new Vec3(c * p.X - s * p.Y + scan.Translation.X, s * p.X + c * p.Y + scan.Translation.Y, p.Z + scan.Translation.Z);
    }

    /// <summary>
    /// Captures an opening. <paramref name="a"/> and <paramref name="b"/> are diagonal corners in model coordinates,
    /// either diagonal, either order. <paramref name="cloud"/> is in the scan's own coordinates when
    /// <paramref name="scan"/> is given (it is registered here), else already in model coordinates; null for a manual
    /// capture, which is kept but marked unverified.
    /// </summary>
    public static CaptureResult Capture(Project p, Wall wall, Vec3 a, Vec3 b, IReadOnlyList<ScanPoint>? cloud = null, ScanLink? scan = null, Options? options = null)
    {
        var o = options ?? new Options();
        var errors = new List<string>();
        if (!Finite(a) || !Finite(b)) errors.Add("a picked corner is not a number");
        if (scan != null && (!Finite(scan.Translation) || !double.IsFinite(scan.RotationDeg))) errors.Add($"the scan '{scan.Name}' has no usable registration; register it before capturing from it");
        if (cloud != null && cloud.Count > 0 && scan == null && p.Scans.Count > 0)
            errors.Add("the points did not say which scan they came from, so their registration is unknown");
        if (wall.Length < 1e-6) errors.Add("the wall has no length");
        if (errors.Count > 0) return new CaptureResult(null, errors);

        var frame = WallFrame(wall, p);
        var (ua, va, wa) = frame.ToLocal(a);
        var (ub, vb, wb) = frame.ToLocal(b);
        double T = wall.Thickness(p);
        double u0 = Math.Min(ua, ub), u1 = Math.Max(ua, ub), v0 = Math.Min(va, vb), v1 = Math.Max(va, vb);

        if (u1 - u0 < 2 * Inch) errors.Add($"the corners are only {Fmt(u1 - u0)} apart along the wall; pick diagonal corners");
        if (v1 - v0 < 2 * Inch) errors.Add($"the corners are only {Fmt(v1 - v0)} apart vertically; pick diagonal corners");
        foreach (var (w, name) in new[] { (wa, "first"), (wb, "second") })
            if (Math.Abs(w) > T / 2 + o.PlaneTolerance) errors.Add($"the {name} corner is {Fmt(Math.Abs(w) - T / 2)} off the wall's face: it is not on this wall");
        if (u0 < -o.PlaneTolerance || u1 > wall.Length + o.PlaneTolerance) errors.Add("the corners run past the end of the wall");
        if (errors.Count > 0) return new CaptureResult(null, errors);

        var ev = new OpeningEvidence
        {
            WallId = wall.Id, PickA = a, PickB = b,
            U0 = Math.Max(0, u0), U1 = Math.Min(wall.Length, u1), V0 = v0, V1 = v1,
            WallThickness = T,
            Face = (wa + wb) >= 0 ? 1 : -1,
            ScanId = scan?.Id, ScanName = scan?.Name, ScanChecksum = scan?.Checksum,
        };
        if (u0 < 0 || u1 > wall.Length) ev.Warnings.Add("the corners ran slightly past the end of the wall and were trimmed to it");
        if (Math.Abs(wa - wb) > Math.Max(T, 2 * Inch)) ev.Warnings.Add($"the two corners are {Fmt(Math.Abs(wa - wb))} apart through the wall: one may be on a frame and the other on the wall face");

        ev.Query = new SpatialQuery
        {
            Origin = frame.Origin, AxisU = frame.AxisU, AxisV = frame.AxisV, AxisW = frame.AxisW,
            U0 = ev.U0 - o.Margin, U1 = ev.U1 + o.Margin, V0 = ev.V0 - o.Margin, V1 = ev.V1 + o.Margin,
            W0 = -T / 2 - o.Margin, W1 = T / 2 + o.Margin,
        };

        if (cloud == null || cloud.Count == 0)
        {
            ev.Status = EvidenceStatus.Unverified;
            ev.Confidence = 0;
            ev.Uncertainty = double.NaN;
            ev.Warnings.Add("no scan points: the size is as picked and is unverified");
            foreach (var k in new[] { "Width", "Height", "Sill Height" }) ev.Provenance[k] = Provenance.Manual;
            return new CaptureResult(ev, errors);
        }

        // ---- the points in the crop, in the wall frame ----
        var local = new List<(double u, double v, double w, ScanPoint s)>();
        foreach (var sp in cloud)
        {
            var pos = scan != null ? Register(scan, sp.Position) : sp.Position;
            if (!Finite(pos)) continue;
            var (u, v, w) = ev.Query.ToLocal(pos);
            if (u >= ev.Query.U0 && u <= ev.Query.U1 && v >= ev.Query.V0 && v <= ev.Query.V1 && w >= ev.Query.W0 && w <= ev.Query.W1)
                local.Add((u, v, w, sp));
        }

        double cropArea = (ev.Query.U1 - ev.Query.U0) * (ev.Query.V1 - ev.Query.V0);
        double openArea = ev.Width * ev.Height;
        // density is read from the wall round the opening, where there should be surface
        int surround = local.Count(q => !(q.u > ev.U0 && q.u < ev.U1 && q.v > ev.V0 && q.v < ev.V1));
        double density = surround / Math.Max(1e-9, cropArea - openArea);
        ev.PointDensity = density;
        double spacing = density > 0 ? 1 / Math.Sqrt(density) : double.PositiveInfinity;
        ev.Uncertainty = Math.Max(Inch / 8, Math.Min(spacing, 1));
        if (density < o.SparseDensity)
            ev.Warnings.Add($"the scan is sparse here ({density:0} points per sq ft; {o.SparseDensity:0} wanted): edges are uncertain by about {Fmt(ev.Uncertainty)}");

        // ---- each edge: points expected in a band either side of it ----
        string[] names = { "left", "right", "bottom", "top" };
        for (int e = 0; e < 4; e++)
        {
            bool vertical = e < 2;
            double at = e switch { 0 => ev.U0, 1 => ev.U1, 2 => ev.V0, _ => ev.V1 };
            double len = vertical ? ev.Height : ev.Width;
            int n = local.Count(q => vertical
                ? Math.Abs(q.u - at) <= o.EdgeBand && q.v >= ev.V0 && q.v <= ev.V1
                : Math.Abs(q.v - at) <= o.EdgeBand && q.u >= ev.U0 && q.u <= ev.U1);
            // half the band is outside the opening, on surface; that half is what can be expected
            double expected = density * o.EdgeBand * len;
            double support = expected > 0 ? Math.Min(1, n / expected) : 0;
            ev.EdgeSupport[e] = support;
            if (support < 0.25) ev.Warnings.Add($"the {names[e]} edge has few points ({support:P0} of what the surface density predicts): it may be occluded or not where it was picked");
            else if (support < 0.6) ev.Warnings.Add($"the {names[e]} edge is ambiguous ({support:P0} support)");
        }
        // points well inside the opening at the wall plane mean something is in it, or it is not where it was picked
        var inside = local.Where(q => q.u > ev.U0 + 2 * o.EdgeBand && q.u < ev.U1 - 2 * o.EdgeBand && q.v > ev.V0 + 2 * o.EdgeBand && q.v < ev.V1 - 2 * o.EdgeBand).ToList();
        double insideDensity = inside.Count / Math.Max(1e-9, (ev.Width - 4 * o.EdgeBand) * (ev.Height - 4 * o.EdgeBand));
        if (density > 0 && insideDensity > 0.5 * density)
        {
            double meanW = inside.Average(q => q.w);
            if (Math.Abs(meanW * ev.Face - T / 2) < Inch) ev.Warnings.Add("the opening is full of points level with the wall face: it may be covered or occluded, or the corners are off");
        }

        // registration: the wall face round the opening should be where the model's wall face is
        var face = local.Where(q => !(q.u > ev.U0 - o.EdgeBand && q.u < ev.U1 + o.EdgeBand && q.v > ev.V0 - o.EdgeBand && q.v < ev.V1 + o.EdgeBand)).Select(q => q.w).ToList();
        if (face.Count >= 20)
        {
            var near = face.Where(w => Math.Sign(w) == ev.Face).ToList();
            if (near.Count >= 20)
            {
                near.Sort();
                double median = near[near.Count / 2];
                double off = Math.Abs(Math.Abs(median) - T / 2);
                if (off > 1 * Inch) ev.Warnings.Add($"the scanned wall face is {Fmt(off)} from the model's: the scan and the model may not be registered to each other");
            }
        }

        ev.Confidence = Math.Round(ev.EdgeSupport.Min() * Math.Min(1, density / o.SparseDensity), 3);
        ev.Status = EvidenceStatus.Verified;
        foreach (var k in new[] { "Width", "Height", "Sill Height" }) ev.Provenance[k] = Provenance.Measured;

        if (o.MakeSnapshot) ev.Snapshot = Snapshot(ev, local, o);
        return new CaptureResult(ev, errors);
    }

    /// <summary>Re-classifies what the picks were the corners of; the measured numbers do not change.</summary>
    public static void Classify(OpeningEvidence ev, BoundaryKind kind) => ev.Boundary = kind;

    /// <summary>
    /// The family's Width and Height from the measured corners, by what they are corners of (§3): a window's Width
    /// and Height are its frame outside; a door's are the opening between the jambs. Values from the family's
    /// own frame and trim sizes are inferred, and said so.
    /// </summary>
    public static Dictionary<string, (double Value, Provenance Source)> SizeFor(OpeningEvidence ev, OpeningKind kind, Families.FamilyDefinition fam, string? type = null)
    {
        var rp = fam.Resolve(type, null, new Dictionary<string, object> { ["HostThickness"] = ev.WallThickness, ["HostHeight"] = 9.0 });
        double fw = rp.Num("Frame Width", 0), cw = rp.Num("Casing Width", 0), rv = rp.Num("Reveal", 0), shim = 0.25 * Inch;
        double dw = 0, dh = 0, dz = 0;
        if (kind == OpeningKind.Window)
            switch (ev.Boundary)
            {
                case BoundaryKind.RoughOpening: dw = -2 * shim; dh = -2 * shim; dz = shim; break;
                case BoundaryKind.ClearOpening: dw = 2 * fw; dh = 2 * fw; dz = -fw; break;
                case BoundaryKind.CasingOutside: dw = -2 * cw; dh = -2 * cw; dz = cw; break;
            }
        else
            switch (ev.Boundary)
            {
                case BoundaryKind.Observed:
                case BoundaryKind.FrameOutside: dw = -2 * fw; dh = -fw; break;
                case BoundaryKind.RoughOpening: dw = -2 * fw - 2 * shim; dh = -fw - shim; break;
                case BoundaryKind.CasingOutside: dw = -2 * (fw - rv + cw); dh = -(fw - rv + cw); break;
            }
        var src = ev.Status == EvidenceStatus.Unverified ? Provenance.Manual : dw == 0 && dh == 0 ? Provenance.Measured : Provenance.Inferred;
        var r = new Dictionary<string, (double, Provenance)>(StringComparer.OrdinalIgnoreCase)
        {
            ["Width"] = (ev.Width + dw, src),
            ["Height"] = (ev.Height + dh, src),
        };
        if (kind == OpeningKind.Window) r["Sill Height"] = (ev.Sill + dz, dz == 0 ? (ev.Status == EvidenceStatus.Unverified ? Provenance.Manual : Provenance.Measured) : Provenance.Inferred);
        return r;
    }

    /// <summary>A creator for the capture: the preset, sized to what was measured, with the provenance recorded.</summary>
    public static OpeningCreator Start(OpeningEvidence ev, string presetId, string name)
    {
        var c = OpeningCreator.FromPreset(presetId, name, "Captured");
        foreach (var (k, (v, src)) in SizeFor(ev, c.Assembly.Kind, c.Family))
        {
            if (k == "Sill Height") c.Set(k, v); else c.Set(k, v);
            ev.Provenance[k] = src;
        }
        c.Family.Status = ev.Status == EvidenceStatus.Unverified ? "Unverified" : "Draft";
        c.Family.Source = $"Captured {ev.CapturedUtc:yyyy-MM-dd} from {ev.ScanName ?? "manual picks"}; evidence {ev.Id}";
        c.ClearHistory();
        return c;
    }

    // ------------------------------------------------------------------ snapshot

    private static ReferenceSnapshot Snapshot(OpeningEvidence ev, List<(double u, double v, double w, ScanPoint s)> pts, Options o)
    {
        var q = ev.Query;
        double ppf = o.PixelsPerFoot;
        double long_ = Math.Max(q.U1 - q.U0, q.V1 - q.V0);
        if (long_ * ppf > o.MaxPixels) ppf = o.MaxPixels / long_;
        int w = Math.Max(1, (int)Math.Ceiling((q.U1 - q.U0) * ppf)), h = Math.Max(1, (int)Math.Ceiling((q.V1 - q.V0) * ppf));

        var mode = o.Mode;
        if (mode == SnapshotMode.Color && !pts.Any(p => p.s.HasColor)) mode = pts.Any(p => p.s.HasIntensity) ? SnapshotMode.Intensity : SnapshotMode.Depth;
        if (mode == SnapshotMode.Intensity && !pts.Any(p => p.s.HasIntensity)) mode = SnapshotMode.Depth;

        bool fromExterior = ev.Face > 0;
        var depth = new double[w * h];
        Array.Fill(depth, double.NegativeInfinity);
        var rgba = new byte[w * h * 4];
        ushort iMax = pts.Count > 0 ? pts.Max(p => p.s.Intensity) : (ushort)1;
        double wMin = q.W0, wMax = q.W1;
        int drawn = 0;
        // each point is a dot about as wide as the point spacing, so a sparse scan still reads as surfaces
        int dot = ev.PointDensity > 0 ? Math.Clamp((int)Math.Round(ppf / Math.Sqrt(ev.PointDensity) / 2), 0, 3) : 0;
        foreach (var (u, v, wv, s) in pts)
        {
            double toward = fromExterior ? wv : -wv;
            int cx = (int)((u - q.U0) * ppf), cy = (int)((q.V1 - v) * ppf);
            byte r, g, b;
            switch (mode)
            {
                case SnapshotMode.Color: (r, g, b) = (s.R, s.G, s.B); break;
                case SnapshotMode.Intensity: r = g = b = (byte)(255.0 * s.Intensity / Math.Max((ushort)1, iMax)); break;
                default:
                    double t = Math.Clamp((toward - (fromExterior ? wMin : -wMax)) / (wMax - wMin), 0, 1);
                    (r, g, b) = ((byte)(40 + 215 * t), (byte)(60 + 120 * (1 - Math.Abs(t - 0.5) * 2)), (byte)(255 - 215 * t));
                    break;
            }
            bool any = false;
            for (int dy = -dot; dy <= dot; dy++)
                for (int dx = -dot; dx <= dot; dx++)
                {
                    int x = cx + dx, y = cy + dy;
                    if (x < 0 || y < 0 || x >= w || y >= h) continue;
                    int k = y * w + x;
                    if (toward <= depth[k]) continue;
                    depth[k] = toward;
                    rgba[k * 4] = r; rgba[k * 4 + 1] = g; rgba[k * 4 + 2] = b; rgba[k * 4 + 3] = 255;
                    any = true;
                }
            if (any) drawn++;
        }

        var u3 = q.AxisU; var v3 = q.AxisV; var w3 = q.AxisW; var o3 = q.Origin;
        return new ReferenceSnapshot
        {
            Mode = mode, PixelWidth = w, PixelHeight = h, PixelsPerFoot = ppf, Crop = q, FromExterior = fromExterior, PointsDrawn = drawn,
            ViewToModel = new[] { u3.X, v3.X, w3.X, o3.X, u3.Y, v3.Y, w3.Y, o3.Y, u3.Z, v3.Z, w3.Z, o3.Z, 0, 0, 0, 1 },
            Png = Png.Encode(w, h, rgba),
        };
    }

    private static bool Finite(Vec3 v) => double.IsFinite(v.X) && double.IsFinite(v.Y) && double.IsFinite(v.Z);
    private static string Fmt(double feet) => Units.Length.Format(feet, Units.UnitSystem.Imperial);

    // ------------------------------------------------------------------ reading coloured points

    /// <summary>Scan points with colour and intensity where the file has them: LAS (formats 0–10), PTS/XYZ text (x y z [i] [r g b]).</summary>
    public static List<ScanPoint> ReadPoints(string path, int stride = 1, int max = 5_000_000) =>
        Path.GetExtension(path).Equals(".las", StringComparison.OrdinalIgnoreCase) ? ReadLas(path, stride, max) : ReadText(path, stride, max);

    private static List<ScanPoint> ReadText(string path, int stride, int max)
    {
        var pts = new List<ScanPoint>();
        int line = 0;
        foreach (var raw in File.ReadLines(path))
        {
            if (line++ % Math.Max(1, stride) != 0) continue;
            var f = raw.Split(new[] { ' ', ',', '\t', ';' }, StringSplitOptions.RemoveEmptyEntries);
            if (f.Length < 3) continue;
            var d = new double[f.Length];
            bool ok = true;
            for (int i = 0; i < f.Length && ok; i++) ok = double.TryParse(f[i], NumberStyles.Float, CultureInfo.InvariantCulture, out d[i]);
            if (!ok) continue;
            var pos = new Vec3(d[0], d[1], d[2]);
            // PTS: x y z i r g b (i is -2048..2047 in many exports); XYZRGB: x y z r g b
            if (f.Length >= 7) pts.Add(new ScanPoint(pos, B8(d[4]), B8(d[5]), B8(d[6]), true, (ushort)Math.Clamp(d[3] + 2048, 0, 65535), true));
            else if (f.Length == 6) pts.Add(new ScanPoint(pos, B8(d[3]), B8(d[4]), B8(d[5]), true));
            else if (f.Length == 4) pts.Add(new ScanPoint(pos, Intensity: (ushort)Math.Clamp(d[3] + 2048, 0, 65535), HasIntensity: true));
            else pts.Add(new ScanPoint(pos));
            if (pts.Count >= max) break;
        }
        return pts;
    }

    private static byte B8(double v) => (byte)Math.Clamp(Math.Round(v), 0, 255);

    private static List<ScanPoint> ReadLas(string path, int stride, int max)
    {
        using var fs = File.OpenRead(path);
        using var r = new BinaryReader(fs);
        if (new string(r.ReadChars(4)) != "LASF") throw new InvalidDataException("not a LAS file");
        fs.Position = 24; byte major = r.ReadByte(), minor = r.ReadByte();
        fs.Position = 94; ushort headerSize = r.ReadUInt16();
        uint offsetToPoints = r.ReadUInt32();
        fs.Position = 104; byte format = (byte)(r.ReadByte() & 0x3F);
        ushort recLen = r.ReadUInt16();
        ulong count = r.ReadUInt32();
        fs.Position = 131;
        double sx = r.ReadDouble(), sy = r.ReadDouble(), sz = r.ReadDouble();
        double ox = r.ReadDouble(), oy = r.ReadDouble(), oz = r.ReadDouble();
        if (major == 1 && minor >= 4 && headerSize >= 375) { fs.Position = 247; count = Math.Max(count, r.ReadUInt64()); }
        int rgbAt = format switch { 2 => 20, 3 or 5 => 28, 7 or 8 or 10 => 30, _ => -1 };
        if (format > 10) throw new InvalidDataException($"LAS point format {format} is not supported");
        var pts = new List<ScanPoint>();
        var buf = new byte[recLen];
        for (ulong i = 0; i < count && pts.Count < max; i++)
        {
            if (i % (ulong)Math.Max(1, stride) != 0) continue;
            fs.Position = (long)(offsetToPoints + i * recLen);
            if (fs.Read(buf, 0, recLen) < 14) break;
            var pos = new Vec3(BitConverter.ToInt32(buf, 0) * sx + ox, BitConverter.ToInt32(buf, 4) * sy + oy, BitConverter.ToInt32(buf, 8) * sz + oz);
            ushort inten = BitConverter.ToUInt16(buf, 12);
            if (rgbAt > 0 && rgbAt + 6 <= recLen)
            {
                // LAS colour is 16-bit; most writers scale 8-bit by 256
                ushort cr = BitConverter.ToUInt16(buf, rgbAt), cg = BitConverter.ToUInt16(buf, rgbAt + 2), cb = BitConverter.ToUInt16(buf, rgbAt + 4);
                bool wide = cr > 255 || cg > 255 || cb > 255;
                pts.Add(new ScanPoint(pos, (byte)(wide ? cr >> 8 : cr), (byte)(wide ? cg >> 8 : cg), (byte)(wide ? cb >> 8 : cb), true, inten, true));
            }
            else pts.Add(new ScanPoint(pos, Intensity: inten, HasIntensity: true));
        }
        return pts;
    }
}

/// <summary>A minimal PNG writer (8-bit RGBA, no interlace), so snapshots need no imaging library.</summary>
public static class Png
{
    private static readonly uint[] Crc = Enumerable.Range(0, 256).Select(n =>
    {
        uint c = (uint)n;
        for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    public static byte[] Encode(int width, int height, byte[] rgba)
    {
        if (rgba.Length != width * height * 4) throw new ArgumentException("pixel buffer is the wrong size");
        using var ms = new MemoryStream();
        ms.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), height);
        ihdr[8] = 8; ihdr[9] = 6; // 8-bit RGBA
        Chunk(ms, "IHDR", ihdr);
        using (var raw = new MemoryStream())
        {
            using (var z = new ZLibStream(raw, CompressionLevel.Optimal, leaveOpen: true))
                for (int y = 0; y < height; y++)
                {
                    z.WriteByte(0);
                    z.Write(rgba, y * width * 4, width * 4);
                }
            Chunk(ms, "IDAT", raw.ToArray());
        }
        Chunk(ms, "IEND", Array.Empty<byte>());
        return ms.ToArray();
    }

    /// <summary>Width and height from a PNG's header, to check one without decoding it.</summary>
    public static (int Width, int Height) Size(byte[] png) =>
        (BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)));

    private static void Chunk(Stream s, string type, byte[] data)
    {
        Span<byte> len = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(len, data.Length);
        s.Write(len);
        var t = System.Text.Encoding.ASCII.GetBytes(type);
        s.Write(t);
        s.Write(data);
        uint c = 0xFFFFFFFFu;
        foreach (var b in t) c = Crc[(c ^ b) & 0xFF] ^ (c >> 8);
        foreach (var b in data) c = Crc[(c ^ b) & 0xFF] ^ (c >> 8);
        BinaryPrimitives.WriteUInt32BigEndian(len, c ^ 0xFFFFFFFFu);
        s.Write(len);
    }
}
