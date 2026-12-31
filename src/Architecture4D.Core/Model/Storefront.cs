using System.Text.Json.Serialization;
using Architecture4D.Core.Geometry;

namespace Architecture4D.Core.Model;

/// <summary>A door in a storefront: where its bay is centred, its opening (between the mullions), single or pair.</summary>
public sealed class StorefrontDoor
{
    /// <summary>Centre of the door bay, feet from the storefront's left edge (seen from outside).</summary>
    public double Center { get; set; }
    /// <summary>Opening width between the mullion faces: 3'-0" single, 6'-0" pair.</summary>
    public double Width { get; set; } = 3;
    public double Height { get; set; } = 7;
    public bool Pair { get; set; }
    /// <summary>Hinges on the right (seen from outside) for a single door.</summary>
    public bool HingeRight { get; set; }
    public bool SwingIn { get; set; }
    /// <summary>Medium stile 3-1/2" by default; 2-1/8" narrow, 5" wide.</summary>
    public double StileWidth { get; set; } = 3.5 / 12;
    public double BottomRail { get; set; } = 6.5 / 12;

    public StorefrontDoor Clone() => (StorefrontDoor)MemberwiseClone();
}

/// <summary>One bay of a storefront grid: between two mullion centres, and the door in it, if any.</summary>
public sealed record StorefrontBay(double U0, double U1, StorefrontDoor? Door)
{
    public double Width => U1 - U0;
}

/// <summary>A framing system's sizes: the face (sightline) and depth of its members, inches.</summary>
public sealed record StorefrontSystem(string Name, double FaceInches, double DepthInches)
{
    public static readonly StorefrontSystem[] All =
    {
        new("Storefront 2\" × 4-1/2\" center glazed", 2, 4.5),
        new("Storefront 2\" × 6\" thermal", 2, 6),
        new("Storefront 1-3/4\" × 4-1/2\"", 1.75, 4.5),
        new("Curtain wall 2-1/2\" × 7-1/2\"", 2.5, 7.5),
    };
}

/// <summary>
/// An aluminum storefront or curtain wall (STOREFRONT): a frame of jambs, head and sill, vertical
/// mullions dividing it into bays and horizontal mullions (transom lines), glass in every opening,
/// and doors. A door takes a bay of its own width; the stretches of glass either side are divided
/// again into equal bays no wider than <see cref="MaxBayWidth"/>, so dropping in or moving a door
/// re-lays the whole elevation. Placed in a wall it cuts its own opening; on its own it runs along
/// its line like a wall.
/// </summary>
public sealed class Storefront : Element
{
    /// <summary>The wall it is set into; null for a freestanding storefront along <see cref="Start"/>–<see cref="End"/>.</summary>
    public Guid? HostId { get; set; }
    /// <summary>Centre of the storefront along its host wall, feet from the wall's start.</summary>
    public double OffsetAlongHost { get; set; }
    public Vec2 Start { get; set; }
    public Vec2 End { get; set; }
    /// <summary>Width when hosted (a freestanding one is as long as its line).</summary>
    public double Width { get; set; } = 16;
    public double Height { get; set; } = 10;
    /// <summary>Bottom of the frame above the level (or above the host wall's base).</summary>
    public double SillHeight { get; set; }
    public double MaxBayWidth { get; set; } = 5;
    public double FaceWidth { get; set; } = 2.0 / 12;
    public double Depth { get; set; } = 4.5 / 12;
    public string System { get; set; } = StorefrontSystem.All[0].Name;
    /// <summary>Heights of horizontal mullions above the sill, across every glass bay.</summary>
    public List<double> Horizontals { get; set; } = new();
    /// <summary>Run a horizontal at the door head across the glass bays too, so the transom line is continuous.</summary>
    public bool AlignTransom { get; set; } = true;
    public List<StorefrontDoor> Doors { get; set; } = new();
    public string FrameMaterial { get; set; } = "Aluminum - Clear";
    public string GlassMaterial { get; set; } = "Glass";

    public override Category Category => Category.Storefronts;

    public override IEnumerable<Guid> DependsOn(Project p) => HostId is { } h ? new[] { h } : Array.Empty<Guid>();

    /// <summary>Its line (left to right as seen from outside) and its base, from the host wall or its own ends.</summary>
    public (Vec2 a, Vec2 b, double z0, Vec2 outward)? Placement(Project p)
    {
        if (HostId is { } hid)
        {
            if (p.Find<Wall>(hid) is not { } w) return null;
            var dir = w.Direction; var n = w.ExteriorNormal;
            var c = w.Start + dir * OffsetAlongHost + n * w.CenterOffset(p);
            // seen from outside (the exterior normal toward the viewer) left is along -dir... keep the wall's direction
            return (c - dir * (Width / 2), c + dir * (Width / 2), w.BaseElevation(p) + SillHeight, n);
        }
        var d = End - Start;
        if (d.Length < 1e-6) return null;
        return (Start, End, p.LevelElevation(LevelId) + SillHeight, d.Normalized().Perp);
    }

    /// <summary>The width it is laid out to: its host width, or the length of its line.</summary>
    public double ActualWidth(Project p) => HostId != null ? Width : Start.DistanceTo(End);

    /// <summary>
    /// The bays across a width: each door in a bay of its own (its opening plus a mullion each side),
    /// the glass between divided into the fewest equal bays no wider than the maximum. Doors that
    /// overlap, run past the ends or don't fit are reported and left out.
    /// </summary>
    public static List<StorefrontBay> Layout(double width, double face, double maxBay, IReadOnlyList<StorefrontDoor> doors, List<string>? warnings = null)
    {
        var bays = new List<StorefrontBay>();
        double left = face / 2, right = width - face / 2;   // outer mullion centres
        if (right - left < face) { warnings?.Add("the storefront is too narrow to frame"); return bays; }
        var placed = new List<(double a, double b, StorefrontDoor d)>();
        foreach (var d in doors.OrderBy(d => d.Center))
        {
            double a = d.Center - d.Width / 2 - face / 2, b = d.Center + d.Width / 2 + face / 2;
            if (a < left - 1e-6 || b > right + 1e-6) { warnings?.Add($"a door at {d.Center:0.##}' runs past the end of the storefront"); continue; }
            if (placed.Any(x => a < x.b - 1e-6 && x.a < b - 1e-6)) { warnings?.Add($"a door at {d.Center:0.##}' overlaps another door"); continue; }
            placed.Add((a, b, d));
        }
        double at = left;
        void Glass(double from, double to)
        {
            double len = to - from;
            if (len < face * 1.5) { if (len > 1e-6 && bays.Count > 0) bays[^1] = bays[^1] with { U1 = to }; return; }
            int n = Math.Max(1, (int)Math.Ceiling(len / Math.Max(maxBay, 0.5) - 1e-9));
            for (int i = 0; i < n; i++) bays.Add(new StorefrontBay(from + len * i / n, from + len * (i + 1) / n, null));
        }
        foreach (var (a, b, d) in placed)
        {
            Glass(at, a);
            bays.Add(new StorefrontBay(a, b, d));
            at = b;
        }
        Glass(at, right);
        return bays;
    }

    /// <summary>The horizontal mullions across a glass bay: the transom line at the door head when aligned, and the set ones.</summary>
    public List<double> GlassHorizontals(IReadOnlyList<StorefrontBay> bays)
    {
        var hs = Horizontals.Where(h => h > FaceWidth && h < Height - FaceWidth).ToList();
        if (AlignTransom) foreach (var d in bays.Where(b => b.Door != null).Select(b => b.Door!)) hs.Add(d.Height + FaceWidth / 2);
        return hs.Distinct().Where(h => h > FaceWidth * 1.5 && h < Height - FaceWidth * 1.5).OrderBy(h => h).ToList();
    }

    public override ElementGeometry Generate(RegenContext ctx)
    {
        var p = ctx.Project;
        var g = new ElementGeometry();
        if (Placement(p) is not { } pl) { g.Warnings.Add(HostId != null ? "its host wall is gone" : "the storefront has no length"); return g; }
        double W = ActualWidth(p), H = Height, f = FaceWidth, dep = Depth;
        if (W < 2 * f || H < 2 * f) { g.Warnings.Add("the storefront is too small to frame"); return g; }
        var bays = Layout(W, f, MaxBayWidth, Doors, g.Warnings);
        var dir = (pl.b - pl.a).Normalized();
        var n = pl.outward;
        double z0 = pl.z0;
        Vec2 At(double u, double y) => pl.a + dir * u + n * y;
        List<Vec2> Quad(double u0, double u1, double y0, double y1) => new() { At(u0, y0), At(u1, y0), At(u1, y1), At(u0, y1) };
        var frame = g.For(FrameMaterial);
        var glass = g.For(GlassMaterial);
        var hardware = g.For("Stainless Steel");
        double glassT = 1.0 / 12;
        double mullionLf = 0, glassArea = 0;
        void Member(double u0, double u1, double zA, double zB) { if (u1 - u0 > 1e-6 && zB - zA > 1e-6) { frame.AddExtrusion(Quad(u0, u1, -dep / 2, dep / 2), z0 + zA, z0 + zB); mullionLf += Math.Max(u1 - u0, zB - zA); } }
        void Pane(double u0, double u1, double zA, double zB) { if (u1 - u0 > 1e-3 && zB - zA > 1e-3) { glass.AddExtrusion(Quad(u0, u1, -glassT / 2, glassT / 2), z0 + zA, z0 + zB); glassArea += (u1 - u0) * (zB - zA); } }

        // head across the whole width; verticals at every bay edge (jambs at the ends)
        Member(0, W, H - f, H);
        var edges = bays.SelectMany(b => new[] { b.U0, b.U1 }).Distinct().OrderBy(u => u).ToList();
        foreach (var e in edges)
        {
            double u0 = Math.Max(0, e - f / 2), u1 = Math.Min(W, e + f / 2);
            Member(u0, u1, 0, H - f);
        }
        var hs = GlassHorizontals(bays);
        foreach (var bay in bays)
        {
            double a = bay.U0 + f / 2, b = bay.U1 - f / 2;
            if (bay.Door is { } d)
            {
                // the door to the floor, its head, and a transom of glass above
                double head = Math.Min(d.Height, H - 2 * f);
                Member(a, b, head, head + f);
                Pane(a, b, head + f, H - f);
                Door(g, frame, glass, hardware, d, a, b, head, At, z0, dep);
                if (d.Height > H - 2 * f) g.Warnings.Add("a door is taller than the storefront allows");
                continue;
            }
            Member(a, b, 0, f);                         // sill
            double z = f;
            foreach (var h in hs)
            {
                Member(a, b, h - f / 2, h + f / 2);
                Pane(a, b, z, h - f / 2);
                z = h + f / 2;
            }
            Pane(a, b, z, H - f);
        }

        // plan: the frame cut at 4', glass as a line, doors with their swings
        const double cut = 4.0;
        bool CutHere(double zA, double zB) => zA <= cut && cut <= zB;
        foreach (var e in edges)
            g.Plan.Add(new PlanCurve(Quad(Math.Max(0, e - f / 2), Math.Min(W, e + f / 2), -dep / 2, dep / 2), true, PlanStyle.Cut));
        foreach (var bay in bays)
        {
            double a = bay.U0 + f / 2, b = bay.U1 - f / 2;
            if (bay.Door is { } d)
            {
                int leaves = d.Pair ? 2 : 1;
                for (int k = 0; k < leaves; k++)
                {
                    double la = a + (b - a) * k / leaves, lb = a + (b - a) * (k + 1) / leaves;
                    bool hingeAtA = d.Pair ? k == 0 : !d.HingeRight;
                    double hinge = hingeAtA ? la : lb, free = hingeAtA ? lb : la, r = lb - la;
                    double side = d.SwingIn ? -1 : 1;
                    var arc = new List<Vec2>();
                    for (int i = 0; i <= 16; i++)
                    {
                        double t = i / 16.0 * Math.PI / 2;
                        double u = hinge + (free - hinge) * Math.Cos(t), y = side * r * Math.Sin(t);
                        arc.Add(At(u, y));
                    }
                    g.Plan.Add(new PlanCurve(arc, false, PlanStyle.Swing));
                    g.Plan.Add(new PlanCurve(new[] { At(hinge, 0), At(hinge, side * r) }, false, PlanStyle.Projection));
                }
                continue;
            }
            if (CutHere(f, H - f)) g.Plan.Add(new PlanCurve(new[] { At(a, 0), At(b, 0) }, false, PlanStyle.Projection));
        }

        g.Quantities["Width"] = W;
        g.Quantities["Height"] = H;
        g.Quantities["Bays"] = bays.Count;
        g.Quantities["Doors"] = bays.Count(b => b.Door != null);
        g.Quantities["Glass Area"] = glassArea;
        g.Quantities["Mullion (LF)"] = mullionLf;
        return g;
    }

    /// <summary>A storefront door: aluminum stiles and rails round a single lite, a push bar inside and a pull outside, per leaf.</summary>
    private static void Door(ElementGeometry g, MeshBuilder frame, MeshBuilder glass, MeshBuilder hardware, StorefrontDoor d,
                             double a, double b, double head, Func<double, double, Vec2> at, double z0, double depth)
    {
        int leaves = d.Pair ? 2 : 1;
        double gap = 1.0 / 96, t = 1.75 / 12;
        List<Vec2> Q(double u0, double u1, double y0, double y1) => new() { at(u0, y0), at(u1, y0), at(u1, y1), at(u0, y1) };
        for (int k = 0; k < leaves; k++)
        {
            double la = a + (b - a) * k / leaves + gap, lb = a + (b - a) * (k + 1) / leaves - gap;
            double s = Math.Min(d.StileWidth, (lb - la) / 3), top = head - gap, bottom = 0.5 / 12;
            frame.AddExtrusion(Q(la, la + s, -t / 2, t / 2), z0 + bottom, z0 + top);
            frame.AddExtrusion(Q(lb - s, lb, -t / 2, t / 2), z0 + bottom, z0 + top);
            frame.AddExtrusion(Q(la + s, lb - s, -t / 2, t / 2), z0 + top - s, z0 + top);
            frame.AddExtrusion(Q(la + s, lb - s, -t / 2, t / 2), z0 + bottom, z0 + bottom + d.BottomRail);
            glass.AddExtrusion(Q(la + s, lb - s, -0.5 / 12, 0.5 / 12), z0 + bottom + d.BottomRail, z0 + top - s);
            // push bar inside, pull outside, at 40"
            double inside = d.SwingIn ? 1 : -1;
            hardware.AddExtrusion(Q(la + s * 0.5, lb - s * 0.5, inside * (t / 2 + 0.5 / 12), inside * (t / 2 + 2.5 / 12)), z0 + 39.0 / 12, z0 + 41.0 / 12);
            bool latchAtB = d.Pair ? k == 0 : !d.HingeRight;
            double pu = latchAtB ? lb - s * 0.6 : la + s * 0.6;
            hardware.AddExtrusion(Q(pu - 0.5 / 12, pu + 0.5 / 12, -inside * (t / 2 + 0.3 / 12), -inside * (t / 2 + 2.3 / 12)), z0 + 30.0 / 12, z0 + 54.0 / 12);
        }
        // threshold
        frame.AddExtrusion(Q(a, b, -depth / 2, depth / 2), z0, z0 + 0.5 / 12);
    }

    /// <summary>Adds a door with its bay centred at a point along the storefront, or says why it can't go there.</summary>
    public string? AddDoor(double center, double width, bool pair, double totalWidth)
    {
        var d = new StorefrontDoor { Center = center, Width = width, Pair = pair, Height = Math.Min(7, Height - 3 * FaceWidth) };
        var warnings = new List<string>();
        var trial = Doors.Append(d).ToList();
        int before = Layout(totalWidth, FaceWidth, MaxBayWidth, Doors).Count(b => b.Door != null);
        int after = Layout(totalWidth, FaceWidth, MaxBayWidth, trial, warnings).Count(b => b.Door != null);
        if (after <= before) return warnings.LastOrDefault() ?? "the door doesn't fit there";
        Doors.Add(d);
        return null;
    }

    public Storefront CloneDesign() => new()
    {
        Name = Name, Mark = Mark, LevelId = LevelId, HostId = HostId, OffsetAlongHost = OffsetAlongHost, Start = Start, End = End,
        Width = Width, Height = Height, SillHeight = SillHeight, MaxBayWidth = MaxBayWidth, FaceWidth = FaceWidth, Depth = Depth,
        System = System, Horizontals = Horizontals.ToList(), AlignTransom = AlignTransom, Doors = Doors.Select(d => d.Clone()).ToList(),
        FrameMaterial = FrameMaterial, GlassMaterial = GlassMaterial,
    };
}
