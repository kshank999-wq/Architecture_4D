using System.Globalization;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.AsBuilt;

/// <summary>A least-squares plane through points, with how well it fits (SCAN-04).</summary>
public sealed record PlaneFit(Vec3 Centroid, Vec3 Normal, double RmsResidual, double MaxResidual, int Count)
{
    public double Distance(Vec3 p) => (p - Centroid).Dot(Normal);
}

/// <summary>
/// Scan-to-BIM helpers (ASB-01). Every proposal carries its measured values and fit quality so the
/// user confirms it; nothing is committed to the model by these methods.
/// </summary>
public static class ScanFitting
{
    /// <summary>Total least squares: the plane normal is the eigenvector of the covariance with the smallest eigenvalue.</summary>
    public static PlaneFit FitPlane(IReadOnlyList<Vec3> pts)
    {
        if (pts.Count < 3) throw new ArgumentException("a plane needs at least three points");
        var c = new Vec3(pts.Average(p => p.X), pts.Average(p => p.Y), pts.Average(p => p.Z));
        double xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
        foreach (var p in pts)
        {
            var d = p - c;
            xx += d.X * d.X; xy += d.X * d.Y; xz += d.X * d.Z; yy += d.Y * d.Y; yz += d.Y * d.Z; zz += d.Z * d.Z;
        }
        var (vals, vecs) = Jacobi(new[,] { { xx, xy, xz }, { xy, yy, yz }, { xz, yz, zz } });
        int k = vals[0] <= vals[1] && vals[0] <= vals[2] ? 0 : vals[1] <= vals[2] ? 1 : 2;
        var n = new Vec3(vecs[0, k], vecs[1, k], vecs[2, k]).Normalized();
        if (n.Length < 0.5) throw new ArgumentException("the points do not define a plane (they are collinear or coincident)");
        double sum = 0, max = 0;
        foreach (var p in pts) { double r = Math.Abs((p - c).Dot(n)); sum += r * r; max = Math.Max(max, r); }
        return new PlaneFit(c, n, Math.Sqrt(sum / pts.Count), max, pts.Count);
    }

    /// <summary>Eigen-decomposition of a symmetric 3x3 matrix (cyclic Jacobi).</summary>
    private static (double[] vals, double[,] vecs) Jacobi(double[,] a)
    {
        var v = new double[,] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
        for (int sweep = 0; sweep < 50; sweep++)
        {
            double off = Math.Abs(a[0, 1]) + Math.Abs(a[0, 2]) + Math.Abs(a[1, 2]);
            if (off < 1e-15) break;
            for (int p = 0; p < 2; p++)
                for (int q = p + 1; q < 3; q++)
                {
                    if (Math.Abs(a[p, q]) < 1e-18) continue;
                    double theta = (a[q, q] - a[p, p]) / (2 * a[p, q]);
                    double t = Math.Sign(theta) / (Math.Abs(theta) + Math.Sqrt(theta * theta + 1));
                    if (theta == 0) t = 1;
                    double c = 1 / Math.Sqrt(t * t + 1), s = t * c;
                    for (int k = 0; k < 3; k++)
                    {
                        double akp = a[k, p], akq = a[k, q];
                        a[k, p] = c * akp - s * akq; a[k, q] = s * akp + c * akq;
                    }
                    for (int k = 0; k < 3; k++)
                    {
                        double apk = a[p, k], aqk = a[q, k];
                        a[p, k] = c * apk - s * aqk; a[q, k] = s * apk + c * aqk;
                    }
                    for (int k = 0; k < 3; k++)
                    {
                        double vkp = v[k, p], vkq = v[k, q];
                        v[k, p] = c * vkp - s * vkq; v[k, q] = s * vkp + c * vkq;
                    }
                }
        }
        return (new[] { a[0, 0], a[1, 1], a[2, 2] }, v);
    }

    /// <summary>A proposed wall from scan evidence, for the user to accept, edit or reject (ASB-03).</summary>
    public sealed record WallProposal(Vec2 Start, Vec2 End, double BaseZ, double Height, double? Thickness,
                                      PlaneFit Face, int SupportingPoints, double Confidence, List<string> Notes);

    /// <summary>
    /// ASB-01 wall: three picked points seed a near-vertical plane; scan points within
    /// <paramref name="band"/> of it are gathered, the plane is refitted, and the wall's extent is
    /// taken from where the supporting points actually are. If points are found on a parallel
    /// plane behind it (the other face), thickness is measured; otherwise it is left unknown
    /// rather than guessed (ASB-03: do not invent occluded dimensions).
    /// </summary>
    public static WallProposal WallFromPicks(Vec3 a, Vec3 b, Vec3 c, IReadOnlyList<Vec3> cloud, double band = 0.05, double maxThickness = 1.5)
    {
        var seed = FitPlane(new[] { a, b, c });
        var notes = new List<string>();
        if (Math.Abs(seed.Normal.Z) > 0.17) notes.Add($"the picked face leans {Math.Asin(Math.Abs(seed.Normal.Z)) * 180 / Math.PI:0.#}° from vertical");
        var near = cloud.Where(p => Math.Abs(seed.Distance(p)) <= band).ToList();
        var fit = near.Count >= 3 ? FitPlane(near) : seed;
        if (near.Count < 3) notes.Add("no scan points near the picked face; the wall follows the picks only");
        var support = near.Count >= 3 ? near : new List<Vec3> { a, b, c };
        // horizontal direction along the face
        var nH = new Vec2(fit.Normal.X, fit.Normal.Y).Normalized();
        var along = nH.Perp;
        double u0 = support.Min(p => (p.XY - fit.Centroid.XY).Dot(along)), u1 = support.Max(p => (p.XY - fit.Centroid.XY).Dot(along));
        double zb = support.Min(p => p.Z), zt = support.Max(p => p.Z);

        // look behind the face for a parallel plane: points within the wall's footprint band
        double? thickness = null;
        var behind = cloud.Select(p => (p, d: fit.Distance(p)))
            .Where(t => Math.Abs(t.d) > band * 2 && Math.Abs(t.d) <= maxThickness)
            .Where(t => { double u = (t.p.XY - fit.Centroid.XY).Dot(along); return u >= u0 && u <= u1 && t.p.Z >= zb && t.p.Z <= zt; })
            .ToList();
        if (behind.Count >= 10)
        {
            // the densest layer of distances is the far face
            var groups = behind.GroupBy(t => Math.Round(t.d / band)).OrderByDescending(g => g.Count()).First();
            var far = FitPlane(groups.Select(t => t.p).ToList());
            if (Math.Abs(far.Normal.Dot(fit.Normal)) > 0.995)
            {
                thickness = Math.Abs(fit.Distance(far.Centroid));
                notes.Add($"far face found {thickness * 12:0.##}\" behind (rms {far.RmsResidual * 12:0.###}\")");
            }
        }
        if (thickness == null) notes.Add("far face not seen; thickness unknown — choose an assembly");

        // orient the face normal toward the side the scanner saw: away from the far face when there is
        // one, otherwise toward the bulk of the cloud (the room the scan was taken from)
        var observed = behind.Count >= 10
            ? -behind.Select(t => t.d).Average()
            : (new Vec3(cloud.Average(q => q.X), cloud.Average(q => q.Y), cloud.Average(q => q.Z)) - fit.Centroid).Dot(fit.Normal);
        if (observed < 0) fit = fit with { Normal = -fit.Normal };

        var c0 = fit.Centroid.XY;
        double density = support.Count / Math.Max((u1 - u0) * (zt - zb), 1e-6);
        double confidence = Math.Clamp(1 - fit.RmsResidual / band, 0, 1) * Math.Clamp(density / 50.0, 0.2, 1);
        return new WallProposal(c0 + along * u0, c0 + along * u1, zb, zt - zb, thickness, fit, support.Count, confidence, notes);
    }

    /// <summary>
    /// Turns an accepted proposal into a wall whose face lies on the measured face and whose body
    /// extends away from the side the scanner saw. The measured face is the wall's location line.
    /// </summary>
    public static Wall ToWall(WallProposal w, Project p, Guid levelId, string assembly)
    {
        double baseOffset = w.BaseZ - p.LevelElevation(levelId);
        var dir = (w.End - w.Start).Normalized();
        bool normalIsLeft = dir.Perp.Dot(new Vec2(w.Face.Normal.X, w.Face.Normal.Y)) > 0;
        return new Wall
        {
            LevelId = levelId, Start = w.Start, End = w.End, BaseOffset = baseOffset, Height = w.Height,
            Assembly = assembly, LocationLine = WallLocationLine.ExteriorFace, Flipped = !normalIsLeft,
            Phase = "Existing", Name = "As-built wall",
        };
    }
}

/// <summary>
/// Reads simple point formats directly: ASCII XYZ/PTS/TXT/CSV and LAS 1.0–1.4 (point formats 0–10).
/// E57 and LAZ are read by Civil Survey 4D's point-cloud engine; sharing it is a Phase A item.
/// </summary>
public static class PointReader
{
    public static List<Vec3> Read(string path, int stride = 1, int max = 5_000_000)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext == ".las" ? ReadLas(path, stride, max) : ReadAscii(path, stride, max);
    }

    public static List<Vec3> ReadAscii(string path, int stride = 1, int max = 5_000_000)
    {
        var pts = new List<Vec3>();
        int line = 0;
        foreach (var raw in File.ReadLines(path))
        {
            if (line++ % Math.Max(1, stride) != 0) continue;
            var parts = raw.Split(new[] { ' ', ',', '\t', ';' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3) continue; // PTS count line or header
            if (double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x) &&
                double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y) &&
                double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var z))
                pts.Add(new Vec3(x, y, z));
            if (pts.Count >= max) break;
        }
        return pts;
    }

    public static List<Vec3> ReadLas(string path, int stride = 1, int max = 5_000_000)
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
        if (format > 10) throw new InvalidDataException($"LAS point format {format} is not supported");
        var pts = new List<Vec3>();
        var buf = new byte[recLen];
        for (ulong i = 0; i < count && pts.Count < max; i++)
        {
            fs.Position = (long)(offsetToPoints + i * recLen);
            if (fs.Read(buf, 0, recLen) < 12) break;
            if (i % (ulong)Math.Max(1, stride) != 0) continue;
            pts.Add(new Vec3(BitConverter.ToInt32(buf, 0) * sx + ox, BitConverter.ToInt32(buf, 4) * sy + oy, BitConverter.ToInt32(buf, 8) * sz + oz));
        }
        return pts;
    }
}
