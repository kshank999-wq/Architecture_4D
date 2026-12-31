using System.Text.Json.Serialization;
using Architecture4D.Core.Geometry;

namespace Architecture4D.Core.Model;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RoofEdgeKind { Eave, Rake, Ridge, Hip, Valley }

/// <summary>An edge of a roof's planes, at the underside: an eave, a rake, a ridge, a hip or a valley.</summary>
public sealed record RoofLine(RoofEdgeKind Kind, Vec3 A, Vec3 B)
{
    public double Length => A.DistanceTo(B);
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum GutterProfile { KStyle5, KStyle6, HalfRound5, HalfRound6, Box }

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum Discharge { SplashBlock, RainBarrel, Cistern, UndergroundDrain, RainGarden }

/// <summary>A downspout: where it leaves the gutter in plan (it is moved onto the nearest eave) and where its water goes.</summary>
public sealed class Downspout
{
    public Vec2 At { get; set; }
    public Discharge To { get; set; } = Discharge.SplashBlock;
    /// <summary>The rain barrel, cistern or rain garden it feeds (LID), when it feeds one.</summary>
    public Guid? TargetId { get; set; }
}

/// <summary>
/// The lines of a roof found from its planes: two planes meeting at a level edge make a ridge, at a sloped
/// convex edge a hip, at a concave one a valley; the low level edge of a plane that meets no other is an eave,
/// a sloped free edge a rake. Ridge and hip caps, gutters and downspouts are built from them.
/// </summary>
public static class RoofLines
{
    public static List<RoofLine> Find(IReadOnlyList<IReadOnlyList<Vec3>> faces)
    {
        const double tol = 0.02;
        var lines = new List<RoofLine>();
        var edges = new List<(int face, Vec3 a, Vec3 b)>();
        for (int f = 0; f < faces.Count; f++)
            for (int i = 0; i < faces[f].Count; i++)
            {
                var a = faces[f][i]; var b = faces[f][(i + 1) % faces[f].Count];
                if (a.DistanceTo(b) > tol) edges.Add((f, a, b));
            }
        Vec3 Centroid(int f) => faces[f].Aggregate(Vec3.Zero, (s, q) => s + q) / faces[f].Count;
        Vec3 Normal(int f)
        {
            var n = Vec3.Zero; var l = faces[f];
            for (int i = 0; i < l.Count; i++) n += l[i].Cross(l[(i + 1) % l.Count]);
            n = n.Normalized();
            return n.Z < 0 ? -n : n;
        }
        bool Same(Vec3 p, Vec3 q) => p.DistanceTo(q) < tol;
        var used = new bool[edges.Count];
        for (int i = 0; i < edges.Count; i++)
        {
            if (used[i]) continue;
            var (fa, a, b) = edges[i];
            int j = -1;
            for (int k = i + 1; k < edges.Count; k++)
                if (!used[k] && edges[k].face != fa && ((Same(edges[k].a, a) && Same(edges[k].b, b)) || (Same(edges[k].a, b) && Same(edges[k].b, a)))) { j = k; break; }
            used[i] = true;
            bool level = Math.Abs(a.Z - b.Z) < tol;
            if (j >= 0)
            {
                used[j] = true;
                int fb = edges[j].face;
                // the other plane's middle below this plane: the edge is convex (ridge or hip)
                bool convex = (Centroid(fb) - a).Dot(Normal(fa)) < 0;
                lines.Add(new RoofLine(!convex ? RoofEdgeKind.Valley : level ? RoofEdgeKind.Ridge : RoofEdgeKind.Hip, a, b));
            }
            else
            {
                double low = faces[fa].Min(q => q.Z);
                if (level && Math.Abs(a.Z - low) < tol && Normal(fa).Z < 0.999) lines.Add(new RoofLine(RoofEdgeKind.Eave, a, b));
                else if (!level) lines.Add(new RoofLine(RoofEdgeKind.Rake, a, b));
            }
        }
        return lines;
    }

    /// <summary>A box between two points: <paramref name="up"/> sets which way its height goes.</summary>
    public static void Prism(MeshBuilder mb, Vec3 a, Vec3 b, Vec3 up, double width, double height)
    {
        var d = (b - a).Normalized();
        var side = d.Cross(up).Normalized() * (width / 2);
        var u = side.Cross(d).Normalized() * height;
        if (u.Dot(up) < 0) u = -u;
        Vec3[] c = { a - side, a + side, b + side, b - side };
        var top = c.Select(q => q + u).ToArray();
        mb.AddQuad(c[3], c[2], c[1], c[0]);
        mb.AddQuad(top[0], top[1], top[2], top[3]);
        for (int i = 0; i < 4; i++) mb.AddQuad(c[i], c[(i + 1) % 4], top[(i + 1) % 4], top[i]);
    }

    /// <summary>A gutter's cross-section, inches: x out from the fascia, y up from the gutter's bottom.</summary>
    public static List<Vec2> Section(GutterProfile p)
    {
        double size = p is GutterProfile.KStyle6 or GutterProfile.HalfRound6 ? 6 : 5;
        if (p is GutterProfile.HalfRound5 or GutterProfile.HalfRound6)
        {
            var pts = new List<Vec2>();
            double r = size / 2;
            for (int i = 0; i <= 10; i++) { double a = Math.PI + i * Math.PI / 10; pts.Add(new Vec2(r + r * Math.Cos(a), r + r * Math.Sin(a))); }
            pts.Add(new Vec2(size + 0.3, r)); // the bead
            return pts;
        }
        if (p == GutterProfile.Box) return new() { new(0, size), new(0, 0), new(size, 0), new(size, size) };
        // K-style: flat back, flat bottom, the ogee front
        return new() { new(0, size), new(0, 0), new(size * 0.75, 0), new(size * 0.85, size * 0.3), new(size * 0.8, size * 0.5), new(size, size * 0.75), new(size, size) };
    }

    public static string Name(GutterProfile p) => p switch
    {
        GutterProfile.KStyle5 => "5\" K-style", GutterProfile.KStyle6 => "6\" K-style",
        GutterProfile.HalfRound5 => "5\" half-round", GutterProfile.HalfRound6 => "6\" half-round", _ => "box",
    };

    /// <summary>
    /// Sweeps a gutter section along an eave: the section (inches) stands out from the fascia line on the
    /// outward side, open at the top, as a thin sheet (both faces).
    /// </summary>
    public static void Sweep(MeshBuilder mb, List<Vec2> section, Vec3 a, Vec3 b, Vec2 outward, double topZ)
    {
        var o = new Vec3(outward.X, outward.Y, 0).Normalized();
        double h = section.Max(q => q.Y);
        Vec3 P(Vec3 at, Vec2 s) => at + o * (s.X / 12) + new Vec3(0, 0, (s.Y - h) / 12 + (topZ - at.Z));
        for (int i = 0; i + 1 < section.Count; i++)
        {
            var q0 = P(a, section[i]); var q1 = P(a, section[i + 1]); var q2 = P(b, section[i + 1]); var q3 = P(b, section[i]);
            mb.AddQuad(q0, q1, q2, q3);
            mb.AddQuad(q3, q2, q1, q0);
        }
        // end caps
        foreach (var (at, flip) in new[] { (a, true), (b, false) })
        {
            var loop = section.Select(s => P(at, s)).ToList();
            if (flip) loop.Reverse();
            mb.AddFace(loop);
        }
    }
}
