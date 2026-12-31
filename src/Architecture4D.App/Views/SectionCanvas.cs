using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Architecture4D.Core.Views;

namespace Architecture4D.App.Views;

/// <summary>
/// Draws a wall profile or section (<see cref="SectionDrawing"/>) fitted to its size, on white like
/// a printed detail, whatever the theme.
/// </summary>
public sealed class SectionCanvas : FrameworkElement
{
    private SectionDrawing? _drawing;
    private readonly Dictionary<string, Brush> _brushes = new();

    public SectionDrawing? Drawing
    {
        get => _drawing;
        set { _drawing = value; InvalidateVisual(); }
    }

    /// <summary>Largest scale used, pixels per inch, so a short profile is not blown up.</summary>
    public double MaxScale { get; set; } = 14;

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.White, new Pen(new SolidColorBrush(Color.FromRgb(0xC8, 0xC8, 0xC8)), 1), new Rect(0, 0, ActualWidth, ActualHeight));
        var d = _drawing;
        if (d == null || d.Items.Count == 0 || ActualWidth < 10 || ActualHeight < 10) return;
        const double pad = 8;
        double w = d.MaxX - d.MinX, h = d.MaxY - d.MinY;
        if (w <= 0 || h <= 0) return;
        double s = Math.Min(MaxScale, Math.Min((ActualWidth - 2 * pad) / w, (ActualHeight - 2 * pad) / h));
        double ox = (ActualWidth - w * s) / 2, oy = (ActualHeight - h * s) / 2;
        Point P(double x, double y) => new(ox + (x - d.MinX) * s, oy + (d.MaxY - y) * s);
        double textScale = Math.Clamp(s / 7.2, 0.75, 1.6);
        var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var bold = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        dc.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight)));
        foreach (var item in d.Items)
        {
            switch (item)
            {
                case SectionRect r:
                    var a = P(Math.Min(r.X0, r.X1), Math.Max(r.Y0, r.Y1));
                    var b = P(Math.Max(r.X0, r.X1), Math.Min(r.Y0, r.Y1));
                    dc.DrawRectangle(BrushFor(r.Fill), new Pen(BrushFor(r.Stroke), 0.6), new Rect(a, b));
                    break;
                case SectionLine l:
                    var pen = new Pen(BrushFor(l.Stroke), l.Weight);
                    if (l.Dashed) pen.DashStyle = new DashStyle(new double[] { 3, 2 }, 0);
                    dc.DrawLine(pen, P(l.X0, l.Y0), P(l.X1, l.Y1));
                    break;
                case SectionText t:
                    var ft = new FormattedText(t.Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, t.Bold ? bold : typeface,
                                               t.Size * 1.25 * textScale, Brushes.Black, dpi);
                    var at = P(t.X, t.Y);
                    double x = t.Anchor switch { Core.Views.TextAnchor.Right => at.X - ft.Width, Core.Views.TextAnchor.Center => at.X - ft.Width / 2, _ => at.X };
                    dc.DrawText(ft, new Point(x, at.Y - ft.Height / 2));
                    break;
            }
        }
        dc.Pop();
    }

    private Brush BrushFor(string hex)
    {
        if (_brushes.TryGetValue(hex, out var b)) return b;
        try { b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); }
        catch (FormatException) { b = Brushes.LightGray; }
        b.Freeze();
        return _brushes[hex] = b;
    }
}
