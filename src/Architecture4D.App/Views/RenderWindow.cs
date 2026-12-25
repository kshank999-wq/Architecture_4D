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
    private readonly ComboBox _sky = new();
    private readonly Slider _strength = new() { Minimum = 0.1, Maximum = 4, Value = 1, TickFrequency = 0.1, IsSnapToTickEnabled = true };
    private readonly Slider _rotation = new() { Minimum = 0, Maximum = 360, Value = 0, TickFrequency = 5, IsSnapToTickEnabled = true };
    private readonly Slider _exposure = new() { Minimum = -3, Maximum = 3, Value = 0, TickFrequency = 0.25, IsSnapToTickEnabled = true };
    private readonly CheckBox _siteSun = new() { Content = "Add the site's sun (crisp shadows from the real sun position)", IsChecked = true };
    private readonly CheckBox _textures = new() { Content = "Realistic textures (brick, stucco, siding, wood, tile, stone, roofing, lawn)", IsChecked = true };
    private readonly CheckBox _ground = new() { Content = "Ground: a lawn to the horizon", IsChecked = true };
    private readonly CheckBox _plants = new() { Content = "Photoreal plants: photoscanned trees, shrubs and grasses (large downloads, once each)", IsChecked = true };
    private readonly ComboBox _quality = new() { ItemsSource = new[] { "Draft (fast)", "Good", "High", "Final (slow)" }, SelectedIndex = 1 };
    private readonly TextBlock _skyNote = new() { TextWrapping = TextWrapping.Wrap, FontSize = 11, Margin = new Thickness(0, 4, 0, 0) };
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
        void Slide(string label, Slider slider, Func<double, string> show)
        {
            var head = new TextBlock { Margin = new Thickness(0, 6, 0, 2), Foreground = (Brush)owner.FindResource("TextSubtleBrush") };
            void Update() => head.Text = $"{label}: {show(slider.Value)}";
            slider.ValueChanged += (_, _) => Update();
            Update();
            form.Children.Add(head);
            form.Children.Add(slider);
        }
        Field("Camera", _camera);
        Field("Width × height (pixels)", Pair(_w, _h));
        Field("Quality", _quality);
        Field("Samples (more is cleaner and slower)", _samples);
        form.Children.Add(new TextBlock { Text = "Sky and light", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 0) });
        var skies = new List<string> { "Physical sky (from the sun position)" };
        skies.AddRange(RenderAssets.Skies.Select(x => $"{KindLabel(x.Kind)} — {x.Name}"));
        _sky.ItemsSource = skies;
        _sky.SelectedIndex = 1;
        Field("Environment (HDRI photographed skies and rooms)", _sky);
        _skyNote.Foreground = (Brush)owner.FindResource("TextSubtleBrush");
        form.Children.Add(_skyNote);
        Slide("Sky brightness", _strength, v => $"{v:0.0}×");
        Slide("Turn the sky", _rotation, v => $"{v:0}°");
        Slide("Exposure", _exposure, v => $"{v:+0.##;-0.##;0} stops");
        form.Children.Add(_siteSun);
        form.Children.Add(_textures);
        form.Children.Add(_ground);
        form.Children.Add(_plants);
        form.Children.Add(new TextBlock { Text = "Skies and textures: " + RenderAssets.Source + ", downloaded once on first use.", TextWrapping = TextWrapping.Wrap, FontSize = 10.5, Foreground = (Brush)owner.FindResource("TextSubtleBrush"), Margin = new Thickness(0, 4, 0, 0) });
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
        foreach (var cb in new[] { _siteSun, _textures, _ground, _plants })
        {
            cb.Foreground = Foreground;
            cb.Content = new TextBlock { Text = (string)cb.Content, TextWrapping = TextWrapping.Wrap };
            cb.Margin = new Thickness(0, 3, 0, 0);
        }
        _sky.SelectionChanged += (_, _) => ShowSky();
        _quality.SelectionChanged += (_, _) => _samples.Text = _quality.SelectedIndex switch { 0 => "32", 2 => "256", 3 => "1024", _ => "128" };
        ShowSky();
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
        var settings = new RenderSettings
        {
            Width = w, Height = h, Samples = n, Camera = _camera.SelectedItem as string, Sun = ReadSun(),
            Exposure = _exposure.Value, Ground = _ground.IsChecked == true, SiteSun = _siteSun.IsChecked == true,
        };
        _cts = new CancellationTokenSource();
        _go.Content = "Cancel";
        try
        {
            if (Sky is { } sky)
            {
                _status.Text = $"Getting the sky “{sky.Name}”… (once; it is kept for next time)";
                settings.SkyImage = await RenderAssets.EnsureSkyAsync(sky.Id, _cts.Token);
                settings.SkyKind = sky.Kind; settings.SkyStrength = _strength.Value; settings.SkyRotation = _rotation.Value;
            }
            if (_textures.IsChecked == true)
            {
                var wanted = Scene.From(_doc).Objects.SelectMany(o => o.Meshes.Keys).Distinct().Append("Grass")
                    .Select(m => (m, t: RenderAssets.TextureFor(m))).Where(x => x.t != null).ToList();
                int i = 0;
                foreach (var (m, t) in wanted)
                {
                    _status.Text = $"Getting textures… {++i} of {wanted.Count} ({t!.Name})";
                    settings.Textures[m] = await RenderAssets.EnsureTextureAsync(t, _cts.Token);
                }
            }
            if (_plants.IsChecked == true)
            {
                var models = Scene.From(_doc).Objects.Select(o => o.Properties.GetValueOrDefault("a4d:plantModel")).Where(x => x != null).Distinct().ToList();
                int i = 0;
                foreach (var id in models)
                {
                    _status.Text = $"Getting plant models… {++i} of {models.Count} ({id}); the first time can take a few minutes.";
                    settings.PlantModels[id!] = await RenderAssets.EnsurePlantModelAsync(id!, _cts.Token);
                }
            }
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or IOException or TaskCanceledException)
        {
            _status.Text = _cts.IsCancellationRequested ? "Cancelled." : $"Couldn't download the sky or textures ({ex.Message}). Rendering with the physical sky and plain materials.";
            settings.SkyImage = null; settings.Textures.Clear();
            if (_cts.IsCancellationRequested) { _cts.Dispose(); _cts = null; _go.Content = "Render"; return; }
        }
        string dir = Path.Combine(Path.GetTempPath(), "Architecture4D", "renders");
        Directory.CreateDirectory(dir);
        string output = Path.Combine(dir, $"{_doc.Project.Name}-{DateTime.Now:yyyyMMdd-HHmmss}.png");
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

    private HdriAsset? Sky => _sky.SelectedIndex > 0 ? RenderAssets.Skies[_sky.SelectedIndex - 1] : null;

    private static string KindLabel(SkyKind k) => k switch
    {
        SkyKind.Sunny => "Sun", SkyKind.PartlyCloudy => "Partly cloudy", SkyKind.Overcast => "Overcast", SkyKind.Sunset => "Sunset / dawn",
        SkyKind.Night => "Night", SkyKind.City => "City", _ => "Interior",
    };

    /// <summary>Sensible settings for the chosen sky: night darker with a moon, interiors brighter with more bounces.</summary>
    private void ShowSky()
    {
        var sky = Sky;
        _skyNote.Text = sky == null ? "A sky computed from the sun's position for the site, date and time." : sky.Note;
        _strength.IsEnabled = _rotation.IsEnabled = sky != null;
        _siteSun.IsEnabled = sky == null || sky.KeepSun;
        if (sky != null) { _strength.Value = sky.Strength; _siteSun.IsChecked = sky.KeepSun; }
        _ground.IsChecked = sky?.Kind != SkyKind.Interior;
        _exposure.Value = sky?.Kind switch { SkyKind.Night => 0.5, SkyKind.Interior => 0.5, _ => 0 };
    }

    /// <summary>Opens a finished image in the system viewer.</summary>
    public static void Open(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
}
