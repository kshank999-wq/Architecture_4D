using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Architecture4D.Core.Model;
using Architecture4D.Core.Views;

namespace Architecture4D.App.Views;

/// <summary>
/// The wall builder (WALL-01, WALL-03): choose the frame (wood or steel studs, block or concrete),
/// its size and spacing and what it sits on, then build out from it — sheathing, waterproofing,
/// insulation, lath and stucco, brick, siding, drywall, tile and coats of paint — each at its real
/// thickness, with the section drawn as it is built. Saves a wall type that walls are drawn with.
/// </summary>
public sealed class WallBuilderWindow : Window
{
    /// <summary>What to do with the type once it is saved.</summary>
    public enum Then { Nothing, ApplyToSelection, DrawWalls }

    private readonly Document _doc;
    private readonly Action<string, Then> _saved;
    private WallSpec _spec;
    private bool _loading;

    private readonly ComboBox _preset = new();
    private readonly TextBox _name = new();
    private readonly ComboBox _system = new() { ItemsSource = new[] { "Wood studs", "Steel studs", "Concrete block (CMU)", "Cast-in-place concrete" } };
    private readonly ComboBox _size = new();
    private readonly ComboBox _spacing = new();
    private readonly ComboBox _tops = new() { ItemsSource = new[] { "Single top plate", "Double top plate" } };
    private readonly ComboBox _base = new() { ItemsSource = new[] { "Slab on grade (PT sill, anchor bolts)", "Raised floor over a crawl space (stem wall)", "Floor of the storey below" } };
    private readonly ComboBox _cavity = new();
    private readonly TextBox _core = new();
    private readonly LayerList _exterior, _interior;
    private readonly TextBlock _total = new() { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _message = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
    private readonly SectionCanvas _section = new() { MaxScale = 9 };
    private readonly SectionCanvas _profile = new() { MaxScale = 9, Height = 170 };
    private readonly StackPanel _studRows = new(), _coreRows = new();

    public WallBuilderWindow(Window owner, Document doc, AssemblyType? start, Action<string, Then> saved)
    {
        _doc = doc;
        _saved = saved;
        Owner = owner;
        Title = "Wall Builder";
        Width = 1240; Height = 860;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (Brush)owner.FindResource("PanelBrush");
        Foreground = (Brush)owner.FindResource("TextBrush");
        var subtle = (Brush)owner.FindResource("TextSubtleBrush");

        _spec = start != null ? WallBuilder.FromAssembly(start) : WallBuilder.Presets[0].make();
        _exterior = new LayerList(this, WallSide.Exterior, subtle);
        _interior = new LayerList(this, WallSide.Interior, subtle);

        var presets = new List<string> { start != null ? $"This type: {start.Name}" : "Choose a wall to start from…" };
        presets.AddRange(WallBuilder.Presets.Select(p => p.name));
        _preset.ItemsSource = presets;
        _preset.SelectedIndex = 0;
        _cavity.ItemsSource = WallBuilder.Cavities.Select(c => c.label).ToList();

        // ---- left: the form
        var form = new StackPanel { Margin = new Thickness(12, 8, 12, 12) };
        void Label(StackPanel into, string text) => into.Children.Add(new TextBlock { Text = text, Margin = new Thickness(0, 8, 0, 2), Foreground = subtle, FontSize = 11 });
        void Head(string text) => form.Children.Add(new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, FontSize = 13, Margin = new Thickness(0, 14, 0, 0) });
        Label(form, "Start from"); form.Children.Add(_preset);
        Label(form, "Wall type name"); form.Children.Add(_name);

        Head("1  Framing");
        Label(form, "Structure"); form.Children.Add(_system);
        Label(_studRows, "Stud size"); _studRows.Children.Add(_size);
        Label(_studRows, "Spacing on centre"); _studRows.Children.Add(_spacing);
        Label(_studRows, "Top plates"); _studRows.Children.Add(_tops);
        Label(_studRows, "Bottom connection — what the wall sits on"); _studRows.Children.Add(_base);
        Label(_studRows, "Cavity insulation"); _studRows.Children.Add(_cavity);
        form.Children.Add(_studRows);
        Label(_coreRows, "Core thickness"); _coreRows.Children.Add(_core);
        form.Children.Add(_coreRows);

        Head("2  Exterior side — from the outside face in");
        form.Children.Add(_exterior.Panel);
        Head("3  Interior side — from the frame in to the room");
        form.Children.Add(_interior.Panel);
        form.Children.Add(_total);

        var buttons = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        Button B(string text, Then then, bool primary = false)
        {
            var b = new Button { Content = text, Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 8, 6), IsDefault = primary };
            b.Click += (_, _) => Save(then);
            buttons.Children.Add(b);
            return b;
        }
        B("Save wall type", Then.Nothing);
        B("Save and apply to selected walls", Then.ApplyToSelection);
        B("Save and draw walls", Then.DrawWalls, primary: true);
        var prefs = new Button { Content = "Layer colours…", Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 8, 6), ToolTip = "Preferences: the colour each kind of layer is shown in" };
        prefs.Click += (_, _) => new LayerColorsWindow(this, () => Refresh(rename: false)).ShowDialog();
        buttons.Children.Add(prefs);
        form.Children.Add(buttons);
        form.Children.Add(_message);

        // ---- right: section and profile
        var right = new DockPanel { Margin = new Thickness(0, 8, 12, 12) };
        var profileBox = new StackPanel();
        profileBox.Children.Add(new TextBlock { Text = "PROFILE (plan cut, studs at their spacing)", Foreground = subtle, FontSize = 11, Margin = new Thickness(0, 8, 0, 4) });
        profileBox.Children.Add(_profile);
        DockPanel.SetDock(profileBox, Dock.Bottom);
        right.Children.Add(profileBox);
        var sectionHead = new TextBlock { Text = "WALL SECTION (layers shown at a minimum width so thin ones can be seen; sizes are real)", Foreground = subtle, FontSize = 11, Margin = new Thickness(0, 0, 0, 4) };
        DockPanel.SetDock(sectionHead, Dock.Top);
        right.Children.Add(sectionHead);
        right.Children.Add(_section);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(430) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var scroll = new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        grid.Children.Add(scroll);
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);
        Content = grid;

        // ---- wiring
        _preset.SelectionChanged += (_, _) =>
        {
            if (_loading || _preset.SelectedIndex <= 0) return;
            _spec = WallBuilder.Presets[_preset.SelectedIndex - 1].make();
            Load();
        };
        _name.TextChanged += (_, _) => { if (!_loading) { _spec.Name = _name.Text; Refresh(rename: false); } };
        _system.SelectionChanged += (_, _) =>
        {
            if (_loading) return;
            var sys = (FramingSystem)(_system.SelectedIndex + 1);
            _spec.Framing.System = sys;
            if (sys == FramingSystem.WoodStud) { _spec.Framing.Size = "2x6"; _spec.Framing.TopPlates = 2; }
            if (sys == FramingSystem.SteelStud) { _spec.Framing.Size = "362S162-33"; _spec.Framing.TopPlates = 1; }
            if (sys == FramingSystem.Masonry) _spec.CoreInches = 7.625;
            if (sys == FramingSystem.Concrete) _spec.CoreInches = 8;
            Load();
        };
        _size.SelectionChanged += (_, _) => { if (!_loading && _size.SelectedItem is string s) { _spec.Framing.Size = s; Refresh(); } };
        _spacing.SelectionChanged += (_, _) => { if (!_loading && _spacing.SelectedItem is string s) { _spec.Framing.Spacing = double.Parse(s.TrimEnd('"'), CultureInfo.InvariantCulture); Refresh(); } };
        _tops.SelectionChanged += (_, _) => { if (!_loading) { _spec.Framing.TopPlates = _tops.SelectedIndex + 1; Refresh(); } };
        _base.SelectionChanged += (_, _) => { if (!_loading) { _spec.Framing.Base = (BaseConnection)_base.SelectedIndex; Refresh(); } };
        _cavity.SelectionChanged += (_, _) => { if (!_loading && _cavity.SelectedIndex >= 0) { _spec.Cavity = WallBuilder.Cavities[_cavity.SelectedIndex].material; Refresh(); } };
        _core.LostFocus += (_, _) =>
        {
            if (_loading) return;
            if (TryInches(_core.Text, out var inches) && inches > 0.5) { _spec.CoreInches = inches; Refresh(); }
            else _core.Text = WallSection.Inches(_spec.CoreInches);
        };
        Load();
    }

    /// <summary>The spec being built, for the layer lists.</summary>
    internal WallSpec Spec => _spec;

    private void Load()
    {
        _loading = true;
        var f = _spec.Framing;
        _system.SelectedIndex = f.System switch { FramingSystem.SteelStud => 1, FramingSystem.Masonry => 2, FramingSystem.Concrete => 3, _ => 0 };
        bool stud = f.IsStud;
        _studRows.Visibility = stud ? Visibility.Visible : Visibility.Collapsed;
        _coreRows.Visibility = stud ? Visibility.Collapsed : Visibility.Visible;
        var sizes = (f.IsSteel ? FramingSpec.SteelSizes : FramingSpec.WoodSizes).ToList();
        if (!sizes.Contains(f.Size) && f.Size.Length > 0) sizes.Insert(0, f.Size);
        _size.ItemsSource = sizes;
        _size.SelectedItem = f.Size;
        var spacings = FramingSpec.Spacings.Select(s => s.ToString("0.#", CultureInfo.InvariantCulture) + "\"").ToList();
        _spacing.ItemsSource = spacings;
        _spacing.SelectedItem = f.Spacing.ToString("0.#", CultureInfo.InvariantCulture) + "\"";
        _tops.SelectedIndex = Math.Clamp(f.TopPlates, 1, 2) - 1;
        _tops.IsEnabled = !f.IsSteel;
        _base.SelectedIndex = (int)f.Base;
        _cavity.SelectedIndex = Math.Max(0, WallBuilder.Cavities.ToList().FindIndex(c => c.material == _spec.Cavity));
        _core.Text = WallSection.Inches(_spec.CoreInches);
        _name.Text = _spec.Name;
        _loading = false;
        _exterior.Show(_spec.Exterior);
        _interior.Show(_spec.Interior);
        Refresh(rename: false);
    }

    /// <summary>Redraws after a change; a name the builder made follows what the wall now is.</summary>
    internal void Refresh(bool rename = true)
    {
        if (rename && IsSuggested(_name.Text))
        {
            _loading = true;
            _spec.Name = _name.Text = WallBuilder.SuggestName(_spec);
            _loading = false;
        }
        var asm = _spec.Build();
        string Color(string m) => _doc.Project.Material(m)?.Color ?? StandardMaterials.All().FirstOrDefault(x => x.Name == m)?.Color ?? "#BFBFBF";
        var kinds = LayerColors.Current;
        _section.Drawing = WallSection.Section(asm, Color, kinds.For);
        _profile.Drawing = WallSection.Profile(asm, Color, layerColor: kinds.For);
        double r = asm.NominalR(m => _doc.Project.Material(m) ?? StandardMaterials.All().FirstOrDefault(x => x.Name == m));
        _total.Text = $"Overall {WallSection.Inches(asm.Thickness * 12)} thick · {asm.Layers.Count} layers · nominal R-{r:0.#}" +
                      (_spec.Framing.IsStud ? $" · {_spec.Framing.Size} at {WallSection.Spacing(_spec.Framing.Spacing)} o.c." : "");
    }

    private bool IsSuggested(string name) =>
        string.IsNullOrWhiteSpace(name) || WallBuilder.Presets.Any(p => p.make().Name == name) || name.StartsWith("Exterior - ") || name.StartsWith("Interior - ");

    private void Save(Then then)
    {
        if (string.IsNullOrWhiteSpace(_name.Text)) { _message.Text = "Give the wall type a name."; return; }
        _spec.Name = _name.Text.Trim();
        bool exists = _doc.Project.Assembly(_spec.Name) != null;
        int using_ = _doc.Project.Elements.OfType<Wall>().Count(w => w.Assembly.Equals(_spec.Name, StringComparison.OrdinalIgnoreCase));
        if (exists && using_ > 0 &&
            MessageBox.Show(this, $"{using_} wall{(using_ == 1 ? "" : "s")} already use \"{_spec.Name}\". Change {(using_ == 1 ? "it" : "them all")} to this build?",
                            "Wall Builder", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            _message.Text = "Not saved. Change the name to save it as a new wall type.";
            return;
        }
        var spec = _spec.Clone();
        _doc.Edit(exists ? "edit wall type" : "new wall type", p => WallBuilder.SaveTo(p, spec));
        _message.Text = $"Saved \"{spec.Name}\".";
        _saved(spec.Name, then);
        if (then != Then.Nothing) Close();
    }

    internal static bool TryInches(string text, out double inches)
    {
        inches = 0;
        text = text.Trim().TrimEnd('"').Trim();
        if (text.Length == 0) return false;
        double total = 0;
        foreach (var part in text.Replace('-', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.Contains('/'))
            {
                var nd = part.Split('/');
                if (nd.Length != 2 || !double.TryParse(nd[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ||
                    !double.TryParse(nd[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var d) || d == 0) return false;
                total += n / d;
            }
            else if (double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) total += v;
            else return false;
        }
        inches = total;
        return true;
    }

    /// <summary>One side's layers: the list, and add, move, remove, thickness and coats.</summary>
    private sealed class LayerList
    {
        private readonly WallBuilderWindow _w;
        private readonly WallSide _side;
        private readonly ListBox _list = new() { Height = 170, FontSize = 12 };
        private readonly ComboBox _add = new() { FontSize = 11 };
        private readonly TextBox _thick = new() { Width = 80 };
        private readonly TextBox _coats = new() { Width = 40 };
        private List<AssemblyLayer> _layers = new();
        private bool _busy;
        public StackPanel Panel { get; } = new();

        public LayerList(WallBuilderWindow w, WallSide side, Brush subtle)
        {
            _w = w; _side = side;
            var options = WallBuilder.For(side).ToList();
            _add.ItemsSource = options.Select(o => $"{o.Group}: {o.Label}").ToList();
            _add.SelectedIndex = 0;
            Panel.Children.Add(_list);

            var addRow = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            var addBtn = new Button { Content = "Add", Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(6, 0, 0, 0) };
            DockPanel.SetDock(addBtn, Dock.Right);
            addRow.Children.Add(addBtn);
            addRow.Children.Add(_add);
            Panel.Children.Add(addRow);

            var edit = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            Button Small(string text, string tip, Action a)
            {
                var b = new Button { Content = text, ToolTip = tip, Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(0, 0, 4, 0) };
                b.Click += (_, _) => a();
                edit.Children.Add(b);
                return b;
            }
            Small("▲", side == WallSide.Exterior ? "Move toward the outside face" : "Move toward the frame", () => Move(-1));
            Small("▼", side == WallSide.Exterior ? "Move toward the frame" : "Move toward the room", () => Move(1));
            Small("Remove", "Remove this layer", Remove);
            edit.Children.Add(new TextBlock { Text = "Thickness", Foreground = subtle, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 4, 0) });
            edit.Children.Add(_thick);
            edit.Children.Add(new TextBlock { Text = "Coats", Foreground = subtle, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 4, 0) });
            edit.Children.Add(_coats);
            Panel.Children.Add(edit);

            addBtn.Click += (_, _) =>
            {
                if (_add.SelectedIndex < 0) return;
                var layer = options[_add.SelectedIndex].ToLayer();
                // a new layer goes next to the selected one, or on the face (paint) / against the frame (everything else)
                int at = _list.SelectedIndex >= 0 ? _list.SelectedIndex + (side == WallSide.Exterior ? 0 : 1)
                       : layer.Coats > 0 ? (side == WallSide.Exterior ? 0 : _layers.Count)
                       : (side == WallSide.Exterior ? _layers.Count : 0);
                _layers.Insert(Math.Clamp(at, 0, _layers.Count), layer);
                Changed(_layers.IndexOf(layer));
            };
            _list.SelectionChanged += (_, _) => ShowSelected();
            _thick.LostFocus += (_, _) =>
            {
                if (_busy || Selected is not { } l) return;
                if (TryInches(_thick.Text, out var inches) && inches > 0)
                {
                    if (l.Coats > 0) { l.Thickness = inches / 12; }
                    else l.Thickness = inches / 12;
                    Changed(_list.SelectedIndex);
                }
                else ShowSelected();
            };
            _coats.LostFocus += (_, _) =>
            {
                if (_busy || Selected is not { } l) return;
                if (int.TryParse(_coats.Text, out var c) && c >= 1 && c <= 10 && l.Coats > 0) { WallBuilder.SetCoats(l, c); Changed(_list.SelectedIndex); }
                else ShowSelected();
            };
        }

        private AssemblyLayer? Selected => _list.SelectedIndex >= 0 && _list.SelectedIndex < _layers.Count ? _layers[_list.SelectedIndex] : null;

        public void Show(List<AssemblyLayer> layers)
        {
            _layers = layers;
            Fill(-1);
        }

        private void Fill(int select)
        {
            _busy = true;
            _list.ItemsSource = _layers.Select(l => $"{l.DisplayName}   —   {WallSection.Inches(l.Thickness * 12)}").ToList();
            _list.SelectedIndex = Math.Min(select, _layers.Count - 1);
            _busy = false;
            ShowSelected();
        }

        private void ShowSelected()
        {
            _busy = true;
            var l = Selected;
            _thick.Text = l == null ? "" : WallSection.Inches(l.Thickness * 12);
            _thick.IsEnabled = l != null;
            _coats.Text = l?.Coats > 0 ? l.Coats.ToString(CultureInfo.InvariantCulture) : "";
            _coats.IsEnabled = l?.Coats > 0;
            _busy = false;
        }

        private void Move(int by)
        {
            int i = _list.SelectedIndex, j = i + by;
            if (i < 0 || j < 0 || j >= _layers.Count) return;
            (_layers[i], _layers[j]) = (_layers[j], _layers[i]);
            Changed(j);
        }

        private void Remove()
        {
            int i = _list.SelectedIndex;
            if (i < 0) return;
            _layers.RemoveAt(i);
            Changed(Math.Min(i, _layers.Count - 1));
        }

        private void Changed(int select)
        {
            Fill(select);
            _w.Refresh();
        }
    }
}
