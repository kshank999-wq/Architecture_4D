using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;
using Architecture4D.Core.Sheets;
using Architecture4D.Core.Units;
using Architecture4D.Core.Views;

namespace Architecture4D.App.Views;

/// <summary>A sheet drawing (a view alone, a detail) fitted to the control, black on white.</summary>
public sealed class SheetDrawingCanvas : FrameworkElement
{
    private SheetDrawing? _d;
    public SheetDrawing? Drawing { get => _d; set { _d = value; InvalidateVisual(); } }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (_d == null || _d.Width <= 0 || _d.Height <= 0) return;
        double k = Math.Min(ActualWidth / _d.Width, ActualHeight / _d.Height);
        dc.PushTransform(new TranslateTransform((ActualWidth - _d.Width * k) / 2, (ActualHeight - _d.Height * k) / 2));
        MainWindow.Paint(dc, _d, k);
        dc.Pop();
    }
}

/// <summary>
/// An elevation or section on its own (from the project browser): the view drawn large, and what makes it -
/// its title, scale, the side it looks at or the section line and how deep it sees - edited here. Placed views
/// change on their sheet too; an unplaced one can be put on a sheet.
/// </summary>
public sealed class ViewEditorWindow : Window
{
    private readonly MainWindow _main;
    private readonly Guid _id;
    private readonly SheetDrawingCanvas _canvas = new();
    private readonly StackPanel _props = new() { Width = 300, Margin = new Thickness(12) };

    public ViewEditorWindow(MainWindow main, Guid viewId)
    {
        _main = main; _id = viewId;
        Owner = main;
        Width = 1250; Height = 800;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (Brush)main.FindResource("PanelBrush");
        Foreground = (Brush)main.FindResource("TextBrush");
        var dock = new DockPanel();
        var scroll = new ScrollViewer { Content = _props, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        DockPanel.SetDock(scroll, Dock.Right);
        dock.Children.Add(scroll);
        dock.Children.Add(new Border { Margin = new Thickness(12, 12, 0, 12), BorderBrush = (Brush)main.FindResource("BorderBrush"), BorderThickness = new Thickness(1), Child = _canvas });
        Content = dock;
        Refresh();
    }

    public void Refresh()
    {
        var doc = _main.Doc;
        if (doc.Project.FindView(_id) is not { } found) { Close(); return; }
        var (vp, sheet) = found;
        Title = $"{SheetLayout.Name(doc, vp)}" + (sheet != null ? $" — on {sheet.Number}" : " — not on a sheet");
        _canvas.Drawing = SheetRenderer.ViewDrawing(doc, vp);
        _props.Children.Clear();
        var subtle = (Brush)_main.FindResource("TextSubtleBrush");
        void Label(string t) => _props.Children.Add(new TextBlock { Text = t, Foreground = subtle, FontSize = 11, Margin = new Thickness(0, 10, 0, 2) });
        TextBox Box(string text, Action<string> commit)
        {
            var tb = new TextBox { Text = text, Margin = new Thickness(0, 0, 0, 2) };
            tb.LostFocus += (_, _) => { if (tb.Text != text) commit(tb.Text); };
            tb.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) commit(tb.Text); };
            _props.Children.Add(tb);
            return tb;
        }
        void Edit(string what, Action<Viewport> change)
        {
            _main.EditView(_id, what, change);
            Refresh();
        }
        var units = doc.Project.Units;
        _props.Children.Add(new TextBlock { Text = vp.Kind == ViewportKind.Section ? "SECTION" : vp.Kind == ViewportKind.Elevation ? "ELEVATION" : vp.Kind.ToString().ToUpperInvariant(), FontWeight = FontWeights.SemiBold });
        Label("Title (blank: the default name)");
        Box(vp.Title, t => Edit("view title", v => v.Title = t.Trim()));
        Label("Scale");
        var scale = new ComboBox { ItemsSource = DrawingScale.Standard.Select(s => s.Label).ToList(), SelectedItem = DrawingScale.LabelFor(vp.FeetPerInch) };
        scale.SelectionChanged += (_, _) => { if (DrawingScale.Standard.FirstOrDefault(s => s.Label == (string?)scale.SelectedItem) is { } ds && Math.Abs(ds.FeetPerInch - vp.FeetPerInch) > 1e-9) Edit("view scale", v => v.FeetPerInch = ds.FeetPerInch); };
        _props.Children.Add(scale);
        if (vp.Kind == ViewportKind.Elevation)
        {
            Label("Side of the building it looks at");
            var dir = new ComboBox { ItemsSource = Enum.GetValues<ViewDirection>(), SelectedItem = vp.Direction ?? ViewDirection.South };
            dir.SelectionChanged += (_, _) => { if (dir.SelectedItem is ViewDirection d && d != vp.Direction) Edit("elevation side", v => v.Direction = d); };
            _props.Children.Add(dir);
        }
        if (vp.Kind == ViewportKind.Section)
        {
            string P(Vec2? q) => q is { } v ? $"{Length.Format(v.X, units)}, {Length.Format(v.Y, units)}" : "";
            Vec2? Parse(string t)
            {
                var parts = t.Split(',');
                return parts.Length == 2 && Length.TryParse(parts[0], units, out var x) && Length.TryParse(parts[1], units, out var y) ? new Vec2(x, y) : null;
            }
            Label("Section line start (x, y)");
            Box(P(vp.SectionStart), t => { if (Parse(t) is { } q) Edit("section line", v => v.SectionStart = q); });
            Label("Section line end (x, y)");
            Box(P(vp.SectionEnd), t => { if (Parse(t) is { } q) Edit("section line", v => v.SectionEnd = q); });
            Label("How far it sees past the cut");
            Box(Length.Format(vp.FarClip, units), t => { if (Length.TryParse(t, units, out var f) && f > 0) Edit("section depth", v => v.FarClip = f); });
            var flip = new Button { Content = "Look the other way", Margin = new Thickness(0, 8, 0, 0) };
            flip.Click += (_, _) => Edit("flip section", v => (v.SectionStart, v.SectionEnd) = (v.SectionEnd, v.SectionStart));
            _props.Children.Add(flip);
        }
        var actions = new WrapPanel { Margin = new Thickness(0, 16, 0, 0) };
        Button B(string text, Action click) { var b = new Button { Content = text, Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 6, 6) }; b.Click += (_, _) => click(); actions.Children.Add(b); return b; }
        if (sheet == null) B("Place on a sheet", () => { _main.PlaceView(_id); Refresh(); });
        else B($"Open sheet {sheet.Number}", () => _main.OpenSheetById(sheet.Id));
        B("Duplicate", () => _main.DuplicateView(_id));
        B("Delete", () => { if (MessageBox.Show(this, "Delete this view" + (sheet != null ? $" from sheet {sheet.Number}" : "") + "?", "Delete view", MessageBoxButton.YesNo) == MessageBoxResult.Yes) { _main.DeleteView(_id); Close(); } });
        _props.Children.Add(actions);
    }
}
