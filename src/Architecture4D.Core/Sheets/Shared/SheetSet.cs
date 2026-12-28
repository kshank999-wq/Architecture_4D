using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Architecture4D.Core.Sheets.Shared;

/// <summary>
/// One sheet a preset makes: what to call it, what to call its number, and what lays it out.
/// </summary>
/// <param name="Prefix">The number's prefix: C for civil, S for survey, EC for erosion control.</param>
/// <param name="Title">What goes in the sheet title.</param>
/// <param name="TemplateId">Which template lays it out.</param>
/// <param name="Repeats">
/// Whether a set has as many of this as the job needs.
///
/// The plan and profile sheets of a street set are the ones there is no knowing the number of in advance -
/// a four hundred foot cul-de-sac wants one and a mile of collector wants six. Everything else in a set is
/// one of: a job has one title sheet and one sheet of general notes.
/// </param>
public sealed record SheetSetItem(
    string Prefix,
    string Title,
    string TemplateId,
    bool Repeats = false)
{
    public string Describe =>
        $"{Prefix,-5} {Title,-30} {TemplateId,-12}" + (Repeats ? "  as many as needed" : "");
}

/// <summary>
/// A sheet set preset: the sheets a kind of plan set is made of.
///
/// The spec's §5.1, and its own example is the argument for it: choosing "Street Plans" should make the
/// title sheet, the general notes, the typical sections, the plan and profile sheets and the details,
/// because that is what a street plan set is. Adding six sheets one at a time and naming each is a job
/// somebody does fifty times a year and gets wrong twice.
/// </summary>
public sealed class SheetSetPreset
{
    public string Id { get; set; } = "";

    public string Name { get; set; } = "";

    /// <summary>What discipline it belongs to, which is what the sheets are numbered by.</summary>
    public string Discipline { get; set; } = "Civil";

    public List<SheetSetItem> Items { get; } = new();

    /// <summary>Whether this is the job's own rather than the office standard.</summary>
    public bool OfTheProject { get; set; }

    /// <summary>How many sheets it makes, given how many of the repeating ones are wanted.</summary>
    public int Count(int repeats) =>
        Items.Count(i => !i.Repeats) + Items.Count(i => i.Repeats) * Math.Max(repeats, 1);

    public string Describe =>
        $"{Id,-10} {Name,-28} {Discipline,-10} {Items.Count} kind(s), " +
        $"{Count(1)} sheet(s) at one each" +
        // Not "more with longer streets": that is true of a street set and nonsense said of a boundary
        // survey, which the live run showed it being said of.
        (Items.Any(i => i.Repeats) ? ", more where the job wants them" : "") +
        (OfTheProject ? "   ← this job's" : "");

    public SheetSetPreset Copy(string? id = null, string? name = null)
    {
        var made = new SheetSetPreset
        {
            Id = id ?? Id, Name = name ?? Name,
            Discipline = Discipline, OfTheProject = OfTheProject,
        };

        made.Items.AddRange(Items);
        return made;
    }
}

/// <summary>
/// The sheet sets to hand: the office's own, and whatever this job has added.
///
/// The templates referred to are the standard ones, so a set made from a preset is laid out by templates an
/// office can then take over and edit - which means a preset does not have to be edited to change how its
/// sheets look. Two tiers that compose rather than two tiers that duplicate.
/// </summary>
public static class SheetSets
{
    public static ObservableCollection<SheetSetPreset> Project => SheetStore.Data.Sets;

    public static event Action? Changed;

    public static void Notify() => Changed?.Invoke();

    private static List<SheetSetPreset>? _office;

    public static IReadOnlyList<SheetSetPreset> Office => _office ??= Build();

    /// <summary>
    /// The sets the spec's §5 names, as the office standards.
    ///
    /// Five, covering the plan families a civil office actually produces. Each begins with a title sheet and
    /// a sheet of general notes because every set does, and ends with details because every set does - the
    /// middle is what makes them different.
    /// </summary>
    private static List<SheetSetPreset> Build()
    {
        var all = new List<SheetSetPreset>();

        SheetSetPreset Set(string id, string name, string discipline,
                           params SheetSetItem[] items)
        {
            var made = new SheetSetPreset { Id = id, Name = name, Discipline = discipline };
            made.Items.AddRange(items);
            all.Add(made);
            return made;
        }

        // The three every set shares, written once.
        var title = new SheetSetItem("T", "TITLE SHEET", "C-TITLE");
        var notes = new SheetSetItem("G", "GENERAL NOTES", "C-DETAIL");
        var details = new SheetSetItem("DT", "DETAILS", "C-DETAIL");

        Set("STREET", "Street plans", "Civil",
            title,
            notes,
            new SheetSetItem("TS", "TYPICAL SECTIONS", "C-DETAIL"),
            new SheetSetItem("PP", "PLAN AND PROFILE", "C-PLAN", Repeats: true),
            details);

        Set("GRADING", "Grading plans", "Civil",
            title,
            notes,
            new SheetSetItem("C", "GRADING PLAN", "C-PLAN", Repeats: true),
            new SheetSetItem("C", "EARTHWORK", "C-PLAN"),
            details);

        Set("DRAINAGE", "Drainage plans", "Civil",
            title,
            notes,
            new SheetSetItem("D", "DRAINAGE PLAN", "C-PLAN", Repeats: true),
            new SheetSetItem("D", "DRAINAGE SCHEDULES", "C-DETAIL"),
            details);

        Set("EROSION", "Erosion control", "Civil",
            title,
            notes,
            new SheetSetItem("EC", "EROSION CONTROL PLAN", "C-PLAN", Repeats: true),
            new SheetSetItem("EC", "EROSION CONTROL DETAILS", "C-DETAIL"));

        Set("BOUNDARY", "Boundary survey", "Survey",
            title,
            new SheetSetItem("S", "BOUNDARY SURVEY", "S-BOUNDARY", Repeats: true));

        return all;
    }

    public static List<SheetSetPreset> All()
    {
        var all = Project.ToList();

        foreach (var standard in Office)
            if (!all.Any(s => string.Equals(s.Id, standard.Id, StringComparison.OrdinalIgnoreCase)))
                all.Add(standard);

        return all.OrderBy(s => s.Discipline).ThenBy(s => s.Id, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static SheetSetPreset? Find(string? id) =>
        id is { Length: > 0 }
            ? All().FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase))
            : null;

    public static bool Known(string? id) => Find(id) != null;

    public static SheetSetPreset Keep(SheetSetPreset preset)
    {
        preset.OfTheProject = true;

        var had = Project.FirstOrDefault(
            s => string.Equals(s.Id, preset.Id, StringComparison.OrdinalIgnoreCase));

        if (had != null) Project.Remove(had);

        Project.Add(preset);
        return preset;
    }

    public static void Clear()
    {
        Project.Clear();
        _office = null;
    }

    /// <summary>
    /// What a preset would make, as a list of sheet numbers and titles.
    ///
    /// Worked out before anything is created, so the command can say what it is about to do and the drafter
    /// can say no. Making twelve sheets and then having to delete them is worse than being asked.
    /// </summary>
    public static List<(string Number, string Title, string TemplateId)> Plan(
        SheetSetPreset preset, int repeats, int startAt = 1)
    {
        var made = new List<(string, string, string)>();

        // Counted per prefix, because that is how a plan set is numbered: C-1, C-2, C-3 run on through the
        // civil sheets whether or not a survey sheet sits between them.
        var next = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in preset.Items)
        {
            int howMany = item.Repeats ? Math.Max(repeats, 1) : 1;

            for (int i = 0; i < howMany; i++)
            {
                if (!next.TryGetValue(item.Prefix, out int n)) n = Math.Max(startAt, 1);

                string number = $"{item.Prefix}-{n}";

                next[item.Prefix] = n + 1;

                // A repeating sheet says which of how many it is, because "PLAN AND PROFILE" four times
                // over is four sheets nobody can tell apart in a list.
                string title = howMany > 1 ? $"{item.Title} {i + 1} OF {howMany}" : item.Title;

                made.Add((number, title, item.TemplateId));
            }
        }

        return made;
    }
}
