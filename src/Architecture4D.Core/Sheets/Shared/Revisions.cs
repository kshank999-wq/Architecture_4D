using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Architecture4D.Core.Sheets.Shared;

/// <summary>Where a revision applies.</summary>
public enum RevisionScope
{
    /// <summary>Every sheet in the set. An issue for permit, a drawing-wide change.</summary>
    Project,

    /// <summary>Only the sheets named. A correction to two of forty.</summary>
    Sheets,
}

/// <summary>What has become of a revision.</summary>
public enum RevisionStatus
{
    /// <summary>Drawn and not yet gone out.</summary>
    Draft,

    /// <summary>Gone out.</summary>
    Issued,

    /// <summary>Signed off by the agency.</summary>
    Approved,

    /// <summary>Overtaken by a later one. Kept, because the record is the point.</summary>
    Superseded,
}

/// <summary>
/// One revision: what changed, when, by whom, and on which sheets.
///
/// Structured data and not a row of text. That is the whole difference between this and typing into a
/// revision block: a revision that is a record can be applied to forty sheets at once, can be kept in the
/// history after its row has scrolled off the block, and can have its description re-wrapped when somebody
/// decides the block should be narrower.
/// </summary>
public sealed class RevisionRecord
{
    /// <summary>
    /// What it is called: "1", "2", "A", "B".
    ///
    /// A string rather than a number, because both series are standard and some offices use both - numbers
    /// for construction revisions and letters for the ones before issue. Duplicates within a series are
    /// refused, which is the spec's §12.
    /// </summary>
    public string Id { get; set; } = "";

    public string Date { get; set; } = "";

    /// <summary>What was revised, in words. Wrapped to the block when it is drawn.</summary>
    public string Description { get; set; } = "";

    /// <summary>Who did it.</summary>
    public string By { get; set; } = "";

    public RevisionScope Scope { get; set; } = RevisionScope.Project;

    /// <summary>Which sheets, where the scope is sheets. Empty for a project-wide one.</summary>
    public List<string> Sheets { get; } = new();

    public RevisionStatus Status { get; set; } = RevisionStatus.Draft;

    /// <summary>When this was added, so the order is the order they were made in.</summary>
    public int Order { get; set; }

    /// <summary>Whether this revision shows on a sheet.</summary>
    public bool On(string sheet) =>
        Scope == RevisionScope.Project ||
        Sheets.Contains(sheet, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Which series the identifier belongs to.
    ///
    /// Numbers and letters are separate series, so a set may have revision 1 and revision A without them
    /// clashing - and may not have two revision 1s, which is what the check is for.
    /// </summary>
    public string Series =>
        Id.Trim().Length == 0 ? "" : char.IsDigit(Id.Trim()[0]) ? "number" : "letter";

    public string Describe =>
        $"{Id,-4} {Date,-12} {(Description.Length > 44 ? Description[..43] + "…" : Description),-44} {By,-6} " +
        (Scope == RevisionScope.Project ? "all sheets" : $"{Sheets.Count} sheet(s)") +
        $"  [{Status}]";

    public RevisionRecord Copy()
    {
        var made = new RevisionRecord
        {
            Id = Id, Date = Date, Description = Description, By = By,
            Scope = Scope, Status = Status, Order = Order,
        };

        made.Sheets.AddRange(Sheets);
        return made;
    }
}

/// <summary>
/// Every revision on the job, and which rows of a sheet's block show.
///
/// The history is kept whole and what is drawn is a reading of it, which is the spec's §9.2: a block with
/// room for six rows on a sheet that is on its ninth revision shows the last six and loses nothing. A system
/// that drew the rows and then had to archive them would be a system where the archive is the only record of
/// what was dropped.
/// </summary>
public static class Revisions
{
    public static ObservableCollection<RevisionRecord> All => SheetStore.Data.Revisions;

    public static event Action? Changed;

    public static void Notify() => Changed?.Invoke();

    /// <summary>One by its identifier.</summary>
    public static RevisionRecord? Find(string? id) =>
        id is { Length: > 0 }
            ? All.FirstOrDefault(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase))
            : null;

    /// <summary>
    /// Whether an identifier may be used.
    ///
    /// Refused where it is already in use within the same series, which the spec asks for. Across series is
    /// allowed: revision 1 and revision A are different things and an office that uses both is not making a
    /// mistake.
    /// </summary>
    public static bool Taken(string id)
    {
        var want = new RevisionRecord { Id = id };

        return All.Any(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase) &&
                            r.Series == want.Series);
    }

    /// <summary>
    /// What the next identifier would be, in whichever series the job is using.
    ///
    /// Offered rather than imposed. A job that has got to revision 3 almost certainly wants 4 next, and
    /// typing it is a chance to type 5.
    /// </summary>
    public static string Next()
    {
        var numbers = All.Where(r => r.Series == "number")
                         .Select(r => int.TryParse(r.Id.Trim(), out int n) ? n : 0)
                         .ToList();

        if (numbers.Count > 0) return (numbers.Max() + 1).ToString();

        var letters = All.Where(r => r.Series == "letter")
                         .Select(r => r.Id.Trim().ToUpperInvariant())
                         .Where(s => s.Length == 1 && s[0] is >= 'A' and <= 'Y')
                         .ToList();

        // Max of the letters themselves rather than of the strings holding them. The same answer,
        // every entry being one character, and it does not go through a Max that can hand back
        // nothing for an empty list this has already checked is not empty.
        if (letters.Count > 0) return ((char)(letters.Max(s => s[0]) + 1)).ToString();

        return "1";
    }

    public static RevisionRecord Add(RevisionRecord record)
    {
        record.Order = All.Count == 0 ? 1 : All.Max(r => r.Order) + 1;

        All.Add(record);
        Notify();
        return record;
    }

    public static bool Remove(string id)
    {
        var had = Find(id);
        if (had == null) return false;

        All.Remove(had);
        Notify();
        return true;
    }

    /// <summary>
    /// A renamed sheet keeps the revisions raised on it.
    ///
    /// A sheet-scope revision names its sheets, so renaming a sheet and leaving the record alone
    /// drops the revision off it - the delta triangle goes, and the revision block loses the row
    /// that says why the sheet was reissued. A project-scope revision names none, so it is
    /// untouched, which is what makes it project scope.
    /// </summary>
    public static void Renamed(string was, string now)
    {
        int moved = 0;

        foreach (var record in All)
            for (int i = 0; i < record.Sheets.Count; i++)
                if (string.Equals(record.Sheets[i], was, StringComparison.OrdinalIgnoreCase))
                {
                    record.Sheets[i] = now;
                    moved++;
                }

        if (moved > 0) Notify();
    }

    /// <summary>A deleted sheet stops being one a revision was raised on.</summary>
    public static void Forget(string sheet)
    {
        int gone = 0;

        foreach (var record in All)
            gone += record.Sheets.RemoveAll(
                s => string.Equals(s, sheet, StringComparison.OrdinalIgnoreCase));

        if (gone > 0) Notify();
    }

    /// <summary>Every revision that shows on one sheet, oldest first.</summary>
    public static List<RevisionRecord> On(string sheet) =>
        All.Where(r => r.On(sheet)).OrderBy(r => r.Order).ToList();

    /// <summary>
    /// The rows that fit a sheet's revision block, in the order it is read.
    ///
    /// The last however-many, because the newest revisions are the ones a reader needs: a sheet on its ninth
    /// revision with room for six shows four to nine. The rest are not lost - they are in the history, and
    /// the block says how many are not shown.
    /// </summary>
    public static List<RevisionRecord> Shown(string sheet, RevisionBlock block)
    {
        var mine = On(sheet);

        int rows = Math.Max(block.Rows, 1);

        var last = mine.Count <= rows ? mine : mine.Skip(mine.Count - rows).ToList();

        return block.NewestFirst ? last.AsEnumerable().Reverse().ToList() : last;
    }

    /// <summary>How many of a sheet's revisions do not fit its block.</summary>
    public static int Hidden(string sheet, RevisionBlock block) =>
        Math.Max(On(sheet).Count - Math.Max(block.Rows, 1), 0);

    /// <summary>
    /// The revision a sheet is currently at, for the title block's own field.
    ///
    /// The newest that shows on it, which is what a title block means by "revision". A sheet that no
    /// revision touches is at nothing rather than at the job's latest, because saying otherwise would put a
    /// revision number on a sheet that was not revised.
    /// </summary>
    public static string Current(string sheet)
    {
        var mine = On(sheet);
        return mine.Count == 0 ? "" : mine[^1].Id;
    }

    /// <summary>
    /// Everything wrong with the revisions, which the spec's §12 asks be said.
    /// </summary>
    public static List<string> Check()
    {
        var found = new List<string>();

        // Two of the same within a series, which should not be reachable but is worth saying if it is.
        foreach (var group in All.GroupBy(r => (r.Id.ToUpperInvariant(), r.Series))
                                 .Where(g => g.Count() > 1))
            found.Add($"revision {group.Key.Item1} appears {group.Count()} times in the " +
                      $"{group.Key.Series} series");

        foreach (var one in All)
        {
            if (one.Description.Trim().Length == 0)
                found.Add($"revision {one.Id} says nothing about what was revised");

            if (one.Date.Trim().Length == 0)
                found.Add($"revision {one.Id} has no date");

            if (one.Scope == RevisionScope.Sheets && one.Sheets.Count == 0)
                found.Add($"revision {one.Id} is for named sheets and names none, " +
                          "so it shows on nothing");

            foreach (string sheet in one.Sheets)
                if (!SheetStore.Sheets.Any(s => string.Equals(s.Name, sheet,
                                                              StringComparison.OrdinalIgnoreCase)))
                    found.Add($"revision {one.Id} names sheet {sheet}, which is not in the set");
        }

        // A sheet whose block cannot hold its revisions. Not a fault, but worth knowing before a plot.
        foreach (var sheet in SheetStore.Sheets)
        {
            var template = SheetTemplates.For(sheet.TemplateId);

            if (template.Revisions is not { } block) continue;

            int hidden = Hidden(sheet.Name, block);

            if (hidden > 0)
                found.Add($"{sheet.Name} has {hidden} revision(s) its block has no room for — " +
                          $"they are in the history and the block says so");
        }

        return found;
    }

    public static void Clear()
    {
        All.Clear();
        Notify();
    }
}
