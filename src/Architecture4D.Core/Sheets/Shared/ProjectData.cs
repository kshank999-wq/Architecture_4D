using System;
using System.Collections.Generic;
using System.Linq;

namespace Architecture4D.Core.Sheets.Shared;

/// <summary>
/// What the project knows about itself, and what each sheet knows about itself.
///
/// One value per key for the job, and one per key per sheet for the fields whose scope is the sheet. That is
/// the whole of the data layer, and it is the reason a job number typed once appears on forty sheets: the
/// forty places are readers of one value rather than forty strings.
///
/// A sheet may also override a project value, which the spec asks for in its closing principle - automation
/// has to stay editable. A title sheet that wants the client's name written differently from the way the
/// plan sheets write it should not have to stop being a smart sheet.
/// </summary>
public static class ProjectData
{
    /// <summary>The job's own values, by field key.</summary>
    private static Dictionary<string, string> Job => SheetStore.Data.ProjectValues;

    /// <summary>Per-sheet values, by sheet name then field key.</summary>
    private static Dictionary<string, Dictionary<string, string>> PerSheet => SheetStore.Data.SheetValues;

    public static event Action? Changed;

    public static void Notify() => Changed?.Invoke();

    /// <summary>Every key the job has a value for.</summary>
    public static IEnumerable<string> Keys => Job.Keys;

    /// <summary>Every sheet that has a value of its own.</summary>
    public static IEnumerable<string> Sheets => PerSheet.Keys;

    /// <summary>Every value the job holds, for writing it down.</summary>
    public static IEnumerable<KeyValuePair<string, string>> Pairs() => Job.ToList();

    /// <summary>
    /// What a field reads, on a sheet or in general.
    ///
    /// Looked up in the order a reader would expect: this sheet's own value, then the job's, then whatever
    /// the field definition says it defaults to. Never nothing, so a field with no value drawn on a sheet
    /// draws its default or a blank rather than the word "null".
    /// </summary>
    public static string Value(string key, string? sheet = null)
    {
        // A field the drawing answers is answered by the drawing, and a value typed against that
        // key is ignored rather than preferred. The alternative is a title block that goes on
        // saying what somebody typed in March while the schedule beside it is measured today.
        if (SmartFields.Reading(key) is { } read) return read;

        if (sheet is { Length: > 0 } &&
            PerSheet.TryGetValue(sheet, out var mine) &&
            mine.TryGetValue(key, out string? own) &&
            own.Length > 0)
            return own;

        if (Job.TryGetValue(key, out string? job) && job.Length > 0) return job;

        return SmartFields.Find(key)?.Default ?? "";
    }

    /// <summary>Whether a value has actually been entered, as against defaulted.</summary>
    public static bool Entered(string key, string? sheet = null)
    {
        if (sheet is { Length: > 0 } &&
            PerSheet.TryGetValue(sheet, out var mine) &&
            mine.TryGetValue(key, out string? own))
            return own.Trim().Length > 0;

        return Job.TryGetValue(key, out string? job) && job.Trim().Length > 0;
    }

    /// <summary>
    /// Set a value for the job.
    ///
    /// This is the one that makes every linked field on every sheet change at once, because the sheets hold
    /// no copy of it to be left behind.
    /// </summary>
    public static void Set(string key, string value)
    {
        if (key.Trim().Length == 0) return;

        if (value.Trim().Length == 0) Job.Remove(key);
        else Job[key] = value;

        Notify();
    }

    /// <summary>Set a value for one sheet only, which is how a per-sheet field and an override are stored.</summary>
    public static void SetOn(string sheet, string key, string value)
    {
        if (sheet.Trim().Length == 0 || key.Trim().Length == 0) return;

        if (!PerSheet.TryGetValue(sheet, out var mine))
            PerSheet[sheet] = mine = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (value.Trim().Length == 0) mine.Remove(key);
        else mine[key] = value;

        if (mine.Count == 0) PerSheet.Remove(sheet);

        Notify();
    }

    /// <summary>Whether a sheet has a value of its own for a key, as against reading the job's.</summary>
    public static bool Overrides(string sheet, string key) =>
        PerSheet.TryGetValue(sheet, out var mine) && mine.ContainsKey(key);

    /// <summary>Take a sheet's own value away, so it reads the job's again.</summary>
    public static bool StopOverriding(string sheet, string key)
    {
        if (!PerSheet.TryGetValue(sheet, out var mine) || !mine.Remove(key)) return false;

        if (mine.Count == 0) PerSheet.Remove(sheet);

        Notify();
        return true;
    }

    /// <summary>Everything one sheet holds of its own.</summary>
    public static IReadOnlyDictionary<string, string> On(string sheet) =>
        PerSheet.TryGetValue(sheet, out var mine)
            ? mine
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>A sheet renamed takes its own values with it.</summary>
    public static void Renamed(string was, string now)
    {
        if (!PerSheet.TryGetValue(was, out var mine)) return;

        PerSheet.Remove(was);
        PerSheet[now] = mine;

        Notify();
    }

    /// <summary>A sheet deleted stops holding anything.</summary>
    public static void Forget(string sheet)
    {
        if (PerSheet.Remove(sheet)) Notify();
    }

    public static void Clear()
    {
        Job.Clear();
        PerSheet.Clear();
        Notify();
    }

    /// <summary>
    /// How many of the fields a set of sheets requires are blank.
    ///
    /// What the warning before issuing a sheet is made of. Per sheet rather than over the job, because a
    /// required per-sheet field blank on one sheet of forty is the thing that gets missed.
    /// </summary>
    public static List<(string Sheet, string Key, string Label)> Missing(IEnumerable<Sheet> sheets)
    {
        var found = new List<(string, string, string)>();

        foreach (var sheet in sheets)
        {
            var template = SheetTemplates.For(sheet.TemplateId);

            foreach (var placed in template.Fields)
            {
                var field = SmartFields.Find(placed.Key);

                if (field is not { Required: true }) continue;

                if (Value(placed.Key, sheet.Name).Trim().Length == 0)
                    found.Add((sheet.Name, field.Key, field.Label));
            }
        }

        return found;
    }

    /// <summary>
    /// Every value that is not any good, with what is wrong with it.
    ///
    /// Checked against the field's own type, so a telephone number with four digits in it and a date that is
    /// not one are both caught before the sheet is plotted rather than after it is in somebody's hands.
    /// </summary>
    public static List<(string Where, string Key, string Fault)> Faults()
    {
        var found = new List<(string, string, string)>();

        foreach (var field in SmartFields.All())
        {
            if (field.Scope == FieldScope.Project)
            {
                if (Job.TryGetValue(field.Key, out string? v) && field.Fault(v) is { Length: > 0 } why)
                    found.Add(("the job", field.Key, why));

                continue;
            }

            foreach (var (sheet, mine) in PerSheet)
                if (mine.TryGetValue(field.Key, out string? v) &&
                    field.Fault(v) is { Length: > 0 } why)
                    found.Add((sheet, field.Key, why));
        }

        return found;
    }

}
