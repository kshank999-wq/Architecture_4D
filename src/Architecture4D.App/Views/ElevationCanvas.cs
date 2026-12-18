using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;
using Architecture4D.Core.Openings;
using Architecture4D.Core.Units;

namespace Architecture4D.App.Views;

/// <summary>
/// The creator's canvas (§3): a door or window drawn in elevation (or plan), over the scan snapshot it is
/// traced from. World units are feet, X across, Z up. The wheel zooms about the cursor, middle or right drag
/// pans, and left clicks are handed to the window as world points (for tracing and corner picks).
/// </summary>
public sealed class ElevationCanvas : FrameworkElement
{
    // ---- what is shown ----
    public OpeningLayout? Layout { get; private set; }
    public bool PlanMode { get; set; }
    /// <summary>The layout failed to build; it is drawn faded with this message (the last valid one is kept).</summary>
    public string? Banner { get; set; }
    public ImageSource? Snapshot { get; private set; }
    /// <summary>The snapshot's extent in world feet.</summary>
    public Rect SnapshotWorld { get; private set; }
    public bool ShowSnapshot { get; set; } = true;
    public bool ShowDesign { get; set; } = true;
    public UnitSystem Units { get; set; } = UnitSystem.Imperial;

    /// <summary>Points being traced, the arc-through point waiting for its end, and corner picks.</summary>
    public List<Vec2> Trace { get; } = new();
    public List<SketchSegment> TraceSegments { get; } = new();
    public Vec2? ArcThrough { get; set; }
    public List<Vec2> Corners { get; } = new();
    /// <summary>A two-click measurement read off the snapshot; it attaches to nothing.</summary>
    public List<Vec2> MeasurePoints { get; } = new();
    /// <summary>How solid the design is drawn over the scan, so the scan shows through while it is matched by eye.</summary>
    public double DesignOpacity { get; set; } = 0.7;
    /// <summary>Loops already traced (panes), drawn dashed.</summary>
    public List<List<Vec2>> Traced { get; } = new();
    public OpeningPiece? Hover { get; private set; }

    public event Action<Vec2, MouseButtonEventArgs>? WorldClick;
    public event Action<Vec2>? WorldMove;

    // ---- view ----
    private double _scale = 60;            // pixels per foot
    private Vec2 _centre = new(0, 3);      // world point at the middle of the control
    private Point? _panFrom;
    private Vec2 _mouse;

    private static readonly Brush Back = Frozen(new SolidColorBrush(Color.FromRgb(0x20, 0x24, 0x2B)));
    private static readonly Pen GridPen = FrozenPen(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF), 1);
    private static readonly Pen TracePen = FrozenPen(Color.FromRgb(0xFF, 0xB0, 0x3B), 1.8);
    private static readonly Pen TracedPen = FrozenPen(Color.FromRgb(0xFF, 0xB0, 0x3B), 1.2, dashed: true);
    private static readonly Pen CornerPen = FrozenPen(Color.FromRgb(0x5B, 0xD1, 0xA0), 1.6);
    private static readonly Pen DimPen = FrozenPen(Color.FromRgb(0xA4, 0xAA, 0xB2), 0.8);
    private static readonly Pen HoverPen = FrozenPen(Color.FromRgb(0x4C, 0x9A, 0xFF), 2.2);
    private static readonly Typeface Face = new("Segoe UI");

    public ElevationCanvas()
    {
        Focusable = true;
        ClipToBounds = true;
        SnapsToDevicePixels = true;
    }

    public void ShowLayout(OpeningLayout? layout, string? banner = null)
    {
        if (layout != null) Layout = layout;
        Banner = banner;
        InvalidateVisual();
    }

    public void SetSnapshot(ImageSource? image, Rect world)
    {
        Snapshot = image;
        SnapshotWorld = world;
        InvalidateVisual();
    }

    /// <summary>Frames the design and the snapshot.</summary>
    public void Fit()
    {
        var r = Rect.Empty;
        if (Layout != null)
        {
            foreach (var (_, line, _) in PlanMode ? PlanLines(Layout) : Layout.Elevation().Select(e => (e.Component, e.Line, e.Closed)))
                foreach (var q in line) r.Union(new Point(q.X, q.Y));
        }
        if (Snapshot != null && ShowSnapshot && !PlanMode) r.Union(SnapshotWorld);
        if (r.IsEmpty || ActualWidth < 10 || ActualHeight < 10) return;
        r.Inflate(Math.Max(0.5, r.Width * 0.08), Math.Max(0.5, r.Height * 0.08));
        _scale = Math.Min(ActualWidth / r.Width, ActualHeight / r.Height);
        _centre = new Vec2(r.X + r.Width / 2, r.Y + r.Height / 2);
        InvalidateVisual();
    }

    public Point ToScreen(Vec2 w) => new(ActualWidth / 2 + (w.X - _centre.X) * _scale, ActualHeight / 2 - (w.Y - _centre.Y) * _scale);
    public Vec2 ToWorld(Point s) => new(_centre.X + (s.X - ActualWidth / 2) / _scale, _centre.Y - (s.Y - ActualHeight / 2) / _scale);

    // ------------------------------------------------------------------ input

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        var at = ToWorld(e.GetPosition(this));
        double f = e.Delta > 0 ? 1.2 : 1 / 1.2;
        _scale = Math.Clamp(_scale * f, 2, 5000);
        // keep the point under the cursor where it was
        var after = ToWorld(e.GetPosition(this));
        _centre = _centre + (at - after);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        Focus();
        if (e.ChangedButton is MouseButton.Middle or MouseButton.Right)
        {
            _panFrom = e.GetPosition(this);
            CaptureMouse();
            e.Handled = true;
            return;
        }
        if (e.ChangedButton == MouseButton.Left) WorldClick?.Invoke(ToWorld(e.GetPosition(this)), e);
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (_panFrom != null && e.ChangedButton is MouseButton.Middle or MouseButton.Right)
        {
            _panFrom = null;
            ReleaseMouseCapture();
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        if (_panFrom is { } from)
        {
            _centre = new Vec2(_centre.X - (p.X - from.X) / _scale, _centre.Y + (p.Y - from.Y) / _scale);
            _panFrom = p;
        }
        _mouse = ToWorld(p);
        Hover = PlanMode ? null : HitPiece(_mouse);
        WorldMove?.Invoke(_mouse);
        InvalidateVisual();
    }

    private OpeningPiece? HitPiece(Vec2 w)
    {
        if (Layout == null || !ShowDesign) return null;
        for (int i = Layout.Pieces.Count - 1; i >= 0; i--)
        {
            var piece = Layout.Pieces[i];
            if (piece.Component == "Infill") continue;
            var outline = ElevationOutline(piece);
            if (Polygon.Contains(outline, w) && (piece.Inner == null || !Polygon.Contains(piece.Inner.ToList(), w))) return piece;
        }
        return null;
    }

    // ------------------------------------------------------------------ drawing

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Back, null, new Rect(0, 0, ActualWidth, ActualHeight));
        DrawGrid(dc);

        if (Snapshot != null && ShowSnapshot && !PlanMode)
        {
            var a = ToScreen(new Vec2(SnapshotWorld.Left, SnapshotWorld.Bottom));
            var b = ToScreen(new Vec2(SnapshotWorld.Right, SnapshotWorld.Top));
            dc.DrawImage(Snapshot, new Rect(a, b));
        }

        if (Layout != null && ShowDesign)
        {
            bool overScan = Snapshot != null && ShowSnapshot && !PlanMode;
            dc.PushOpacity(Banner != null ? 0.35 : overScan ? DesignOpacity : 1);
            if (PlanMode) DrawPlan(dc, Layout, ToScreen, 1);
            else
            {
                DrawElevation(dc, Layout, ToScreen, 1, translucent: Snapshot != null && ShowSnapshot);
                DrawDimensions(dc, Layout);
            }
            dc.Pop();
            if (Hover != null)
                dc.DrawGeometry(null, HoverPen, Poly(ElevationOutline(Hover), ToScreen, true));
        }

        foreach (var loop in Traced) dc.DrawGeometry(null, TracedPen, Poly(loop, ToScreen, true));
        DrawTrace(dc);
        DrawMeasure(dc);

        foreach (var c in Corners)
        {
            var s = ToScreen(c);
            dc.DrawLine(CornerPen, new Point(s.X - 8, s.Y), new Point(s.X + 8, s.Y));
            dc.DrawLine(CornerPen, new Point(s.X, s.Y - 8), new Point(s.X, s.Y + 8));
        }
        if (Corners.Count == 1)
        {
            var a = ToScreen(Corners[0]); var b = ToScreen(_mouse);
            dc.DrawRectangle(null, CornerPen, new Rect(a, b));
        }

        if (Banner != null)
        {
            var t = Text(Banner, 13, Brushes.White);
            t.MaxTextWidth = Math.Max(100, ActualWidth - 40);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0xE0, 0x9A, 0x2E, 0x22)), null, new Rect(12, 12, t.Width + 20, t.Height + 12), 4, 4);
            dc.DrawText(t, new Point(22, 18));
        }
    }

    private void DrawGrid(DrawingContext dc)
    {
        // a line every foot, or every 5' when zoomed out
        double step = _scale < 12 ? 5 : 1;
        var tl = ToWorld(new Point(0, 0)); var br = ToWorld(new Point(ActualWidth, ActualHeight));
        for (double x = Math.Floor(tl.X / step) * step; x <= br.X; x += step)
            dc.DrawLine(GridPen, ToScreen(new Vec2(x, tl.Y)), ToScreen(new Vec2(x, br.Y)));
        for (double z = Math.Floor(br.Y / step) * step; z <= tl.Y; z += step)
            dc.DrawLine(GridPen, ToScreen(new Vec2(tl.X, z)), ToScreen(new Vec2(br.X, z)));
    }

    private void DrawTrace(DrawingContext dc)
    {
        if (Trace.Count == 0) return;
        var pts = new List<Vec2>();
        foreach (var s in TraceSegments) pts.AddRange(s.Flatten(4));
        pts.Add(Trace[^1]);
        if (ArcThrough is { } through)
            pts.AddRange(SketchSegment.FromThreePoints(Trace[^1], through, _mouse).Flatten(4));
        else pts.Add(_mouse);
        dc.DrawGeometry(null, TracePen, Poly(pts, ToScreen, false));
        foreach (var p in Trace)
        {
            var s = ToScreen(p);
            dc.DrawRectangle(TracePen.Brush, null, new Rect(s.X - 3, s.Y - 3, 6, 6));
        }
        if (ArcThrough is { } t2)
        {
            var s = ToScreen(t2);
            dc.DrawEllipse(null, TracePen, s, 4, 4);
        }
    }

    private static readonly Pen MeasurePen = FrozenPen(Color.FromRgb(0xFF, 0x7A, 0x9A), 1.4);

    private void DrawMeasure(DrawingContext dc)
    {
        if (MeasurePoints.Count == 0) return;
        var a = MeasurePoints[0]; var b = MeasurePoints.Count > 1 ? MeasurePoints[1] : _mouse;
        var sa = ToScreen(a); var sb = ToScreen(b);
        // the run and rise as well as the straight line, since a size is usually one or the other
        var corner = ToScreen(new Vec2(b.X, a.Y));
        dc.DrawLine(FrozenPen(Color.FromArgb(0x99, 0xFF, 0x7A, 0x9A), 0.8, dashed: true), sa, corner);
        dc.DrawLine(FrozenPen(Color.FromArgb(0x99, 0xFF, 0x7A, 0x9A), 0.8, dashed: true), corner, sb);
        dc.DrawLine(MeasurePen, sa, sb);
        foreach (var s in new[] { sa, sb }) dc.DrawEllipse(null, MeasurePen, s, 3.5, 3.5);
        var t = Text(MeasureText(a, b), 12, Brushes.White);
        var at = new Point(Math.Max(sa.X, sb.X) + 10, Math.Min(sa.Y, sb.Y));
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0xD0, 0x5A, 0x1F, 0x33)), null, new Rect(at.X - 5, at.Y - 3, t.Width + 10, t.Height + 6), 3, 3);
        dc.DrawText(t, at);
    }

    public string MeasureText(Vec2 a, Vec2 b) =>
        $"{Length.Format(a.DistanceTo(b), Units)}\nacross {Length.Format(Math.Abs(b.X - a.X), Units)}\nup {Length.Format(Math.Abs(b.Y - a.Y), Units)}";

    private void DrawDimensions(DrawingContext dc, OpeningLayout L)
    {
        if (L.Outline.Count < 3) return;
        double x0 = L.Outline.Min(q => q.X), x1 = L.Outline.Max(q => q.X), z0 = L.Outline.Min(q => q.Y), z1 = L.Outline.Max(q => q.Y);
        double off = 24 / _scale;
        Dim(dc, new Vec2(x0, z0 - off), new Vec2(x1, z0 - off), Length.Format(x1 - x0, Units));
        Dim(dc, new Vec2(x1 + off, z0), new Vec2(x1 + off, z1), Length.Format(z1 - z0, Units));
        if (Math.Abs(z0) > 1e-6) Dim(dc, new Vec2(x0 - off, 0), new Vec2(x0 - off, z0), Length.Format(z0, Units));
    }

    private void Dim(DrawingContext dc, Vec2 a, Vec2 b, string label)
    {
        var sa = ToScreen(a); var sb = ToScreen(b);
        dc.DrawLine(DimPen, sa, sb);
        foreach (var s in new[] { sa, sb }) dc.DrawLine(DimPen, new Point(s.X - 4, s.Y + 4), new Point(s.X + 4, s.Y - 4));
        var t = Text(label, 11, DimPen.Brush);
        var mid = new Point((sa.X + sb.X) / 2, (sa.Y + sb.Y) / 2);
        if (Math.Abs(sa.Y - sb.Y) < 1)
            dc.DrawText(t, new Point(mid.X - t.Width / 2, mid.Y + 3));
        else
        {
            dc.PushTransform(new RotateTransform(-90, mid.X, mid.Y));
            dc.DrawText(t, new Point(mid.X - t.Width / 2, mid.Y - t.Height - 2));
            dc.Pop();
        }
    }

    // ------------------------------------------------------------------ shared with thumbnails

    private static readonly string[] Order = { "Infill", "Casing", "Sill", "Stool", "Threshold", "Frame", "Mullions", "Leaf", "Sash", "Panels", "Glazing", "Grille", "Hardware" };

    private static (Brush fill, Pen pen) PieceStyle(string component, bool translucent)
    {
        byte a = translucent ? (byte)0x55 : (byte)0xFF;
        Color fill = component switch
        {
            "Glazing" => Color.FromArgb(translucent ? (byte)0x40 : (byte)0xC0, 0x7F, 0xB8, 0xE6),
            "Hardware" => Color.FromArgb(a, 0xD9, 0x8C, 0x2B),
            "Infill" => Color.FromArgb((byte)(a / 2), 0x80, 0x86, 0x8E),
            "Casing" or "Sill" or "Stool" or "Threshold" => Color.FromArgb(a, 0xC9, 0xC4, 0xB8),
            "Panels" => Color.FromArgb(a, 0xC2, 0x9A, 0x6C),
            "Leaf" or "Sash" => Color.FromArgb(a, 0xB0, 0x86, 0x58),
            "Grille" => Color.FromArgb(a, 0xE8, 0xE6, 0xE0),
            _ => Color.FromArgb(a, 0xE6, 0xE2, 0xD8),
        };
        Color line = component == "Glazing" ? Color.FromRgb(0x3B, 0x82, 0xC4) : component == "Hardware" ? Color.FromRgb(0x8A, 0x4B, 0x0B) : Color.FromRgb(0x18, 0x1A, 0x1D);
        return (Frozen(new SolidColorBrush(fill)), FrozenPen(line, 0.9));
    }

    /// <summary>The front elevation of a layout, every component filled, back to front.</summary>
    public static void DrawElevation(DrawingContext dc, OpeningLayout L, Func<Vec2, Point> map, double lineScale, bool translucent = false)
    {
        var pieces = L.Pieces.OrderBy(p => Array.IndexOf(Order, p.Component) is var i and >= 0 ? i : Order.Length).ToList();
        foreach (var p in pieces)
        {
            var (fill, pen) = PieceStyle(p.Component, translucent);
            if (lineScale != 1) pen = FrozenPen(((SolidColorBrush)pen.Brush).Color, pen.Thickness * lineScale);
            var g = new StreamGeometry { FillRule = FillRule.EvenOdd };
            using (var ctx = g.Open())
            {
                Figure(ctx, ElevationOutline(p), map);
                if (p.Shape == PieceShape.Ring && p.Inner != null) Figure(ctx, p.Inner, map);
            }
            g.Freeze();
            dc.DrawGeometry(fill, pen, g);
        }
    }

    /// <summary>The plan symbol: cut jambs, leaves, swings and sills.</summary>
    public static void DrawPlan(DrawingContext dc, OpeningLayout L, Func<Vec2, Point> map, double lineScale)
    {
        foreach (var (style, line, closed) in PlanLines(L))
        {
            var pen = style switch
            {
                "Cut" => FrozenPen(Color.FromRgb(0xE6, 0xE8, 0xEA), 1.8 * lineScale),
                "Swing" => FrozenPen(Color.FromRgb(0x4C, 0x9A, 0xFF), 0.9 * lineScale, dashed: false),
                "Hidden" => FrozenPen(Color.FromRgb(0xA4, 0xAA, 0xB2), 0.9 * lineScale, dashed: true),
                "Symbol" => FrozenPen(Color.FromRgb(0xFF, 0xB0, 0x3B), 1.1 * lineScale),
                _ => FrozenPen(Color.FromRgb(0xC9, 0xCC, 0xCE), 1.1 * lineScale),
            };
            dc.DrawGeometry(style == "Cut" ? Brushes.DimGray : null, pen, Poly(line, map, closed));
        }
    }

    private static IEnumerable<(string Component, List<Vec2> Line, bool Closed)> PlanLines(OpeningLayout L) =>
        L.Plan.Select(c => (c.Style.ToString(), c.Points.ToList(), c.Closed));

    /// <summary>A small picture of a layout, for the catalog.</summary>
    public static ImageSource Thumbnail(OpeningLayout L, double width, double height)
    {
        var group = new DrawingGroup();
        var lines = L.Elevation().ToList();
        if (lines.Count > 0)
        {
            double x0 = lines.Min(l => l.Line.Min(q => q.X)), x1 = lines.Max(l => l.Line.Max(q => q.X));
            double z0 = lines.Min(l => l.Line.Min(q => q.Y)), z1 = lines.Max(l => l.Line.Max(q => q.Y));
            double s = Math.Min((width - 4) / (x1 - x0), (height - 4) / (z1 - z0));
            double ox = (width - (x1 - x0) * s) / 2, oz = (height - (z1 - z0) * s) / 2;
            using var dc = group.Open();
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, width, height));
            DrawElevation(dc, L, q => new Point(ox + (q.X - x0) * s, height - oz - (q.Y - z0) * s), 0.6);
        }
        var img = new DrawingImage(group);
        img.Freeze();
        return img;
    }

    /// <summary>What a piece covers in elevation (a prism is drawn as its X by Z extent).</summary>
    public static List<Vec2> ElevationOutline(OpeningPiece p)
    {
        if (p.Shape != PieceShape.Prism) return p.Outline.ToList();
        double z0 = p.Outline.Min(q => q.Y), z1 = p.Outline.Max(q => q.Y);
        return new List<Vec2> { new(p.X0, z0), new(p.X1, z0), new(p.X1, z1), new(p.X0, z1) };
    }

    private static void Figure(StreamGeometryContext ctx, IReadOnlyList<Vec2> pts, Func<Vec2, Point> map)
    {
        if (pts.Count < 2) return;
        ctx.BeginFigure(map(pts[0]), true, true);
        ctx.PolyLineTo(pts.Skip(1).Select(map).ToList(), true, true);
    }

    private static Geometry Poly(IReadOnlyList<Vec2> pts, Func<Vec2, Point> map, bool closed)
    {
        var g = new StreamGeometry();
        if (pts.Count >= 2)
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(map(pts[0]), closed, closed);
                ctx.PolyLineTo(pts.Skip(1).Select(map).ToList(), true, true);
            }
        g.Freeze();
        return g;
    }

    private FormattedText Text(string s, double size, Brush brush) =>
        new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }

    private static Pen FrozenPen(Color c, double thickness, bool dashed = false)
    {
        var pen = new Pen(new SolidColorBrush(c), thickness) { LineJoin = PenLineJoin.Round };
        if (dashed) pen.DashStyle = new DashStyle(new double[] { 4, 3 }, 0);
        pen.Freeze();
        return pen;
    }
}
