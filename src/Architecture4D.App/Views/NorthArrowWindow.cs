using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Preferences;
using Architecture4D.Core.Sheets;

namespace Architecture4D.App.Views;

/// <summary>
/// The office's north arrow: one of the six styles both programs offer, with the company's name set in its middle.
/// Kept in the office preferences for every project, and drawn on every plan and site plan turned to true north.
/// </summary>
public sealed class NorthArrowWindow : Window
{
    private readonly ComboBox _style = new() { Width = 220 };
    private readonly TextBox _company = new() { Width = 220 };
    private readonly Slider _turn = new() { Minimum = -180, Maximum = 180, Width = 220 };
    private readonly Canvas _preview = new() { Width = 300, Height = 300, Background = new SolidColorBrush(Color.FromRgb(0xF7, 0xF7, 0xF2)), ClipToBounds = true };

    public NorthArrowWindow(Window owner)
    {
        Owner = owner;
        Title = "North Arrow";
        Width = 660; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        Background = (Brush)owner.FindResource("PanelBrush");
        Foreground = (Brush)owner.FindResource("TextBrush");

        var prefs = OfficePreferences.Current;
        foreach (var s in Enum.GetValues<NorthArrowStyle>()) _style.Items.Add(new ComboBoxItem { Content = NorthArrows.Describe(s), Tag = s });
        _style.SelectedIndex = (int)prefs.Style;
        _company.Text = prefs.CompanyName;

        var left = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
        left.Children.Add(new TextBlock { Text = "The north arrow every plan and site plan carries, turned to true north from project north. Kept for every project on this computer.", TextWrapping = TextWrapping.Wrap, Width = 280, Margin = new Thickness(0, 0, 0, 10) });
        left.Children.Add(new TextBlock { Text = "Style" });
        left.Children.Add(_style);
        left.Children.Add(new TextBlock { Text = "Company name (in the middle)", Margin = new Thickness(0, 8, 0, 0) });
        left.Children.Add(_company);
        left.Children.Add(new TextBlock { Text = "Preview turned to a project north", Margin = new Thickness(0, 8, 0, 0), Opacity = 0.75 });
        left.Children.Add(_turn);

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(left);
        row.Children.Add(new Border { BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1), Child = _preview, VerticalAlignment = VerticalAlignment.Top });

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(12, 3, 12, 3), Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
        var save = new Button { Content = "Save", Padding = new Thickness(16, 3, 16, 3), IsDefault = true };
        save.Click += (_, _) =>
        {
            var p = OfficePreferences.Current;
            p.NorthArrowStyle = ((NorthArrowStyle)((ComboBoxItem)_style.SelectedItem).Tag).ToString();
            p.CompanyName = _company.Text.Trim();
            p.Save();
            DialogResult = true;
        };
        buttons.Children.Add(cancel);
        buttons.Children.Add(save);

        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(row);
        root.Children.Add(buttons);
        Content = root;

        _style.SelectionChanged += (_, _) => Draw();
        _company.TextChanged += (_, _) => Draw();
        _turn.ValueChanged += (_, _) => Draw();
        Draw();
    }

    /// <summary>
    /// The arrow as a sheet draws it: the same lines and lettering, at 125 pixels to the inch - large enough that the
    /// company name is drawn at its own size rather than held up to the smallest readable one, which in a small
    /// preview made it wider than the disc it sits in.
    /// </summary>
    private void Draw()
    {
        _preview.Children.Clear();
        if (_style.SelectedItem is not ComboBoxItem { Tag: NorthArrowStyle style }) return;
        var d = new SheetDrawing();
        NorthArrows.Draw(d, new Vec2(1.2, 1.1), _turn.Value, style, _company.Text, 0.75);
        const double k = 125;
        Point S(Vec2 v) => new(v.X * k, _preview.Height - v.Y * k);
        var ink = new SolidColorBrush(Color.FromRgb(0x2A, 0x2E, 0x35));
        foreach (var l in d.Lines)
        {
            var g = (byte)(l.Gray * 255);
            var brush = l.Gray > 0 ? new SolidColorBrush(Color.FromRgb(g, g, g)) : ink;
            var poly = new Polyline { Stroke = brush, StrokeThickness = Math.Max(0.6, l.Weight), Fill = l.Filled ? brush : null };
            foreach (var q in l.Points) poly.Points.Add(S(q));
            if (l.Closed && l.Points.Count > 0) poly.Points.Add(S(l.Points[0]));
            _preview.Children.Add(poly);
        }
        foreach (var t in d.Texts)
        {
            var tb = new TextBlock { Text = t.Text, FontSize = Math.Max(5, t.Size / 72 * k), FontWeight = t.Bold ? FontWeights.Bold : FontWeights.Normal, Foreground = ink };
            tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var at = S(t.At);
            // At is the middle of the baseline: the text sits above it, centred.
            Canvas.SetLeft(tb, at.X - tb.DesiredSize.Width / 2);
            Canvas.SetTop(tb, at.Y - tb.DesiredSize.Height * 0.8);
            tb.RenderTransform = new RotateTransform(-t.Angle, tb.DesiredSize.Width / 2, tb.DesiredSize.Height * 0.8);
            _preview.Children.Add(tb);
        }
    }
}
