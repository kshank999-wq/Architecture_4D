using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

using Architecture4D.Core.Sheets;
using Architecture4D.Core.Sheets.Shared;
using Point = System.Windows.Point;
using Rect = System.Windows.Rect;
using Size = System.Windows.Size;
using Color = System.Windows.Media.Color;
using SPoint = Architecture4D.Core.Sheets.Shared.Point;
using SRect = Architecture4D.Core.Sheets.Shared.Rect;

namespace Architecture4D.App.Views;

/// <summary>
/// The sheet designer: lay a sheet template out by drawing it.
///
/// Lines, boxes and lettering as in a vector program; fields dragged out of the library into boxes; viewport
/// frames, a vicinity map, a revision block, and where the north arrow and scale bar go; a border of the
/// chosen weight and an edge grid of numbers and letters. Everything is in sheet inches from the top left of
/// the paper, which is what the rest of the sheet system works in.
///
/// It edits a copy. Nothing changes in the drawing or the library until it is saved.
/// </summary>
public sealed class SheetDesignerWindow : Window
{
    // the template's own point, rectangle and colour (Architecture4D.Core) against WPF's, at the edges between them
    private static Rect W(SRect r) => r.IsEmpty ? Rect.Empty : new Rect(r.X, r.Y, r.Width, r.Height);
    private static SRect S(Rect r) => r.IsEmpty ? SRect.Empty : new SRect(r.X, r.Y, r.Width, r.Height);
    private static Point W(SPoint p) => new(p.X, p.Y);
    private static SPoint S(Point p) => new(p.X, p.Y);
    private static Color W(Architecture4D.Core.Sheets.Shared.Color c) => Color.FromRgb(c.R, c.G, c.B);
    private enum Tool { Select, Line, Box, Text, Field, Viewport, Map, Revisions, NorthArrow, ScaleBar }

    /// <summary>The north arrow and the scale bar, which are a point each rather than an object.</summary>
    private sealed class Marker
    {
        public bool North;
    }

    private SheetTemplate _t;
    private readonly List<SheetTemplate> _undo = new();

    private Tool _tool = Tool.Select;
    private object? _selected;

    // ---- the view ----
    private readonly Canvas _view = new() { ClipToBounds = true, Focusable = true };
    private double _zoom = 20;           // screen pixels per sheet inch
    private Point _origin = new(20, 20); // screen position of the paper's top left
    private bool _fitted;

    // ---- dragging ----
    private Point? _down;                // where the button went down, in sheet inches
    private Point _last;
    private int _handle = -1;            // which handle is being dragged, -1 for the whole thing
    private bool _moved;
    private Point? _panFrom;
    private Line? _rubberLine;

    // ---- the panels ----
    private readonly StackPanel _settings = new();
    private readonly StackPanel _props = new();
    private readonly ListBox _library = new();
    private readonly TextBox _filter = new();
    private readonly TextBlock _status = new();
    private readonly Dictionary<Tool, ToggleButton> _tools = new();
    private readonly CheckBox _snap = new() { Content = "Snap", IsChecked = true };
    private readonly ComboBox _step = new() { Width = 64 };
    private bool _filling;

    /// <summary>The template as laid out, once saved.</summary>
    public SheetTemplate? Result { get; private set; }

    /// <summary>Whether it was also written to the library folder for every job.</summary>
    public bool ToLibrary { get; private set; }

    public SheetDesignerWindow(SheetTemplate? start)
    {
        _t = Prepare(start);

        Title = "Sheet Designer";
        Width = 1400;
        Height = 900;
        MinWidth = 1000;
        MinHeight = 640;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Tone("WindowBrush", Color.FromRgb(0x23, 0x27, 0x2D));
        Foreground = Tone("TextBrush", Color.FromRgb(0xE8, 0xEC, 0xF0));

        var root = new DockPanel();

        root.Children.Add(Toolbar());
        DockPanel.SetDock(root.Children[^1], Dock.Top);

        root.Children.Add(Footer());
        DockPanel.SetDock(root.Children[^1], Dock.Bottom);

        var left = new ScrollViewer
        {
            Width = 290,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _settings,
            Padding = new Thickness(10, 6, 10, 10),
        };
        root.Children.Add(left);
        DockPanel.SetDock(left, Dock.Left);

        var right = new ScrollViewer
        {
            Width = 270,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _props,
            Padding = new Thickness(10, 6, 10, 10),
        };
        root.Children.Add(right);
        DockPanel.SetDock(right, Dock.Right);

        _view.Background = new SolidColorBrush(Color.FromRgb(0x3A, 0x40, 0x48));
        _view.AllowDrop = true;
        AutomationProperties.SetName(_view, "Sheet design");
        root.Children.Add(_view);

        Content = root;

        _view.SizeChanged += (_, _) => { if (!_fitted) Fit(); else Redraw(); };
        _view.MouseDown += ViewDown;
        _view.MouseMove += ViewMove;
        _view.MouseUp += ViewUp;
        _view.MouseWheel += ViewWheel;
        _view.Drop += ViewDrop;
        PreviewKeyDown += Keys;

        BuildSettings();
        Pick(Tool.Select);
        ShowProperties();
    }

    // ================= the template being edited =================

    /// <summary>
    /// A copy to work on, with a design. A template laid out before there was a designer has its title block
    /// strip turned into a box, so it looks the same and can now be edited like anything else.
    /// </summary>
    private static SheetTemplate Prepare(SheetTemplate? start)
    {
        if (start == null) return Blank(SheetStore.DefaultSize);

        var t = start.Copy();

        if (t.Design == null)
        {
            var design = new SheetDesign { Border = SheetBorder.HeavyThin, Inset = Math.Max(t.Margin, 0.25) };

            if (!t.TitleBlock.IsEmpty && t.TitleBlockWidth > 0)
            {
                var b = t.TitleBlock;

                design.Shapes.Add(new DesignShape
                {
                    Id = "B1", Kind = DesignShapeKind.Box, Weight = InkWeight.Medium,
                    X1 = b.X, Y1 = b.Y, X2 = b.Right, Y2 = b.Bottom,
                });
            }

            t.Design = design;
            t.TitleBlockWidth = 0;
        }

        t.OfTheProject = false;
        t.FromLibrary = false;
        return t;
    }

    /// <summary>A plain new sheet: a border, a title block down the right, and a plan viewport.</summary>
    private static SheetTemplate Blank(SheetSize size)
    {
        var t = new SheetTemplate
        {
            Id = "MY-SHEET", Name = "My sheet", Category = TemplateCategory.Company,
            Size = size, TitleBlockWidth = 0,
            Design = new SheetDesign { Border = SheetBorder.HeavyThin, Inset = 0.5 },
        };

        var inner = t.Design.Inner(size);
        double tb = Math.Min(3.0, inner.Width * 0.3);

        t.Design.Shapes.Add(new DesignShape
        {
            Id = "B1", Kind = DesignShapeKind.Box, Weight = InkWeight.Medium,
            X1 = inner.Right - tb, Y1 = inner.Y, X2 = inner.Right, Y2 = inner.Bottom,
        });

        t.Frames.Add(new ViewportFrame
        {
            Name = "PLAN",
            Region = S(new Rect(inner.X + 0.1, inner.Y + 0.1,
                              Math.Max(inner.Width - tb - 0.2, 1), Math.Max(inner.Height - 0.2, 1))),
            Scale = 40,
        });

        return t;
    }

    private void Checkpoint()
    {
        _undo.Add(_t.Copy());

        if (_undo.Count > 100) _undo.RemoveAt(0);
    }

    private void Undo()
    {
        if (_undo.Count == 0) { Say("Nothing to undo."); return; }

        _t = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        _selected = null;

        BuildSettings();
        ShowProperties();
        Redraw();
        Say("Undone.");
    }

    private SheetDesign D => _t.Design!;

    // ================= toolbar and footer =================

    private UIElement Toolbar()
    {
        var bar = new WrapPanel { Margin = new Thickness(8, 6, 8, 6) };

        void Add(Tool tool, string text, string tip)
        {
            var b = new ToggleButton
            {
                Content = text, ToolTip = tip, MinWidth = 64, Height = 30,
                Margin = new Thickness(0, 0, 4, 0), Padding = new Thickness(8, 0, 8, 0),
                Foreground = Foreground,
                Background = Tone("ControlBrush", Color.FromRgb(0x30, 0x35, 0x3C)),
            };

            b.Click += (_, _) => Pick(tool);
            _tools[tool] = b;
            bar.Children.Add(b);
        }

        Add(Tool.Select, "Select", "Pick, move and resize (Esc)");
        Add(Tool.Line, "Line", "Drag a line. Shift keeps it level or plumb");
        Add(Tool.Box, "Box", "Drag a box: a cell, a panel, a shaded band");
        Add(Tool.Text, "Text", "Drag a box for standing lettering: a caption, a note");
        Add(Tool.Field, "Field", "Drag a box for the field picked in the library on the left");
        Add(Tool.Viewport, "Viewport", "Drag where the drawing goes");
        Add(Tool.Map, "Vicinity map", "Drag where the vicinity map goes");
        Add(Tool.Revisions, "Revisions", "Drag the revision block");
        Add(Tool.NorthArrow, "North arrow", "Click where a new sheet's north arrow goes");
        Add(Tool.ScaleBar, "Scale bar", "Click where a new sheet's scale bar goes");

        bar.Children.Add(new Separator { Width = 12, Visibility = Visibility.Hidden });

        _snap.Foreground = Foreground;
        _snap.VerticalAlignment = VerticalAlignment.Center;
        _snap.Margin = new Thickness(6, 0, 6, 0);
        bar.Children.Add(_snap);

        foreach (string s in new[] { "1/16\"", "1/8\"", "1/4\"", "1/2\"" }) _step.Items.Add(s);
        _step.SelectedIndex = 1;
        _step.VerticalAlignment = VerticalAlignment.Center;
        bar.Children.Add(_step);

        var fit = Push("Fit", 54);
        fit.Click += (_, _) => Fit();
        fit.Margin = new Thickness(10, 0, 4, 0);
        bar.Children.Add(fit);

        var undo = Push("Undo", 60);
        undo.Click += (_, _) => Undo();
        bar.Children.Add(undo);

        var del = Push("Delete", 64);
        del.Click += (_, _) => DeleteSelected();
        bar.Children.Add(del);

        var dup = Push("Duplicate", 80);
        dup.Click += (_, _) => Duplicate();
        bar.Children.Add(dup);

        return bar;
    }

    private UIElement Footer()
    {
        var foot = new DockPanel { Margin = new Thickness(10, 6, 10, 10) };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal };

        var lib = Push("Save template", 120);
        lib.ToolTip = "Save to the template library, for every job, and to this drawing";
        lib.Click += (_, _) => Save(true);
        buttons.Children.Add(lib);

        var here = Push("Save to this drawing only", 180);
        here.Click += (_, _) => Save(false);
        buttons.Children.Add(here);

        var cancel = Push("Cancel", 80);
        cancel.IsCancel = true;
        cancel.Margin = new Thickness(0);
        cancel.Click += (_, _) => Close();
        buttons.Children.Add(cancel);

        foot.Children.Add(buttons);
        DockPanel.SetDock(buttons, Dock.Right);

        _status.Foreground = Tone("TextSubtleBrush", Color.FromRgb(0x9A, 0xA7, 0xB6));
        _status.VerticalAlignment = VerticalAlignment.Center;
        _status.TextTrimming = TextTrimming.CharacterEllipsis;
        foot.Children.Add(_status);

        return foot;
    }

    private void Pick(Tool tool)
    {
        _tool = tool;

        foreach (var (t, b) in _tools) b.IsChecked = t == tool;

        _view.Cursor = tool == Tool.Select ? Cursors.Arrow : Cursors.Cross;

        Say(tool switch
        {
            Tool.Select => "Click to pick; drag to move; drag a handle to resize. Wheel zooms, middle button pans.",
            Tool.Line => "Drag a line. Shift keeps it level or plumb.",
            Tool.Box => "Drag a box.",
            Tool.Text => "Drag a box for the lettering, then type it on the right.",
            Tool.Field => LibraryPick() is { } f
                ? $"Drag a box for {f.Label}. Or drag a field from the library straight onto the sheet."
                : "Pick a field in the library on the left first, then drag its box.",
            Tool.Viewport => "Drag where the drawing goes. A sheet can have more than one.",
            Tool.Map => "Drag where the vicinity map goes.",
            Tool.Revisions => "Drag the revision block.",
            Tool.NorthArrow => "Click where the north arrow goes.",
            Tool.ScaleBar => "Click where the scale bar goes.",
            _ => "",
        });
    }

    private void Say(string text) => _status.Text = text;

    // ================= the left panel: template, border, grid, library =================

    private void BuildSettings()
    {
        _filling = true;
        _settings.Children.Clear();

        Heading(_settings, "Template");

        var id = Field(_settings, "ID", _t.Id, v => _t.Id = v.Trim().ToUpperInvariant());
        id.ToolTip = "Short, like C-PLAN. Saving under an ID that already exists replaces it.";
        Field(_settings, "Name", _t.Name, v => _t.Name = v);

        Choice(_settings, "Category", Enum.GetNames<TemplateCategory>(), _t.Category.ToString(),
               v => _t.Category = Enum.Parse<TemplateCategory>(v));

        Choice(_settings, "Paper", SheetStore.Sizes.Select(s => s.Name).ToArray(), _t.Size.Name, v =>
        {
            _t.Size = SheetStore.Sizes.First(s => s.Name == v);
            Fit();
        });

        var start = new ComboBox { Margin = new Thickness(0, 2, 0, 6) };
        start.Items.Add("Start again from…");
        start.Items.Add("  A blank sheet");
        foreach (var t in SheetTemplates.All()) start.Items.Add($"  {t.Id} — {t.Name}");
        start.SelectedIndex = 0;
        start.SelectionChanged += (_, _) =>
        {
            if (_filling || start.SelectedIndex <= 0) return;

            int i = start.SelectedIndex;
            Checkpoint();
            _t = i == 1 ? Blank(_t.Size) : Prepare(SheetTemplates.All()[i - 2]);
            _selected = null;
            Dispatcher.BeginInvoke(() => { BuildSettings(); ShowProperties(); Fit(); });
        };
        _settings.Children.Add(start);

        Heading(_settings, "Border");

        Choice(_settings, "Line", new[]
        {
            "None", "Thin line", "Single line", "Heavy line", "Double line", "Heavy line, thin inside",
        }, BorderName(D.Border), v => { D.Border = BorderFrom(v); Redraw(); });

        Number(_settings, "In from the edge (in)", D.Inset, v => { D.Inset = Math.Max(v, 0); Redraw(); });

        Heading(_settings, "Edge grid");

        Tick(_settings, "Numbers one way, letters the other", D.Zones.On, v => { D.Zones.On = v; Redraw(); });
        Number(_settings, "Zones across", D.Zones.Across, v => { D.Zones.Across = (int)Math.Clamp(v, 1, 52); Redraw(); });
        Number(_settings, "Zones down", D.Zones.Down, v => { D.Zones.Down = (int)Math.Clamp(v, 1, 26); Redraw(); });
        Number(_settings, "Band depth (in)", D.Zones.Band, v => { D.Zones.Band = Math.Clamp(v, 0.05, 2); Redraw(); });
        Number(_settings, "Text height (in)", D.Zones.TextHeight, v => { D.Zones.TextHeight = Math.Clamp(v, 0.03, 1); Redraw(); });
        Choice(_settings, "Shading", ShadeNames, ShadeName(D.Zones.Shade), v => { D.Zones.Shade = ShadeFrom(v); Redraw(); });
        Tick(_settings, "Bold", D.Zones.Bold, v => { D.Zones.Bold = v; Redraw(); });
        Tick(_settings, "Letters across the top instead", D.Zones.Swap, v => { D.Zones.Swap = v; Redraw(); });
        Tick(_settings, "Count across from the right", D.Zones.NumbersFromRight, v => { D.Zones.NumbersFromRight = v; Redraw(); });
        Tick(_settings, "Count down from the bottom", D.Zones.LettersFromBottom, v => { D.Zones.LettersFromBottom = v; Redraw(); });

        Heading(_settings, "Field library");

        _settings.Children.Add(new TextBlock
        {
            Text = "Pick one and drag its box with the Field tool, or drag it onto the sheet. " +
                   "Each field is asked for when a new sheet is made.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = Tone("TextSubtleBrush", Color.FromRgb(0x9A, 0xA7, 0xB6)),
            Margin = new Thickness(0, 0, 0, 6),
        });

        _filter.Margin = new Thickness(0, 0, 0, 4);
        _filter.ToolTip = "Find a field";
        _filter.TextChanged -= FilterChanged;
        _filter.TextChanged += FilterChanged;
        _settings.Children.Add(_filter);

        _library.Height = 300;
        _library.Background = Tone("ControlBrush", Color.FromRgb(0x2A, 0x2F, 0x36));
        _library.Foreground = Foreground;
        _library.SelectionChanged -= LibraryChanged;
        _library.SelectionChanged += LibraryChanged;
        _library.PreviewMouseMove -= LibraryDrag;
        _library.PreviewMouseMove += LibraryDrag;
        _library.MouseDoubleClick -= LibraryDouble;
        _library.MouseDoubleClick += LibraryDouble;
        _settings.Children.Add(_library);
        FillLibrary();

        var custom = Push("New custom field…", 150);
        custom.Margin = new Thickness(0, 6, 0, 0);
        custom.HorizontalAlignment = HorizontalAlignment.Left;
        custom.Click += (_, _) => NewCustomField();
        _settings.Children.Add(custom);

        _filling = false;
    }

    private void FilterChanged(object? s, TextChangedEventArgs e) => FillLibrary();

    private void LibraryChanged(object? s, SelectionChangedEventArgs e)
    {
        if (LibraryPick() != null && _tool != Tool.Field) Pick(Tool.Field);
        else if (_tool == Tool.Field) Pick(Tool.Field);
    }

    private void LibraryDouble(object? s, MouseButtonEventArgs e)
    {
        if (LibraryPick() is not { } f) return;

        var inner = D.Inner(_t.Size);
        PlaceField(f, new Rect(inner.X + 0.5, inner.Y + 0.5, 2.6, f.Type == FieldType.Paragraph ? 1.2 : 0.45));
    }

    private void LibraryDrag(object? s, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || LibraryPick() is not { } f) return;

        DragDrop.DoDragDrop(_library, new DataObject("cs4d-field", f.Key), DragDropEffects.Copy);
    }

    private void ViewDrop(object? s, DragEventArgs e)
    {
        if (e.Data.GetData("cs4d-field") is not string key || SmartFields.Find(key) is not { } f) return;

        var at = Snap(ToSheet(e.GetPosition(_view)));
        PlaceField(f, new Rect(at.X, at.Y, 2.6, f.Type == FieldType.Paragraph ? 1.2 : 0.45));
    }

    private void FillLibrary()
    {
        string want = _filter.Text.Trim();
        string? had = LibraryPick()?.Key;

        _library.Items.Clear();

        var fields = SmartFields.All()
            .Where(f => want.Length == 0 ||
                        f.Label.Contains(want, StringComparison.OrdinalIgnoreCase) ||
                        f.Key.Contains(want, StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f.Group).ThenBy(f => f.Order);

        FieldGroup? group = null;

        foreach (var f in fields)
        {
            if (f.Group != group)
            {
                group = f.Group;
                _library.Items.Add(new ListBoxItem
                {
                    Content = SmartFields.Spaced(f.Group).ToUpperInvariant(),
                    IsEnabled = false,
                    FontSize = 10,
                    Foreground = Tone("TextSubtleBrush", Color.FromRgb(0x9A, 0xA7, 0xB6)),
                    Margin = new Thickness(0, 4, 0, 0),
                });
            }

            bool placed = _t.Fields.Any(p => string.Equals(p.Key, f.Key, StringComparison.OrdinalIgnoreCase));

            var item = new ListBoxItem
            {
                Content = (placed ? "✓ " : "   ") + f.Label,
                Tag = f,
                ToolTip = $"{f.Key}" + (f.Hint.Length > 0 ? $" — {f.Hint}" : "") +
                          (f.Scope == FieldScope.Sheet ? "\nFilled in for each sheet." : "\nThe same on every sheet."),
                Foreground = Foreground,
            };

            _library.Items.Add(item);

            if (f.Key == had) _library.SelectedItem = item;
        }
    }

    private SmartFieldDefinition? LibraryPick() =>
        (_library.SelectedItem as ListBoxItem)?.Tag as SmartFieldDefinition;

    private void NewCustomField()
    {
        var dialog = new CustomFieldDialog { Owner = this };

        if (dialog.ShowDialog() != true || dialog.Made is not { } made) return;

        SmartFields.Keep(made);
        SmartFields.Notify();

        _filter.Text = "";
        FillLibrary();

        foreach (ListBoxItem item in _library.Items)
            if (item.Tag is SmartFieldDefinition f && f.Key == made.Key)
                _library.SelectedItem = item;

        Pick(Tool.Field);
        Say($"{made.Label} is in the library. Drag its box onto the sheet.");
    }

    // ================= the right panel: what is picked =================

    private void ShowProperties()
    {
        _filling = true;
        _props.Children.Clear();

        switch (_selected)
        {
            case null:
                Heading(_props, "Nothing picked");
                _props.Children.Add(new TextBlock
                {
                    Text = "Pick something on the sheet to change it.\n\n" +
                           "Delete removes it, Ctrl+D copies it, the arrow keys nudge it, Ctrl+Z undoes.\n\n" +
                           "Anything given a name here, and every field, viewport and map, can be left " +
                           "off a sheet when it is made.",
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = Tone("TextSubtleBrush", Color.FromRgb(0x9A, 0xA7, 0xB6)),
                });
                break;

            case DesignShape s:
                Heading(_props, s.Kind switch
                {
                    DesignShapeKind.Line => "Line",
                    DesignShapeKind.Box => "Box",
                    _ => "Text",
                });

                if (s.Kind == DesignShapeKind.Text)
                {
                    var words = Field(_props, "Words", s.Text, v => { s.Text = v; Redraw(); }, multiline: true);
                    Dispatcher.BeginInvoke(() => { words.Focus(); words.SelectAll(); });
                    Number(_props, "Height (in)", s.TextHeight, v => { s.TextHeight = Math.Clamp(v, 0.03, 3); Redraw(); });
                    Tick(_props, "Bold", s.Bold, v => { s.Bold = v; Redraw(); });
                    Choice(_props, "Justify", Enum.GetNames<FieldJustify>(), s.Justify.ToString(),
                           v => { s.Justify = Enum.Parse<FieldJustify>(v); Redraw(); });
                    Choice(_props, "Shading behind", ShadeNames, ShadeName(s.Fill), v => { s.Fill = ShadeFrom(v); Redraw(); });
                }
                else
                {
                    Choice(_props, "Line weight", Enum.GetNames<InkWeight>(), s.Weight.ToString(),
                           v => { s.Weight = Enum.Parse<InkWeight>(v); Redraw(); });

                    if (s.Kind == DesignShapeKind.Box)
                    {
                        Choice(_props, "Shading", ShadeNames, ShadeName(s.Fill), v => { s.Fill = ShadeFrom(v); Redraw(); });
                        Tick(_props, "Outlined", s.Outline, v => { s.Outline = v; Redraw(); });
                    }
                }

                Coordinates(s.Kind == DesignShapeKind.Line);

                var name = Field(_props, "Name, to offer leaving it out", s.Name, v => s.Name = v.Trim());
                name.ToolTip = "Blank: always drawn. Named: a tick box in the new-sheet dialog.";
                break;

            case FieldPlacement f:
                var def = SmartFields.Find(f.Key);
                Heading(_props, "Field: " + (def?.Label ?? f.Key));
                _props.Children.Add(Note($"{f.Key}" + (def?.Scope == FieldScope.Sheet
                    ? " — filled in for each sheet." : " — the same on every sheet.")));

                Field(_props, "Caption (blank uses the field's name)", f.Label, v => { f.Label = v; Redraw(); });
                Tick(_props, "Show the caption", f.ShowLabel, v => { f.ShowLabel = v; Redraw(); });
                Number(_props, "Text height (in)", f.TextHeight, v => { f.TextHeight = Math.Clamp(v, 0.03, 2); Redraw(); });
                Number(_props, "Smallest it may shrink to", f.LeastHeight, v => { f.LeastHeight = Math.Clamp(v, 0.03, 2); Redraw(); });
                Tick(_props, "Bold", f.Heavy, v => { f.Heavy = v; Redraw(); });
                Choice(_props, "Justify", Enum.GetNames<FieldJustify>(), f.Justify.ToString(),
                       v => { f.Justify = Enum.Parse<FieldJustify>(v); Redraw(); });
                Tick(_props, "Wrap onto more lines", f.Wrap, v => f.Wrap = v);
                Tick(_props, "Ruled line above", f.Ruled, v => { f.Ruled = v; Redraw(); });
                Coordinates(false);
                break;

            case ViewportFrame v:
                Heading(_props, "Viewport");
                Field(_props, "Name", v.Name, x => { v.Name = x.Trim().ToUpperInvariant(); Redraw(); });
                Number(_props, "Scale (feet to the inch)", v.Scale, x => v.Scale = Math.Max(x, 0.01));
                Number(_props, "North turned (degrees)", v.Rotation, x => v.Rotation = x);
                Tick(_props, "Locked to its scale", v.Locked, x => v.Locked = x);
                Coordinates(false);
                break;

            case MapRegion m:
                Heading(_props, "Vicinity map");
                Field(_props, "Name", m.Name, x => { m.Name = x.Trim(); Redraw(); });
                Tick(_props, "Caption under it", m.Caption, x => m.Caption = x);
                Coordinates(false);
                break;

            case RevisionBlock r:
                Heading(_props, "Revision block");
                Number(_props, "Rows", r.Rows, x => { r.Rows = (int)Math.Clamp(x, 1, 40); Redraw(); });
                Tick(_props, "Newest at the top", r.NewestFirst, x => r.NewestFirst = x);
                Number(_props, "Text height (in)", r.TextHeight, x => r.TextHeight = Math.Clamp(x, 0.03, 1));
                Coordinates(false);
                break;

            case Marker mk:
                Heading(_props, mk.North ? "North arrow" : "Scale bar");
                _props.Children.Add(Note("Where a new sheet's " + (mk.North ? "north arrow" : "scale bar") +
                                         " goes. Drag it to move it."));
                break;
        }

        _filling = false;
    }

    /// <summary>The position and size boxes, for whatever is picked.</summary>
    private void Coordinates(bool line)
    {
        if (_selected == null) return;

        var r = BoundsOf(_selected);

        if (line && _selected is DesignShape s)
        {
            Number(_props, "From X (in)", s.X1, v => { s.X1 = v; Redraw(); });
            Number(_props, "From Y (in)", s.Y1, v => { s.Y1 = v; Redraw(); });
            Number(_props, "To X (in)", s.X2, v => { s.X2 = v; Redraw(); });
            Number(_props, "To Y (in)", s.Y2, v => { s.Y2 = v; Redraw(); });
            return;
        }

        // Each reads the bounds as they are now, so changing the width and then the left keeps the width.
        Rect Now() => _selected == null ? r : BoundsOf(_selected);

        Number(_props, "Left (in)", r.X, v => { var c = Now(); SetBounds(_selected, new Rect(v, c.Y, c.Width, c.Height)); });
        Number(_props, "Top (in)", r.Y, v => { var c = Now(); SetBounds(_selected, new Rect(c.X, v, c.Width, c.Height)); });
        Number(_props, "Width (in)", r.Width, v => { var c = Now(); SetBounds(_selected, new Rect(c.X, c.Y, Math.Max(v, 0.05), c.Height)); });
        Number(_props, "Height (in)", r.Height, v => { var c = Now(); SetBounds(_selected, new Rect(c.X, c.Y, c.Width, Math.Max(v, 0.05))); });
    }

    // ================= small builders =================

    private Control? _lastEdited;

    private void Edited(Control which)
    {
        // One undo step per box edited, not one per keystroke.
        if (!ReferenceEquals(which, _lastEdited)) Checkpoint();
        _lastEdited = which;
    }

    private static void Heading(Panel into, string text) => into.Children.Add(new TextBlock
    {
        Text = text,
        FontWeight = FontWeights.SemiBold,
        FontSize = 13,
        Margin = new Thickness(0, 12, 0, 6),
    });

    private TextBlock Note(string text) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        Foreground = Tone("TextSubtleBrush", Color.FromRgb(0x9A, 0xA7, 0xB6)),
        Margin = new Thickness(0, 0, 0, 6),
    };

    private TextBox Field(Panel into, string label, string value, Action<string> set, bool multiline = false)
    {
        into.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 4, 0, 2) });

        var box = new TextBox
        {
            Text = value,
            AcceptsReturn = multiline,
            TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
            MinHeight = multiline ? 70 : 0,
            VerticalScrollBarVisibility = multiline ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
        };

        AutomationProperties.SetName(box, label);
        box.TextChanged += (_, _) =>
        {
            if (_filling) return;
            Edited(box);
            set(box.Text);
        };

        into.Children.Add(box);
        return box;
    }

    private void Number(Panel into, string label, double value, Action<double> set)
    {
        var row = new DockPanel { Margin = new Thickness(0, 3, 0, 0) };

        var box = new TextBox
        {
            Text = value.ToString("0.####", CultureInfo.InvariantCulture),
            Width = 80,
            HorizontalContentAlignment = HorizontalAlignment.Right,
        };

        AutomationProperties.SetName(box, label);
        box.TextChanged += (_, _) =>
        {
            if (_filling) return;

            if (double.TryParse(box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ||
                double.TryParse(box.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out v))
            {
                Edited(box);
                set(v);
            }
        };

        DockPanel.SetDock(box, Dock.Right);
        row.Children.Add(box);
        row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        into.Children.Add(row);
    }

    private void Choice(Panel into, string label, string[] options, string value, Action<string> set)
    {
        into.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 4, 0, 2) });

        var combo = new ComboBox();
        foreach (string o in options) combo.Items.Add(o);
        combo.SelectedItem = options.Contains(value) ? value : options[0];

        AutomationProperties.SetName(combo, label);
        combo.SelectionChanged += (_, _) =>
        {
            if (_filling || combo.SelectedItem is not string v) return;
            Checkpoint();
            set(v);
        };

        into.Children.Add(combo);
    }

    private void Tick(Panel into, string label, bool value, Action<bool> set)
    {
        var tick = new CheckBox
        {
            Content = label, IsChecked = value, Foreground = Foreground,
            Margin = new Thickness(0, 4, 0, 0),
        };

        tick.Click += (_, _) =>
        {
            Checkpoint();
            set(tick.IsChecked == true);
        };

        into.Children.Add(tick);
    }

    private static readonly string[] ShadeNames = { "None", "Light grey", "Medium grey", "Dark grey", "Black" };

    private static string ShadeName(InkShade s) => ShadeNames[(int)s];

    private static InkShade ShadeFrom(string name) => (InkShade)Math.Max(Array.IndexOf(ShadeNames, name), 0);

    private static readonly string[] BorderNames =
        { "None", "Thin line", "Single line", "Heavy line", "Double line", "Heavy line, thin inside" };

    private static string BorderName(SheetBorder b) => BorderNames[(int)b];

    private static SheetBorder BorderFrom(string name) => (SheetBorder)Math.Max(Array.IndexOf(BorderNames, name), 0);

    // ================= the view =================

    private Point ToScreen(Point inches) => new(_origin.X + inches.X * _zoom, _origin.Y + inches.Y * _zoom);

    private Point ToSheet(Point px) => new((px.X - _origin.X) / _zoom, (px.Y - _origin.Y) / _zoom);

    private double Step => _step.SelectedIndex switch { 0 => 0.0625, 2 => 0.25, 3 => 0.5, _ => 0.125 };

    private Point Snap(Point p) =>
        _snap.IsChecked == true
            ? new Point(Math.Round(p.X / Step) * Step, Math.Round(p.Y / Step) * Step)
            : p;

    private void Fit()
    {
        double vw = _view.ActualWidth, vh = _view.ActualHeight;
        if (vw <= 0 || vh <= 0) return;

        _zoom = Math.Min((vw - 40) / _t.Size.WidthIn, (vh - 40) / _t.Size.HeightIn);
        _origin = new Point((vw - _t.Size.WidthIn * _zoom) / 2, (vh - _t.Size.HeightIn * _zoom) / 2);
        _fitted = true;

        Redraw();
    }

    private static readonly Brush Ink = Frozen(Color.FromRgb(0x20, 0x24, 0x2A));
    private static readonly Brush Pick1 = Frozen(Color.FromRgb(0xFF, 0x9E, 0x1B));
    private static readonly Brush FieldEdge = Frozen(Color.FromRgb(0x2D, 0x8C, 0x6E));
    private static readonly Brush FrameEdge = Frozen(Color.FromRgb(0x3A, 0x7B, 0xD5));
    private static readonly Brush Faint = Frozen(Color.FromArgb(0x30, 0x3A, 0x7B, 0xD5));

    private static Brush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private void Redraw()
    {
        _view.Children.Clear();

        if (_t.Design == null) return;

        var paper = new Rectangle
        {
            Width = _t.Size.WidthIn * _zoom,
            Height = _t.Size.HeightIn * _zoom,
            Fill = Brushes.White,
        };
        Place(paper, _origin.X, _origin.Y);

        // ---- the snap grid, faintly, when zoomed in far enough to be any use ----
        if (_snap.IsChecked == true && Step * _zoom >= 8)
        {
            var dots = new StreamGeometry();

            using (var g = dots.Open())
            {
                for (double x = 0; x <= _t.Size.WidthIn; x += Step * Math.Max(1, Math.Ceiling(8 / (Step * _zoom))))
                    for (double y = 0; y <= _t.Size.HeightIn; y += Step * Math.Max(1, Math.Ceiling(8 / (Step * _zoom))))
                    {
                        var p = ToScreen(new Point(x, y));
                        g.BeginFigure(p, false, false);
                        g.LineTo(new Point(p.X + 0.01, p.Y), true, false);
                    }
            }

            dots.Freeze();
            _view.Children.Add(new Path
            {
                Data = dots, Stroke = Frozen(Color.FromRgb(0xC8, 0xCD, 0xD3)), StrokeThickness = 1.2,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false,
            });
        }

        // ---- the ink ----
        var art = SheetArt.Of(D, _t.Size);
        DrawArt(art);

        // ---- the places things go ----
        foreach (var v in _t.Frames) Region(W(v.Region), FrameEdge, Faint, v.Name, true);
        foreach (var m in _t.Maps) Region(W(m.Region), FrameEdge, Brushes.Transparent, m.Name, true);

        if (_t.Revisions is { } rev)
        {
            Region(W(rev.Region), FieldEdge, Brushes.Transparent, $"REVISIONS ({rev.Rows} rows)", true);

            double rowH = rev.Region.Height / (rev.Rows + 1);
            for (int i = 1; i <= rev.Rows; i++)
                Line(new Point(rev.Region.X, rev.Region.Y + rowH * i),
                     new Point(rev.Region.Right, rev.Region.Y + rowH * i), FieldEdge, 0.6, true);
        }

        // ---- the fields, with their caption and what they will read ----
        foreach (var f in _t.Fields) DrawField(f);

        if (D.NorthArrow is { Length: 2 } na) DrawNorth(new Point(na[0], na[1]));
        if (D.ScaleBar is { Length: 2 } sb) DrawScaleBar(new Point(sb[0], sb[1]));

        // ---- what is picked ----
        if (_selected != null) DrawSelection(_selected);
    }

    private void DrawArt(SheetArt art)
    {
        foreach (var fill in art.Fills)
            Place(new Rectangle
            {
                Width = Math.Max(fill.Region.Width * _zoom, 0),
                Height = Math.Max(fill.Region.Height * _zoom, 0),
                Fill = new SolidColorBrush(W(SheetArt.Colour(fill.Grey))),
                IsHitTestVisible = false,
            }, _origin.X + fill.Region.X * _zoom, _origin.Y + fill.Region.Y * _zoom);

        foreach (var l in art.Lines) Line(W(l.A), W(l.B), Ink, Math.Max(l.Weight * _zoom, 0.7), false);

        foreach (var t in art.Texts) Words(t.Text, W(t.At), t.Height, t.Bold, t.Justify, Ink);
    }

    private void DrawField(FieldPlacement f)
    {
        var r = W(f.Region);

        Region(r, FieldEdge, Brushes.Transparent, null, true);

        if (f.Ruled) Line(r.TopLeft, r.TopRight, Ink, Math.Max(SheetArt.ThinWeight * _zoom, 0.7), false);

        var def = SmartFields.Find(f.Key);
        double y = r.Y + 0.02;

        if (f.ShowLabel)
        {
            string label = f.Label.Length > 0 ? f.Label : (def?.Label ?? f.Key).ToUpperInvariant();
            Words(label, new Point(r.X + 0.06, y), 0.075, false, FieldJustify.Left, Ink);
            y += 0.13;
        }

        string sample = ProjectData.Value(f.Key);
        if (sample.Trim().Length == 0) sample = "‹" + (def?.Label ?? f.Key) + "›";

        var fit = FieldFit.Of(sample, r.Width - 0.12, Math.Max(r.Height - (y - r.Y) - 0.02, 0.02),
                              f.TextHeight, f.LeastHeight, f.Wrap);

        double x = f.Justify switch
        {
            FieldJustify.Centre => r.X + r.Width / 2,
            FieldJustify.Right => r.Right - 0.06,
            _ => r.X + 0.06,
        };

        foreach (string line in fit.Lines)
        {
            Words(line, new Point(x, y), fit.Height, f.Heavy, f.Justify, FieldEdge);
            y += fit.Height * 1.15;
        }
    }

    private void DrawNorth(Point at)
    {
        int from = _view.Children.Count;
        // the office's arrow, drawn by the same code that draws it on the sheets, north up
        var office = Architecture4D.Core.Preferences.OfficePreferences.Current;
        var art = new SheetDrawing { Width = 2, Height = 2 };
        NorthArrows.Draw(art, new Architecture4D.Core.Geometry.Vec2(0, 0), 0, office.Style, office.CompanyName);
        Point On(Architecture4D.Core.Geometry.Vec2 v) => ToScreen(new Point(at.X + v.X, at.Y - v.Y));
        foreach (var l in art.Lines)
        {
            var pts = new PointCollection(l.Points.Select(On));
            Shape shape = l.Filled || l.Closed ? new Polygon { Points = pts } : new Polyline { Points = pts };
            shape.Stroke = Ink;
            shape.StrokeThickness = Math.Max(l.Weight / 72 * _zoom, 0.6);
            if (l.Filled) shape.Fill = Ink;
            _view.Children.Add(shape);
        }
        foreach (var t in art.Texts)
            Words(t.Text, new Point(at.X + t.At.X, at.Y - t.At.Y - t.Size / 72 * 0.82), t.Size / 72, t.Bold,
                  t.Align == TextAlign.Center ? FieldJustify.Centre : t.Align == TextAlign.Right ? FieldJustify.Right : FieldJustify.Left, Ink);
        for (int i = from; i < _view.Children.Count; i++) _view.Children[i].IsHitTestVisible = false;
    }

    private void DrawScaleBar(Point at)
    {
        for (int i = 0; i < 4; i++)
        {
            var r = new Rect(at.X + i * 0.5, at.Y, 0.5, 0.08);

            Place(new Rectangle
            {
                Width = r.Width * _zoom, Height = r.Height * _zoom,
                Fill = i % 2 == 0 ? Ink : Brushes.White, Stroke = Ink, StrokeThickness = 0.7,
                IsHitTestVisible = false,
            }, _origin.X + r.X * _zoom, _origin.Y + r.Y * _zoom);
        }

        Words("GRAPHIC SCALE", new Point(at.X + 1, at.Y + 0.14), 0.09, false, FieldJustify.Centre, Ink);
    }

    private void DrawSelection(object item)
    {
        if (item is DesignShape { Kind: DesignShapeKind.Line } s)
        {
            Line(new Point(s.X1, s.Y1), new Point(s.X2, s.Y2), Pick1, 1.5, true);
            Handle(new Point(s.X1, s.Y1));
            Handle(new Point(s.X2, s.Y2));
            return;
        }

        var r = BoundsOf(item);
        Region(r, Pick1, Brushes.Transparent, null, false, 1.5);

        if (item is Marker) return;

        foreach (var p in Corners(r)) Handle(p);
    }

    private static Point[] Corners(Rect r) => new[] { r.TopLeft, r.TopRight, r.BottomRight, r.BottomLeft };

    private void Handle(Point at)
    {
        var p = ToScreen(at);

        Place(new Rectangle
        {
            Width = 8, Height = 8, Fill = Brushes.White, Stroke = Pick1, StrokeThickness = 1.5,
            IsHitTestVisible = false,
        }, p.X - 4, p.Y - 4);
    }

    private void Region(Rect r, Brush edge, Brush fill, string? caption, bool dashed, double thickness = 1)
    {
        var a = ToScreen(r.TopLeft);

        var rect = new Rectangle
        {
            Width = Math.Max(r.Width * _zoom, 1),
            Height = Math.Max(r.Height * _zoom, 1),
            Stroke = edge, Fill = fill, StrokeThickness = thickness,
            IsHitTestVisible = false,
        };

        if (dashed) rect.StrokeDashArray = new DoubleCollection { 4, 3 };

        Place(rect, a.X, a.Y);

        if (caption != null)
            Place(new TextBlock
            {
                Text = caption, Foreground = edge, FontSize = 11, FontWeight = FontWeights.SemiBold,
                IsHitTestVisible = false,
            }, a.X + 4, a.Y + 2);
    }

    private void Line(Point a, Point b, Brush ink, double thickness, bool dashed)
    {
        var pa = ToScreen(a);
        var pb = ToScreen(b);

        var line = new Line
        {
            X1 = pa.X, Y1 = pa.Y, X2 = pb.X, Y2 = pb.Y,
            Stroke = ink, StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Square, StrokeEndLineCap = PenLineCap.Square,
            IsHitTestVisible = false,
        };

        if (dashed) line.StrokeDashArray = new DoubleCollection { 4, 3 };

        _view.Children.Add(line);
    }

    private void Words(string text, Point at, double height, bool bold, FieldJustify justify, Brush ink)
    {
        if (height * _zoom < 2) return;

        var tb = new TextBlock
        {
            Text = text, Foreground = ink,
            FontSize = Math.Max(height * _zoom, 3),
            FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
            FontFamily = new FontFamily("Consolas"),
            IsHitTestVisible = false,
        };

        tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        var p = ToScreen(at);
        double x = justify switch
        {
            FieldJustify.Centre => p.X - tb.DesiredSize.Width / 2,
            FieldJustify.Right => p.X - tb.DesiredSize.Width,
            _ => p.X,
        };

        Place(tb, x, p.Y);
    }

    private void Place(UIElement e, double x, double y)
    {
        Canvas.SetLeft(e, x);
        Canvas.SetTop(e, y);
        _view.Children.Add(e);
    }

    // ================= what is where =================

    private static Rect Normal(Point a, Point b) => new(a, b);

    private Rect BoundsOf(object item) => item switch
    {
        DesignShape s => W(s.Bounds),
        FieldPlacement f => W(f.Region),
        ViewportFrame v => W(v.Region),
        MapRegion m => W(m.Region),
        RevisionBlock r => W(r.Region),
        Marker { North: true } when D.NorthArrow is { Length: 2 } n => new Rect(n[0] - 0.4, n[1] - 0.85, 0.8, 1.4),
        Marker { North: false } when D.ScaleBar is { Length: 2 } b => new Rect(b[0], b[1] - 0.05, 2.0, 0.35),
        _ => Rect.Empty,
    };

    private void SetBounds(object? item, Rect r)
    {
        switch (item)
        {
            case DesignShape s:
                s.X1 = r.Left; s.Y1 = r.Top; s.X2 = r.Right; s.Y2 = r.Bottom;
                break;
            case FieldPlacement f: f.Region = S(r); break;
            case ViewportFrame v: v.Region = S(r); break;
            case MapRegion m: m.Region = S(r); break;
            case RevisionBlock b: b.Region = S(r); break;
        }

        Redraw();
    }

    private void MoveBy(object item, double dx, double dy)
    {
        switch (item)
        {
            case DesignShape s:
                s.X1 += dx; s.X2 += dx; s.Y1 += dy; s.Y2 += dy;
                break;
            case Marker { North: true } when D.NorthArrow is { Length: 2 } n:
                n[0] += dx; n[1] += dy;
                break;
            case Marker { North: false } when D.ScaleBar is { Length: 2 } b:
                b[0] += dx; b[1] += dy;
                break;
            case Marker:
                break;
            default:
                var r = BoundsOf(item);
                SetBounds(item, new Rect(r.X + dx, r.Y + dy, r.Width, r.Height));
                break;
        }
    }

    /// <summary>
    /// What is under a point, the smallest and most specific first: a big box drawn round a title block
    /// must not swallow every click on the fields inside it.
    /// </summary>
    private object? HitTest(Point at)
    {
        double tol = 6 / _zoom;

        if (D.NorthArrow != null && BoundsOf(new Marker { North = true }).Contains(at)) return new Marker { North = true };
        if (D.ScaleBar != null && BoundsOf(new Marker()).Contains(at)) return new Marker();

        // Things with an inside, smallest first.
        var candidates = new List<(object Item, Rect R)>();

        foreach (var f in _t.Fields) candidates.Add((f, W(f.Region)));
        foreach (var s in D.Shapes.Where(s => s.Kind == DesignShapeKind.Text)) candidates.Add((s, W(s.Bounds)));
        foreach (var m in _t.Maps) candidates.Add((m, W(m.Region)));
        if (_t.Revisions is { } rev) candidates.Add((rev, W(rev.Region)));

        foreach (var (item, r) in candidates.OrderBy(c => c.R.Width * c.R.Height))
            if (Grow(r, tol).Contains(at)) return item;

        // Lines and box edges.
        foreach (var s in Enumerable.Reverse(D.Shapes))
        {
            if (s.Kind == DesignShapeKind.Line &&
                Distance(at, new Point(s.X1, s.Y1), new Point(s.X2, s.Y2)) <= tol)
                return s;

            if (s.Kind == DesignShapeKind.Box && Corners(W(s.Bounds)).Select((p, i) =>
                    Distance(at, p, Corners(W(s.Bounds))[(i + 1) % 4])).Min() <= tol)
                return s;
        }

        // Viewport frames by their edge too, because they cover most of the sheet.
        foreach (var v in _t.Frames)
            if (Corners(W(v.Region)).Select((p, i) => Distance(at, p, Corners(W(v.Region))[(i + 1) % 4])).Min() <= tol)
                return v;

        // Then the insides of boxes and frames, smallest first.
        var insides = D.Shapes.Where(s => s.Kind == DesignShapeKind.Box).Select(s => ((object)s, W(s.Bounds)))
            .Concat(_t.Frames.Select(v => ((object)v, W(v.Region))))
            .OrderBy(c => c.Item2.Width * c.Item2.Height);

        foreach (var (item, r) in insides)
            if (r.Contains(at)) return item;

        return null;
    }

    private static Rect Grow(Rect r, double by) => new(r.X - by, r.Y - by, r.Width + by * 2, r.Height + by * 2);

    private static double Distance(Point p, Point a, Point b)
    {
        var ab = b - a;
        double len = ab.LengthSquared;
        if (len < 1e-12) return (p - a).Length;

        double t = Math.Clamp(((p - a) * ab) / len, 0, 1);
        return (p - (a + ab * t)).Length;
    }

    /// <summary>Which handle of the picked thing is under a point, or -1.</summary>
    private int HandleAt(Point at)
    {
        if (_selected == null || _selected is Marker) return -1;

        double tol = 7 / _zoom;

        Point[] handles = _selected is DesignShape { Kind: DesignShapeKind.Line } s
            ? new[] { new Point(s.X1, s.Y1), new Point(s.X2, s.Y2) }
            : Corners(BoundsOf(_selected));

        for (int i = 0; i < handles.Length; i++)
            if ((handles[i] - at).Length <= tol) return i;

        return -1;
    }

    private void Drag(int handle, Point to)
    {
        if (_selected is DesignShape { Kind: DesignShapeKind.Line } s)
        {
            if (handle == 0) { s.X1 = to.X; s.Y1 = to.Y; }
            else { s.X2 = to.X; s.Y2 = to.Y; }
            Redraw();
            return;
        }

        var r = BoundsOf(_selected!);
        var c = Corners(r);
        var opposite = c[(handle + 2) % 4];

        SetBounds(_selected, Normal(opposite, to));
    }

    // ================= the mouse =================

    private void ViewDown(object sender, MouseButtonEventArgs e)
    {
        _view.Focus();
        var px = e.GetPosition(_view);

        if (e.ChangedButton == MouseButton.Middle || (e.ChangedButton == MouseButton.Left && Keyboard.IsKeyDown(Key.Space)))
        {
            _panFrom = px;
            _view.CaptureMouse();
            return;
        }

        if (e.ChangedButton != MouseButton.Left) return;

        var at = ToSheet(px);
        var snapped = Snap(at);

        _down = snapped;
        _last = snapped;
        _moved = false;
        _view.CaptureMouse();

        switch (_tool)
        {
            case Tool.Select:
                _handle = HandleAt(at);

                if (_handle < 0)
                {
                    var hit = HitTest(at);

                    if (!Same(hit, _selected))
                    {
                        _selected = hit;
                        ShowProperties();
                        Redraw();
                    }
                }

                if (_selected != null) Checkpoint();
                break;

            case Tool.NorthArrow:
            case Tool.ScaleBar:
                Checkpoint();

                if (_tool == Tool.NorthArrow) D.NorthArrow = new[] { snapped.X, snapped.Y };
                else D.ScaleBar = new[] { snapped.X, snapped.Y };

                _selected = new Marker { North = _tool == Tool.NorthArrow };
                _down = null;
                _view.ReleaseMouseCapture();
                Pick(Tool.Select);
                ShowProperties();
                Redraw();
                break;

            case Tool.Field when LibraryPick() == null:
                Say("Pick a field in the library on the left first.");
                _down = null;
                _view.ReleaseMouseCapture();
                break;
        }
    }

    private static bool Same(object? a, object? b) =>
        ReferenceEquals(a, b) || (a is Marker ma && b is Marker mb && ma.North == mb.North);

    private void ViewMove(object sender, MouseEventArgs e)
    {
        var px = e.GetPosition(_view);

        if (_panFrom is { } from)
        {
            _origin += px - from;
            _panFrom = px;
            Redraw();
            return;
        }

        var at = ToSheet(px);
        Say($"{at.X:0.000}, {at.Y:0.000} in" + (_tool == Tool.Select ? "" : $" — {_tool}"));

        if (_down is not { } start || e.LeftButton != MouseButtonState.Pressed) return;

        var snapped = Snap(at);

        if (_tool == Tool.Line && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            snapped = Math.Abs(snapped.X - start.X) > Math.Abs(snapped.Y - start.Y)
                ? new Point(snapped.X, start.Y)
                : new Point(start.X, snapped.Y);

        if (_tool == Tool.Select)
        {
            if (_selected == null) return;

            if (_handle >= 0) Drag(_handle, snapped);
            else
            {
                double dx = snapped.X - _last.X, dy = snapped.Y - _last.Y;

                if (dx != 0 || dy != 0)
                {
                    MoveBy(_selected, dx, dy);
                    Redraw();
                }
            }

            _moved = true;
            _last = snapped;
            return;
        }

        // A rubber band for whatever is being drawn.
        Redraw();

        if (_tool == Tool.Line)
        {
            var a = ToScreen(start);
            var b = ToScreen(snapped);
            _rubberLine = new Line { X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y, Stroke = Pick1, StrokeThickness = 1.5 };
            _view.Children.Add(_rubberLine);
        }
        else
        {
            Region(Normal(start, snapped), Pick1, Brushes.Transparent, null, true, 1.5);
        }

        _last = snapped;
        _moved = true;
    }

    private void ViewUp(object sender, MouseButtonEventArgs e)
    {
        _view.ReleaseMouseCapture();

        if (_panFrom != null) { _panFrom = null; return; }

        if (_down is not { } start) return;

        _down = null;
        var end = _last;

        if (_tool == Tool.Select)
        {
            if (!_moved && _undo.Count > 0 && _selected != null) _undo.RemoveAt(_undo.Count - 1);
            if (_moved) ShowProperties();
            _handle = -1;
            return;
        }

        var r = Normal(start, end);
        bool tiny = _tool == Tool.Line ? (end - start).Length < 0.05 : r.Width < 0.05 || r.Height < 0.05;

        if (tiny) { Redraw(); return; }

        Checkpoint();

        switch (_tool)
        {
            case Tool.Line:
                _selected = AddShape(new DesignShape
                {
                    Id = D.NextId("L"), Kind = DesignShapeKind.Line,
                    X1 = start.X, Y1 = start.Y, X2 = end.X, Y2 = end.Y,
                });
                break;

            case Tool.Box:
                _selected = AddShape(new DesignShape
                {
                    Id = D.NextId("B"), Kind = DesignShapeKind.Box,
                    X1 = r.Left, Y1 = r.Top, X2 = r.Right, Y2 = r.Bottom,
                });
                break;

            case Tool.Text:
                _selected = AddShape(new DesignShape
                {
                    Id = D.NextId("T"), Kind = DesignShapeKind.Text,
                    X1 = r.Left, Y1 = r.Top, X2 = r.Right, Y2 = r.Bottom,
                    Text = "TEXT", TextHeight = Math.Clamp(Math.Round(r.Height * 0.5 / 0.01) * 0.01, 0.06, 0.5),
                });
                break;

            case Tool.Field when LibraryPick() is { } f:
                _undo.RemoveAt(_undo.Count - 1);
                PlaceField(f, r);
                return;

            case Tool.Viewport:
                var frame = new ViewportFrame { Name = NextFrameName(), Region = S(r), Scale = 40 };
                _t.Frames.Add(frame);
                _selected = frame;
                break;

            case Tool.Map:
                var map = new MapRegion { Name = _t.Maps.Count == 0 ? "VICINITY MAP" : $"MAP {_t.Maps.Count + 1}", Region = S(r) };
                _t.Maps.Add(map);
                _selected = map;
                break;

            case Tool.Revisions:
                _t.Revisions = new RevisionBlock { Region = S(r), Rows = Math.Clamp((int)(r.Height / 0.25) - 1, 1, 20) };
                _selected = _t.Revisions;
                break;
        }

        ShowProperties();
        Redraw();
    }

    private DesignShape AddShape(DesignShape s)
    {
        D.Shapes.Add(s);
        return s;
    }

    private string NextFrameName()
    {
        if (!_t.Frames.Any(f => f.Name == "PLAN")) return "PLAN";
        if (!_t.Frames.Any(f => f.Name == "PROFILE")) return "PROFILE";

        for (int n = 2; ; n++)
            if (!_t.Frames.Any(f => f.Name == $"VIEW {n}")) return $"VIEW {n}";
    }

    private void PlaceField(SmartFieldDefinition f, Rect r)
    {
        Checkpoint();

        // A field goes in one place on a template: dragging it again moves it.
        var had = _t.Fields.FirstOrDefault(p => string.Equals(p.Key, f.Key, StringComparison.OrdinalIgnoreCase));

        if (had != null)
        {
            had.Region = S(r);
            _selected = had;
            Say($"{f.Label} was already on the sheet, so it moved.");
        }
        else
        {
            var placed = new FieldPlacement
            {
                Key = f.Key,
                Region = S(r),
                TextHeight = Math.Clamp(Math.Round(Math.Min(0.13, r.Height * 0.4) / 0.01) * 0.01, 0.06, 0.3),
                LeastHeight = 0.06,
                Wrap = f.Type == FieldType.Paragraph || r.Height > 0.5,
                Heavy = f.Key is "PROJECT" or "SHEET_NO" or "SHEET_TITLE",
            };

            _t.Fields.Add(placed);
            _selected = placed;
            Say($"{f.Label} placed. It is asked for when a new sheet is made.");
        }

        FillLibrary();
        ShowProperties();
        Redraw();
    }

    private void ViewWheel(object sender, MouseWheelEventArgs e)
    {
        var px = e.GetPosition(_view);
        var at = ToSheet(px);

        _zoom = Math.Clamp(_zoom * (e.Delta > 0 ? 1.15 : 1 / 1.15), 2, 600);
        _origin = new Point(px.X - at.X * _zoom, px.Y - at.Y * _zoom);

        Redraw();
    }

    // ================= the keyboard =================

    private void Keys(object sender, KeyEventArgs e)
    {
        // Typing in a box is typing, not a command.
        if (Keyboard.FocusedElement is TextBox) return;

        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);

        switch (e.Key)
        {
            case Key.Delete:
            case Key.Back:
                DeleteSelected();
                e.Handled = true;
                break;

            case Key.Z when ctrl:
                Undo();
                e.Handled = true;
                break;

            case Key.D when ctrl:
                Duplicate();
                e.Handled = true;
                break;

            case Key.Escape:
                if (_tool != Tool.Select) Pick(Tool.Select);
                else { _selected = null; ShowProperties(); Redraw(); }
                e.Handled = true;
                break;

            case Key.Left or Key.Right or Key.Up or Key.Down when _selected != null:
                double by = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? Step * 4 : Step;
                Checkpoint();
                MoveBy(_selected,
                       e.Key == Key.Left ? -by : e.Key == Key.Right ? by : 0,
                       e.Key == Key.Up ? -by : e.Key == Key.Down ? by : 0);
                ShowProperties();
                Redraw();
                e.Handled = true;
                break;
        }
    }

    private void DeleteSelected()
    {
        if (_selected == null) { Say("Nothing is picked."); return; }

        Checkpoint();

        switch (_selected)
        {
            case DesignShape s: D.Shapes.Remove(s); break;
            case FieldPlacement f: _t.Fields.Remove(f); FillLibrary(); break;
            case ViewportFrame v: _t.Frames.Remove(v); break;
            case MapRegion m: _t.Maps.Remove(m); break;
            case RevisionBlock: _t.Revisions = null; break;
            case Marker { North: true }: D.NorthArrow = null; break;
            case Marker: D.ScaleBar = null; break;
        }

        _selected = null;
        ShowProperties();
        Redraw();
    }

    private void Duplicate()
    {
        if (_selected is not DesignShape s)
        {
            Say(_selected == null ? "Nothing is picked." : "Only lines, boxes and text can be copied; a field goes on a sheet once.");
            return;
        }

        Checkpoint();

        var copy = s.Copy();
        copy.Id = D.NextId(s.Kind switch { DesignShapeKind.Line => "L", DesignShapeKind.Box => "B", _ => "T" });
        copy.Name = "";
        copy.X1 += 0.25; copy.X2 += 0.25; copy.Y1 += 0.25; copy.Y2 += 0.25;

        D.Shapes.Add(copy);
        _selected = copy;

        ShowProperties();
        Redraw();
    }

    // ================= saving =================

    private void Save(bool library)
    {
        _t.Id = (_t.Id ?? "").Trim().ToUpperInvariant();

        if (_t.Id.Length == 0)
        {
            MessageBox.Show(this, "The template needs an ID, like C-PLAN or MY-TITLE.", "Sheet Designer",
                            MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (_t.Name.Trim().Length == 0) _t.Name = _t.Id;

        // A designed sheet draws its own furniture: no fixed title block strip, and a margin that puts the
        // standard viewport inside the border.
        _t.TitleBlockWidth = 0;
        _t.Margin = D.Inner(_t.Size).X + 0.1;
        _t.Imported = false;

        var faults = _t.Faults();

        if (faults.Count > 0 &&
            MessageBox.Show(this,
                "This layout has " + faults.Count + " thing(s) to look at:\n\n  " +
                string.Join("\n  ", faults.Take(8)) + (faults.Count > 8 ? "\n  …" : "") +
                "\n\nSave it anyway?",
                "Sheet Designer", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        Result = _t.Copy();
        ToLibrary = library;
        DialogResult = true;
    }

    // ================= look =================

    private Button Push(string text, double width) => new()
    {
        Content = text,
        MinWidth = width,
        Height = 30,
        Padding = new Thickness(8, 0, 8, 0),
        Margin = new Thickness(0, 0, 8, 0),
        Background = Tone("AccentDimBrush", Color.FromRgb(0x2E, 0x5C, 0x99)),
        Foreground = Foreground,
        BorderThickness = new Thickness(0),
    };

    internal static Brush Tone(string key, Color fallback)
    {
        if (Application.Current?.TryFindResource(key) is Brush found) return found;

        var b = new SolidColorBrush(fallback);
        b.Freeze();
        return b;
    }
}

/// <summary>Make a field of the job's own: what it is called, and whether each sheet has its own.</summary>
public sealed class CustomFieldDialog : Window
{
    private readonly TextBox _label = new();
    private readonly TextBox _key = new();
    private readonly ComboBox _type = new();
    private readonly ComboBox _scope = new();
    private readonly TextBox _default = new();
    private bool _keyTouched;

    public SmartFieldDefinition? Made { get; private set; }

    public CustomFieldDialog()
    {
        Title = "New custom field";
        Width = 420;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Background = SheetDesignerWindow.Tone("WindowBrush", Color.FromRgb(0x23, 0x27, 0x2D));
        Foreground = SheetDesignerWindow.Tone("TextBrush", Color.FromRgb(0xE8, 0xEC, 0xF0));

        var panel = new StackPanel { Margin = new Thickness(14) };

        void Row(string text, Control c)
        {
            panel.Children.Add(new TextBlock { Text = text, Margin = new Thickness(0, 6, 0, 2) });
            AutomationProperties.SetName(c, text);
            panel.Children.Add(c);
        }

        Row("What it is called on the sheet and in the dialog", _label);
        Row("Key (short, in capitals)", _key);

        foreach (string t in new[] { "One line", "Several lines", "Date", "Number" }) _type.Items.Add(t);
        _type.SelectedIndex = 0;
        Row("What goes in it", _type);

        _scope.Items.Add("The same on every sheet");
        _scope.Items.Add("Filled in for each sheet");
        _scope.SelectedIndex = 0;
        Row("Is it", _scope);

        Row("Starts as (optional)", _default);

        _label.TextChanged += (_, _) =>
        {
            if (_keyTouched) return;
            _key.Text = KeyFrom(_label.Text);
        };
        _key.PreviewTextInput += (_, _) => _keyTouched = true;

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0),
        };

        var ok = new Button { Content = "Add", Width = 80, Height = 28, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        ok.Click += (_, _) => Make();
        var cancel = new Button { Content = "Cancel", Width = 80, Height = 28, IsCancel = true };

        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        panel.Children.Add(buttons);

        Content = panel;
        Loaded += (_, _) => _label.Focus();
    }

    private static string KeyFrom(string label)
    {
        var chars = label.Trim().ToUpperInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray();
        string key = new string(chars);

        while (key.Contains("__")) key = key.Replace("__", "_");

        return key.Trim('_');
    }

    private void Make()
    {
        string label = _label.Text.Trim();
        string key = KeyFrom(_key.Text.Length > 0 ? _key.Text : label);

        if (label.Length == 0 || key.Length == 0)
        {
            MessageBox.Show(this, "Give the field a name.", Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (SmartFields.Standard.Any(f => string.Equals(f.Key, key, StringComparison.OrdinalIgnoreCase)))
        {
            MessageBox.Show(this, $"{key} is one of the standard fields already. Use that one, or give this a different key.",
                            Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        Made = new SmartFieldDefinition
        {
            Key = key,
            Label = label,
            Group = FieldGroup.Custom,
            Scope = _scope.SelectedIndex == 1 ? FieldScope.Sheet : FieldScope.Project,
            Type = _type.SelectedIndex switch
            {
                1 => FieldType.Paragraph,
                2 => FieldType.Date,
                3 => FieldType.Number,
                _ => FieldType.Text,
            },
            Default = _default.Text,
            Order = 1000 + SmartFields.Project.Count,
        };

        DialogResult = true;
    }
}
