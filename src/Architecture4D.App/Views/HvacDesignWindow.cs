using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Architecture4D.Core.Mep;

namespace Architecture4D.App.Views;

/// <summary>
/// The design conditions for the heating and cooling loads, one field for each setting, laid out from the
/// settings themselves so a new setting appears without changing the window. OK returns the edited copy.
/// </summary>
public sealed class HvacDesignWindow : Window
{
    private readonly Dictionary<PropertyInfo, TextBox> _boxes = new();
    public HvacDesign Result { get; }

    public HvacDesignWindow(HvacDesign current)
    {
        Result = new HvacDesign();
        foreach (var pr in typeof(HvacDesign).GetProperties()) pr.SetValue(Result, pr.GetValue(current));
        Title = "Heating and Cooling Design Conditions";
        Width = 520; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        Brush B(string k, Color c) => Application.Current?.TryFindResource(k) as Brush ?? new SolidColorBrush(c);
        Background = B("WindowBrush", Color.FromRgb(0x23, 0x27, 0x2D));
        Foreground = B("TextBrush", Color.FromRgb(0xE8, 0xEC, 0xF0));
        var grid = new Grid { Margin = new Thickness(14) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
        int row = 0;
        foreach (var pr in typeof(HvacDesign).GetProperties().Where(x => x.PropertyType == typeof(double)))
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = new TextBlock { Text = pr.GetCustomAttribute<DescriptionAttribute>()?.Description ?? pr.Name, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 8, 3), TextWrapping = TextWrapping.Wrap, Foreground = Foreground };
            var box = new TextBox { Text = ((double)pr.GetValue(Result)!).ToString("0.###", CultureInfo.InvariantCulture), Margin = new Thickness(0, 3, 0, 3) };
            System.Windows.Automation.AutomationProperties.SetName(box, label.Text);
            Grid.SetRow(label, row); Grid.SetRow(box, row); Grid.SetColumn(box, 1);
            grid.Children.Add(label); grid.Children.Add(box);
            _boxes[pr] = box;
            row++;
        }
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var ok = new Button { Content = "OK", Width = 80, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Cancel", Width = 80, IsCancel = true };
        ok.Click += (_, _) =>
        {
            foreach (var (pr, box) in _boxes)
            {
                if (!double.TryParse(box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && !double.TryParse(box.Text, out v))
                { MessageBox.Show(this, $"\"{box.Text}\" is not a number.", Title); box.Focus(); return; }
                pr.SetValue(Result, v);
            }
            DialogResult = true;
        };
        buttons.Children.Add(ok); buttons.Children.Add(cancel);
        Grid.SetRow(buttons, row); Grid.SetColumnSpan(buttons, 2);
        grid.Children.Add(buttons);
        Content = grid;
    }
}
