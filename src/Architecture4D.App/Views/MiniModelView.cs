using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Architecture4D.Core.Geometry;

namespace Architecture4D.App.Views;

/// <summary>
/// A small 3D view for Properties: a wall's cutaway, or a door or window. Drag to turn it, the
/// wheel to zoom; a double-click raises <see cref="Opened"/> (the wall builder, the door or window
/// creator).
/// </summary>
public sealed class MiniModelView : Border
{
    private readonly Viewport3D _vp = new() { ClipToBounds = true };
    private readonly PerspectiveCamera _cam = new() { FieldOfView = 35, UpDirection = new Vector3D(0, 0, 1), NearPlaneDistance = 0.05, FarPlaneDistance = 1000 };
    private readonly ModelVisual3D _scene = new();
    private Point3D _target;
    private double _dist = 10, _yaw = -125, _pitch = 24;
    private Point? _drag;

    /// <summary>How far back the camera sits, in multiples of the model's size.</summary>
    public double Fit { get; set; } = 1.55;

    /// <summary>Double-click.</summary>
    public event Action? Opened;

    public MiniModelView()
    {
        Background = new LinearGradientBrush(Color.FromRgb(0xF4, 0xF6, 0xF8), Color.FromRgb(0xD9, 0xDE, 0xE4), 90);
        BorderBrush = new SolidColorBrush(Color.FromRgb(0xC8, 0xC8, 0xC8));
        BorderThickness = new Thickness(1);
        Cursor = Cursors.Hand;
        _vp.Camera = _cam;
        var lights = new Model3DGroup();
        lights.Children.Add(new AmbientLight(Color.FromRgb(0x70, 0x70, 0x70)));
        lights.Children.Add(new DirectionalLight(Color.FromRgb(0xC8, 0xC8, 0xC0), new Vector3D(0.6, 1.0, -0.8)));
        lights.Children.Add(new DirectionalLight(Color.FromRgb(0x50, 0x50, 0x58), new Vector3D(-0.8, -0.3, -0.4)));
        _vp.Children.Add(new ModelVisual3D { Content = lights });
        _vp.Children.Add(_scene);
        Child = _vp;
    }

    /// <summary>Shows these solids, each in its colour (#RRGGBB), and frames them.</summary>
    public void Show(IEnumerable<(Mesh mesh, string color)> parts)
    {
        var group = new Model3DGroup();
        var bounds = Box3.Empty;
        foreach (var (mesh, color) in parts)
        {
            if (mesh.IsEmpty) continue;
            bounds = bounds.Union(mesh.Bounds());
            var g = new MeshGeometry3D();
            foreach (var v in mesh.Positions) g.Positions.Add(new Point3D(v.X, v.Y, v.Z));
            foreach (var n in mesh.Normals) g.Normals.Add(new Vector3D(n.X, n.Y, n.Z));
            foreach (int i in mesh.Indices) g.TriangleIndices.Add(i);
            g.Freeze();
            Color c;
            try { c = (Color)ColorConverter.ConvertFromString(color); } catch (FormatException) { c = Colors.LightGray; }
            var mat = new DiffuseMaterial(new SolidColorBrush(c));
            mat.Freeze();
            group.Children.Add(new GeometryModel3D(g, mat) { BackMaterial = mat });
        }
        _scene.Content = group;
        if (bounds.IsEmpty) return;
        var ctr = bounds.Center;
        _target = new Point3D(ctr.X, ctr.Y, ctr.Z);
        _dist = Math.Max(bounds.Size.Length * Fit, 1);
        Place();
    }

    private void Place()
    {
        double yaw = _yaw * Math.PI / 180, pitch = _pitch * Math.PI / 180;
        var dir = new Vector3D(Math.Cos(pitch) * Math.Cos(yaw), Math.Cos(pitch) * Math.Sin(yaw), Math.Sin(pitch));
        _cam.Position = _target + dir * _dist;
        _cam.LookDirection = -dir * _dist;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) { _drag = null; Opened?.Invoke(); e.Handled = true; return; }
        _drag = e.GetPosition(this);
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_drag is not { } from) return;
        var p = e.GetPosition(this);
        _yaw -= (p.X - from.X) * 0.6;
        _pitch = Math.Clamp(_pitch + (p.Y - from.Y) * 0.4, -10, 80);
        _drag = p;
        Place();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        _drag = null;
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        _dist *= e.Delta > 0 ? 0.88 : 1.12;
        Place();
        e.Handled = true;
    }
}
