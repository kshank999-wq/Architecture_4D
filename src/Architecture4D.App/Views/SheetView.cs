using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;
using Architecture4D.Core.Sheets;

namespace Architecture4D.App.Views;

/// <summary>
/// A drawing sheet on screen (DOC-01): the same <see cref="SheetDrawing"/> the PDF is written from,
/// drawn on white paper. Click a viewport to select it, drag it to move it (one undoable edit when
/// released). Wheel zooms about the cursor, middle or right drag pans, double-click fits the sheet.
/// Sheet inches have Y up; the screen is Y down.
/// </summary>
public sealed class SheetView : FrameworkElement
{
    private Document? _doc;
    private Sheet? _sheet;
    private SheetDrawing? _drawing;
    private double _scale = 30;            // pixels per inch of paper
    private Point _origin = new(20, 740);  // screen position of the sheet's bottom-left corner
    private Point? _panFrom;
    private (Guid id, Vec2 grab, Vec2 startCenter)? _drag;
    private Vec2 _dragOffset;
    private bool _fitted;

    public Guid? SelectedViewport { get; internal set; }
    public Guid? SheetId => _sheet?.Id;

    /// <summary>A viewport was selected (or the selection cleared).</summary>
    public event Action<Guid?>? ViewportSelected;
    /// <summary>A viewport was dragged; the new centre in sheet inches.</summary>
    public event Action<Guid, Vec2>? ViewportMoved;

    public SheetView()
    {
        Focusable = true;
        ClipToBounds = true;
        SizeChanged += (_, _) => { if (!_fitted) Fit(); };
    }

    public void Show(Document doc, Sheet? sheet)
    {
        bool other = sheet?.Id != _sheet?.Id;
        _doc = doc;
        _sheet = sheet;
        _drawing = sheet == null ? null : SheetRenderer.Render(doc, sheet);
        if (other) { SelectedViewport = null; _fitted = false; Fit(); }
        if (SelectedViewport is { } s && sheet?.Viewports.All(v => v.Id != s) != false) SelectedViewport = null;
        InvalidateVisual();
    }

    public void Fit()
    {
        if (_drawing == null || ActualWidth < 10 || ActualHeight < 10) return;
        _scale = Math.Min((ActualWidth - 40) / _drawing.Width, (ActualHeight - 40) / _drawing.Height);
        _origin = new Point((ActualWidth - _drawing.Width * _scale) / 2, (ActualHeight + _drawing.Height * _scale) / 2);
        _fitted = true;
        InvalidateVisual();
    }

    private Point ToScreen(Vec2 v) => new(_origin.X + v.X * _scale, _origin.Y - v.Y * _scale);
    private Vec2 ToSheet(Point p) => new((p.X - _origin.X) / _scale, (_origin.Y - p.Y) / _scale);

    // ------------------------------------------------------------------ input
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        var p = e.GetPosition(this);
        var s = ToSheet(p);
        _scale = Math.Clamp(_scale * (e.Delta > 0 ? 1.2 : 1 / 1.2), 2, 2000);
        _origin = new Point(p.X - s.X * _scale, p.Y + s.Y * _scale);
        InvalidateVisual();
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        Focus();
        var p = e.GetPosition(this);
        if (e.ChangedButton is MouseButton.Middle or MouseButton.Right) { _panFrom = p; CaptureMouse(); return; }
        if (e.ChangedButton != MouseButton.Left || _drawing == null || _sheet == null) return;
        if (e.ClickCount == 2) { Fit(); return; }
        var at = ToSheet(p);
        // the smallest box under the cursor wins, so a schedule inside a big plan box can be picked
        var hit = _drawing.Viewports.Where(kv => kv.Value.Contains(at)).OrderBy(kv => kv.Value.Width * kv.Value.Height).Select(kv => (Guid?)kv.Key).FirstOrDefault();
        SelectedViewport = hit;
        ViewportSelected?.Invoke(hit);
        if (hit is { } id && _sheet.Viewports.FirstOrDefault(v => v.Id == id) is { } vp)
        {
            _drag = (id, at, vp.Center);
            _dragOffset = new Vec2(0, 0);
            CaptureMouse();
        }
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        if (_panFrom is { } from)
        {
            _origin = new Point(_origin.X + p.X - from.X, _origin.Y + p.Y - from.Y);
            _panFrom = p;
            InvalidateVisual();
            return;
        }
        if (_drag is { } d)
        {
            var off = ToSheet(p) - d.grab;
            // a sixteenth of an inch keeps views on a tidy grid
            _dragOffset = new Vec2(Math.Round(off.X * 16) / 16, Math.Round(off.Y * 16) / 16);
            InvalidateVisual();
        }
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (_panFrom != null) { _panFrom = null; ReleaseMouseCapture(); return; }
        if (_drag is { } d)
        {
            _drag = null;
            ReleaseMouseCapture();
            var off = _dragOffset;
            _dragOffset = new Vec2(0, 0);
            if (off.Length > 1e-9) ViewportMoved?.Invoke(d.id, d.startCenter + off);
            InvalidateVisual();
        }
    }

    public void CancelDrag()
    {
        if (_drag == null) return;
        _drag = null;
        _dragOffset = new Vec2(0, 0);
        ReleaseMouseCapture();
        InvalidateVisual();
    }

    // ------------------------------------------------------------------ drawing
    private static readonly Typeface Regular = new(new FontFamily("Arial"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface Bold = new(new FontFamily("Arial"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private static readonly Brush Desk = Frozen(new SolidColorBrush(Color.FromRgb(0x5A, 0x5E, 0x66)));
    private static readonly Brush Shadow = Frozen(new SolidColorBrush(Color.FromArgb(0x60, 0, 0, 0)));
    private static readonly Pen SelectPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x1E, 0x88, 0xE5)), 1.5) { DashStyle = DashStyles.Dash });
    private static readonly Brush SelectFill = Frozen(new SolidColorBrush(Color.FromArgb(0x18, 0x1E, 0x88, 0xE5)));
    private static readonly Pen IssuePen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0xE8, 0x60, 0x4E)), 1.5));

    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Desk, null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (_drawing == null || _doc == null || _sheet == null)
        {
            var hint = new FormattedText("No sheet open. SHEET adds one; SHEETSET makes a starting set.", CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight, Regular, 13, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(hint, new Point(20, 20));
            return;
        }
        var paper = new Rect(ToScreen(new Vec2(0, _drawing.Height)), ToScreen(new Vec2(_drawing.Width, 0)));
        dc.DrawRectangle(Shadow, null, new Rect(paper.X + 4, paper.Y + 4, paper.Width, paper.Height));
        dc.DrawRectangle(Brushes.White, null, paper);

        // the viewport being dragged is drawn offset
        Rect? moving = _drag is { } d && _drawing.Viewports.TryGetValue(d.id, out var mb) ? ScreenRect(mb) : null;
        Vector shift = new(_dragOffset.X * _scale, -_dragOffset.Y * _scale);
        bool Moves(IEnumerable<Vec2> pts) => moving is { } r && pts.All(q => r.Contains(ToScreen(q)) || TitleZone(r).Contains(ToScreen(q)));

        double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        foreach (var l in _drawing.Lines)
        {
            if (l.Points.Count < 2) continue;
            double w = Math.Max(0.5, l.Weight / 72 * _scale);
            var pen = new Pen(new SolidColorBrush(Gray(l.Gray)), w);
            if (l.Dashed) pen.DashStyle = new DashStyle(new[] { 3.0 / 72 * _scale / w, 2.0 / 72 * _scale / w }, 0);
            var geo = new StreamGeometry();
            bool off = Moves(l.Points);
            using (var g = geo.Open())
            {
                g.BeginFigure(Shift(ToScreen(l.Points[0]), off, shift), false, l.Closed);
                g.PolyLineTo(l.Points.Skip(1).Select(q => Shift(ToScreen(q), off, shift)).ToList(), true, true);
            }
            geo.Freeze();
            dc.DrawGeometry(l.Filled ? pen.Brush : null, pen, geo);
        }
        foreach (var t in _drawing.Texts)
        {
            double px = t.Size / 72 * _scale;
            if (px < 2 || string.IsNullOrEmpty(t.Text)) continue;
            var ft = new FormattedText(t.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, t.Bold ? Bold : Regular,
                                       px, new SolidColorBrush(Gray(t.Gray)), dip);
            var at = ToScreen(t.At);
            double x = t.Align switch { TextAlign.Center => at.X - ft.Width / 2, TextAlign.Right => at.X - ft.Width, _ => at.X };
            var anchor = Shift(at, Moves(new[] { t.At }), shift);
            bool turned = Math.Abs(t.Angle) > 1e-9;
            if (turned) dc.PushTransform(new RotateTransform(-t.Angle, anchor.X, anchor.Y));
            dc.DrawText(ft, new Point(anchor.X + (x - at.X), anchor.Y - ft.Baseline));
            if (turned) dc.Pop();
        }

        var bad = SheetLayout.Issues(_doc, _sheet);
        foreach (var (id, box) in _drawing.Viewports)
        {
            var r = ScreenRect(box);
            if (_drag?.id == id) r.Offset(shift);
            var vp = _sheet.Viewports.FirstOrDefault(v => v.Id == id);
            bool flagged = vp != null && bad.Any(i => i.Contains(SheetLayout.Name(_doc, vp)));
            if (id == SelectedViewport) dc.DrawRectangle(SelectFill, SelectPen, r);
            else if (flagged) dc.DrawRectangle(null, IssuePen, r);
        }
    }

    private Rect ScreenRect(SheetRect b) => new(ToScreen(new Vec2(b.X0, b.Y1)), ToScreen(new Vec2(b.X1, b.Y0)));
    /// <summary>The strip under a plan where its view title sits, which moves with it.</summary>
    private Rect TitleZone(Rect r) => new(r.X, r.Bottom, r.Width, 0.75 * _scale);
    private static Point Shift(Point p, bool on, Vector by) => on ? p + by : p;
    private static Color Gray(double g) { byte b = (byte)Math.Round(Math.Clamp(g, 0, 1) * 255); return Color.FromRgb(b, b, b); }
}
