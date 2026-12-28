using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Architecture4D.Core.Details;
using Architecture4D.Core.Model;
using Microsoft.Win32;
using Point = System.Windows.Point;

namespace Architecture4D.App.Views;

/// <summary>A detail's linework and notes drawn to fit, black on white like the sheet it goes on.</summary>
public sealed class DetailCanvas : FrameworkElement
{
    private Detail? _detail;
    public Detail? Detail { get => _detail; set { _detail = value; InvalidateVisual(); } }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (_detail == null || ActualWidth < 10 || ActualHeight < 10) return;
        var (x0, y0, x1, y1) = _detail.Extents();
        double m = 14, k = Math.Min((ActualWidth - 2 * m) / Math.Max(1e-6, x1 - x0), (ActualHeight - 2 * m) / Math.Max(1e-6, y1 - y0));
        double ox = (ActualWidth - (x1 - x0) * k) / 2, oy = (ActualHeight - (y1 - y0) * k) / 2;
        Point P(double x, double y) => new(ox + (x - x0) * k, ActualHeight - oy - (y - y0) * k);
        // paper points to screen: the detail's scale in real inches per point, times k
        double pt = _detail.FeetPerInch * 12 / 72 * k;
        var pens = new Dictionary<(double, bool), Pen>();
        foreach (var l in _detail.Lines)
        {
            var key = (l.Weight, l.Dashed);
            if (!pens.TryGetValue(key, out var pen))
            {
                pen = new Pen(Brushes.Black, Math.Max(0.5, l.Weight * pt * 0.9));
                if (l.Dashed) pen.DashStyle = DashStyles.Dash;
                pen.Freeze();
                pens[key] = pen;
            }
            dc.DrawLine(pen, P(l.X0, l.Y0), P(l.X1, l.Y1));
        }
        var face = new Typeface("Arial");
        var bold = new Typeface(new FontFamily("Arial"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        foreach (var t in _detail.Texts)
        {
            double size = Math.Max(4, t.Size * pt);
            var ft = new FormattedText(t.Text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, t.Bold ? bold : face, size, Brushes.Black, dpi);
            var at = P(t.X, t.Y);
            double x = t.Anchor switch { Core.Views.TextAnchor.Right => at.X - ft.Width, Core.Views.TextAnchor.Center => at.X - ft.Width / 2, _ => at.X };
            dc.DrawText(ft, new Point(x, at.Y - ft.Baseline));
        }
    }
}

/// <summary>
/// The details library (DETAILS): the project's details, the standard details (wall sections of every wall
/// type, footings, floor framing, connections, eave, ceiling, head, sill, jamb, threshold, stair) and the office
/// library folder. Add to the project (and to the detail sheets), save to the library, export DXF, SVG or a picture.
/// </summary>
public sealed class DetailsWindow : Window
{
    private readonly Func<Project> _project;
    private readonly Action<Detail> _addToProject;
    private readonly Action<Detail> _placeOnSheet;
    private readonly Action<Detail> _removeFromProject;
    private readonly Action<bool> _setAuto;
    private readonly Action<Detail, string> _savePicture;
    private readonly TreeView _tree = new() { Width = 330 };
    private readonly DetailCanvas _canvas = new();
    private readonly TextBlock _info = new() { Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
    private Detail? _selected;
    private bool _selectedInProject;

    public DetailsWindow(Window owner, Func<Project> project, Action<Detail> addToProject, Action<Detail> placeOnSheet, Action<Detail> removeFromProject, Action<bool> setAuto, Action<Detail, string> savePicture)
    {
        Owner = owner;
        _project = project; _addToProject = addToProject; _placeOnSheet = placeOnSheet; _removeFromProject = removeFromProject; _setAuto = setAuto; _savePicture = savePicture;
        Title = "Details Library";
        Width = 1200; Height = 820;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (Brush)owner.FindResource("PanelBrush");
        Foreground = (Brush)owner.FindResource("TextBrush");
        _tree.Background = (Brush)owner.FindResource("WindowBrush");
        _tree.Foreground = Foreground;
        _tree.SelectedItemChanged += (_, _) =>
        {
            if (_tree.SelectedItem is TreeViewItem { Tag: (Detail d, bool inProject) }) Select(d, inProject);
        };

        var auto = new CheckBox
        {
            Content = "Put details on the detail sheets (A-501...) as they are added", IsChecked = project().AutoDetailSheets,
            Foreground = Foreground, Margin = new Thickness(0, 0, 0, 8),
        };
        auto.Click += (_, _) => setAuto(auto.IsChecked == true);
        var import = new Button { Content = "Import detail file…", Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, 0, 0, 8), HorizontalAlignment = HorizontalAlignment.Left };
        import.Click += (_, _) =>
        {
            var dlg = new OpenFileDialog { Filter = "Architecture 4D detail|*" + DetailFiles.Extension, Multiselect = true };
            if (dlg.ShowDialog(this) != true) return;
            foreach (var f in dlg.FileNames)
                try { var d = DetailFiles.FromJson(File.ReadAllText(f)); d.Source = "Imported: " + Path.GetFileName(f); _addToProject(d); }
                catch (Exception ex) { MessageBox.Show(this, $"{Path.GetFileName(f)}: {ex.Message}", "Import detail"); }
            Fill();
        };

        var left = new DockPanel { Margin = new Thickness(10) };
        var top = new StackPanel();
        top.Children.Add(auto); top.Children.Add(import);
        DockPanel.SetDock(top, Dock.Top);
        left.Children.Add(top);
        left.Children.Add(_tree);

        var right = new DockPanel { Margin = new Thickness(0, 10, 10, 10) };
        var bottom = new StackPanel();
        bottom.Children.Add(_info);
        bottom.Children.Add(_buttons);
        DockPanel.SetDock(bottom, Dock.Bottom);
        right.Children.Add(bottom);
        right.Children.Add(new Border { BorderBrush = (Brush)owner.FindResource("BorderBrush"), BorderThickness = new Thickness(1), Child = _canvas });

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(right, 1);
        grid.Children.Add(left); grid.Children.Add(right);
        Content = grid;
        Fill();
    }

    private void Fill()
    {
        var p = _project();
        _tree.Items.Clear();
        TreeViewItem Group(string name, IEnumerable<(Detail d, bool inProject)> items, bool open)
        {
            var g = new TreeViewItem { Header = name, IsExpanded = open, Foreground = Foreground, FontWeight = FontWeights.SemiBold };
            foreach (var (d, inProject) in items)
                g.Items.Add(new TreeViewItem { Header = d.Name, Tag = (d, inProject), Foreground = Foreground, FontWeight = FontWeights.Normal, ToolTip = $"{d.Category} · {d.ScaleName} · {d.Source}" });
            return g;
        }
        _tree.Items.Add(Group($"In this project ({p.Details.Count})", p.Details.Select(d => (d, true)), true));
        var standard = StandardDetails.All(p);
        var std = new TreeViewItem { Header = $"Standard details ({standard.Count})", IsExpanded = true, Foreground = Foreground, FontWeight = FontWeights.SemiBold };
        foreach (var cat in StandardDetails.Categories)
        {
            var these = standard.Where(d => d.Category == cat).ToList();
            if (these.Count > 0) std.Items.Add(Group(cat, these.Select(d => (d, false)), cat != StandardDetails.WallSections));
        }
        _tree.Items.Add(std);
        var lib = DetailFiles.Library();
        _tree.Items.Add(Group($"Office library ({lib.Count})", lib.Select(d => (d, false)), lib.Count > 0));
        if (_selected != null && !_selectedInProject) Select(_selected, false);
        else if (p.Details.Count > 0) Select(p.Details[0], true);
        else if (standard.Count > 0) Select(standard[0], false);
    }

    private void Select(Detail d, bool inProject)
    {
        _selected = d; _selectedInProject = inProject;
        _canvas.Detail = d;
        var p = _project();
        var on = p.Sheets.Where(s => s.Viewports.Any(v => v.DetailId == d.Id)).Select(s => s.Number).ToList();
        _info.Text = $"{d.Name}\n{d.Category} · {d.ScaleName} · {d.Source}" + (inProject ? on.Count > 0 ? $" · on sheet {string.Join(", ", on)}" : " · not on a sheet yet" : "");
        _buttons.Children.Clear();
        Button B(string text, Action click)
        {
            var b = new Button { Content = text, Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 8, 0) };
            b.Click += (_, _) => click();
            _buttons.Children.Add(b);
            return b;
        }
        if (!inProject) B("Add to project", () => { _addToProject(d.Copy()); Fill(); });
        else
        {
            if (on.Count == 0) B("Place on detail sheet", () => { _placeOnSheet(d); Select(d, true); });
            B("Remove from project", () => { _removeFromProject(d); _selected = null; Fill(); });
        }
        B("Save to office library", () =>
        {
            var path = DetailFiles.Save(d);
            MessageBox.Show(this, $"Saved to {path}", "Details library");
            Fill();
        });
        B("Export…", () => Export(d));
    }

    private void Export(Detail d)
    {
        var dlg = new SaveFileDialog
        {
            Filter = "AutoCAD DXF linework|*.dxf|SVG drawing|*.svg|PNG picture|*.png|JPEG picture|*.jpg|Architecture 4D detail|*" + DetailFiles.Extension,
            FileName = Path.GetFileNameWithoutExtension(DetailFiles.FileName(d)),
        };
        if (dlg.ShowDialog(this) != true) return;
        DetailExportTo(d, dlg.FileName, _savePicture);
    }

    /// <summary>Writes a detail by the file's extension: DXF, SVG, a picture or a detail file.</summary>
    public static void DetailExportTo(Detail d, string path, Action<Detail, string> savePicture)
    {
        switch (Path.GetExtension(path).ToLowerInvariant())
        {
            case ".dxf": File.WriteAllText(path, DetailExport.Dxf(d)); break;
            case ".svg": File.WriteAllText(path, DetailExport.Svg(d)); break;
            case ".png": case ".jpg": case ".jpeg": savePicture(d, path); break;
            default: File.WriteAllText(path, DetailFiles.ToJson(d)); break;
        }
    }
}
