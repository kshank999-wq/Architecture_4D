using System.Text.Json.Serialization;
using Architecture4D.Core.Families;
using Architecture4D.Core.Geometry;

namespace Architecture4D.Core.Model;

/// <summary>
/// A placed family: door, window, column, light, plumbing fixture or furniture.
/// Hosted families (doors, windows) sit on a wall at <see cref="OffsetAlongHost"/> from the wall's
/// start; freestanding ones at <see cref="Location"/> relative to their level.
/// </summary>
public sealed class FamilyInstance : Element
{
    public string Family { get; set; } = "";
    public string? TypeName { get; set; }
    /// <summary>Freestanding: plan position and height above the level.</summary>
    public Vec3 Location { get; set; }
    /// <summary>The height of its base above its level (the Z of <see cref="Location"/>): a post set down on a porch slab, a fixture raised.</summary>
    [JsonIgnore] public double BaseOffset { get => Location.Z; set => Location = new Vec3(Location.X, Location.Y, value); }
    /// <summary>Degrees counter-clockwise.</summary>
    public double Rotation { get; set; }
    public Guid? HostId { get; set; }
    public double OffsetAlongHost { get; set; }
    /// <summary>Swap hinge side (doors) or mirror left/right.</summary>
    public bool HandFlipped { get; set; }
    /// <summary>Swap the side it opens to / faces.</summary>
    public bool FacingFlipped { get; set; }
    /// <summary>Columns: the level the top attaches to; null uses the family's Height.</summary>
    public Guid? TopLevelId { get; set; }
    /// <summary>The scan capture this door or window was made from, if any (<see cref="Project.Evidence"/>).</summary>
    public Guid? EvidenceId { get; set; }
    /// <summary>The family's revision when this was placed or last upgraded.</summary>
    public int? FamilyRevision { get; set; }

    /// <summary>The family's category, recorded when the instance is placed (see <see cref="Create"/>).</summary>
    public Category FamilyCategory { get; set; } = Category.GenericModels;
    /// <summary>A light fixture's or appliance's breaker ("1", or "3,5" two-pole) and panel mark; blank until circuited.</summary>
    public string Circuit { get; set; } = "";
    public string Panel { get; set; } = "";
    [JsonIgnore] public override Category Category => FamilyCategory;

    /// <summary>Places a family, taking its category and default type from the library.</summary>
    public static FamilyInstance Create(Project p, string family, string? type = null)
    {
        var fam = p.Library.Find(family) ?? throw new ArgumentException($"component '{family}' is not in the library");
        if (type != null && !fam.Types.ContainsKey(type))
            throw new ArgumentException($"component '{family}' has no type '{type}' (it has: {string.Join(", ", fam.Types.Keys)})");
        return new FamilyInstance { Family = fam.Name, TypeName = type ?? fam.DefaultType, FamilyCategory = fam.Category, Name = fam.Name };
    }

    public override IEnumerable<Guid> DependsOn(Project p)
    {
        if (HostId is { } h) yield return h;
        if (TopLevelId is { } t) yield return t;
    }

    /// <summary>Values a hosted family reads from its wall: HostThickness, HostHeight.</summary>
    public IReadOnlyDictionary<string, object> HostContext(Wall host, Project p) => new Dictionary<string, object>
    {
        ["HostThickness"] = host.Thickness(p),
        ["HostHeight"] = host.ResolvedHeight(p),
    };

    public IReadOnlyDictionary<string, object> FreeContext(Project p)
    {
        var d = new Dictionary<string, object>();
        double baseZ = p.LevelElevation(LevelId) + Location.Z;
        if (TopLevelId is { } t && p.Level(t) is { } tl) d["LevelHeight"] = tl.Elevation - baseZ;
        else if (p.LevelAbove(LevelId) is { } above) d["LevelHeight"] = above.Elevation - baseZ;
        else d["LevelHeight"] = 10.0;
        return d;
    }

    /// <summary>The instance's local frame in model coordinates.</summary>
    public Mat4 Placement(Project p, out Wall? host)
    {
        host = HostId is { } hid ? p.Find<Wall>(hid) : null;
        Mat4 m;
        if (host != null)
        {
            var dir = host.Direction;
            var center = host.Start + dir * OffsetAlongHost + host.ExteriorNormal * host.CenterOffset(p);
            double angle = Math.Atan2(dir.Y, dir.X);
            m = Mat4.Translation(center.At(host.BaseElevation(p))) * Mat4.RotationZ(angle);
            if (host.Flipped) m *= Mat4.Scale(1, -1, 1); // keep local +Y toward the exterior
        }
        else
        {
            var at = new Vec3(Location.X, Location.Y, p.LevelElevation(LevelId) + Location.Z);
            m = Mat4.Translation(at) * Mat4.RotationZ(Rotation * Math.PI / 180);
        }
        if (HandFlipped) m *= Mat4.Scale(-1, 1, 1);
        if (FacingFlipped) m *= Mat4.Scale(1, -1, 1);
        return m;
    }

    public override ElementGeometry Generate(RegenContext ctx)
    {
        var p = ctx.Project;
        var g = new ElementGeometry();
        var fam = ctx.Library.Find(Family);
        if (fam == null)
        {
            g.Warnings.Add($"component '{Family}' is not in the library");
            return g;
        }
        if (fam.Category != FamilyCategory) g.Warnings.Add($"recorded as {FamilyCategory} but the component is now {fam.Category}");
        var m = Placement(p, out var host);
        if (HostId != null && host == null)
        {
            g.Warnings.Add("its host wall has been deleted; it is shown where it was not");
            return g;
        }
        var context = host != null ? HostContext(host, p) : FreeContext(p);
        var rp = ctx.Params(this, fam, context);
        foreach (var issue in rp.Issues) g.Warnings.Add($"{issue.Parameter}: {issue.Message}");
        FamilyGeometry.Build(fam, rp, m, g, Id);
        g.Quantities["Count"] = 1;
        return g;
    }
}
