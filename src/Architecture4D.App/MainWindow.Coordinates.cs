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
    private void RunCoordinates(string cmd)
    {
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

    private void LogCenter()
    {
        var l = _doc.Project.Location;
        if (l.CenterSurvey is { } s) Log($"{l.CenterName} at E {Coordinates.N(s.X)}, N {Coordinates.N(s.Y)}: plans, elevations, sections and site plans centre on it; no survey coordinate changed");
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
        if (_doc.Project.Location.Center != null || data.ProjectCenter is not { } c) return;
        _doc.Edit("project center from civil", p => { p.Location.SetCenterFromSurvey(c.survey.X, c.survey.Y); p.Location.CenterName = c.name; });
        Log($"took the project center from the Civil Survey 4D drawing: {c.name} at E {Coordinates.N(c.survey.X)}, N {Coordinates.N(c.survey.Y)}");
    }
}
