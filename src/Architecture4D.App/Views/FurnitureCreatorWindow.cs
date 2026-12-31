using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Architecture4D.Core.Families;
using Architecture4D.Core.Interiors;
using Architecture4D.Core.Model;
using Architecture4D.Core.Units;

namespace Architecture4D.App.Views;

/// <summary>
/// Custom furniture and millwork on the fly (ID-03): pick a template, type sizes and materials, see
/// it in 3D, and add it to the project as an ordinary parametric family that schedules, exports and
/// can be re-sized later from its type parameters. Families are validated before they are added.
/// </summary>
public sealed class FurnitureCreatorWindow : Window
{
    private readonly MainWindow _main;
    private readonly Document _doc;
    private readonly ComboBox _template = new() { ItemsSource = new[] { "Table", "Built-in shelving / media wall", "Banquette" }, SelectedIndex = 0 };
    private readonly TextBox _name = new() { Text = "Custom Table" };
    private readonly TextBox _length = new() { Text = "72\"" };
    private readonly TextBox _depth = new() { Text = "36\"" };
    private readonly TextBox _height = new() { Text = "30\"" };
    private readonly TextBox _bays = new() { Text = "3" };
    private readonly TextBox _shelves = new() { Text = "4" };
    private readonly ComboBox _material = new();
    private readonly ComboBox _material2 = new();
    private readonly CheckBox _doors = new() { Content = "Doors on the lower section", IsChecked = true };
    private readonly TextBlock _message = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    private readonly ModelView _preview = new() { MinHeight = 320 };
    private FamilyDefinition? _built;

    public FurnitureCreatorWindow(MainWindow owner, Document doc)
    {
        _main = owner;
        _doc = doc;
        Owner = owner;
        Title = "Furniture & Millwork Creator";
        Width = 980; Height = 600;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (Brush)owner.FindResource("PanelBrush");
        Foreground = (Brush)owner.FindResource("TextBrush");

        var mats = doc.Project.Materials.Select(m => m.Name).OrderBy(n => n).ToList();
        _material.ItemsSource = mats; _material.SelectedItem = "Wood - Oak";
        _material2.ItemsSource = mats; _material2.SelectedItem = "Wood - Walnut";

        var form = new StackPanel { Margin = new Thickness(12), Width = 300 };
        void Field(string label, UIElement c)
        {
            form.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 8, 0, 2), Foreground = (Brush)owner.FindResource("TextSubtleBrush") });
            form.Children.Add(c);
        }
        Field("Template", _template);
        Field("Component name", _name);
        Field("Length / width", _length);
        Field("Depth", _depth);
        Field("Height", _height);
        Field("Bays across (built-in)", _bays);
        Field("Shelves per bay (built-in)", _shelves);
        Field("Main material", _material);
        Field("Second material (legs, base)", _material2);
        form.Children.Add(_doors);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        var preview = new Button { Content = "Preview", Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 8, 0) };
        var add = new Button { Content = "Add to project and place", Padding = new Thickness(12, 4, 12, 4), IsDefault = true };
        buttons.Children.Add(preview); buttons.Children.Add(add);
        form.Children.Add(buttons);
        form.Children.Add(_message);

        _template.SelectionChanged += (_, _) =>
        {
            (string n, string l, string d, string h) = _template.SelectedIndex switch
            {
                1 => ("Custom Built-in", "96\"", "16\"", "96\""),
                2 => ("Custom Banquette", "72\"", "22\"", "36\""),
                _ => ("Custom Table", "72\"", "36\"", "30\""),
            };
            _name.Text = n; _length.Text = l; _depth.Text = d; _height.Text = h;
            if (_template.SelectedIndex == 1) _material.SelectedItem = "Melamine - White";
            if (_template.SelectedIndex == 2) _material.SelectedItem = mats.FirstOrDefault(m => m.StartsWith("Fabric")) ?? _material.SelectedItem;
            Build();
        };
        preview.Click += (_, _) => Build();
        add.Click += (_, _) => AddToProject();

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Grid.SetColumn(_preview, 1);
        grid.Children.Add(_preview);
        Content = grid;
        Loaded += (_, _) => Build();
    }

    private bool Build()
    {
        _built = null;
        var units = _doc.Project.Units;
        string Len(TextBox t) => Length.TryParse(t.Text, units, out var f)
            ? FormattableString.Invariant($"{f * 12:0.###}\"")
            : throw new FormatException($"'{t.Text}' is not a length");
        try
        {
            string name = _name.Text.Trim();
            if (name.Length == 0) throw new FormatException("give the component a name");
            if (!int.TryParse(_bays.Text, out int bays) || bays < 1 || bays > 20) throw new FormatException("bays must be 1 to 20");
            if (!int.TryParse(_shelves.Text, out int shelves) || shelves < 0 || shelves > 20) throw new FormatException("shelves must be 0 to 20");
            string m1 = _material.SelectedItem as string ?? "Wood - Oak", m2 = _material2.SelectedItem as string ?? "Wood - Walnut";
            _built = _template.SelectedIndex switch
            {
                1 => FurnitureCreator.BuiltIn(name, Len(_length), Len(_height), Len(_depth), bays, shelves, m1, _doors.IsChecked == true),
                2 => FurnitureCreator.Banquette(name, Len(_length), Len(_depth), m1),
                _ => FurnitureCreator.Table(name, Len(_length), Len(_depth), Len(_height), m1, m2),
            };
            // show it on its own in a throwaway project
            var p = Project.CreateNew("preview");
            p.Families.Add(_built);
            var fi = FamilyInstance.Create(p, _built.Name, _built.Types.Keys.First());
            fi.LevelId = p.Levels[0].Id;
            p.Elements.Add(fi);
            var doc = new Document(p);
            doc.RegenerateAll();
            _preview.Show(doc);
            _preview.ZoomExtents(doc);
            var cut = doc.Geometry(fi).CutList;
            _message.Foreground = (Brush)_main.FindResource("TextSubtleBrush");
            _message.Text = $"{cut.Count} parts. Parameters: {string.Join(", ", _built.Parameters.Select(x => x.Name))}.";
            return true;
        }
        catch (Exception e) when (e is FormatException or InvalidOperationException)
        {
            _message.Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0x60, 0x4E));
            _message.Text = e.Message;
            return false;
        }
    }

    private void AddToProject()
    {
        if (!Build() || _built == null) return;
        var fam = _built;
        if (_doc.Project.Families.Any(f => f.Name == fam.Name) &&
            MessageBox.Show(this, $"Replace the project component '{fam.Name}'? Placed copies take the new design.", Title, MessageBoxButton.OKCancel) != MessageBoxResult.OK)
            return;
        _doc.Edit($"create component {fam.Name}", p =>
        {
            p.Families.RemoveAll(f => f.Name == fam.Name);
            p.Families.Add(fam);
        });
        Close();
        _main.StartPlacing(fam.Name);
    }
}
