using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Architecture4D.Core.Sheets.Shared;

/// <summary>
/// The groups a smart field falls into, as the spec's table lists them.
///
/// They decide two things: which page of the generated project dialog a field appears on, and what a reader
/// of that dialog is being asked about. A dialog of sixty fields in one list is a dialog nobody fills in.
/// </summary>
public enum FieldGroup
{
    Project,
    Property,
    Client,
    DesignTeam,
    ConstructionTeam,
    Survey,
    Agency,
    Sheet,
    Revision,
    Custom,
}

/// <summary>
/// Whether a field is one value for the whole job or one per sheet.
///
/// The distinction the whole system turns on. A job number is the job's, entered once, and appears on forty
/// sheets; a sheet title is that sheet's and appears once. Getting it wrong either way is painful - a
/// per-sheet job number has to be retyped forty times, and a project-wide sheet title makes every sheet say
/// the same thing.
/// </summary>
public enum FieldScope
{
    /// <summary>One value for the job, shown on every sheet that carries the field.</summary>
    Project,

    /// <summary>One value per sheet.</summary>
    Sheet,
}

/// <summary>What sort of value a field takes, which is what validates it.</summary>
public enum FieldType
{
    Text,

    /// <summary>Several lines: a legal description, a benchmark description.</summary>
    Paragraph,

    Number,
    Date,
    Email,
    Phone,
}

/// <summary>How a field's text sits in its region.</summary>
public enum FieldJustify
{
    Left,
    Centre,
    Right,
}

/// <summary>
/// A smart field: a named piece of project or sheet data, and how it is to be shown.
///
/// Not a text object. The difference matters: a text object on a title block is a string somebody typed in a
/// place, and forty sheets carrying the job number means forty strings to keep in step. A field is a
/// property of the project with a place on the sheet, so there is one value and the places read it.
/// </summary>
public sealed class SmartFieldDefinition
{
    /// <summary>
    /// What the program knows it by, and what a template's placement refers to.
    ///
    /// Short and in capitals, like a layer name, because it is typed at the command line and appears in a
    /// template's mapping. The key is not the label: a template may call PROJECT_NO "JOB No." and another
    /// may call it "W.O. NUMBER", and both refer to the same project property.
    /// </summary>
    public string Key { get; set; } = "";

    /// <summary>What the dialog and the sheet call it.</summary>
    public string Label { get; set; } = "";

    public FieldGroup Group { get; set; } = FieldGroup.Project;

    public FieldScope Scope { get; set; } = FieldScope.Project;

    public FieldType Type { get; set; } = FieldType.Text;

    /// <summary>What it holds until somebody says otherwise.</summary>
    public string Default { get; set; } = "";

    /// <summary>
    /// Whether a sheet may be issued with this blank.
    ///
    /// Warned about rather than enforced, because a job number that is not known on the day the first sheet
    /// is set up is an ordinary thing and a program that refused to make the sheet would be worked around.
    /// </summary>
    public bool Required { get; set; }

    /// <summary>Which page of the generated dialog it appears on. Nought means let the grouping decide.</summary>
    public int Page { get; set; }

    /// <summary>Where it sits within its group on the dialog.</summary>
    public int Order { get; set; }

    /// <summary>Hidden from ordinary project entry, for a field a template fills itself.</summary>
    public bool Hidden { get; set; }

    /// <summary>Not to be changed once the job is issued or approved.</summary>
    public bool Locked { get; set; }

    /// <summary>What it is for, shown beside it in the dialog.</summary>
    public string Hint { get; set; } = "";

    /// <summary>Whether a value is any good, and what is wrong with it where it is not.</summary>
    public string Fault(string value)
    {
        string v = (value ?? "").Trim();

        if (v.Length == 0) return Required ? "it is required and is blank" : "";

        switch (Type)
        {
            case FieldType.Number:
                return double.TryParse(v, NumberStyles.Any, CultureInfo.InvariantCulture, out _)
                    ? "" : "it has to be a number";

            case FieldType.Date:
                // Any of the ordinary ways of writing one. A sheet date is typed by a person and a program
                // that refused 3/14/26 because it wanted 2026-03-14 would be a program people fight.
                return DateTime.TryParse(v, CultureInfo.CurrentCulture, DateTimeStyles.None, out _) ||
                       DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
                    ? "" : "it has to be a date";

            case FieldType.Email:
                int at = v.IndexOf('@');
                return at > 0 && v.IndexOf('.', at) > at + 1 ? "" : "it does not look like an address";

            case FieldType.Phone:
                return v.Count(char.IsDigit) >= 7 ? "" : "it is too short to be a telephone number";

            default:
                return "";
        }
    }

    public string Describe =>
        $"{Key,-18} {Label,-26} {Group,-16} {Scope,-8} {Type}" +
        (Required ? "  required" : "") + (Hidden ? "  hidden" : "");

    public SmartFieldDefinition Copy() => new()
    {
        Key = Key, Label = Label, Group = Group, Scope = Scope, Type = Type,
        Default = Default, Required = Required, Page = Page, Order = Order,
        Hidden = Hidden, Locked = Locked, Hint = Hint,
    };
}

/// <summary>
/// The field catalogue: the standard ones every template can use, and whatever a job has added.
///
/// The standard set is the spec's own table in §4, which is the right starting list because it is what a
/// title block actually carries. A template picks from it rather than inventing names, so two templates that
/// both show the job number show the same job number.
/// </summary>
public static class SmartFields
{
    public static System.Collections.ObjectModel.ObservableCollection<SmartFieldDefinition> Project => SheetStore.Data.Fields;

    public static event Action? Changed;

    public static void Notify() => Changed?.Invoke();

    private static List<SmartFieldDefinition>? _standard;

    public static IReadOnlyList<SmartFieldDefinition> Standard => _standard ??= Build();

    private static List<SmartFieldDefinition> Build()
    {
        var all = new List<SmartFieldDefinition>();
        int order = 0;

        void Add(string key, string label, FieldGroup group, FieldScope scope = FieldScope.Project,
                 FieldType type = FieldType.Text, bool required = false, string hint = "")
        {
            all.Add(new SmartFieldDefinition
            {
                Key = key, Label = label, Group = group, Scope = scope, Type = type,
                Required = required, Order = order++, Hint = hint,
            });
        }

        // ---- the project ----
        Add("PROJECT", "Project name", FieldGroup.Project, required: true);
        Add("PROJECT_ADDRESS", "Project address", FieldGroup.Project);
        Add("PROJECT_DESC", "Description", FieldGroup.Project, type: FieldType.Paragraph);
        Add("JOB_NO", "Job number", FieldGroup.Project, required: true);
        Add("PHASE", "Phase", FieldGroup.Project);
        Add("PERMIT_NO", "Permit number", FieldGroup.Project);

        // ---- the property ----
        Add("APN", "Assessor parcel number", FieldGroup.Property, hint: "as the county writes it");
        Add("LEGAL", "Legal description", FieldGroup.Property, type: FieldType.Paragraph);
        Add("TRACT", "Tract / parcel / lot", FieldGroup.Property);
        Add("JURISDICTION", "Jurisdiction", FieldGroup.Property);

        // ---- client and owner ----
        Add("CLIENT", "Client", FieldGroup.Client, required: true);
        Add("OWNER", "Owner", FieldGroup.Client);
        Add("CLIENT_ADDRESS", "Client address", FieldGroup.Client);
        Add("CLIENT_PHONE", "Client telephone", FieldGroup.Client, type: FieldType.Phone);
        Add("CLIENT_EMAIL", "Client email", FieldGroup.Client, type: FieldType.Email);

        // ---- the design team ----
        Add("CIVIL_ENGINEER", "Civil engineer", FieldGroup.DesignTeam);
        Add("SURVEYOR", "Surveyor", FieldGroup.DesignTeam);
        Add("ARCHITECT", "Architect", FieldGroup.DesignTeam);
        Add("LANDSCAPE", "Landscape architect", FieldGroup.DesignTeam);
        Add("GEOTECH", "Geotechnical engineer", FieldGroup.DesignTeam);
        Add("UTILITY_CONSULTANT", "Utility consultant", FieldGroup.DesignTeam);

        // ---- the construction team ----
        Add("CONTRACTOR", "General contractor", FieldGroup.ConstructionTeam);
        Add("SUBCONTRACTOR", "Subcontractor", FieldGroup.ConstructionTeam);
        Add("CM", "Construction manager", FieldGroup.ConstructionTeam);

        // ---- survey control ----
        Add("BENCHMARK", "Benchmark", FieldGroup.Survey, required: true);
        Add("BENCHMARK_DESC", "Benchmark description", FieldGroup.Survey, type: FieldType.Paragraph);
        Add("DATUM", "Datum", FieldGroup.Survey);
        Add("BASIS_OF_BEARINGS", "Basis of bearings", FieldGroup.Survey, type: FieldType.Paragraph);
        Add("COORD_SYSTEM", "Coordinate system", FieldGroup.Survey);

        // ---- the agency ----
        Add("AGENCY", "Agency", FieldGroup.Agency);
        Add("AGENCY_DEPT", "Department", FieldGroup.Agency);
        Add("PLAN_CHECK_NO", "Plan check number", FieldGroup.Agency);
        Add("APPROVAL_DATE", "Approval date", FieldGroup.Agency, type: FieldType.Date);

        // ---- the firm's own ----
        Add("FIRM", "Firm", FieldGroup.Project);
        Add("FIRM_ADDRESS", "Firm address", FieldGroup.Project);

        // ---- the sheet, which is the one group that is per sheet ----
        Add("SHEET_TITLE", "Sheet title", FieldGroup.Sheet, FieldScope.Sheet, required: true);
        Add("SHEET_NO", "Sheet number", FieldGroup.Sheet, FieldScope.Sheet, required: true);
        Add("SHEET_OF", "of how many", FieldGroup.Sheet, FieldScope.Sheet,
            hint: "left blank, the set counts itself");
        Add("DISCIPLINE", "Discipline", FieldGroup.Sheet, FieldScope.Sheet);
        Add("DRAWING_NO", "Drawing number", FieldGroup.Sheet, FieldScope.Sheet);
        Add("ISSUE_DATE", "Issue date", FieldGroup.Sheet, FieldScope.Sheet, FieldType.Date);
        Add("DESIGNED_BY", "Designed by", FieldGroup.Sheet, FieldScope.Sheet);
        Add("DRAWN_BY", "Drawn by", FieldGroup.Sheet, FieldScope.Sheet);
        Add("CHECKED_BY", "Checked by", FieldGroup.Sheet, FieldScope.Sheet);

        // ---- and the two a sheet works out for itself ----
        // Hidden from project entry because asking somebody to type the scale of a viewport they have
        // already set would be asking them to keep two things in step.
        Add("SCALE", "Scale", FieldGroup.Sheet, FieldScope.Sheet,
            hint: "read off the viewport");
        all[^1].Hidden = true;

        Add("REVISION", "Current revision", FieldGroup.Revision, FieldScope.Sheet,
            hint: "read off the revision records");
        all[^1].Hidden = true;

        // ---- and the ones the drawing answers ----
        // A grading sheet carries its earthwork in the title block, and a typed figure there is
        // right on the day it is typed. These are read off the saved take-offs every time they
        // are drawn, so a sheet cannot say one thing while the schedule on it says another.
        // Locked, because there is nothing to type: the dialog shows what the drawing reads.
        foreach (var (key, label) in new[]
                 {
                     ("CUT_YARDS", "Total cut, cubic yards"),
                     ("FILL_YARDS", "Total fill, cubic yards"),
                     ("NET_YARDS", "Net earthwork"),
                     ("EARTHWORK_MEASURED", "Earthwork measured"),
                 })
        {
            Add(key, label, FieldGroup.Project, hint: "read off the saved take-offs");
            all[^1].Locked = true;
        }

        return all;
    }

    /// <summary>Every field, a job's own winning over a standard of the same key.</summary>
    /// <summary>Custom fields brought in by the templates in the library folder.</summary>
    public static List<SmartFieldDefinition> Library { get; } = new();

    public static List<SmartFieldDefinition> All()
    {
        var all = Project.ToList();

        foreach (var saved in Library)
            if (!all.Any(f => string.Equals(f.Key, saved.Key, StringComparison.OrdinalIgnoreCase)))
                all.Add(saved);

        foreach (var standard in Standard)
            if (!all.Any(f => string.Equals(f.Key, standard.Key, StringComparison.OrdinalIgnoreCase)))
                all.Add(standard);

        return all.OrderBy(f => f.Group).ThenBy(f => f.Order).ToList();
    }

    public static SmartFieldDefinition? Find(string? key) =>
        key is { Length: > 0 }
            ? All().FirstOrDefault(f => string.Equals(f.Key, key, StringComparison.OrdinalIgnoreCase))
            : null;

    public static bool Known(string? key) => Find(key) != null;

    /// <summary>
    /// Fields the drawing answers rather than the user, by key.
    ///
    /// Registered rather than written into <see cref="ProjectData.Value"/>, so that the sheet
    /// system knows nothing about earthwork and the earthwork module knows nothing about sheets.
    /// What joins them is a key and a function, which is the smallest join there is.
    /// </summary>
    public static Dictionary<string, Func<string>> Derived { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What the drawing says a derived field reads, or null where nothing answers it.</summary>
    public static string? Reading(string? key) =>
        key is { Length: > 0 } && Derived.TryGetValue(key.Trim(), out var answer)
            ? answer() : null;

    /// <summary>Add a field of the job's own, or replace one already added.</summary>
    public static SmartFieldDefinition Keep(SmartFieldDefinition field)
    {
        var had = Project.FirstOrDefault(
            f => string.Equals(f.Key, field.Key, StringComparison.OrdinalIgnoreCase));

        if (had != null) Project.Remove(had);

        Project.Add(field);
        return field;
    }

    public static bool GiveBack(string key)
    {
        var had = Project.FirstOrDefault(f => string.Equals(f.Key, key, StringComparison.OrdinalIgnoreCase));
        if (had == null) return false;

        Project.Remove(had);
        return true;
    }

    public static void Clear() => Project.Clear();

    /// <summary>What a group is called in words.</summary>
    public static string Spaced(FieldGroup group) => group switch
    {
        FieldGroup.DesignTeam => "Design team",
        FieldGroup.ConstructionTeam => "Construction team",
        FieldGroup.Client => "Client and owner",
        FieldGroup.Survey => "Survey control",
        FieldGroup.Sheet => "Sheet information",
        _ => group.ToString(),
    };
}

/// <summary>
/// How a piece of text is made to fit the region a template gives it.
///
/// The spec asks for two things and they are in tension: long text must fit its box, and a sheet must not
/// silently letter one field at half the height of its neighbour. So the order is fixed - wrap first, then
/// reduce the size, and only as far as the minimum the template allows - and when it still will not fit,
/// that is said out loud rather than drawn overflowing or clipped without comment.
/// </summary>
/// <param name="Lines">The text broken to fit the width.</param>
/// <param name="Height">The height it is lettered at, in inches on the sheet.</param>
/// <param name="Fits">Whether it fits at that height.</param>
/// <param name="Shrunk">Whether the height had to come down from what was asked for.</param>
public readonly record struct FieldFit(List<string> Lines, double Height, bool Fits, bool Shrunk)
{
    /// <summary>
    /// A monospaced character is a little over half its height wide.
    ///
    /// The same ratio the tables are laid out on, and for the same reason: the title block is lettered in a
    /// fixed-pitch font so that columns of figures line up, which means its width can be worked out rather
    /// than measured. A proportional font would have to be measured by the renderer and could not be
    /// checked by arithmetic.
    /// </summary>
    public const double CharacterRatio = 0.55;

    /// <summary>How wide the longest line comes out, in inches.</summary>
    public double Width =>
        Lines.Count == 0 ? 0 : Lines.Max(l => l.Length) * Height * CharacterRatio;

    /// <summary>How tall the block comes out, lines at 1.15 of their height.</summary>
    public double Depth => Lines.Count * Height * 1.15;

    /// <summary>
    /// Fit text into a region.
    /// </summary>
    /// <param name="text">What is to go in it.</param>
    /// <param name="width">How wide the region is, in sheet inches.</param>
    /// <param name="height">How tall the region is, in sheet inches.</param>
    /// <param name="asked">The height to letter at, in sheet inches.</param>
    /// <param name="least">The smallest height it may be reduced to. The same as asked forbids reducing.</param>
    /// <param name="wrap">Whether it may be broken onto more lines.</param>
    public static FieldFit Of(string text, double width, double height,
                              double asked, double least, bool wrap = true)
    {
        string s = (text ?? "").Trim();

        if (s.Length == 0)
            return new FieldFit(new List<string>(), asked, true, false);

        if (width <= 0 || height <= 0 || asked <= 0)
            return new FieldFit(new List<string> { s }, asked, false, false);

        double floor = Math.Min(Math.Max(least, 0.02), asked);

        // Down in twentieths of the asked height, which is fine enough that the reduction is not visible as
        // a step and coarse enough to settle in a dozen tries.
        double step = Math.Max(asked / 20, 0.005);

        for (double at = asked; at >= floor - 1e-9; at -= step)
        {
            var lines = wrap ? Break(s, width, at) : new List<string> { s };

            var fit = new FieldFit(lines, at, true, at < asked - 1e-9);

            if (fit.Width <= width + 1e-9 && fit.Depth <= height + 1e-9)
                return fit;
        }

        // Not even at the smallest allowed. Handed back at the floor, marked as not fitting, so the caller
        // can draw it and say so rather than having to choose between the two.
        var last = wrap ? Break(s, width, floor) : new List<string> { s };

        return new FieldFit(last, floor, false, floor < asked - 1e-9);
    }

    /// <summary>
    /// Break text to a width, on spaces where it can and mid-word where it must.
    ///
    /// A legal description has no helpful spaces in its bearings and a word longer than the box has to go
    /// somewhere, so a breaker that only broke on spaces would hand back a line too wide and report a fit
    /// that was not one.
    /// </summary>
    private static List<string> Break(string text, double width, double height)
    {
        var lines = new List<string>();

        int most = (int)Math.Floor(width / Math.Max(height * CharacterRatio, 1e-9));

        if (most < 1) most = 1;

        foreach (string paragraph in text.Split('\n'))
        {
            string left = paragraph.Trim();

            if (left.Length == 0) { lines.Add(""); continue; }

            while (left.Length > most)
            {
                int cut = left.LastIndexOf(' ', Math.Min(most, left.Length - 1));

                // No space to break at within the width: break the word.
                if (cut <= 0) cut = most;

                lines.Add(left[..cut].TrimEnd());
                left = left[cut..].TrimStart();
            }

            lines.Add(left);
        }

        return lines;
    }
}
