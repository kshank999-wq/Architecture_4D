using System.Globalization;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Mep;

/// <summary>A fitting where a run turns, as it would be bought.</summary>
public sealed record MepFitting(Guid RunId, int Vertex, string Type, double Degrees, Vec3 At, double Size, bool Standard);

/// <summary>
/// A pipe, duct, conduit or cable run: a path of points (height above its level), a system, a material and a
/// size. Straight lengths are drawn between fittings - bends at every turn, sized to the run, with the hubs
/// of socket fittings and the couplings at each stock length - so it looks like what gets built. Turns not
/// made by a fitting of its material are flagged.
/// </summary>
public sealed class MepRun : Element
{
    public MepSystem System { get; set; } = MepSystem.DomesticCold;
    public string Material { get; set; } = "PEX";
    /// <summary>Nominal size, inches (round duct: its diameter; cable: wire gauge).</summary>
    public double Size { get; set; } = 0.75;
    /// <summary>Rectangular duct width and height, inches; 0 for round.</summary>
    public double DuctWidth { get; set; }
    public double DuctHeight { get; set; }
    /// <summary>The path: plan position and height above the level.</summary>
    public List<Vec3> Points { get; set; } = new();
    /// <summary>Fall per foot for gravity drainage, inches (1/4" for 3" and smaller).</summary>
    public double Slope { get; set; }
    public override Category Category => MepCatalog.KindOf(System) switch
    {
        MepKind.Duct => Category.Ducts,
        MepKind.Pipe => Category.Piping,
        _ => Category.Conduit,
    };

    [System.Text.Json.Serialization.JsonIgnore] public MepMaterial Spec => MepCatalog.Material(Material);
    [System.Text.Json.Serialization.JsonIgnore] public bool Rectangular => DuctWidth > 0 && DuctHeight > 0 && Spec.Kind == MepKind.Duct;

    /// <summary>Its outside half-size, feet: the radius, or half the larger side of a rectangular duct.</summary>
    public double Radius => Rectangular ? Math.Max(DuctWidth, DuctHeight) / 24 : MepCatalog.OutsideDiameter(Spec, Size) / 24;

    /// <summary>The path in the model.</summary>
    public List<Vec3> ModelPoints(Project p)
    {
        double z = p.LevelElevation(LevelId);
        return Points.Select(q => new Vec3(q.X, q.Y, q.Z + z)).ToList();
    }

    /// <summary>The fittings at its turns: the bend each takes, and whether the material makes one.</summary>
    public List<MepFitting> Fittings(Project p)
    {
        var pts = ModelPoints(p);
        var list = new List<MepFitting>();
        for (int i = 1; i + 1 < pts.Count; i++)
        {
            var d0 = (pts[i] - pts[i - 1]).Normalized(); var d1 = (pts[i + 1] - pts[i]).Normalized();
            double deg = Math.Acos(Math.Clamp(d0.Dot(d1), -1, 1)) * 180 / Math.PI;
            if (deg < 0.5) continue;
            // cable bends where it is pulled: no fitting to match
            if (Spec.Kind == MepKind.Cable) { list.Add(new MepFitting(Id, i, "cable bend", deg, pts[i], Size, true)); continue; }
            var bend = MepCatalog.Bend(Spec, deg);
            list.Add(new MepFitting(Id, i, bend is { } b ? MepCatalog.BendName(Spec.Kind, b) : $"{deg:0.#}° (no such fitting)", deg, pts[i], Size, bend != null));
        }
        return list;
    }

    public override ElementGeometry Generate(RegenContext ctx)
    {
        var g = new ElementGeometry();
        var pts = ModelPoints(ctx.Project);
        if (pts.Count < 2) { g.Warnings.Add("a run needs two points"); return g; }
        var spec = Spec;
        string mat = spec.Name == "PEX" || spec.Kind == MepKind.Cable ? $"MEP - {System}" : spec.RenderMaterial;
        var mb = g.For(mat);
        double r = Radius, d = 2 * r;
        bool rect = Rectangular;
        double w = DuctWidth / 12, h = DuctHeight / 12;
        // the bend radius: a long sweep for pipe, 1.5 x for duct, conduit's bending radius
        double bendR = spec.Kind switch { MepKind.Duct => Math.Max(d, 0.5) * 1.0, MepKind.Conduit => Math.Max(6 * d, 0.33), MepKind.Cable => 0.15, _ => Math.Max(d * 1.5, 1.0 / 12) };
        // each corner pulls back by the bend's tangent length
        var trims = new double[pts.Count];
        var fittings = Fittings(ctx.Project);
        foreach (var f in fittings)
        {
            double th = f.Degrees * Math.PI / 180;
            trims[f.Vertex] = Math.Min(bendR * Math.Tan(th / 2), Math.Min(pts[f.Vertex].DistanceTo(pts[f.Vertex - 1]), pts[f.Vertex].DistanceTo(pts[f.Vertex + 1])) * 0.45);
            if (!f.Standard) g.Warnings.Add($"turn {f.Vertex} is {f.Degrees:0.#}°: {spec.Name} fittings bend {string.Join(", ", spec.Bends.Select(b => b.ToString("0.##", CultureInfo.InvariantCulture) + "°"))}");
        }
        var path = new List<Vec3> { pts[0] };
        for (int i = 1; i < pts.Count; i++)
        {
            var a = pts[i - 1]; var b = pts[i];
            var dir = (b - a).Normalized();
            var segA = a + dir * trims[i - 1];
            var segB = b - dir * trims[i];
            if (i > 1) path.Add(segA);
            if (i + 1 < pts.Count && trims[i] > 1e-6)
            {
                path.Add(segB);
                // the bend: an arc between the two tangent points
                var dn = (pts[i + 1] - b).Normalized();
                var cTo = b + dn * trims[i];
                var bis = ((-dir) + dn).Normalized();
                double half = Math.Acos(Math.Clamp((-dir).Dot(dn), -1, 1)) / 2;
                double rr = trims[i] / Math.Max(Math.Tan(Math.PI / 2 - half), 1e-6);
                var centre = b + bis * (trims[i] / Math.Max(Math.Cos(Math.PI / 2 - half), 1e-6) * 1);
                centre = b + bis * Math.Sqrt(trims[i] * trims[i] + rr * rr);
                var u0 = (segB - centre).Normalized(); var u1 = (cTo - centre).Normalized();
                double ang = Math.Acos(Math.Clamp(u0.Dot(u1), -1, 1));
                int steps = Math.Max(3, (int)(ang / (Math.PI / 16)));
                for (int k = 1; k < steps; k++)
                {
                    double t = (double)k / steps;
                    var v = Slerp(u0, u1, t) * rr;
                    path.Add(centre + v);
                }
            }
            else if (i + 1 < pts.Count) path.Add(b);
        }
        path.Add(pts[^1]);
        var profile = rect ? new List<Vec2> { new(-w / 2, -h / 2), new(w / 2, -h / 2), new(w / 2, h / 2), new(-w / 2, h / 2) }
                           : Enumerable.Range(0, 16).Select(k => new Vec2(Math.Cos(k * Math.PI / 8), Math.Sin(k * Math.PI / 8)) * r).ToList();
        Sweep(mb, path, profile);
        // socket hubs at each fitting's ends, and couplings every stock length on straight runs
        if (spec.Hubs && !rect)
        {
            var hub = g.For(spec.Name.StartsWith("PEX") ? "Brass" : mat);
            double hr = r * (spec.Name.StartsWith("Cast") ? 1.25 : 1.15), hl = Math.Max(d * 0.6, 0.6 / 12);
            foreach (var f in fittings)
            {
                var a = pts[f.Vertex - 1]; var b = pts[f.Vertex]; var c = pts[f.Vertex + 1];
                Ring(hub, b - (b - a).Normalized() * (trims[f.Vertex] + hl / 2), (b - a).Normalized(), hr, hl);
                Ring(hub, b + (c - b).Normalized() * (trims[f.Vertex] + hl / 2), (c - b).Normalized(), hr, hl);
            }
            for (int i = 1; i < pts.Count; i++)
            {
                var a = pts[i - 1]; var b = pts[i];
                double len = a.DistanceTo(b);
                for (double s = spec.StockLength; s < len - 1; s += spec.StockLength)
                    Ring(hub, a + (b - a).Normalized() * s, (b - a).Normalized(), hr, hl);
            }
        }
        // plan: the centre line in the system's colour, ducts as their two sides
        var plan = pts.Select(q => q.XY).ToList();
        if (spec.Kind == MepKind.Duct)
        {
            double half = rect ? w / 2 : r;
            for (int i = 1; i < plan.Count; i++)
            {
                var dv = (plan[i] - plan[i - 1]);
                if (dv.Length < 1e-6) continue;
                var n = dv.Normalized().Perp * half;
                g.Plan.Add(new PlanCurve(new[] { plan[i - 1] + n, plan[i] + n }, false, PlanStyle.Projection));
                g.Plan.Add(new PlanCurve(new[] { plan[i - 1] - n, plan[i] - n }, false, PlanStyle.Projection));
            }
        }
        else g.Plan.Add(new PlanCurve(plan, false, System is MepSystem.Sanitary or MepSystem.Vent ? PlanStyle.Projection : PlanStyle.Hidden));
        double total = 0;
        for (int i = 1; i < pts.Count; i++) total += pts[i].DistanceTo(pts[i - 1]);
        g.Quantities["Length"] = total;
        g.Quantities["Fittings"] = fittings.Count;
        if (Slope > 0)
        {
            // a gravity run must fall the way it flows
            for (int i = 1; i < pts.Count; i++)
            {
                double run = pts[i].XY.DistanceTo(pts[i - 1].XY), fall = pts[i - 1].Z - pts[i].Z;
                if (run > 1 && fall < run * Slope / 12 - 1e-4 && Math.Abs(pts[i].Z - pts[i - 1].Z) < run) g.Warnings.Add($"length {i} falls {fall * 12:0.##}\" over {run:0.#}': needs {Slope:0.##}\" per foot");
            }
        }
        return g;
    }

    private static Vec3 Slerp(Vec3 a, Vec3 b, double t)
    {
        double om = Math.Acos(Math.Clamp(a.Dot(b), -1, 1));
        if (om < 1e-6) return a;
        return (a * Math.Sin((1 - t) * om) + b * Math.Sin(t * om)) / Math.Sin(om);
    }

    /// <summary>A profile swept along a path, its frame carried along without twisting.</summary>
    internal static void Sweep(MeshBuilder mb, List<Vec3> path, List<Vec2> profile)
    {
        var clean = new List<Vec3>();
        foreach (var q in path) if (clean.Count == 0 || clean[^1].DistanceTo(q) > 1e-5) clean.Add(q);
        if (clean.Count < 2) return;
        var t0 = (clean[1] - clean[0]).Normalized();
        var up = Math.Abs(t0.Z) < 0.9 ? new Vec3(0, 0, 1) : new Vec3(1, 0, 0);
        var u = t0.Cross(up).Normalized(); var v = u.Cross(t0).Normalized();
        var rings = new List<List<Vec3>>();
        for (int i = 0; i < clean.Count; i++)
        {
            Vec3 t = i == 0 ? t0 : i == clean.Count - 1 ? (clean[i] - clean[i - 1]).Normalized() : ((clean[i] - clean[i - 1]).Normalized() + (clean[i + 1] - clean[i]).Normalized()).Normalized();
            // carry u, v on: take out their part along the new tangent
            u = (u - t * u.Dot(t)).Normalized(); v = t.Cross(u).Normalized();
            var c = clean[i];
            rings.Add(profile.Select(p => c + u * p.X + v * p.Y).ToList());
        }
        int n = profile.Count;
        for (int i = 1; i < rings.Count; i++)
            for (int k = 0; k < n; k++)
                mb.AddQuad(rings[i - 1][k], rings[i - 1][(k + 1) % n], rings[i][(k + 1) % n], rings[i][k]);
        mb.AddFace(rings[0].AsEnumerable().Reverse().ToList());
        mb.AddFace(rings[^1]);
    }

    /// <summary>A short ring round a pipe: a fitting's hub or a coupling.</summary>
    internal static void Ring(MeshBuilder mb, Vec3 at, Vec3 dir, double r, double length)
    {
        var prof = Enumerable.Range(0, 16).Select(k => new Vec2(Math.Cos(k * Math.PI / 8), Math.Sin(k * Math.PI / 8)) * r).ToList();
        Sweep(mb, new List<Vec3> { at - dir * (length / 2), at + dir * (length / 2) }, prof);
    }
}
