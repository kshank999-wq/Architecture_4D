using System.IO;
using System.Windows;
using System.Windows.Controls;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Interop;
using Architecture4D.Core.Model;

namespace Architecture4D.App;

/// <summary>
/// ALIGNCIVIL and the units of a linked drawing (Link CAD).
///
/// Lines the model up with the site: click a point on the civil drawing, then the model point that
/// belongs there, then a second pair. That sets the project's survey point and angle to north, which
/// Civil Survey 4D reads too, so both programs agree. The fit is rigid: if the two distances differ,
/// the drawing's units are wrong (a foot drawing read as inches is twelve times too small), and the
/// tool says which units to set instead of stretching anything.
/// </summary>
public partial class MainWindow
{
    /// <summary>The survey points picked on the civil drawing, and the model points that go on them.</summary>
    private readonly List<Vec2> _alignSurvey = new();

    private void StartAlignCivil()
    {
        if (!_civil.Any(c => c.link.Visible && (c.data.Linework.Count > 0 || c.data.Points.Count > 0)))
        {
            Log("ALIGNCIVIL needs a linked drawing with lines or points that is turned on: LINKCAD links one.");
            return;
        }
        _alignSurvey.Clear();
        var site = _doc.Project.Levels.Where(l => l.IsStorey).OrderBy(l => l.Elevation).First();
        if (_levelId != site.Id) { _levelId = site.Id; RefreshAll(); }
        StartTool("ALIGNCIVIL", "Click a point on the civil drawing (it snaps to the drawing's corners and line ends).", null, rubber: false);
        Plan.ZoomExtents();
    }

    /// <summary>The civil corner or point nearest a click, in model and survey coordinates.</summary>
    private (Vec2 model, Vec2 survey)? NearestCivilPoint(Vec2 m, double tolerance)
    {
        (Vec2, Vec2)? best = null;
        double bestD = tolerance;
        var p = _doc.Project;
        foreach (var (link, data) in _civil.Where(c => c.link.Visible))
        {
            IEnumerable<Vec3> pts = data.Linework.SelectMany(l => l.Points).Concat(data.Points.Select(x => x.position));
            foreach (var s in pts)
            {
                var at = CivilOverlay.ToModel(p, link, s).XY;
                double d = at.DistanceTo(m);
                if (d < bestD) { bestD = d; best = (at, s.XY); }
            }
        }
        return best;
    }

    /// <summary>A click while ALIGNCIVIL runs. True if it was this tool's.</summary>
    private bool AlignCivilClick(Vec2 m)
    {
        if (_tool != "ALIGNCIVIL") return false;
        var picks = Plan.Picks;
        bool civilTurn = picks.Count % 2 == 0;
        if (civilTurn)
        {
            if (NearestCivilPoint(m, Plan.ModelUnits(14)) is not { } hit)
            {
                Status("Click on a corner or line end of the civil drawing (the lines in its own colours).");
                return true;
            }
            picks.Add(hit.model);
            _alignSurvey.Add(hit.survey);
            Status(picks.Count == 1
                ? $"Civil point at E {hit.survey.X:0.###}, N {hit.survey.Y:0.###}. Now click the model point that belongs there."
                : $"Second civil point at E {hit.survey.X:0.###}, N {hit.survey.Y:0.###}. Now click the model point that belongs there.");
            Plan.InvalidateVisual();
            return true;
        }
        picks.Add(m);
        if (picks.Count < 4)
        {
            Status("Click a second point on the civil drawing, well apart from the first.");
            Plan.InvalidateVisual();
            return true;
        }
        FinishAlignCivil(_alignSurvey[0], _alignSurvey[1], picks[1], picks[3]);
        EndTool();
        return true;
    }

    private void FinishAlignCivil(Vec2 s1, Vec2 s2, Vec2 m1, Vec2 m2)
    {
        var p = _doc.Project;
        var offset = _civil.FirstOrDefault(c => c.link.Visible).link?.AdditionalOffset ?? default;
        LinkAlignment.Fit fit;
        try { fit = LinkAlignment.Solve(s1, s2, m1, m2, p.Location.SurveyPointOfOrigin.Z, offset); }
        catch (ArgumentException e) { Log("ALIGNCIVIL: " + e.Message); return; }

        string msg = $"Survey point of the model origin: E {fit.SurveyPointOfOrigin.X:0.###}, N {fit.SurveyPointOfOrigin.Y:0.###}\n" +
                     $"Angle to north: {fit.AngleToNorth:0.####}°\n" +
                     $"Civil distance / model distance: {fit.Ratio:0.#####}";
        bool ask = SmokeFolder == null; // the smoke run answers yes and records the message instead
        if (!ask) Log("ALIGNCIVIL: " + msg.Replace("\n", "; "));
        if (fit.UnitsHint is { } hint)
        {
            if (!ask) { Log("ALIGNCIVIL: not applied. " + hint); return; }
            msg += $"\n\nThe two distances do not agree: {hint}. Nothing is stretched to fit.\n\nAlign anyway (move and turn only)?";
            if (MessageBox.Show(this, msg, "Align to the civil drawing", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) { Log("ALIGNCIVIL: not applied. " + hint); return; }
        }
        else if (ask && MessageBox.Show(this, msg + "\n\nApply? Civil Survey 4D will place the building the same way.", "Align to the civil drawing",
                                 MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        ApplyAlignment(fit);
    }

    private void ApplyAlignment(LinkAlignment.Fit fit)
    {
        _doc.Edit("align to the civil drawing", q =>
        {
            q.Location.SurveyPointOfOrigin = fit.SurveyPointOfOrigin;
            q.Location.AngleToNorth = fit.AngleToNorth;
        });
        Log($"aligned: survey point E {fit.SurveyPointOfOrigin.X:0.###}, N {fit.SurveyPointOfOrigin.Y:0.###}, angle to north {fit.AngleToNorth:0.####}°" +
            (fit.UnitsHint == null ? "; the distances agree" : $"; {fit.UnitsHint}") + ". Saving publishes it for Civil Survey 4D.");
        _model3DStale = true;
        Plan.InvalidateVisual();
    }

    /// <summary>Sets the units a link is read in and reads it again (CIVILUNITS, or the Link CAD menu).</summary>
    private void SetLinkUnits(Guid id, LinkUnits units)
    {
        var link = _doc.Project.CivilLinks.FirstOrDefault(l => l.Id == id);
        if (link == null) return;
        _doc.Edit($"read {Path.GetFileName(link.Path)} in {units}", q => q.CivilLinks.First(l => l.Id == id).Units = units);
        ReloadLink(id);
    }

    private void SetLinkOption(Guid id, string what, Action<CivilLink> set)
    {
        _doc.Edit(what, q => set(q.CivilLinks.First(l => l.Id == id)));
        ReloadLink(id, reread: false);
    }

    /// <summary>Reads one link again whether or not it changed (its units or options did).</summary>
    private void ReloadLink(Guid id, bool reread = true)
    {
        var link = _doc.Project.CivilLinks.FirstOrDefault(l => l.Id == id);
        if (link == null) return;
        int i = _civil.FindIndex(c => c.link.Id == id);
        if (!reread && i >= 0) { _civil[i] = (link, _civil[i].data); }
        else if (link.Locate(_doc.FilePath))
        {
            try
            {
                var data = CivilSurveyReader.Read(link.CompanionPath, link.Units, _doc.Project.Units);
                link.Checksum = data.Checksum;
                if (i >= 0) _civil[i] = (link, data); else _civil.Add((link, data));
                foreach (var n in data.Notes.Where(n => n.StartsWith("linework"))) Log($"{Path.GetFileName(link.Path)}: {n}");
                CheckAlignment(link, data);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException) { Log($"{Path.GetFileName(link.Path)}: {e.Message}"); }
        }
        // keep the other loaded links pointing at the project's live link objects
        for (int k = 0; k < _civil.Count; k++)
            if (_doc.Project.CivilLinks.FirstOrDefault(l => l.Id == _civil[k].link.Id) is { } live) _civil[k] = (live, _civil[k].data);
        _model3DStale = true;
        if (ViewTabs.SelectedIndex == 1) Show3D();
        Plan.InvalidateVisual();
    }

    /// <summary>CIVILUNITS units [name]: Auto, Feet, UsSurveyFeet, Inches, Metres or Millimetres, for one link or all.</summary>
    private void CivilUnits(string[] args)
    {
        if (args.Length == 0 || !Enum.TryParse<LinkUnits>(args[0].Replace(" ", ""), true, out var u))
        {
            Log("CIVILUNITS Auto|Feet|UsSurveyFeet|Inches|Metres|Millimetres [drawing]. Auto believes the drawing; a foot drawing is ×12 to architectural inches.");
            return;
        }
        var targets = args.Length > 1
            ? (FindLink(string.Join(' ', args.Skip(1))) is { } one ? new List<CivilLink> { one } : new List<CivilLink>())
            : _doc.Project.CivilLinks.ToList();
        if (targets.Count == 0) { Log("no such linked drawing: LINKCAD lists them"); return; }
        foreach (var l in targets) SetLinkUnits(l.Id, u);
    }

    /// <summary>
    /// SITEPLAN: the site plan sheet, A-001: the building over the linked civil drawings, at the
    /// largest site scale that fits. Made if it is not there, then opened.
    /// </summary>
    private void SitePlanSheet()
    {
        if (!Core.Sheets.SheetLayout.HasSite(_doc)) Log("SITEPLAN: no civil drawing with linework is linked and turned on (LINKCAD), so the site plan shows the building alone.");
        var existing = _doc.Project.Sheets.FirstOrDefault(s => s.Viewports.Any(v => v.Kind == Core.Sheets.ViewportKind.SitePlan));
        if (existing == null)
        {
            Guid id = Guid.Empty;
            _doc.Edit("site plan sheet", q =>
            {
                string number = q.Sheets.Any(s => s.Number == "A-001") ? Core.Sheets.SheetLayout.NextNumber(q, "A-0") : "A-001";
                var sheet = Core.Sheets.SheetLayout.AddSheet(q, number, "Site Plan");
                var vp = Core.Sheets.SheetLayout.AddSitePlan(_doc, sheet);
                id = sheet.Id;
                Log($"{sheet.Number} Site Plan at {Core.Sheets.DrawingScale.LabelFor(vp.FeetPerInch)}");
            });
            existing = _doc.Project.Sheets.First(s => s.Id == id);
        }
        OpenSheet(existing.Id);
    }

    /// <summary>The per-link part of the Link CAD menu: units, labels, linework, align.</summary>
    private MenuItem LinkOptionsMenu(CivilLink link)
    {
        var id = link.Id;
        var data = _civil.FirstOrDefault(c => c.link.Id == id).data;
        var root = new MenuItem { Header = $"{Path.GetFileName(link.Path)} options" };
        var units = new MenuItem { Header = "Units" };
        string auto = data == null ? "Auto (the drawing says)" : $"Auto: {CivilDxf.Describe(data.FeetPerUnit)}";
        foreach (var (u, text) in new[] { (LinkUnits.Auto, auto), (LinkUnits.Feet, "Feet (×12 to inches)"), (LinkUnits.UsSurveyFeet, "US survey feet"),
                                          (LinkUnits.Inches, "Inches (÷12)"), (LinkUnits.Metres, "Metres"), (LinkUnits.Millimetres, "Millimetres") })
        {
            var mi = new MenuItem { Header = text, IsCheckable = true, IsChecked = link.Units == u };
            var chosen = u;
            mi.Click += (_, _) => SetLinkUnits(id, chosen);
            units.Items.Add(mi);
        }
        root.Items.Add(units);
        var labels = new MenuItem { Header = "Architectural labels (feet and inches)", IsCheckable = true, IsChecked = link.ArchitecturalLabels,
                                    ToolTip = "Decimal feet and elevations in the drawing's labels shown as feet and inches, at 3/32\" on the plan" };
        labels.Click += (_, _) => SetLinkOption(id, labels.IsChecked ? "architectural labels" : "civil labels", l => l.ArchitecturalLabels = labels.IsChecked);
        root.Items.Add(labels);
        var lines = new MenuItem { Header = "Show linework and labels", IsCheckable = true, IsChecked = link.ShowLinework };
        lines.Click += (_, _) => SetLinkOption(id, lines.IsChecked ? "show civil linework" : "hide civil linework", l => l.ShowLinework = lines.IsChecked);
        root.Items.Add(lines);
        var align = new MenuItem { Header = "Align the model to it… (ALIGNCIVIL)" };
        align.Click += (_, _) => StartAlignCivil();
        root.Items.Add(align);
        return root;
    }
}
