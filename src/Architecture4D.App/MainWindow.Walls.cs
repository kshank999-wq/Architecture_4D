using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Architecture4D.App.Views;
using Architecture4D.Core.Model;
using Architecture4D.Core.Views;

namespace Architecture4D.App;

/// <summary>
/// Walls built from layers (WALL-01, WALL-03): where a wall is placed from (its centre line or a
/// face), the wall builder, the section view, and which layers show in 3D.
/// </summary>
public partial class MainWindow
{
    /// <summary>The line the wall tool draws along: the centre of the wall, or its exterior or interior face.</summary>
    private WallLocationLine _wallLocation = WallLocationLine.Centerline;
    private SelectionChangedEventHandler? _optionsTypeChanged;

    /// <summary>The options bar above the views, filled for tools that have options.</summary>
    private void ShowToolOptions(string? tool)
    {
        OptionsPanel.Children.Clear();
        if (_optionsTypeChanged != null) { TypeSelector.SelectionChanged -= _optionsTypeChanged; _optionsTypeChanged = null; }
        Plan.Picking = tool == null;
        ShowSelectMode();
        if (tool != null && (LandscapeOptions(tool) || GradingOptions(tool) || MepOptions(tool))) return;
        if (tool != "WALL") { OptionsBar.Visibility = Visibility.Collapsed; return; }

        var subtle = (Brush)FindResource("TextSubtleBrush");
        OptionsPanel.Children.Add(new TextBlock { Text = "Place from", Foreground = subtle, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0), FontSize = 11 });
        var names = new[] { ("Center line", WallLocationLine.Centerline), ("Exterior face", WallLocationLine.ExteriorFace), ("Interior face", WallLocationLine.InteriorFace) };
        foreach (var (label, line) in names)
        {
            var rb = new RadioButton
            {
                Content = label, GroupName = "WallLocation", IsChecked = _wallLocation == line, Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center, Foreground = (Brush)FindResource("TextBrush"), FontSize = 11,
                ToolTip = line switch
                {
                    WallLocationLine.ExteriorFace => "The line you draw is the outside face of the wall (clockwise draws the outside out).",
                    WallLocationLine.InteriorFace => "The line you draw is the room face of the wall.",
                    _ => "The line you draw is the middle of the wall's thickness.",
                },
            };
            rb.Checked += (_, _) => { _wallLocation = line; Log($"walls are placed from their {label.ToLowerInvariant()}"); };
            OptionsPanel.Children.Add(rb);
        }
        OptionsPanel.Children.Add(new Border { Width = 1, Background = (Brush)FindResource("BorderBrush"), Margin = new Thickness(4, 2, 12, 2) });
        var thickness = new TextBlock { Foreground = subtle, VerticalAlignment = VerticalAlignment.Center, FontSize = 11, Margin = new Thickness(0, 0, 12, 0) };
        void ShowThickness() => thickness.Text = Chosen?.Assembly is { } a && _doc.Project.Assembly(a) is { } asm
            ? $"{asm.Name}: {WallSection.Inches(asm.Thickness * 12)} thick" : "";
        ShowThickness();
        _optionsTypeChanged = (_, _) => ShowThickness();
        TypeSelector.SelectionChanged += _optionsTypeChanged;
        OptionsPanel.Children.Add(thickness);
        var builder = new Button { Content = "Wall Builder…", Padding = new Thickness(8, 1, 8, 1), FontSize = 11 };
        builder.Click += (_, _) => OpenWallBuilder(Chosen?.Assembly is { } a ? _doc.Project.Assembly(a) : null);
        OptionsPanel.Children.Add(builder);
        OptionsBar.Visibility = Visibility.Visible;
    }

    /// <summary>WALLBUILDER: builds a new wall type, or edits the selected wall's.</summary>
    private void OpenWallBuilder(AssemblyType? start = null)
    {
        var selected = SelectedWalls();
        start ??= selected.Count > 0 ? _doc.Project.Assembly(selected[0].Assembly) : null;
        new WallBuilderWindow(this, _doc, start, (name, then) =>
        {
            Log($"wall type \"{name}\" saved");
            switch (then)
            {
                case WallBuilderWindow.Then.ApplyToSelection:
                    var ids = SelectedWalls().Select(w => w.Id).ToList();
                    if (ids.Count == 0) { Log("No walls are selected; the type is saved for the Wall tool."); break; }
                    _doc.Edit("apply wall type", p => { foreach (var id in ids) if (p.Find<Wall>(id) is { } w) { w.Assembly = name; w.HiddenLayers.Clear(); } });
                    Log($"\"{name}\" applied to {ids.Count} wall{(ids.Count == 1 ? "" : "s")}");
                    break;
                case WallBuilderWindow.Then.DrawWalls:
                    Run("WALL", Array.Empty<string>());
                    if (TypeSelector.ItemsSource is List<TypeChoice> list && list.FindIndex(c => c.Assembly == name) is var i and >= 0)
                        TypeSelector.SelectedIndex = i;
                    break;
            }
            ShowProperties();
        }).ShowDialog();
    }

    /// <summary>WALLSECTION: the section view of the selected wall's type.</summary>
    private void OpenWallSection()
    {
        var w = SelectedWalls().FirstOrDefault();
        var asm = w != null ? _doc.Project.Assembly(w.Assembly) : _doc.Project.Assemblies.FirstOrDefault(a => a.Category == Category.Walls);
        if (asm == null) { Log("Select a wall to see its section."); return; }
        new WallSectionWindow(this, _doc.Project, asm, () => OpenWallBuilder(asm)).Show();
    }

    private List<Wall> SelectedWalls() => _doc.Project.Elements.OfType<Wall>().Where(w => Plan.Selection.Contains(w.Id)).ToList();

    /// <summary>
    /// In the properties of a wall: its profile, the builder and section, and a check box for each
    /// layer (and the frame) to show or hide it in 3D.
    /// </summary>
    private void ShowWallLayers(Wall w)
    {
        var p = _doc.Project;
        var asm = p.Assembly(w.Assembly);
        if (asm == null) return;

        Heading($"Wall · {WallSection.Inches(asm.Thickness * 12)} thick");
        var colors = LayerColors.Current;
        var cutaway = new MiniModelView { Height = 240, ToolTip = "The wall's layers, stepped back so each shows. Drag to turn it; double-click to open the Wall Builder." };
        cutaway.Show(WallCutaway.Build(asm, colors, w.HiddenLayers, showFrame: w.ShowFraming).Select(x => (x.Mesh, x.Color)));
        cutaway.Opened += () => OpenWallBuilder(asm);
        PropertiesPanel.Children.Add(cutaway);
        var buttons = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        var builder = new Button { Content = "Wall Builder…", Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(0, 0, 6, 0), FontSize = 11 };
        builder.Click += (_, _) => OpenWallBuilder(asm);
        var section = new Button { Content = "Section View", Padding = new Thickness(8, 1, 8, 1), FontSize = 11 };
        section.Click += (_, _) => OpenWallSection();
        var asDetail = new Button { Content = "Section → Detail", Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(6, 0, 0, 0), FontSize = 11, ToolTip = "Add this wall type's section to the project's details, labelled linework, and to the detail sheet" };
        asDetail.Click += (_, _) => Run("WALLDETAIL", Array.Empty<string>());
        var exportDetail = new Button { Content = "Export Section…", Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(6, 0, 0, 0), FontSize = 11, ToolTip = "The section as labelled linework: DXF for CAD, SVG, or a PNG/JPEG picture" };
        exportDetail.Click += (_, _) => Run("EXPORTDETAIL", Array.Empty<string>());
        var framingView = new Button { Content = "Framing View…", Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(6, 0, 0, 0), FontSize = 11, ToolTip = "The whole wall's framing large: add, move and delete studs, see the pipes and boxes in it, its cut list, and cut a systems section" };
        framingView.Click += (_, _) => Run("FRAMINGVIEW", Array.Empty<string>());
        buttons.Children.Add(builder); buttons.Children.Add(section); buttons.Children.Add(framingView); buttons.Children.Add(asDetail); buttons.Children.Add(exportDetail);
        PropertiesPanel.Children.Add(buttons);

        bool framed = Core.Framing.WallFraming.StudDepth(asm) != null;
        if (asm.Framing is { } f)
            Row("Framing", f.System switch
            {
                FramingSystem.WoodStud or FramingSystem.SteelStud => $"{f.Size} at {WallSection.Spacing(f.Spacing)} o.c., " + f.Base switch
                {
                    BaseConnection.SlabOnGrade => "on slab",
                    BaseConnection.RaisedFloor => "on raised floor",
                    _ => "on floor below",
                },
                FramingSystem.Masonry => "concrete block",
                FramingSystem.Concrete => "cast-in-place concrete",
                _ => "none",
            });

        Heading("Show in 3D");
        int studLayer = asm.Layers.FindIndex(l => l.Function == LayerFunction.Structure);
        var id = w.Id;
        if (framed)
        {
            var frame = new CheckBox { Content = Swatched(colors.Colors[LayerKind.Framing], asm.Framing?.IsSteel == true ? "Framing (steel studs, track, headers)" : "Framing (studs, plates, headers)"), IsChecked = w.ShowFraming, FontSize = 11, Margin = new Thickness(0, 1, 0, 1), Foreground = (Brush)FindResource("TextBrush") };
            frame.Click += (_, _) =>
            {
                bool on = frame.IsChecked == true;
                _doc.Edit(on ? "show framing" : "hide framing", q => { if (q.Find<Wall>(id) is { } x) x.ShowFraming = on; });
                Show3DIfHidden();
            };
            PropertiesPanel.Children.Add(frame);
        }
        for (int i = 0; i < asm.Layers.Count; i++)
        {
            var l = asm.Layers[i];
            int index = i;
            string name = i == studLayer && framed ? (l.Material.StartsWith("Insulation") ? $"Cavity: {l.DisplayName}" : $"Stud layer: {l.DisplayName}") : l.DisplayName;
            var cb = new CheckBox
            {
                IsChecked = !w.HiddenLayers.Contains(i), FontSize = 11, Margin = new Thickness(0, 1, 0, 1), Foreground = (Brush)FindResource("TextBrush"),
                Content = Swatched(colors.For(l), $"{name} — {WallSection.Inches(l.Thickness * 12)}"),
            };
            cb.Click += (_, _) =>
            {
                bool show = cb.IsChecked == true;
                _doc.Edit(show ? "show layer" : "hide layer", q =>
                {
                    if (q.Find<Wall>(id) is not { } x) return;
                    x.HiddenLayers.Remove(index);
                    if (!show) { x.HiddenLayers.Add(index); x.HiddenLayers.Sort(); }
                });
                Show3DIfHidden();
            };
            PropertiesPanel.Children.Add(cb);
        }
        var quick = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        void Quick(string text, Action<Wall> set)
        {
            var b = new Button { Content = text, Padding = new Thickness(6, 0, 6, 0), Margin = new Thickness(0, 0, 4, 0), FontSize = 11 };
            b.Click += (_, _) => { _doc.Edit(text.ToLowerInvariant(), q => { if (q.Find<Wall>(id) is { } x) set(x); }); Show3DIfHidden(); };
            quick.Children.Add(b);
        }
        Quick("All layers", x => x.HiddenLayers.Clear());
        if (framed) Quick("Frame only", x => { x.ShowFraming = true; x.HiddenLayers = Enumerable.Range(0, asm.Layers.Count).ToList(); });
        Quick("Waterproofing", x =>
        {
            x.HiddenLayers = Enumerable.Range(0, asm.Layers.Count)
                .Where(i => asm.Layers[i].Function is not (LayerFunction.Membrane or LayerFunction.AirBarrier or LayerFunction.VaporBarrier)).ToList();
            if (framed) x.ShowFraming = true;
        });
        PropertiesPanel.Children.Add(quick);
    }

    /// <summary>A colour swatch and a label, for a layer check box.</summary>
    private static FrameworkElement Swatched(string color, string text)
    {
        var row = new DockPanel();
        Brush fill;
        try { fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)); } catch (FormatException) { fill = Brushes.LightGray; }
        var chip = new Border { Width = 14, Height = 14, Background = fill, BorderBrush = Brushes.Black, BorderThickness = new Thickness(0.5), CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Top };
        DockPanel.SetDock(chip, Dock.Left);
        row.Children.Add(chip);
        row.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });
        return row;
    }

    /// <summary>Layer switches are about the 3D view: bring it up if the plan is showing.</summary>
    private void Show3DIfHidden()
    {
        // the cutaway in Properties shows the change where the person is looking; the 3D view follows on its own
    }
}
