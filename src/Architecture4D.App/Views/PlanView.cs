using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;
using Architecture4D.Core.Units;

namespace Architecture4D.App.Views;

/// <summary>
/// The floor plan of one level, drawn straight from each element's plan curves (cut lines heavy,
/// projection and symbols light, door swings dashed). Model feet with Y north; the screen is Y down.
/// Pan with the middle button or right drag, zoom with the wheel about the cursor. Tools receive
/// clicks in model coordinates through <see cref="ModelClick"/>.
/// </summary>
public sealed class PlanView : FrameworkElement
{
    private Document? _doc;
    private Guid _levelId;
    private double _scale = 12;          // pixels per foot
    private Point _origin = new(60, 500); // screen position of model (0, 0)
    private Point? _panFrom;
    private Point _mouse;
    private IReadOnlyList<Vec3> _cloud = Array.Empty<Vec3>();

    public HashSet<Guid> Selection { get; } = new();
    /// <summary>Points picked so far by the active tool, for the rubber band.</summary>
    public List<Vec2> Picks { get; } = new();
    public bool RubberBand { get; set; }
    public bool RubberRectangle { get; set; }

    public event Action<Vec2, MouseButton, ModifierKeys>? ModelClick;
    public event Action<Vec2>? ModelMouseMove;

    public PlanView()
    {
        ClipToBounds = true;
        Focusable = true;
        Cursor = Cursors.Cross;
    }

    public void Show(Document? doc, Guid levelId)
    {
        _doc = doc;
        _levelId = levelId;
        InvalidateVisual();
    }

    public void ShowCloud(IReadOnlyList<Vec3> cloud) { _cloud = cloud; InvalidateVisual(); }

    public Vec2 ToModel(Point p) => new((p.X - _origin.X) / _scale, -(p.Y - _origin.Y) / _scale);
    public Point ToScreen(Vec2 v) => new(_origin.X + v.X * _scale, _origin.Y - v.Y * _scale);

    public void ZoomExtents()
    {
        if (_doc == null || ActualWidth < 10) return;
        var pts = _doc.All().Where(x => x.element.LevelId == _levelId)
            .SelectMany(x => x.geometry.Plan.SelectMany(c => c.Points)).ToList();
        if (pts.Count == 0) pts = new() { new Vec2(0, 0), new Vec2(40, 30) };
        double x0 = pts.Min(p => p.X), x1 = pts.Max(p => p.X), y0 = pts.Min(p => p.Y), y1 = pts.Max(p => p.Y);
        double w = Math.Max(x1 - x0, 1), h = Math.Max(y1 - y0, 1);
        _scale = Math.Min((ActualWidth - 80) / w, (ActualHeight - 80) / h);
        _origin = new Point(ActualWidth / 2 - (x0 + w / 2) * _scale, ActualHeight / 2 + (y0 + h / 2) * _scale);
        InvalidateVisual();
    }

    /// <summary>The element whose plan linework passes nearest the point, within a few pixels.</summary>
    public Element? HitTest(Point screen)
    {
        if (_doc == null) return null;
        Element? best = null;
        double bestD = 7;
        foreach (var (e, g) in _doc.All())
        {
            if (e.LevelId != _levelId) continue;
            foreach (var c in g.Plan)
            {
                int n = c.Points.Count;
                for (int i = 0; i < (c.Closed ? n : n - 1); i++)
                {
                    double d = SegmentDistance(screen, ToScreen(c.Points[i]), ToScreen(c.Points[(i + 1) % n]));
                    if (d < bestD) { bestD = d; best = e; }
                }
            }
        }
        return best;
    }

    private static double SegmentDistance(Point p, Point a, Point b)
    {
        var ab = b - a; var ap = p - a;
        double t = ab.LengthSquared < 1e-9 ? 0 : Math.Clamp((ap.X * ab.X + ap.Y * ab.Y) / ab.LengthSquared, 0, 1);
        return (p - (a + ab * t)).Length;
    }

    // ------------------------------------------------------------------ input
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        var p = e.GetPosition(this);
        var m = ToModel(p);
        _scale = Math.Clamp(_scale * (e.Delta > 0 ? 1.2 : 1 / 1.2), 0.05, 2000);
        _origin = new Point(p.X - m.X * _scale, p.Y + m.Y * _scale);
        InvalidateVisual();
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        Focus();
        var p = e.GetPosition(this);
        if (e.ChangedButton == MouseButton.Middle) { _panFrom = p; CaptureMouse(); return; }
        ModelClick?.Invoke(ToModel(p), e.ChangedButton, Keyboard.Modifiers);
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (_panFrom != null) { _panFrom = null; ReleaseMouseCapture(); }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        if (_panFrom is { } from)
        {
            _origin += p - from;
            _panFrom = p;
        }
        _mouse = p;
        ModelMouseMove?.Invoke(ToModel(p));
        InvalidateVisual();
    }

    // ------------------------------------------------------------------ drawing
    private static readonly Brush Back = Frozen(new SolidColorBrush(Color.FromRgb(0x20, 0x24, 0x2B)));
    private static readonly Pen CutPen = FrozenPen(Color.FromRgb(0xE6, 0xE8, 0xEA), 1.8);
    private static readonly Pen ProjPen = FrozenPen(Color.FromRgb(0x9A, 0xA7, 0xB6), 1.0);
    private static readonly Pen SymbolPen = FrozenPen(Color.FromRgb(0xC9, 0x8E, 0x52), 1.0);
    private static readonly Pen SwingPen = FrozenPen(Color.FromRgb(0x7F, 0xC4, 0xFF), 0.8, dashed: true);
    private static readonly Pen HiddenPen = FrozenPen(Color.FromRgb(0x76, 0x7D, 0x87), 0.8, dashed: true);
    private static readonly Pen SelectPen = FrozenPen(Color.FromRgb(0x4C, 0x9A, 0xFF), 2.6);
    private static readonly Pen GridPen = FrozenPen(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF), 0.5);
    private static readonly Pen RubberPen = FrozenPen(Color.FromRgb(0xF5, 0xB8, 0x40), 1.2, dashed: true);
    private static readonly Brush RoomFill = Frozen(new SolidColorBrush(Color.FromArgb(0x22, 0x4C, 0x9A, 0xFF)));
    private static readonly Brush CloudBrush = Frozen(new SolidColorBrush(Color.FromArgb(0xB0, 0xA8, 0x7B, 0xF0)));
    private static readonly Brush TextBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xA4, 0xAA, 0xB2)));
    private static readonly Typeface Face = new("Segoe UI");

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Back, null, new Rect(0, 0, ActualWidth, ActualHeight));
        DrawGrid(dc);
        if (_doc == null) return;

        foreach (var gl in _doc.Project.Grids)
        {
            dc.DrawLine(HiddenPen, ToScreen(gl.Start), ToScreen(gl.End));
            var s = ToScreen(gl.Start);
            dc.DrawEllipse(null, ProjPen, s, 10, 10);
            Label(dc, gl.Name, s, center: true);
        }

        // scan points under everything else
        if (_cloud.Count > 0)
        {
            double z0 = _doc.Project.LevelElevation(_levelId);
            int step = Math.Max(1, _cloud.Count / 40000);
            for (int i = 0; i < _cloud.Count; i += step)
            {
                var q = _cloud[i];
                if (q.Z < z0 - 1 || q.Z > z0 + 9) continue;
                var s = ToScreen(q.XY);
                dc.DrawRectangle(CloudBrush, null, new Rect(s.X - 0.75, s.Y - 0.75, 1.5, 1.5));
            }
        }

        foreach (var (e, g) in _doc.All())
        {
            if (e.LevelId != _levelId) continue;
            bool sel = Selection.Contains(e.Id);
            if (e is Room room && room.Boundary.Count >= 3)
            {
                var geo = Poly(room.Boundary, true);
                dc.DrawGeometry(RoomFill, sel ? SelectPen : null, geo);
                var c = Polygon.Centroid(room.Boundary);
                Label(dc, $"{room.Name}\n{room.Mark}  {g.Quantities.GetValueOrDefault("Area"):0} SF", ToScreen(c), center: true);
                continue;
            }
            foreach (var c in g.Plan)
            {
                var pen = sel ? SelectPen : c.Style switch
                {
                    PlanStyle.Cut => CutPen,
                    PlanStyle.Swing => SwingPen,
                    PlanStyle.Hidden => HiddenPen,
                    PlanStyle.Symbol => SymbolPen,
                    _ => ProjPen,
                };
                dc.DrawGeometry(null, pen, Poly(c.Points, c.Closed));
            }
            if (!string.IsNullOrEmpty(e.Mark) && e is FamilyInstance && g.Plan.Count > 0)
            {
                var pts = g.Plan.SelectMany(c => c.Points).ToList();
                Label(dc, e.Mark!, ToScreen(new Vec2(pts.Average(p => p.X), pts.Average(p => p.Y))) + new Vector(0, -14), center: true);
            }
        }

        if (RubberBand && Picks.Count > 0)
        {
            var a = ToScreen(Picks[^1]);
            if (RubberRectangle)
                dc.DrawRectangle(null, RubberPen, new Rect(a, _mouse));
            else
            {
                dc.DrawLine(RubberPen, a, _mouse);
                var m = ToModel(_mouse);
                double len = Picks[^1].DistanceTo(m);
                Label(dc, Length.Format(len, _doc.Project.Units), new Point((a.X + _mouse.X) / 2, (a.Y + _mouse.Y) / 2 - 16), center: true);
            }
        }
    }

    private void DrawGrid(DrawingContext dc)
    {
        // a 1' grid when zoomed in, 10' otherwise
        double step = _scale > 18 ? 1 : _scale > 2 ? 10 : 100;
        var a = ToModel(new Point(0, ActualHeight));
        var b = ToModel(new Point(ActualWidth, 0));
        if ((b.X - a.X) / step > 400) return;
        for (double x = Math.Floor(a.X / step) * step; x <= b.X; x += step)
            dc.DrawLine(GridPen, ToScreen(new Vec2(x, a.Y)), ToScreen(new Vec2(x, b.Y)));
        for (double y = Math.Floor(a.Y / step) * step; y <= b.Y; y += step)
            dc.DrawLine(GridPen, ToScreen(new Vec2(a.X, y)), ToScreen(new Vec2(b.X, y)));
    }

    private StreamGeometry Poly(IReadOnlyList<Vec2> pts, bool closed)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            if (pts.Count > 0)
            {
                c.BeginFigure(ToScreen(pts[0]), false, closed);
                for (int i = 1; i < pts.Count; i++) c.LineTo(ToScreen(pts[i]), true, false);
            }
        }
        g.Freeze();
        return g;
    }

    private void Label(DrawingContext dc, string text, Point at, bool center = false)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, 11, TextBrush,
                                   VisualTreeHelper.GetDpi(this).PixelsPerDip) { TextAlignment = center ? TextAlignment.Center : TextAlignment.Left };
        dc.DrawText(ft, center ? new Point(at.X, at.Y - ft.Height / 2) : at);
    }

    private static Brush Frozen(Brush b) { b.Freeze(); return b; }
    private static Pen FrozenPen(Color c, double w, bool dashed = false)
    {
        var p = new Pen(new SolidColorBrush(c), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        if (dashed) p.DashStyle = new DashStyle(new double[] { 4, 3 }, 0);
        p.Freeze();
        return p;
    }
}
