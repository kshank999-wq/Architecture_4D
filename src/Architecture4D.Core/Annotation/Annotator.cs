using Architecture4D.Core.Editing;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;
using Architecture4D.Core.Sheets;
using Architecture4D.Core.Units;

namespace Architecture4D.Core.Annotation;

/// <summary>
/// Works out and draws hand-placed annotation (DOC-02): resolves dimension witness points from the
/// walls, grids and instances they are fixed to, measures them, and lays out dimension strings,
/// notes and tags at a drawing scale. Sizes on paper follow US architectural practice: 3/32" text,
/// slash ticks, witness lines with a gap at the object and a short run past the dimension line.
/// </summary>
public static class Annotator
{
    /// <summary>Printed size of dimension text, points.</summary>
    public const double DimTextSize = 7;
    /// <summary>Printed size of tag text, points.</summary>
    public const double TagTextSize = 7;
    /// <summary>The scale the plan view draws annotation at (1/4" = 1'-0").</summary>
    public const double PlanFeetPerInch = 4;

    // ------------------------------------------------------------------ references
    /// <summary>The three lines of a wall in plan: exterior face, centre of thickness and interior face.</summary>
    public static (Seg2 exterior, Seg2 center, Seg2 interior) WallLines(Project p, Wall w)
    {
        var n = w.ExteriorNormal;
        double ext = w.ExteriorFaceOffset(p), t = w.Thickness(p);
        Seg2 L(double off) => new(w.Start + n * off, w.End + n * off);
        return (L(ext), L(ext - t / 2), L(ext - t));
    }

    /// <summary>Where an instance sits in plan: on its wall for doors and windows, else its location.</summary>
    public static Vec2 InstancePoint(Project p, FamilyInstance fi)
    {
        if (fi.HostId is { } h && p.Find(h) is Wall host)
            return host.Start + host.Direction * fi.OffsetAlongHost + host.ExteriorNormal * host.CenterOffset(p);
        return fi.Location.XY;
    }

    /// <summary>Where a witness point is now: on its element if that still exists, else where it was last.</summary>
    public static Vec2 Resolve(Project p, DimRef r)
    {
        if (r.ElementId is not { } id || r.Kind == RefKind.Free) return r.At;
        if (r.Kind == RefKind.Grid)
            return p.Grids.FirstOrDefault(g => g.Id == id) is { } g ? g.Start + (g.End - g.Start) * r.T : r.At;
        switch (p.Find(id))
        {
            case FamilyInstance fi when r.Kind == RefKind.Instance:
                return InstancePoint(p, fi);
            case Wall w when r.Kind is RefKind.WallCenter or RefKind.WallExterior or RefKind.WallInterior:
                var (e, c, i) = WallLines(p, w);
                var s = r.Kind switch { RefKind.WallExterior => e, RefKind.WallInterior => i, _ => c };
                return s.A + (s.B - s.A) * r.T;
            default:
                return r.At;
        }
    }

    /// <summary>
    /// The reference nearest a clicked point: a door, window or component's insertion point, a wall
    /// face or centre line, or a grid line, within <paramref name="tolerance"/> feet; otherwise a free point.
    /// </summary>
    public static DimRef Pick(Project p, Guid levelId, Vec2 at, double tolerance)
    {
        DimRef best = new(at);
        double bestD = tolerance;
        foreach (var fi in p.Elements.OfType<FamilyInstance>().Where(f => f.LevelId == levelId))
        {
            // insertion points win over the wall they sit on, within the tolerance
            var q = InstancePoint(p, fi);
            double d = q.DistanceTo(at) * 0.5;
            if (d < bestD) { bestD = d; best = new DimRef(q) { ElementId = fi.Id, Kind = RefKind.Instance }; }
        }
        void Line(Seg2 s, Guid id, RefKind kind)
        {
            double d = s.DistanceTo(at);
            if (d >= bestD || s.Length < 1e-9) return;
            double t = Math.Clamp((at - s.A).Dot(s.B - s.A) / (s.Length * s.Length), 0, 1);
            bestD = d;
            best = new DimRef(s.A + (s.B - s.A) * t) { ElementId = id, Kind = kind, T = t };
        }
        foreach (var w in p.Elements.OfType<Wall>().Where(w => w.LevelId == levelId))
        {
            var (e, c, i) = WallLines(p, w);
            Line(e, w.Id, RefKind.WallExterior);
            Line(i, w.Id, RefKind.WallInterior);
            Line(c, w.Id, RefKind.WallCenter);
        }
        foreach (var g in p.Grids) Line(new Seg2(g.Start, g.End), g.Id, RefKind.Grid);
        return best;
    }

    /// <summary>What a witness point is fixed to, in words.</summary>
    public static string Describe(Project p, DimRef r)
    {
        if (r.ElementId is not { } id || r.Kind == RefKind.Free) return "a point";
        string what = r.Kind == RefKind.Grid ? $"grid {p.Grids.FirstOrDefault(g => g.Id == id)?.Name}" : p.Find(id)?.ToString() ?? "a deleted element";
        return r.Kind switch
        {
            RefKind.WallExterior => $"the exterior face of {what}",
            RefKind.WallInterior => $"the interior face of {what}",
            RefKind.WallCenter => $"the centre of {what}",
            RefKind.Instance => $"the centre of {what}",
            _ => what,
        };
    }

    /// <summary>The unit direction a dimension measures along.</summary>
    public static Vec2 Direction(Dimension d)
    {
        double a = d.Angle * Math.PI / 180;
        return new Vec2(Math.Cos(a), Math.Sin(a));
    }

    /// <summary>
    /// The direction a new dimension should measure along. Points on parallel walls or grid lines
    /// are measured square to them; otherwise the dimension is horizontal or vertical, whichever the
    /// cursor is pulled away from, or aligned with the first two points when <paramref name="aligned"/>.
    /// </summary>
    public static double ChooseAngle(Project p, IReadOnlyList<DimRef> refs, Vec2 cursor, bool aligned = false)
    {
        var pts = refs.Select(r => Resolve(p, r)).ToList();
        if (aligned && pts.Count >= 2 && pts[0].DistanceTo(pts[1]) > 1e-6)
            return Deg(pts[1] - pts[0]);
        var dirs = refs.Select(r => LineDirection(p, r)).ToList();
        if (dirs.All(x => x != null) && dirs.Count >= 2)
        {
            var u = dirs[0]!.Value;
            if (dirs.All(x => Math.Abs(x!.Value.Cross(u)) < 1e-3)) return Deg(u.Perp);
        }
        if (pts.Count == 0) return 0;
        double x0 = pts.Min(q => q.X), x1 = pts.Max(q => q.X), y0 = pts.Min(q => q.Y), y1 = pts.Max(q => q.Y);
        double outX = Math.Max(0, Math.Max(x0 - cursor.X, cursor.X - x1));
        double outY = Math.Max(0, Math.Max(y0 - cursor.Y, cursor.Y - y1));
        // pulled out sideways: a vertical dimension; above or below: a horizontal one
        if (outX > outY) return 90;
        if (outY > outX) return 0;
        return x1 - x0 >= y1 - y0 ? 0 : 90;
    }

    private static double Deg(Vec2 v) => Math.Atan2(v.Y, v.X) * 180 / Math.PI;

    private static Vec2? LineDirection(Project p, DimRef r)
    {
        if (r.ElementId is not { } id) return null;
        if (r.Kind == RefKind.Grid) return p.Grids.FirstOrDefault(g => g.Id == id) is { } g ? (g.End - g.Start).Normalized() : null;
        if (r.Kind is RefKind.WallCenter or RefKind.WallExterior or RefKind.WallInterior && p.Find(id) is Wall w) return w.Direction;
        return null;
    }

    /// <summary>The witness points in order along the dimension, with their distance along it.</summary>
    public static List<(Vec2 point, double s)> Stations(Project p, Dimension d)
    {
        var u = Direction(d);
        return d.Refs.Select(r => Resolve(p, r)).Select(q => (q, q.Dot(u))).OrderBy(x => x.Item2).ToList();
    }

    /// <summary>The measured values of a dimension string, one per gap, in feet.</summary>
    public static List<double> Values(Project p, Dimension d)
    {
        var st = Stations(p, d);
        return st.Zip(st.Skip(1), (a, b) => b.s - a.s).ToList();
    }

    // ------------------------------------------------------------------ tags
    /// <summary>The point a tag's leader runs to, or null if the element is gone or has no place.</summary>
    public static Vec2? TagAnchor(Project p, Tag t)
    {
        switch (p.Find(t.ElementId))
        {
            case Room r when r.Boundary.Count >= 3: return Polygon.Centroid(r.Boundary);
            case FamilyInstance fi: return InstancePoint(p, fi);
            case Cabinet cb: return cb.Location;
            case Wall w: return WallLines(p, w).center.Closest(t.At);
            case Beam b: return new Seg2(b.Start, b.End).Closest(t.At);
            case Floor f when f.Boundary.Count >= 3: return Polygon.Centroid(f.Boundary);
            case Ceiling c when c.Boundary.Count >= 3: return Polygon.Centroid(c.Boundary);
            case Roof rf when rf.Footprint.Count >= 3: return Polygon.Centroid(rf.Footprint);
            default: return null;
        }
    }

    /// <summary>The words in a tag.</summary>
    public static string TagText(Project p, Tag t)
    {
        var e = p.Find(t.ElementId);
        if (e == null) return "?";
        string type = e switch
        {
            Wall w => w.Assembly,
            Floor f => f.Assembly,
            Ceiling c => c.Assembly,
            Roof r => r.Assembly,
            FamilyInstance fi => fi.TypeName ?? fi.Family,
            _ => e.Name,
        };
        string name = string.IsNullOrWhiteSpace(e.Name) ? type : e.Name;
        string text = t.Shows switch
        {
            TagShows.Mark => e.Mark ?? "",
            TagShows.Type => type,
            TagShows.Name => name,
            _ => e is Room ? $"{name}\n{e.Mark}".Trim() : e.Category is Category.Doors or Category.Windows && !string.IsNullOrEmpty(e.Mark) ? e.Mark! : type,
        };
        return string.IsNullOrWhiteSpace(text) ? "?" : text.ToUpperInvariant();
    }

    // ------------------------------------------------------------------ upkeep
    /// <summary>
    /// After an edit: stores where each witness point now is (so it stays put if its element is
    /// deleted later), drops tags whose element is gone, and drops annotation on deleted levels.
    /// </summary>
    public static void Refresh(Project p)
    {
        var a = p.Annotations;
        if (a.Count == 0) return;
        var levels = p.Levels.Select(l => l.Id).ToHashSet();
        a.Dimensions.RemoveAll(d => !levels.Contains(d.LevelId));
        a.Notes.RemoveAll(n => !levels.Contains(n.LevelId));
        a.Tags.RemoveAll(t => !levels.Contains(t.LevelId) || p.Find(t.ElementId) == null);
        foreach (var d in a.Dimensions)
            foreach (var r in d.Refs)
            {
                var at = Resolve(p, r);
                if (at != r.At) r.At = at;
                if (r.ElementId is { } id && r.Kind != RefKind.Free && p.Find(id) == null && p.Grids.All(g => g.Id != id))
                {
                    r.ElementId = null;
                    r.Kind = RefKind.Free;
                }
            }
    }

    /// <summary>Moves (or reflects) annotation by a plan map: free points, dimension lines, notes and tag boxes.</summary>
    public static bool Apply(Project p, Guid id, Func<Vec2, Vec2> map, Func<Vec2, Vec2> mapDir)
    {
        switch (p.Annotations.Find(id))
        {
            case Dimension d:
                foreach (var r in d.Refs.Where(r => r.ElementId == null || r.Kind == RefKind.Free)) r.At = map(r.At);
                d.LinePoint = map(d.LinePoint);
                var u = mapDir(Direction(d));
                d.Angle = Deg(u);
                return true;
            case TextNote n:
                n.At = map(n.At);
                if (n.Leader is { } l) n.Leader = map(l);
                return true;
            case Tag t:
                t.At = map(t.At);
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Copies annotation by a plan map. A dimension is copied only if all its points are free
    /// (one fixed to an element would measure the original); a tag only goes with a copy of its element.
    /// </summary>
    public static Guid? CopyOf(Project p, Guid id, Func<Vec2, Vec2> map, Func<Vec2, Vec2> mapDir)
    {
        object? copy = p.Annotations.Find(id) switch
        {
            Dimension d when d.Refs.All(r => r.ElementId == null) => Clone(d),
            TextNote n => Clone(n),
            _ => null,
        };
        switch (copy)
        {
            case Dimension d: d.Id = Guid.NewGuid(); p.Annotations.Dimensions.Add(d); Apply(p, d.Id, map, mapDir); return d.Id;
            case TextNote n: n.Id = Guid.NewGuid(); p.Annotations.Notes.Add(n); Apply(p, n.Id, map, mapDir); return n.Id;
            default: return null;
        }
    }

    private static T Clone<T>(T x) =>
        System.Text.Json.JsonSerializer.Deserialize<T>(System.Text.Json.JsonSerializer.Serialize(x, Project.Json), Project.Json)!;

    // ------------------------------------------------------------------ grips
    /// <summary>
    /// The grips of an annotation: a dimension's line (drag it nearer or further), a note's text and
    /// its leader end, a tag's box.
    /// </summary>
    public static IEnumerable<Grip> Grips(Project p, Guid id)
    {
        switch (p.Annotations.Find(id))
        {
            case Dimension d:
            {
                var st = Stations(p, d);
                if (st.Count < 2) yield break;
                var u = Direction(d);
                Vec2 Foot(Vec2 q) => d.LinePoint + u * (q - d.LinePoint).Dot(u);
                Vec2 a = Foot(st[0].point), b = Foot(st[^1].point);
                yield return new Grip(GripKind.End, 0, (a + b) / 2, st[0].point);
                break;
            }
            case TextNote n:
                yield return new Grip(GripKind.End, 0, n.At, n.Leader ?? n.At);
                if (n.Leader is { } l) yield return new Grip(GripKind.End, 1, l, n.At);
                break;
            case Tag t:
                yield return new Grip(GripKind.End, 0, t.At, TagAnchor(p, t) ?? t.At);
                break;
        }
    }

    /// <summary>Applies an annotation grip drag; false if the id is not annotation.</summary>
    public static bool MoveGrip(Project p, Guid id, int index, Vec2 to)
    {
        switch (p.Annotations.Find(id))
        {
            case Dimension d: d.LinePoint = to; return true;
            case TextNote n when index == 1: n.Leader = to; return true;
            case TextNote n: n.At = to; return true;
            case Tag t: t.At = to; return true;
            default: return false;
        }
    }

    // ------------------------------------------------------------------ drawing
    /// <summary>
    /// The annotation of a level drawn at a scale (model feet per inch of paper): every length on
    /// paper becomes <c>inches × feetPerInch</c> feet in the model.
    /// </summary>
    public static AnnotationGraphics Draw(Project p, Guid levelId, double feetPerInch)
    {
        var g = new AnnotationGraphics();
        foreach (var d in p.Annotations.Dimensions.Where(d => d.LevelId == levelId)) DrawDimension(p, d, feetPerInch, g);
        foreach (var n in p.Annotations.Notes.Where(n => n.LevelId == levelId)) DrawNote(n, feetPerInch, g);
        foreach (var t in p.Annotations.Tags.Where(t => t.LevelId == levelId)) DrawTag(p, t, feetPerInch, g);
        Landscape.SiteLabels.Draw(p, levelId, feetPerInch, g);
        FramingLabels.Draw(p, levelId, feetPerInch, g);
        StairLabels.Draw(p, levelId, feetPerInch, g);
        StormLabels.Draw(p, levelId, feetPerInch, g);
        MepLabels.Draw(p, levelId, feetPerInch, g);
        return DrawingLayers.Filter(p, g);
    }

    /// <summary>One dimension drawn on its own, for the preview while it is being placed.</summary>
    public static AnnotationGraphics Draw(Project p, Dimension d, double feetPerInch)
    {
        var g = new AnnotationGraphics();
        DrawDimension(p, d, feetPerInch, g);
        return g;
    }

    /// <summary>Text height in model feet for a printed size in points.</summary>
    private static double H(double points, double fpi) => points / 72 * fpi;

    private static void DrawDimension(Project p, Dimension d, double fpi, AnnotationGraphics g)
    {
        var st = Stations(p, d);
        if (st.Count < 2) return;
        var u = Direction(d);
        // read from the bottom or the right
        if (u.X < -1e-9 || (Math.Abs(u.X) <= 1e-9 && u.Y < 0)) u = -u;
        var n = u.Perp;
        double ext = 0.0625 * fpi, gap = 0.0625 * fpi, over = 0.09375 * fpi, tick = 0.0625 * fpi;
        Vec2 Foot(Vec2 q) => d.LinePoint + u * (q - d.LinePoint).Dot(u);
        var feet = st.Select(x => Foot(x.point)).OrderBy(f => f.Dot(u)).ToList();
        g.Lines.Add(new AnnoLine(d.Id, new[] { feet[0] - u * ext, feet[^1] + u * ext }, false, 0.25));
        var slash = (u + n).Normalized() * tick;
        foreach (var (q, _) in st)
        {
            var f = Foot(q);
            var v = f - q;
            double len = v.Length;
            if (len > gap)
            {
                var dir = v / len;
                g.Lines.Add(new AnnoLine(d.Id, new[] { q + dir * gap, f + dir * over }, false, 0.25));
            }
            else if (len > 1e-9)
            {
                var dir = v / len;
                g.Lines.Add(new AnnoLine(d.Id, new[] { f, f + dir * over }, false, 0.25));
            }
        }
        foreach (var f in feet) g.Lines.Add(new AnnoLine(d.Id, new[] { f - slash, f + slash }, false, 0.7));

        double h = H(DimTextSize, fpi), angle = Deg(u);
        var values = Values(p, d);
        int stagger = 0;
        for (int i = 0; i < values.Count; i++)
        {
            if (values[i] < 1e-6) continue;
            string text = values.Count == 1 && !string.IsNullOrWhiteSpace(d.Text) ? d.Text : Length.Format(values[i], p.Units);
            double w = SheetRenderer.TextWidth(text, DimTextSize) * fpi, room = feet[i + 1].DistanceTo(feet[i]);
            var mid = (feet[i] + feet[i + 1]) / 2;
            if (w + 2 * tick > room)
            {
                // too tight: lift it above its neighbours, alternating
                stagger = (stagger % 2) + 1;
                mid += n * (h * 1.15 * stagger);
            }
            else stagger = 0;
            g.Texts.Add(new AnnoText(d.Id, mid + n * (0.03125 * fpi), text, h, DimTextSize, angle, TextAlign.Center));
        }
    }

    private static void DrawNote(TextNote note, double fpi, AnnotationGraphics g)
    {
        double h = H(note.Size, fpi), a = note.Angle * Math.PI / 180;
        var u = new Vec2(Math.Cos(a), Math.Sin(a));
        var down = -u.Perp;
        var lines = note.Text.Replace("\r", "").Split('\n');
        for (int i = 0; i < lines.Length; i++)
            g.Texts.Add(new AnnoText(note.Id, note.At + down * (i * h * 1.25), lines[i], h, note.Size, note.Angle, TextAlign.Left));
        if (note.Leader is { } to)
        {
            // from the nearer end of the first line, with a shoulder and an arrowhead
            double w = lines.Length == 0 ? 0 : SheetRenderer.TextWidth(lines[0], note.Size) * fpi;
            var mid = h * 0.35;
            var left = note.At + u.Perp * mid - u * (0.04 * fpi);
            var right = note.At + u * w + u.Perp * mid + u * (0.04 * fpi);
            var start = left.DistanceTo(to) <= right.DistanceTo(to) ? left : right;
            var shoulder = start + (start == left ? -u : u) * (0.08 * fpi);
            g.Lines.Add(new AnnoLine(note.Id, new[] { start, shoulder, to }, false, 0.35));
            Arrow(note.Id, shoulder, to, fpi, g);
        }
    }

    private static void Arrow(Guid owner, Vec2 from, Vec2 to, double fpi, AnnotationGraphics g)
    {
        var v = to - from;
        if (v.Length < 1e-9) return;
        var dir = v.Normalized();
        double l = 0.09375 * fpi, w = 0.03 * fpi;
        g.Lines.Add(new AnnoLine(owner, new[] { to, to - dir * l + dir.Perp * w, to - dir * l - dir.Perp * w }, true, 0.25, Filled: true));
    }

    private static void DrawTag(Project p, Tag t, double fpi, AnnotationGraphics g)
    {
        var text = TagText(p, t).Split('\n');
        double h = H(TagTextSize, fpi), pad = 0.04 * fpi;
        double w = text.Max(s => SheetRenderer.TextWidth(s, TagTextSize)) * fpi + 2 * pad;
        double tall = text.Length * h * 1.2 + pad;
        var box = new[] { t.At + new Vec2(-w / 2, -tall / 2), t.At + new Vec2(w / 2, -tall / 2), t.At + new Vec2(w / 2, tall / 2), t.At + new Vec2(-w / 2, tall / 2) };
        g.Lines.Add(new AnnoLine(t.Id, box, true, 0.35));
        for (int i = 0; i < text.Length; i++)
        {
            double y = tall / 2 - pad / 2 - (i + 1) * h * 1.2 + h * 0.3;
            g.Texts.Add(new AnnoText(t.Id, t.At + new Vec2(0, y), text[i], h, TagTextSize, 0, TextAlign.Center));
        }
        if (t.Leader && TagAnchor(p, t) is { } to)
        {
            // from the edge of the box nearest the element, stopping short of its insertion point
            var c = t.At;
            var v = to - c;
            if (Math.Abs(v.X) * tall < 1e-12 && Math.Abs(v.Y) * w < 1e-12) return;
            double sx = Math.Abs(v.X) < 1e-12 ? double.MaxValue : (w / 2) / Math.Abs(v.X);
            double sy = Math.Abs(v.Y) < 1e-12 ? double.MaxValue : (tall / 2) / Math.Abs(v.Y);
            double s = Math.Min(sx, sy);
            if (s >= 1) return; // the element is under the box
            var from = c + v * s;
            g.Lines.Add(new AnnoLine(t.Id, new[] { from, to }, false, 0.3));
            Arrow(t.Id, from, to, fpi, g);
        }
    }
}
