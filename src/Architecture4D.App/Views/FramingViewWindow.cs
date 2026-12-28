using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Architecture4D.Core.Framing;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Mep;
using Architecture4D.Core.Model;
using Microsoft.Win32;
using Point = System.Windows.Point;

namespace Architecture4D.App.Views;

/// <summary>A framed wall seen square on: every member, the openings, and the MEP inside it - pipes, cable, boxes and the holes bored for them.</summary>
public sealed class FramingCanvas : FrameworkElement
{
    public Wall? Wall { get; set; }
    public Document? Doc { get; set; }
    public FrameMember? Selected { get; set; }
    public double? Cursor { get; set; }
    public List<MepIssue> Issues { get; set; } = new();
    private double _k = 20, _ox, _oy, _minU, _maxZ;

    public (double u, double z) ToWall(Point s) => ((s.X - _ox) / _k + _minU, _maxZ - (s.Y - _oy) / _k);
    private Point S(double u, double z) => new(_ox + (u - _minU) * _k, _oy + (_maxZ - z) * _k);

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xF7, 0xF5, 0xF0)), null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (Wall?.LastFrame is not { } fr || Doc == null) return;
        var ms = fr.Frame.Members;
        if (ms.Count == 0) return;
        _minU = ms.Min(m => m.U0) - 0.5; double maxU = ms.Max(m => m.U1) + 0.5;
        double minZ = -0.5; _maxZ = ms.Max(m => m.Z1) + 0.5;
        _k = Math.Min((ActualWidth - 40) / (maxU - _minU), (ActualHeight - 40) / (_maxZ - minZ));
        _ox = 20; _oy = 20;
        var wood = new SolidColorBrush(Color.FromRgb(0xE2, 0xC2, 0x93)); var plate = new SolidColorBrush(Color.FromRgb(0xC9, 0x9E, 0x63));
        var header = new SolidColorBrush(Color.FromRgb(0xB0, 0x7E, 0x45)); var pt = new SolidColorBrush(Color.FromRgb(0x8F, 0xA8, 0x6B));
        var edge = new Pen(new SolidColorBrush(Color.FromRgb(0x6B, 0x50, 0x30)), 0.8);
        foreach (var m in ms)
        {
            var fill = m.Size.StartsWith("PT ") ? pt : m.Kind switch { MemberKind.TopPlate or MemberKind.BottomPlate => plate, MemberKind.Header => header, _ => wood };
            var r = new Rect(S(m.U0, m.Z1), S(m.U1, m.Z0));
            dc.DrawRectangle(fill, ReferenceEquals(m, Selected) ? new Pen(Brushes.OrangeRed, 2.5) : edge, r);
        }
        // MEP inside the wall, projected square onto it
        var p = Doc.Project;
        double ext = Wall.ExteriorFaceOffset(p), thick = Wall.Thickness(p);
        foreach (var run in p.Elements.OfType<MepRun>())
        {
            var pts = run.ModelPoints(p);
            var col = (Color)ColorConverter.ConvertFromString(MepCatalog.Color(run.System));
            var pen = new Pen(new SolidColorBrush(col), Math.Max(2, run.Radius * 2 * _k));
            pen.StartLineCap = pen.EndLineCap = PenLineCap.Round;
            for (int i = 1; i < pts.Count; i++)
            {
                var a = fr.Local(pts[i - 1]); var b = fr.Local(pts[i]);
                bool inA = a.o <= ext + 0.01 && a.o >= ext - thick - 0.01, inB = b.o <= ext + 0.01 && b.o >= ext - thick - 0.01;
                if (!inA && !inB) continue;
                dc.DrawLine(pen, S(a.u, a.z), S(b.u, b.z));
            }
        }
        foreach (var dev in p.Elements.OfType<MepDevice>().Where(d => d.HostId == Wall.Id))
        {
            var c = fr.Local(dev.Placement(p).TransformPoint(Vec3.Zero));
            var (w, _, h) = dev.Box;
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0xC0, 0x2F, 0x6F, 0xD0)), new Pen(Brushes.Navy, 1), new Rect(S(c.u - w / 2, c.z + h / 2), S(c.u + w / 2, c.z - h / 2)));
        }
        foreach (var iss in Issues)
        {
            var c = fr.Local(iss.At);
            var at = S(c.u, c.z);
            dc.DrawEllipse(null, new Pen(iss.Conflict ? Brushes.Red : Brushes.SeaGreen, iss.Conflict ? 2.5 : 1.2), at, iss.Conflict ? 8 : 4, iss.Conflict ? 8 : 4);
        }
        if (Cursor is { } cu) dc.DrawLine(new Pen(Brushes.OrangeRed, 1) { DashStyle = DashStyles.Dash }, S(cu, minZ), S(cu, _maxZ));
        var ft = new FormattedText($"{Wall.Name} — {fr.Frame.Lumber} at {Wall.StudSpacing:0}\" o.c. — click a stud to select it", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, Brushes.DimGray, 1);
        dc.DrawText(ft, new Point(20, 2));
    }
}

/// <summary>
/// The framing view (FRAMINGVIEW): a framed wall large, every member and what runs inside it, to adjust by hand -
/// select a stud, delete it, add one, drag it along - with this wall's conflicts and holes, its cut list, and a
/// systems section cut wherever you click.
/// </summary>
public sealed class FramingViewWindow : Window
{
    private readonly MainWindow _main;
    private readonly Guid _wallId;
    private readonly FramingCanvas _canvas = new();
    private readonly StackPanel _side = new() { Width = 360, Margin = new Thickness(10) };
    private string _mode = "select";
    private FrameMember? _drag;

    public FramingViewWindow(MainWindow main, Guid wallId)
    {
        _main = main; _wallId = wallId;
        Owner = main;
        Title = "Framing View";
        Width = 1400; Height = 860;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (Brush)main.FindResource("PanelBrush");
        Foreground = (Brush)main.FindResource("TextBrush");
        var dock = new DockPanel();
        var scroll = new ScrollViewer { Content = _side, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        DockPanel.SetDock(scroll, Dock.Right);
        dock.Children.Add(scroll);
        dock.Children.Add(new Border { Margin = new Thickness(10, 10, 0, 10), BorderBrush = (Brush)main.FindResource("BorderBrush"), BorderThickness = new Thickness(1), Child = _canvas });
        Content = dock;
        _canvas.MouseLeftButtonDown += Down;
        _canvas.MouseMove += Move;
        _canvas.MouseLeftButtonUp += Up;
        KeyDown += (_, e) => { if (e.Key == Key.Delete && _canvas.Selected != null) RemoveSelected(); };
        Refresh();
    }

    private Wall? Wall => _main.Doc.Project.Find<Wall>(_wallId);

    public void Refresh()
    {
        var doc = _main.Doc;
        if (Wall is not { } w) { Close(); return; }
        doc.Geometry(w);
        _canvas.Doc = doc; _canvas.Wall = w;
        _canvas.Issues = MepNetwork.Check(doc).Where(i => i.OtherId == w.Id).ToList();
        if (_canvas.Selected != null && w.LastFrame?.Frame.Members.Contains(_canvas.Selected) != true) _canvas.Selected = null;
        _canvas.InvalidateVisual();
        Fill();
    }

    private void Fill()
    {
        var doc = _main.Doc;
        var w = Wall!;
        _side.Children.Clear();
        var subtle = (Brush)_main.FindResource("TextSubtleBrush");
        void H(string t) => _side.Children.Add(new TextBlock { Text = t, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 4) });
        void T(string t, Brush? b = null) => _side.Children.Add(new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Foreground = b ?? Foreground, FontSize = 11.5, Margin = new Thickness(0, 1, 0, 1) });
        var tools = new WrapPanel();
        Button B(string text, Action a, string tip) { var b = new Button { Content = text, Padding = new Thickness(9, 3, 9, 3), Margin = new Thickness(0, 0, 6, 6), ToolTip = tip }; b.Click += (_, _) => a(); tools.Children.Add(b); return b; }
        B(_mode == "select" ? "● Select / drag" : "Select / drag", () => { _mode = "select"; Fill(); }, "Click a stud to select it; drag it along the wall to move it; Delete removes it");
        B(_mode == "add" ? "● Add stud" : "Add stud", () => { _mode = "add"; Fill(); }, "Click where a stud goes");
        B(_mode == "section" ? "● Systems section" : "Systems section", () => { _mode = "section"; Fill(); }, "Click where to cut the wall: a labelled section of the layers and everything running in it, added to the details");
        B("Delete stud", RemoveSelected, "Take out the selected stud");
        B("Reset hand edits", () => _main.EditWall(_wallId, "reset framing", x => { x.StudsAdded.Clear(); x.StudsRemoved.Clear(); }), "Back to the frame as laid out");
        _side.Children.Add(tools);
        var fr = w.LastFrame;
        H("Wall");
        T($"{w.Name} — {w.Assembly}");
        if (fr != null) T($"{fr.Frame.Lumber}, {w.StudSpacing:0}\" o.c.; {fr.Frame.Members.Count(m => m.Kind is MemberKind.Stud or MemberKind.KingStud or MemberKind.JackStud or MemberKind.Cripple or MemberKind.CornerStud)} studs and cripples, {fr.Frame.Members.Count(m => m.Kind == MemberKind.Header)} headers");
        if (w.StudsAdded.Count + w.StudsRemoved.Count > 0) T($"Hand edits: {w.StudsAdded.Count} added, {w.StudsRemoved.Count} taken out", subtle);
        if (_canvas.Selected is { } sel)
        {
            H("Selected");
            T($"{WallFraming.PartName(sel.Kind)} {sel.Size}, {CutList.Length16(Math.Max(sel.U1 - sel.U0, sel.Z1 - sel.Z0))} long, at {CutList.Length16((sel.U0 + sel.U1) / 2)} along");
        }
        H("Systems in this wall");
        var issues = _canvas.Issues;
        if (issues.Count == 0) T("No pipe, duct or cable goes through its framing.", subtle);
        foreach (var i in issues.OrderByDescending(i => i.Conflict).Take(25)) T((i.Conflict ? "⚠ " : "✓ ") + i.Description, i.Conflict ? Brushes.OrangeRed : null);
        H("Cut list");
        var cut = Core.Schedules.Schedules.FramingCutList(doc, w.Id);
        Brush R(string k) => (Brush)_main.FindResource(k);
        var grid = new DataGrid
        {
            ItemsSource = cut.Rows.Select(r => new { Mark = r[0], Part = r[2], Size = r[3], Cut = r[4], From = r[5] }).ToList(), IsReadOnly = true, Height = 260, FontSize = 11,
            HeadersVisibility = DataGridHeadersVisibility.Column, AutoGenerateColumns = true,
            Background = R("PanelBrush"), RowBackground = R("PanelBrush"), AlternatingRowBackground = R("WindowBrush"), Foreground = R("TextBrush"),
            BorderBrush = R("BorderBrush"), HorizontalGridLinesBrush = R("BorderSoftBrush"), VerticalGridLinesBrush = R("BorderSoftBrush"),
        };
        var hs = new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader));
        hs.Setters.Add(new Setter(BackgroundProperty, R("PanelHeaderBrush"))); hs.Setters.Add(new Setter(ForegroundProperty, R("TextBrush"))); hs.Setters.Add(new Setter(PaddingProperty, new Thickness(4, 2, 4, 2)));
        grid.ColumnHeaderStyle = hs;
        _side.Children.Add(grid);
        foreach (var t in cut.Totals) T(t, subtle);
        var csv = new Button { Content = "Export cut list (CSV)…", Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(9, 3, 9, 3) };
        csv.Click += (_, _) =>
        {
            var dlg = new SaveFileDialog { Filter = "CSV|*.csv", FileName = $"{w.Name} cut list.csv" };
            if (dlg.ShowDialog(this) == true) File.WriteAllText(dlg.FileName, cut.ToCsv());
        };
        _side.Children.Add(csv);
    }

    private void RemoveSelected()
    {
        if (_canvas.Selected is not { } m) return;
        if (m.Kind is not (MemberKind.Stud or MemberKind.Cripple or MemberKind.Backing)) { MessageBox.Show(this, "Only common studs, cripples and backing come out by hand; kings, jacks, plates and headers follow the openings.", "Framing View"); return; }
        double u = (m.U0 + m.U1) / 2;
        _canvas.Selected = null;
        _main.EditWall(_wallId, "remove stud", x => { x.StudsRemoved.Add(u); x.StudsAdded.RemoveAll(a => Math.Abs(a - u) < 1.0 / 12); });
    }

    private void Down(object sender, MouseButtonEventArgs e)
    {
        var (u, z) = _canvas.ToWall(e.GetPosition(_canvas));
        var w = Wall;
        if (w?.LastFrame is not { } fr) return;
        switch (_mode)
        {
            case "add":
                _main.EditWall(_wallId, "add stud", x => { x.StudsAdded.Add(u); x.StudsRemoved.RemoveAll(r => Math.Abs(r - u) < 1.0 / 12); });
                break;
            case "section":
                _main.AddDetailFromFraming(Core.Views.WallSystemsSection.Detail(_main.Doc, w, u));
                _mode = "select";
                Fill();
                break;
            default:
                _canvas.Selected = fr.Frame.Members.Where(m => u >= m.U0 - 0.02 && u <= m.U1 + 0.02 && z >= m.Z0 && z <= m.Z1).OrderBy(m => m.U1 - m.U0).FirstOrDefault();
                _drag = _canvas.Selected is { Kind: MemberKind.Stud } ? _canvas.Selected : null;
                if (_drag != null) _canvas.CaptureMouse();
                _canvas.InvalidateVisual();
                Fill();
                break;
        }
    }

    private void Move(object sender, MouseEventArgs e)
    {
        var (u, _) = _canvas.ToWall(e.GetPosition(_canvas));
        _canvas.Cursor = _mode is "add" or "section" || _drag != null ? u : null;
        _canvas.InvalidateVisual();
    }

    private void Up(object sender, MouseButtonEventArgs e)
    {
        if (_drag is not { } m) return;
        _canvas.ReleaseMouseCapture();
        var (u, _) = _canvas.ToWall(e.GetPosition(_canvas));
        double from = (m.U0 + m.U1) / 2;
        _drag = null;
        _canvas.Cursor = null;
        if (Math.Abs(u - from) < 0.5 / 12) return;
        _main.EditWall(_wallId, "move stud", x => { x.StudsRemoved.Add(from); x.StudsAdded.RemoveAll(a => Math.Abs(a - from) < 1.0 / 12); x.StudsAdded.Add(u); });
    }
}
