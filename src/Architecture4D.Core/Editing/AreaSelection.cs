using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Editing;

/// <summary>
/// Box and lasso selection in plan: the elements on a level that lie wholly inside an outline
/// (a window, drawn left to right, or a lasso), or that it touches (a crossing box, drawn right to
/// left), judged by what each element draws in plan.
/// </summary>
public static class AreaSelection
{
    public static List<Guid> Select(Document doc, Guid levelId, IReadOnlyList<Vec2> outline, bool crossing)
    {
        var found = new List<Guid>();
        if (outline.Count < 3) return found;
        foreach (var (e, g) in doc.All())
        {
            if (e.LevelId != levelId) continue;
            var pts = g.Plan.SelectMany(c => c.Points).ToList();
            if (pts.Count == 0) continue;
            bool hit = crossing ? Touches(g.Plan, outline) : pts.All(p => Inside(outline, p));
            if (hit) found.Add(e.Id);
        }
        return found;
    }

    /// <summary>Whether any plan curve of an element has a point inside the outline or crosses its edge, or the outline sits inside a closed curve.</summary>
    private static bool Touches(List<PlanCurve> curves, IReadOnlyList<Vec2> outline)
    {
        foreach (var c in curves)
        {
            var p = c.Points;
            if (p.Any(x => Inside(outline, x))) return true;
            int n = p.Count;
            for (int i = 0; i < (c.Closed ? n : n - 1); i++)
                for (int j = 0; j < outline.Count; j++)
                    if (Cross(p[i], p[(i + 1) % n], outline[j], outline[(j + 1) % outline.Count])) return true;
            if (c.Closed && n >= 3 && Inside(p, outline[0])) return true;
        }
        return false;
    }

    /// <summary>Even-odd point in polygon.</summary>
    public static bool Inside(IReadOnlyList<Vec2> poly, Vec2 q)
    {
        bool inside = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            var a = poly[i]; var b = poly[j];
            if ((a.Y > q.Y) != (b.Y > q.Y) && q.X < (b.X - a.X) * (q.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
        }
        return inside;
    }

    private static bool Cross(Vec2 a, Vec2 b, Vec2 c, Vec2 d)
    {
        double d1 = (b - a).Cross(c - a), d2 = (b - a).Cross(d - a), d3 = (d - c).Cross(a - c), d4 = (d - c).Cross(b - c);
        return ((d1 > 0) != (d2 > 0)) && ((d3 > 0) != (d4 > 0));
    }
}
