using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Interop;
using Architecture4D.Core.Model;
using Microsoft.Win32;

namespace Architecture4D.App;

/// <summary>
/// Linked Civil Survey 4D drawings, kept live like AutoCAD XRefs: read again whenever the project
/// opens, watched while it is open, and a notice in the status bar when one is saved, which
/// reloads it with a click (or REFRESHCIVIL). The drawing is never written from here.
/// </summary>
public partial class MainWindow
{
    private readonly List<FileSystemWatcher> _watchers = new();
    private readonly HashSet<Guid> _staleLinks = new();
    private DispatcherTimer? _linkDebounce;
    private ContextMenu? _linkMenu;

    /// <summary>Reads every link as the project opens: the current drawing, wherever it now is.</summary>
    private void LoadLinks()
    {
        _civil.Clear();
        _staleLinks.Clear();
        foreach (var link in _doc.Project.CivilLinks)
        {
            string name = Path.GetFileName(link.Path);
            if (!link.Locate(_doc.FilePath)) { Log($"civil link {name}: not found at {link.Path}{(link.RelativePath is { } r ? $" or {r}" : "")}; LINKCIVIL to point it at the drawing"); continue; }
            try
            {
                var data = CivilSurveyReader.Read(link.CompanionPath, link.Units, _doc.Project.Units);
                if (link.Checksum != null && link.Checksum != data.Checksum) Log($"civil link {name}: changed since it was last read; the current drawing is shown");
                link.Checksum = data.Checksum;
                link.LastRead = DateTime.UtcNow;
                _civil.Add((link, data));
            }
            catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
            {
                Log($"civil link {name}: {e.Message}");
            }
        }
        WatchLinks();
        ShowLinkNotice();
        foreach (var (link, data) in _civil) CheckAlignment(link, data);
    }

    /// <summary>Says when a linked drawing does not land on the building (ALIGNCIVIL fixes it).</summary>
    private void CheckAlignment(CivilLink link, CivilData data)
    {
        var model = Box3.Empty;
        foreach (var (_, g) in _doc.All()) { var b = g.Bounds(); if (!b.IsEmpty) model = model.Union(b); }
        if (LinkAlignment.Check(_doc.Project, link, data, model) is { } warn) Log("  " + warn);
    }

    private void LinkCivil() => LinkCivil(null);

    private void LinkCivil(string? file)
    {
        if (file == null)
        {
            var dlg = new OpenFileDialog { Filter = "Civil Survey 4D drawing (*.cs4d;*.dxf)|*.cs4d;*.dxf" };
            if (dlg.ShowDialog(this) != true) return;
            file = dlg.FileName;
        }
        var link = new CivilLink { Path = file };
        CivilData data;
        try { data = CivilSurveyReader.Read(link.CompanionPath, link.Units, _doc.Project.Units); }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            Log($"{Path.GetFileName(file)} was not linked: {e.Message}");
            return;
        }
        link.Checksum = data.Checksum;
        link.LastRead = DateTime.UtcNow;
        if (_doc.FilePath != null) link.Relativize(_doc.FilePath);
        _doc.Edit("link Civil Survey 4D drawing", p =>
        {
            p.CivilLinks.RemoveAll(l => string.Equals(l.Path, link.Path, StringComparison.OrdinalIgnoreCase));
            p.CivilLinks.Add(link);
        });
        _civil.RemoveAll(c => string.Equals(c.link.Path, link.Path, StringComparison.OrdinalIgnoreCase));
        _civil.Add((_doc.Project.CivilLinks.Last(), data));
        WatchLinks();
        Log($"linked {Path.GetFileName(link.Path)}: {data.Linework.Count} lines, {data.Labels.Count} labels, {data.Points.Count} points, {data.Surfaces.Count} surfaces, {data.Solids.Count} solids. Read only; it reloads when this project opens, and the status bar says when it is saved again.");
        foreach (var n in data.Notes) Log("  " + n);
        CheckAlignment(link, data);
        _model3DStale = true;
        ViewTabs.SelectedIndex = 1;
        Show3D();
    }

    /// <summary>REFRESHCIVIL: reads again every linked drawing that has been saved since it was read.</summary>
    private void RefreshCivil()
    {
        int changed = 0;
        foreach (var link in _doc.Project.CivilLinks)
        {
            string name = Path.GetFileName(link.Path);
            if (!link.Locate(_doc.FilePath)) { Log($"  {name}: not found; the drawing is kept as last read"); continue; }
            try
            {
                // reloading is not an edit: it is not undone, and the project is not changed by it
                if (CivilSurveyReader.Refresh(link, _doc.Project.Units) is not { } data) continue;
                _civil.RemoveAll(c => c.link.Id == link.Id);
                _civil.Add((link, data));
                changed++;
                Log($"  {name}: reloaded ({data.Points.Count} points, {data.Surfaces.Count} surfaces, {data.Solids.Count} solids)");
            }
            catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
            {
                Log($"  {name}: not read ({e.Message}); the drawing is kept as last read");
            }
        }
        _staleLinks.Clear();
        ShowLinkNotice();
        Log(changed == 0 ? "linked drawings are unchanged" : $"{changed} linked drawing{(changed == 1 ? "" : "s")} reloaded");
        if (changed == 0) return;
        _model3DStale = true;
        if (ViewTabs.SelectedIndex == 1) Show3D();
        if (_clashWatch) Log("  CLASH checks the building against them again");
    }

    /// <summary>One watcher per folder holding a linked drawing; saves are told apart by checksum, not by the event.</summary>
    private void WatchLinks()
    {
        foreach (var w in _watchers) w.Dispose();
        _watchers.Clear();
        foreach (var dir in _doc.Project.CivilLinks.Select(l => Path.GetDirectoryName(Path.GetFullPath(l.CompanionPath))).Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var w = new FileSystemWatcher(dir!, "*.cs4d") { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size };
                w.Changed += (_, _) => LinkFileEvent();
                w.Created += (_, _) => LinkFileEvent();
                w.Renamed += (_, _) => LinkFileEvent();
                w.EnableRaisingEvents = true;
                _watchers.Add(w);
            }
            catch (Exception e) when (e is IOException or ArgumentException or PlatformNotSupportedException) { Log($"cannot watch {dir} for changes: {e.Message}"); }
        }
    }

    /// <summary>A save fires several events while it is written; wait for it to settle, then compare checksums.</summary>
    private void LinkFileEvent() => Dispatcher.BeginInvoke(() =>
    {
        _linkDebounce ??= new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => { _linkDebounce!.Stop(); CheckLinks(); }, Dispatcher);
        _linkDebounce.Stop();
        _linkDebounce.Start();
    });

    private void CheckLinks()
    {
        foreach (var link in _doc.Project.CivilLinks)
        {
            try { if (link.HasChanged() && _staleLinks.Add(link.Id)) Log($"{Path.GetFileName(link.Path)} was saved in Civil Survey 4D; click the notice in the status bar or REFRESHCIVIL to reload it"); }
            catch (IOException) { /* still being written; the next event checks again */ }
        }
        ShowLinkNotice();
    }

    private void ShowLinkNotice()
    {
        var stale = _doc.Project.CivilLinks.Where(l => _staleLinks.Contains(l.Id)).ToList();
        LinkNotice.Visibility = stale.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        LinkNotice.Content = stale.Count == 1 ? $"⟳ {Path.GetFileName(stale[0].Path)} changed: reload" : $"⟳ {stale.Count} linked drawings changed: reload";
    }

    private void LinkNotice_Click(object sender, RoutedEventArgs e) => RefreshCivil();

    // ---------------------------------------------------------------- the Link CAD menu
    /// <summary>
    /// LINKCAD: the Link CAD menu, like AutoCAD's XRef palette: link a drawing, tick a link to show
    /// it or clear it to hide it, reload, unlink, and publish this project for Civil Survey 4D.
    /// </summary>
    private void ShowLinkCadMenu()
    {
        var menu = new ContextMenu { PlacementTarget = LinkCadButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        MenuItem Item(string text, Action act, bool enabled = true)
        {
            var mi = new MenuItem { Header = text, IsEnabled = enabled };
            mi.Click += (_, _) => act();
            return mi;
        }
        menu.Items.Add(Item("Link a Civil Survey 4D drawing…", LinkCivil));
        var links = _doc.Project.CivilLinks;
        if (links.Count > 0)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(new MenuItem { Header = "Linked drawings (tick to show)", IsEnabled = false });
            foreach (var link in links)
            {
                bool found = _civil.Any(c => c.link.Id == link.Id);
                string state = !found ? "  (not found)" : _staleLinks.Contains(link.Id) ? "  (changed: reload)" : "";
                var mi = new MenuItem { Header = Path.GetFileName(link.Path) + state, IsCheckable = true, IsChecked = link.Visible, ToolTip = link.Path };
                var id = link.Id;
                mi.Click += (_, _) => ToggleCivil(id);
                menu.Items.Add(mi);
            }
            foreach (var link in links) menu.Items.Add(LinkOptionsMenu(link));
            menu.Items.Add(Item("Reload changed drawings", RefreshCivil));
            var unlink = new MenuItem { Header = "Unlink" };
            foreach (var link in links)
            {
                var id = link.Id;
                unlink.Items.Add(Item(Path.GetFileName(link.Path), () => UnlinkCivil(id)));
            }
            menu.Items.Add(unlink);
        }
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Publish for Civil Survey 4D now", PublishCivil));
        var auto = new MenuItem { Header = "Publish on every save", IsCheckable = true, IsChecked = _doc.Project.PublishOnSave,
                                  ToolTip = "Saving writes <project>.a4d-civil.json beside the project, which Civil Survey 4D links" };
        auto.Click += (_, _) => _doc.Edit(auto.IsChecked ? "publish on save" : "do not publish on save", p => p.PublishOnSave = auto.IsChecked);
        menu.Items.Add(auto);
        var loc = _doc.Project.Location;
        menu.Items.Add(new MenuItem
        {
            Header = $"Survey coordinates: E {loc.SurveyPointOfOrigin.X:0.###}, N {loc.SurveyPointOfOrigin.Y:0.###}, Z {loc.SurveyPointOfOrigin.Z:0.###}, north {loc.AngleToNorth:0.##}°",
            IsEnabled = false,
            ToolTip = "Linked drawings are placed through this survey point; Civil Survey 4D places this project the same way",
        });
        _linkMenu = menu;
        menu.IsOpen = true;
    }

    private CivilLink? FindLink(string? name) => name == null ? null :
        _doc.Project.CivilLinks.FirstOrDefault(l => string.Equals(Path.GetFileName(l.Path), name, StringComparison.OrdinalIgnoreCase)
                                                 || string.Equals(Path.GetFileNameWithoutExtension(l.Path), name, StringComparison.OrdinalIgnoreCase));

    /// <summary>CIVILVIS [name]: turns a link on or off (all of them with no name).</summary>
    private void ToggleCivil(string? name)
    {
        var targets = name == null ? _doc.Project.CivilLinks.ToList() : FindLink(name) is { } l ? new List<CivilLink> { l } : new List<CivilLink>();
        if (targets.Count == 0) { Log(name == null ? "no drawing is linked: LINKCAD" : $"no linked drawing called {name}"); return; }
        bool show = !targets.All(t => t.Visible);
        foreach (var t in targets) ToggleCivil(t.Id, show);
    }

    private void ToggleCivil(Guid id, bool? show = null)
    {
        var link = _doc.Project.CivilLinks.FirstOrDefault(l => l.Id == id);
        if (link == null) return;
        bool on = show ?? !link.Visible;
        _doc.Edit(on ? "show linked drawing" : "hide linked drawing", p => p.CivilLinks.First(l => l.Id == id).Visible = on);
        // the edit replaced the project's link objects; keep the loaded data with the live ones
        for (int i = 0; i < _civil.Count; i++)
            if (_doc.Project.CivilLinks.FirstOrDefault(l => l.Id == _civil[i].link.Id) is { } live) _civil[i] = (live, _civil[i].data);
        Log($"{Path.GetFileName(link.Path)} {(on ? "shown" : "hidden; it is not drawn or clash checked")}");
        _model3DStale = true;
        if (ViewTabs.SelectedIndex == 1) Show3D();
        Plan.InvalidateVisual();
    }

    /// <summary>UNLINKCIVIL [name]: removes a link (undoable). The drawing itself is not touched.</summary>
    private void UnlinkCivil(string? name)
    {
        var link = FindLink(name) ?? (name == null && _doc.Project.CivilLinks.Count == 1 ? _doc.Project.CivilLinks[0] : null);
        if (link == null) { Log(name == null ? "UNLINKCIVIL name (LINKCAD lists the links)" : $"no linked drawing called {name}"); return; }
        UnlinkCivil(link.Id);
    }

    private void UnlinkCivil(Guid id)
    {
        var link = _doc.Project.CivilLinks.FirstOrDefault(l => l.Id == id);
        if (link == null) return;
        _doc.Edit("unlink Civil Survey 4D drawing", p => p.CivilLinks.RemoveAll(l => l.Id == id));
        _civil.RemoveAll(c => c.link.Id == id);
        _staleLinks.Remove(id);
        WatchLinks();
        ShowLinkNotice();
        Log($"unlinked {Path.GetFileName(link.Path)}; the drawing is not changed");
        _model3DStale = true;
        if (ViewTabs.SelectedIndex == 1) Show3D();
        Plan.InvalidateVisual();
    }

    /// <summary>PUBLISHCIVIL: writes the package now, beside the project if it has been saved.</summary>
    private void PublishCivil()
    {
        void Write(string path)
        {
            var pkg = CoordinationPackage.Build(_doc);
            pkg.Write(path);
            Log($"published {Path.GetFileName(path)}: {pkg.Footprints.Count} footprints, {pkg.FinishedFloors.Count} floor elevations, {pkg.UtilityPorts.Count} utility ports, " +
                $"{pkg.PlanLines.Count} plan lines, {pkg.Notes.Count(n => n.Kind == "AlignedDim")} dimensions and {pkg.Notes.Count(n => n.Kind != "AlignedDim")} notes (revision {pkg.SourceRevision})");
        }
        if (_doc.FilePath != null) { Write(CoordinationPackage.PathBeside(_doc.FilePath)); return; }
        Export("Civil Survey 4D coordination package (*.a4d-civil.json)|*.a4d-civil.json", CoordinationPackage.Extension, Write);
    }

    /// <summary>What the plan draws under the building: every linked drawing that is turned on.</summary>
    /// <remarks>The site goes on the ground floor plan, the lowest storey, as a site plan does.</remarks>
    private IEnumerable<CivilPlanLine> CivilUnderlay() => OnSiteLevel
        ? _civil.Where(c => c.link.Visible).SelectMany(c => CivilOverlay.Plan(_doc.Project, c.link, c.data))
        : Array.Empty<CivilPlanLine>();

    private IEnumerable<CivilOverlay.PlanLabel> CivilUnderlayLabels() => OnSiteLevel
        ? _civil.Where(c => c.link.Visible).SelectMany(c => CivilOverlay.Labels(_doc.Project, c.link, c.data, Core.Annotation.Annotator.PlanFeetPerInch))
        : Array.Empty<CivilOverlay.PlanLabel>();

    private bool OnSiteLevel => _doc.Project.Levels.Where(l => l.IsStorey).OrderBy(l => l.Elevation).FirstOrDefault()?.Id == _levelId;
}
