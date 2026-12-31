using Architecture4D.App.Views;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.App;

/// <summary>
/// Collaborate ▸ Coordinates: the survey control and the project center. Positions show as survey
/// eastings and northings, or as distances from the project center.
/// </summary>
public partial class MainWindow
{
    private CoordinateMode _coordMode = CoordinateMode.Survey;

    private string Pos(Vec2 model) => Coordinates.Format(_doc.Project, model, _coordMode);

    /// <summary>COORDINATES, SETCENTER, ZOOMCENTER.</summary>
    private void RunCoordinates(string cmd, string[]? args = null)
    {
        args ??= Array.Empty<string>();
        switch (cmd)
        {
            case "COORDINATES":
            {
                var w = new CoordinatesWindow(this, _doc, _coordMode);
                if (w.ShowDialog() != true || w.Result is not { } next) return;
                _coordMode = w.Mode;
                var old = _doc.Project.Location;
                bool surveyMoved = (old.SurveyPointOfOrigin - next.SurveyPointOfOrigin).Length > 1e-9 || Math.Abs(old.AngleToNorth - next.AngleToNorth) > 1e-9
                                   || old.CoordinateSystem != next.CoordinateSystem || old.VerticalDatum != next.VerticalDatum;
                bool centerMoved = old.Center != next.Center || old.CenterName != next.CenterName;
                if (surveyMoved || centerMoved)
                    _doc.Edit("coordinates", p =>
                    {
                        var l = p.Location;
                        l.CoordinateSystem = next.CoordinateSystem; l.VerticalDatum = next.VerticalDatum;
                        l.SurveyPointOfOrigin = next.SurveyPointOfOrigin; l.AngleToNorth = next.AngleToNorth;
                        l.Center = next.Center; l.CenterName = next.CenterName;
                    });
                if (surveyMoved) Log($"survey control: model origin at E {Coordinates.N(next.SurveyPointOfOrigin.X)}, N {Coordinates.N(next.SurveyPointOfOrigin.Y)}, elevation {Coordinates.N(next.SurveyPointOfOrigin.Z)}, north {next.AngleToNorth:0.####}°");
                if (centerMoved) LogCenter();
                Log($"positions show as {(_coordMode == CoordinateMode.Survey ? "survey eastings and northings" : "distances from the project center")}");
                if (w.PickInPlan) RunCoordinates("SETCENTER");
                Plan.InvalidateVisual();
                ShowProperties();
                break;
            }
            case "SETCENTER":
                ViewTabs.SelectedIndex = 0;
                StartTool(cmd, "Click the project center: the working point plans, elevations and sections centre on. Survey coordinates don't change.", null);
                break;
            case "WPSECTION":
            {
                // a section through the project center along project north (or, with EAST, along project east), as in Civil Survey 4D
                if (_doc.Project.Location.Center is not { } wc) { Log("no project center yet: Collaborate ▸ Set Center places one"); break; }
                bool east = args.Any(a => a.StartsWith("E", StringComparison.OrdinalIgnoreCase));
                double length = args.Select(a => Core.Units.Length.TryParse(a, _doc.Project.Units, out var v) ? v : 0).FirstOrDefault(v => v > 0);
                if (length <= 0)
                {
                    var lv = _doc.Project.Levels.OrderBy(l => l.Elevation).First().Id;
                    var e = Core.Sheets.SheetRenderer.PlanExtents(_doc, lv);
                    length = e is { } x ? Math.Max(20, (x.max - x.min).Length) : 100;
                }
                var a = east ? wc + new Vec2(-length / 2, 0) : wc + new Vec2(0, -length / 2);
                var b = east ? wc + new Vec2(length / 2, 0) : wc + new Vec2(0, length / 2);
                MakeSection(a, b);
                Log($"  through {_doc.Project.Location.CenterName} along project {(east ? "east" : "north")}, {Core.Units.Length.Format(length, _doc.Project.Units)} long, the center at its middle");
                break;
            }
            case "ZOOMCENTER":
                ViewTabs.SelectedIndex = 0;
                if (_doc.Project.Location.Center is { } c) { Plan.CenterOn(c, 80); Status($"{_doc.Project.Location.CenterName}: {Pos(c)}"); }
                else Log("no project center yet: Collaborate ▸ Set Center places one");
                break;
        }
    }

    private bool CoordinatesClick(Vec2 m)
    {
        if (_tool != "SETCENTER") return false;
        _doc.Edit("project center", p => p.Location.Center = m);
        LogCenter();
        EndTool();
        Plan.InvalidateVisual();
        return true;
    }

    private void CoordText_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) => ToggleReadout();

    /// <summary>Clicking the status bar's reading switches it between survey and project coordinates, as in Civil Survey 4D.</summary>
    private void ToggleReadout()
    {
        _coordMode = _coordMode == CoordinateMode.Survey ? CoordinateMode.Project : CoordinateMode.Survey;
        CoordText.Text = Pos(_cursor);
        Status(_coordMode == CoordinateMode.Survey ? "Positions in survey coordinates (E, N)." : "Positions from the project center (P  east, north).");
    }

    private void LogCenter()
    {
        var l = _doc.Project.Location;
        if (l.CenterSurvey is { } s) Log($"{l.CenterName} at E {Coordinates.F4(s.X)}, N {Coordinates.F4(s.Y)}: plans, elevations, sections and site plans centre on it; no survey coordinate changed");
        else Log("no project center: each view centres on what it shows");
    }

    /// <summary>When a linked Civil Survey 4D drawing has a project center and this project has none, take it, so both programs share one.</summary>
    private void AdoptCivilCenter(Core.Interop.CivilData data)
    {
        // Civil's project north comes with its center. It is said beside this project's, never applied: turning
        // the model on the survey is ALIGNCIVIL's to do, on purpose.
        if (data.ProjectNorth is { } pn)
        {
            double ours = Core.Interop.CoordinationPackage.ProjectNorthOf(_doc.Project.Location);
            double off = Math.Abs(((pn - ours) % 360 + 540) % 360 - 180);
            if (off > 1e-4)
                Log($"the Civil Survey 4D drawing's project north is {pn:0.####}° clockwise; this model's is {ours:0.####}° ({off:0.####}° apart). ALIGNCIVIL turns the model onto the survey.");
        }
        if (data.ProjectCenter is not { } c) return;
        if (_doc.Project.Location.CenterSurvey is { } mine)
        {
            // both have one: say whether they agree (0.01 apart or nearer), as Civil Survey 4D does on its side
            double apart = new Vec2(mine.X - c.survey.X, mine.Y - c.survey.Y).Length;
            Log(apart <= 0.01 ? $"the Civil Survey 4D drawing has the same project center ({c.name})"
                              : $"the Civil Survey 4D drawing's project center ({c.name}, E {Coordinates.F4(c.survey.X)}, N {Coordinates.F4(c.survey.Y)}) is {Core.Units.Length.Format(apart, _doc.Project.Units)} from this project's; Collaborate ▸ Coordinates ▸ Use Civil Survey 4D's takes it");
            return;
        }
        _doc.Edit("project center from civil", p => { p.Location.SetCenterFromSurvey(c.survey.X, c.survey.Y); p.Location.CenterName = c.name; });
        Log($"took the project center from the Civil Survey 4D drawing: {c.name} at E {Coordinates.F4(c.survey.X)}, N {Coordinates.F4(c.survey.Y)}");
    }
}
