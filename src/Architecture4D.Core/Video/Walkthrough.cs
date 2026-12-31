using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Video;

/// <summary>A camera keyframe: where the eye is, what it looks at, and how long the move to the next key takes.</summary>
public sealed record CameraKey(Vec3 Eye, Vec3 Target, double Seconds = 3);

/// <summary>A walkthrough: camera keyframes recorded from the 3D view, played as a smooth move through them.</summary>
public sealed class Walkthrough
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Walkthrough";
    public List<CameraKey> Keys { get; set; } = new();
    public int Fps { get; set; } = 30;
    public int Width { get; set; } = 1280;
    public int Height { get; set; } = 720;

    public double Duration => Keys.Count < 2 ? 0 : Keys.Take(Keys.Count - 1).Sum(k => Math.Max(0.1, k.Seconds));

    /// <summary>The camera at every frame: a Catmull-Rom curve through the keys' eyes and targets, eased at the ends.</summary>
    public List<(Vec3 eye, Vec3 target)> Frames()
    {
        var list = new List<(Vec3, Vec3)>();
        if (Keys.Count == 0) return list;
        if (Keys.Count == 1) { list.Add((Keys[0].Eye, Keys[0].Target)); return list; }
        for (int i = 0; i + 1 < Keys.Count; i++)
        {
            int n = Math.Max(1, (int)Math.Round(Math.Max(0.1, Keys[i].Seconds) * Fps));
            for (int f = 0; f < n; f++)
            {
                double t = (double)f / n;
                // ease in on the first move and out on the last, constant speed between
                if (i == 0) t = t * t * (3 - 2 * t) * 0.5 + t * 0.5;
                if (i == Keys.Count - 2) t = t * t * (3 - 2 * t) * 0.5 + t * 0.5;
                list.Add((CatmullRom(Keys, i, t, k => k.Eye), CatmullRom(Keys, i, t, k => k.Target)));
            }
        }
        list.Add((Keys[^1].Eye, Keys[^1].Target));
        return list;
    }

    private static Vec3 CatmullRom(List<CameraKey> keys, int i, double t, Func<CameraKey, Vec3> f)
    {
        var p0 = f(keys[Math.Max(0, i - 1)]); var p1 = f(keys[i]); var p2 = f(keys[i + 1]); var p3 = f(keys[Math.Min(keys.Count - 1, i + 2)]);
        double t2 = t * t, t3 = t2 * t;
        return (p1 * 2 + (p2 - p0) * t + (p0 * 2 - p1 * 5 + p2 * 4 - p3) * t2 + (p1 * 3 - p0 - p2 * 3 + p3) * t3) * 0.5;
    }
}

/// <summary>One step of a construction sequence: its caption and what stands built by the end of it.</summary>
public sealed record BuildStep(string Caption, HashSet<Guid> Visible, bool FramingOnly);

/// <summary>
/// The work as it goes up, step by step: site and grading, foundation, wall framing, floor framing and decks,
/// roof structure, roofing, MEP rough-in, insulation and drywall (walls closed), windows and doors, ceilings
/// and floors finished, stairs and casework, fixtures, lighting and furniture, landscape. Or in the order the
/// model was drawn. Each step shows what is built by its end.
/// </summary>
public static class BuildSequence
{
    private static readonly (string caption, Func<Element, Project, bool> test)[] Trades =
    {
        ("Site and grading", (e, p) => e.Category is Category.Topography),
        ("Foundation and slab", (e, p) => e is Floor f && IsLowest(p, f.LevelId) || e.Category == Category.Columns),
        ("Wall framing", (e, p) => e is Wall),
        ("Floor framing and decks", (e, p) => e is Floor || e.Category == Category.StructuralFraming || e.Category == Category.Stairs),
        ("Roof structure and sheathing", (e, p) => e is Roof),
        ("Plumbing, mechanical and electrical rough-in", (e, p) => e.Category is Category.Piping or Category.Ducts or Category.Conduit or Category.ElectricalDevices or Category.ElectricalEquipment or Category.MechanicalEquipment),
        ("Insulation, sheathing and drywall: walls closed", (e, p) => false),
        ("Windows, doors and storefront", (e, p) => e.Category is Category.Windows or Category.Doors or Category.Storefronts),
        ("Ceilings and finishes", (e, p) => e.Category is Category.Ceilings or Category.Railings),
        ("Casework and fixtures", (e, p) => e.Category is Category.Casework or Category.PlumbingFixtures or Category.SpecialtyEquipment or Category.GenericModels),
        ("Lighting and furniture", (e, p) => e.Category is Category.LightingFixtures or Category.Furniture),
        ("Landscape, drainage and LID", (e, p) => e.Category is Category.Planting or Category.Hardscape or Category.Irrigation or Category.Stormwater or Category.SiteFeatures),
    };

    private static bool IsLowest(Project p, Guid level) => p.Levels.OrderBy(l => l.Elevation).FirstOrDefault()?.Id == level;

    /// <summary>The construction steps, each with everything built so far; the framing steps show walls as bare frame.</summary>
    public static List<BuildStep> Construction(Project p)
    {
        var steps = new List<BuildStep>();
        var built = new HashSet<Guid>();
        var placed = new HashSet<Guid>();
        int closedAt = Array.FindIndex(Trades, t => t.caption.StartsWith("Insulation"));
        for (int i = 0; i < Trades.Length; i++)
        {
            var (caption, test) = Trades[i];
            int before = built.Count;
            foreach (var e in p.Elements)
                if (!placed.Contains(e.Id) && e.Category != Category.Rooms && test(e, p)) { built.Add(e.Id); placed.Add(e.Id); }
            if (built.Count == before && i != closedAt) continue;
            steps.Add(new BuildStep(caption, new HashSet<Guid>(built), i < closedAt));
        }
        // anything no trade took goes in at the end
        var rest = p.Elements.Where(e => !built.Contains(e.Id) && e.Category != Category.Rooms).Select(e => e.Id).ToList();
        if (rest.Count > 0) { built.UnionWith(rest); steps.Add(new BuildStep("Everything else", new HashSet<Guid>(built), false)); }
        return steps;
    }

    /// <summary>The design as it was drawn: the elements in the order they were made, a few to a step.</summary>
    public static List<BuildStep> History(Project p, int steps = 12)
    {
        var all = p.Elements.Where(e => e.Category != Category.Rooms).ToList();
        var list = new List<BuildStep>();
        if (all.Count == 0) return list;
        int per = Math.Max(1, (int)Math.Ceiling(all.Count / (double)steps));
        for (int i = 0; i < all.Count; i += per)
        {
            var upTo = all.Take(Math.Min(all.Count, i + per)).ToList();
            var newest = upTo.Skip(i).Select(e => e.Category.ToString()).Distinct();
            list.Add(new BuildStep($"Step {list.Count + 1}: {string.Join(", ", newest)}", upTo.Select(e => e.Id).ToHashSet(), false));
        }
        return list;
    }

    /// <summary>A camera that circles the model through the whole video: eye and target at each frame.</summary>
    public static List<(Vec3 eye, Vec3 target)> Orbit(Box3 bounds, int frames, double turns = 1.0)
    {
        var c = bounds.Center;
        double r = Math.Max(bounds.Size.Length * 0.9, 20);
        var list = new List<(Vec3, Vec3)>();
        for (int f = 0; f < frames; f++)
        {
            double a = -Math.PI * 0.35 + 2 * Math.PI * turns * f / Math.Max(1, frames);
            var eye = new Vec3(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a), c.Z + r * 0.45);
            list.Add((eye, c));
        }
        return list;
    }
}
