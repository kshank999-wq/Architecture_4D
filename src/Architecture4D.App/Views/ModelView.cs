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

    public event Action<Guid?>? Picked;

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
        Child = _vp;
        UpdateCamera();
    }

    public void Show(Document? doc, IReadOnlyList<Vec3>? cloud = null, IReadOnlyList<(CivilLink link, CivilData data)>? civil = null)
    {
        _scene.Children.Clear();
        _ids.Clear();
        if (doc == null) return;
        var p = doc.Project;
        foreach (var (e, g) in doc.All())
        {
            if (e is Room) continue; // rooms are spaces, not solids
            if (!p.LayerShown(Architecture4D.Core.Model.DrawingLayers.Of(e))) continue; // its layer is off
            var group = new Model3DGroup();
            foreach (var (matName, mesh) in g.Meshes)
                if (!mesh.IsEmpty) group.Children.Add(ToModel(mesh, p.Material(matName)));
            if (group.Children.Count == 0) continue;
            var v = new ModelVisual3D { Content = group };
            _scene.Children.Add(v);
            _ids[v] = e.Id;
        }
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
        if (e.ChangedButton == MouseButton.Left && e.ClickCount == 1)
        {
            Guid? hit = null;
            VisualTreeHelper.HitTest(_vp, null, r =>
            {
                if (r is RayMeshGeometry3DHitTestResult m && m.VisualHit is Visual3D v && _ids.TryGetValue(v, out var id))
                { hit = id; return HitTestResultBehavior.Stop; }
                return HitTestResultBehavior.Continue;
            }, new PointHitTestParameters(e.GetPosition(_vp)));
            Picked?.Invoke(hit);
        }
    }

    protected override void OnMouseUp(MouseButtonEventArgs e) { _drag = null; ReleaseMouseCapture(); }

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
        _dist = Math.Clamp(_dist * (e.Delta > 0 ? 0.85 : 1 / 0.85), 1, 10000);
        UpdateCamera();
    }
}
