using Architecture4D.App.Views;
using Architecture4D.Core.Model;
using Architecture4D.Core.Sheets;

namespace Architecture4D.App;

/// <summary>Elevation and section views on their own: opened from the browser, edited, placed, duplicated, deleted.</summary>
public partial class MainWindow
{
    internal Document Doc => _doc;
    private readonly List<ViewEditorWindow> _viewEditors = new();

    internal void OpenView(Guid id)
    {
        var w = new ViewEditorWindow(this, id);
        _viewEditors.Add(w);
        w.Closed += (_, _) => _viewEditors.Remove(w);
        w.Show();
    }

    internal void EditView(Guid id, string what, Action<Viewport> change)
    {
        _doc.Edit(what, p => { if (p.FindView(id) is { } f) change(f.vp); });
        RefreshAll();
    }

    internal void OpenSheetById(Guid id) => OpenSheet(id);

    /// <summary>An unplaced view onto the elevations (A-2..) or sections (A-3..) sheet, a new one if it does not fit.</summary>
    internal void PlaceView(Guid id)
    {
        string? where = null;
        _doc.Edit("place view", p =>
        {
            if (p.FindView(id) is not { sheet: null } f) return;
            var vp = f.vp;
            string prefix = vp.Kind == ViewportKind.Section ? "A-3" : "A-2";
            var sh = p.Sheets.Where(s => s.Number.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).OrderBy(s => s.Number).LastOrDefault();
            bool fits = false;
            if (sh != null)
            {
                vp.Number = sh.Viewports.Count == 0 ? 1 : sh.Viewports.Max(v => v.Number) + 1;
                var free = SheetLayout.FreeSpace(_doc, sh);
                vp.Center = free.Center;
                sh.Viewports.Add(vp);
                fits = SheetLayout.Issues(_doc, sh).Count == 0;
                if (!fits) sh.Viewports.Remove(vp);
            }
            if (!fits)
            {
                sh = SheetLayout.AddSheet(p, SheetLayout.NextNumber(p, prefix), vp.Kind == ViewportKind.Section ? "Sections" : "Elevations");
                vp.Number = 1;
                vp.Center = SheetLayout.FreeSpace(_doc, sh).Center;
                sh.Viewports.Add(vp);
            }
            p.Views.Remove(vp);
            where = sh!.Number;
        });
        Log(where != null ? $"placed on {where}" : "already on a sheet");
        RefreshAll();
    }

    internal void DuplicateView(Guid id)
    {
        Viewport? copy = null;
        _doc.Edit("duplicate view", p =>
        {
            if (p.FindView(id) is not { } f) return;
            var v = f.vp;
            copy = new Viewport { Kind = v.Kind, LevelId = v.LevelId, Direction = v.Direction, SectionStart = v.SectionStart, SectionEnd = v.SectionEnd, FarClip = v.FarClip, FeetPerInch = v.FeetPerInch, Title = string.IsNullOrWhiteSpace(v.Title) ? "" : v.Title + " (copy)" };
            p.Views.Add(copy);
        });
        RefreshAll();
        if (copy != null) OpenView(copy.Id);
    }

    internal void DeleteView(Guid id)
    {
        _doc.Edit("delete view", p =>
        {
            p.Views.RemoveAll(v => v.Id == id);
            foreach (var s in p.Sheets) s.Viewports.RemoveAll(v => v.Id == id);
        });
        RefreshAll();
    }

    /// <summary>NEWELEVATIONS: north, south, east and west elevations, as views not yet on a sheet, for the sides that have none.</summary>
    private void NewElevations()
    {
        var p = _doc.Project;
        var have = p.Views.Concat(p.Sheets.SelectMany(s => s.Viewports)).Where(v => v.Kind == ViewportKind.Elevation).Select(v => v.Direction ?? Core.Views.ViewDirection.South).ToHashSet();
        var missing = Enum.GetValues<Core.Views.ViewDirection>().Where(d => !have.Contains(d)).ToList();
        if (missing.Count == 0) { Log("every side has an elevation; Duplicate one in its view to make another"); return; }
        _doc.Edit("new elevations", q => { foreach (var d in missing) q.Views.Add(new Viewport { Kind = ViewportKind.Elevation, Direction = d, FeetPerInch = 4 }); });
        Log($"new elevations: {string.Join(", ", missing)} (in the browser under Elevations; Place on a sheet from each)");
        RefreshAll();
    }

    /// <summary>Open view editors follow the model.</summary>
    private void RefreshViewEditors() { foreach (var w in _viewEditors.ToList()) w.Refresh(); }
}

public partial class MainWindow
{
    private readonly List<FramingViewWindow> _framingViews = new();

    /// <summary>FRAMINGVIEW: the selected wall's framing, large, to adjust by hand.</summary>
    private void OpenFramingView()
    {
        var w = SelectedWalls().FirstOrDefault();
        if (w == null) { Log("Select a framed wall to open its framing view."); return; }
        _doc.Geometry(w);
        if (w.LastFrame == null) { Log($"{w.Name} is not framed: its wall type has no stud layer."); return; }
        var win = new FramingViewWindow(this, w.Id);
        _framingViews.Add(win);
        win.Closed += (_, _) => _framingViews.Remove(win);
        win.Show();
    }

    internal void EditWall(Guid id, string what, Action<Wall> change)
    {
        _doc.Edit(what, p => { if (p.Find<Wall>(id) is { } w) change(w); });
        _model3DStale = true;
        RefreshAll();
        foreach (var f in _framingViews.ToList()) f.Refresh();
    }

    internal void AddDetailFromFraming(Core.Details.Detail det)
    {
        Core.Details.Detail added = det;
        _doc.Edit("systems section", _ => added = Core.Sheets.SheetLayout.AddToProject(_doc, det));
        Log($"added the detail '{added.Name}'" + (OnSheetNumber(added) is { } n ? $" to sheet {n}" : ""));
        RefreshAll();
    }
}

public partial class MainWindow
{
    internal (Core.Geometry.Vec3 eye, Core.Geometry.Vec3 target) ModelCamera => Model3D.Camera;

    internal void SetModelCamera(Core.Geometry.Vec3 eye, Core.Geometry.Vec3 target)
    {
        if (ViewTabs.SelectedIndex != 1) Run("3D", Array.Empty<string>());
        Model3D.SetCamera(eye, target);
    }

    internal void LogLine(string s) => Log(s);

    /// <summary>A photoreal walkthrough through the Blender bridge, as an MP4; returns what happened.</summary>
    internal async Task<string> RenderWalkthrough(List<(Core.Geometry.Vec3 eye, Core.Geometry.Vec3 target)> frames, int w, int h, int fps, string path)
    {
        var engine = new Core.Render.BlenderCyclesEngine();
        if (engine.Unavailable is { } why) return "Blender is needed for photoreal video: " + why;
        var scene = Core.Export.Scene.From(_doc);
        var settings = new Core.Render.RenderSettings { Width = w, Height = h, Samples = 32, Engine = "Eevee", Path = frames, Fps = fps, Timeout = TimeSpan.FromHours(12) };
        var r = await engine.RenderAsync(scene, settings, path);
        Log(r.Success ? $"photoreal walkthrough: {path} ({r.Elapsed:hh\\:mm\\:ss})" : "photoreal walkthrough failed: " + r.Log[^Math.Min(r.Log.Length, 600)..]);
        return r.Success ? $"Wrote {System.IO.Path.GetFileName(path)} in {r.Elapsed:hh\\:mm\\:ss}." : "Blender could not render it; the log is in the History pane.";
    }
}
