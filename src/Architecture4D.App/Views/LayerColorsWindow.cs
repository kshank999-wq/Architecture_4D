using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Architecture4D.Core.Model;

namespace Architecture4D.App.Views;

/// <summary>
/// Wall Builder ▸ Layer colours: the colour each kind of layer is shown in — in a wall's
/// Properties cutaway, its check boxes and the wall builder's drawings. Kept for this person on
/// this computer.
/// </summary>
public sealed class LayerColorsWindow : Window
{
    private static readonly string[] Palette =
    {
        "#D8A85E", "#B9813F", "#8FA05A", "#F4A6B8", "#F2D23C", "#E8DCC0", "#B4533A", "#3FA7A0",
        "#2F6FD6", "#9C5BD0", "#E6E8EB", "#7E8790", "#8EC6E8", "#CFF2FF", "#A7A49D", "#E0573D",
    };

    public LayerColorsWindow(Window owner, Action saved)
    {
        Owner = owner;
        Title = "Layer Colours";
        Width = 460; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        Background = (Brush)owner.FindResource("PanelBrush");
        Foreground = (Brush)owner.FindResource("TextBrush");
        var edited = new Dictionary<LayerKind, string>(LayerColors.Current.Colors);

        var panel = new StackPanel { Margin = new Thickness(14) };
        panel.Children.Add(new TextBlock { Text = "The colour each kind of layer is shown in, so the framing, waterproofing, stucco and paint are easy to tell apart. Click a swatch to pick, or type a colour (#RRGGBB).", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        var rows = new Dictionary<LayerKind, (Border chip, TextBox hex)>();
        foreach (LayerKind k in Enum.GetValues<LayerKind>())
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var chip = new Border { Width = 22, Height = 18, BorderBrush = Brushes.Black, BorderThickness = new Thickness(0.6), CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 8, 0), Cursor = System.Windows.Input.Cursors.Hand };
            var hex = new TextBox { Width = 80, Text = edited[k] };
            DockPanel.SetDock(chip, Dock.Left);
            DockPanel.SetDock(hex, Dock.Right);
            row.Children.Add(chip);
            row.Children.Add(hex);
            row.Children.Add(new TextBlock { Text = LayerColors.Label(k), VerticalAlignment = VerticalAlignment.Center });
            panel.Children.Add(row);
            rows[k] = (chip, hex);
            void Paint() { if (TryBrush(edited[k]) is { } b) chip.Background = b; }
            Paint();
            hex.LostFocus += (_, _) =>
            {
                var t = hex.Text.Trim();
                if (!t.StartsWith('#')) t = "#" + t;
                if (TryBrush(t) != null && t.Length == 7) { edited[k] = t.ToUpperInvariant(); Paint(); }
                hex.Text = edited[k];
            };
            chip.MouseLeftButtonUp += (_, _) =>
            {
                var menu = new ContextMenu();
                var wrap = new WrapPanel { Width = 8 * 26 };
                foreach (var c in Palette)
                {
                    var pick = new Border { Width = 22, Height = 22, Margin = new Thickness(2), Background = TryBrush(c), BorderBrush = Brushes.Black, BorderThickness = new Thickness(0.5), Cursor = System.Windows.Input.Cursors.Hand };
                    pick.MouseLeftButtonUp += (_, _) => { edited[k] = c; hex.Text = c; Paint(); menu.IsOpen = false; };
                    wrap.Children.Add(pick);
                }
                menu.Items.Add(new MenuItem { Header = wrap, StaysOpenOnClick = true });
                menu.PlacementTarget = chip;
                menu.IsOpen = true;
            };
        }
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var reset = new Button { Content = "Defaults", Padding = new Thickness(12, 3, 12, 3), Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(12, 3, 12, 3), Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
        var save = new Button { Content = "Save", Padding = new Thickness(12, 3, 12, 3), IsDefault = true };
        reset.Click += (_, _) =>
        {
            foreach (var (k, v) in LayerColors.Defaults()) { edited[k] = v; rows[k].hex.Text = v; rows[k].chip.Background = TryBrush(v); }
        };
        save.Click += (_, _) =>
        {
            var c = new LayerColors { Colors = edited };
            try { c.Save(); } catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { MessageBox.Show(this, "Couldn't save the colours: " + ex.Message); return; }
            saved();
            Close();
        };
        buttons.Children.Add(reset); buttons.Children.Add(cancel); buttons.Children.Add(save);
        panel.Children.Add(buttons);
        Content = panel;
    }

    private static Brush? TryBrush(string hex)
    {
        try { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b; }
        catch (FormatException) { return null; }
    }
}
