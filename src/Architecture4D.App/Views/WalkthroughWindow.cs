using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Architecture4D.Core.Model;
using Architecture4D.Core.Video;
using Microsoft.Win32;

namespace Architecture4D.App.Views;

/// <summary>
/// The Video window (Render ▸ Video): a walkthrough's camera keys taken from the 3D view, played back in it, and
/// made into a video - quickly from the 3D view (AVI), or photoreal through Blender (MP4); and the build-sequence
/// and design-history videos.
/// </summary>
public sealed class WalkthroughWindow : Window
{
    private readonly MainWindow _main;
    private readonly ListBox _keys = new() { Height = 240 };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    private readonly ComboBox _size = new() { Width = 140 };
    private readonly TextBox _seconds = new() { Width = 50, Text = "3" };

    public WalkthroughWindow(MainWindow main)
    {
        _main = main;
        Owner = main;
        Title = "Video";
        Width = 460; Height = 720;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (Brush)main.FindResource("PanelBrush");
        Foreground = (Brush)main.FindResource("TextBrush");
        _keys.Background = (Brush)main.FindResource("WindowBrush");
        _keys.Foreground = Foreground;
        var root = new StackPanel { Margin = new Thickness(14) };
        void H(string t) => root.Children.Add(new TextBlock { Text = t, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 4) });
        void Note(string t) => root.Children.Add(new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Opacity = 0.75, FontSize = 11.5 });
        WrapPanel Row(params (string text, Action click)[] buttons)
        {
            var w = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            foreach (var (text, click) in buttons) { var b = new Button { Content = text, Padding = new Thickness(9, 3, 9, 3), Margin = new Thickness(0, 0, 6, 6) }; b.Click += (_, _) => click(); w.Children.Add(b); }
            root.Children.Add(w);
            return w;
        }
        H("Walkthrough");
        Note("Move the 3D view where the camera should be (Walk mode puts you at eye height), then Add key. Each key's seconds is how long the move to the next one takes.");
        root.Children.Add(_keys);
        var sec = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        sec.Children.Add(new TextBlock { Text = "Seconds to the next key ", VerticalAlignment = VerticalAlignment.Center });
        sec.Children.Add(_seconds);
        root.Children.Add(sec);
        Row(("Add key", AddKey), ("Go to key", GoToKey), ("Remove key", RemoveKey), ("Clear", Clear));
        Row(("Play in the 3D view", Play));
        H("Make the video");
        var sz = new StackPanel { Orientation = Orientation.Horizontal };
        sz.Children.Add(new TextBlock { Text = "Size ", VerticalAlignment = VerticalAlignment.Center });
        _size.ItemsSource = new[] { "1280 x 720 (HD)", "1920 x 1080 (Full HD)", "854 x 480" };
        _size.SelectedIndex = 0;
        sz.Children.Add(_size);
        root.Children.Add(sz);
        Row(("Walkthrough video (from the 3D view)…", () => Quick()), ("Photoreal walkthrough (Blender, MP4)…", Photoreal));
        H("Step by step");
        Note("The work as it goes up - site, foundation, framing (walls as bare frame), floors, roof, MEP rough-in, walls closed, windows and doors, finishes, fixtures, furniture, landscape - each step captioned while the camera circles; or the model in the order it was drawn.");
        Row(("Construction sequence video…", () => Steps(false)), ("Design history video…", () => Steps(true)));
        root.Children.Add(_status);
        Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Fill();
    }

    private Walkthrough Current
    {
        get
        {
            var p = _main.Doc.Project;
            if (p.Walkthroughs.Count == 0) _main.Doc.Edit("walkthrough", q => q.Walkthroughs.Add(new Walkthrough()));
            return _main.Doc.Project.Walkthroughs[0];
        }
    }

    private void Fill()
    {
        var w = Current;
        _keys.ItemsSource = w.Keys.Select((k, i) => $"{i + 1}.  eye {k.Eye.X:0.0}, {k.Eye.Y:0.0}, {k.Eye.Z:0.0}   →   {k.Seconds:0.#} s").ToList();
        _status.Text = w.Keys.Count < 2 ? "Add two keys or more for a walkthrough." : $"{w.Keys.Count} keys, {w.Duration:0.#} s at {w.Fps} frames a second.";
    }

    private (int w, int h) Size => _size.SelectedIndex switch { 1 => (1920, 1080), 2 => (854, 480), _ => (1280, 720) };

    private void AddKey()
    {
        var (eye, target) = _main.ModelCamera;
        double s = double.TryParse(_seconds.Text, out var v) && v > 0 ? v : 3;
        _main.Doc.Edit("walkthrough key", p => p.Walkthroughs[0].Keys.Add(new CameraKey(eye, target, s)));
        Fill();
    }

    private void GoToKey() { if (_keys.SelectedIndex >= 0) { var k = Current.Keys[_keys.SelectedIndex]; _main.SetModelCamera(k.Eye, k.Target); } }
    private void RemoveKey() { int i = _keys.SelectedIndex; if (i < 0) return; _main.Doc.Edit("remove key", p => p.Walkthroughs[0].Keys.RemoveAt(i)); Fill(); }
    private void Clear() { _main.Doc.Edit("clear walkthrough", p => p.Walkthroughs[0].Keys.Clear()); Fill(); }

    private async void Play()
    {
        var frames = Current.Frames();
        if (frames.Count < 2) { _status.Text = "Add two keys or more first."; return; }
        foreach (var (eye, target) in frames)
        {
            _main.SetModelCamera(eye, target);
            await Task.Delay(1000 / Current.Fps);
        }
    }

    private string? Ask(string name, string ext, string filter)
    {
        var dlg = new SaveFileDialog { Filter = filter, FileName = $"{_main.Doc.Project.Name} {name}{ext}" };
        return dlg.ShowDialog(this) == true ? dlg.FileName : null;
    }

    private void Quick()
    {
        var frames = Current.Frames();
        if (frames.Count < 2) { _status.Text = "Add two keys or more first."; return; }
        if (Ask("walkthrough", ".avi", "AVI video (Motion JPEG)|*.avi") is not { } path) return;
        var (w, h) = Size;
        int n = VideoMaker.Write(path, _main.Doc, frames, w, h, Current.Fps, null, (i, of) => _status.Text = $"frame {i} of {of}");
        _status.Text = $"Wrote {n} frames ({n / (double)Current.Fps:0.#} s) to {Path.GetFileName(path)}.";
        _main.LogLine($"walkthrough video: {path}");
    }

    private async void Photoreal()
    {
        var frames = Current.Frames();
        if (frames.Count < 2) { _status.Text = "Add two keys or more first."; return; }
        if (Ask("walkthrough", ".mp4", "MP4 video|*.mp4") is not { } path) return;
        var (w, h) = Size;
        _status.Text = $"Rendering {frames.Count} frames in Blender… (a photoreal walkthrough takes a while: Eevee minutes, Cycles hours)";
        var r = await _main.RenderWalkthrough(frames, w, h, Current.Fps, path);
        _status.Text = r;
    }

    private void Steps(bool history)
    {
        var p = _main.Doc.Project;
        var steps = history ? BuildSequence.History(p) : BuildSequence.Construction(p);
        if (steps.Count == 0) { _status.Text = "Nothing in the model yet."; return; }
        if (Ask(history ? "design history" : "construction sequence", ".avi", "AVI video (Motion JPEG)|*.avi") is not { } path) return;
        var (w, h) = Size;
        int n = VideoMaker.BuildVideo(path, _main.Doc, steps, w, h, 30, 2.5, (i, of) => _status.Text = $"frame {i} of {of}");
        _status.Text = $"Wrote {steps.Count} steps, {n} frames ({n / 30.0:0.#} s) to {Path.GetFileName(path)}.";
        _main.LogLine($"{(history ? "design history" : "construction sequence")} video: {path}");
    }
}
