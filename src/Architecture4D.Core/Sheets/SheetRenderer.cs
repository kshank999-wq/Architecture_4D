using Architecture4D.Core.Annotation;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;
using Architecture4D.Core.Schedules;
using Architecture4D.Core.Units;
using Architecture4D.Core.Views;

namespace Architecture4D.Core.Sheets;

public enum TextAlign { Left, Center, Right }

/// <summary>A line or outline on a sheet, in inches from the bottom-left corner. Weight in points; a filled outline is painted solid.</summary>
public sealed record SheetLine(IReadOnlyList<Vec2> Points, bool Closed, double Weight, bool Dashed = false, double Gray = 0, bool Filled = false);

/// <summary>Text on a sheet: <see cref="At"/> is on the baseline. Size in points; angle in degrees counter-clockwise about <see cref="At"/>.</summary>
public sealed record SheetText(Vec2 At, string Text, double Size, TextAlign Align = TextAlign.Left, bool Bold = false, double Gray = 0, double Angle = 0);

/// <summary>A rectangle on the sheet (inches), for viewport outlines and hit-testing.</summary>
public readonly record struct SheetRect(double X0, double Y0, double X1, double Y1)
{
    public double Width => X1 - X0;
    public double Height => Y1 - Y0;
    public Vec2 Center => new((X0 + X1) / 2, (Y0 + Y1) / 2);
    public bool Contains(Vec2 p) => p.X >= X0 && p.X <= X1 && p.Y >= Y0 && p.Y <= Y1;
    public bool Overlaps(SheetRect o) => X0 < o.X1 && o.X0 < X1 && Y0 < o.Y1 && o.Y0 < Y1;
    public bool Inside(SheetRect o, double tol = 1e-6) => X0 >= o.X0 - tol && X1 <= o.X1 + tol && Y0 >= o.Y0 - tol && Y1 <= o.Y1 + tol;
    public static SheetRect Around(Vec2 c, double w, double h) => new(c.X - w / 2, c.Y - h / 2, c.X + w / 2, c.Y + h / 2);
}

/// <summary>Everything printed on one sheet: what the PDF writer and the sheet view both draw.</summary>
public sealed class SheetDrawing
{
    public string Number { get; init; } = "";
    public string Title { get; init; } = "";
    public double Width { get; init; }
    public double Height { get; init; }
    public List<SheetLine> Lines { get; } = new();
    public List<SheetText> Texts { get; } = new();
    /// <summary>Each viewport's box (its drawing, not its title), for selecting and moving it.</summary>
    public Dictionary<Guid, SheetRect> Viewports { get; } = new();
    /// <summary>The area inside the border, above the title block, that views go in.</summary>
    public SheetRect DrawingArea { get; init; }
}

/// <summary>
/// Lays out and draws sheets (DOC-01): the border and title block, plan viewports drawn from each
/// element's plan linework at a true scale with room tags, marks and grid bubbles, and schedules as
/// tables. The output is plain lines and text in inches, so the PDF and the screen show the same
/// thing.
/// </summary>
public static class SheetRenderer
{
    // ------------------------------------------------------------------ text metrics (Helvetica / Arial)
    private static readonly int[] HelveticaWidths =
    {
        278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278, // 32-47
        556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556, // 48-63
        1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778, // 64-79
        667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556, // 80-95
        333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556, // 96-111
        556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584,      // 112-126
    };

    /// <summary>The width of a string in inches at a size in points.</summary>
    public static double TextWidth(string s, double size, bool bold = false)
    {
        double units = 0;
        foreach (char c in s) units += c is >= ' ' and <= '~' ? HelveticaWidths[c - 32] : 556;
        return units / 1000 * size / 72 * (bold ? 1.07 : 1);
    }

    // ------------------------------------------------------------------ sheet frame
    /// <summary>How big the border, title block and lettering are, relative to an ARCH D sheet.</summary>
    public static double Factor(SheetSize paper) => Math.Clamp(Math.Min(paper.Width / 36, paper.Height / 24), 0.4, 1.4);

    /// <summary>Where views go on a sheet: its template's drawing area (inside the margin, beside the title block), a little inset.</summary>
    public static SheetRect DrawingArea(Sheet sheet)
    {
        var paper = sheet.Paper;
        var template = Shared.SheetTemplates.For(sheet.TemplateId);
        var r = template.Drawable;
        var a = Up(new Shared.Point(r.X, r.Bottom), template.Size, paper);
        var b = Up(new Shared.Point(r.Right, r.Y), template.Size, paper);
        double pad = 0.25 * Factor(paper);
        return new SheetRect(a.X + pad, a.Y + pad, b.X - pad, b.Y - pad);
    }

    /// <summary>
    /// A point of a template (inches down from the top-left of its own paper) on this sheet (inches up from the
    /// bottom-left): what lies in the template's right or bottom half keeps its distance from that edge, so a
    /// template drawn for one size lays out on another with its title block still against the edge.
    /// </summary>
    public static Vec2 Up(Shared.Point p, SheetSize templatePaper, SheetSize paper)
    {
        double x = p.X > templatePaper.Width / 2 ? p.X + (paper.Width - templatePaper.Width) : p.X;
        double y = p.Y > templatePaper.Height / 2 ? p.Y + (paper.Height - templatePaper.Height) : p.Y;
        return new Vec2(x, paper.Height - y);
    }

    /// <summary>What a field reads when the sheet's values leave it blank: what Architecture 4D keeps on the sheet and project.</summary>
    private static string KnownField(Sheet sheet, string key)
    {
        var p = Shared.SheetStore.Project;
        return key.ToUpperInvariant() switch
        {
            "SHEET_TITLE" => sheet.Title,
            "DRAWN_BY" => sheet.DrawnBy,
            "CHECKED_BY" => sheet.CheckedBy,
            "ISSUE_DATE" => sheet.Date,
            "REVISION" => sheet.Revision,
            "PROJECT" => p?.Name ?? "",
            "FIRM" => Preferences.OfficePreferences.Current.CompanyName,
            "COORD_SYSTEM" => p != null && p.Location.CoordinateSystem != "Unspecified" ? p.Location.CoordinateSystem : "",
            "DATUM" => p != null && p.Location.VerticalDatum != "Unspecified" ? p.Location.VerticalDatum : "",
            "SHEET_OF" => p?.Sheets.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "",
            _ => "",
        };
    }

    /// <summary>The sheet's border, title block, fields, revisions and scale bar, drawn from its template as Civil Survey 4D draws them.</summary>
    private static void TemplateFrame(Sheet sheet, SheetSize paper, SheetDrawing d)
    {
        var template = Shared.SheetTemplates.For(sheet.TemplateId);
        var tp = template.Size;
        var art = Shared.TemplateArt.For(sheet, template, tp);
        Vec2 P(Shared.Point q) => Up(q, tp, paper);
        foreach (var f in art.Fills)
        {
            var r = f.Region;
            d.Lines.Add(new SheetLine(new[] { P(r.TopLeft), P(r.TopRight), P(r.BottomRight), P(r.BottomLeft) }, true, 0, Gray: f.Grey, Filled: true));
        }
        foreach (var l in art.Lines)
            d.Lines.Add(new SheetLine(new[] { P(l.A), P(l.B) }, false, l.Weight * 72));
        foreach (var t in art.Texts)
        {
            var at = P(new Shared.Point(t.At.X, t.At.Y + t.Height * 0.82));
            var align = t.Justify switch { Shared.FieldJustify.Centre => TextAlign.Center, Shared.FieldJustify.Right => TextAlign.Right, _ => TextAlign.Left };
            d.Texts.Add(new SheetText(at, t.Text, t.Height * 72, align, t.Bold));
        }
        if (Shared.TemplateArt.NorthArrowAt(sheet, template) is { } na && Shared.SheetStore.Project is { } proj)
        {
            var office = Preferences.OfficePreferences.Current;
            NorthArrows.Draw(d, P(na), -proj.Location.AngleToNorth, office.Style, office.CompanyName);
        }
    }

    public static SheetDrawing Render(Document doc, Sheet sheet)
    {
        var paper = sheet.Paper;
        Shared.SheetStore.Use(doc.Project);
        Shared.SheetArt.Fallback ??= KnownField;
        var d = new SheetDrawing { Number = sheet.Number, Title = sheet.Title, Width = paper.Width, Height = paper.Height, DrawingArea = DrawingArea(sheet) };
        TemplateFrame(sheet, paper, d);
        foreach (var vp in sheet.Viewports)
        {
            switch (vp.Kind)
            {
                case ViewportKind.Plan: DrawPlan(doc, sheet, vp, paper, d); break;
                case ViewportKind.SitePlan: DrawSitePlan(doc, vp, paper, d); break;
                case ViewportKind.Elevation: case ViewportKind.Section: DrawProjected(doc, vp, d); break;
                case ViewportKind.Detail: DrawDetail(doc, vp, d); break;
                default: DrawSchedule(doc, vp, paper, d); break;
            }
        }
        return d;
    }

    private static List<Vec2> Box(SheetRect r) => new() { new(r.X0, r.Y0), new(r.X1, r.Y0), new(r.X1, r.Y1), new(r.X0, r.Y1) };

    // ------------------------------------------------------------------ plans
    /// <summary>The model extents a plan viewport of a level shows (its elements and the grids).</summary>
    public static (Vec2 min, Vec2 max)? PlanExtents(Document doc, Guid levelId)
    {
        var pts = doc.All().Where(x => x.element.LevelId == levelId)
            .SelectMany(x => x.geometry.Plan.SelectMany(c => c.Points)
                .Concat(x.element is Room r ? r.Boundary : Enumerable.Empty<Vec2>()))
            .Concat(doc.Project.Grids.SelectMany(g => new[] { g.Start, g.End }))
            .Concat(AnnotationPoints(doc.Project, levelId))
            .ToList();
        if (pts.Count == 0) return null;
        var e = (new Vec2(pts.Min(q => q.X), pts.Min(q => q.Y)), new Vec2(pts.Max(q => q.X), pts.Max(q => q.Y)));
        // every plan centres on the project center, so plans of every level line up sheet to sheet
        return doc.Project.Location.Center is { } c ? Coordinates.CenterOn(e, c) : e;
    }

    /// <summary>Where a level's hand-placed annotation reaches (at the plan scale, which is near enough for extents).</summary>
    private static IEnumerable<Vec2> AnnotationPoints(Project p, Guid levelId)
    {
        if (p.Annotations.Count == 0) return Enumerable.Empty<Vec2>();
        var g = Annotator.Draw(p, levelId, Annotator.PlanFeetPerInch);
        return g.Lines.SelectMany(l => l.Points).Concat(g.Texts.Select(t => t.At));
    }

    /// <summary>The space a viewport takes on the sheet at its scale (its drawing, not its title).</summary>
    public static (double w, double h) Size(Document doc, Viewport vp, SheetSize paper)
    {
        if (vp.Kind == ViewportKind.Schedule)
        {
            var t = TableLayout(doc, vp, Factor(paper));
            return (t.widths.Sum(), t.height);
        }
        if (vp.Kind is ViewportKind.Elevation or ViewportKind.Section)
        {
            if (Projected(doc, vp) is not { } pv) return (1, 1);
            return ((pv.max.X - pv.min.X) / vp.FeetPerInch, (pv.max.Y - pv.min.Y) / vp.FeetPerInch);
        }
        if (vp.Kind == ViewportKind.Detail)
        {
            if (doc.Project.Details.FirstOrDefault(x => x.Id == vp.DetailId) is not { } det) return (1, 1);
            var (x0, y0, x1, y1) = det.Extents();
            double s = 1 / (vp.FeetPerInch * 12);
            return ((x1 - x0) * s + 0.3, (y1 - y0) * s + 0.3);
        }
        if (vp.Kind == ViewportKind.SitePlan)
        {
            if (SiteExtents(doc) is not { } se) return (1, 1);
            return ((se.max.X - se.min.X) / vp.FeetPerInch + 1.2, (se.max.Y - se.min.Y) / vp.FeetPerInch + 1.0);
        }
        if (vp.LevelId is not { } lid || PlanExtents(doc, lid) is not { } e) return (1, 1);
        double margin = 0.5; // grid bubbles and tags past the linework
        return ((e.max.X - e.min.X) / vp.FeetPerInch + 2 * margin, (e.max.Y - e.min.Y) / vp.FeetPerInch + 2 * margin);
    }

    public static SheetRect Bounds(Document doc, Viewport vp, SheetSize paper)
    {
        var (w, h) = Size(doc, vp, paper);
        return SheetRect.Around(vp.Center, w, h);
    }

    private static void DrawPlan(Document doc, Sheet sheet, Viewport vp, SheetSize paper, SheetDrawing d)
    {
        double k = Factor(paper);
        var p = doc.Project;
        var level = vp.LevelId is { } lid ? p.Level(lid) : null;
        var box = Bounds(doc, vp, paper);
        d.Viewports[vp.Id] = box;
        if (level == null || PlanExtents(doc, level.Id) is not { } ext)
        {
            d.Texts.Add(new SheetText(box.Center, level == null ? "(level deleted)" : "(nothing on this level)", 8, TextAlign.Center, Gray: 0.5));
            return;
        }
        var mid = (ext.min + ext.max) / 2;
        Vec2 S(Vec2 m) => vp.Center + (m - mid) / vp.FeetPerInch;

        foreach (var line in DrawingLayers.PlanLines(doc, level.Id))
        {
            var c = line.Curve;
            {
                var (w, dash) = c.Style switch
                {
                    PlanStyle.Cut => (1.0, false),
                    PlanStyle.Projection => (0.45, false),
                    PlanStyle.Hidden => (0.35, true),
                    PlanStyle.Swing => (0.25, true),
                    _ => (0.35, false),
                };
                d.Lines.Add(new SheetLine(c.Points.Select(S).ToList(), c.Closed, w, dash));
            }
        }
        foreach (var (e, g) in doc.All())
        {
            if (e.LevelId != level.Id || !doc.Project.LayerShown(DrawingLayers.Of(e))) continue;
            if (e is Room room && room.Boundary.Count >= 3)
            {
                var at = S(Polygon.Centroid(room.Boundary));
                d.Texts.Add(new SheetText(at + new Vec2(0, 0.04), room.Name.ToUpperInvariant(), 7, TextAlign.Center, Bold: true));
                string area = $"{Polygon.Area(room.Boundary):0} SF";
                d.Texts.Add(new SheetText(at + new Vec2(0, -0.1), $"{room.Mark}   {area}", 6, TextAlign.Center));
            }
            else if (e is FamilyInstance && !string.IsNullOrEmpty(e.Mark) && g.Plan.Count > 0)
            {
                var pts = g.Plan.SelectMany(c => c.Points).ToList();
                var at = S(new Vec2(pts.Average(q => q.X), pts.Average(q => q.Y))) + new Vec2(0, 0.12);
                double r = Math.Max(0.07, TextWidth(e.Mark!, 5.5) / 2 + 0.03);
                d.Lines.Add(new SheetLine(Circle(at + new Vec2(0, 0.025), r), true, 0.35));
                d.Texts.Add(new SheetText(at, e.Mark!, 5.5, TextAlign.Center));
            }
        }

        var notes = Annotator.Draw(p, level.Id, vp.FeetPerInch);
        foreach (var l in notes.Lines)
            d.Lines.Add(new SheetLine(l.Points.Select(S).ToList(), l.Closed, l.Weight, Filled: l.Filled));
        foreach (var t in notes.Texts)
            d.Texts.Add(new SheetText(S(t.At), t.Text, t.Size, t.Align, t.Bold, Angle: t.Angle));

        var marks = ViewMarks.Draw(p, vp.FeetPerInch);
        foreach (var l in marks.Lines)
            d.Lines.Add(new SheetLine(l.Points.Select(S).ToList(), l.Closed, l.Weight, Filled: l.Filled));
        foreach (var t in marks.Texts)
            d.Texts.Add(new SheetText(S(t.At), t.Text, t.Size, t.Align, t.Bold, Angle: t.Angle));

        foreach (var gl in p.Grids.Where(_ => p.LayerShown(DrawingLayers.Grids)))
        {
            Vec2 a = S(gl.Start), b = S(gl.End);
            var dir = (b - a).Normalized();
            const double r = 0.15;
            var c = a - dir * r;
            d.Lines.Add(new SheetLine(new[] { a, b }, false, 0.35, Dashed: true));
            d.Lines.Add(new SheetLine(Circle(c, r), true, 0.5));
            d.Texts.Add(new SheetText(c + new Vec2(0, -0.04), gl.Name, 9, TextAlign.Center));
        }

        // A plan has the model's +Y up the paper, so its arrow points to true north: the angle to north the other way.
        var office = Preferences.OfficePreferences.Current;
        NorthArrows.Draw(d, new Vec2(box.X1 - 0.35, box.Y0 - 0.42), -p.Location.AngleToNorth, office.Style, office.CompanyName, 0.28);
        ViewTitle(d, vp, box, string.IsNullOrWhiteSpace(vp.Title) ? level.Name.ToUpperInvariant() + " PLAN" : vp.Title, DrawingScale.LabelFor(vp.FeetPerInch));
    }

    // ------------------------------------------------------------------ site plan
    /// <summary>The storey the building stands on: the site plan shows it.</summary>
    public static Level? SiteLevel(Project p) => p.Levels.Where(l => l.IsStorey).OrderBy(l => l.Elevation).FirstOrDefault();

    /// <summary>The building's outline on the site: its ground floor slabs, or its walls if it has none.</summary>
    public static List<IReadOnlyList<Vec2>> BuildingOutline(Document doc)
    {
        var o = new List<IReadOnlyList<Vec2>>();
        if (SiteLevel(doc.Project) is not { } site) return o;
        var floors = doc.Project.Elements.OfType<Floor>().Where(f => f.LevelId == site.Id && f.Boundary.Count >= 3 && f.Offset > -0.25).ToList();
        foreach (var f in floors) o.Add(f.Boundary);
        if (o.Count == 0)
            foreach (var w in doc.Project.Elements.OfType<Wall>().Where(w => w.LevelId == site.Id))
                o.Add(new[] { w.Start, w.End });
        return o;
    }

    /// <summary>What a site plan takes in: the building, and every linked drawing that is turned on.</summary>
    public static (Vec2 min, Vec2 max)? SiteExtents(Document doc)
    {
        var p = doc.Project;
        var pts = BuildingOutline(doc).SelectMany(x => x)
            .Concat(p.Elements.OfType<Roof>().SelectMany(r => doc.Geometry(r).Plan.SelectMany(c => c.Points)))
            .Concat(doc.Linked.Where(c => c.link.Visible).SelectMany(c => c.data.Linework.SelectMany(l => l.Points)
                .Select(v => Interop.CivilOverlay.ToModel(p, c.link, v).XY)))
            .ToList();
        if (pts.Count == 0) return null;
        var e = (new Vec2(pts.Min(q => q.X), pts.Min(q => q.Y)), new Vec2(pts.Max(q => q.X), pts.Max(q => q.Y)));
        return p.Location.Center is { } c ? Coordinates.CenterOn(e, c) : e;
    }

    /// <summary>
    /// A site plan: the building's outline heavy, its roof dashed, over the linked civil drawings (their
    /// linework light, their labels and dimensions lettered in feet and inches at 3/32"), with a north
    /// arrow and the survey point. Everything is placed through the same survey point both programs use.
    /// </summary>
    private static void DrawSitePlan(Document doc, Viewport vp, SheetSize paper, SheetDrawing d)
    {
        var p = doc.Project;
        var box = Bounds(doc, vp, paper);
        d.Viewports[vp.Id] = box;
        if (SiteExtents(doc) is not { } ext)
        {
            d.Texts.Add(new SheetText(box.Center, "(no building and no linked drawing)", 8, TextAlign.Center, Gray: 0.5));
            return;
        }
        var mid = (ext.min + ext.max) / 2;
        Vec2 S(Vec2 m) => vp.Center + (m - mid) / vp.FeetPerInch;

        foreach (var (link, data) in doc.Linked.Where(c => c.link.Visible && c.link.ShowLinework))
        {
            foreach (var l in data.Linework)
                if (l.Points.Count >= 2)
                    d.Lines.Add(new SheetLine(l.Points.Select(v => S(Interop.CivilOverlay.ToModel(p, link, v).XY)).ToList(), l.Closed, 0.3, Gray: 0.35));
            foreach (var t in Interop.CivilOverlay.Labels(p, link, data, vp.FeetPerInch))
                foreach (var (line, k) in t.Text.Split('\n').Select((x, i) => (x, i)))
                {
                    double a = t.Rotation * Math.PI / 180;
                    var down = new Vec2(Math.Sin(a), -Math.Cos(a)) * (k * Interop.CivilOverlay.LabelPaperInches * 1.4);
                    d.Texts.Add(new SheetText(S(t.At) + down, line, Interop.CivilOverlay.LabelPaperInches * 72, Gray: 0.2, Angle: t.Rotation));
                }
        }

        foreach (var outline in BuildingOutline(doc))
            d.Lines.Add(new SheetLine(outline.Select(S).ToList(), outline.Count > 2, 1.2));
        // the roof plan over it: eaves, ridges, hips and valleys, as a site plan shows a building
        foreach (var r in p.Elements.OfType<Roof>())
            foreach (var c in doc.Geometry(r).Plan)
                d.Lines.Add(new SheetLine(c.Points.Select(S).ToList(), c.Closed, 0.4, Dashed: c.Style == PlanStyle.Hidden));
        if (SiteLevel(p) is { } site)
        {
            var outline = BuildingOutline(doc).SelectMany(x => x).ToList();
            if (outline.Count > 0)
            {
                var c = S(new Vec2(outline.Average(q => q.X), outline.Average(q => q.Y)));
                d.Texts.Add(new SheetText(c, p.Name.ToUpperInvariant(), 7, TextAlign.Center, Bold: true));
                d.Texts.Add(new SheetText(c + new Vec2(0, -0.14), $"FF {Units.Length.Format(p.Location.ToSurvey(new Vec3(0, 0, site.Elevation)).Z, p.Units)}", 6, TextAlign.Center));
            }
        }

        // north arrow, true to the survey: the plan has the model's +Y up, so true north lies the angle to north
        // the other way round. The office's arrow, with the company's name in its middle.
        var prefs = Preferences.OfficePreferences.Current;
        NorthArrows.Draw(d, new Vec2(box.X1 - 0.5, box.Y1 - 0.62), -p.Location.AngleToNorth, prefs.Style, prefs.CompanyName, 0.4);

        var sp = p.Location.SurveyPointOfOrigin;
        d.Texts.Add(new SheetText(new Vec2(box.X0 + 0.1, box.Y0 + 0.12),
            p.Location.CenterSurvey is { } cs
                ? $"{p.Location.CenterName}: E {Coordinates.F4(cs.X)}, N {Coordinates.F4(cs.Y)}, EL {Coordinates.F4(cs.Z)}; {p.Location.CoordinateSystem}; project north {Coordinates.Bearing(Coordinates.ProjectNorth(p.Location))}"
                : $"Survey point of the model origin: E {sp.X:0.###}, N {sp.Y:0.###}, angle to north {p.Location.AngleToNorth:0.####}°", 5.5, Gray: 0.4));
        if (p.Location.Center is { } pc)
        {
            // the project center's mark: a circle quartered, as on the plans
            var at = S(pc);
            d.Lines.Add(new SheetLine(Circle(at, 0.08), true, 0.35));
            d.Lines.Add(new SheetLine(new[] { at + new Vec2(-0.13, 0), at + new Vec2(0.13, 0) }, false, 0.25));
            d.Lines.Add(new SheetLine(new[] { at + new Vec2(0, -0.13), at + new Vec2(0, 0.13) }, false, 0.25));
            d.Texts.Add(new SheetText(at + new Vec2(0.12, 0.1), "PC", 6, TextAlign.Left, Bold: true));
        }
        ViewTitle(d, vp, box, string.IsNullOrWhiteSpace(vp.Title) ? "SITE PLAN" : vp.Title, DrawingScale.LabelFor(vp.FeetPerInch));
    }

    // ------------------------------------------------------------------ elevations and sections
    /// <summary>The view frame of an elevation or section viewport, or null if it is not set up.</summary>
    public static ViewFrame? FrameOf(Viewport vp) => vp.Kind switch
    {
        ViewportKind.Elevation => ViewProjector.Elevation(vp.Direction ?? ViewDirection.South),
        ViewportKind.Section when vp.SectionStart is { } a && vp.SectionEnd is { } b && a.DistanceTo(b) > 1e-6 => ViewProjector.Section(a, b, vp.FarClip),
        _ => null,
    };

    /// <summary>Room to the right of an elevation for the level names, inches.</summary>
    private const double LevelLabelRoom = 1.3;

    /// <summary>The projected view and the area of it a viewport shows (with room for level marks), in view feet.</summary>
    private static (ProjectedView view, Vec2 min, Vec2 max)? Projected(Document doc, Viewport vp)
    {
        if (FrameOf(vp) is not { } f) return null;
        var v = ViewProjector.Project(doc, f);
        double k = vp.FeetPerInch, m = 0.35 * k;
        var levels = v.Levels.Where(l => l.Y >= v.Min.Y - 1 && l.Y <= v.Max.Y + 1).Select(l => l.Y).ToList();
        double top = Math.Max(v.Max.Y, levels.DefaultIfEmpty(v.Max.Y).Max() + 0.15 * k);
        var min = new Vec2(v.Min.X - m, v.Min.Y - m);
        var max = new Vec2(v.Max.X + LevelLabelRoom * k, top + m);
        // across the view, centre on the project center, so elevations and sections line up with each other and the plans
        if (doc.Project.Location.Center is { } c && !v.IsEmpty)
        {
            double cx = (new Vec3(c.X, c.Y, f.Origin.Z) - f.Origin).Dot(f.Right);
            (min, max) = Coordinates.CenterOn((min, max), new Vec2(cx, 0), y: false);
        }
        return (v, min, max);
    }

    public static string DefaultTitle(Viewport vp) => vp.Kind switch
    {
        ViewportKind.Elevation => $"{(vp.Direction ?? ViewDirection.South).ToString().ToUpperInvariant()} ELEVATION",
        ViewportKind.Section => "BUILDING SECTION",
        _ => "",
    };

    private static void DrawProjected(Document doc, Viewport vp, SheetDrawing d)
    {
        if (Projected(doc, vp) is not { } pv)
        {
            var empty = SheetRect.Around(vp.Center, 1, 1);
            d.Viewports[vp.Id] = empty;
            d.Texts.Add(new SheetText(vp.Center, "(section line not set)", 8, TextAlign.Center, Gray: 0.5));
            return;
        }
        var (v, min, max) = pv;
        double k = vp.FeetPerInch;
        var box = Bounds(doc, vp, SheetSize.Standard[0]);
        d.Viewports[vp.Id] = box;
        var mid = (min + max) / 2;
        Vec2 S(Vec2 q) => vp.Center + (q - mid) / k;

        // cut solids: a light poché under their heavy outline
        foreach (var r in v.CutRegions) d.Lines.Add(new SheetLine(r.Select(S).ToList(), true, 0.1, Gray: 0.72, Filled: true));
        foreach (var l in v.Lines) d.Lines.Add(new SheetLine(new[] { S(l.A), S(l.B) }, false, l.Weight));
        foreach (var l in v.CutLines) d.Lines.Add(new SheetLine(new[] { S(l.A), S(l.B) }, false, l.Weight));

        if (!v.IsEmpty)
        {
            // ground line, then levels as datums with their names to the right
            double x0 = v.Min.X - 0.25 * k, x1 = v.Max.X + 0.25 * k;
            d.Lines.Add(new SheetLine(new[] { S(new Vec2(x0, v.GroundY)), S(new Vec2(x1, v.GroundY)) }, false, 1.4));
            var p = doc.Project;
            foreach (var (name, y) in v.Levels)
            {
                if (y < v.Min.Y - 1 || y > v.Max.Y + 1) continue;
                var a = S(new Vec2(v.Min.X - 0.15 * k, y));
                var end = S(new Vec2(v.Max.X + 0.35 * k, y));
                d.Lines.Add(new SheetLine(new[] { a, end }, false, 0.3, Dashed: true, Gray: 0.25));
                var c = end + new Vec2(0.08, 0);
                d.Lines.Add(new SheetLine(Circle(c, 0.07), true, 0.4));
                d.Lines.Add(new SheetLine(new[] { c, c + new Vec2(0.07, 0), c + new Vec2(0, 0.07) }, true, 0.1, Filled: true));
                d.Lines.Add(new SheetLine(new[] { c, c - new Vec2(0.07, 0), c - new Vec2(0, 0.07) }, true, 0.1, Filled: true));
                d.Texts.Add(new SheetText(c + new Vec2(0.13, 0.015), name.ToUpperInvariant(), 6.5, Bold: true));
                double elev = y + (FrameOf(vp)?.Origin.Z ?? 0);
                d.Texts.Add(new SheetText(c + new Vec2(0.13, -0.1), Length.Format(elev, p.Units), 6));
            }
        }
        else d.Texts.Add(new SheetText(box.Center, "(nothing to see from here)", 8, TextAlign.Center, Gray: 0.5));

        ViewTitle(d, vp, box, string.IsNullOrWhiteSpace(vp.Title) ? DefaultTitle(vp) : vp.Title, DrawingScale.LabelFor(k));
    }

    /// <summary>A detail at its scale: its linework weighted as drawn, its notes at their paper size, and its view title.</summary>
    private static void DrawDetail(Document doc, Viewport vp, SheetDrawing d)
    {
        var box = SheetRect.Around(vp.Center, Size(doc, vp, SheetSize.Standard[0]).w, Size(doc, vp, SheetSize.Standard[0]).h);
        d.Viewports[vp.Id] = box;
        if (doc.Project.Details.FirstOrDefault(x => x.Id == vp.DetailId) is not { } det)
        {
            d.Texts.Add(new SheetText(vp.Center, "(detail deleted)", 8, TextAlign.Center, Gray: 0.5));
            return;
        }
        RenderDetail(det, vp.Center, vp.FeetPerInch, d);
        ViewTitle(d, vp, box, string.IsNullOrWhiteSpace(vp.Title) ? det.Name.ToUpperInvariant() : vp.Title, DrawingScale.LabelFor(vp.FeetPerInch));
    }

    /// <summary>A detail's linework and notes centred on a point of the sheet at a scale.</summary>
    public static void RenderDetail(Details.Detail det, Vec2 center, double feetPerInch, SheetDrawing d)
    {
        var (x0, y0, x1, y1) = det.Extents();
        double s = 1 / (feetPerInch * 12), cx = (x0 + x1) / 2, cy = (y0 + y1) / 2;
        Vec2 S(double x, double y) => center + new Vec2((x - cx) * s, (y - cy) * s);
        foreach (var l in det.Lines)
            d.Lines.Add(new SheetLine(new[] { S(l.X0, l.Y0), S(l.X1, l.Y1) }, false, l.Weight * 1.4, l.Dashed));
        foreach (var t in det.Texts)
        {
            var align = t.Anchor switch { Views.TextAnchor.Right => TextAlign.Right, Views.TextAnchor.Center => TextAlign.Center, _ => TextAlign.Left };
            d.Texts.Add(new SheetText(S(t.X, t.Y), t.Text, t.Size, align, t.Bold));
        }
    }

    /// <summary>One view (an elevation, section or plan viewport) alone on paper its own size, for the view editor.</summary>
    public static SheetDrawing ViewDrawing(Document doc, Viewport vp)
    {
        Shared.SheetStore.Use(doc.Project);
        var paper = SheetSize.Standard[0];
        var (w, h) = Size(doc, vp, paper);
        double W = w + 1.0, H = h + 1.4;
        var copy = new Viewport
        {
            Id = vp.Id, Kind = vp.Kind, LevelId = vp.LevelId, Direction = vp.Direction, SectionStart = vp.SectionStart, SectionEnd = vp.SectionEnd,
            FarClip = vp.FarClip, FeetPerInch = vp.FeetPerInch, Title = vp.Title, Number = vp.Number, Schedule = vp.Schedule, DetailId = vp.DetailId,
            Center = new Vec2(W / 2, 1.0 + h / 2),
        };
        var d = new SheetDrawing { Number = "", Title = SheetLayout.Name(doc, vp), Width = W, Height = H, DrawingArea = new SheetRect(0, 0, W, H) };
        var sheet = new Sheet { Size = paper.Name };
        switch (copy.Kind)
        {
            case ViewportKind.Plan: DrawPlan(doc, sheet, copy, paper, d); break;
            case ViewportKind.SitePlan: DrawSitePlan(doc, copy, paper, d); break;
            case ViewportKind.Elevation: case ViewportKind.Section: DrawProjected(doc, copy, d); break;
            case ViewportKind.Detail: DrawDetail(doc, copy, d); break;
            default: DrawSchedule(doc, copy, paper, d); break;
        }
        return d;
    }

    /// <summary>One detail on a sheet of its own size, with its title, for a picture or a PDF of it alone.</summary>
    public static SheetDrawing DetailDrawing(Details.Detail det, double? feetPerInch = null)
    {
        double fpi = feetPerInch ?? det.FeetPerInch;
        var (x0, y0, x1, y1) = det.Extents();
        double w = (x1 - x0) / (fpi * 12) + 1.0, h = (y1 - y0) / (fpi * 12) + 1.6;
        var d = new SheetDrawing { Number = "", Title = det.Name, Width = w, Height = h, DrawingArea = new SheetRect(0, 0, w, h) };
        var c = new Vec2(w / 2, h - 0.5 - (y1 - y0) / (fpi * 12) / 2);
        RenderDetail(det, c, fpi, d);
        var vp = new Viewport { Kind = ViewportKind.Detail, FeetPerInch = fpi, Number = 1 };
        ViewTitle(d, vp, SheetRect.Around(c, (x1 - x0) / (fpi * 12), (y1 - y0) / (fpi * 12)), det.Name.ToUpperInvariant(), DrawingScale.LabelFor(fpi));
        return d;
    }

    private static void ViewTitle(SheetDrawing d, Viewport vp, SheetRect box, string title, string scale)
    {
        double y = box.Y0 - 0.3, x = box.X0 + 0.25;
        d.Lines.Add(new SheetLine(Circle(new Vec2(x, y), 0.18), true, 0.6));
        d.Texts.Add(new SheetText(new Vec2(x, y - 0.045), vp.Number.ToString(), 9, TextAlign.Center, Bold: true));
        double tw = Math.Max(TextWidth(title, 10, true), TextWidth(scale, 7)) + 0.2;
        d.Lines.Add(new SheetLine(new[] { new Vec2(x + 0.18, y), new Vec2(x + 0.35 + tw, y) }, false, 1.0));
        d.Texts.Add(new SheetText(new Vec2(x + 0.3, y + 0.06), title, 10, Bold: true));
        d.Texts.Add(new SheetText(new Vec2(x + 0.3, y - 0.14), "SCALE: " + scale, 7));
    }

    private static List<Vec2> Circle(Vec2 c, double r)
    {
        var pts = new List<Vec2>();
        for (int i = 0; i < 32; i++) { double a = i * Math.PI * 2 / 32; pts.Add(c + new Vec2(Math.Cos(a), Math.Sin(a)) * r); }
        return pts;
    }

    // ------------------------------------------------------------------ schedules
    public static Schedule ScheduleFor(Document doc, ScheduleKind kind) => kind switch
    {
        ScheduleKind.Doors => Schedules.Schedules.Openings(doc, Category.Doors),
        ScheduleKind.Windows => Schedules.Schedules.Openings(doc, Category.Windows),
        ScheduleKind.Rooms => Schedules.Schedules.Rooms(doc),
        ScheduleKind.Lighting => Schedules.Schedules.Lighting(doc),
        ScheduleKind.Framing => Schedules.Schedules.FramingTakeoff(doc),
        ScheduleKind.Bid => Schedules.BidSchedule.Build(doc),
        ScheduleKind.Stormwater => Schedules.Schedules.Stormwater(doc),
        ScheduleKind.MepConnections => Schedules.Schedules.MepConnections(doc),
        ScheduleKind.MepConflicts => Schedules.Schedules.MepConflicts(doc),
        ScheduleKind.FramingCutList => Schedules.Schedules.FramingCutList(doc),
        ScheduleKind.MepSizing => Schedules.Schedules.MepSizing(doc),
        ScheduleKind.PanelSchedule => Schedules.Schedules.PanelSchedule(doc),
        ScheduleKind.HvacLoads => Schedules.Schedules.HvacLoads(doc),
        _ => Schedules.Schedules.Furniture(doc),
    };

    private const double BodySize = 6, HeadSize = 6.5, TitleSize = 9;

    private static (Schedule s, double[] widths, double height, double row, double titleRow) TableLayout(Document doc, Viewport vp, double k)
    {
        var s = ScheduleFor(doc, vp.Schedule ?? ScheduleKind.Doors);
        double pad = 0.12, row = 0.2, titleRow = 0.32;
        var widths = s.Columns.Select((c, i) =>
            Math.Max(TextWidth(c, HeadSize, true),
                     s.Rows.Concat(s.Totals.Count > 0 ? new[] { s.Totals } : Array.Empty<List<string>>())
                      .Select(r => i < r.Count ? TextWidth(r[i] ?? "", BodySize) : 0).DefaultIfEmpty(0).Max()) + pad).ToArray();
        double title = TextWidth(s.Title.ToUpperInvariant(), TitleSize, true) + pad;
        if (widths.Sum() < title && widths.Length > 0) widths[^1] += title - widths.Sum();
        int rows = 1 + s.Rows.Count + (s.Totals.Count > 0 ? 1 : 0);
        return (s, widths, titleRow + rows * row, row, titleRow);
    }

    private static void DrawSchedule(Document doc, Viewport vp, SheetSize paper, SheetDrawing d)
    {
        var (s, widths, height, row, titleRow) = TableLayout(doc, vp, Factor(paper));
        var box = SheetRect.Around(vp.Center, widths.Sum(), height);
        d.Viewports[vp.Id] = box;
        d.Lines.Add(new SheetLine(Box(box), true, 1.0));
        double y = box.Y1 - titleRow;
        string title = string.IsNullOrWhiteSpace(vp.Title) ? s.Title.ToUpperInvariant() : vp.Title;
        d.Texts.Add(new SheetText(new Vec2(box.Center.X, y + 0.11), title, TitleSize, TextAlign.Center, Bold: true));
        d.Lines.Add(new SheetLine(new[] { new Vec2(box.X0, y), new Vec2(box.X1, y) }, false, 0.8));

        void Row(IReadOnlyList<string> cells, double top, double size, bool bold)
        {
            double x = box.X0;
            for (int i = 0; i < widths.Length; i++)
            {
                string t = i < cells.Count ? cells[i] ?? "" : "";
                d.Texts.Add(new SheetText(new Vec2(x + 0.06, top - row + 0.065), t, size, Bold: bold));
                x += widths[i];
            }
        }
        Row(s.Columns, y, HeadSize, true);
        y -= row;
        d.Lines.Add(new SheetLine(new[] { new Vec2(box.X0, y), new Vec2(box.X1, y) }, false, 0.6));
        foreach (var r in s.Rows)
        {
            Row(r, y, BodySize, false);
            y -= row;
            d.Lines.Add(new SheetLine(new[] { new Vec2(box.X0, y), new Vec2(box.X1, y) }, false, 0.2, Gray: 0.4));
        }
        if (s.Totals.Count > 0) Row(s.Totals, y, BodySize, true);
        double cx = box.X0;
        for (int i = 0; i < widths.Length - 1; i++)
        {
            cx += widths[i];
            d.Lines.Add(new SheetLine(new[] { new Vec2(cx, box.Y1 - titleRow), new Vec2(cx, box.Y0) }, false, 0.3));
        }
    }
}
