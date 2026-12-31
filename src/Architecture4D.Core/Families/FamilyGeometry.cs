using System.Collections.Concurrent;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;
using Architecture4D.Core.Parameters;

namespace Architecture4D.Core.Families;

/// <summary>Builds a family's solids, plan symbol and light from its resolved parameters.</summary>
public static class FamilyGeometry
{
    private static readonly ConcurrentDictionary<string, Formula> Cache = new();

    public static Formula F(string text) => Cache.GetOrAdd(text, Formula.Parse);

    private static Func<string, object?> Lookup(ResolvedParameters p, int index) =>
        n => n.Equals("i", StringComparison.OrdinalIgnoreCase) ? index : p.Get(n);

    public static double Num(string? expr, ResolvedParameters p, int index = 0, double fallback = 0) =>
        string.IsNullOrWhiteSpace(expr) ? fallback : F(expr).EvaluateNumber(Lookup(p, index));

    public static bool Bool(string? expr, ResolvedParameters p, int index = 0) =>
        string.IsNullOrWhiteSpace(expr) || Formula.ToBool(F(expr).Evaluate(Lookup(p, index)));

    /// <summary>
    /// Generates the family in its local frame and maps it through <paramref name="placement"/>.
    /// Problems with single parts are reported as warnings and the rest of the family still builds.
    /// </summary>
    public static void Build(FamilyDefinition fam, ResolvedParameters p, Mat4 placement, ElementGeometry g, Guid elementId)
    {
        if (fam.Assembly != null)
        {
            Openings.OpeningGenerator.Build(fam, p, placement, g);
            if (fam.Parts.Count == 0 && fam.Plan.Count == 0) return;
        }
        foreach (var part in fam.Parts)
        {
            int count;
            try { count = Math.Clamp((int)Math.Round(Num(part.Repeat, p, 0, 1)), 0, 500); }
            catch (FormulaException e) { g.Warnings.Add($"{fam.Name} / {part.Name}: {e.Message}"); continue; }
            for (int i = 0; i < count; i++)
            {
                try { BuildPart(fam, part, p, i, placement, g); }
                catch (FormulaException e) { g.Warnings.Add($"{fam.Name} / {part.Name}: {e.Message}"); break; }
            }
        }

        try { BuildPlan(fam, p, placement, g); }
        catch (FormulaException e) { g.Warnings.Add($"{fam.Name} plan symbol: {e.Message}"); }

        if (fam.Light is { } l)
        {
            try
            {
                var pos = placement.TransformPoint(new Vec3(Num(l.X, p), Num(l.Y, p), Num(l.Z, p)));
                var dir = new Vec3(0, 0, -1);
                if (!string.IsNullOrWhiteSpace(l.Direction))
                {
                    var c = l.Direction.Split(',').Select(s => double.Parse(s, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                    if (c.Length == 3) dir = new Vec3(c[0], c[1], c[2]).Normalized();
                }
                dir = placement.TransformDirection(dir).Normalized();
                var shape = Enum.TryParse<LightShape>(l.Shape, true, out var sh) ? sh : LightShape.Spot;
                g.Lights.Add(new LightEmitter(elementId, pos, dir, Num(l.Lumens, p), Num(l.Cct, p, 0, 3000),
                    Num(l.BeamAngle, p, 0, 120), shape, Num(l.Width, p), Num(l.Length, p)));
            }
            catch (Exception e) when (e is FormulaException or FormatException)
            {
                g.Warnings.Add($"{fam.Name} light: {e.Message}");
            }
        }
    }

    private static void BuildPart(FamilyDefinition fam, FamilyPart part, ResolvedParameters p, int i, Mat4 placement, ElementGeometry g)
    {
        if (!Bool(part.Visible, p, i)) return;
        var origin = new Vec3(Num(part.X, p, i) + i * Num(part.Dx, p, i), Num(part.Y, p, i) + i * Num(part.Dy, p, i),
                              Num(part.Z, p, i) + i * Num(part.Dz, p, i));
        const double Deg = Math.PI / 180;
        var local = Mat4.Translation(origin)
                    * Mat4.RotationX(Num(part.RotX, p, i) * Deg)
                    * Mat4.RotationY(Num(part.RotY, p, i) * Deg)
                    * Mat4.RotationZ(Num(part.RotZ, p, i) * Deg);
        var m = placement * local;
        string material = part.Material.StartsWith('=') ? p.Text(part.Material[1..], "Default") : part.Material;
        var b = g.For(material);

        switch (part.Shape.ToLowerInvariant())
        {
            case "box":
            {
                double sx = Num(part.Sx, p, i), sy = Num(part.Sy, p, i), sz = Num(part.Sz, p, i);
                if (sx <= 1e-6 || sy <= 1e-6 || sz <= 1e-6) return; // a part sized to nothing is simply absent
                b.AddBox(Vec3.Zero, new Vec3(sx, sy, sz), m);
                if (part.Cut)
                {
                    var dims = new[] { sx, sy, sz }.OrderByDescending(d => d).ToArray();
                    g.CutList.Add(new CutPart(part.Name, material, dims[0], dims[1], dims[2]));
                }
                break;
            }
            case "cylinder":
            {
                double r = Num(part.Radius, p, i), h = Num(part.Height ?? part.Sz, p, i);
                if (r <= 1e-6 || h <= 1e-6) return;
                var axis = part.Axis.ToLowerInvariant() switch
                {
                    "x" => Mat4.RotationY(Math.PI / 2),
                    "y" => Mat4.RotationX(-Math.PI / 2),
                    _ => Mat4.Identity,
                };
                b.AddCylinder(Vec3.Zero, r, h, 20, m * axis);
                break;
            }
            case "sphere":
            {
                double r = Num(part.Radius, p, i);
                if (r <= 1e-6) return;
                b.AddSphere(Vec3.Zero, r, 16, m);
                break;
            }
            case "extrusion":
            {
                if (part.Profile is not { Count: >= 3 }) throw new FormulaException("an extrusion needs at least 3 profile points");
                var pts = part.Profile.Select(xy => new Vec2(Num(xy[0], p, i), Num(xy[1], p, i))).ToList();
                double h = Num(part.Sz ?? part.Height, p, i);
                b.AddExtrusion(pts, 0, h, m);
                break;
            }
            default:
                throw new FormulaException($"unknown shape '{part.Shape}'");
        }
    }

    private static void BuildPlan(FamilyDefinition fam, ResolvedParameters p, Mat4 placement, ElementGeometry g)
    {
        Vec2 T(double x, double y) => placement.TransformPoint(new Vec3(x, y, 0)).XY;
        if (fam.Plan.Count == 0)
        {
            // footprint of each visible box part
            foreach (var part in fam.Parts.Where(pt => pt.Shape == "box" || pt.Shape == "cylinder"))
            {
                int count = Math.Clamp((int)Math.Round(Num(part.Repeat, p, 0, 1)), 0, 500);
                for (int i = 0; i < count; i++)
                {
                    if (!Bool(part.Visible, p, i)) continue;
                    double x = Num(part.X, p, i) + i * Num(part.Dx, p, i), y = Num(part.Y, p, i) + i * Num(part.Dy, p, i);
                    if (part.Shape == "cylinder")
                    {
                        double r = Num(part.Radius, p, i);
                        g.Plan.Add(new PlanCurve(Circle(T, x, y, r), true, PlanStyle.Projection));
                        continue;
                    }
                    double sx = Num(part.Sx, p, i), sy = Num(part.Sy, p, i);
                    double rz = Num(part.RotZ, p, i) * Math.PI / 180;
                    var c = new[] { new Vec2(0, 0), new Vec2(sx, 0), new Vec2(sx, sy), new Vec2(0, sy) }
                        .Select(q => new Vec2(x + q.X * Math.Cos(rz) - q.Y * Math.Sin(rz), y + q.X * Math.Sin(rz) + q.Y * Math.Cos(rz)))
                        .Select(q => T(q.X, q.Y)).ToList();
                    g.Plan.Add(new PlanCurve(c, true, PlanStyle.Projection));
                }
            }
            return;
        }
        foreach (var s in fam.Plan)
        {
            if (!Bool(s.Visible, p)) continue;
            var style = Enum.TryParse<PlanStyle>(s.Style, true, out var st) ? st : PlanStyle.Symbol;
            switch (s.Type.ToLowerInvariant())
            {
                case "line":
                    g.Plan.Add(new PlanCurve(new[] { T(Num(s.X1, p), Num(s.Y1, p)), T(Num(s.X2, p), Num(s.Y2, p)) }, false, style));
                    break;
                case "rect":
                {
                    double x = Num(s.X, p), y = Num(s.Y, p), sx = Num(s.Sx, p), sy = Num(s.Sy, p);
                    g.Plan.Add(new PlanCurve(new[] { T(x, y), T(x + sx, y), T(x + sx, y + sy), T(x, y + sy) }, true, style));
                    break;
                }
                case "arc":
                {
                    double cx = Num(s.X, p), cy = Num(s.Y, p), r = Num(s.R, p);
                    double a0 = Num(s.Start, p) * Math.PI / 180, sw = Num(s.Sweep, p, 0, 90) * Math.PI / 180;
                    int n = Math.Max(4, (int)(Math.Abs(sw) / (Math.PI / 24)));
                    var pts = Enumerable.Range(0, n + 1).Select(k => T(cx + r * Math.Cos(a0 + sw * k / n), cy + r * Math.Sin(a0 + sw * k / n))).ToList();
                    g.Plan.Add(new PlanCurve(pts, false, style));
                    break;
                }
                case "circle":
                    g.Plan.Add(new PlanCurve(Circle(T, Num(s.X, p), Num(s.Y, p), Num(s.R, p)), true, style));
                    break;
            }
        }
    }

    private static List<Vec2> Circle(Func<double, double, Vec2> T, double x, double y, double r) =>
        Enumerable.Range(0, 24).Select(k => T(x + r * Math.Cos(k * Math.PI / 12), y + r * Math.Sin(k * Math.PI / 12))).ToList();
}
