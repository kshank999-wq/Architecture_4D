using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Architecture4D.Core.Model;

namespace Architecture4D.App;

/// <summary>
/// The layer selector beside Plan, 3D and Sheet, as Civil Survey 4D has: every architectural layer (walls,
/// doors, ceilings, ceiling joists, roofs, the structure above, furniture, site, annotation...) to turn on and
/// off in the plan, the 3D view and the sheets. Saved with the project; each change is one undo step.
/// </summary>
public partial class MainWindow
{
    private ToggleButton? _layersButton;
    private Popup? _layersPopup;

    private void BuildLayersMenu()
    {
        // the view tabs go into a grid with the button over their header row, just after the last tab
        if (ViewTabs.Parent is not DockPanel dock) return;
        int at = dock.Children.IndexOf(ViewTabs);
        dock.Children.Remove(ViewTabs);
        var grid = new Grid();
        grid.Children.Add(ViewTabs);
        _layersButton = new ToggleButton
        {
            Content = "Layers ▾", FontSize = 11.5, Padding = new Thickness(10, 2, 10, 2), Height = 24,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(160, 2, 0, 0),
            ToolTip = "Layers: turn walls, doors, ceilings, ceiling joists, the structure above, furniture, site and annotation on and off in the plan, 3D and sheets",
            Foreground = (Brush)FindResource("TextBrush"), Background = (Brush)FindResource("ChromeHighBrush"), BorderBrush = (Brush)FindResource("BorderBrush"),
        };
        _layersPopup = new Popup { PlacementTarget = _layersButton, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true };
        _layersButton.Checked += (_, _) => { FillLayersMenu(); _layersPopup.IsOpen = true; };
        _layersButton.Unchecked += (_, _) => _layersPopup.IsOpen = false;
        _layersPopup.Closed += (_, _) => _layersButton.IsChecked = false;
        grid.Children.Add(_layersButton);
        grid.Children.Add(_layersPopup);
        dock.Children.Insert(at, grid);
        ViewTabs.LayoutUpdated += (_, _) =>
        {
            // sit just after the last tab's header
            if (ViewTabs.Items.Count == 0 || ViewTabs.ItemContainerGenerator.ContainerFromIndex(ViewTabs.Items.Count - 1) is not TabItem last || !last.IsLoaded) return;
            double right = last.TranslatePoint(new Point(last.ActualWidth, 0), ViewTabs).X + 10;
            if (Math.Abs(_layersButton.Margin.Left - right) > 0.5) _layersButton.Margin = new Thickness(right, 2, 0, 0);
        };
    }

    private void FillLayersMenu()
    {
        if (_layersPopup == null) return;
        var p = _doc.Project;
        var panel = new StackPanel { Margin = new Thickness(10, 8, 10, 8) };
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        Button B(string text, Action click)
        {
            var b = new Button { Content = text, FontSize = 11, Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(0, 0, 6, 0) };
            b.Click += (_, _) => { click(); FillLayersMenu(); };
            bar.Children.Add(b);
            return b;
        }
        B("All on", () => SetLayers(DrawingLayers.All.Select(l => l.Name), true));
        B("All off", () => SetLayers(DrawingLayers.All.Select(l => l.Name), false));
        B("Floor plan", () => { SetLayers(DrawingLayers.All.Select(l => l.Name), true); SetLayers(new[] { DrawingLayers.CeilingFraming, DrawingLayers.StructureAbove }, false); });
        B("Framing plan", () => { SetLayers(DrawingLayers.All.Select(l => l.Name), false); SetLayers(new[] { "A-WALL", "S-COLS", "S-BEAM", DrawingLayers.CeilingFraming, DrawingLayers.StructureAbove, DrawingLayers.Grids, DrawingLayers.Notes, DrawingLayers.Dimensions }, true); });
        panel.Children.Add(bar);
        foreach (var group in DrawingLayers.All.GroupBy(l => l.Group))
        {
            panel.Children.Add(new TextBlock { Text = group.Key, FontWeight = FontWeights.SemiBold, FontSize = 11, Margin = new Thickness(0, 6, 0, 2), Foreground = (Brush)FindResource("TextSubtleBrush") });
            foreach (var layer in group)
            {
                var cb = new CheckBox
                {
                    IsChecked = p.LayerShown(layer.Name), FontSize = 11.5, Margin = new Thickness(4, 1, 0, 1), Foreground = (Brush)FindResource("TextBrush"),
                    Content = new TextBlock { Text = $"{layer.Name,-12}  {layer.Description}", FontFamily = new FontFamily("Consolas"), Foreground = (Brush)FindResource("TextBrush") },
                };
                var name = layer.Name;
                cb.Click += (_, _) => SetLayers(new[] { name }, cb.IsChecked == true);
                panel.Children.Add(cb);
            }
        }
        _layersPopup.Child = new Border
        {
            Background = (Brush)FindResource("PanelBrush"), BorderBrush = (Brush)FindResource("BorderBrush"), BorderThickness = new Thickness(1),
            Child = new ScrollViewer { Content = panel, MaxHeight = 560, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
        };
    }

    /// <summary>Turns layers on or off, as one undo step.</summary>
    private void SetLayers(IEnumerable<string> names, bool on)
    {
        var list = names.ToList();
        bool changes = list.Any(n => _doc.Project.LayerShown(n) != on);
        if (!changes) return;
        _doc.Edit(on ? $"layers on" : $"layers off", p =>
        {
            foreach (var n in list) { if (on) p.LayersOff.Remove(n); else p.LayersOff.Add(n); }
        });
        _model3DStale = true;
        RefreshAll();
        Status(list.Count == 1 ? $"{list[0]} {(on ? "on" : "off")}" : $"{list.Count} layers {(on ? "on" : "off")}");
    }

    /// <summary>LAYERS: opens the selector; LAYERS OFF A-FURN A-EQPM, LAYERS ON ALL.</summary>
    private void RunLayers(string[] args)
    {
        if (args.Length == 0)
        {
            if (_layersButton != null) _layersButton.IsChecked = true;
            Log("layers off: " + (_doc.Project.LayersOff.Count == 0 ? "none" : string.Join(", ", _doc.Project.LayersOff.OrderBy(x => x))));
            return;
        }
        bool on = !args[0].Equals("OFF", StringComparison.OrdinalIgnoreCase);
        var names = args.Skip(1).ToList();
        if (names.Count == 0 || names.Any(n => n.Equals("ALL", StringComparison.OrdinalIgnoreCase))) names = DrawingLayers.All.Select(l => l.Name).ToList();
        var unknown = names.Where(n => !DrawingLayers.All.Any(l => l.Name.Equals(n, StringComparison.OrdinalIgnoreCase))).ToList();
        if (unknown.Count > 0) { Log($"no layer {string.Join(", ", unknown)}; the layers are {string.Join(", ", DrawingLayers.All.Select(l => l.Name))}"); return; }
        SetLayers(names.Select(n => DrawingLayers.All.First(l => l.Name.Equals(n, StringComparison.OrdinalIgnoreCase)).Name), on);
    }
}
