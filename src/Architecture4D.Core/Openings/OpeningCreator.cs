using System.Globalization;
using Architecture4D.Core.Families;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;
using Architecture4D.Core.Parameters;

namespace Architecture4D.Core.Openings;

/// <summary>A save refused because someone else saved the family first (§9 saveFamily).</summary>
public sealed class StaleRevisionException(string family, int expected, int actual)
    : Exception($"'{family}' is at revision {actual}, not {expected}: it was changed since you opened it. Reload it and make the change again.")
{
    public int Actual { get; } = actual;
}

/// <summary>What a type edit or a family upgrade would do to the placed instances, before anything changes.</summary>
public sealed record InstanceImpact(Guid InstanceId, string Name, string TypeName, bool StillValid, IReadOnlyList<string> Problems);

public sealed record ChangePreview(IReadOnlyList<string> Changes, IReadOnlyList<InstanceImpact> Instances)
{
    public bool Safe => Instances.All(i => i.StillValid);
    public override string ToString() =>
        string.Join("\n", Changes.Concat(Instances.Select(i => $"{i.Name} ({i.TypeName}): " + (i.StillValid ? "updates" : "fails: " + string.Join("; ", i.Problems)))));
}

/// <summary>The outcome of a resize: applied, or refused with the nearest size that does build (§6).</summary>
public sealed record ResizeResult(bool Applied, double Width, double Height, IReadOnlyList<OpeningDiagnostic> Diagnostics, double? NearestWidth, double? NearestHeight);

/// <summary>
/// The door and window creator (§3): start from a preset or a capture, change the design, trace a custom outline,
/// make types, and save the result to the project as a parametric family. Every edit regenerates through
/// <see cref="OpeningGenerator"/>; a design that does not build is never saved.
/// </summary>
public sealed class OpeningCreator
{
    private FamilyDefinition _f;

    // ---- edit history: the whole design before each edit (a family is a few kilobytes of JSON) ----
    private readonly record struct Step(string Action, string Json, string ActiveType);
    private readonly Stack<Step> _undo = new();
    private readonly Stack<Step> _redo = new();
    private int _depth;
    public const int MaxUndo = 200;

    public FamilyDefinition Family => _f;
    public OpeningAssembly Assembly => _f.Assembly!;
    /// <summary>The type the creator's canvas shows and edits.</summary>
    public string ActiveType { get; private set; }

    private OpeningCreator(FamilyDefinition f, string activeType) { _f = f; ActiveType = activeType; }

    /// <summary>A new design from a catalog preset.</summary>
    public static OpeningCreator FromPreset(string presetId, string name, string? typeName = null)
    {
        var preset = OpeningPresets.Find(presetId) ?? throw new ArgumentException($"no preset '{presetId}' (try: {string.Join(", ", OpeningPresets.All.Select(p => p.Id))})");
        var a = preset.Assembly();
        var f = new FamilyDefinition
        {
            Name = name,
            Category = a.Kind == OpeningKind.Door ? Category.Doors : Category.Windows,
            Host = "Wall",
            Description = $"{preset.Name} {a.Kind.ToString().ToLowerInvariant()} made in the door and window creator.",
            Source = "Door and window creator, preset " + preset.Id,
            Status = "Draft",
            Tags = preset.Tags.Append(a.Kind.ToString().ToLowerInvariant()).Distinct().ToList(),
            Parameters = OpeningPresets.Parameters(a.Kind),
            Assembly = a,
        };
        foreach (var (k, v) in preset.Values)
        {
            var d = f.Parameters.FirstOrDefault(x => x.Name.Equals(k, StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException($"preset {preset.Id} sets unknown parameter {k}");
            d.Default = v;
        }
        var type = typeName ?? DefaultTypeName(f);
        f.Types[type] = new Dictionary<string, object?>();
        var c = new OpeningCreator(f, type);
        c.SyncOpeningSpec();
        return c;
    }

    /// <summary>Opens a saved family for editing; the original is not touched until it is saved over.</summary>
    public static OpeningCreator Edit(FamilyDefinition saved, string? type = null)
    {
        if (saved.Assembly == null) throw new ArgumentException($"{saved.Name} was not made in the door and window creator");
        var copy = FamilyDefinition.FromJson(saved.ToJson());
        return new OpeningCreator(copy, type ?? copy.DefaultType);
    }

    private static string DefaultTypeName(FamilyDefinition f)
    {
        string W(string n) => f.Parameters.First(p => p.Name == n).Default ?? "";
        return $"{Inches(W("Width"))} x {Inches(W("Height"))}";
    }

    private static string Inches(string typed)
    {
        double ft = (double)new ParameterDef("x", ParamKind.Length).Coerce(typed);
        return (ft * 12).ToString("0.##", CultureInfo.InvariantCulture);
    }

    // ------------------------------------------------------------------ design edits

    // ------------------------------------------------------------------ undo

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    /// <summary>What Undo would take back, for the button's tooltip ("Undo Stile Width").</summary>
    public string? UndoName => _undo.Count > 0 ? _undo.Peek().Action : null;
    public string? RedoName => _redo.Count > 0 ? _redo.Peek().Action : null;
    /// <summary>Raised after every recorded edit, undo and redo.</summary>
    public event Action? HistoryChanged;

    /// <summary>
    /// Runs one edit as one undo step. If it throws, the design is put back exactly as it was and nothing is
    /// recorded; an edit that changes nothing is not recorded either. Edits inside an edit are part of it.
    /// </summary>
    public T Edit<T>(string action, Func<T> edit)
    {
        if (_depth > 0) return edit();
        var before = new Step(action, _f.ToJson(), ActiveType);
        _depth++;
        T result;
        try { result = edit(); }
        catch
        {
            Restore(before);
            throw;
        }
        finally { _depth--; }
        if (_f.ToJson() == before.Json && ActiveType == before.ActiveType) return result;
        _undo.Push(before);
        if (_undo.Count > MaxUndo) Trim(_undo, MaxUndo);
        _redo.Clear();
        HistoryChanged?.Invoke();
        return result;
    }

    public OpeningCreator Edit(string action, Action edit) => Edit(action, () => { edit(); return this; });

    /// <summary>Takes back the last edit. Returns its name, or null when there is nothing to undo.</summary>
    public string? Undo() => Step_(_undo, _redo);
    public string? Redo() => Step_(_redo, _undo);

    private string? Step_(Stack<Step> from, Stack<Step> to)
    {
        if (from.Count == 0) return null;
        var step = from.Pop();
        to.Push(step with { Json = _f.ToJson(), ActiveType = ActiveType });
        Restore(step);
        HistoryChanged?.Invoke();
        return step.Action;
    }

    private void Restore(Step s)
    {
        _f = FamilyDefinition.FromJson(s.Json);
        ActiveType = _f.Types.ContainsKey(s.ActiveType) ? s.ActiveType : _f.DefaultType;
    }

    /// <summary>Forgets the history: a design just started from a preset or a capture has nothing to undo.</summary>
    public void ClearHistory() { _undo.Clear(); _redo.Clear(); HistoryChanged?.Invoke(); }

    private static void Trim(Stack<Step> stack, int keep)
    {
        var newest = stack.Take(keep).Reverse().ToList();
        stack.Clear();
        foreach (var x in newest) stack.Push(x);
    }

    // ------------------------------------------------------------------ design edits

    public OpeningCreator Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("give the family a name");
        return Edit("Rename", () => { _f.Name = name.Trim(); });
    }

    public OpeningCreator Describe(string text) => Edit("Description", () => { _f.Description = text; });
    public OpeningCreator Change(Action<OpeningAssembly> edit, string action = "Design") => Edit(action, () => { edit(Assembly); SyncOpeningSpec(); });

    /// <summary>Sets a type parameter on the active type (or an instance default when the parameter is instance).</summary>
    public OpeningCreator Set(string parameter, object value) => SetOn(ActiveType, parameter, value);

    public OpeningCreator SetOn(string type, string parameter, object value) => Edit(parameter, () => SetRaw(type, parameter, value));

    private void SetRaw(string type, string parameter, object value)
    {
        var d = _f.Parameters.FirstOrDefault(x => x.Name.Equals(parameter, StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException($"{_f.Name} has no parameter '{parameter}'");
        if (d.Formula != null) throw new ArgumentException($"{d.Name} is worked out from a formula and cannot be set");
        var coerced = d.Coerce(value); // reject a bad value now, not at regeneration
        if (d.IsType)
        {
            if (!_f.Types.TryGetValue(type, out var tv)) throw new ArgumentException($"no type '{type}'");
            // typing the value it already has (3' over 36") is not an edit
            if (Equals(d.Coerce(tv.TryGetValue(d.Name, out var was) && was != null ? was : d.Default), coerced)) return;
            tv[d.Name] = value is string s ? s : value;
        }
        else if (!Equals(d.Coerce(d.Default), coerced)) d.Default = Convert.ToString(value, CultureInfo.InvariantCulture);
    }

    public OpeningCreator Hardware(HardwareItem item) => Edit("Add " + item.Kind, () => Assembly.Hardware.Add(item));

    /// <summary>
    /// Takes a traced outline (local feet, X centred, Z up from the bottom) as the unit's outline: it is stored as
    /// fractions of Width and Height, and Width and Height of the active type become the trace's extents.
    /// </summary>
    public IReadOnlyList<SketchIssue> TraceOutline(SketchLoop traced) => Edit("Trace outline", () =>
    {
        var issues = new Sketch { Outer = traced }.Validate();
        if (issues.Count > 0) return issues;
        var pts = traced.ToPolygon(6);
        double x0 = pts.Min(q => q.X), x1 = pts.Max(q => q.X), z0 = pts.Min(q => q.Y), z1 = pts.Max(q => q.Y);
        double w = x1 - x0, h = z1 - z0;
        var centred = traced.Map(q => new Vec2(q.X - (x0 + x1) / 2, q.Y - z0));
        Assembly.Shape = OpeningShape.Custom;
        Assembly.CustomOutline = OpeningAssembly.ToUnit(centred, w, h);
        Assembly.TracedAspect = w / h;
        Set("Width", w); Set("Height", h);
        SyncOpeningSpec();
        return issues;
    });

    /// <summary>Panes traced inside the outline (same frame as <see cref="TraceOutline"/>), replacing the sash grid.</summary>
    public IReadOnlyList<SketchIssue> TracePanes(IEnumerable<SketchLoop> panes) => Edit("Trace panes", () =>
    {
        var rp = Resolve(ActiveType);
        double w = rp.Num("Width"), h = rp.Num("Height");
        var list = panes.ToList();
        var sk = new Sketch { Outer = Assembly.Shape == OpeningShape.Custom && Assembly.CustomOutline != null
                ? OpeningAssembly.FromUnit(Assembly.CustomOutline, w, h) : SketchLoop.Rectangle(-w / 2, 0, w / 2, h) };
        sk.Inner.AddRange(list);
        var issues = sk.Validate();
        if (issues.Count == 0) Assembly.CustomPanes = list.Select(l => OpeningAssembly.ToUnit(l, w, h)).ToList();
        return issues;
    });

    /// <summary>Keeps the wall cut in step with the design: the frame's outside, which is what the wall is cut for.</summary>
    private void SyncOpeningSpec()
    {
        if (Assembly.Kind == OpeningKind.Door)
            _f.Opening = new OpeningSpec
            {
                Width = "Width + 2*[Frame Width] + if([Sidelight Width] > 0, 2*([Sidelight Width] + [Frame Width]), 0)",
                Height = Assembly.Shape == OpeningShape.Rectangle ? "Height + [Frame Width] + if([Transom Height] > 0, [Frame Width] + [Transom Height], 0)" : "Height + [Frame Width]",
                Sill = "0",
            };
        else
            _f.Opening = new OpeningSpec { Width = "Width", Height = Assembly.Shape == OpeningShape.Round ? "Width" : "Height", Sill = "[Sill Height]" };
    }

    // ------------------------------------------------------------------ types

    /// <summary>A new type with its own values; the existing types are not changed.</summary>
    public OpeningCreator AddType(string name, params (string param, object value)[] values) => Edit($"New type {name}", () =>
    {
        if (_f.Types.ContainsKey(name)) throw new ArgumentException($"there is already a type '{name}'");
        _f.Types[name] = new Dictionary<string, object?>();
        foreach (var (k, v) in values) SetOn(name, k, v);
    });

    /// <summary>A copy of a type under a new name, then the given changes to the copy only (§6 "Type variation").</summary>
    public OpeningCreator DuplicateType(string from, string name, params (string param, object value)[] changes) => Edit($"Duplicate type {name}", () =>
    {
        if (!_f.Types.TryGetValue(from, out var src)) throw new ArgumentException($"no type '{from}'");
        if (_f.Types.ContainsKey(name)) throw new ArgumentException($"there is already a type '{name}'");
        _f.Types[name] = new Dictionary<string, object?>(src, StringComparer.OrdinalIgnoreCase);
        foreach (var (k, v) in changes) SetOn(name, k, v);
        ActiveType = name;
    });

    public OpeningCreator UseType(string name)
    {
        if (!_f.Types.ContainsKey(name)) throw new ArgumentException($"no type '{name}'");
        ActiveType = name;
        return this;
    }

    // ------------------------------------------------------------------ evaluation

    /// <summary>Parameters as a placed instance in a wall of the given thickness would see them.</summary>
    public ResolvedParameters Resolve(string? type = null, IReadOnlyDictionary<string, object?>? instance = null, double hostThickness = 0.5) =>
        _f.Resolve(type ?? ActiveType, instance, new Dictionary<string, object> { ["HostThickness"] = hostThickness, ["HostHeight"] = 9.0 });

    public OpeningLayout Evaluate(string? type = null, IReadOnlyDictionary<string, object?>? instance = null, double hostThickness = 0.5)
    {
        var rp = Resolve(type, instance, hostThickness);
        var layout = OpeningGenerator.Evaluate(_f, rp);
        foreach (var i in rp.Issues) layout.Diagnostics.Insert(0, new OpeningDiagnostic(Severity.Error, "Parameters", i.Message, i.Parameter));
        return layout;
    }

    /// <summary>Meshes the active type at the origin, for the 3D preview.</summary>
    public ElementGeometry Preview(string? type = null, double hostThickness = 0.5)
    {
        var g = new ElementGeometry();
        FamilyGeometry.Build(_f, Resolve(type, null, hostThickness), Mat4.Identity, g, Guid.Empty);
        return g;
    }

    /// <summary>Every type checked: errors stop a save, warnings are shown.</summary>
    public List<OpeningDiagnostic> Validate()
    {
        var r = new List<OpeningDiagnostic>();
        if (string.IsNullOrWhiteSpace(_f.Name)) r.Add(new(Severity.Error, "Family", "the family has no name"));
        if (_f.Types.Count == 0) r.Add(new(Severity.Error, "Family", "the family has no types"));
        foreach (var t in _f.Types.Keys)
            foreach (var d in Evaluate(t).Diagnostics)
                r.Add(d with { Component = $"{t}: {d.Component}" });
        if (r.All(d => d.Severity != Severity.Error))
            foreach (var t in _f.Types.Keys)
                if (Preview(t).Meshes.Count == 0) r.Add(new(Severity.Error, t, "produces no solid"));
        return r;
    }

    /// <summary>
    /// Resizes the active type. Each component follows its own rule (frames keep their widths, panels and glass take
    /// up the change, hardware stays at its anchors); nothing is scaled. A size that cannot be built is refused and
    /// the nearest size between the old and the requested one that does build is offered.
    /// </summary>
    public ResizeResult Resize(double width, double height) => Edit("Resize", () =>
    {
        var tv = _f.Types[ActiveType];
        var before = new Dictionary<string, object?>(tv, StringComparer.OrdinalIgnoreCase);
        var old = Resolve();
        double w0 = old.Num("Width"), h0 = old.Num("Height");

        bool Builds(double w, double h)
        {
            tv["Width"] = w; tv["Height"] = h;
            return Evaluate().IsValid;
        }

        var diags = new List<OpeningDiagnostic>();
        if (Builds(width, height)) return new ResizeResult(true, width, height, Evaluate().Diagnostics, null, null);
        diags.AddRange(Evaluate().Diagnostics);

        // bisect along the straight line from the old size toward the request
        double lo = 0, hi = 1;
        if (!Builds(w0, h0)) lo = double.NaN;
        if (!double.IsNaN(lo))
            for (int k = 0; k < 30; k++)
            {
                double mid = (lo + hi) / 2;
                if (Builds(w0 + (width - w0) * mid, h0 + (height - h0) * mid)) lo = mid; else hi = mid;
            }
        tv.Clear();
        foreach (var (k, v) in before) tv[k] = v;
        if (double.IsNaN(lo) || lo <= 0) return new ResizeResult(false, w0, h0, diags, null, null);
        double nw = w0 + (width - w0) * lo, nh = h0 + (height - h0) * lo;
        // round toward the old size to 1/16"
        nw = RoundToward(nw, w0); nh = RoundToward(nh, h0);
        return new ResizeResult(false, w0, h0, diags, nw, nh);
    });

    private static double RoundToward(double v, double toward)
    {
        double s = 1.0 / 192;
        return v >= toward ? Math.Floor(v / s + 1e-9) * s : Math.Ceiling(v / s - 1e-9) * s;
    }

    /// <summary>The family as it would be saved. Throws if any type does not build.</summary>
    public FamilyDefinition Build()
    {
        var errors = Validate().Where(d => d.Severity == Severity.Error).ToList();
        if (errors.Count > 0) throw new InvalidOperationException($"{_f.Name} cannot be saved:\n" + string.Join("\n", errors));
        return FamilyDefinition.FromJson(_f.ToJson());
    }

    // ------------------------------------------------------------------ library

    /// <summary>
    /// Saves a family into the project (§9 saveFamily). <paramref name="expectedRevision"/> is the revision the edit
    /// started from (0 for a new family): if the project's copy has moved on, the save is refused rather than
    /// overwriting someone else's change. Returns the new revision.
    /// </summary>
    public static int SaveFamily(Project project, FamilyDefinition def, int expectedRevision)
    {
        var existing = project.Families.FirstOrDefault(f => f.Name.Equals(def.Name, StringComparison.OrdinalIgnoreCase));
        int actual = existing?.Version ?? 0;
        if (actual != expectedRevision) throw new StaleRevisionException(def.Name, expectedRevision, actual);
        var copy = FamilyDefinition.FromJson(def.ToJson());
        copy.Version = actual + 1;
        if (existing != null) project.Families[project.Families.IndexOf(existing)] = copy;
        else project.Families.Add(copy);
        project.InvalidateLibrary();
        return copy.Version;
    }

    /// <summary>Saves through the document, so the save is one undo step. Returns the new revision.</summary>
    public int Save(Document doc, int expectedRevision)
    {
        var def = Build();
        int rev = 0;
        doc.Edit($"Save family {def.Name}", p => rev = SaveFamily(p, def, expectedRevision));
        _f.Version = rev;
        return rev;
    }

    /// <summary>
    /// What changing a type's values would do to the instances of it already placed, without changing them
    /// (§6 "Type edit": preview before update).
    /// </summary>
    public static ChangePreview PreviewTypeEdit(Project project, string family, string type, params (string param, object value)[] changes)
    {
        var fam = project.Library.Find(family) ?? throw new ArgumentException($"no family '{family}'");
        var edited = FamilyDefinition.FromJson(fam.ToJson());
        if (!edited.Types.TryGetValue(type, out var tv)) throw new ArgumentException($"no type '{type}'");
        var text = new List<string>();
        foreach (var (k, v) in changes)
        {
            tv.TryGetValue(k, out var was);
            tv[k] = v;
            text.Add($"{type}: {k} {Show(was ?? edited.Parameters.FirstOrDefault(p => p.Name.Equals(k, StringComparison.OrdinalIgnoreCase))?.Default)} → {Show(v)}");
        }
        return new ChangePreview(text, Impacts(project, edited, i => i.TypeName == type));
    }

    /// <summary>What replacing a project family with a newer revision would change (§7 "Upgrade preview").</summary>
    public static ChangePreview PreviewUpgrade(Project project, FamilyDefinition incoming)
    {
        var current = project.Families.FirstOrDefault(f => f.Name.Equals(incoming.Name, StringComparison.OrdinalIgnoreCase));
        var text = new List<string>();
        if (current == null) return new ChangePreview(new[] { $"{incoming.Name} is new to this project" }, Array.Empty<InstanceImpact>());
        text.Add($"{incoming.Name}: revision {current.Version} → {incoming.Version}");
        var oldP = current.Parameters.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
        var newP = incoming.Parameters.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var n in newP.Keys.Except(oldP.Keys, StringComparer.OrdinalIgnoreCase)) text.Add($"adds parameter {n}");
        foreach (var n in oldP.Keys.Except(newP.Keys, StringComparer.OrdinalIgnoreCase)) text.Add($"removes parameter {n}; values set on it are dropped");
        foreach (var n in oldP.Keys.Intersect(newP.Keys, StringComparer.OrdinalIgnoreCase))
            if (oldP[n].Default != newP[n].Default || oldP[n].Formula != newP[n].Formula) text.Add($"changes {n}: {Show(oldP[n].Formula ?? oldP[n].Default)} → {Show(newP[n].Formula ?? newP[n].Default)}");
        foreach (var t in current.Types.Keys.Except(incoming.Types.Keys, StringComparer.OrdinalIgnoreCase)) text.Add($"removes type {t}; its instances fall back to {incoming.DefaultType}");
        foreach (var t in incoming.Types.Keys.Except(current.Types.Keys, StringComparer.OrdinalIgnoreCase)) text.Add($"adds type {t}");
        return new ChangePreview(text, Impacts(project, incoming, _ => true));
    }

    private static List<InstanceImpact> Impacts(Project project, FamilyDefinition fam, Func<FamilyInstance, bool> which)
    {
        var r = new List<InstanceImpact>();
        foreach (var fi in project.Elements.OfType<FamilyInstance>().Where(i => i.Family.Equals(fam.Name, StringComparison.OrdinalIgnoreCase) && which(i)))
        {
            var host = fi.HostId is { } h ? project.Find<Wall>(h) : null;
            var ctx = host != null ? fi.HostContext(host, project) : fi.FreeContext(project);
            var rp = fam.Resolve(fi.TypeName, fi.Params, ctx);
            var problems = rp.Issues.Select(i => $"{i.Parameter}: {i.Message}").ToList();
            if (fam.Assembly != null)
                problems.AddRange(OpeningGenerator.Evaluate(fam, rp).Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => d.ToString()));
            if (host != null && fam.Opening != null && problems.Count == 0)
            {
                double w = FamilyGeometry.Num(fam.Opening.Width, rp), oh = FamilyGeometry.Num(fam.Opening.Height, rp), sill = FamilyGeometry.Num(fam.Opening.Sill, rp);
                if (fi.OffsetAlongHost - w / 2 < -1e-6 || fi.OffsetAlongHost + w / 2 > host.Length + 1e-6) problems.Add("would run past the end of its wall");
                if (sill + oh > host.ResolvedHeight(project) + 1e-6) problems.Add("would be taller than its wall");
            }
            r.Add(new InstanceImpact(fi.Id, fi.Name, fi.TypeName ?? fam.DefaultType, problems.Count == 0, problems));
        }
        return r;
    }

    private static string Show(object? v) => v switch
    {
        null => "(default)",
        double d => Units.Length.Format(d, Units.UnitSystem.Imperial),
        _ => Convert.ToString(v, CultureInfo.InvariantCulture) ?? "",
    };

    // ------------------------------------------------------------------ placement

    /// <summary>
    /// Places a family in a wall as one undoable step (§3 "Placement is transactional"): the family is checked to
    /// fit the wall, the instance is added (the wall regenerates its cut from the family's opening), and the
    /// capture's evidence, if any, is linked. Nothing is added if any check fails.
    /// </summary>
    public static FamilyInstance Place(Document doc, string family, string? type, Guid wallId, double offsetAlong,
                                       double? sill = null, OpeningEvidence? evidence = null, bool handFlipped = false, bool facingFlipped = false)
    {
        FamilyInstance? placed = null;
        doc.Edit($"Place {family}", p =>
        {
            var wall = p.Find<Wall>(wallId) ?? throw new ArgumentException("the wall is not in the project");
            var fam = p.Library.Find(family) ?? throw new ArgumentException($"family '{family}' is not in the library");
            if (!string.Equals(fam.Host, "Wall", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException($"{family} is not hosted in a wall");
            var fi = FamilyInstance.Create(p, family, type);
            fi.LevelId = wall.LevelId;
            fi.HostId = wall.Id;
            fi.OffsetAlongHost = offsetAlong;
            fi.HandFlipped = handFlipped;
            fi.FacingFlipped = facingFlipped;
            if (sill is { } s) fi.Params["Sill Height"] = s;
            if (evidence != null)
            {
                if (evidence.WallId != wall.Id) throw new ArgumentException("the capture was taken on a different wall");
                if (p.Evidence.All(x => x.Id != evidence.Id)) p.Evidence.Add(evidence);
                fi.EvidenceId = evidence.Id;
            }
            fi.FamilyRevision = fam.Version;

            var rp = fam.Resolve(fi.TypeName, fi.Params, fi.HostContext(wall, p));
            if (!rp.IsValid) throw new InvalidOperationException($"{family} does not resolve: " + string.Join("; ", rp.Issues.Select(i => i.Parameter + ": " + i.Message)));
            if (fam.Assembly != null && OpeningGenerator.Evaluate(fam, rp) is { IsValid: false } bad)
                throw new InvalidOperationException($"{family} does not build: " + string.Join("; ", bad.Diagnostics.Where(d => d.Severity == Severity.Error)));
            if (fam.Opening != null)
            {
                double w = FamilyGeometry.Num(fam.Opening.Width, rp), h = FamilyGeometry.Num(fam.Opening.Height, rp), z = FamilyGeometry.Num(fam.Opening.Sill, rp);
                if (offsetAlong - w / 2 < -1e-6 || offsetAlong + w / 2 > wall.Length + 1e-6)
                    throw new InvalidOperationException($"a {Units.Length.Format(w, Units.UnitSystem.Imperial)} opening centred {Units.Length.Format(offsetAlong, Units.UnitSystem.Imperial)} along runs past the end of the wall");
                if (z < -1e-6 || z + h > wall.ResolvedHeight(p) + 1e-6)
                    throw new InvalidOperationException("the opening is not within the wall's height");
                foreach (var other in p.Elements.OfType<FamilyInstance>().Where(o => o.HostId == wall.Id))
                {
                    var of = p.Library.Find(other.Family);
                    if (of?.Opening == null) continue;
                    var orp = of.Resolve(other.TypeName, other.Params, other.HostContext(wall, p));
                    double ow = FamilyGeometry.Num(of.Opening.Width, orp), oz = FamilyGeometry.Num(of.Opening.Sill, orp), oh = FamilyGeometry.Num(of.Opening.Height, orp);
                    bool alongOverlap = Math.Abs(other.OffsetAlongHost - offsetAlong) < (ow + w) / 2 - 1e-6;
                    bool upOverlap = z < oz + oh - 1e-6 && oz < z + h - 1e-6;
                    if (alongOverlap && upOverlap) throw new InvalidOperationException($"it overlaps {other.Name} in the same wall");
                }
            }
            p.Elements.Add(fi);
            placed = fi;
        });
        return placed!;
    }
}
