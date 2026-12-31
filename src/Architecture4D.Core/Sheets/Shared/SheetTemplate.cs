using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Architecture4D.Core.Sheets.Shared;

/// <summary>What sort of standard a template is, which is how the library is browsed.</summary>
public enum TemplateCategory
{
    Civil,
    Survey,
    Agency,
    Company,
    ProjectSpecific,
    /// <summary>Architecture 4D's sheets. Written by name, so Civil Survey 4D reads one as Civil until it knows the word.</summary>
    Architecture,
}

/// <summary>
/// Where a field goes on the sheet, and how it is lettered there.
///
/// In sheet inches from the top left of the paper, which is the only frame a title block can be laid out in:
/// it has to be in the same place on an ANSI D and an ARCH D, and a template built in fractions of the sheet
/// would move everything when the paper changed.
/// </summary>
public sealed class FieldPlacement
{
    /// <summary>Which field goes here, by its key.</summary>
    public string Key { get; set; } = "";

    /// <summary>The region it has, in sheet inches.</summary>
    public Rect Region { get; set; }

    /// <summary>
    /// What this template calls it, where that differs from the field's own label.
    ///
    /// A field is the same project property wherever it appears, and an office that calls the job number
    /// "W.O. NUMBER" should not need a field of its own for it. Blank means use the field's label.
    /// </summary>
    public string Label { get; set; } = "";

    /// <summary>Whether to letter the label above the value at all.</summary>
    public bool ShowLabel { get; set; } = true;

    /// <summary>The height to letter the value at, in sheet inches.</summary>
    public double TextHeight { get; set; } = 0.13;

    /// <summary>The smallest it may be reduced to when the text is too long. The same forbids reducing.</summary>
    public double LeastHeight { get; set; } = 0.08;

    /// <summary>Whether long text may be broken onto more lines.</summary>
    public bool Wrap { get; set; } = true;

    public FieldJustify Justify { get; set; } = FieldJustify.Left;

    /// <summary>Whether the region is ruled, which is how a title block's cells read.</summary>
    public bool Ruled { get; set; } = true;

    /// <summary>Bold, for the project name and the sheet number.</summary>
    public bool Heavy { get; set; }

    public FieldPlacement Copy() => new()
    {
        Key = Key, Region = Region, Label = Label, ShowLabel = ShowLabel,
        TextHeight = TextHeight, LeastHeight = LeastHeight, Wrap = Wrap,
        Justify = Justify, Ruled = Ruled, Heavy = Heavy,
    };
}

/// <summary>Where a viewport goes, and what it is to show.</summary>
public sealed class ViewportFrame
{
    /// <summary>What the template calls it: "PLAN", "PROFILE", "KEY MAP".</summary>
    public string Name { get; set; } = "PLAN";

    /// <summary>The region it fills, in sheet inches.</summary>
    public Rect Region { get; set; }

    /// <summary>What scale it is set to when the sheet is made. Drawing units to the paper inch.</summary>
    public double Scale { get; set; } = 40;

    /// <summary>Where north is on the sheet, in degrees clockwise from up. Nought is north up.</summary>
    public double Rotation { get; set; }

    /// <summary>Whether it is locked to its scale once made, which is what stops a stray rescale.</summary>
    public bool Locked { get; set; } = true;

    public ViewportFrame Copy() => new()
    {
        Name = Name, Region = Region, Scale = Scale, Rotation = Rotation, Locked = Locked,
    };
}

/// <summary>Where the vicinity map goes.</summary>
public sealed class MapRegion
{
    public string Name { get; set; } = "VICINITY MAP";

    public Rect Region { get; set; }

    /// <summary>Whether to letter a caption under it.</summary>
    public bool Caption { get; set; } = true;

    public MapRegion Copy() => new() { Name = Name, Region = Region, Caption = Caption };
}

/// <summary>
/// Where the revision block goes, and how much of it there is room for.
///
/// The row count is a limit and not a count: a sheet on its first issue has no revisions and still has the
/// block ruled, and a sheet on its ninth revision with room for six rows shows the last six and keeps the
/// rest in the record. Which is the behaviour the spec asks for, and the reason the history is kept apart
/// from what is drawn.
/// </summary>
public sealed class RevisionBlock
{
    public Rect Region { get; set; }

    /// <summary>How many rows there is room for.</summary>
    public int Rows { get; set; } = 6;

    /// <summary>Whether the newest goes at the top. The other way up is also a standard.</summary>
    public bool NewestFirst { get; set; } = true;

    public double TextHeight { get; set; } = 0.09;

    public RevisionBlock Copy() => new()
    {
        Region = Region, Rows = Rows, NewestFirst = NewestFirst, TextHeight = TextHeight,
    };
}

/// <summary>
/// A sheet template: the layout a sheet is made from.
///
/// Everything a sheet carries that is not project data: where the border is, what fields go where, where the
/// viewports and the vicinity map sit, and where the revisions are listed. A sheet made from it holds the
/// template's name and nothing else of it, so a template edited later changes every sheet made from it -
/// which is the whole reason for having one.
/// </summary>
public sealed class SheetTemplate
{
    public string Id { get; set; } = "";

    public string Name { get; set; } = "";

    public TemplateCategory Category { get; set; } = TemplateCategory.Civil;

    /// <summary>The paper it is laid out for.</summary>
    public SheetSize Size { get; set; } = SheetStore.DefaultSize;

    public double Margin { get; set; } = 0.5;

    /// <summary>The title block strip down the right-hand edge, in inches. Nought means none.</summary>
    public double TitleBlockWidth { get; set; } = 3.0;

    /// <summary>Whether this came in from somebody else's drawing rather than being laid out here.</summary>
    public bool Imported { get; set; }

    /// <summary>Where the logo goes, where the template has one.</summary>
    public Rect LogoRegion { get; set; }

    public List<FieldPlacement> Fields { get; } = new();

    /// <summary>
    /// Linework borrowed from an imported sheet, in sheet inches.
    ///
    /// An office that has drawn its sheets a certain way for twenty years is not going to recreate them, and
    /// an agency sheet cannot be recreated at all - so the border and the ruled cells come across as they
    /// were found. A template laid out here has none of this and draws its own; an imported one has all of
    /// it and the program draws no margin or title block over the top.
    /// </summary>
    public List<TemplateStroke> Borrowed { get; } = new();

    /// <summary>
    /// Standing lettering: the captions and the general notes an imported sheet carries.
    ///
    /// Kept as it was found rather than being made into fields, because it never changes. A general note
    /// along the bottom of an agency sheet is not project data and a field for it is a field nobody fills
    /// in.
    /// </summary>
    public List<TemplateWords> Lettering { get; } = new();
    public List<ViewportFrame> Frames { get; } = new();
    public List<MapRegion> Maps { get; } = new();

    public RevisionBlock? Revisions { get; set; }

    /// <summary>Whether this is the job's own rather than the office standard.</summary>
    public bool OfTheProject { get; set; }

    /// <summary>
    /// What the sheet designer drew: the border, the zone grid, the linework and the standing lettering.
    /// A template with a design draws its own furniture, so the fixed title block strip is not drawn.
    /// </summary>
    public SheetDesign? Design { get; set; }

    /// <summary>Whether this came from the template library on disk rather than the drawing.</summary>
    public bool FromLibrary { get; set; }

    /// <summary>The keys this template asks for, which is what the project dialog is generated from.</summary>
    public IEnumerable<string> Asks => Fields.Select(f => f.Key).Distinct(StringComparer.OrdinalIgnoreCase);

    public string Describe =>
        $"{Id,-14} {Name,-32} {Category,-16} {Size.Name,-20} " +
        $"{Fields.Count} field(s), {Frames.Count} viewport(s)" +
        (Maps.Count > 0 ? ", a map" : "") +
        (Revisions != null ? ", revisions" : "") +
        (Imported ? $"  [imported, {Borrowed.Count} line(s)]" : "") +
        (OfTheProject ? "  ← this job's" : "");

    public SheetTemplate Copy(string? id = null, string? name = null)
    {
        var made = new SheetTemplate
        {
            Id = id ?? Id, Name = name ?? Name, Category = Category, Size = Size,
            Margin = Margin, TitleBlockWidth = TitleBlockWidth, Imported = Imported,
            LogoRegion = LogoRegion, OfTheProject = OfTheProject,
            Revisions = Revisions?.Copy(), Design = Design?.Copy(), FromLibrary = FromLibrary,
        };

        made.Fields.AddRange(Fields.Select(f => f.Copy()));
        made.Borrowed.AddRange(Borrowed);
        made.Lettering.AddRange(Lettering);
        made.Frames.AddRange(Frames.Select(f => f.Copy()));
        made.Maps.AddRange(Maps.Select(m => m.Copy()));

        return made;
    }

    /// <summary>
    /// The drawable area: inside the margin and clear of the title block.
    ///
    /// What a viewport frame defaults to filling, and what a template laid out by hand is checked against.
    /// </summary>
    public Rect Drawable =>
        new(Margin, Margin,
            Math.Max(Size.WidthIn - Margin * 2 - TitleBlockWidth, 0),
            Math.Max(Size.HeightIn - Margin * 2, 0));

    /// <summary>The title block strip itself.</summary>
    public Rect TitleBlock =>
        TitleBlockWidth <= 0
            ? Rect.Empty
            : new Rect(Size.WidthIn - Margin - TitleBlockWidth, Margin,
                       TitleBlockWidth, Math.Max(Size.HeightIn - Margin * 2, 0));

    /// <summary>
    /// Anything laid out off the paper or overlapping something else it should not.
    ///
    /// A template is laid out by hand and by import, and both produce regions in the wrong place. Said when
    /// the template is listed rather than when a sheet is drawn, because a field half off the paper is a
    /// fault in the template and not in the sheet.
    /// </summary>
    public List<string> Faults()
    {
        var found = new List<string>();
        var paper = new Rect(0, 0, Size.WidthIn, Size.HeightIn);

        void Check(string what, Rect r)
        {
            if (r.Width <= 0 || r.Height <= 0) { found.Add($"{what} has no size"); return; }

            if (!paper.Contains(r))
                found.Add($"{what} is off the paper");
        }

        foreach (var f in Fields)
        {
            Check($"the {Label(f)} field", f.Region);

            if (!SmartFields.Known(f.Key))
                found.Add($"the {f.Key} field is not in the catalogue");

            if (f.LeastHeight > f.TextHeight + 1e-9)
                found.Add($"the {Label(f)} field's least height is more than the height it asks for");
        }

        foreach (var v in Frames) Check($"the {v.Name} viewport", v.Region);
        foreach (var m in Maps) Check($"the {m.Name} region", m.Region);

        if (Revisions != null)
        {
            Check("the revision block", Revisions.Region);

            if (Revisions.Rows < 1) found.Add("the revision block has room for no rows");
        }

        // Two fields on top of each other is almost always a mapping mistake, and it is invisible on the
        // sheet because one is drawn over the other.
        //
        // Sharing an edge is not overlapping, and that distinction is the whole of this. A title block is a
        // stack of rows where each row's bottom is the next row's top, and Rect.IntersectsWith counts
        // touching as intersecting - so the first version of this reported ten overlaps in a perfectly good
        // eleven row block, which would have had every template in the office looking broken.
        for (int i = 0; i < Fields.Count; i++)
            for (int j = i + 1; j < Fields.Count; j++)
                if (Overlap(Fields[i].Region, Fields[j].Region) > 0.0004)
                    found.Add($"the {Label(Fields[i])} and {Label(Fields[j])} fields overlap");

        return found;
    }

    /// <summary>
    /// How much ground two regions actually share, in square inches.
    ///
    /// A twentieth of an inch square is the threshold the caller uses, which is below anything a drafter
    /// would have meant and well above the rounding in a laid-out or imported region.
    /// </summary>
    private static double Overlap(Rect a, Rect b)
    {
        if (a.IsEmpty || b.IsEmpty) return 0;

        double w = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left);
        double h = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);

        return w > 0 && h > 0 ? w * h : 0;
    }

    /// <summary>What a placement is called, for a message.</summary>
    public string Label(FieldPlacement of) =>
        of.Label.Length > 0 ? of.Label : SmartFields.Find(of.Key)?.Label ?? of.Key;
}

/// <summary>
/// The sheet templates: the office's own, and whatever this job has added or taken over.
///
/// The two tiers again, for the reason they exist everywhere else in this program: an office standard a job
/// can quietly edit is not a standard, and one it cannot depart from is one nobody keeps to.
/// </summary>
public static class SheetTemplates
{
    public const string Standard = "C-PLAN";

    public static ObservableCollection<SheetTemplate> Project => SheetStore.Data.Templates;

    public static event Action? Changed;

    public static void Notify() => Changed?.Invoke();

    private static List<SheetTemplate>? _office;

    public static IReadOnlyList<SheetTemplate> Office => _office ??= Build();

    /// <summary>
    /// The starter templates the spec asks be shipped.
    ///
    /// Four, laid out on ANSI D with a three inch title block, which is what the sheet renderer already drew
    /// by hand. The civil plan sheet is that same block expressed as field placements, so a drawing opened
    /// from before this change looks the same - which is the test of whether the layout was described
    /// honestly or merely approximated.
    /// </summary>
    private static List<SheetTemplate> Build() => new()
    {
        TitleBlockTemplate("C-PLAN", "Civil plan sheet", TemplateCategory.Civil, 40),
        TitleBlockTemplate("C-DETAIL", "Civil detail sheet", TemplateCategory.Civil, 40, viewport: false),
        TitleBlockTemplate("S-BOUNDARY", "Boundary survey", TemplateCategory.Survey, 20, map: true),
        TitleBlockTemplate("C-TITLE", "Title sheet", TemplateCategory.Company, 100, map: true,
                           viewport: false),
        // Architecture 4D's, on ARCH D in the same title block, with a heavy-and-thin border
        Architectural(TitleBlockTemplate("A-PLAN", "Architectural plan sheet", TemplateCategory.Architecture, 4, paper: "ARCH D (24 x 36)")),
        Architectural(TitleBlockTemplate("A-ELEV", "Architectural elevations", TemplateCategory.Architecture, 8, paper: "ARCH D (24 x 36)")),
        Architectural(TitleBlockTemplate("A-SECT", "Architectural sections", TemplateCategory.Architecture, 8, paper: "ARCH D (24 x 36)")),
        Architectural(TitleBlockTemplate("A-SCHED", "Schedules", TemplateCategory.Architecture, 8, viewport: false, paper: "ARCH D (24 x 36)")),
        Architectural(TitleBlockTemplate("A-TITLE", "Cover sheet", TemplateCategory.Architecture, 30, map: true, viewport: false, paper: "ARCH D (24 x 36)")),
    };

    /// <summary>A heavy border with a thin line inside it, round the margin, as architectural sheets are ruled.</summary>
    private static SheetTemplate Architectural(SheetTemplate t)
    {
        t.Design = new SheetDesign { Border = SheetBorder.HeavyThin, Inset = t.Margin };
        return t;
    }

    /// <summary>
    /// A template laid out like the title block this program drew before there were templates.
    ///
    /// The rows are the same rows, bottom up, at the same heights: that block was eleven hard-coded rows in
    /// the renderer, and describing it as placements is what makes it editable. The arithmetic is done once
    /// here rather than in each of the four, because four copies of a layout is three chances to get one
    /// wrong.
    /// </summary>
    private static SheetTemplate TitleBlockTemplate(string id, string name, TemplateCategory category,
                                                    double scale, bool map = false, bool viewport = true, string? paper = null)
    {
        var made = new SheetTemplate
        {
            Id = id, Name = name, Category = category,
            Size = paper != null ? SheetSize.Find(paper) : SheetStore.DefaultSize,
            Margin = 0.5,
            TitleBlockWidth = 3.0,
        };

        var block = made.TitleBlock;

        double x = block.X + 0.08;
        double w = block.Width - 0.16;

        // The firm across the top, then the rows upward from the bottom.
        made.LogoRegion = new Rect(x, block.Y + 0.08, w, 0.5);

        made.Fields.Add(new FieldPlacement
        {
            Key = "FIRM", Region = new Rect(x, block.Y + 0.62, w, 0.4),
            ShowLabel = false, TextHeight = 0.19, LeastHeight = 0.12,
            Justify = FieldJustify.Centre, Heavy = true, Wrap = false,
        });

        // Bottom up, the same eleven rows the renderer drew.
        var rows = new (string Key, string Label, double H, double Size)[]
        {
            ("SHEET_NO", "SHEET", 0.55, 0.26),
            ("ISSUE_DATE", "DATE", 0.34, 0.13),
            ("JOB_NO", "JOB No.", 0.34, 0.13),
            ("REVISION", "REVISION", 0.34, 0.13),
            ("CHECKED_BY", "CHECKED", 0.34, 0.13),
            ("DRAWN_BY", "DRAWN", 0.34, 0.13),
            ("SCALE", "SCALE", 0.34, 0.13),
            ("SHEET_TITLE", "SHEET TITLE", 0.62, 0.15),
            ("PROJECT_ADDRESS", "ADDRESS", 0.50, 0.12),
            ("CLIENT", "CLIENT", 0.44, 0.13),
            ("PROJECT", "PROJECT", 0.62, 0.15),
        };

        double y = block.Y + block.Height;

        foreach (var (key, label, h, size) in rows)
        {
            y -= h;

            if (y < block.Y) break;

            made.Fields.Add(new FieldPlacement
            {
                Key = key, Label = label,
                Region = new Rect(x, y, w, h),
                TextHeight = size,
                LeastHeight = Math.Max(size * 0.6, 0.07),
                Heavy = key is "SHEET_NO" or "SHEET_TITLE" or "PROJECT",
                Wrap = key is "PROJECT" or "PROJECT_ADDRESS" or "SHEET_TITLE",
            });
        }

        // What is left between the firm and the rows is where a revision block goes, which is what that
        // space is for on a drawn sheet.
        double spare = y - (block.Y + 1.05);

        if (spare > 0.8)
            made.Revisions = new RevisionBlock
            {
                Region = new Rect(x, block.Y + 1.05, w, Math.Min(spare, 1.8)),
                Rows = 6,
            };

        if (viewport)
            made.Frames.Add(new ViewportFrame
            {
                Name = "PLAN",
                Region = Inset(made.Drawable, 0.1),
                Scale = scale,
            });

        if (map)
        {
            // Top left of the drawable area, which is where a vicinity map goes on a title sheet.
            var d = made.Drawable;

            made.Maps.Add(new MapRegion
            {
                Name = "VICINITY MAP",
                Region = new Rect(d.X + 0.2, d.Y + 0.2, 4.5, 3.5),
            });
        }

        return made;
    }

    private static Rect Inset(Rect r, double by) =>
        new(r.X + by, r.Y + by, Math.Max(r.Width - by * 2, 0), Math.Max(r.Height - by * 2, 0));

    /// <summary>The templates saved to the library folder, which every job can use.</summary>
    public static List<SheetTemplate> Library { get; } = new();

    public static List<SheetTemplate> All()
    {
        var all = Project.ToList();

        foreach (var saved in Library)
            if (!all.Any(t => string.Equals(t.Id, saved.Id, StringComparison.OrdinalIgnoreCase)))
                all.Add(saved);

        foreach (var standard in Office)
            if (!all.Any(t => string.Equals(t.Id, standard.Id, StringComparison.OrdinalIgnoreCase)))
                all.Add(standard);

        return all.OrderBy(t => t.Category).ThenBy(t => t.Id, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>A template by id, falling back to the standard, because every sheet has to be drawn somehow.</summary>
    public static SheetTemplate For(string? id)
    {
        if (id is { Length: > 0 })
        {
            var mine = Project.FirstOrDefault(
                t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));

            if (mine != null) return mine;

            var saved = Library.FirstOrDefault(
                t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));

            if (saved != null) return saved;

            var standard = Office.FirstOrDefault(
                t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));

            if (standard != null) return standard;
        }

        return Office.First(t => t.Id == Standard);
    }

    public static bool Known(string? id) =>
        id is { Length: > 0 } &&
        All().Any(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));

    public static bool Overridden(string id) =>
        Project.Any(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase)) &&
        Office.Any(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));

    public static SheetTemplate Keep(SheetTemplate template)
    {
        template.OfTheProject = true;

        var had = Project.FirstOrDefault(
            t => string.Equals(t.Id, template.Id, StringComparison.OrdinalIgnoreCase));

        if (had != null) Project.Remove(had);

        Project.Add(template);
        return template;
    }

    public static bool GiveBack(string id)
    {
        var had = Project.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));
        if (had == null) return false;

        Project.Remove(had);
        return true;
    }

    public static void Clear() => Project.Clear();
}
