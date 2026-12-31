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

    public static Sheet AddSheet(Project p, string? number = null, string title = "Floor Plan", string size = "ARCH D (24 x 36)", string? template = null)
    {
        number ??= NextNumber(p, "A-1");
        if (p.Sheets.Any(s => s.Number.Equals(number, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException($"there is already a sheet {number}");
        size = SheetSize.Find(size).Name;
        var s = new Sheet { Number = number, Title = title, Size = size, Date = DateTime.Today.ToString("yyyy-MM-dd"), TemplateId = template ?? TemplateFor(number) };
        p.Sheets.Add(s);
        return s;
    }

    /// <summary>The template a sheet number usually takes: A-0 cover, A-1 plans, A-2 elevations, A-3 sections, A-6 schedules.</summary>
    public static string TemplateFor(string number)
    {
        var n = number.ToUpperInvariant();
        return n.StartsWith("A-0") ? "A-TITLE" : n.StartsWith("A-2") ? "A-ELEV" : n.StartsWith("A-3") || n.StartsWith("A-5") ? "A-SECT" : n.StartsWith("A-6") ? "A-SCHED" : "A-PLAN";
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

    /// <summary>
    /// Places a site plan: the building over the linked civil drawings, at the largest site scale
    /// that fits (1/8" = 1'-0", 1/16", then the engineer's 1" = 20', 30', 40'...).
    /// </summary>
    public static Viewport AddSitePlan(Document doc, Sheet sheet, double? feetPerInch = null)
    {
        var vp = new Viewport { Kind = ViewportKind.SitePlan, LevelId = SheetRenderer.SiteLevel(doc.Project)?.Id, Number = NextViewNumber(sheet) };
        var free = FreeSpace(doc, sheet);
        if (feetPerInch is { } f) vp.FeetPerInch = f;
        else vp.FeetPerInch = DrawingScale.Site.Select(x => x.FeetPerInch).FirstOrDefault(c => Fits(doc, sheet, vp, c, free), DrawingScale.Site[^1].FeetPerInch);
        Place(doc, sheet, vp, free, top: false);
        sheet.Viewports.Add(vp);
        return vp;
    }

    /// <summary>True when the project links a drawing with something to show on a site plan.</summary>
    public static bool HasSite(Document doc) => doc.Linked.Any(c => c.link.Visible && c.data.Linework.Count > 0);

    public static Viewport AddSchedule(Document doc, Sheet sheet, ScheduleKind kind)
    {
        var vp = new Viewport { Kind = ViewportKind.Schedule, Schedule = kind, Number = NextViewNumber(sheet) };
        Place(doc, sheet, vp, FreeSpace(doc, sheet), top: true);
        sheet.Viewports.Add(vp);
        return vp;
    }

    /// <summary>
    /// Places an exterior elevation, at the scale of the project's plans if it fits, else the largest
    /// standard scale that does. Views of this kind are set out in rows from the top left.
    /// </summary>
    public static Viewport AddElevation(Document doc, Sheet sheet, Views.ViewDirection side, double? feetPerInch = null)
    {
        var vp = new Viewport { Kind = ViewportKind.Elevation, Direction = side, Number = NextViewNumber(sheet) };
        Shelve(doc, sheet, vp, feetPerInch);
        return vp;
    }

    /// <summary>Places a section cut along a line drawn in plan, looking to its left.</summary>
    public static Viewport AddSection(Document doc, Sheet sheet, Vec2 start, Vec2 end, double farClip = 30, double? feetPerInch = null)
    {
        if (start.DistanceTo(end) < 0.5) throw new ArgumentException("a section line needs to be at least 6\" long");
        var vp = new Viewport { Kind = ViewportKind.Section, SectionStart = start, SectionEnd = end, FarClip = farClip, Number = NextViewNumber(sheet) };
        Shelve(doc, sheet, vp, feetPerInch);
        return vp;
    }

    /// <summary>The scale of the plans already on the project's sheets, if any.</summary>
    private static double? PlanScale(Project p) =>
        p.Sheets.SelectMany(s => s.Viewports).Where(v => v.Kind == ViewportKind.Plan).Select(v => (double?)v.FeetPerInch).Max();

    /// <summary>Sets a drawing view out in rows from the top left of the drawing area, picking a scale that fits.</summary>
    private static void Shelve(Document doc, Sheet sheet, Viewport vp, double? feetPerInch)
    {
        var area = SheetRenderer.DrawingArea(sheet);
        var scales = feetPerInch is { } f ? new[] { f }
            : (PlanScale(doc.Project) is { } ps ? new[] { ps } : Array.Empty<double>()).Concat(DrawingScale.Standard.Select(x => x.FeetPerInch).Where(x => x >= 1)).ToArray();
        foreach (var scale in scales)
        {
            vp.FeetPerInch = scale;
            if (NextSlot(doc, sheet, vp, area) is { } c) { vp.Center = c; sheet.Viewports.Add(vp); return; }
        }
        // nothing fits: put it at the smallest scale where it would go and let Issues say so
        vp.FeetPerInch = scales[^1];
        vp.Center = NextSlot(doc, sheet, vp, area, force: true)!.Value;
        sheet.Viewports.Add(vp);
    }

    private static Vec2? NextSlot(Document doc, Sheet sheet, Viewport vp, SheetRect area, bool force = false)
    {
        var (w, h) = SheetRenderer.Size(doc, vp, sheet.Paper);
        double ho = h + Gap; // with the view title under it
        var outers = sheet.Viewports.Select(v => Outer(doc, v, sheet.Paper)).ToList();
        Vec2 At(double left, double top) => new(left + w / 2, top - h / 2);
        bool Free(double left, double top)
        {
            var r = new SheetRect(left, top - ho, left + w, top);
            return r.Inside(area) && outers.All(o => !o.Overlaps(r));
        }
        if (outers.Count == 0) return Free(area.X0, area.Y1) || force ? At(area.X0, area.Y1) : null;
        // beside the last view in its row, else a new row under everything
        var last = outers[^1];
        double rowTop = last.Y1, besideX = outers.Where(o => Math.Abs(o.Y1 - rowTop) < 1e-6).Max(o => o.X1) + Gap;
        if (Free(besideX, rowTop)) return At(besideX, rowTop);
        double below = outers.Min(o => o.Y0) - Gap;
        if (Free(area.X0, below) || force) return At(area.X0, below);
        return null;
    }

    /// <summary>
    /// The four exterior elevations on A-201 (running on to A-202... when they do not fit), at the
    /// scale of the plans if they fit.
    /// </summary>
    public static List<Sheet> AddElevationSheets(Document doc, string size = "ARCH D (24 x 36)")
    {
        var sides = new[] { Views.ViewDirection.South, Views.ViewDirection.North, Views.ViewDirection.East, Views.ViewDirection.West };
        // all four on one sheet at the plans' scale, or the next smaller one that fits, down to 1/8"
        double start = PlanScale(doc.Project) ?? 1;
        foreach (var scale in DrawingScale.Standard.Select(x => x.FeetPerInch).Where(x => x >= start - 1e-9 && x <= 8 + 1e-9))
        {
            var trial = new Sheet { Size = size };
            foreach (var side in sides) AddElevation(doc, trial, side, scale);
            if (Issues(doc, trial).Count > 0) continue;
            var one = AddSheet(doc.Project, NextNumber(doc.Project, "A-2"), "Exterior Elevations", size);
            one.Viewports.AddRange(trial.Viewports);
            return new List<Sheet> { one };
        }
        var made = new List<Sheet>();
        Sheet? sheet = null;
        foreach (var side in sides)
        {
            if (sheet != null)
            {
                var v = AddElevation(doc, sheet, side, sheet.Viewports[0].FeetPerInch);
                if (Issues(doc, sheet).Count == 0) continue;
                sheet.Viewports.Remove(v);
            }
            sheet = AddSheet(doc.Project, NextNumber(doc.Project, "A-2"), "Exterior Elevations", size);
            AddElevation(doc, sheet, side);
            made.Add(sheet);
        }
        return made;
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
        var area = SheetRenderer.DrawingArea(sheet);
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
        double extra = vp.Kind != ViewportKind.Schedule ? Gap : 0; // the view title sits under a drawing
        double cx = top ? free.X0 + w / 2 : free.Center.X;
        double cy = top ? free.Y1 - h / 2 : free.Center.Y + extra / 2;
        vp.Center = new Vec2(cx, cy);
    }

    /// <summary>A viewport's box including its view title.</summary>
    public static SheetRect Outer(Document doc, Viewport vp, SheetSize paper)
    {
        var b = SheetRenderer.Bounds(doc, vp, paper);
        return vp.Kind != ViewportKind.Schedule ? b with { Y0 = b.Y0 - Gap } : b;
    }

    /// <summary>Problems a sheet has: views off the drawing area, overlapping, or showing nothing.</summary>
    public static List<string> Issues(Document doc, Sheet sheet)
    {
        var issues = new List<string>();
        var area = SheetRenderer.DrawingArea(sheet);
        var boxes = sheet.Viewports.Select(v => (v, box: Outer(doc, v, sheet.Paper))).ToList();
        foreach (var (v, box) in boxes)
        {
            string name = Name(doc, v);
            if (!box.Inside(area)) issues.Add($"{name} runs off the drawing area");
            if (v.Kind == ViewportKind.Plan && (v.LevelId is not { } l || doc.Project.Level(l) == null)) issues.Add($"{name}: its level has been deleted");
            if (v.Kind == ViewportKind.Section && SheetRenderer.FrameOf(v) == null) issues.Add($"{name}: its section line is not set");
            if (v.Kind == ViewportKind.SitePlan && !HasSite(doc)) issues.Add($"{name}: no civil drawing is linked and turned on, so it shows the building alone");
        }
        for (int i = 0; i < boxes.Count; i++)
            for (int j = i + 1; j < boxes.Count; j++)
                if (boxes[i].box.Overlaps(boxes[j].box)) issues.Add($"{Name(doc, boxes[i].v)} overlaps {Name(doc, boxes[j].v)}");
        if (sheet.Viewports.GroupBy(v => v.Number).Any(g => g.Count() > 1)) issues.Add("two views share a number");
        return issues;
    }

    /// <summary>
    /// Puts a project detail on the detail sheets: the first free spot, top-left first, on the last detail
    /// sheet (A-501, A-502...), or a new one when it is full. Returns the viewport.
    /// </summary>
    public static Viewport AddDetail(Document doc, Details.Detail detail, string size = "ARCH D (24 x 36)")
    {
        var p = doc.Project;
        var vp = new Viewport { Kind = ViewportKind.Detail, DetailId = detail.Id, FeetPerInch = detail.FeetPerInch };
        var sheets = p.Sheets.Where(s => s.Number.StartsWith("A-5", StringComparison.OrdinalIgnoreCase)).OrderBy(s => s.Number).ToList();
        foreach (var sheet in sheets.TakeLast(1))
            if (Spot(doc, sheet, vp) is { } at) { vp.Center = at; vp.Number = NextViewNumber(sheet); sheet.Viewports.Add(vp); return vp; }
        var fresh = AddSheet(p, NextNumber(p, "A-5"), "Details", size);
        vp.Number = 1;
        vp.Center = Spot(doc, fresh, vp) ?? SheetRenderer.DrawingArea(fresh).Center;
        fresh.Viewports.Add(vp);
        return vp;
    }

    /// <summary>Where a viewport fits on a sheet without overlapping anything: tried at the drawing area's corner and beside and below each view.</summary>
    private static Vec2? Spot(Document doc, Sheet sheet, Viewport vp)
    {
        var area = SheetRenderer.DrawingArea(sheet);
        var (w, h) = SheetRenderer.Size(doc, vp, sheet.Paper);
        double hh = h + Gap;
        var boxes = sheet.Viewports.Select(v => Outer(doc, v, sheet.Paper)).ToList();
        var corners = new List<Vec2> { new(area.X0, area.Y1) };
        foreach (var b in boxes) { corners.Add(new(b.X1 + Gap, b.Y1)); corners.Add(new(b.X0, b.Y0 - Gap)); corners.Add(new(area.X0, b.Y0 - Gap)); }
        foreach (var c in corners.OrderByDescending(c => Math.Round(c.Y, 3)).ThenBy(c => c.X))
        {
            var box = new SheetRect(c.X, c.Y - hh, c.X + w, c.Y);
            if (!box.Inside(area) || boxes.Any(b => b.Overlaps(box))) continue;
            return new Vec2(c.X + w / 2, c.Y - h / 2);
        }
        return null;
    }

    /// <summary>Adds a detail to the project, and to the detail sheets when the project places them by itself.</summary>
    public static Details.Detail AddToProject(Document doc, Details.Detail detail)
    {
        var p = doc.Project;
        if (p.Details.Any(x => x.Id == detail.Id)) detail = detail.Copy();
        // a name the project does not have yet
        string name = detail.Name; int n = 2;
        while (p.Details.Any(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) name = $"{detail.Name} ({n++})";
        detail.Name = name;
        p.Details.Add(detail);
        if (p.AutoDetailSheets) AddDetail(doc, detail);
        return detail;
    }

    public static string Name(Document doc, Viewport v) =>
        !string.IsNullOrWhiteSpace(v.Title) ? v.Title
        : v.Kind == ViewportKind.Detail ? (doc.Project.Details.FirstOrDefault(d => d.Id == v.DetailId)?.Name ?? "detail")
        : v.Kind == ViewportKind.Schedule ? $"{v.Schedule} schedule"
        : v.Kind == ViewportKind.Elevation ? $"{(v.Direction ?? Views.ViewDirection.South).ToString().ToLowerInvariant()} elevation"
        : v.Kind == ViewportKind.Section ? $"section {v.Number}"
        : v.Kind == ViewportKind.SitePlan ? "site plan"
        : v.LevelId is { } l && doc.Project.Level(l) is { } lv ? $"{lv.Name} plan" : "plan";

    /// <summary>
    /// A starting set: a site plan (A-001) when a civil drawing is linked, one floor plan sheet per
    /// storey (A-101, A-102...), the exterior elevations
    /// (A-201...) and a schedule sheet (A-601) with the door, window and room schedules, running on to
    /// A-602... when they do not fit. Sheets that already exist by number are left alone.
    /// </summary>
    public static List<Sheet> DefaultSet(Document doc, string size = "ARCH D (24 x 36)")
    {
        var p = doc.Project;
        var made = new List<Sheet>();
        int n = 1;
        // a site plan first, when a civil drawing of the site is linked
        if (HasSite(doc) && p.Sheets.All(s => s.Number != "A-001"))
        {
            var site = AddSheet(p, "A-001", "Site Plan", size);
            AddSitePlan(doc, site);
            made.Add(site);
        }
        foreach (var lvl in p.Levels.Where(l => l.IsStorey).OrderBy(l => l.Elevation))
        {
            string number = $"A-1{n++:00}";
            if (p.Sheets.Any(s => s.Number == number)) continue;
            var s = AddSheet(p, number, $"{lvl.Name} Plan", size);
            AddPlan(doc, s, lvl.Id);
            made.Add(s);
        }
        // every plan on the set at one scale, the largest that fits them all
        var plans = made.SelectMany(s => s.Viewports.Where(v => v.Kind == ViewportKind.Plan).Select(v => (s, v))).ToList();
        if (plans.Count > 1)
        {
            double common = plans.Max(x => x.v.FeetPerInch);
            foreach (var (s, v) in plans)
            {
                v.FeetPerInch = common;
                var area = SheetRenderer.DrawingArea(s);
                v.Center = new Vec2(area.Center.X, area.Center.Y + Gap / 2);
            }
        }
        if (p.Sheets.All(s => s.Number != "A-201") && p.Elements.Count > 0)
            made.AddRange(AddElevationSheets(doc, size));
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
        return made;
    }
}
