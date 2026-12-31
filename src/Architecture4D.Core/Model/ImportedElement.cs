using Architecture4D.Core.Geometry;

namespace Architecture4D.Core.Model;

/// <summary>
/// An element brought in from another program's model (IFC from ArchiCAD, Revit, Vectorworks,
/// Allplan...): a wall, slab, roof, door or window with its category, storey, type and name, and
/// its shape as the file gave it, openings cut. It is not parametric: it is moved, turned, scheduled,
/// clash checked, cut in plan and exported, but its shape is edited in the program it came from.
/// </summary>
public sealed class ImportedElement : Element
{
    public Category ImportedCategory { get; set; } = Category.GenericModels;
    public override Category Category => ImportedCategory;
    /// <summary>The type it had (IfcWallType name, or its ObjectType).</summary>
    public string TypeName { get; set; } = "";
    /// <summary>The IFC class it was (IfcWall, IfcSlab...), and its GlobalId, so a later import can match it.</summary>
    public string SourceClass { get; set; } = "";
    public string? GlobalId { get; set; }
    /// <summary>Which import it came with, so the whole model moves together.</summary>
    public Guid ImportId { get; set; }
    public string Source { get; set; } = "";
    public string Color { get; set; } = "#BFBFBF";
    /// <summary>Its triangles in feet, relative to <see cref="Origin"/> (x, y, z, ...), counter-clockwise seen from outside.</summary>
    public List<double> Positions { get; set; } = new();
    public List<int> Indices { get; set; } = new();
    /// <summary>Where it is: the model point its local origin sits on, and its turn about Z in degrees.</summary>
    public Vec3 Origin { get; set; }
    public double Rotation { get; set; }
    /// <summary>The file's properties worth keeping (property set values), shown in the properties panel.</summary>
    public Dictionary<string, string> Properties { get; set; } = new();

    /// <summary>The material its colour is drawn with.</summary>
    public string MaterialName => "Imported " + Color.ToUpperInvariant();

    public Mesh Mesh()
    {
        var m = new Mesh();
        double a = Rotation * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
        for (int i = 0; i + 2 < Positions.Count; i += 3)
        {
            double x = Positions[i], y = Positions[i + 1], z = Positions[i + 2];
            m.Positions.Add(new Vec3(Origin.X + x * c - y * s, Origin.Y + x * s + y * c, Origin.Z + z));
        }
        m.Indices.AddRange(Indices);
        return m;
    }

    public override ElementGeometry Generate(RegenContext ctx)
    {
        var g = new ElementGeometry();
        var mesh = Mesh();
        if (mesh.IsEmpty) { g.Warnings.Add($"{SourceClass} has no shape this program can read"); return g; }
        var target = g.For(MaterialName);
        foreach (var v in mesh.Positions) target.Mesh.Positions.Add(v);
        target.Mesh.Indices.AddRange(mesh.Indices);

        // the plan: cut at the plan height above its storey, and seen from above below that
        double cut = ctx.Elevation(LevelId) + MeshSlice.PlanCutHeight;
        var box = mesh.Bounds();
        if (box.Min.Z < cut && box.Max.Z > cut)
            foreach (var l in MeshSlice.At(mesh, cut)) g.Plan.Add(new PlanCurve(l.Points, l.Closed, PlanStyle.Cut));
        else if (box.Max.Z <= cut)
            foreach (var l in MeshSlice.TopOutline(mesh)) g.Plan.Add(new PlanCurve(l.Points, l.Closed, PlanStyle.Projection));
        else
            foreach (var l in MeshSlice.TopOutline(mesh)) g.Plan.Add(new PlanCurve(l.Points, l.Closed, PlanStyle.Hidden));
        g.Quantities["Volume"] = Math.Abs(mesh.Volume());
        g.Quantities["Count"] = 1;
        return g;
    }
}
