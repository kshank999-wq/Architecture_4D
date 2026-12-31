using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Architecture4D.Core.Annotation;
using Architecture4D.Core.Editing;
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
    /// <summary>Draw every pick joined up (an outline or path being drawn), not just the rubber band from the last one.</summary>
    public bool PicksOutline { get; set; }
    public bool RubberBand { get; set; }
    public bool RubberRectangle { get; set; }

    /// <summary>Object snaps, polar steps and length rounding for picks (CORE-02).</summary>
    public Snapper Snapper { get; } = new();
    /// <summary>True while a tool is picking points: clicks and the cursor are snapped.</summary>
    public bool Snapping { get; set; }
    /// <summary>The point polar snapping measures from; null uses the last pick.</summary>
    public Vec2? SnapFrom { get; set; }
    /// <summary>Elements whose linework is not snapped to (what is being moved).</summary>
    public HashSet<Guid> SnapIgnore { get; } = new();
    /// <summary>Where the cursor snapped to, for the marker.</summary>
    public SnapResult? CurrentSnap { get; private set; }
    /// <summary>Preview of the edit in progress: the selection moved, copied or rotated.</summary>
    public List<PlanCurve> Ghost { get; } = new();
    /// <summary>A line picked as a reference (align).</summary>
    public Seg2? Highlight { get; set; }
    /// <summary>Temporary dimensions on the selection; click a value to type a new one.</summary>
    public List<TempDim> TempDims { get; } = new();
    private readonly List<Rect> _dimHits = new();

    /// <summary>An annotation being placed (a dimension following the cursor), drawn like the rubber band.</summary>
    public AnnotationGraphics? Preview { get; set; }
    /// <summary>The annotation as last drawn, for picking it.</summary>
    private AnnotationGraphics _notes = new();

    public double ModelUnits(double pixels) => pixels / _scale;

    /// <summary>Linked drawings (Link CAD), drawn under the building in their own colours.</summary>
    public Func<IEnumerable<Core.Interop.CivilPlanLine>>? Underlay { get; set; }
    /// <summary>Linked drawings' labels, at their own turn and an architectural paper height.</summary>
    public Func<IEnumerable<Core.Interop.CivilOverlay.PlanLabel>>? UnderlayLabels { get; set; }
    private readonly Dictionary<string, Brush> _underlayBrushes = new();
    private readonly Dictionary<string, Pen> _underlayPens = new();

    /// <summary>Clash marks for a level (CLASH-01): where, the issue number, how bad.</summary>
    public Func<Guid, IEnumerable<(Vec3 at, string label, Core.Clash.ClashSeverity severity)>>? ClashMarks { get; set; }

    /// <summary>Centres the view on a point, zooming in to show about <paramref name="across"/> feet.</summary>
    public void CenterOn(Vec2 at, double across = 30)
    {
        if (ActualWidth < 10) return;
        _scale = Math.Clamp(Math.Min(ActualWidth, ActualHeight) / across, 0.05, 2000);
        _origin = new Point(ActualWidth / 2 - at.X * _scale, ActualHeight / 2 + at.Y * _scale);
        InvalidateVisual();
    }

    /// <summary>Grips on the selection (wall, beam and grid ends; outline corners), shown when no tool is running.</summary>
    public List<(Guid id, Grip grip)> Grips { get; } = new();
    /// <summary>A grip was dragged (or clicked, then a point clicked) to a new place, already snapped.</summary>
    public event Action<Guid, Grip, Vec2>? GripMoved;
    /// <summary>Ctrl+click on an outline corner: remove it.</summary>
    public event Action<Guid, Grip>? GripRemoved;
    private (Guid id, Grip grip)? _grip;
    private Point _gripDown;
    private Vec2 _grabOffset;
    /// <summary>The reshaped outline a grip drag would give (set by the window), drawn while dragging.</summary>
    public Func<Guid, Grip, Vec2, IReadOnlyList<Vec2>?>? GripPreview { get; set; }

    /// <summary>Where a grip is drawn: offset grips sit a little outside their edge.</summary>
    private Point GripScreen(Grip g) =>
        g.Kind == GripKind.Offset ? ToScreen(g.At) + new Vector(g.Normal.X, -g.Normal.Y) * 16 : ToScreen(g.At);

    /// <summary>
    /// The model point a drag means. An offset grip grabbed off its edge keeps that gap unless the
    /// cursor snapped to something, so the edge does not jump when the drag starts.
    /// </summary>
    private Vec2 GripTarget(SnapResult snap) =>
        _grip is { grip.Kind: GripKind.Offset } && snap.Kind is SnapKind.None or SnapKind.Angle or SnapKind.Ortho
            ? snap.Point - _grabOffset : snap.Point;
    private bool _gripDragged;
    public bool DraggingGrip => _grip != null;

    /// <summary>Stops a grip drag without changing anything.</summary>
    public void CancelGrip()
    {
        if (_grip == null) return;
        _grip = null;
        Snapping = false; SnapFrom = null; SnapIgnore.Clear(); CurrentSnap = null;
        if (IsMouseCaptured) ReleaseMouseCapture();
        InvalidateVisual();
    }

    private bool StartGrip(Point p)
    {
        // corners and ends before edge midpoints, which can sit close to them on short edges
        foreach (var g in Grips.OrderBy(x => x.grip.Kind is GripKind.Edge or GripKind.Offset ? 1 : 0))
        {
            var s = GripScreen(g.grip);
            if (Math.Abs(s.X - p.X) > 6 || Math.Abs(s.Y - p.Y) > 6) continue;
            if (g.grip.Kind == GripKind.Corner && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                GripRemoved?.Invoke(g.id, g.grip);
                return true;
            }
            _grip = g; _gripDown = p; _gripDragged = false;
            Snapping = true; SnapIgnore.Clear(); SnapIgnore.Add(g.id);
            SnapFrom = g.grip.Kind == GripKind.Offset ? g.grip.At : g.grip.From;
            _grabOffset = ToModel(s) - g.grip.At;
            CurrentSnap = SnapAt(ToModel(p));
            CaptureMouse();
            return true;
        }
        return false;
    }

    private void DropGrip(Point p)
    {
        var g = _grip!.Value;
        var to = GripTarget(SnapAt(ToModel(p)));
        CancelGrip();
        if (to.DistanceTo(g.grip.At) > 1e-9) GripMoved?.Invoke(g.id, g.grip, to);
    }

    public event Action<Vec2, MouseButton, ModifierKeys>? ModelClick;

    /// <summary>How a drag in empty space selects: a box (left to right: wholly inside; right to left: touching) or a freehand lasso.</summary>
    public enum SelectShape { Box, Lasso }
    public SelectShape SelectMode { get; set; } = SelectShape.Box;
    /// <summary>True while no tool is running: a click selects, a drag draws a selection box or lasso.</summary>
    public bool Picking { get; set; } = true;
    /// <summary>A box or lasso was drawn: its outline in model coordinates, whether it selects what it touches, and the keys held.</summary>
    public event Action<List<Vec2>, bool, ModifierKeys>? AreaSelected;
    private Point? _selDown;
    private readonly List<Point> _selPath = new();
    private bool _selDragging;
    private static readonly Pen WindowPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xF0)), 1.2));
    private static readonly Pen CrossingPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x4C, 0xC3, 0x8A)), 1.2) { DashStyle = DashStyles.Dash });
    private static readonly Brush WindowFill = Frozen(new SolidColorBrush(Color.FromArgb(0x26, 0x4C, 0x8D, 0xF0)));
    private static readonly Brush CrossingFill = Frozen(new SolidColorBrush(Color.FromArgb(0x26, 0x4C, 0xC3, 0x8A)));
    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }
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
        // the linked site, where it is drawn, is part of the extents: lot lines frame a site plan
        if (Underlay?.Invoke() is { } site) pts.AddRange(site.Where(l => l.Points.Count > 2 || l.Closed).SelectMany(l => l.Points));
        if (pts.Count == 0) pts = new() { new Vec2(0, 0), new Vec2(40, 30) };
        double x0 = pts.Min(p => p.X), x1 = pts.Max(p => p.X), y0 = pts.Min(p => p.Y), y1 = pts.Max(p => p.Y);
        double w = Math.Max(x1 - x0, 1), h = Math.Max(y1 - y0, 1);
        _scale = Math.Min((ActualWidth - 80) / w, (ActualHeight - 80) / h);
        _origin = new Point(ActualWidth / 2 - (x0 + w / 2) * _scale, ActualHeight / 2 + (y0 + h / 2) * _scale);
        InvalidateVisual();
    }

    /// <summary>The element or grid line whose linework passes nearest the point, within a few pixels.</summary>
    public Guid? HitTest(Point screen)
    {
        if (_doc == null) return null;
        Guid? best = null;
        double bestD = 7;
        foreach (var gl in _doc.Project.Grids.Where(_ => _doc.Project.LayerShown(DrawingLayers.Grids)))
        {
            // the line, or anywhere in its bubble
            double d = Math.Min(SegmentDistance(screen, ToScreen(gl.Start), ToScreen(gl.End)), Math.Max(0, (screen - ToScreen(gl.Start)).Length - 10));
            if (d < bestD) { bestD = d; best = gl.Id; }
        }
        // annotation first: it sits on top of the elements it describes
        foreach (var l in _notes.Lines)
            for (int i = 0; i < (l.Closed ? l.Points.Count : l.Points.Count - 1); i++)
            {
                double d = SegmentDistance(screen, ToScreen(l.Points[i]), ToScreen(l.Points[(i + 1) % l.Points.Count]));
                if (d < bestD) { bestD = d; best = l.Owner; }
            }
        foreach (var t in _notes.Texts)
        {
            double d = Math.Max(0, (screen - ToScreen(TextMiddle(t))).Length - TextWidthPx(t) / 2);
            if (d < bestD) { bestD = d; best = t.Owner; }
        }
        if (best != null) return best;
        foreach (var (e, g) in _doc.All())
        {
            if (e.LevelId != _levelId || !_doc.Project.LayerShown(DrawingLayers.Of(e))) continue;
            foreach (var c in g.Plan)
            {
                if (!_doc.Project.LayerShown(DrawingLayers.Of(e, c))) continue;
                int n = c.Points.Count;
                for (int i = 0; i < (c.Closed ? n : n - 1); i++)
                {
                    double d = SegmentDistance(screen, ToScreen(c.Points[i]), ToScreen(c.Points[(i + 1) % n]));
                    if (d < bestD) { bestD = d; best = e.Id; }
                }
            }
        }
        if (best != null) return best;
        // nothing near an edge: anything whose closed outline the point is inside (the middle of a thick wall)
        var mp = ToModel(screen);
        foreach (var (e, g) in _doc.All())
        {
            if (e.LevelId != _levelId || e is Room || !_doc.Project.LayerShown(DrawingLayers.Of(e))) continue;
            foreach (var c in g.Plan)
                if (c.Closed && c.Points.Count >= 3 && Core.Editing.AreaSelection.Inside(c.Points, mp)) return e.Id;
        }
        return null;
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
        if (e.ChangedButton == MouseButton.Left)
        {
            if (_grip != null) { DropGrip(p); return; } // clicked a grip earlier, now the place
            if (!Snapping && StartGrip(p)) return;
        }
        if (_grip != null) { CancelGrip(); return; }
        if (Picking && !Snapping && e.ChangedButton == MouseButton.Left)
        {
            // a click selects when the button comes up; a drag draws a box or lasso
            _selDown = p; _selPath.Clear(); _selPath.Add(p); _selDragging = false;
            CaptureMouse();
            return;
        }
        var m = ToModel(p);
        if (Snapping && e.ChangedButton == MouseButton.Left) m = SnapAt(m).Point;
        ModelClick?.Invoke(m, e.ChangedButton, Keyboard.Modifiers);
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (_panFrom != null) { _panFrom = null; ReleaseMouseCapture(); return; }
        if (_selDown is { } down && e.ChangedButton == MouseButton.Left)
        {
            _selDown = null;
            if (IsMouseCaptured) ReleaseMouseCapture();
            var up = e.GetPosition(this);
            if (_selDragging)
            {
                List<Vec2> outline;
                bool crossing;
                if (SelectMode == SelectShape.Lasso && _selPath.Count >= 3)
                {
                    outline = _selPath.Select(ToModel).ToList();
                    crossing = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
                }
                else
                {
                    var a = ToModel(down); var b = ToModel(up);
                    outline = new() { new(a.X, a.Y), new(b.X, a.Y), new(b.X, b.Y), new(a.X, b.Y) };
                    crossing = up.X < down.X;
                }
                _selDragging = false;
                InvalidateVisual();
                AreaSelected?.Invoke(outline, crossing, Keyboard.Modifiers);
            }
            else ModelClick?.Invoke(ToModel(down), MouseButton.Left, Keyboard.Modifiers);
            return;
        }
        if (_grip != null && e.ChangedButton == MouseButton.Left)
        {
            if (_gripDragged) DropGrip(e.GetPosition(this));
            else if (IsMouseCaptured) ReleaseMouseCapture(); // a click on a grip: the next click places it
        }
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
        if (_grip != null && (p - _gripDown).Length > 3) _gripDragged = true;
        if (_selDown is { } sd)
        {
            if ((p - sd).Length > 4) _selDragging = true;
            if ((p - _selPath[^1]).Length > 3) _selPath.Add(p);
        }
        var m = ToModel(p);
        CurrentSnap = Snapping ? SnapAt(m) : null;
        ModelMouseMove?.Invoke(CurrentSnap?.Point ?? m);
        InvalidateVisual();
    }

    private SnapResult SnapAt(Vec2 m)
    {
        if (_doc == null) return SnapResult.Free(m);
        // lengths round to a step that is a few pixels long at this zoom
        double[] steps = { 1.0 / 192, 1.0 / 96, 1.0 / 48, 1.0 / 24, 1.0 / 12, 0.25, 0.5, 1, 5, 10 };
        Snapper.LengthIncrement = steps.FirstOrDefault(x => x * _scale >= 6, 10);
        Vec2? from = SnapFrom ?? (Picks.Count > 0 ? Picks[^1] : null);
        bool ortho = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        return Snapper.Snap(_doc, _levelId, m, ModelUnits(10), from, ortho, SnapIgnore);
    }

    /// <summary>The temporary dimension whose value is under the point, if any.</summary>
    public TempDim? TempDimAt(Point screen)
    {
        for (int i = 0; i < _dimHits.Count && i < TempDims.Count; i++)
            if (_dimHits[i].Contains(screen)) return TempDims[i];
        return null;
    }

    // ------------------------------------------------------------------ drawing
    private static readonly Pen ClashHighPen = FrozenPen(Color.FromRgb(0xE5, 0x48, 0x4D), 2.2);
    private static readonly Pen ClashMediumPen = FrozenPen(Color.FromRgb(0xF0, 0xA0, 0x20), 2.0);
    private static readonly Pen ClashLowPen = FrozenPen(Color.FromRgb(0xE6, 0xD0, 0x50), 1.6);
    private static readonly Brush ClashFill = Frozen(new SolidColorBrush(Color.FromArgb(0x60, 0xE5, 0x48, 0x4D)));
    private static readonly Brush Back = Frozen(new SolidColorBrush(Color.FromRgb(0x20, 0x24, 0x2B)));
    private static readonly Pen CutPen = FrozenPen(Color.FromRgb(0xE6, 0xE8, 0xEA), 1.8);
    private static readonly Pen ProjPen = FrozenPen(Color.FromRgb(0x9A, 0xA7, 0xB6), 1.0);
    private static readonly Pen SymbolPen = FrozenPen(Color.FromRgb(0xC9, 0x8E, 0x52), 1.0);
    private static readonly Pen SwingPen = FrozenPen(Color.FromRgb(0x7F, 0xC4, 0xFF), 0.8, dashed: true);
    private static readonly Pen HiddenPen = FrozenPen(Color.FromRgb(0x76, 0x7D, 0x87), 0.8, dashed: true);
    private static readonly Pen SelectPen = FrozenPen(Color.FromRgb(0x4C, 0x9A, 0xFF), 2.6);
    private static readonly Pen GridPen = FrozenPen(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF), 0.5);
    private static readonly Pen RubberPen = FrozenPen(Color.FromRgb(0xF5, 0xB8, 0x40), 1.2, dashed: true);
    private static readonly Pen GripPen = FrozenPen(Color.FromRgb(0x1A, 0x5A, 0xC8), 1.2);
    private static readonly Brush GripFill = Frozen(new SolidColorBrush(Color.FromRgb(0x7F, 0xC4, 0xFF)));
    private static readonly Pen SnapPen = FrozenPen(Color.FromRgb(0x5A, 0xF0, 0x8C), 1.6);
    private static readonly Pen GuidePen = FrozenPen(Color.FromArgb(0x90, 0x5A, 0xF0, 0x8C), 0.8, dashed: true);
    private static readonly Pen HighlightPen = FrozenPen(Color.FromRgb(0xF5, 0x8C, 0x40), 3.0);
    private static readonly Pen DimPen = FrozenPen(Color.FromRgb(0x4C, 0xC9, 0xF0), 1.0);
    private static readonly Brush DimText = Frozen(new SolidColorBrush(Color.FromRgb(0xE6, 0xF6, 0xFF)));
    private static readonly Brush DimBack = Frozen(new SolidColorBrush(Color.FromArgb(0xD0, 0x1A, 0x2A, 0x36)));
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
            bool gsel = Selection.Contains(gl.Id);
            dc.DrawLine(gsel ? SelectPen : HiddenPen, ToScreen(gl.Start), ToScreen(gl.End));
            var s = ToScreen(gl.Start);
            dc.DrawEllipse(null, gsel ? SelectPen : ProjPen, s, 10, 10);
            Label(dc, gl.Name, s, center: true);
        }

        // the project center, drawn as Civil Survey 4D draws it: an orange ring and cross, labelled with its name,
        // survey coordinates, elevation and project north, and an arrow to true north (this plan is drawn to project north)
        if (_doc.Project.Location.Center is { } pc && _doc.Project.Location.CenterSurvey is { } pcs)
        {
            var at = ToScreen(pc);
            const double r = 9;
            var orange = new SolidColorBrush(Color.FromRgb(0xE8, 0x9A, 0x3C));
            var pen = new Pen(orange, 1.4);
            dc.DrawEllipse(null, pen, at, r, r);
            dc.DrawLine(pen, new Point(at.X - r - 6, at.Y), new Point(at.X + r + 6, at.Y));
            dc.DrawLine(pen, new Point(at.X, at.Y - r - 6), new Point(at.X, at.Y + r + 6));
            double pn = Coordinates.ProjectNorth(_doc.Project.Location) * Math.PI / 180;
            var tn = new Vector(-Math.Sin(pn), -Math.Cos(pn));   // true north on screen: up, turned back by project north
            var tip = at + tn * (r + 22);
            dc.DrawLine(pen, at + tn * r, tip);
            var side = new Vector(-tn.Y, tn.X);
            dc.DrawLine(pen, tip, tip - tn * 6 + side * 3.5);
            dc.DrawLine(pen, tip, tip - tn * 6 - side * 3.5);
            var loc = _doc.Project.Location;
            var lines = new[]
            {
                loc.CenterName.ToUpperInvariant(), $"E {Coordinates.F4(pcs.X)}", $"N {Coordinates.F4(pcs.Y)}", $"EL {Coordinates.F4(pcs.Z)}",
                $"PROJECT NORTH {Coordinates.Bearing(Coordinates.ProjectNorth(loc)).ToUpperInvariant()}",
            };
            var mono = new Typeface("Consolas");
            for (int k = 0; k < lines.Length; k++)
            {
                var ft = new FormattedText(lines[k], CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, mono, 10.5, orange, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                dc.DrawText(ft, new Point(at.X + r + 8, at.Y + 4 + k * 12.5));
            }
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

        if (Underlay?.Invoke() is { } under)
            foreach (var l in under)
            {
                if (!_underlayPens.TryGetValue(l.Color, out var up))
                {
                    var c = (Color)ColorConverter.ConvertFromString(l.Color.Length == 7 || l.Color.Length == 9 ? l.Color : "#8FBF63");
                    _underlayPens[l.Color] = up = FrozenPen(Color.FromArgb(0xB0, c.R, c.G, c.B), 1.0);
                }
                dc.DrawGeometry(null, up, Poly(l.Points, l.Closed));
            }
        if (UnderlayLabels?.Invoke() is { } labels)
            foreach (var t in labels)
            {
                double px = t.Height * _scale;
                if (px < 4) continue; // too small to read at this zoom
                if (!_underlayBrushes.TryGetValue(t.Color, out var tb))
                {
                    var c = (Color)ColorConverter.ConvertFromString(t.Color.Length == 7 || t.Color.Length == 9 ? t.Color : "#A8B4C0");
                    _underlayBrushes[t.Color] = tb = Frozen(new SolidColorBrush(Color.FromArgb(0xD0, c.R, c.G, c.B)));
                }
                var ft = new FormattedText(t.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, px, tb,
                                           VisualTreeHelper.GetDpi(this).PixelsPerDip);
                var at = ToScreen(t.At);
                dc.PushTransform(new RotateTransform(-t.Rotation, at.X, at.Y));
                dc.DrawText(ft, new Point(at.X, at.Y - ft.Height));
                dc.Pop();
            }

        // through the layers: what is on, and the structure above when S-FRAM-ABV is on
        var shown = DrawingLayers.PlanLines(_doc, _levelId).ToList();
        foreach (var (e, g) in _doc.All())
        {
            if (e.LevelId != _levelId || e is not Room room || room.Boundary.Count < 3 || !_doc.Project.LayerShown(DrawingLayers.Of(e))) continue;
            dc.DrawGeometry(RoomFill, Selection.Contains(e.Id) ? SelectPen : null, Poly(room.Boundary, true));
            Label(dc, $"{room.Name}\n{room.Mark}  {g.Quantities.GetValueOrDefault("Area"):0} SF", ToScreen(Polygon.Centroid(room.Boundary)), center: true);
        }
        foreach (var line in shown)
        {
            var e = line.Element; var c = line.Curve;
            if (e is Room) continue;
            bool sel = !line.Above && Selection.Contains(e.Id);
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
        }
        foreach (var (e, g) in _doc.All())
        {
            if (e.LevelId != _levelId || !_doc.Project.LayerShown(DrawingLayers.Of(e))) continue;
            if (!string.IsNullOrEmpty(e.Mark) && e is FamilyInstance && g.Plan.Count > 0)
            {
                var pts = g.Plan.SelectMany(c => c.Points).ToList();
                Label(dc, e.Mark!, ToScreen(new Vec2(pts.Average(p => p.X), pts.Average(p => p.Y))) + new Vector(0, -14), center: true);
            }
        }

        _notes = Annotator.Draw(_doc.Project, _levelId, Annotator.PlanFeetPerInch);
        DrawNotes(dc, _notes, false);
        DrawNotes(dc, Core.Views.ViewMarks.Draw(_doc.Project, Annotator.PlanFeetPerInch), false);
        if (Preview != null) DrawNotes(dc, Preview, true);

        if (ClashMarks?.Invoke(_levelId) is { } marks)
            foreach (var (at, label, severity) in marks)
            {
                var s = ToScreen(at.XY);
                var pen = severity switch { Core.Clash.ClashSeverity.High => ClashHighPen, Core.Clash.ClashSeverity.Medium => ClashMediumPen, _ => ClashLowPen };
                dc.DrawEllipse(ClashFill, pen, s, 9, 9);
                Label(dc, label, s, center: true);
            }

        foreach (var c in Ghost) dc.DrawGeometry(null, RubberPen, Poly(c.Points, c.Closed));
        if (Highlight is { } hl) dc.DrawLine(HighlightPen, ToScreen(hl.A), ToScreen(hl.B));
        if (_grip == null) DrawTempDims(dc);
        if (_grip is { } gp && CurrentSnap is { } gs0 && GripPreview?.Invoke(gp.id, gp.grip, GripTarget(gs0)) is { Count: >= 3 } shape)
        {
            dc.DrawGeometry(null, RubberPen, Poly(shape, true));
            if (gp.grip.Kind == GripKind.Offset)
            {
                double off = (GripTarget(gs0) - gp.grip.At).Dot(gp.grip.Normal);
                Label(dc, (off < 0 ? "−" : "+") + Length.Format(Math.Abs(off), _doc.Project.Units), ToScreen(GripTarget(gs0)) + new Vector(12, -16));
            }
        }
        else if (_grip is { } gr && CurrentSnap is { } gs)
        {
            foreach (var from in new[] { (Vec2?)gr.grip.From, gr.grip.To })
            {
                if (from is not { } f) continue;
                dc.DrawLine(RubberPen, ToScreen(f), ToScreen(gs.Point));
                Label(dc, Length.Format(f.DistanceTo(gs.Point), _doc.Project.Units),
                      new Point((ToScreen(f).X + ToScreen(gs.Point).X) / 2, (ToScreen(f).Y + ToScreen(gs.Point).Y) / 2 - 16), center: true);
            }
        }
        foreach (var g in Grips)
        {
            bool dragging = _grip is { } dg && dg.id == g.id && dg.grip == g.grip && CurrentSnap != null;
            if (g.grip.Kind == GripKind.Offset)
            {
                if (dragging) continue;
                // a small arrow pointing out of the edge: drag it to slide the whole edge
                var at = GripScreen(g.grip);
                var v = new Vector(g.grip.Normal.X, -g.grip.Normal.Y);
                var w = new Vector(-v.Y, v.X);
                var arrow = new StreamGeometry();
                using (var x = arrow.Open())
                {
                    x.BeginFigure(at + v * 5, true, true);
                    x.LineTo(at - v * 3 + w * 5, true, false);
                    x.LineTo(at - v * 3 - w * 5, true, false);
                }
                arrow.Freeze();
                dc.DrawGeometry(GripFill, GripPen, arrow);
                continue;
            }
            var c = ToScreen(dragging ? GripTarget(CurrentSnap!) : g.grip.At);
            if (g.grip.Kind == GripKind.Edge)
            {
                // a small hollow diamond: drag it to add a corner
                var dia = new StreamGeometry();
                using (var x = dia.Open())
                {
                    x.BeginFigure(new Point(c.X, c.Y - 4), true, true);
                    x.LineTo(new Point(c.X + 4, c.Y), true, false);
                    x.LineTo(new Point(c.X, c.Y + 4), true, false);
                    x.LineTo(new Point(c.X - 4, c.Y), true, false);
                }
                dia.Freeze();
                dc.DrawGeometry(dragging ? GripFill : Back, GripPen, dia);
            }
            else dc.DrawRectangle(GripFill, GripPen, new Rect(c.X - 4, c.Y - 4, 8, 8));
        }
        if (CurrentSnap is { Kind: not SnapKind.None } snap) DrawSnap(dc, snap);
        if (_selDown is { } selFrom && _selDragging)
        {
            if (SelectMode == SelectShape.Lasso && _selPath.Count > 1)
            {
                bool crossingLasso = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
                var geo = new StreamGeometry();
                using (var ctx = geo.Open())
                {
                    ctx.BeginFigure(_selPath[0], true, true);
                    ctx.PolyLineTo(_selPath.Skip(1).Append(_mouse).ToList(), true, false);
                }
                geo.Freeze();
                dc.DrawGeometry(crossingLasso ? CrossingFill : WindowFill, crossingLasso ? CrossingPen : WindowPen, geo);
            }
            else
            {
                bool crossingBox = _mouse.X < selFrom.X;
                dc.DrawRectangle(crossingBox ? CrossingFill : WindowFill, crossingBox ? CrossingPen : WindowPen, new Rect(selFrom, _mouse));
            }
        }
        var cursor = CurrentSnap is { } cs ? ToScreen(cs.Point) : _mouse;

        if (PicksOutline && Picks.Count > 1)
            for (int i = 0; i + 1 < Picks.Count; i++) dc.DrawLine(RubberPen, ToScreen(Picks[i]), ToScreen(Picks[i + 1]));
        if (RubberBand && Picks.Count > 0)
        {
            var a = ToScreen(Picks[^1]);
            if (RubberRectangle)
                dc.DrawRectangle(null, RubberPen, new Rect(a, cursor));
            else
            {
                dc.DrawLine(RubberPen, a, cursor);
                var m = ToModel(cursor);
                double len = Picks[^1].DistanceTo(m);
                double ang = Math.Atan2(m.Y - Picks[^1].Y, m.X - Picks[^1].X) * 180 / Math.PI;
                Label(dc, $"{Length.Format(len, _doc.Project.Units)}  {(ang + 360) % 360:0.#}°", new Point((a.X + cursor.X) / 2, (a.Y + cursor.Y) / 2 - 16), center: true);
            }
        }
    }

    private void DrawSnap(DrawingContext dc, SnapResult snap)
    {
        var c = ToScreen(snap.Point);
        const double r = 5;
        switch (snap.Kind)
        {
            case SnapKind.Endpoint: dc.DrawRectangle(null, SnapPen, new Rect(c.X - r, c.Y - r, 2 * r, 2 * r)); break;
            case SnapKind.Intersection:
                dc.DrawLine(SnapPen, new Point(c.X - r, c.Y - r), new Point(c.X + r, c.Y + r));
                dc.DrawLine(SnapPen, new Point(c.X - r, c.Y + r), new Point(c.X + r, c.Y - r));
                break;
            case SnapKind.Midpoint:
                dc.DrawGeometry(null, SnapPen, Tri(c, r));
                break;
            case SnapKind.Perpendicular:
                dc.DrawLine(SnapPen, new Point(c.X - r, c.Y + r), new Point(c.X + r, c.Y + r));
                dc.DrawLine(SnapPen, new Point(c.X, c.Y + r), new Point(c.X, c.Y - r));
                break;
            case SnapKind.Nearest:
                dc.DrawLine(SnapPen, new Point(c.X - r, c.Y - r), new Point(c.X + r, c.Y - r));
                dc.DrawLine(SnapPen, new Point(c.X + r, c.Y - r), new Point(c.X - r, c.Y + r));
                dc.DrawLine(SnapPen, new Point(c.X - r, c.Y + r), new Point(c.X + r, c.Y + r));
                break;
            case SnapKind.Angle: case SnapKind.Ortho:
                if ((SnapFrom ?? (Picks.Count > 0 ? Picks[^1] : null)) is { } f)
                {
                    var dir = (snap.Point - f).Normalized();
                    dc.DrawLine(GuidePen, ToScreen(f), ToScreen(snap.Point + dir * ModelUnits(2000)));
                }
                break;
        }
        if (snap.Label.Length > 0) Label(dc, snap.Label, new Point(c.X + 9, c.Y + 6));
    }

    private static StreamGeometry Tri(Point c, double r)
    {
        var g = new StreamGeometry();
        using (var x = g.Open())
        {
            x.BeginFigure(new Point(c.X, c.Y - r), false, true);
            x.LineTo(new Point(c.X + r, c.Y + r * 0.8), true, false);
            x.LineTo(new Point(c.X - r, c.Y + r * 0.8), true, false);
        }
        g.Freeze();
        return g;
    }

    private void DrawTempDims(DrawingContext dc)
    {
        _dimHits.Clear();
        if (_doc == null) return;
        foreach (var d in TempDims)
        {
            Point a = ToScreen(d.A), b = ToScreen(d.B);
            var v = b - a;
            if (v.Length < 1) { _dimHits.Add(Rect.Empty); continue; }
            v.Normalize();
            var n = new Vector(-v.Y, v.X) * 4;
            dc.DrawLine(DimPen, a, b);
            dc.DrawLine(DimPen, a - n, a + n);
            dc.DrawLine(DimPen, b - n, b + n);
            var ft = new FormattedText(Length.Format(d.Value, _doc.Project.Units), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                                       Face, 11, DimText, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            var mid = new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2) + n * 3.5;
            var box = new Rect(mid.X - ft.Width / 2 - 3, mid.Y - ft.Height / 2 - 1, ft.Width + 6, ft.Height + 2);
            dc.DrawRoundedRectangle(DimBack, DimPen, box, 3, 3);
            dc.DrawText(ft, new Point(box.X + 3, box.Y + 1));
            _dimHits.Add(box);
        }
    }

    private static readonly Pen NotePen = FrozenPen(Color.FromRgb(0x8F, 0xD6, 0xC0), 1.0);
    private static readonly Brush NoteBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xC8, 0xF0, 0xE4)));

    /// <summary>Hand-placed dimensions, notes and tags, drawn at the plan scale so they grow as you zoom in.</summary>
    private void DrawNotes(DrawingContext dc, AnnotationGraphics g, bool preview)
    {
        foreach (var l in g.Lines)
        {
            if (l.Points.Count < 2) continue;
            bool sel = Selection.Contains(l.Owner);
            var pen = preview ? RubberPen : sel ? SelectPen : NotePen;
            dc.DrawGeometry(l.Filled ? pen.Brush : null, pen, Poly(l.Points, l.Closed));
        }
        double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        foreach (var t in g.Texts)
        {
            double px = t.Height * _scale;
            if (px < 3 || string.IsNullOrEmpty(t.Text)) continue;
            bool sel = Selection.Contains(t.Owner);
            var ft = new FormattedText(t.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, px,
                                       preview ? RubberPen.Brush : sel ? SelectPen.Brush : NoteBrush, dip);
            var at = ToScreen(t.At);
            double dx = t.Align switch { Core.Sheets.TextAlign.Center => -ft.Width / 2, Core.Sheets.TextAlign.Right => -ft.Width, _ => 0 };
            bool turned = Math.Abs(t.Angle) > 1e-9;
            if (turned) dc.PushTransform(new RotateTransform(-t.Angle, at.X, at.Y));
            dc.DrawText(ft, new Point(at.X + dx, at.Y - ft.Baseline));
            if (turned) dc.Pop();
        }
    }

    /// <summary>The middle of a piece of annotation text, in the model.</summary>
    private static Vec2 TextMiddle(AnnoText t)
    {
        double a = t.Angle * Math.PI / 180;
        var u = new Vec2(Math.Cos(a), Math.Sin(a));
        double w = Core.Sheets.SheetRenderer.TextWidth(t.Text, t.Size) / t.Size * 72 * t.Height;
        double along = t.Align switch { Core.Sheets.TextAlign.Center => 0, Core.Sheets.TextAlign.Right => -w / 2, _ => w / 2 };
        return t.At + u * along + u.Perp * (t.Height * 0.35);
    }

    private double TextWidthPx(AnnoText t) => Core.Sheets.SheetRenderer.TextWidth(t.Text, t.Size) / t.Size * 72 * t.Height * _scale;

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
