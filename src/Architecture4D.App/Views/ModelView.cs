using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Interop;
using Architecture4D.Core.Model;
using Material = Architecture4D.Core.Model.Material;

namespace Architecture4D.App.Views;

/// <summary>
/// The shaded 3D model in a WPF <see cref="Viewport3D"/>: one visual per element, coloured from the
/// project's materials, with linked Civil Survey 4D terrain and scan points. Left drag orbits,
/// middle drag pans, the wheel zooms. Clicking an element selects it.
///
/// This is the interactive preview. Photoreal images go through the render bridge
/// (Core/Render); Civil Survey 4D's Direct3D renderers are the path for large scan data.
/// </summary>
public sealed class ModelView : Border
{
    private readonly Viewport3D _vp = new();
    private readonly ModelVisual3D _scene = new();
    private readonly PerspectiveCamera _cam = new() { FieldOfView = 50, NearPlaneDistance = 0.2, FarPlaneDistance = 20000 };
    private readonly Dictionary<Visual3D, Guid> _ids = new();
    private Point3D _target = new(20, 14, 5);
    private double _yaw = -55, _pitch = 28, _dist = 90;
    private Point? _drag;
    private MouseButton _dragButton;
    private Document? _doc;
    private IReadOnlyList<Vec3>? _cloudShown;
    private IReadOnlyList<(CivilLink link, CivilData data)>? _civilShown;
    private readonly Dictionary<Guid, ModelVisual3D> _visuals = new();
    private readonly Dictionary<Guid, (Model3D plain, Model3D lit)> _looks = new();
    private readonly HashSet<Guid> _highlighted = new();
    // clicking the same spot again steps to what is behind
    private Point _lastClick = new(-99, -99);
    private List<Guid> _lastHits = new();
    private int _hitIndex;
    private readonly ComboBox _cutBox = new() { Width = 170, Margin = new Thickness(0, 0, 6, 0), ToolTip = "Cut the model 4' above a level's floor, like a plan, to see inside; everything above it is left out" };
    private readonly CheckBox _xray = new() { Content = "X-ray", Margin = new Thickness(4, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Walls and roofs see-through, so what is inside shows" };
    private readonly CheckBox _walk = new() { Content = "Walk", Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Walk through at eye height: W A S D or the arrow keys to move, drag to look, the wheel for speed, Page Up/Down for the next level" };
    private readonly TextBlock _hint = new() { Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Opacity = 0.75 };
    private bool _filling;

    /// <summary>The cut height (model feet) or null for the whole building.</summary>
    public double? CutZ { get; private set; }
    public bool XRay => _xray.IsChecked == true;
    public bool Walking => _walk.IsChecked == true;
    private double _walkSpeed = 1.5;

    /// <summary>Only elements this passes are shown (for build-sequence videos); null shows all.</summary>
    public Func<Element, bool>? Filter { get; set; }
    private StackPanel? _bar;
    /// <summary>The Cut / X-ray / Walk bar over the view (off for video frames).</summary>
    public bool ShowToolbar { get => _bar?.Visibility == Visibility.Visible; set { if (_bar != null) _bar.Visibility = value ? Visibility.Visible : Visibility.Collapsed; } }

    public event Action<Guid?>? Picked;
    /// <summary>Double-click on an element.</summary>
    public event Action<Guid>? Opened;

    /// <summary>Where the camera is and where it looks, for walkthrough keyframes.</summary>
    public (Vec3 eye, Vec3 target) Camera =>
        (new Vec3(_cam.Position.X, _cam.Position.Y, _cam.Position.Z), new Vec3(_cam.Position.X + _cam.LookDirection.X, _cam.Position.Y + _cam.LookDirection.Y, _cam.Position.Z + _cam.LookDirection.Z));

    /// <summary>The view as it is now, rendered to a picture of a size (for video frames).</summary>
    public System.Windows.Media.Imaging.BitmapSource Snapshot(int width, int height)
    {
        Width = width; Height = height;
        Measure(new Size(width, height));
        Arrange(new Rect(0, 0, width, height));
        UpdateLayout();
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(this);
        bmp.Freeze();
        return bmp;
    }

    public void SetCamera(Vec3 eye, Vec3 target)
    {
        var d = target - eye;
        _dist = Math.Max(0.5, d.Length);
        _target = new Point3D(target.X, target.Y, target.Z);
        _yaw = Math.Atan2(-d.Y, -d.X) * 180 / Math.PI;
        _pitch = Math.Asin(Math.Clamp(-d.Z / _dist, -1, 1)) * 180 / Math.PI;
        UpdateCamera();
    }

    public ModelView()
    {
        Background = new SolidColorBrush(Color.FromRgb(0x20, 0x24, 0x2B));
        _vp.Camera = _cam;
        _vp.Children.Add(new ModelVisual3D
        {
            Content = new Model3DGroup
            {
                Children =
                {
                    new AmbientLight(Color.FromRgb(0x60, 0x60, 0x66)),
                    new DirectionalLight(Color.FromRgb(0xE8, 0xE4, 0xDA), new Vector3D(-0.45, 0.35, -0.82)),
                    new DirectionalLight(Color.FromRgb(0x50, 0x58, 0x66), new Vector3D(0.6, -0.5, -0.3)),
                },
            },
        });
        _vp.Children.Add(_scene);
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 6, 8, 0), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left };
        _bar = bar;
        bar.Children.Add(new TextBlock { Text = "Cut ", VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.Gainsboro });
        bar.Children.Add(_cutBox);
        bar.Children.Add(_xray);
        bar.Children.Add(_walk);
        bar.Children.Add(_hint);
        foreach (var cb in new[] { _xray, _walk }) cb.Foreground = Brushes.Gainsboro;
        _hint.Foreground = Brushes.Gainsboro;
        _cutBox.SelectionChanged += (_, _) =>
        {
            if (_filling) return;
            CutZ = _cutBox.SelectedItem is ComboBoxItem { Tag: double z } ? z : null;
            Rebuild();
        };
        _xray.Click += (_, _) => Rebuild();
        _walk.Click += (_, _) => { if (Walking) StartWalk(); else _hint.Text = ""; Focus(); };
        var grid = new Grid();
        grid.Children.Add(_vp);
        grid.Children.Add(bar);
        Child = grid;
        Focusable = true;
        UpdateCamera();
    }

    private void FillCuts()
    {
        if (_doc == null) return;
        _filling = true;
        var keep = CutZ;
        _cutBox.Items.Clear();
        _cutBox.Items.Add(new ComboBoxItem { Content = "Whole building", Tag = null });
        foreach (var l in _doc.Project.Levels.OrderBy(l => l.Elevation))
            _cutBox.Items.Add(new ComboBoxItem { Content = $"{l.Name} (4' above floor)", Tag = l.Elevation + 4.0 });
        _cutBox.SelectedItem = _cutBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Tag is double z && keep is { } k && Math.Abs(z - k) < 1e-6) ?? _cutBox.Items[0];
        CutZ = (_cutBox.SelectedItem as ComboBoxItem)?.Tag as double?;
        _filling = false;
    }

    /// <summary>Cuts the model above a level (its floor plus 4'), or the whole building with null.</summary>
    public void Cut(Guid? levelId)
    {
        if (_doc == null) return;
        CutZ = levelId is { } id && _doc.Project.Level(id) is { } l ? l.Elevation + 4.0 : null;
        FillCuts();
        Rebuild();
    }

    private void Rebuild() { if (_doc != null) Show(_doc, _cloudShown, _civilShown); }

    /// <summary>Shows these elements selected: tinted orange, the rest as they are.</summary>
    public void Highlight(IEnumerable<Guid> ids)
    {
        var now = ids.ToHashSet();
        foreach (var id in _highlighted.Concat(now).ToList())
            if (_visuals.TryGetValue(id, out var v) && _looks.TryGetValue(id, out var look))
                v.Content = now.Contains(id) ? look.lit : look.plain;
        _highlighted.Clear();
        _highlighted.UnionWith(now);
    }

    public void Show(Document? doc, IReadOnlyList<Vec3>? cloud = null, IReadOnlyList<(CivilLink link, CivilData data)>? civil = null)
    {
        _scene.Children.Clear();
        _ids.Clear();
        _visuals.Clear();
        _looks.Clear();
        bool newDoc = !ReferenceEquals(doc, _doc);
        _doc = doc; _cloudShown = cloud; _civilShown = civil;
        if (doc == null) return;
        if (newDoc || _cutBox.Items.Count != doc.Project.Levels.Count + 1) FillCuts();
        var p = doc.Project;
        var see = new List<ModelVisual3D>();   // see-through ones go last, so what is behind them is drawn first
        foreach (var (e, g) in doc.All())
        {
            if (e is Room) continue; // rooms are spaces, not solids
            if (Filter != null && !Filter(e)) continue;
            if (!p.LayerShown(Architecture4D.Core.Model.DrawingLayers.Of(e))) continue; // its layer is off
            if (CutZ is { } cz && g.Bounds() is { IsEmpty: false } eb && eb.Min.Z > cz) continue; // above the cut
            bool xr = XRay && e.Category is Category.Walls or Category.Roofs or Category.Storefronts;
            var plain = new Model3DGroup();
            var lit = new Model3DGroup();
            bool transparent = xr;
            // a plant or rock whose photoscanned model has been downloaded shows as that model
            if (e is Architecture4D.Core.Landscape.Plant plant && Scanned(plant, g) is { } scanned)
            {
                plain.Children.Add(scanned);
                lit.Children.Add(ToModel(BoundsBox(g), new Material { Name = "Selected", Color = "#FF9A3C", Opacity = 0.35 }));
            }
            else
            foreach (var (matName, mesh0) in g.Meshes)
            {
                if (mesh0.IsEmpty) continue;
                var mesh = CutZ is { } z && mesh0.Bounds().Max.Z > z ? mesh0.ClippedBelow(z) : mesh0;
                if (mesh.IsEmpty) continue;
                var mat = p.Material(matName);
                if (xr) mat = new Material { Name = matName, Color = mat?.Color ?? "#BFBFBF", Opacity = 0.22 };
                if (mat != null && (mat.Opacity < 1 || mat.Transmission > 0.2)) transparent = true;
                plain.Children.Add(ToModel(mesh, mat));
                lit.Children.Add(ToModel(mesh, new Material { Name = "Selected", Color = "#FF9A3C", Opacity = Math.Max(0.55, mat?.Opacity ?? 1) }));
            }
            if (plain.Children.Count == 0) continue;
            plain.Freeze(); lit.Freeze();
            var v = new ModelVisual3D { Content = _highlighted.Contains(e.Id) ? lit : plain };
            if (transparent) see.Add(v); else _scene.Children.Add(v);
            _ids[v] = e.Id;
            _visuals[e.Id] = v;
            _looks[e.Id] = (plain, lit);
        }
        foreach (var v in see) _scene.Children.Add(v);
        if (civil != null)
            foreach (var (link, data) in civil)
            {
                if (!link.Visible) continue;
                foreach (var s in data.Surfaces)
                {
                    if (s.Tin == null) continue;
                    var mesh = s.Tin.ToMesh(v => p.Location.FromSurvey(v) + link.AdditionalOffset);
                    _scene.Children.Add(new ModelVisual3D { Content = ToModel(mesh, new Material { Name = "Terrain", Color = "#7E9B5B", Opacity = 0.85 }) });
                }
                // pipes, structures and walls from the drawing, in its colours
                foreach (var (name, solid, color) in data.Solids)
                {
                    if (solid.IsEmpty) continue;
                    var m = new Mesh();
                    foreach (var q in solid.Positions) m.Positions.Add(p.Location.FromSurvey(q) + link.AdditionalOffset);
                    m.Indices.AddRange(solid.Indices);
                    _scene.Children.Add(new ModelVisual3D { Content = ToModel(m, new Material { Name = name, Color = color.StartsWith('#') ? color : "#3A8FD0" }) });
                }
            }
        if (cloud is { Count: > 0 }) _scene.Children.Add(new ModelVisual3D { Content = Points(cloud) });
        _hint.Text = CutZ != null ? "cut through the storey" : Walking ? WalkHint : "click selects · click again for what is behind · double-click to fly to it";
    }

    public void ZoomExtents(Document? doc)
    {
        if (doc == null) return;
        var b = Box3.Empty;
        foreach (var (_, g) in doc.All()) { var gb = g.Bounds(); if (!gb.IsEmpty) b = b.Union(gb); }
        if (b.IsEmpty) return;
        var c = b.Center;
        _target = new Point3D(c.X, c.Y, c.Z);
        _dist = Math.Max(b.Size.Length * 1.1, 10);
        UpdateCamera();
    }

    private static readonly Dictionary<string, ImageBrush> Textures = new();

    /// <summary>A plant's photoscanned model (one of the file's variants, by its seed), sized to it and stood where its stand-in stands.</summary>
    private static Model3DGroup? Scanned(Architecture4D.Core.Landscape.Plant plant, ElementGeometry g)
    {
        var sp = Architecture4D.Core.Landscape.PlantLibrary.Find(plant.Species);
        if (sp?.Model == null || Architecture4D.Core.Render.PlantModels.Variants(sp.Model) is not { Count: > 0 } variants) return null;
        var parts = variants[Math.Abs(plant.Seed) % variants.Count];
        var b = Box3.Empty;
        foreach (var p in parts) b = b.Union(p.Mesh.Bounds());
        if (b.IsEmpty || b.Size.Z < 1e-6) return null;
        double k = plant.Height / b.Size.Z;
        double wide = Math.Max(b.Size.X, b.Size.Y) * k;
        if (wide > plant.Spread * 1.6 && wide > 1e-6) k *= plant.Spread * 1.6 / wide;
        var stand = g.Bounds();
        double z0 = stand.IsEmpty ? 0 : stand.Min.Z;
        var m = Mat4.Translation(new Vec3(plant.Location.X, plant.Location.Y, z0)) * Mat4.RotationZ(plant.Rotation * Math.PI / 180) * Mat4.Scale(k, k, k);
        var group = new Model3DGroup();
        foreach (var part in parts)
        {
            var mg = new MeshGeometry3D();
            foreach (var q in part.Mesh.Positions) { var w = m.TransformPoint(q); mg.Positions.Add(new Point3D(w.X, w.Y, w.Z)); }
            foreach (var n in part.Mesh.Normals) { var w = m.TransformDirection(n).Normalized(); mg.Normals.Add(new Vector3D(w.X, w.Y, w.Z)); }
            foreach (var uv in part.Mesh.Uvs) mg.TextureCoordinates.Add(new Point(uv.X, uv.Y));
            foreach (int i in part.Mesh.Indices) mg.TriangleIndices.Add(i);
            mg.Freeze();
            Brush brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(part.Color));
            if (part.Texture != null && File.Exists(part.Texture))
            {
                lock (Textures)
                    if (!Textures.TryGetValue(part.Texture, out var ib))
                    {
                        var bmp = new System.Windows.Media.Imaging.BitmapImage();
                        bmp.BeginInit(); bmp.UriSource = new Uri(part.Texture); bmp.DecodePixelWidth = 512; bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; bmp.EndInit(); bmp.Freeze();
                        ib = new ImageBrush(bmp) { ViewportUnits = BrushMappingMode.Absolute, TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 1, 1) };
                        ib.Freeze();
                        Textures[part.Texture] = ib;
                        brush = ib;
                    }
                    else brush = ib;
            }
            var mat = new DiffuseMaterial(brush);
            mat.Freeze();
            var model = new GeometryModel3D(mg, mat) { BackMaterial = mat };
            model.Freeze();
            group.Children.Add(model);
        }
        group.Freeze();
        return group;
    }

    private static Mesh BoundsBox(ElementGeometry g)
    {
        var m = new Mesh();
        var b = g.Bounds();
        if (!b.IsEmpty) new MeshBuilder(m).AddBox(b.Min, b.Max);
        return m;
    }

    private static GeometryModel3D ToModel(Mesh m, Material? mat)
    {
        var g = new MeshGeometry3D();
        foreach (var v in m.Positions) g.Positions.Add(new Point3D(v.X, v.Y, v.Z));
        foreach (var n in m.Normals) g.Normals.Add(new Vector3D(n.X, n.Y, n.Z));
        foreach (int i in m.Indices) g.TriangleIndices.Add(i);
        g.Freeze();
        var c = (Color)ColorConverter.ConvertFromString(mat?.Color ?? "#BFBFBF");
        double opacity = mat == null ? 1 : Math.Min(mat.Opacity, 1 - mat.Transmission * 0.75);
        c.A = (byte)Math.Clamp(opacity * 255, 40, 255);
        var group = new MaterialGroup();
        group.Children.Add(new DiffuseMaterial(new SolidColorBrush(c)));
        if (mat is { Emissive: > 0 }) group.Children.Add(new EmissiveMaterial(new SolidColorBrush(Color.FromRgb(0xFF, 0xE8, 0xB0))));
        if (mat is { Roughness: < 0.4 }) group.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromArgb(0x60, 0xFF, 0xFF, 0xFF)), 40));
        group.Freeze();
        var model = new GeometryModel3D(g, group);
        if (c.A < 255) model.BackMaterial = group;
        model.Freeze();
        return model;
    }

    /// <summary>Scan points as tiny quads (WPF 3D has no point primitive), thinned to at most 60,000.</summary>
    private static GeometryModel3D Points(IReadOnlyList<Vec3> cloud)
    {
        var g = new MeshGeometry3D();
        int step = Math.Max(1, cloud.Count / 60000);
        const double h = 0.03;
        for (int i = 0; i < cloud.Count; i += step)
        {
            var q = cloud[i];
            int b = g.Positions.Count;
            g.Positions.Add(new Point3D(q.X - h, q.Y, q.Z - h));
            g.Positions.Add(new Point3D(q.X + h, q.Y, q.Z - h));
            g.Positions.Add(new Point3D(q.X + h, q.Y, q.Z + h));
            g.Positions.Add(new Point3D(q.X - h, q.Y, q.Z + h));
            foreach (int k in new[] { 0, 1, 2, 0, 2, 3 }) g.TriangleIndices.Add(b + k);
        }
        g.Freeze();
        var m = new EmissiveMaterial(new SolidColorBrush(Color.FromRgb(0xA8, 0x7B, 0xF0)));
        var model = new GeometryModel3D(g, m) { BackMaterial = m };
        model.Freeze();
        return model;
    }

    // ------------------------------------------------------------------ camera
    private void UpdateCamera()
    {
        double y = _yaw * Math.PI / 180, p = _pitch * Math.PI / 180;
        var dir = new Vector3D(Math.Cos(p) * Math.Cos(y), Math.Cos(p) * Math.Sin(y), Math.Sin(p));
        _cam.Position = _target + dir * _dist;
        _cam.LookDirection = -dir * _dist;
        _cam.UpDirection = new Vector3D(0, 0, 1);
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        Focus();
        _drag = e.GetPosition(this);
        _dragButton = e.ChangedButton;
        CaptureMouse();
        if (e.ChangedButton == MouseButton.Left && e.ClickCount == 1 && !Walking) _pressAt = e.GetPosition(_vp);
        if (e.ChangedButton == MouseButton.Left && e.ClickCount == 2 && Hits(e.GetPosition(_vp)).FirstOrDefault() is var first && first != Guid.Empty)
        {
            FlyTo(first);
            Opened?.Invoke(first);
        }
    }

    private Point? _pressAt;

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        _drag = null;
        ReleaseMouseCapture();
        // a click (not a drag): select what is under it, or what is behind that on the next click at the same spot
        if (e.ChangedButton == MouseButton.Left && _pressAt is { } at && (e.GetPosition(_vp) - at).Length < 4)
        {
            var hits = Hits(at);
            if ((at - _lastClick).Length < 4 && hits.SequenceEqual(_lastHits) && hits.Count > 1) _hitIndex = (_hitIndex + 1) % hits.Count;
            else _hitIndex = 0;
            _lastClick = at; _lastHits = hits;
            Picked?.Invoke(hits.Count == 0 ? null : hits[_hitIndex]);
        }
        _pressAt = null;
    }

    /// <summary>Every element under a point of the view, nearest first, each once.</summary>
    private List<Guid> Hits(Point at)
    {
        var found = new List<(double d, Guid id)>();
        VisualTreeHelper.HitTest(_vp, null, r =>
        {
            if (r is RayMeshGeometry3DHitTestResult m && m.VisualHit is Visual3D v && _ids.TryGetValue(v, out var id)) found.Add((m.DistanceToRayOrigin, id));
            return HitTestResultBehavior.Continue;
        }, new PointHitTestParameters(at));
        return found.OrderBy(f => f.d).Select(f => f.id).Distinct().ToList();
    }

    /// <summary>Turns the view to frame an element.</summary>
    public void FlyTo(Guid id)
    {
        if (_doc?.Project.Find<Element>(id) is not { } e) return;
        var b = _doc.Geometry(e).Bounds();
        if (b.IsEmpty) return;
        if (Walking) { _walk.IsChecked = false; }
        _target = new Point3D(b.Center.X, b.Center.Y, b.Center.Z);
        _dist = Math.Max(b.Size.Length * 2.2, 6);
        UpdateCamera();
    }

    // ------------------------------------------------------------------ walking
    private const string WalkHint = "walking: W A S D / arrows move · drag to look · wheel = speed · PgUp/PgDn = level";
    private double _eyeLevel;

    private void StartWalk()
    {
        // stand at eye height (5'-6") on the storey being cut, or the lowest one, at the middle of the model
        var levels = _doc?.Project.Levels.OrderBy(l => l.Elevation).ToList() ?? new();
        _eyeLevel = CutZ is { } z ? z - 4 : levels.FirstOrDefault()?.Elevation ?? 0;
        _target = new Point3D(_target.X, _target.Y, _eyeLevel + 5.5);
        _dist = 0.6;
        _pitch = 0;
        UpdateCamera();
        _hint.Text = WalkHint;
        Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!Walking) { base.OnKeyDown(e); return; }
        double y = _yaw * Math.PI / 180;
        var fwd = new Vector3D(-Math.Cos(y), -Math.Sin(y), 0);   // the camera looks back along its offset
        var right = new Vector3D(-fwd.Y, fwd.X, 0);
        Vector3D move = e.Key switch
        {
            Key.W or Key.Up => fwd, Key.S or Key.Down => -fwd,
            Key.A or Key.Left => right, Key.D or Key.Right => -right,
            _ => new Vector3D(),
        };
        if (e.Key is Key.PageUp or Key.PageDown && _doc != null)
        {
            var levels = _doc.Project.Levels.OrderBy(l => l.Elevation).Select(l => l.Elevation).ToList();
            int i = levels.FindIndex(z => Math.Abs(z - _eyeLevel) < 0.01);
            i = Math.Clamp(i + (e.Key == Key.PageUp ? 1 : -1), 0, levels.Count - 1);
            _eyeLevel = levels[i];
            _target = new Point3D(_target.X, _target.Y, _eyeLevel + 5.5);
            e.Handled = true;
        }
        if (move.Length > 0) { _target += move * _walkSpeed; e.Handled = true; }
        UpdateCamera();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_drag is not { } from) return;
        var p = e.GetPosition(this);
        var d = p - from;
        _drag = p;
        if (_dragButton == MouseButton.Left)
        {
            _yaw -= d.X * 0.4;
            _pitch = Math.Clamp(_pitch + d.Y * 0.3, -85, 85);
        }
        else
        {
            double k = _dist / Math.Max(ActualHeight, 1);
            double y = _yaw * Math.PI / 180;
            var right = new Vector3D(-Math.Sin(y), Math.Cos(y), 0);
            _target += right * (d.X * k) + new Vector3D(0, 0, d.Y * k);
        }
        UpdateCamera();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if (Walking) { _walkSpeed = Math.Clamp(_walkSpeed * (e.Delta > 0 ? 1.25 : 0.8), 0.2, 10); _hint.Text = $"{WalkHint} · step {_walkSpeed:0.0}'"; return; }
        _dist = Math.Clamp(_dist * (e.Delta > 0 ? 0.85 : 1 / 0.85), 1, 10000);
        UpdateCamera();
    }
}
