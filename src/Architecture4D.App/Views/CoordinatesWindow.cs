using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.App.Views;

/// <summary>
/// Collaborate ▸ Coordinates: the survey control the project sits on (the coordinate system both
/// Architecture 4D and Civil Survey 4D use, never moved by working in the drawing) and the project
/// center, the working point views and sheets centre on. Positions can be shown either way.
/// </summary>
public sealed class CoordinatesWindow : Window
{
    private readonly TextBox _system = new(), _datum = new(), _e0 = new(), _n0 = new(), _z0 = new(), _angle = new();
    private readonly TextBox _name = new(), _ce = new(), _cn = new();
    private readonly RadioButton _survey = new() { Content = "Survey: easting and northing", GroupName = "mode" };
    private readonly RadioButton _project = new() { Content = "Project: distances from the project center", GroupName = "mode" };
    private readonly TextBlock _centerNote = new() { TextWrapping = TextWrapping.Wrap, FontSize = 11, Margin = new Thickness(0, 4, 0, 0) };
    private bool _clear;

    /// <summary>What the person chose: the new location, how positions show, and whether to pick the center in the plan.</summary>
    public ProjectLocation? Result { get; private set; }
    public CoordinateMode Mode { get; private set; }
    public bool PickInPlan { get; private set; }

    public CoordinatesWindow(Window owner, Document doc, CoordinateMode mode)
    {
        Owner = owner;
        Title = "Coordinates";
        Width = 600; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        Background = (Brush)owner.FindResource("PanelBrush");
        Foreground = (Brush)owner.FindResource("TextBrush");
        var subtle = (Brush)owner.FindResource("TextSubtleBrush");
        var loc = doc.Project.Location;
        string F(double v) => v.ToString("0.###", CultureInfo.CurrentCulture);

        var form = new StackPanel { Margin = new Thickness(16) };
        void Heading(string t) => form.Children.Add(new TextBlock { Text = t, FontWeight = FontWeights.SemiBold, FontSize = 13, Margin = new Thickness(0, 10, 0, 2) });
        void Note(string t) => form.Children.Add(new TextBlock { Text = t, Foreground = subtle, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
        Grid Row(params (string label, FrameworkElement box)[] cells)
        {
            var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            foreach (var _ in cells) { g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition()); }
            for (int i = 0; i < cells.Length; i++)
            {
                var l = new TextBlock { Text = cells[i].label, Foreground = subtle, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(i == 0 ? 0 : 10, 0, 6, 0) };
                Grid.SetColumn(l, 2 * i); g.Children.Add(l);
                Grid.SetColumn(cells[i].box, 2 * i + 1); g.Children.Add(cells[i].box);
            }
            form.Children.Add(g);
            return g;
        }

        Heading("Survey control — the coordinate system");
        Note("Every position is a survey easting, northing and elevation, the same in Civil Survey 4D. Working in the drawing never moves it; change it only to put the building on the survey (Collaborate ▸ Align to Civil does it from two points on a linked drawing).");
        _system.Text = loc.CoordinateSystem; _datum.Text = loc.VerticalDatum;
        Row(("Coordinate system", _system), ("Vertical datum", _datum));
        _e0.Text = F(loc.SurveyPointOfOrigin.X); _n0.Text = F(loc.SurveyPointOfOrigin.Y); _z0.Text = F(loc.SurveyPointOfOrigin.Z);
        _angle.Text = F(Coordinates.ProjectNorth(loc));
        Row(("Model origin at E", _e0), ("N", _n0), ("Elev.", _z0));
        var bearing = new TextBlock { Foreground = subtle, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        void ShowBearing() => bearing.Text = double.TryParse(_angle.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var d) ? Coordinates.Bearing(d) : "";
        _angle.TextChanged += (_, _) => ShowBearing();
        ShowBearing();
        var trueNorth = new Button { Content = "True north", Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(10, 0, 0, 0), ToolTip = "Project north on true north (0°)" };
        trueNorth.Click += (_, _) => _angle.Text = "0";
        var pnRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
        pnRow.Children.Add(new TextBlock { Text = "Project north, degrees clockwise of true north", Foreground = subtle, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        _angle.Width = 80;
        pnRow.Children.Add(_angle); pnRow.Children.Add(bearing); pnRow.Children.Add(trueNorth);
        form.Children.Add(pnRow);

        Heading("Project center — the working center");
        Note("A point on the project, tied to the survey. Plans, elevations, sections and site plans are centred on it, so every sheet lines up; positions can be read from it. Moving it changes no coordinates.");
        _name.Text = loc.CenterName;
        var cs = loc.CenterSurvey;
        _ce.Text = cs is { } c1 ? F(c1.X) : ""; _cn.Text = cs is { } c2 ? F(c2.Y) : "";
        Row(("Name", _name), ("E", _ce), ("N", _cn));
        var buttons = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        Button B(string text, string tip, Action click)
        {
            var b = new Button { Content = text, ToolTip = tip, Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, 0, 6, 4) };
            b.Click += (_, _) => click();
            buttons.Children.Add(b);
            return b;
        }
        B("Pick in plan…", "Close this and click the center in the plan", () => { PickInPlan = true; Commit(); });
        B("Building center", "The middle of the building's walls and floors", () =>
        {
            if (Coordinates.BuildingCenter(doc) is not { } bc) { _centerNote.Text = "There is no building to take the middle of yet."; return; }
            var s = loc.ToSurvey(new Vec3(bc.X, bc.Y, 0));
            _ce.Text = F(s.X); _cn.Text = F(s.Y); _clear = false;
            _centerNote.Text = "The middle of the building.";
        });
        var civil = doc.Linked.Select(l => l.data.ProjectCenter).FirstOrDefault(x => x != null);
        if (civil is { } cc)
            B($"Use Civil Survey 4D's ({cc.name})", "The project center the linked Civil Survey 4D drawing has", () =>
            {
                _ce.Text = F(cc.survey.X); _cn.Text = F(cc.survey.Y); _name.Text = cc.name; _clear = false;
                _centerNote.Text = "The same center as the linked Civil Survey 4D drawing.";
            });
        B("Clear", "No project center: each view centres on what it shows", () => { _ce.Text = _cn.Text = ""; _clear = true; _centerNote.Text = "Views will centre on what they show."; });
        form.Children.Add(buttons);
        _centerNote.Foreground = subtle;
        _centerNote.Text = cs == null ? "No project center yet: each view centres on what it shows." : "";
        form.Children.Add(_centerNote);

        Heading("Show positions as");
        _survey.IsChecked = mode == CoordinateMode.Survey; _project.IsChecked = mode == CoordinateMode.Project;
        form.Children.Add(_survey); form.Children.Add(_project);

        var ok = new Button { Content = "OK", Padding = new Thickness(18, 4, 18, 4), IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(18, 4, 18, 4), IsCancel = true };
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        bar.Children.Add(ok); bar.Children.Add(cancel);
        form.Children.Add(bar);
        Content = form;

        void Commit()
        {
            bool Num(TextBox t, out double v) => double.TryParse(t.Text.Replace(",", ""), NumberStyles.Float, CultureInfo.CurrentCulture, out v)
                                                || double.TryParse(t.Text.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out v);
            if (!Num(_e0, out var e0) || !Num(_n0, out var n0) || !Num(_z0, out var z0) || !Num(_angle, out var ang))
            { _centerNote.Text = "The survey control needs numbers for E, N, elevation and north."; return; }
            var next = new ProjectLocation
            {
                CoordinateSystem = _system.Text.Trim().Length == 0 ? "Unspecified" : _system.Text.Trim(),
                VerticalDatum = _datum.Text.Trim().Length == 0 ? "Unspecified" : _datum.Text.Trim(),
                SurveyPointOfOrigin = new Vec3(e0, n0, z0), AngleToNorth = -ang,
                CenterName = _name.Text.Trim().Length == 0 ? "Project Center" : _name.Text.Trim(),
                Center = loc.Center,
            };
            bool hasE = _ce.Text.Trim().Length > 0, hasN = _cn.Text.Trim().Length > 0;
            if (_clear || (!hasE && !hasN)) next.Center = null;
            else if (Num(_ce, out var ce) && Num(_cn, out var cn)) next.SetCenterFromSurvey(ce, cn);
            else { _centerNote.Text = "The project center needs an easting and a northing (or Clear)."; return; }
            Result = next;
            Mode = _project.IsChecked == true ? CoordinateMode.Project : CoordinateMode.Survey;
            DialogResult = true;
        }
        ok.Click += (_, _) => Commit();
    }
}
