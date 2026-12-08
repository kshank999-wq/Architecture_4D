using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Sheets;

/// <summary>
/// Puts views on sheets (DOC-01): picks the largest standard scale that fits, finds free space
/// beside or below what is already there, and reports viewports that run off the drawing area or
/// overlap. Call the changing methods inside <see cref="Document.Edit"/>.
/// </summary>
public static class SheetLayout
{
    private const double Gap = 0.75; // between viewports, and room for a view title underneath

    public static Sheet AddSheet(Project p, string? number = null, string title = "Floor Plan", string size = "ARCH D (36 x 24)")
    {
        number ??= NextNumber(p, "A-1");
        if (p.Sheets.Any(s => s.Number.Equals(number, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException($"there is already a sheet {number}");
        _ = SheetSize.Find(size);
        var s = new Sheet { Number = number, Title = title, Size = size, Date = DateTime.Today.ToString("yyyy-MM-dd") };
        p.Sheets.Add(s);
        return s;
    }

    /// <summary>The next free number in a series: A-101, A-102... for prefix "A-1".</summary>
    public static string NextNumber(Project p, string prefix)
    {
        for (int i = 1; ; i++)
        {
            var n = $"{prefix}{i:00}";
            if (p.Sheets.All(s => !s.Number.Equals(n, StringComparison.OrdinalIgnoreCase))) return n;
        }
    }

    /// <summary>
    /// Places a floor plan of a level. With no scale given it takes the scale of the plans already on
    /// the sheet if that fits, else the largest standard scale that fits the free space.
    /// </summary>
    public static Viewport AddPlan(Document doc, Sheet sheet, Guid levelId, double? feetPerInch = null)
    {
        if (doc.Project.Level(levelId) == null) throw new ArgumentException("that level is not in the project");
        var vp = new Viewport { Kind = ViewportKind.Plan, LevelId = levelId, Number = NextViewNumber(sheet) };
        var free = FreeSpace(doc, sheet);
        if (feetPerInch is { } f) vp.FeetPerInch = f;
        else
        {
            var existing = sheet.Viewports.Where(v => v.Kind == ViewportKind.Plan).Select(v => v.FeetPerInch).ToList();
            var candidates = existing.Count > 0 ? existing.Take(1).Concat(DrawingScale.Standard.Select(s => s.FeetPerInch)) : DrawingScale.Standard.Select(s => s.FeetPerInch);
            vp.FeetPerInch = candidates.FirstOrDefault(c => Fits(doc, sheet, vp, c, free), DrawingScale.Standard[^1].FeetPerInch);
        }
        Place(doc, sheet, vp, free, top: false);
        sheet.Viewports.Add(vp);
        return vp;
    }

    public static Viewport AddSchedule(Document doc, Sheet sheet, ScheduleKind kind)
    {
        var vp = new Viewport { Kind = ViewportKind.Schedule, Schedule = kind, Number = NextViewNumber(sheet) };
        Place(doc, sheet, vp, FreeSpace(doc, sheet), top: true);
        sheet.Viewports.Add(vp);
        return vp;
    }

    private static int NextViewNumber(Sheet s) => s.Viewports.Count == 0 ? 1 : s.Viewports.Max(v => v.Number) + 1;

    private static bool Fits(Document doc, Sheet sheet, Viewport vp, double fpi, SheetRect free)
    {
        vp.FeetPerInch = fpi;
        var (w, h) = SheetRenderer.Size(doc, vp, sheet.Paper);
        return w <= free.Width + 1e-9 && h + Gap <= free.Height + 1e-9;
    }

    /// <summary>The largest empty band of the drawing area: right of everything, or below it.</summary>
    public static SheetRect FreeSpace(Document doc, Sheet sheet)
    {
        var area = SheetRenderer.DrawingArea(sheet.Paper);
        if (sheet.Viewports.Count == 0) return area;
        var boxes = sheet.Viewports.Select(v => Outer(doc, v, sheet.Paper)).ToList();
        var right = new SheetRect(boxes.Max(b => b.X1) + Gap, area.Y0, area.X1, area.Y1);
        var below = new SheetRect(area.X0, area.Y0, area.X1, boxes.Min(b => b.Y0) - Gap);
        var bands = new[] { right, below }.Where(b => b.Width > 0 && b.Height > 0).ToList();
        return bands.Count == 0 ? area : bands.OrderByDescending(b => b.Width * b.Height).First();
    }

    private static void Place(Document doc, Sheet sheet, Viewport vp, SheetRect free, bool top)
    {
        var (w, h) = SheetRenderer.Size(doc, vp, sheet.Paper);
        double extra = vp.Kind == ViewportKind.Plan ? Gap : 0; // the view title sits under a plan
        double cx = top ? free.X0 + w / 2 : free.Center.X;
        double cy = top ? free.Y1 - h / 2 : free.Center.Y + extra / 2;
        vp.Center = new Vec2(cx, cy);
    }

    /// <summary>A viewport's box including its view title.</summary>
    public static SheetRect Outer(Document doc, Viewport vp, SheetSize paper)
    {
        var b = SheetRenderer.Bounds(doc, vp, paper);
        return vp.Kind == ViewportKind.Plan ? b with { Y0 = b.Y0 - Gap } : b;
    }

    /// <summary>Problems a sheet has: views off the drawing area, overlapping, or showing nothing.</summary>
    public static List<string> Issues(Document doc, Sheet sheet)
    {
        var issues = new List<string>();
        var area = SheetRenderer.DrawingArea(sheet.Paper);
        var boxes = sheet.Viewports.Select(v => (v, box: Outer(doc, v, sheet.Paper))).ToList();
        foreach (var (v, box) in boxes)
        {
            string name = Name(doc, v);
            if (!box.Inside(area)) issues.Add($"{name} runs off the drawing area");
            if (v.Kind == ViewportKind.Plan && (v.LevelId is not { } l || doc.Project.Level(l) == null)) issues.Add($"{name}: its level has been deleted");
        }
        for (int i = 0; i < boxes.Count; i++)
            for (int j = i + 1; j < boxes.Count; j++)
                if (boxes[i].box.Overlaps(boxes[j].box)) issues.Add($"{Name(doc, boxes[i].v)} overlaps {Name(doc, boxes[j].v)}");
        if (sheet.Viewports.GroupBy(v => v.Number).Any(g => g.Count() > 1)) issues.Add("two views share a number");
        return issues;
    }

    public static string Name(Document doc, Viewport v) =>
        !string.IsNullOrWhiteSpace(v.Title) ? v.Title
        : v.Kind == ViewportKind.Schedule ? $"{v.Schedule} schedule"
        : v.LevelId is { } l && doc.Project.Level(l) is { } lv ? $"{lv.Name} plan" : "plan";

    /// <summary>
    /// A starting set: one floor plan sheet per storey (A-101, A-102...) and a schedule sheet (A-601)
    /// with the door, window and room schedules, running on to A-602... when they do not fit. Sheets that already exist by number are left alone.
    /// </summary>
    public static List<Sheet> DefaultSet(Document doc, string size = "ARCH D (36 x 24)")
    {
        var p = doc.Project;
        var made = new List<Sheet>();
        int n = 1;
        foreach (var lvl in p.Levels.Where(l => l.IsStorey).OrderBy(l => l.Elevation))
        {
            string number = $"A-1{n++:00}";
            if (p.Sheets.Any(s => s.Number == number)) continue;
            var s = AddSheet(p, number, $"{lvl.Name} Plan", size);
            AddPlan(doc, s, lvl.Id);
            made.Add(s);
        }
        if (p.Sheets.All(s => s.Number != "A-601"))
        {
            // schedules go on A-601 until it is full, then onto the next sheet in the series
            Sheet? sch = null;
            foreach (var k in new[] { ScheduleKind.Doors, ScheduleKind.Windows, ScheduleKind.Rooms })
            {
                if (sch != null)
                {
                    var v = AddSchedule(doc, sch, k);
                    if (Issues(doc, sch).Count == 0) continue;
                    sch.Viewports.Remove(v);
                }
                sch = AddSheet(p, NextNumber(p, "A-6"), "Schedules", size);
                AddSchedule(doc, sch, k);
                made.Add(sch);
            }
        }
        // every plan on the set at one scale, the largest that fits them all
        var plans = made.SelectMany(s => s.Viewports.Where(v => v.Kind == ViewportKind.Plan).Select(v => (s, v))).ToList();
        if (plans.Count > 1)
        {
            double common = plans.Max(x => x.v.FeetPerInch);
            foreach (var (s, v) in plans)
            {
                v.FeetPerInch = common;
                var area = SheetRenderer.DrawingArea(s.Paper);
                v.Center = new Vec2(area.Center.X, area.Center.Y + Gap / 2);
            }
        }
        return made;
    }
}
