using Architecture4D.Core.Model;

namespace Architecture4D.App;

/// <summary>Wall framing (WALL-03): the bare frame in 3D; the takeoff is the FRAMING schedule.</summary>
public partial class MainWindow
{
    /// <summary>
    /// SHOWFRAMING (WALL-03): shows or hides the bare frame (its layers can be switched back on one by one in Properties) of the selected stud walls, or of every
    /// stud wall on the level when none is selected.
    /// </summary>
    private void ToggleFraming()
    {
        var p = _doc.Project;
        bool Framed(Wall w) => Core.Framing.WallFraming.StudDepth(p.Assembly(w.Assembly)) != null;
        var picked = p.Elements.OfType<Wall>().Where(w => Plan.Selection.Contains(w.Id)).ToList();
        var walls = (picked.Count > 0 ? picked : p.Elements.OfType<Wall>().Where(w => w.LevelId == CurrentLevel.Id).ToList()).Where(Framed).Select(w => w.Id).ToList();
        if (walls.Count == 0) { Log("No stud walls here: framing comes from wood stud assemblies (2x4, 2x6)."); return; }
        bool show = !walls.All(id => p.Find<Wall>(id)!.ShowFraming);
        // shown: the bare frame, every layer hidden (switch layers back on in Properties); hidden: the whole wall again
        _doc.Edit(show ? "show framing" : "hide framing", q =>
        {
            foreach (var id in walls)
                if (q.Find<Wall>(id) is { } w)
                {
                    w.ShowFraming = show;
                    w.HiddenLayers = show ? Enumerable.Range(0, q.Assembly(w.Assembly)?.Layers.Count ?? 0).ToList() : new List<int>();
                }
        });
        int studs = walls.Sum(id => (int)_doc.Geometry(p.Find(id)!).Quantities.GetValueOrDefault("Studs"));
        Log(show ? $"framing shown on {walls.Count} wall{(walls.Count == 1 ? "" : "s")}: {studs} studs (FRAMING lists the takeoff)" : $"framing hidden on {walls.Count} wall{(walls.Count == 1 ? "" : "s")}");
        if (show && ViewTabs.SelectedIndex != 1) { ViewTabs.SelectedIndex = 1; Model3D.ZoomExtents(_doc); }
    }
}
