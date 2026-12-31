using Architecture4D.Core.Editing;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Interop;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Clash;

public enum IssueStatus { New, Active, Approved, Resolved }

/// <summary>
/// A clash kept with the project so it can be tracked to a close (CLASH-03): what clashed, where,
/// how badly, who owns it and what has been decided. The key ties it to the same clash in later
/// runs, so a clash that is still there keeps its history and one that is gone is marked resolved.
/// </summary>
public sealed class ClashIssue
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Number { get; set; }
    public string Key { get; set; } = "";
    public ClashKind Kind { get; set; }
    public ClashSeverity Severity { get; set; }
    public IssueStatus Status { get; set; } = IssueStatus.New;
    public string A { get; set; } = "";
    public string B { get; set; } = "";
    /// <summary>Element ids of this model taking part; a civil solid has none.</summary>
    public List<Guid> Elements { get; set; } = new();
    public Vec3 Location { get; set; }
    public Guid LevelId { get; set; }
    public double Depth { get; set; }
    public string Description { get; set; } = "";
    /// <summary>The discipline that should act: the one whose element can move.</summary>
    public string Owner { get; set; } = "";
    public string? Note { get; set; }
    /// <summary>The project revision the clash was first found at, and the latest it was seen at.</summary>
    public long FoundAt { get; set; }
    public long SeenAt { get; set; }
    public long? ResolvedAt { get; set; }
}

/// <summary>
/// A way out of a clash, tried on a copy of the project: move one element (never a civil solid or
/// a structural member), or cut an opening in a floor for what passes through it.
/// </summary>
public sealed record ClashFix(Guid ElementId, string Label, string Description, Vec2 Delta, IReadOnlyList<ClashFinding> Remaining,
                              List<Vec2>? Opening = null)
{
    /// <summary>Makes the change on <paramref name="p"/>; returns the elements it changed.</summary>
    public IEnumerable<Guid> Change(Project p)
    {
        if (Opening != null)
        {
            p.Find<Floor>(ElementId)?.Holes.Add(Opening.ToList());
            return new[] { ElementId };
        }
        var r = Modify.Move(p, new[] { ElementId }, Delta);
        return r.Moved.Concat(r.Stretched).Append(ElementId).Distinct().ToList();
    }
}

public static class ClashIssues
{
    /// <summary>
    /// Brings the project's issue list up to date with a run of the checker: new clashes become new
    /// issues, ones still there are refreshed, and open ones no longer found are resolved. With
    /// <paramref name="only"/>, only issues that involve those elements can be resolved.
    /// Returns (added, resolved).
    /// </summary>
    public static (int added, int resolved) Update(Project p, IReadOnlyList<ClashFinding> clashes, IEnumerable<Guid>? only = null)
    {
        var focus = only?.ToHashSet();
        var byKey = p.Issues.Where(i => i.Status != IssueStatus.Resolved).ToDictionary(i => i.Key);
        var found = new HashSet<string>();
        int added = 0, resolved = 0;
        int next = p.Issues.Count == 0 ? 1 : p.Issues.Max(i => i.Number) + 1;
        foreach (var c in clashes)
        {
            if (!found.Add(c.Key)) continue;
            if (!byKey.TryGetValue(c.Key, out var issue) &&
                p.Issues.LastOrDefault(i => i.Key == c.Key && i.Status == IssueStatus.Resolved) is { } back)
            {
                // the same clash again: reopen its issue rather than start a new one
                back.Status = IssueStatus.Active;
                back.ResolvedAt = null;
                back.Note = string.IsNullOrEmpty(back.Note) ? $"reopened at revision {p.Revision}" : $"{back.Note}; reopened at revision {p.Revision}";
                issue = back;
            }
            if (issue != null)
            {
                issue.Depth = c.Depth; issue.Location = c.Location; issue.Severity = c.Severity;
                issue.Description = c.Description; issue.SeenAt = p.Revision;
                continue;
            }
            var ids = new[] { c.A.ElementId, c.B.ElementId }.Where(g => g != null).Select(g => g!.Value).ToList();
            p.Issues.Add(new ClashIssue
            {
                Number = next++, Key = c.Key, Kind = c.Kind, Severity = c.Severity, A = c.A.Label, B = c.B.Label,
                Elements = ids, Location = c.Location, LevelId = c.A.LevelId != Guid.Empty ? c.A.LevelId : c.B.LevelId,
                Depth = c.Depth, Description = c.Description, Owner = Owner(c), FoundAt = p.Revision, SeenAt = p.Revision,
            });
            added++;
        }
        foreach (var issue in byKey.Values)
        {
            if (found.Contains(issue.Key)) continue;
            if (focus != null && !issue.Elements.Any(focus.Contains)) continue;
            issue.Status = IssueStatus.Resolved;
            issue.ResolvedAt = p.Revision;
            resolved++;
        }
        return (added, resolved);
    }

    /// <summary>The clash behind an issue as it stands now, or null if it is gone.</summary>
    public static ClashFinding? Finding(Document doc, ClashIssue issue, IEnumerable<(CivilLink link, CivilData data)>? civil = null, ClashSettings? settings = null)
    {
        var only = issue.Elements.Count > 0 ? issue.Elements : null;
        return ClashDetector.Check(doc, civil, settings, only).FirstOrDefault(c => c.Key == issue.Key);
    }

    /// <summary>The issue list as a table: open issues first, worst first.</summary>
    public static Schedules.Schedule Report(Project p)
    {
        var s = new Schedules.Schedule { Title = "Clash Issues" };
        s.Columns.AddRange(new[] { "#", "Status", "Severity", "Kind", "A", "B", "Depth", "Level", "Location", "Owner", "Found", "Description", "Note" });
        foreach (var i in p.Issues.OrderBy(i => i.Status == IssueStatus.Resolved).ThenByDescending(i => i.Severity).ThenBy(i => i.Number))
            s.Rows.Add(new List<string>
            {
                i.Number.ToString(), i.Status.ToString(), i.Severity.ToString(), i.Kind.ToString(), i.A, i.B, ClashDetector.Feet(i.Depth),
                p.Level(i.LevelId)?.Name ?? "", $"{i.Location.X:0.0}, {i.Location.Y:0.0}, {i.Location.Z:0.0}", i.Owner, $"r{i.FoundAt}", i.Description, i.Note ?? "",
            });
        int open = p.Issues.Count(i => i.Status != IssueStatus.Resolved);
        s.Totals.Add(p.Issues.Count == 0 ? "No clash issues: CLASH runs the check." : $"{open} open, {p.Issues.Count - open} resolved" +
                     $"; high {p.Issues.Count(i => i.Status != IssueStatus.Resolved && i.Severity == ClashSeverity.High)}");
        return s;
    }

    /// <summary>The discipline that should act: never the linked civil drawing or the structure if something else can move.</summary>
    public static string Owner(ClashFinding c)
    {
        var movable = Movable(c);
        return movable?.Discipline ?? (c.A.IsExternal ? c.B : c.A).Discipline;
    }

    /// <summary>Which side of a clash may be moved to fix it: not a civil solid, not a structural member, not a wall.</summary>
    public static ClashItem? Movable(ClashFinding c)
    {
        bool Can(ClashItem i) => !i.IsExternal && !i.Structural && i.Category is not (Category.Walls or Category.Floors or Category.Roofs or Category.Ceilings or Category.Columns or Category.StructuralFraming);
        int Rank(ClashItem i) => i.Category switch { Category.Furniture => 0, Category.Casework or Category.PlumbingFixtures or Category.SpecialtyEquipment or Category.GenericModels => 1, Category.Doors or Category.Windows => 2, _ => 3 };
        var options = new[] { c.A, c.B }.Where(Can).OrderBy(Rank).ToList();
        return options.FirstOrDefault();
    }

    /// <summary>
    /// Ways to clear a clash by moving the element that may move (a door or window slides along its
    /// wall; furniture and casework move in plan), each tried on a copy of the project: only moves
    /// that leave the element with no clashes and no new warnings are offered, nearest first. The
    /// project itself is not touched until one is applied.
    /// </summary>
    public static List<ClashFix> Alternatives(Document doc, ClashFinding clash, IEnumerable<(CivilLink link, CivilData data)>? civil = null,
                                              ClashSettings? settings = null, int count = 3, double step = 0.5, double reach = 12)
    {
        settings ??= new ClashSettings();
        var fixes = new List<ClashFix>();
        var civilList = civil?.ToList();
        var external = settings.IncludeCivil && civilList != null
            ? civilList.SelectMany(c => ClashDetector.CivilItems(doc.Project, c.link, c.data)).ToList() : new List<ClashItem>();
        var json = doc.Project.ToJson();

        if (clash.Kind == ClashKind.Penetration && FloorOpening(doc, clash) is { } open)
        {
            var trial = new Document(Project.FromJson(json));
            var fix = open with { Remaining = Array.Empty<ClashFinding>() };
            var changed = new List<Guid>();
            trial.Edit(fix.Description, p => changed.AddRange(fix.Change(p)));
            var items = ClashDetector.Items(trial).Concat(external).ToList();
            var left = ClashDetector.Check(trial.Project, items, settings, changed);
            if (!left.Any(c => c.Key == clash.Key) && trial.Geometry(trial.Project.Find(open.ElementId)!).Warnings.Count == 0)
                fixes.Add(fix with { Remaining = left });
        }

        var item = Movable(clash);
        if (item?.ElementId is not { } id) return fixes;
        var e = doc.Project.Find(id);
        if (e == null) return fixes;
        var other = clash.A == item ? clash.B : clash.A;

        IEnumerable<Vec2> directions;
        if (e is FamilyInstance { HostId: { } host } && doc.Project.Find<Wall>(host) is { } wall)
            directions = new[] { wall.Direction, -wall.Direction };
        else
            directions = new[] { new Vec2(1, 0), new Vec2(-1, 0), new Vec2(0, 1), new Vec2(0, -1) };

        // one copy, each try undone before the next, so only the moved element is rebuilt
        var tried = new List<(double dist, ClashFix fix)>();
        var trialDoc = new Document(Project.FromJson(json));
        int before = Warnings(trialDoc, id);
        // furniture and casework stay in the room they are in
        var room = e is FamilyInstance { HostId: null } or Cabinet ? RoomOf(trialDoc, id) : null;
        foreach (var dir in directions)
        {
            for (double d = step; d <= reach + 1e-9; d += step)
            {
                var delta = dir * d;
                ModifyResult r = null!;
                trialDoc.Edit("Try", p => r = Modify.Move(p, new[] { id }, delta));
                try
                {
                    if (r.Notes.Count > 0) break; // ran off the end of the wall
                    if (Warnings(trialDoc, id) > before) continue;
                    if (room != null && RoomOf(trialDoc, id) != room) continue;
                    var items = ClashDetector.Items(trialDoc).Concat(external).ToList();
                    var left = ClashDetector.Check(trialDoc.Project, items, settings, new[] { id });
                    // clear of everything, and not even close to what it clashed with
                    if (left.Any(c => c.Kind != ClashKind.Clearance || c.A.Key == other.Key || c.B.Key == other.Key)) continue;
                    tried.Add((d, new ClashFix(id, item.Label, $"Move {item.Label} {ClashDetector.Feet(d)} {Toward(dir, e, doc.Project)}", delta, left)));
                    break; // the nearest clear spot this way
                }
                finally { trialDoc.Undo(); }
            }
        }
        fixes.AddRange(tried.OrderBy(t => t.fix.Remaining.Count).ThenBy(t => t.dist).Take(count).Select(t => t.fix));
        return fixes;
    }

    /// <summary>
    /// The opening a floor needs for what passes through it: over a stair, the part of the run
    /// with less than 6'-8" of headroom under the floor; for a pipe, its footprint plus 1" all round.
    /// </summary>
    public static ClashFix? FloorOpening(Document doc, ClashFinding clash)
    {
        var floorItem = clash.A.Category == Category.Floors ? clash.A : clash.B.Category == Category.Floors ? clash.B : null;
        if (floorItem?.ElementId is not { } fid || doc.Project.Find<Floor>(fid) is not { } floor) return null;
        var through = floorItem == clash.A ? clash.B : clash.A;
        double bottom = floorItem.Bounds.Min.Z;
        Vec2 d, n;
        IEnumerable<Vec3> pts;
        double pad;
        if (through.ElementId is { } sid && doc.Project.Find<Stair>(sid) is { } stair)
        {
            double r = stair.Rotation * Math.PI / 180;
            d = new Vec2(Math.Cos(r), Math.Sin(r)); n = d.Perp;
            pts = through.Meshes.SelectMany(m => m.Positions).Where(q => q.Z > bottom - 80.0 / 12 + 1e-6);
            pad = 0;
        }
        else
        {
            d = new Vec2(1, 0); n = new Vec2(0, 1);
            pts = through.Meshes.SelectMany(m => m.Positions).Where(q => q.Z >= bottom - 1 && q.Z <= floorItem.Bounds.Max.Z + 1);
            pad = 1.0 / 12;
        }
        double u0 = double.MaxValue, u1 = double.MinValue, v0 = double.MaxValue, v1 = double.MinValue;
        foreach (var q in pts)
        {
            double u = q.XY.Dot(d), v = q.XY.Dot(n);
            u0 = Math.Min(u0, u); u1 = Math.Max(u1, u); v0 = Math.Min(v0, v); v1 = Math.Max(v1, v);
        }
        if (u0 > u1) return null;
        u0 -= pad; u1 += pad; v0 -= pad; v1 += pad;
        var rect = new List<Vec2> { d * u0 + n * v0, d * u1 + n * v0, d * u1 + n * v1, d * u0 + n * v1 };
        // only inside the floor, clear of its edge and its other openings
        if (!rect.All(c => Polygon.Contains(floor.Boundary, c))) return null;
        if (floor.Holes.Any(h => rect.Any(c => Polygon.Contains(h, c)) || h.Any(c => Polygon.Contains(rect, c)))) return null;
        return new ClashFix(fid, ClashDetector.Label(floor), $"Cut a {ClashDetector.Feet(u1 - u0)} x {ClashDetector.Feet(v1 - v0)} opening in {ClashDetector.Label(floor)} for {through.Label}",
                            default, Array.Empty<ClashFinding>(), rect);
    }

    private static Guid? RoomOf(Document d, Guid id)
    {
        var e = d.Project.Find(id)!;
        var g = d.Geometry(e);
        if (g.Meshes.Count == 0) return null;
        var box = g.Bounds();
        var corners = new[] { box.Min.XY, new Vec2(box.Max.X, box.Min.Y), box.Max.XY, new Vec2(box.Min.X, box.Max.Y) };
        return d.Project.Elements.OfType<Room>()
                .FirstOrDefault(r => r.LevelId == e.LevelId && r.Boundary.Count >= 3 && corners.All(c => Polygon.Contains(r.Boundary, c)))?.Id;
    }

    private static int Warnings(Document d, Guid id)
    {
        int n = d.Geometry(d.Project.Find(id)!).Warnings.Count;
        if (d.Project.Find(id) is FamilyInstance { HostId: { } h } && d.Project.Find(h) is { } host) n += d.Geometry(host).Warnings.Count;
        return n;
    }

    private static string Toward(Vec2 dir, Element e, Project p)
    {
        if (e is FamilyInstance { HostId: { } h } && p.Find<Wall>(h) is { } w)
            return dir.Dot(w.Direction) > 0 ? "along its wall toward the wall's end" : "along its wall toward the wall's start";
        if (Math.Abs(dir.X) > Math.Abs(dir.Y)) return dir.X > 0 ? "east (+X)" : "west (−X)";
        return dir.Y > 0 ? "north (+Y)" : "south (−Y)";
    }

    /// <summary>
    /// Applies an approved fix as one undoable step, then checks the moved element again and
    /// brings the issue list up to date (CLASH-03: apply atomically, recheck what was affected).
    /// </summary>
    public static (ChangeSet change, List<ClashFinding> recheck) Apply(Document doc, ClashFix fix, IEnumerable<(CivilLink link, CivilData data)>? civil = null,
                                                              ClashSettings? settings = null, ClashIssue? issue = null)
    {
        // the recheck runs on a copy first, so the move and its issue updates are one step
        var trial = new Document(Project.FromJson(doc.Project.ToJson()));
        var changed = new List<Guid>();
        trial.Edit(fix.Description, p => changed.AddRange(fix.Change(p)));
        var affected = trial.Dependents(changed);
        var recheck = ClashDetector.Check(trial, civil, settings, affected);
        var cs = doc.Edit(fix.Description, p =>
        {
            fix.Change(p);
            if (issue != null && p.Issues.FirstOrDefault(i => i.Id == issue.Id) is { } live)
            {
                live.Status = IssueStatus.Approved;
                live.Note = string.IsNullOrEmpty(live.Note) ? fix.Description : $"{live.Note}; {fix.Description}";
            }
            Update(p, recheck, affected);
        });
        return (cs, recheck);
    }
}
