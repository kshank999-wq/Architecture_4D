using System.IO;
using System.Windows;
using Architecture4D.Core.Editing;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Interop;
using Architecture4D.Core.Interop.Ifc;
using Architecture4D.Core.Model;
using Microsoft.Win32;

namespace Architecture4D.App;

/// <summary>
/// IMPORTIFC: a model from ArchiCAD, Revit or any IFC program, in its own units, placed on the survey
/// by the file when it can be; IFCPLACE puts it on the survey by two points when it cannot.
/// </summary>
public partial class MainWindow
{
    private Guid _placing;

    private void ImportIfc(string? path)
    {
        if (path == null)
        {
            var dlg = new OpenFileDialog { Filter = "IFC model (*.ifc)|*.ifc" };
            if (dlg.ShowDialog(this) != true) return;
            path = dlg.FileName;
        }
        IfcImportResult r;
        try { r = IfcImport.Read(File.ReadAllText(path), _doc.Project, Path.GetFileName(path)); }
        catch (Exception e) when (e is IOException or InvalidDataException or FormatException or UnauthorizedAccessException)
        {
            Log($"{Path.GetFileName(path)} was not read: {e.Message}");
            return;
        }
        (int added, int replaced, int levels) done = default;
        _doc.Edit($"import {Path.GetFileName(path)}", p => done = IfcImport.Apply(p, r));
        Log($"imported {Path.GetFileName(path)}: {done.added} elements" + (done.replaced > 0 ? $" (replacing {done.replaced} from its last import)" : "") +
            (done.levels > 0 ? $", {done.levels} new level{(done.levels == 1 ? "" : "s")}" : ""));
        foreach (var g in r.Elements.GroupBy(e => e.Category).OrderByDescending(g => g.Count())) Log($"  {g.Count()} {g.Key}");
        foreach (var n in r.Notes.Skip(1)) Log("  " + n);
        if (!r.Georeferenced) Log("  IFCPLACE puts it on the survey: two points on the imported model, then where each belongs.");
        _model3DStale = true;
        if (ViewTabs.SelectedIndex == 1) Show3D(); else Plan.ZoomExtents();
    }

    private void StartIfcPlace()
    {
        var latest = _doc.Project.Elements.OfType<ImportedElement>().LastOrDefault();
        if (latest == null) { Log("IFCPLACE: nothing has been imported (IMPORTIFC)."); return; }
        var picked = Plan.Selection.Select(id => _doc.Project.Find(id)).OfType<ImportedElement>().FirstOrDefault();
        _placing = (picked ?? latest).ImportId;
        StartTool("IFCPLACE", "Click a corner of the imported model (it snaps to the model's own corners).", null, rubber: false);
    }

    private (Vec2 at, bool found) NearestImportedCorner(Vec2 m, double tol)
    {
        Vec2 best = m; double bestD = tol; bool found = false;
        foreach (var ie in _doc.Project.Elements.OfType<ImportedElement>().Where(e => e.ImportId == _placing && e.LevelId == _levelId))
            foreach (var c in _doc.Geometry(ie).Plan.SelectMany(c => c.Points))
                if (c.DistanceTo(m) < bestD) { bestD = c.DistanceTo(m); best = c; found = true; }
        return (best, found);
    }

    private bool IfcPlaceClick(Vec2 m)
    {
        if (_tool != "IFCPLACE") return false;
        var picks = Plan.Picks;
        bool fromTurn = picks.Count % 2 == 0;
        if (fromTurn)
        {
            var (at, found) = NearestImportedCorner(m, Plan.ModelUnits(14));
            if (!found) { Status("Click on a corner of the imported model."); return true; }
            picks.Add(at);
            Status("Now click where that corner belongs (on the civil drawing, a grid or the model).");
            return true;
        }
        // where it belongs: a corner of a linked civil drawing if there is one near, else the click
        var to = NearestCivilPoint(m, Plan.ModelUnits(14))?.model ?? m;
        picks.Add(to);
        if (picks.Count < 4) { Status("Click a second corner of the imported model, well apart from the first."); return true; }
        PlaceImport(picks[0], picks[2], picks[1], picks[3]);
        EndTool();
        return true;
    }

    /// <summary>Moves and turns an import so a1 lands on b1 and the line a1–a2 runs along b1–b2 (no stretching).</summary>
    private void PlaceImport(Vec2 a1, Vec2 a2, Vec2 b1, Vec2 b2)
    {
        var ids = _doc.Project.Elements.OfType<ImportedElement>().Where(e => e.ImportId == _placing).Select(e => e.Id).ToList();
        double turn = (Math.Atan2((b2 - b1).Y, (b2 - b1).X) - Math.Atan2((a2 - a1).Y, (a2 - a1).X)) * 180 / Math.PI;
        double ratio = (b2 - b1).Length / Math.Max((a2 - a1).Length, 1e-9);
        _doc.Edit("place imported model", p =>
        {
            Modify.Rotate(p, ids, a1, turn);
            Modify.Move(p, ids, b1 - a1);
        });
        Log($"placed {ids.Count} imported elements: turned {turn:0.###}°, moved {Core.Units.Length.Format((b1 - a1).Length, _doc.Project.Units)}" +
            (LinkAlignment.UnitsHint(ratio) is { } hint ? $". The distances do not agree: {hint.Replace("civil", "target").Replace("the drawing", "the IFC file")}" : "; the distances agree"));
        _model3DStale = true;
        Plan.InvalidateVisual();
    }
}
