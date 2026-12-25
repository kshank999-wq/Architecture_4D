using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Landscape;

/// <summary>
/// A plant (PLANT): a species from the library at a point, at its own height and spread. Drawn in
/// 3D as a light stand-in of the right form and colour, and in plan with the canopy symbol a
/// landscape drawing uses; a photoreal render swaps in the species' photoscanned model.
/// </summary>
public sealed class Plant : Element
{
    public string Species { get; set; } = "small-tree";
    public Vec2 Location { get; set; }
    public double Height { get; set; } = 18;
    public double Spread { get; set; } = 16;
    /// <summary>Degrees, so a row of the same plant doesn't look stamped.</summary>
    public double Rotation { get; set; }
    /// <summary>Varies the stand-in's shape between plants of the same species.</summary>
    public int Seed { get; set; } = 1;
    /// <summary>Nursery size for the schedule: 15 gal, 24" box, 1 gal.</summary>
    public string? Size { get; set; }

    public override Category Category => Category.Planting;
    public override IEnumerable<Guid> DependsOn(Project p) => SiteSurface.Inputs(p);

    public override ElementGeometry Generate(RegenContext ctx)
    {
        var g = new ElementGeometry();
        var sp = PlantLibrary.Find(Species);
        if (sp == null) { g.Warnings.Add($"'{Species}' is not in the plant library"); sp = PlantLibrary.All[0]; }
        double z0 = SiteSurface.GroundAt(ctx.Project, LevelId, Location);
        double h = Math.Max(0.1, Height), r = Math.Max(0.1, Spread) / 2;
        PlantGeometry.Build(g, sp, new Vec3(Location.X, Location.Y, z0), h, r, Rotation * Math.PI / 180, Seed);
        PlantGeometry.Plan(g, sp, Location, r, Seed);
        g.Quantities["Count"] = 1;
        g.Quantities["Height"] = h;
        g.Quantities["Spread"] = 2 * r;
        return g;
    }
}

/// <summary>The 3D stand-ins and plan symbols for each plant form.</summary>
public static class PlantGeometry
{
    public static void Build(ElementGeometry g, PlantSpecies sp, Vec3 at, double h, double r, double rot, int seed)
    {
        var rnd = new Random(seed * 7919 + sp.Id.GetHashCode() % 1000);
        var bark = g.For("Bark");
        var leaf = g.For(sp.Foliage);
        double J(double amount) => (rnd.NextDouble() * 2 - 1) * amount;
        Mat4 Turn() => Mat4.Translation(at) * Mat4.RotationZ(rot) * Mat4.Translation(new Vec3(-at.X, -at.Y, -at.Z));
        switch (sp.Form)
        {
            case PlantForm.ShadeTree:
            case PlantForm.FloweringTree:
            {
                double trunkH = h * 0.38, tr = Math.Max(0.15, h * 0.022);
                bark.AddCylinder(at, tr, trunkH + h * 0.1, 10);
                var c = new Vec3(at.X, at.Y, at.Z + h * 0.64);
                int blobs = 9;
                for (int i = 0; i < blobs; i++)
                {
                    double a = 2 * Math.PI * i / blobs + J(0.3), d = r * (0.35 + 0.35 * rnd.NextDouble());
                    var p = new Vec3(c.X + d * Math.Cos(a), c.Y + d * Math.Sin(a), c.Z + J(h * 0.12));
                    double br = r * (0.45 + 0.15 * rnd.NextDouble());
                    leaf.AddSphere(p, 1, 12, Mat4.Translation(p) * Mat4.Scale(br, br, br * 0.8) * Mat4.Translation(new Vec3(-p.X, -p.Y, -p.Z)) * Mat4.Translation(p - p));
                }
                leaf.AddSphere(c, 1, 14, Mat4.Translation(c) * Mat4.Scale(r * 0.7, r * 0.7, h * 0.3) * Mat4.Translation(new Vec3(-c.X, -c.Y, -c.Z)));
                if (sp.Form == PlantForm.FloweringTree && sp.Flower.Length > 0)
                {
                    var fl = g.For(sp.Flower);
                    for (int i = 0; i < 14; i++)
                    {
                        double a = rnd.NextDouble() * 2 * Math.PI, d = r * (0.6 + 0.35 * rnd.NextDouble());
                        var p = new Vec3(c.X + d * Math.Cos(a), c.Y + d * Math.Sin(a), c.Z + J(h * 0.15) + h * 0.05);
                        fl.AddSphere(p, r * 0.16, 8);
                    }
                }
                break;
            }
            case PlantForm.Conifer:
            {
                bool column = r < h * 0.12;
                double tr = Math.Max(0.12, h * 0.018);
                bark.AddCylinder(at, tr, h * 0.25, 8);
                int tiers = column ? 1 : 5;
                for (int i = 0; i < tiers; i++)
                {
                    double t0 = column ? 0.05 : 0.15 + i * 0.15, top = column ? 1.0 : Math.Min(1, t0 + 0.38);
                    double rr = column ? r : r * (1 - i * 0.17);
                    Cone(leaf, new Vec3(at.X, at.Y, at.Z + h * t0), rr, h * (top - t0), column ? 14 : 12);
                }
                break;
            }
            case PlantForm.Palm:
            {
                double tr = Math.Max(0.4, h * 0.02);
                // a slightly leaning, tapering trunk in segments
                var top = new Vec3(at.X + J(h * 0.05), at.Y + J(h * 0.05), at.Z + h * 0.88);
                int segs = 6;
                for (int i = 0; i < segs; i++)
                {
                    var p0 = Lerp(at, top, (double)i / segs);
                    bark.AddCylinder(p0, tr * (1 - 0.25 * i / segs), h * 0.88 / segs + 0.05, 10);
                }
                int fronds = sp.Id == "fan-palm" ? 16 : 12;
                for (int i = 0; i < fronds; i++)
                {
                    double a = 2 * Math.PI * i / fronds + J(0.15), droop = 0.2 + 0.5 * rnd.NextDouble();
                    var dir = new Vec3(Math.Cos(a), Math.Sin(a), 0);
                    var tip = top + dir * r + new Vec3(0, 0, -droop * r * 0.8);
                    var mid = top + dir * (r * 0.55) + new Vec3(0, 0, r * 0.12);
                    var side = new Vec3(-dir.Y, dir.X, 0) * (r * (sp.Id == "fan-palm" ? 0.28 : 0.18));
                    leaf.AddFace(new[] { top, mid - side, tip, mid + side });
                    leaf.AddFace(new[] { top, mid + side, tip, mid - side });
                }
                break;
            }
            case PlantForm.Shrub:
            case PlantForm.Potted:
            {
                var b = at;
                double hh = h, rr = r;
                if (sp.Form == PlantForm.Potted)
                {
                    double potH = Math.Min(h * 0.35, 2.0), potR = Math.Min(r * 0.8, 1.2);
                    g.For("Terracotta").AddCylinder(at, potR, potH, 16);
                    b = new Vec3(at.X, at.Y, at.Z + potH);
                    hh = h - potH; rr = r;
                }
                int n = 6;
                for (int i = 0; i < n; i++)
                {
                    double a = 2 * Math.PI * i / n + J(0.4), d = rr * 0.4 * rnd.NextDouble();
                    var p = new Vec3(b.X + d * Math.Cos(a), b.Y + d * Math.Sin(a), b.Z + hh * (0.45 + J(0.1)));
                    double br = rr * (0.55 + 0.15 * rnd.NextDouble());
                    leaf.AddSphere(p, 1, 10, Mat4.Translation(p) * Mat4.Scale(br, br, hh * 0.55) * Mat4.Translation(new Vec3(-p.X, -p.Y, -p.Z)));
                }
                if (sp.Flower.Length > 0)
                {
                    var fl = g.For(sp.Flower);
                    for (int i = 0; i < 10; i++)
                    {
                        double a = rnd.NextDouble() * 2 * Math.PI, d = rr * 0.8;
                        fl.AddSphere(new Vec3(b.X + d * Math.Cos(a), b.Y + d * Math.Sin(a), b.Z + hh * (0.5 + 0.4 * rnd.NextDouble())), rr * 0.12, 6);
                    }
                }
                break;
            }
            case PlantForm.Hedge:
                leaf.AddBox(new Vec3(at.X - r, at.Y - r, at.Z), new Vec3(at.X + r, at.Y + r, at.Z + h), Turn());
                break;
            case PlantForm.Grass:
            {
                int blades = 36;
                for (int i = 0; i < blades; i++)
                {
                    double a = 2 * Math.PI * i / blades + J(0.2), lean = r * (0.5 + 0.5 * rnd.NextDouble());
                    var foot = new Vec3(at.X + Math.Cos(a) * r * 0.15, at.Y + Math.Sin(a) * r * 0.15, at.Z);
                    var tip = new Vec3(at.X + Math.Cos(a) * lean, at.Y + Math.Sin(a) * lean, at.Z + h * (0.75 + 0.25 * rnd.NextDouble()));
                    var w = new Vec3(-Math.Sin(a), Math.Cos(a), 0) * Math.Max(0.02, r * 0.06);
                    leaf.AddFace(new[] { foot - w, foot + w, tip });
                    leaf.AddFace(new[] { foot + w, foot - w, tip });
                }
                break;
            }
            case PlantForm.Groundcover:
            case PlantForm.Flower:
            {
                var c = new Vec3(at.X, at.Y, at.Z);
                leaf.AddSphere(c, 1, 12, Mat4.Translation(c) * Mat4.Scale(r, r, Math.Max(h, 0.15)) * Mat4.Translation(new Vec3(-c.X, -c.Y, -c.Z)));
                if (sp.Flower.Length > 0)
                {
                    var fl = g.For(sp.Flower);
                    for (int i = 0; i < 16; i++)
                    {
                        double a = rnd.NextDouble() * 2 * Math.PI, d = r * Math.Sqrt(rnd.NextDouble()) * 0.85;
                        double z = Math.Max(h, 0.15) * Math.Sqrt(Math.Max(0, 1 - d * d / (r * r)));
                        fl.AddSphere(new Vec3(at.X + d * Math.Cos(a), at.Y + d * Math.Sin(a), at.Z + z), Math.Max(0.05, r * 0.07), 6);
                    }
                }
                break;
            }
            case PlantForm.Succulent:
            {
                int leaves = 18;
                for (int i = 0; i < leaves; i++)
                {
                    double a = 2 * Math.PI * i / leaves + J(0.1), rise = 0.3 + 0.6 * (i % 3) / 2.0;
                    var dir = new Vec3(Math.Cos(a), Math.Sin(a), 0);
                    var tip = at + dir * (r * (1 - 0.35 * (i % 3) / 2.0)) + new Vec3(0, 0, h * rise);
                    var side = new Vec3(-dir.Y, dir.X, 0) * (r * 0.12);
                    var b0 = at + new Vec3(0, 0, h * 0.08);
                    leaf.AddFace(new[] { b0 - side, b0 + side, tip });
                    leaf.AddFace(new[] { b0 + side, b0 - side, tip });
                }
                break;
            }
            case PlantForm.Boulder:
            {
                // a lumpy rock: a sphere pushed in and out, flattened at the base
                var m = new MeshBuilder();
                var c = new Vec3(at.X, at.Y, at.Z + h * 0.35);
                m.AddSphere(c, 1, 14);
                var stone = g.For(sp.Foliage).Mesh;
                int start = stone.Positions.Count;
                foreach (var p in m.Mesh.Positions)
                {
                    double k = 0.8 + 0.35 * Noise(p.X * 3.1 + seed, p.Y * 2.7, p.Z * 3.7);
                    var q = new Vec3(c.X + (p.X - c.X) * r * k, c.Y + (p.Y - c.Y) * r * k * 0.85, Math.Max(at.Z, c.Z + (p.Z - c.Z) * h * 0.65 * k));
                    stone.Positions.Add(q);
                }
                stone.Normals.AddRange(m.Mesh.Normals);
                stone.Uvs.AddRange(m.Mesh.Uvs.Count == m.Mesh.Positions.Count ? m.Mesh.Uvs : m.Mesh.Positions.Select(p => new Vec2(p.X, p.Y)).ToList());
                stone.Indices.AddRange(m.Mesh.Indices.Select(i => i + start));
                break;
            }
        }
    }

    /// <summary>The plan symbol: a canopy circle (with radiating branches for a tree, a ragged edge for a conifer, spokes for a grass), and the trunk.</summary>
    public static void Plan(ElementGeometry g, PlantSpecies sp, Vec2 at, double r, int seed)
    {
        var rnd = new Random(seed);
        List<Vec2> Circle(double rr, int n, double wobble = 0) =>
            Enumerable.Range(0, n).Select(i =>
            {
                double a = 2 * Math.PI * i / n, k = 1 + (wobble > 0 ? (rnd.NextDouble() * 2 - 1) * wobble : 0);
                return new Vec2(at.X + rr * k * Math.Cos(a), at.Y + rr * k * Math.Sin(a));
            }).ToList();
        switch (sp.Form)
        {
            case PlantForm.ShadeTree:
            case PlantForm.FloweringTree:
                g.Plan.Add(new PlanCurve(Circle(r, 36, 0.06), true, PlanStyle.Symbol));
                for (int i = 0; i < 6; i++)
                {
                    double a = 2 * Math.PI * i / 6 + 0.3;
                    g.Plan.Add(new PlanCurve(new[] { at, new Vec2(at.X + r * 0.75 * Math.Cos(a), at.Y + r * 0.75 * Math.Sin(a)) }, false, PlanStyle.Symbol));
                }
                g.Plan.Add(new PlanCurve(Circle(Math.Max(0.25, r * 0.06), 10), true, PlanStyle.Symbol));
                break;
            case PlantForm.Conifer:
            {
                var star = new List<Vec2>();
                int n = 24;
                for (int i = 0; i < n; i++)
                {
                    double a = 2 * Math.PI * i / n, rr = i % 2 == 0 ? r : r * 0.78;
                    star.Add(new Vec2(at.X + rr * Math.Cos(a), at.Y + rr * Math.Sin(a)));
                }
                g.Plan.Add(new PlanCurve(star, true, PlanStyle.Symbol));
                g.Plan.Add(new PlanCurve(Circle(Math.Max(0.2, r * 0.08), 8), true, PlanStyle.Symbol));
                break;
            }
            case PlantForm.Palm:
                for (int i = 0; i < 10; i++)
                {
                    double a = 2 * Math.PI * i / 10;
                    var tip = new Vec2(at.X + r * Math.Cos(a), at.Y + r * Math.Sin(a));
                    g.Plan.Add(new PlanCurve(new[] { at, tip }, false, PlanStyle.Symbol));
                }
                g.Plan.Add(new PlanCurve(Circle(Math.Max(0.4, r * 0.08), 10), true, PlanStyle.Symbol));
                break;
            case PlantForm.Grass:
                for (int i = 0; i < 12; i++)
                {
                    double a = 2 * Math.PI * i / 12 + rnd.NextDouble() * 0.2;
                    g.Plan.Add(new PlanCurve(new[] { at, new Vec2(at.X + r * Math.Cos(a), at.Y + r * Math.Sin(a)) }, false, PlanStyle.Symbol));
                }
                break;
            case PlantForm.Hedge:
                g.Plan.Add(new PlanCurve(new[] { new Vec2(at.X - r, at.Y - r), new Vec2(at.X + r, at.Y - r), new Vec2(at.X + r, at.Y + r), new Vec2(at.X - r, at.Y + r) }, true, PlanStyle.Symbol));
                break;
            case PlantForm.Boulder:
                g.Plan.Add(new PlanCurve(Circle(r, 9, 0.2), true, PlanStyle.Projection));
                break;
            default:
                g.Plan.Add(new PlanCurve(Circle(r, 20, 0.12), true, PlanStyle.Symbol));
                g.Plan.Add(new PlanCurve(Circle(r * 0.5, 12, 0.1), true, PlanStyle.Symbol));
                break;
        }
    }

    private static void Cone(MeshBuilder m, Vec3 b, double r, double h, int seg)
    {
        var apex = new Vec3(b.X, b.Y, b.Z + h);
        for (int i = 0; i < seg; i++)
        {
            double a0 = 2 * Math.PI * i / seg, a1 = 2 * Math.PI * (i + 1) / seg;
            var p0 = new Vec3(b.X + r * Math.Cos(a0), b.Y + r * Math.Sin(a0), b.Z);
            var p1 = new Vec3(b.X + r * Math.Cos(a1), b.Y + r * Math.Sin(a1), b.Z);
            m.AddFace(new[] { p0, p1, apex });
            m.AddFace(new[] { p1, p0, b });
        }
    }

    private static Vec3 Lerp(Vec3 a, Vec3 b, double t) => a + (b - a) * t;

    private static double Noise(double x, double y, double z) =>
        Math.Sin(x * 1.7 + Math.Cos(y * 2.3)) * 0.5 + Math.Sin(y * 1.3 + Math.Cos(z * 1.9)) * 0.3 + Math.Sin(z * 2.1 + x) * 0.2;
}
