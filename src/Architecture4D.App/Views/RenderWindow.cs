using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Architecture4D.Core.Export;
using Architecture4D.Core.Model;
using Architecture4D.Core.Render;
using Microsoft.Win32;

namespace Architecture4D.App.Views;

/// <summary>
/// Photoreal rendering (VIS-01) through Blender Cycles, run headless in the background, plus the sun
/// from the site and the date. The same scene goes out as glTF for Twinmotion, Enscape, D5,
/// Unreal or anything else that reads it.
/// </summary>
public sealed class RenderWindow : Window
{
    private readonly MainWindow _main;
    private readonly Document _doc;
    private readonly TextBox _w = new() { Text = "1920" }, _h = new() { Text = "1080" }, _samples = new() { Text = "128" };
    private readonly ComboBox _camera = new();
    private readonly TextBox _lat = new(), _lon = new(), _date = new(), _time = new(), _utc = new();
    private readonly TextBox _blender = new();
    private readonly TextBlock _sunInfo = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    private readonly Image _image = new() { Stretch = Stretch.Uniform };
    private readonly Button _go = new() { Content = "Render", Padding = new Thickness(14, 4, 14, 4), IsDefault = true };
    private CancellationTokenSource? _cts;

    public RenderWindow(MainWindow owner, Document doc)
    {
        _main = owner; _doc = doc; Owner = owner;
        Title = "Render";
        Width = 1100; Height = 680;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (Brush)owner.FindResource("PanelBrush");
        Foreground = (Brush)owner.FindResource("TextBrush");

        var scene = Scene.From(doc);
        _camera.ItemsSource = scene.Cameras.Select(c => c.Name).ToList();
        _camera.SelectedIndex = 0;
        var sun = owner.Sun;
        _lat.Text = sun.LatitudeDeg.ToString(CultureInfo.CurrentCulture);
        _lon.Text = sun.LongitudeDeg.ToString(CultureInfo.CurrentCulture);
        _date.Text = sun.LocalTime.ToString("yyyy-MM-dd");
        _time.Text = sun.LocalTime.ToString("HH:mm");
        _utc.Text = sun.UtcOffsetHours.ToString(CultureInfo.CurrentCulture);
        _blender.Text = BlenderCyclesEngine.Find() ?? "";

        var form = new StackPanel { Margin = new Thickness(12), Width = 280 };
        void Field(string label, UIElement c)
        {
            form.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 6, 0, 2), Foreground = (Brush)owner.FindResource("TextSubtleBrush") });
            form.Children.Add(c);
        }
        Field("Camera", _camera);
        Field("Width × height (pixels)", Pair(_w, _h));
        Field("Samples (more is cleaner and slower)", _samples);
        form.Children.Add(new TextBlock { Text = "Sun", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 0) });
        Field("Latitude, longitude (degrees)", Pair(_lat, _lon));
        Field("Date (yyyy-mm-dd), time (hh:mm)", Pair(_date, _time));
        Field("UTC offset (hours)", _utc);
        form.Children.Add(_sunInfo);
        Field("Blender (4.x) program", _blender);
        var browse = new Button { Content = "Find Blender…", Margin = new Thickness(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(8, 2, 8, 2) };
        browse.Click += (_, _) =>
        {
            var dlg = new OpenFileDialog { Filter = "Blender (blender.exe)|blender.exe|All files|*.*" };
            if (dlg.ShowDialog(this) == true) _blender.Text = dlg.FileName;
        };
        form.Children.Add(browse);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        var gltf = new Button { Content = "Export glTF for another renderer…", Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(8, 0, 0, 0) };
        buttons.Children.Add(_go); buttons.Children.Add(gltf);
        form.Children.Add(buttons);
        form.Children.Add(_status);

        foreach (var tb in new[] { _lat, _lon, _date, _time, _utc }) tb.TextChanged += (_, _) => UpdateSun();
        _go.Click += async (_, _) => await RenderAsync();
        gltf.Click += (_, _) =>
        {
            var dlg = new SaveFileDialog { Filter = "glTF binary (*.glb)|*.glb", FileName = doc.Project.Name + ".glb" };
            if (dlg.ShowDialog(this) == true) File.WriteAllBytes(dlg.FileName, GltfExporter.ToGlb(Scene.From(doc)));
        };
        Closing += (_, _) => _cts?.Cancel();

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var frame = new Border { Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x1E, 0x22)), Margin = new Thickness(0, 12, 12, 12), Child = _image };
        Grid.SetColumn(frame, 1);
        grid.Children.Add(frame);
        Content = grid;
        UpdateSun();
    }

    private static UIElement Pair(TextBox a, TextBox b)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition());
        a.Margin = new Thickness(0, 0, 4, 0);
        Grid.SetColumn(b, 1);
        g.Children.Add(a); g.Children.Add(b);
        return g;
    }

    private SunSettings? ReadSun()
    {
        var c = CultureInfo.CurrentCulture;
        if (!double.TryParse(_lat.Text, NumberStyles.Float, c, out var lat) || !double.TryParse(_lon.Text, NumberStyles.Float, c, out var lon) ||
            !DateTime.TryParse($"{_date.Text} {_time.Text}", CultureInfo.InvariantCulture, DateTimeStyles.None, out var when) ||
            !double.TryParse(_utc.Text, NumberStyles.Float, c, out var utc) || Math.Abs(lat) > 90 || Math.Abs(lon) > 180)
            return null;
        return new SunSettings(lat, lon, when, utc, _doc.Project.Location.AngleToNorth);
    }

    private void UpdateSun()
    {
        var s = ReadSun();
        if (s == null) { _sunInfo.Text = "Check the sun settings."; return; }
        _main.Sun = s;
        var (az, alt) = SunPosition.AzimuthAltitude(s);
        _sunInfo.Text = alt > 0 ? $"Sun at azimuth {az:0}°, {alt:0}° above the horizon." : "The sun is below the horizon: the sky will be dark.";
    }

    private async Task RenderAsync()
    {
        if (_cts != null) { _cts.Cancel(); return; }
        var engine = new BlenderCyclesEngine(string.IsNullOrWhiteSpace(_blender.Text) ? null : _blender.Text.Trim());
        if (engine.Unavailable is { } why) { _status.Text = why; return; }
        if (!int.TryParse(_w.Text, out var w) || !int.TryParse(_h.Text, out var h) || !int.TryParse(_samples.Text, out var n) || w < 16 || h < 16 || n < 1)
        { _status.Text = "Check the size and samples."; return; }
        var settings = new RenderSettings { Width = w, Height = h, Samples = n, Camera = _camera.SelectedItem as string, Sun = ReadSun() };
        string dir = Path.Combine(Path.GetTempPath(), "Architecture4D", "renders");
        Directory.CreateDirectory(dir);
        string output = Path.Combine(dir, $"{_doc.Project.Name}-{DateTime.Now:yyyyMMdd-HHmmss}.png");
        _cts = new CancellationTokenSource();
        _go.Content = "Cancel";
        _status.Text = "Rendering with Blender Cycles…";
        _main.Status("Rendering…");
        try
        {
            var r = await engine.RenderAsync(Scene.From(_doc), settings, output, _cts.Token);
            if (r.Success && r.ImagePath != null)
            {
                var bmp = new BitmapImage();
                bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.UriSource = new Uri(r.ImagePath); bmp.EndInit();
                _image.Source = bmp;
                _status.Text = $"Done in {r.Elapsed.TotalSeconds:0} s: {r.ImagePath}";
                _main.Log("rendered " + r.ImagePath);
            }
            else
            {
                _status.Text = "The render failed. The last lines from Blender:\n" + string.Join("\n", r.Log.Split('\n').TakeLast(8));
            }
        }
        catch (OperationCanceledException) { _status.Text = "Cancelled."; }
        finally
        {
            _cts.Dispose();
            _cts = null;
            _go.Content = "Render";
            _main.Status("Ready");
        }
    }

    /// <summary>Opens a finished image in the system viewer.</summary>
    public static void Open(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
}
