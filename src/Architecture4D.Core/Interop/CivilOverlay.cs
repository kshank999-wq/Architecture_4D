using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Interop;

/// <summary>One line of a linked drawing in plan, in model coordinates, with the drawing's colour.</summary>
public sealed record CivilPlanLine(IReadOnlyList<Vec2> Points, bool Closed, string Color, string What);

/// <summary>
/// What a linked Civil Survey 4D drawing shows in this program's plan: its survey points, the edge
/// of each surface, and the outline of each pipe and structure, moved into model coordinates
/// through the project's survey point (the two programs share survey coordinates, as Link CAD
/// requires). Nothing here is part of the building; it is drawn under it and never selected.
/// </summary>
public static class CivilOverlay
{
    public static Vec3 ToModel(Project p, CivilLink link, Vec3 survey) => p.Location.FromSurvey(survey) + link.AdditionalOffset;

    /// <summary>
    /// The paper height civil labels are drawn at in plan: 3/32", the architectural note size, at
    /// the plan's scale, so a label made for a 1" = 20' civil sheet reads like this program's own notes.
    /// </summary>
    public const double LabelPaperInches = 3.0 / 32;

    /// <summary>A civil label placed in the model: where, turned how far, what it says, how tall in model feet.</summary>
    public sealed record PlanLabel(Vec2 At, double Rotation, string Text, double Height, string Color);

    public static List<PlanLabel> Labels(Project p, CivilLink link, CivilData data, double planFeetPerInch)
    {
        var o = new List<PlanLabel>();
        if (!link.Visible || !link.ShowLinework) return o;
        double h = LabelPaperInches * planFeetPerInch;
        foreach (var l in data.Labels)
            o.Add(new PlanLabel(ToModel(p, link, l.At).XY, l.Rotation - p.Location.AngleToNorth,
                                link.ArchitecturalLabels ? l.Architectural : l.Text, h, l.Color));
        return o;
    }

    public static List<CivilPlanLine> Plan(Project p, CivilLink link, CivilData data)
    {
        var lines = new List<CivilPlanLine>();
        if (!link.Visible) return lines;
        Vec2 M(Vec3 v) => ToModel(p, link, v).XY;

        foreach (var s in data.Surfaces)
        {
            if (s.Tin == null) continue;
            // the surface's edge: triangle edges used once
            var count = new Dictionary<(int, int), int>();
            foreach (var (a, b, c) in s.Tin.Triangles)
                foreach (var (u, v) in new[] { (a, b), (b, c), (c, a) })
                {
                    var k = u < v ? (u, v) : (v, u);
                    count[k] = count.GetValueOrDefault(k) + 1;
                }
            foreach (var ((u, v), n) in count)
                if (n == 1) lines.Add(new CivilPlanLine(new[] { M(s.Tin.Vertices[u]), M(s.Tin.Vertices[v]) }, false, s.Color, s.Name));
        }
        if (link.ShowLinework)
            foreach (var l in data.Linework)
                if (l.Points.Count >= 2) lines.Add(new CivilPlanLine(l.Points.Select(M).ToList(), l.Closed, l.Color, l.Layer));
        foreach (var (name, mesh, color) in data.Solids)
        {
            if (mesh.IsEmpty) continue;
            var hull = Hull(mesh.Positions.Select(M).ToList());
            if (hull.Count >= 3) lines.Add(new CivilPlanLine(hull, true, color, name));
        }
        foreach (var (number, position, description) in data.Points)
        {
            var c = M(position);
            const double r = 0.4;
            lines.Add(new CivilPlanLine(new[] { c + new Vec2(-r, 0), c + new Vec2(r, 0) }, false, "#B8C7D6", $"{number} {description}"));
            lines.Add(new CivilPlanLine(new[] { c + new Vec2(0, -r), c + new Vec2(0, r) }, false, "#B8C7D6", $"{number} {description}"));
        }
        return lines;
    }

    /// <summary>Convex hull, counter-clockwise (monotone chain).</summary>
    public static List<Vec2> Hull(List<Vec2> pts)
    {
        var p = pts.Distinct().OrderBy(q => q.X).ThenBy(q => q.Y).ToList();
        if (p.Count < 3) return p;
        var h = new List<Vec2>();
        foreach (var pass in new[] { p, Enumerable.Reverse(p).ToList() })
        {
            int start = h.Count;
            foreach (var q in pass)
            {
                while (h.Count >= start + 2 && (h[^1] - h[^2]).Cross(q - h[^2]) <= 1e-12) h.RemoveAt(h.Count - 1);
                h.Add(q);
            }
            h.RemoveAt(h.Count - 1);
        }
        return h;
    }
}
