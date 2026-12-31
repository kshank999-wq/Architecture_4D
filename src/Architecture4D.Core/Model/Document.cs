using System.Text.Json;
using Architecture4D.Core.Parameters;

namespace Architecture4D.Core.Model;

/// <summary>What one committed edit changed (DATA-02 ChangeSet), by element id.</summary>
public sealed record ChangeSet(Guid Id, Guid ProjectId, long BaseRevision, long Revision, string Action, string Author,
                               DateTime Utc, IReadOnlyList<Guid> Added, IReadOnlyList<Guid> Modified, IReadOnlyList<Guid> Removed,
                               bool LevelsOrTypesChanged, bool GridsChanged = false, bool SheetsChanged = false, bool AnnotationsChanged = false, bool IssuesChanged = false)
{
    public bool IsEmpty => Added.Count == 0 && Modified.Count == 0 && Removed.Count == 0 && !LevelsOrTypesChanged && !GridsChanged && !SheetsChanged && !AnnotationsChanged && !IssuesChanged;
}

/// <summary>
/// An open project: every edit runs as a transaction that either commits whole or rolls back,
/// is undoable, bumps the revision, and produces a <see cref="ChangeSet"/> naming exactly what
/// changed (CORE-03, SYNC-01, SYNC-03). Geometry is cached per element and regenerated only for
/// changed elements and their dependents, in dependency order.
/// </summary>
public sealed class Document
{
    public Project Project { get; private set; }
    public string? FilePath { get; set; }
    public bool IsDirty { get; private set; }
    public string Author { get; set; } = Environment.UserName;

    private readonly Stack<(string action, string json)> _undo = new();
    private readonly Stack<(string action, string json)> _redo = new();
    private readonly Dictionary<Guid, ElementGeometry> _geometry = new();
    private readonly Dictionary<Guid, ResolvedParameters> _lastGoodParams = new();

    public event Action<ChangeSet>? Changed;

    /// <summary>
    /// The linked civil drawings as last read (Link CAD), for views that draw them: the site plan.
    /// Not part of the project; whoever opens the project reads them and sets this.
    /// </summary>
    public IReadOnlyList<(Interop.CivilLink link, Interop.CivilData data)> Linked { get; set; } = Array.Empty<(Interop.CivilLink, Interop.CivilData)>();

    public Document(Project project) { Project = project; }

    public static Document Open(string path) => new(Project.Load(path)) { FilePath = path };

    public void Save(string? path = null)
    {
        path ??= FilePath ?? throw new InvalidOperationException("no file name");
        foreach (var link in Project.CivilLinks) link.Relativize(path);
        Project.Save(path);
        FilePath = path;
        IsDirty = false;
        Publish();
    }

    /// <summary>
    /// Saving also publishes the coordination package beside the project (&lt;name&gt;.a4d-civil.json),
    /// so a Civil Survey 4D drawing that links this project sees every save, the way an XRef does.
    /// Off (<see cref="Project.PublishOnSave"/>) for a project that should not publish. A failure
    /// here never fails the save.
    /// </summary>
    /// <summary>Where the last save published to, or why it could not.</summary>
    public string? Published { get; private set; }
    public string? PublishError { get; private set; }

    private void Publish()
    {
        Published = PublishError = null;
        if (!Project.PublishOnSave || FilePath == null) return;
        try
        {
            var target = Interop.CoordinationPackage.PathBeside(FilePath);
            Interop.CoordinationPackage.Build(this).Write(target);
            Published = target;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            PublishError = e.Message;
        }
    }

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public string? UndoName => _undo.Count > 0 ? _undo.Peek().action : null;
    public string? RedoName => _redo.Count > 0 ? _redo.Peek().action : null;

    /// <summary>
    /// Runs <paramref name="edit"/> as one transaction. If it throws, the project is restored exactly
    /// and nothing is recorded.
    /// </summary>
    public ChangeSet Edit(string action, Action<Project> edit)
    {
        var before = Project.ToJson();
        var beforeHashes = Hashes(Project);
        var beforeMeta = MetaHash(Project);
        var beforeGrids = GridHash(Project);
        var beforeSheets = SheetHash(Project);
        var beforeNotes = AnnotationHash(Project);
        var beforeIssues = IssueHash(Project);
        try
        {
            edit(Project);
            // rooms bounded by walls follow them, in the same step
            RoomFinder.Refresh(Project);
            // dimensions follow their walls; tags of deleted elements go
            Annotation.Annotator.Refresh(Project);
        }
        catch
        {
            var failed = Project;
            Project = Project.FromJson(before);
            KeepRuntime(failed);
            throw;
        }
        var cs = Diff(action, beforeHashes, beforeMeta, Project.Revision, beforeGrids, beforeSheets, beforeNotes, beforeIssues);
        if (cs.IsEmpty) return cs;
        Project.Revision++;
        cs = cs with { Revision = Project.Revision };
        Project.Audit.Add(new AuditEntry(Project.Revision, cs.Utc, Author, action, cs.Added.Count, cs.Modified.Count, cs.Removed.Count));
        if (Project.Audit.Count > 2000) Project.Audit.RemoveRange(0, Project.Audit.Count - 2000);
        _undo.Push((action, before));
        _redo.Clear();
        IsDirty = true;
        Invalidate(cs, Project.FromJson(before));
        Changed?.Invoke(cs);
        return cs;
    }

    public ChangeSet? Undo() => Step(_undo, _redo, "Undo");
    public ChangeSet? Redo() => Step(_redo, _undo, "Redo");

    private ChangeSet? Step(Stack<(string action, string json)> from, Stack<(string action, string json)> to, string verb)
    {
        if (from.Count == 0) return null;
        var (action, json) = from.Pop();
        var beforeHashes = Hashes(Project);
        var beforeMeta = MetaHash(Project);
        var beforeGrids = GridHash(Project);
        var beforeSheets = SheetHash(Project);
        var beforeNotes = AnnotationHash(Project);
        var beforeIssues = IssueHash(Project);
        to.Push((action, Project.ToJson()));
        long rev = Project.Revision;
        var previous = Project;
        Project = Project.FromJson(json);
        Project.Revision = rev + 1; // undo is itself a new revision; history never runs backwards
        var cs = Diff($"{verb} {action}", beforeHashes, beforeMeta, rev, beforeGrids, beforeSheets, beforeNotes, beforeIssues) with { Revision = Project.Revision };
        IsDirty = true;
        Invalidate(cs, previous);
        KeepRuntime(previous);
        Changed?.Invoke(cs);
        return cs;
    }

    /// <summary>Elements whose geometry stays cached take their runtime state (frames, roof lines) from their previous selves.</summary>
    private void KeepRuntime(Project previous)
    {
        var old = previous.Elements.ToDictionary(e => e.Id);
        foreach (var e in Project.Elements)
            if (_geometry.ContainsKey(e.Id) && old.TryGetValue(e.Id, out var was)) e.KeepRuntimeFrom(was);
    }

    private ChangeSet Diff(string action, Dictionary<Guid, string> before, string beforeMeta, long baseRevision, string beforeGrids, string beforeSheets, string beforeNotes, string beforeIssues)
    {
        var after = Hashes(Project);
        var added = after.Keys.Where(k => !before.ContainsKey(k)).ToList();
        var removed = before.Keys.Where(k => !after.ContainsKey(k)).ToList();
        var modified = after.Where(kv => before.TryGetValue(kv.Key, out var h) && h != kv.Value).Select(kv => kv.Key).ToList();
        bool meta = MetaHash(Project) != beforeMeta;
        return new ChangeSet(Guid.NewGuid(), Project.Id, baseRevision, baseRevision, action, Author, DateTime.UtcNow,
                             added, modified, removed, meta, GridHash(Project) != beforeGrids, SheetHash(Project) != beforeSheets,
                             AnnotationHash(Project) != beforeNotes, IssueHash(Project) != beforeIssues);
    }

    private static Dictionary<Guid, string> Hashes(Project p) => p.Elements.ToDictionary(e => e.Id, Project.Hash);

    /// <summary>Grid lines are datums, not elements: they change no geometry but are still edits.</summary>
    private static string GridHash(Project p) => JsonSerializer.Serialize(p.Grids, Project.Json);

    /// <summary>Sheets and what only the drawings read: the layers that are off and the details. A change to them is an edit, with no geometry to rebuild.</summary>
    private static string SheetHash(Project p) => JsonSerializer.Serialize(new { p.Sheets, p.LayersOff, p.Details, p.AutoDetailSheets, p.Views, p.Walkthroughs }, Project.Json);

    /// <summary>Annotation is documentation: it changes no geometry but is still an edit.</summary>
    private static string AnnotationHash(Project p) => JsonSerializer.Serialize(p.Annotations, Project.Json);

    /// <summary>Clash issues are coordination records: they change no geometry but are still edits.</summary>
    private static string IssueHash(Project p) => JsonSerializer.Serialize(p.Issues, Project.Json);

    private static string MetaHash(Project p) => JsonSerializer.Serialize(new { p.Levels, p.Assemblies, p.Families, p.Materials, p.Location, p.Hvac }, Project.Json);

    // -------------------------------------------------------------- regeneration
    /// <param name="previous">
    /// The project as it was before the change, so that elements which depended on a changed element
    /// before it changed (a wall that was joined to one that has since moved away) are rebuilt too.
    /// </param>
    private void Invalidate(ChangeSet cs, Project previous)
    {
        if (cs.LevelsOrTypesChanged)
        {
            _geometry.Clear();
            Project.InvalidateLibrary();
            return;
        }
        var dirty = new HashSet<Guid>(cs.Added.Concat(cs.Modified).Concat(cs.Removed));
        foreach (var id in Dependents(dirty)) _geometry.Remove(id);
        foreach (var id in Dependents(dirty, previous)) _geometry.Remove(id);
        foreach (var id in cs.Removed) _geometry.Remove(id);
    }

    /// <summary>
    /// The elements whose geometry must be rebuilt when <paramref name="changed"/> change: the
    /// changed elements themselves and every element that reads one of them as an input (its level,
    /// host, joined walls, hosted openings; see <see cref="Element.DependsOn"/>). Inputs are element
    /// data, not generated geometry, so one step is enough: a door that changes re-cuts its wall,
    /// but the walls joined to that wall do not move.
    /// </summary>
    public HashSet<Guid> Dependents(IEnumerable<Guid> changed) => Dependents(changed, Project);

    public static HashSet<Guid> Dependents(IEnumerable<Guid> changed, Project project)
    {
        var set = new HashSet<Guid>(changed);
        var result = new HashSet<Guid>(set);
        foreach (var e in project.Elements)
            if (set.Contains(e.LevelId) || e.DependsOn(project).Any(set.Contains))
                result.Add(e.Id);
        return result;
    }

    /// <summary>Geometry for an element, regenerating it if needed.</summary>
    public ElementGeometry Geometry(Element e)
    {
        if (_geometry.TryGetValue(e.Id, out var g)) return g;
        RegenerateAll();
        return _geometry.TryGetValue(e.Id, out g) ? g : new ElementGeometry();
    }

    /// <summary>Regenerates every element whose cached geometry is stale. Returns how many were rebuilt.</summary>
    public int RegenerateAll()
    {
        var ctx = new RegenContext(Project, _lastGoodParams);
        int n = 0;
        // hosts read their hosted elements' parameters, so families resolve first, then everything else
        foreach (var e in Project.Elements.OrderBy(e => e is FamilyInstance ? 0 : 1))
        {
            if (_geometry.ContainsKey(e.Id)) continue;
            ElementGeometry g;
            try { g = e.Generate(ctx); }
            catch (Exception ex) when (ex is FormulaException or InvalidOperationException or ArgumentException)
            {
                g = new ElementGeometry();
                g.Warnings.Add($"could not be generated: {ex.Message}");
            }
            _geometry[e.Id] = g;
            n++;
        }
        return n;
    }

    public IEnumerable<(Element element, ElementGeometry geometry)> All()
    {
        RegenerateAll();
        foreach (var e in Project.Elements) yield return (e, _geometry[e.Id]);
    }
}
