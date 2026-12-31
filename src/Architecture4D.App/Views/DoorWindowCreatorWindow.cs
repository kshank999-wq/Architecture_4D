using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Architecture4D.Core.Families;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Interop;
using Architecture4D.Core.Model;
using Architecture4D.Core.Openings;
using Architecture4D.Core.Parameters;
using Architecture4D.Core.Units;

namespace Architecture4D.App.Views;

/// <summary>
/// The door and window creator (DW-01..06, spec §3): a canvas on the left showing the design in elevation,
/// plan or 3D over the scan snapshot it was captured from, and on the right the catalog of presets, the
/// design options, the parameters by type, and the checks. Everything regenerates through
/// <see cref="OpeningCreator"/>; a design that does not build keeps showing its last valid state with the
/// reason, and is never saved.
/// </summary>
public sealed class DoorWindowCreatorWindow : Window
{
    private enum Tool { None, TraceOutline, TracePanes, PickCorners, Measure }

    private readonly MainWindow _main;
    private readonly Document _doc;
    private readonly UnitSystem _units;

    private OpeningCreator? _creator;
    private int _baseRevision;               // the saved revision this edit started from; 0 for a new family
    private OpeningLayout? _lastGood;
    private bool _dirty;

    // capture
    private readonly Wall? _wall;
    private readonly IReadOnlyList<ScanPoint>? _points;
    private readonly ScanLink? _scan;
    private OpeningEvidence? _wallView;       // the whole wall, to pick corners on
    private OpeningEvidence? _evidence;       // the opening that was captured
    private int _scannedFace = 1;

    private Tool _tool;
    private readonly List<List<Vec2>> _panes = new();

    // ---- controls ----
    private readonly ElevationCanvas _canvas = new();
    private readonly ModelView _model = new() { Visibility = Visibility.Collapsed };
    private bool _model3DStale = true;
    private readonly TextBox _name = new() { Width = 220, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly Border _chip = new() { CornerRadius = new CornerRadius(9), Padding = new Thickness(9, 2, 9, 2), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _chipText = new() { FontSize = 11, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock _status = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _cursor = new() { MinWidth = 160, TextAlignment = TextAlignment.Right };
    private readonly TabControl _tabs = new();
    private readonly ToggleButton _traceOutline = new() { Content = "Trace outline", ToolTip = "Click the outline's corners over the scan; click the first point, double-click or press Enter to close it" };
    private readonly ToggleButton _tracePanes = new() { Content = "Trace panes", ToolTip = "Trace each pane of glass; Apply panes replaces the sash grid with them" };
    private readonly ToggleButton _arc = new() { Content = "Arc", ToolTip = "The next segment is an arc: click a point on it, then its end" };
    private readonly Button _undoBtn = new() { Content = "↶ Undo", IsEnabled = false };
    private readonly Button _redoBtn = new() { Content = "↷ Redo", IsEnabled = false };
    private readonly ToggleButton _measure = new() { Content = "Measure", ToolTip = "Click two points on the scan to read the distance between them, then type it into a parameter. It attaches to nothing." };
    private readonly Slider _overlay = new() { Minimum = 0.15, Maximum = 1, Value = 0.7, Width = 90, VerticalAlignment = VerticalAlignment.Center, ToolTip = "How solid the design is drawn over the scan" };
    private readonly CheckBox _showScan = new() { Content = "Scan", IsChecked = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 4, 0) };

    // catalog
    private readonly TextBox _search = new();
    private readonly ComboBox _kindFilter = new() { ItemsSource = new[] { "All", "Doors", "Windows" }, SelectedIndex = 0, Width = 90 };
    private readonly ListBox _catalog = new() { Height = 360 };
    private readonly Dictionary<string, ImageSource> _thumbs = new();

    // pages rebuilt as the design changes
    private readonly StackPanel _designPage = new() { Margin = new Thickness(10) };
    private readonly StackPanel _paramPage = new() { Margin = new Thickness(10) };
    private readonly StackPanel _checkPage = new() { Margin = new Thickness(10) };
    private readonly StackPanel _capturePage = new() { Margin = new Thickness(10) };
    private readonly ComboBox _types = new() { MinWidth = 150 };

    private DoorWindowCreatorWindow(MainWindow owner, Document doc, Wall? wall = null, IReadOnlyList<ScanPoint>? points = null, ScanLink? scan = null)
    {
        _main = owner; _doc = doc; _units = doc.Project.Units;
        _wall = wall; _points = points; _scan = scan;
        Owner = owner;
        Title = "Door & Window Creator — Architecture 4D";
        Icon = new BitmapImage(new Uri("pack://application:,,,/Assets/Architecture4D.ico"));
        Width = 1360; Height = 860; MinWidth = 980; MinHeight = 620;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Res("WindowBrush");
        Foreground = Res("TextBrush");
        _canvas.Units = _units;

        Content = BuildShell();
        BuildCatalog();
        Wire();
        Closing += (_, e) =>
        {
            if (_dirty && MessageBox.Show(this, "Close without saving the design?", "Door & Window Creator", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
                e.Cancel = true;
        };
    }

    // ================================================================== entry points

    /// <summary>A new door or window, starting from a preset.</summary>
    public static DoorWindowCreatorWindow New(MainWindow owner, Document doc, string presetId = "door-6-panel")
    {
        var w = new DoorWindowCreatorWindow(owner, doc);
        var preset = OpeningPresets.Find(presetId)!;
        w.Begin(OpeningCreator.FromPreset(preset.Id, w.UniqueName(preset.Name + (preset.Kind == OpeningKind.Door ? " Door" : " Window"))), 0);
        return w;
    }

    /// <summary>
    /// The Door Creator or the Window Creator: the same designer, with only that kind's presets and
    /// its own title, so doors and windows each have their own panel.
    /// </summary>
    public static DoorWindowCreatorWindow NewOf(MainWindow owner, Document doc, OpeningKind kind)
    {
        var preset = OpeningPresets.All.First(x => x.Kind == kind);
        var w = New(owner, doc, preset.Id);
        w.LockTo(kind);
        return w;
    }

    /// <summary>Shows only doors or only windows, and says so in the title.</summary>
    public void LockTo(OpeningKind kind)
    {
        _kindFilter.SelectedIndex = kind == OpeningKind.Door ? 1 : 2;
        _kindFilter.Visibility = Visibility.Collapsed;
        Title = (kind == OpeningKind.Door ? "Door Creator" : "Window Creator") + " — Architecture 4D";
        FilterCatalog();
    }

    /// <summary>Opens a saved creator family; with an instance, its capture (if any) is shown under it.</summary>
    public static DoorWindowCreatorWindow Edit(MainWindow owner, Document doc, FamilyDefinition family, FamilyInstance? instance = null)
    {
        Wall? wall = instance?.HostId is { } h ? doc.Project.Find<Wall>(h) : null;
        var w = new DoorWindowCreatorWindow(owner, doc, wall);
        if (instance?.EvidenceId is { } eid) w._evidence = doc.Project.Evidence.FirstOrDefault(e => e.Id == eid);
        w.Begin(OpeningCreator.Edit(family, instance?.TypeName), family.Version);
        if (family.Category is Category.Doors or Category.Windows) w.LockTo(family.Category == Category.Doors ? OpeningKind.Door : OpeningKind.Window);
        return w;
    }

    /// <summary>Capture (Phase 1): the whole wall's scan in elevation, to pick an opening's two corners on.</summary>
    public static DoorWindowCreatorWindow Capture(MainWindow owner, Document doc, Wall wall, IReadOnlyList<ScanPoint> points, ScanLink? scan)
    {
        var w = new DoorWindowCreatorWindow(owner, doc, wall, points, scan);
        w.BeginCapture();
        return w;
    }

    private void Begin(OpeningCreator creator, int baseRevision)
    {
        if (_creator != null) _creator.HistoryChanged -= UpdateUndoButtons;
        _creator = creator;
        _creator.HistoryChanged += UpdateUndoButtons;
        UpdateUndoButtons();
        _baseRevision = baseRevision;
        _name.Text = creator.Family.Name;
        _lastGood = null;
        _panes.Clear();
        _canvas.Traced.Clear();
        _canvas.Corners.Clear();
        ShowEvidenceSnapshot();
        RebuildDesign();
        RebuildParameters();
        Regenerate();
        UpdateChip();
        _tabs.SelectedIndex = _wallView != null ? 1 : 0;
        Dispatcher.BeginInvoke(() => _canvas.Fit(), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    // ================================================================== undo

    private void UndoRedo(bool redo)
    {
        if (_creator == null) return;
        CancelTrace();
        var done = redo ? _creator.Redo() : _creator.Undo();
        if (done == null) { Status(redo ? "Nothing to redo." : "Nothing to undo."); return; }
        _name.Text = _creator.Family.Name;
        _dirty = true;
        RebuildDesign();
        RebuildParameters();
        Regenerate();
        Status((redo ? "Redid " : "Undid ") + done + ".");
    }

    private void UpdateUndoButtons()
    {
        _undoBtn.IsEnabled = _creator?.CanUndo == true;
        _redoBtn.IsEnabled = _creator?.CanRedo == true;
        _undoBtn.ToolTip = _creator?.UndoName is { } u ? $"Undo {u} (Ctrl+Z)" : "Nothing to undo";
        _redoBtn.ToolTip = _creator?.RedoName is { } r ? $"Redo {r} (Ctrl+Y)" : "Nothing to redo";
    }

    // ================================================================== layout

    private UIElement BuildShell()
    {
        var root = new DockPanel();

        // ---- header: the logo, the family name, its status, and the save buttons ----
        var header = new DockPanel { Background = Res("ChromeBrush"), Height = 54, LastChildFill = false };
        var logo = new Image
        {
            Source = new BitmapImage(new Uri("pack://application:,,,/Assets/logo-wordmark.png")),
            Height = 40, Margin = new Thickness(12, 7, 16, 7), VerticalAlignment = VerticalAlignment.Center,
        };
        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
        header.Children.Add(logo);
        header.Children.Add(new Border { Width = 1, Background = Res("BorderBrush"), Margin = new Thickness(0, 12, 14, 12) });
        header.Children.Add(new TextBlock { Text = "Door & Window Creator", FontSize = 17, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 0) });
        header.Children.Add(new TextBlock { Text = "Component", Foreground = Res("TextSubtleBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        _name.Height = 26;
        header.Children.Add(_name);
        _chip.Child = _chipText;
        header.Children.Add(_chip);

        var place = Btn("Save and place", true);
        var save = Btn("Save to project");
        place.Click += (_, _) => SaveAndPlace();
        save.Click += (_, _) => Save();
        DockPanel.SetDock(place, Dock.Right); DockPanel.SetDock(save, Dock.Right);
        place.Margin = new Thickness(6, 12, 12, 12); save.Margin = new Thickness(6, 12, 0, 12);
        header.Children.Add(place);
        header.Children.Add(save);
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);

        // ---- status bar ----
        var statusBar = new DockPanel { Background = Res("ChromeBrush"), Height = 26 };
        _cursor.Foreground = Res("TextSubtleBrush"); _cursor.Margin = new Thickness(8, 4, 12, 4);
        DockPanel.SetDock(_cursor, Dock.Right);
        statusBar.Children.Add(_cursor);
        _status.Margin = new Thickness(12, 4, 8, 4);
        statusBar.Children.Add(_status);
        DockPanel.SetDock(statusBar, Dock.Bottom);
        root.Children.Add(statusBar);

        // ---- body: canvas | splitter | panels ----
        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 420 });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(400), MinWidth = 320 });

        var left = new DockPanel();
        var bar = new WrapPanel { Background = Res("PanelHeaderBrush") };
        foreach (var b in new[] { _undoBtn, _redoBtn }) { b.Margin = new Thickness(b == _undoBtn ? 8 : 3, 4, 3, 4); b.Padding = new Thickness(8, 2, 8, 2); bar.Children.Add(b); }
        _undoBtn.Click += (_, _) => UndoRedo(false);
        _redoBtn.Click += (_, _) => UndoRedo(true);
        bar.Children.Add(Sep());
        var elev = new RadioButton { Content = "Elevation", IsChecked = true, GroupName = "view" };
        var plan = new RadioButton { Content = "Plan", GroupName = "view" };
        var three = new RadioButton { Content = "3D", GroupName = "view" };
        foreach (var r in new[] { elev, plan, three }) { r.Margin = new Thickness(8, 6, 4, 6); r.Foreground = Res("TextBrush"); r.VerticalAlignment = VerticalAlignment.Center; bar.Children.Add(r); }
        elev.Checked += (_, _) => SetView(false, false);
        plan.Checked += (_, _) => SetView(true, false);
        three.Checked += (_, _) => SetView(false, true);
        bar.Children.Add(Sep());
        foreach (var t in new[] { _traceOutline, _tracePanes, _arc }) { t.Margin = new Thickness(3, 4, 3, 4); t.Padding = new Thickness(8, 2, 8, 2); bar.Children.Add(t); }
        var applyPanes = Btn("Apply panes"); applyPanes.Margin = new Thickness(3, 4, 3, 4);
        applyPanes.Click += (_, _) => ApplyPanes();
        bar.Children.Add(applyPanes);
        var clear = Btn("Clear traces"); clear.Margin = new Thickness(3, 4, 3, 4);
        clear.Click += (_, _) => { CancelTrace(); _panes.Clear(); _canvas.Traced.Clear(); _canvas.InvalidateVisual(); };
        bar.Children.Add(clear);
        bar.Children.Add(Sep());
        _measure.Margin = new Thickness(3, 4, 3, 4); _measure.Padding = new Thickness(8, 2, 8, 2);
        bar.Children.Add(_measure);
        _showScan.Foreground = Res("TextBrush");
        bar.Children.Add(_showScan);
        bar.Children.Add(new TextBlock { Text = "Design", Foreground = Res("TextSubtleBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) });
        bar.Children.Add(_overlay);
        var fit = Btn("Fit"); fit.Margin = new Thickness(3, 4, 8, 4);
        fit.Click += (_, _) => _canvas.Fit();
        bar.Children.Add(fit);
        DockPanel.SetDock(bar, Dock.Top);
        left.Children.Add(bar);
        var views = new Grid();
        views.Children.Add(_canvas);
        views.Children.Add(_model);
        left.Children.Add(views);
        body.Children.Add(left);

        var split = new GridSplitter { Width = 5, HorizontalAlignment = HorizontalAlignment.Stretch, Background = Res("BorderSoftBrush") };
        Grid.SetColumn(split, 1);
        body.Children.Add(split);

        _tabs.Background = Res("PanelBrush");
        _tabs.Items.Add(Page("Catalog", CatalogPage()));
        _tabs.Items.Add(Page("Design", _designPage));
        _tabs.Items.Add(Page("Parameters", _paramPage));
        _tabs.Items.Add(Page("Checks", _checkPage));
        Grid.SetColumn(_tabs, 2);
        body.Children.Add(_tabs);
        root.Children.Add(body);
        return root;
    }

    private void SetView(bool plan, bool threeD)
    {
        _canvas.PlanMode = plan;
        _canvas.Visibility = threeD ? Visibility.Collapsed : Visibility.Visible;
        _model.Visibility = threeD ? Visibility.Visible : Visibility.Collapsed;
        if (threeD && _model3DStale) Build3D();
        if (!threeD) _canvas.Fit();
    }

    private UIElement CatalogPage()
    {
        var p = new StackPanel { Margin = new Thickness(10) };
        p.Children.Add(Note("Start from a preset. Double-click one, or select it and press Start. Your traced outline and capture are kept."));
        var row = new DockPanel { Margin = new Thickness(0, 8, 0, 6) };
        DockPanel.SetDock(_kindFilter, Dock.Right);
        _kindFilter.Margin = new Thickness(6, 0, 0, 0);
        row.Children.Add(_kindFilter);
        _search.ToolTip = "Search presets: name, operation or style (\"glazed\", \"hung\", \"arched\")";
        row.Children.Add(_search);
        p.Children.Add(row);
        p.Children.Add(_catalog);
        var start = Btn("Start from this preset", true);
        start.HorizontalAlignment = HorizontalAlignment.Left;
        start.Margin = new Thickness(0, 8, 0, 0);
        start.Click += (_, _) => StartFromSelectedPreset();
        p.Children.Add(start);
        return p;
    }

    private void BuildCatalog()
    {
        foreach (var preset in OpeningPresets.All)
        {
            try { _thumbs[preset.Id] = ElevationCanvas.Thumbnail(OpeningCreator.FromPreset(preset.Id, preset.Name).Evaluate(), 54, 70); }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException) { /* a preset that does not draw still lists */ }
        }
        FilterCatalog();
    }

    private void FilterCatalog()
    {
        OpeningKind? kind = _kindFilter.SelectedIndex switch { 1 => OpeningKind.Door, 2 => OpeningKind.Window, _ => null };
        _catalog.Items.Clear();
        foreach (var preset in OpeningPresets.Search(_search.Text, kind))
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2), Tag = preset.Id };
            item.Children.Add(new Border
            {
                Width = 58, Height = 74, Background = Res("ViewportBrush"), CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 10, 0),
                Child = _thumbs.TryGetValue(preset.Id, out var img) ? new Image { Source = img, Width = 54, Height = 70 } : null,
            });
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = preset.Name, FontWeight = FontWeights.SemiBold, Foreground = Res("TextBrush") });
            text.Children.Add(new TextBlock { Text = $"{preset.Group} · {string.Join(", ", preset.Tags)}", Foreground = Res("TextSubtleBrush"), FontSize = 11, TextWrapping = TextWrapping.Wrap, MaxWidth = 260 });
            item.Children.Add(text);
            _catalog.Items.Add(item);
        }
    }

    private void Wire()
    {
        _search.TextChanged += (_, _) => FilterCatalog();
        _kindFilter.SelectionChanged += (_, _) => FilterCatalog();
        _catalog.MouseDoubleClick += (_, _) => StartFromSelectedPreset();
        _showScan.Checked += (_, _) => { _canvas.ShowSnapshot = true; _canvas.InvalidateVisual(); };
        _showScan.Unchecked += (_, _) => { _canvas.ShowSnapshot = false; _canvas.InvalidateVisual(); };
        _overlay.ValueChanged += (_, _) => { _canvas.DesignOpacity = _overlay.Value; _canvas.InvalidateVisual(); };
        _measure.Checked += (_, _) => SetTool(Tool.Measure);
        _measure.Unchecked += (_, _) => { if (_tool == Tool.Measure) SetTool(Tool.None); };
        _traceOutline.Checked += (_, _) => SetTool(Tool.TraceOutline);
        _tracePanes.Checked += (_, _) => SetTool(Tool.TracePanes);
        _traceOutline.Unchecked += (_, _) => { if (_tool == Tool.TraceOutline) SetTool(Tool.None); };
        _tracePanes.Unchecked += (_, _) => { if (_tool == Tool.TracePanes) SetTool(Tool.None); };
        _arc.Checked += (_, _) => Status("Arc: click a point on the arc, then its end.");
        _name.LostFocus += (_, _) => { if (_creator != null && _name.Text.Trim().Length > 0 && _creator.Family.Name != _name.Text.Trim()) { _creator.Rename(_name.Text); _dirty = true; } };
        _types.SelectionChanged += (_, _) =>
        {
            if (_creator != null && _types.SelectedItem is string t && t != _creator.ActiveType) { _creator.UseType(t); RebuildParameters(); Regenerate(); }
        };
        _canvas.WorldClick += OnCanvasClick;
        _canvas.WorldMove += m =>
        {
            _cursor.Text = $"{Length.Format(m.X, _units)} , {Length.Format(m.Y, _units)}";
            if (_canvas.Hover is { } h) Status($"{h.Component}: {h.Name} · {h.Material}");
        };
        PreviewKeyDown += (_, e) =>
        {
            // a text box keeps its own undo for what is being typed; everywhere else Ctrl+Z is the design's
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0, shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (ctrl && Keyboard.FocusedElement is not TextBox && (e.Key == Key.Z || e.Key == Key.Y))
            {
                UndoRedo(e.Key == Key.Y || shift);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Escape && _canvas.MeasurePoints.Count > 0) { _canvas.MeasurePoints.Clear(); _canvas.InvalidateVisual(); e.Handled = true; }
            else if (e.Key == Key.Escape && _canvas.Trace.Count > 0) { CancelTrace(); e.Handled = true; }
            else if (e.Key == Key.Escape && _canvas.Corners.Count > 0 && _tool == Tool.PickCorners) { _canvas.Corners.Clear(); _canvas.InvalidateVisual(); e.Handled = true; }
            else if (e.Key == Key.Enter && _canvas.Trace.Count >= 3 && Keyboard.FocusedElement is not TextBox) { CloseTrace(); e.Handled = true; }
        };
    }

    // ================================================================== regeneration

    private void Regenerate()
    {
        if (_creator == null) return;
        OpeningLayout layout;
        try { layout = _creator.Evaluate(); }
        catch (Exception e) when (e is FormulaException or InvalidOperationException or ArgumentException)
        {
            _canvas.ShowLayout(_lastGood, e.Message);
            Status(e.Message);
            return;
        }
        var firstError = layout.Diagnostics.FirstOrDefault(d => d.Severity == Severity.Error);
        if (firstError == null) _lastGood = layout;
        _canvas.ShowLayout(firstError == null ? layout : _lastGood ?? layout,
            firstError == null ? null : $"Not built: {firstError.Component}: {firstError.Message}" + (firstError.Parameter != null ? $"  [{firstError.Parameter}]" : "") + (_lastGood != null ? "\nShowing the last design that built." : ""));
        RebuildChecks(layout);
        _model3DStale = true;
        if (_model.Visibility == Visibility.Visible) Build3D();
        if (firstError == null)
        {
            int warn = layout.Diagnostics.Count(d => d.Severity == Severity.Warning);
            Status(warn == 0 ? $"{_creator.ActiveType}: builds. {layout.Pieces.Count} parts." : $"{_creator.ActiveType}: builds with {warn} warning(s); see Checks.");
        }
        else Status(firstError.ToString());
    }

    private void Changed() { _dirty = true; Regenerate(); }

    /// <summary>The design placed in a short wall of its own, so the 3D view shows the cut, casing and sill in context.</summary>
    private void Build3D()
    {
        _model3DStale = false;
        if (_creator == null) return;
        var p = Project.CreateNew("creator preview");
        var fam = FamilyDefinition.FromJson(_creator.Family.ToJson());
        fam.Name = "preview";
        p.Families.Add(fam);
        var rp = _creator.Resolve();
        double width = (_lastGood?.Derived.GetValueOrDefault("Frame Outside Width") ?? rp.Num("Width")) + 4;
        string asm = _wall?.Assembly ?? "Generic - 8\" Concrete";
        if (p.Assembly(asm) == null) asm = p.Assemblies.First(a => a.Category == Category.Walls).Name;
        var wall = new Wall { LevelId = p.Levels[0].Id, Start = new Vec2(-width / 2, 0), End = new Vec2(width / 2, 0), Assembly = asm, Height = Math.Max(8, rp.Num("Height") + rp.Num("Sill Height", 0) + 1.5) };
        p.Elements.Add(wall);
        var fi = FamilyInstance.Create(p, "preview", _creator.ActiveType);
        fi.LevelId = wall.LevelId; fi.HostId = wall.Id; fi.OffsetAlongHost = width / 2;
        p.Elements.Add(fi);
        var doc = new Document(p);
        doc.RegenerateAll();
        _model.Show(doc);
        _model.ZoomExtents(doc);
    }

    // ================================================================== design page

    private void RebuildDesign()
    {
        _designPage.Children.Clear();
        if (_creator == null) return;
        var a = _creator.Assembly;
        bool door = a.Kind == OpeningKind.Door;

        _designPage.Children.Add(Heading(door ? "Door" : "Window"));
        if (door)
            AddCombo("Operation", Enum.GetValues<DoorOperation>(), a.DoorOperation, (x, v) => x.DoorOperation = v);
        else
            AddCombo("Operation", Enum.GetValues<WindowOperation>(), a.WindowOperation, (x, v) => x.WindowOperation = v);
        var shapes = Enum.GetValues<OpeningShape>().Where(s => s != OpeningShape.Custom || a.Shape == OpeningShape.Custom).ToArray();
        AddCombo("Shape", shapes, a.Shape, (x, v) => x.Shape = v);
        if (a.Shape is OpeningShape.Arch)
            AddCombo("Arch on resize", Enum.GetValues<ArchRule>(), a.ArchRule, (x, v) => x.ArchRule = v, "Fixed rise keeps Arch Rise; proportional keeps Arch Rise Ratio × Width");

        if (door)
        {
            _designPage.Children.Add(Heading("Leaf"));
            AddCombo("Panel style", Enum.GetValues<PanelStyle>(), a.PanelStyle, (x, v) => x.PanelStyle = v);
            AddText("Panel grid", GridText(a), (x, t) =>
            {
                x.Cells = ParseGrid(t);
                while (x.RowWeights.Count > x.Cells.Count) x.RowWeights.RemoveAt(x.RowWeights.Count - 1);
            }, "Rows from the bottom, separated by spaces: P panel, G glass, L louver. \"PP PP PP\" is six panels; empty is a flush leaf.");
            AddText("Row heights", string.Join(" ", a.RowWeights.Select(w => w.ToString("0.##", CultureInfo.InvariantCulture))), (x, t) =>
            {
                x.RowWeights = t.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToList();
            }, "Relative heights of the rows, bottom first: \"1.6 1.6 1\". Empty makes them equal.");
        }
        else
        {
            _designPage.Children.Add(Heading("Glazing"));
            AddCombo("Grille", Enum.GetValues<GrillePattern>(), a.Grille, (x, v) => x.Grille = v, "Grille columns and rows are on the Parameters page");
            if (a.CustomPanes is { Count: > 0 })
            {
                var revert = Btn($"Remove {a.CustomPanes.Count} traced pane(s)");
                revert.HorizontalAlignment = HorizontalAlignment.Left;
                revert.Click += (_, _) => { _creator.Change(x => x.CustomPanes = null, "Remove traced panes"); RebuildDesign(); Changed(); };
                _designPage.Children.Add(revert);
            }
        }

        _designPage.Children.Add(Heading("Trim"));
        AddCheck("Interior casing", a.Casing, (x, v) => x.Casing = v);
        AddCheck(door ? "Exterior casing" : "Exterior trim", a.ExteriorCasing, (x, v) => x.ExteriorCasing = v);
        if (door) AddCheck("Threshold", a.Threshold, (x, v) => x.Threshold = v);
        else
        {
            AddCheck("Exterior sill", a.Sill, (x, v) => x.Sill = v);
            AddCheck("Interior stool", a.Stool, (x, v) => x.Stool = v);
            AddCheck("Apron under the stool", a.Apron, (x, v) => x.Apron = v);
        }

        _designPage.Children.Add(Heading("Hardware"));
        BuildHardware(a);
    }

    private void BuildHardware(OpeningAssembly a)
    {
        var list = new ListBox { Height = 120 };
        void Fill()
        {
            list.Items.Clear();
            foreach (var h in _creator!.Assembly.Hardware)
                list.Items.Add($"{h.Kind}{(h.Count > 1 ? " ×" + h.Count : "")} — {h.Anchor}, {h.Along} up, {h.Inset} in, {h.Face}");
        }
        Fill();
        _designPage.Children.Add(list);

        var kinds = new ComboBox { ItemsSource = Enum.GetValues<HardwareKind>(), SelectedIndex = 0, Width = 110 };
        var add = Btn("Add"); var remove = Btn("Remove");
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 6) };
        row.Children.Add(kinds); add.Margin = remove.Margin = new Thickness(6, 0, 0, 0);
        row.Children.Add(add); row.Children.Add(remove);
        _designPage.Children.Add(row);

        var along = new TextBox(); var inset = new TextBox(); var count = new TextBox();
        var anchor = new ComboBox { ItemsSource = Enum.GetValues<HardwareAnchor>() };
        var face = new ComboBox { ItemsSource = Enum.GetValues<HardwareFace>() };
        var editor = new Grid { IsEnabled = false };
        editor.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
        editor.ColumnDefinitions.Add(new ColumnDefinition());
        int r = 0;
        void Row(string label, FrameworkElement c)
        {
            editor.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var l = new TextBlock { Text = label, Foreground = Res("TextSubtleBrush"), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(l, r); Grid.SetRow(c, r); Grid.SetColumn(c, 1);
            c.Margin = new Thickness(0, 2, 0, 2);
            editor.Children.Add(l); editor.Children.Add(c);
            r++;
        }
        Row("Anchor", anchor); Row("Up from bottom", along); Row("In from edge", inset); Row("Count", count); Row("Face", face);
        _designPage.Children.Add(editor);

        List<HardwareItem> Items() => _creator!.Assembly.Hardware;
        HardwareItem? Sel() => list.SelectedIndex >= 0 && list.SelectedIndex < Items().Count ? Items()[list.SelectedIndex] : null;
        bool loading = false;
        list.SelectionChanged += (_, _) =>
        {
            var h = Sel();
            editor.IsEnabled = h != null;
            if (h == null) return;
            loading = true;
            anchor.SelectedItem = h.Anchor; face.SelectedItem = h.Face;
            along.Text = h.Along; inset.Text = h.Inset; count.Text = h.Count.ToString(CultureInfo.InvariantCulture);
            loading = false;
        };
        void Commit()
        {
            if (loading || Sel() is not { } h) return;
            int index = list.SelectedIndex;
            int n;
            try
            {
                FamilyGeometry.F(along.Text); FamilyGeometry.F(inset.Text); // reject a formula that does not parse
                n = Math.Clamp(int.Parse(count.Text, CultureInfo.InvariantCulture), 1, 8);
            }
            catch (Exception e) when (e is FormulaException or FormatException or OverflowException) { Status("Hardware: " + e.Message); return; }
            _creator!.Edit(h.Kind.ToString(), () =>
            {
                h.Along = along.Text.Trim(); h.Inset = inset.Text.Trim(); h.Count = n;
                h.Anchor = (HardwareAnchor)anchor.SelectedItem; h.Face = (HardwareFace)face.SelectedItem;
            });
            Fill(); list.SelectedIndex = index;
            Changed();
        }
        foreach (var t in new[] { along, inset, count }) { t.LostFocus += (_, _) => Commit(); t.KeyDown += (_, e) => { if (e.Key == Key.Enter) Commit(); }; }
        anchor.SelectionChanged += (_, _) => Commit();
        face.SelectionChanged += (_, _) => Commit();
        add.Click += (_, _) =>
        {
            var kind = (HardwareKind)kinds.SelectedItem;
            var item = new HardwareItem { Kind = kind };
            if (kind == HardwareKind.Hinge) { item.Anchor = HardwareAnchor.HingeEdge; item.Count = 3; item.Along = "0"; item.Inset = "0"; item.Face = HardwareFace.Exterior; }
            if (kind is HardwareKind.Closer) { item.Anchor = HardwareAnchor.LeafTop; item.Along = "4\""; item.Inset = "0"; item.Face = HardwareFace.Interior; }
            if (kind is HardwareKind.KickPlate) { item.Anchor = HardwareAnchor.LeafBottom; item.Along = "10\""; item.Inset = "0"; }
            if (kind is HardwareKind.PushBar) { item.Anchor = HardwareAnchor.LeafCenter; item.Along = "38\""; item.Face = HardwareFace.Interior; }
            _creator!.Hardware(item);
            Fill(); list.SelectedIndex = Items().Count - 1;
            Changed();
        };
        remove.Click += (_, _) => { if (Sel() is { } h) { _creator!.Edit("Remove " + h.Kind, () => { Items().Remove(h); }); Fill(); Changed(); } };
    }

    private static string GridText(OpeningAssembly a) =>
        string.Join(" ", a.Cells.Select(row => new string(row.Select(c => c switch { CellFill.Glass => 'G', CellFill.Louver => 'L', _ => 'P' }).ToArray())));

    private static List<List<CellFill>> ParseGrid(string text) =>
        text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(row => row.ToUpperInvariant().Select(ch => ch switch
        {
            'P' => CellFill.Panel, 'G' => CellFill.Glass, 'L' => CellFill.Louver,
            _ => throw new FormatException($"'{ch}' is not P, G or L"),
        }).ToList()).ToList();

    private void AddCombo<T>(string label, IReadOnlyList<T> values, T current, Action<OpeningAssembly, T> set, string? tip = null) where T : struct, Enum
    {
        var c = new ComboBox { ItemsSource = values.Select(v => Spaced(v.ToString())).ToList(), SelectedIndex = Math.Max(0, values.ToList().IndexOf(current)), ToolTip = tip };
        c.SelectionChanged += (_, _) =>
        {
            if (_creator == null || c.SelectedIndex < 0) return;
            _creator.Change(x => set(x, values[c.SelectedIndex]), label);
            RebuildDesign();
            Changed();
        };
        _designPage.Children.Add(Labeled(label, c));
    }

    private void AddText(string label, string value, Action<OpeningAssembly, string> set, string tip)
    {
        var t = new TextBox { Text = value, ToolTip = tip };
        void Commit()
        {
            if (_creator == null) return;
            try { _creator.Change(x => set(x, t.Text.Trim()), label); }
            catch (Exception e) when (e is FormatException or OverflowException) { t.BorderBrush = Brushes.IndianRed; Status($"{label}: {e.Message}"); return; }
            t.ClearValue(Control.BorderBrushProperty);
            Changed();
        }
        t.LostFocus += (_, _) => Commit();
        t.KeyDown += (_, e) => { if (e.Key == Key.Enter) Commit(); };
        _designPage.Children.Add(Labeled(label, t));
        _designPage.Children.Add(Note(tip));
    }

    private void AddCheck(string label, bool value, Action<OpeningAssembly, bool> set)
    {
        var c = new CheckBox { Content = label, IsChecked = value, Foreground = Res("TextBrush"), Margin = new Thickness(0, 4, 0, 2) };
        c.Checked += (_, _) => { _creator?.Change(x => set(x, true), label); Changed(); };
        c.Unchecked += (_, _) => { _creator?.Change(x => set(x, false), label); Changed(); };
        _designPage.Children.Add(c);
    }

    // ================================================================== parameters page

    private void RebuildParameters()
    {
        _paramPage.Children.Clear();
        if (_creator == null) return;
        var f = _creator.Family;

        var typeRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var dup = Btn("Duplicate…"); var addType = Btn("New…");
        dup.ToolTip = "A copy of this type under a new name; the original type is not changed";
        addType.ToolTip = "A new type with the component's defaults";
        dup.Margin = addType.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(addType, Dock.Right); DockPanel.SetDock(dup, Dock.Right);
        typeRow.Children.Add(addType); typeRow.Children.Add(dup);
        typeRow.Children.Add(new TextBlock { Text = "Type", Foreground = Res("TextSubtleBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        _types.ItemsSource = f.Types.Keys.ToList();
        _types.SelectedItem = _creator.ActiveType;
        if (_types.Parent is Panel old) old.Children.Remove(_types);
        typeRow.Children.Add(_types);
        _paramPage.Children.Add(typeRow);
        dup.Click += (_, _) =>
        {
            var n = Ask("Duplicate type", "Name of the new type:", _creator.ActiveType + " copy");
            if (n == null) return;
            try { _creator.DuplicateType(_creator.ActiveType, n); }
            catch (ArgumentException e) { Status(e.Message); return; }
            RebuildParameters(); Changed();
        };
        addType.Click += (_, _) =>
        {
            var n = Ask("New type", "Name of the new type:", "Type " + (f.Types.Count + 1));
            if (n == null) return;
            try { _creator.AddType(n); _creator.UseType(n); }
            catch (ArgumentException e) { Status(e.Message); return; }
            RebuildParameters(); Changed();
        };

        var resolved = _creator.Resolve();
        var mats = _doc.Project.Materials.Select(m => m.Name).OrderBy(n => n).ToList();
        foreach (var group in f.Parameters.GroupBy(d => d.Group))
        {
            _paramPage.Children.Add(Heading(group.Key));
            foreach (var d in group)
            {
                FrameworkElement editor;
                if (d.Formula != null)
                {
                    editor = new TextBlock { Text = Show(d, resolved.Get(d.Name)), Foreground = Res("TextSubtleBrush"), ToolTip = "= " + d.Formula, VerticalAlignment = VerticalAlignment.Center };
                }
                else if (d.Kind == ParamKind.Material)
                {
                    var c = new ComboBox { ItemsSource = mats, IsEditable = true, Text = resolved.Text(d.Name) };
                    c.SelectionChanged += (_, _) => { if (c.SelectedItem is string s) SetParam(d, s, c); };
                    c.LostFocus += (_, _) => { if (c.Text != resolved.Text(d.Name)) SetParam(d, c.Text, c); };
                    editor = c;
                }
                else if (d.Kind == ParamKind.Boolean)
                {
                    var c = new CheckBox { IsChecked = resolved.Flag(d.Name), VerticalAlignment = VerticalAlignment.Center };
                    c.Checked += (_, _) => SetParam(d, true, c);
                    c.Unchecked += (_, _) => SetParam(d, false, c);
                    editor = c;
                }
                else
                {
                    var t = new TextBox { Text = Show(d, resolved.Get(d.Name)) };
                    string before = t.Text;
                    void Commit() { if (t.Text != before) { if (SetParam(d, t.Text, t)) before = t.Text; } }
                    t.LostFocus += (_, _) => Commit();
                    t.KeyDown += (_, e) => { if (e.Key == Key.Enter) Commit(); };
                    editor = t;
                }
                _paramPage.Children.Add(ParamRow(d, editor));
            }
        }
    }

    private FrameworkElement ParamRow(ParameterDef d, FrameworkElement editor)
    {
        var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(62) });
        var label = new TextBlock { Text = d.Name, VerticalAlignment = VerticalAlignment.Center, Foreground = Res(d.IsType ? "TextBrush" : "TextSubtleBrush"), ToolTip = d.IsType ? "Type parameter: every instance of this type" : "Instance parameter: set per placement" };
        g.Children.Add(label);
        Grid.SetColumn(editor, 1);
        g.Children.Add(editor);
        // provenance (§9): measured, inferred, preset or manual
        var source = _evidence?.Provenance.TryGetValue(d.Name, out var pv) == true ? pv : (Provenance?)null;
        if (source != null)
        {
            var tag = new Border
            {
                CornerRadius = new CornerRadius(7), Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(5, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(source switch { Provenance.Measured => Color.FromRgb(0x1F, 0x6B, 0x4F), Provenance.Inferred => Color.FromRgb(0x6B, 0x55, 0x1F), _ => Color.FromRgb(0x55, 0x5A, 0x62) }),
                Child = new TextBlock { Text = source.ToString()!.ToLowerInvariant(), FontSize = 10, Foreground = Brushes.White },
                ToolTip = source == Provenance.Measured ? "Measured from the scan" : source == Provenance.Inferred ? "Worked out from the scan and the frame sizes" : "Typed in",
            };
            Grid.SetColumn(tag, 2);
            g.Children.Add(tag);
        }
        return g;
    }

    private bool SetParam(ParameterDef d, object value, Control editor)
    {
        if (_creator == null) return false;
        try
        {
            // a length typed in the project's units (a bare number is mm in a metric project)
            if (value is string s && d.Kind == ParamKind.Length)
            {
                if (!Length.TryParse(s, _units, out var feet)) throw new FormulaException($"'{s}' is not a length");
                value = feet;
            }
            _creator.Set(d.Name, value);
        }
        catch (Exception e) when (e is FormulaException or ArgumentException)
        {
            editor.BorderBrush = Brushes.IndianRed;
            Status($"{d.Name}: {e.Message}");
            return false;
        }
        editor.ClearValue(Control.BorderBrushProperty);
        if (_evidence != null && _evidence.Provenance.ContainsKey(d.Name)) _evidence.Provenance[d.Name] = Provenance.Manual;
        Changed();
        RefreshComputed();
        return true;
    }

    /// <summary>Formula parameters change when what they read changes; the rest keep what was typed.</summary>
    private void RefreshComputed()
    {
        if (_creator == null) return;
        var resolved = _creator.Resolve();
        foreach (var g in _paramPage.Children.OfType<Grid>())
            if (g.Children.OfType<TextBlock>().FirstOrDefault() is { } label &&
                _creator.Family.Parameters.FirstOrDefault(p => p.Name == label.Text) is { Formula: not null } d &&
                g.Children.OfType<TextBlock>().Skip(1).FirstOrDefault() is { } value)
                value.Text = Show(d, resolved.Get(d.Name));
    }

    private string Show(ParameterDef d, object? v) => d.Kind switch
    {
        ParamKind.Length when v is double x => Length.Format(x, _units),
        ParamKind.Angle when v is double x => x.ToString("0.##", CultureInfo.InvariantCulture) + "°",
        ParamKind.Area when v is double x => x.ToString("0.##", CultureInfo.InvariantCulture) + " SF",
        _ when v is double x => x.ToString("0.###", CultureInfo.InvariantCulture),
        _ => Convert.ToString(v, CultureInfo.InvariantCulture) ?? "",
    };

    // ================================================================== checks page

    private void RebuildChecks(OpeningLayout layout)
    {
        _checkPage.Children.Clear();
        _checkPage.Children.Add(Heading("Diagnostics"));
        if (layout.Diagnostics.Count == 0) _checkPage.Children.Add(Note("No problems: every component builds."));
        foreach (var d in layout.Diagnostics)
            _checkPage.Children.Add(new TextBlock
            {
                Text = (d.Severity == Severity.Error ? "✖ " : d.Severity == Severity.Warning ? "▲ " : "• ") + $"{d.Component}: {d.Message}" + (d.Parameter != null ? $"  [{d.Parameter}]" : ""),
                Foreground = d.Severity == Severity.Error ? Brushes.IndianRed : d.Severity == Severity.Warning ? Brushes.Goldenrod : Res("TextBrush"),
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2),
            });

        _checkPage.Children.Add(Heading("Sizes"));
        foreach (var (k, v) in layout.Derived.OrderBy(kv => kv.Key))
        {
            string shown = k.Contains("Area") ? $"{v:0.##} SF" : Length.Format(v, _units);
            _checkPage.Children.Add(KeyValue(k, shown));
        }

        if (_evidence is { } ev)
        {
            _checkPage.Children.Add(Heading("Capture"));
            _checkPage.Children.Add(KeyValue("Status", ev.Status + (ev.IsStale(_doc.Project) ? " — the scan has changed since" : "")));
            _checkPage.Children.Add(KeyValue("Corners are the", Spaced(ev.Boundary.ToString()).ToLowerInvariant()));
            _checkPage.Children.Add(KeyValue("Measured", $"{Length.Format(ev.Width, _units)} × {Length.Format(ev.Height, _units)}, sill {Length.Format(ev.Sill, _units)}"));
            if (ev.Status == EvidenceStatus.Verified)
            {
                _checkPage.Children.Add(KeyValue("Confidence", $"{ev.Confidence:P0}"));
                _checkPage.Children.Add(KeyValue("Uncertainty", "± " + Length.Format(ev.Uncertainty, _units)));
                _checkPage.Children.Add(KeyValue("Edge support", string.Join("  ", new[] { "L", "R", "B", "T" }.Zip(ev.EdgeSupport, (n, s) => $"{n} {s:P0}"))));
                _checkPage.Children.Add(KeyValue("Scan", ev.ScanName ?? "—"));
            }
            foreach (var w in ev.Warnings)
                _checkPage.Children.Add(new TextBlock { Text = "▲ " + w, Foreground = Brushes.Goldenrod, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) });
        }
    }

    // ================================================================== capture

    private void BeginCapture()
    {
        var wall = _wall!;
        var p = _doc.Project;
        var frame = OpeningCapture.WallFrame(wall, p);
        double T = wall.Thickness(p), H = wall.ResolvedHeight(p);
        // which face was scanned: the side of the wall with more points near it
        int outside = 0, inside = 0;
        foreach (var sp in _points!)
        {
            var pos = _scan != null ? OpeningCapture.Register(_scan, sp.Position) : sp.Position;
            var (u, v, w) = frame.ToLocal(pos);
            if (u < 0 || u > wall.Length || v < 0 || v > H || Math.Abs(w) > T / 2 + 0.5) continue;
            if (w >= 0) outside++; else inside++;
        }
        _scannedFace = outside >= inside ? 1 : -1;
        if (outside + inside == 0)
        {
            Status("The scan has no points on this wall. Check the scan is registered to the model, or model the opening by hand from a preset.");
        }

        var a = At(frame, 0, 0, _scannedFace * T / 2);
        var b = At(frame, wall.Length, H, _scannedFace * T / 2);
        var view = OpeningCapture.Capture(p, wall, a, b, _points, _scan, new OpeningCapture.Options { Margin = 0.5, MakeSnapshot = true, PixelsPerFoot = 32, MaxPixels = 3000 });
        if (!view.Ok) { Status(string.Join("; ", view.Errors)); return; }
        _wallView = view.Evidence;
        var snap = _wallView!.Snapshot!;
        _canvas.SetSnapshot(ToImage(snap.Png!), new Rect(snap.Crop.U0, snap.Crop.V0, snap.Crop.U1 - snap.Crop.U0, snap.Crop.V1 - snap.Crop.V0));
        _canvas.ShowDesign = false;
        _tool = Tool.PickCorners;

        _tabs.Items.Insert(0, Page("Capture", _capturePage));
        _tabs.SelectedIndex = 0;
        RebuildCapture();
        Title = $"Capture an opening in {wall.Name} — Architecture 4D";
        _name.Text = UniqueName("Captured Opening");
        UpdateChip();
        Status("Click two diagonal corners of the opening on the scan. Esc starts again.");
        Dispatcher.BeginInvoke(() => _canvas.Fit(), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private static Vec3 At(SpatialQuery f, double u, double v, double w) => f.Origin + f.AxisU * u + f.AxisV * v + f.AxisW * w;

    private void RebuildCapture()
    {
        _capturePage.Children.Clear();
        _capturePage.Children.Add(Heading("1  Pick the corners"));
        _capturePage.Children.Add(Note("Click two diagonal corners of the opening on the scan, either diagonal. Zoom with the wheel; pan with the right or middle button."));
        var classify = new ComboBox { ItemsSource = Enum.GetValues<BoundaryKind>().Select(k => Spaced(k.ToString())).ToList(), SelectedIndex = (int)(_evidence?.Boundary ?? BoundaryKind.Observed) };
        classify.ToolTip = "Observed is the outside of what can be seen. Say what the corners are the corners of, so the component is sized from the right edge.";
        classify.SelectionChanged += (_, _) =>
        {
            if (_evidence == null) return;
            OpeningCapture.Classify(_evidence, (BoundaryKind)classify.SelectedIndex);
            RebuildCapture();
        };
        _capturePage.Children.Add(Heading("2  What are they the corners of?"));
        _capturePage.Children.Add(classify);

        if (_evidence is { } ev)
        {
            _capturePage.Children.Add(Heading("Measured"));
            _capturePage.Children.Add(KeyValue("Width", Length.Format(ev.Width, _units)));
            _capturePage.Children.Add(KeyValue("Height", Length.Format(ev.Height, _units)));
            _capturePage.Children.Add(KeyValue("Sill", Length.Format(ev.Sill, _units)));
            _capturePage.Children.Add(KeyValue("Centre along wall", Length.Format(ev.Center, _units)));
            _capturePage.Children.Add(KeyValue("Wall thickness", Length.Format(ev.WallThickness, _units)));
            _capturePage.Children.Add(KeyValue("Face", ev.Face > 0 ? "exterior" : "interior"));
            if (ev.Status == EvidenceStatus.Verified)
            {
                _capturePage.Children.Add(KeyValue("Confidence", $"{ev.Confidence:P0}  (± {Length.Format(ev.Uncertainty, _units)})"));
                _capturePage.Children.Add(KeyValue("Point density", $"{ev.PointDensity:0} per SF"));
            }
            foreach (var w in ev.Warnings)
                _capturePage.Children.Add(new TextBlock { Text = "▲ " + w, Foreground = Brushes.Goldenrod, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) });

            _capturePage.Children.Add(Heading("3  Start the design"));
            _capturePage.Children.Add(Note("Pick a preset close to what you see; it is sized from the capture. Then trace and adjust it over the scan."));
            var kind = ev.Sill > 1 ? OpeningKind.Window : OpeningKind.Door;
            var presets = new ComboBox { ItemsSource = OpeningPresets.All.Select(x => $"{x.Name} ({x.Kind})").ToList() };
            presets.SelectedIndex = OpeningPresets.All.ToList().FindIndex(x => x.Kind == kind);
            _capturePage.Children.Add(presets);
            var go = Btn("Start design from capture", true);
            go.HorizontalAlignment = HorizontalAlignment.Left;
            go.Margin = new Thickness(0, 8, 0, 0);
            go.Click += (_, _) => StartFromCapture(OpeningPresets.All[presets.SelectedIndex].Id);
            _capturePage.Children.Add(go);
            var again = Btn("Pick the corners again");
            again.HorizontalAlignment = HorizontalAlignment.Left;
            again.Margin = new Thickness(0, 6, 0, 0);
            again.Click += (_, _) => RestartCapture();
            _capturePage.Children.Add(again);
        }
    }

    private void RestartCapture()
    {
        _evidence = null;
        _creator = null;
        _lastGood = null;
        _canvas.Corners.Clear();
        _canvas.ShowLayout(null);
        _canvas.ShowDesign = false;
        var snap = _wallView!.Snapshot!;
        _canvas.SetSnapshot(ToImage(snap.Png!), new Rect(snap.Crop.U0, snap.Crop.V0, snap.Crop.U1 - snap.Crop.U0, snap.Crop.V1 - snap.Crop.V0));
        _tool = Tool.PickCorners;
        RebuildCapture();
        UpdateChip();
        _canvas.Fit();
    }

    private void CornerPicked(Vec2 w)
    {
        _canvas.Corners.Add(w);
        _canvas.InvalidateVisual();
        if (_canvas.Corners.Count < 2) { Status("Now the opposite corner."); return; }

        var frame = OpeningCapture.WallFrame(_wall!, _doc.Project);
        double face = _scannedFace * _wall!.Thickness(_doc.Project) / 2;
        var a = At(frame, _canvas.Corners[0].X, _canvas.Corners[0].Y, face);
        var b = At(frame, _canvas.Corners[1].X, _canvas.Corners[1].Y, face);
        var r = OpeningCapture.Capture(_doc.Project, _wall, a, b, _points, _scan);
        if (!r.Ok)
        {
            _canvas.Corners.Clear();
            Status("Not captured: " + string.Join("; ", r.Errors));
            return;
        }
        _evidence = r.Evidence;
        _tool = Tool.None;
        RebuildCapture();
        UpdateChip();
        Status(_evidence!.Warnings.Count == 0 ? "Captured. Say what the corners are, then start the design." : $"Captured with {_evidence.Warnings.Count} warning(s); see the Capture page.");
    }

    private void StartFromCapture(string presetId)
    {
        if (_evidence == null) return;
        var name = _name.Text.Trim().Length > 0 ? _name.Text.Trim() : UniqueName("Captured Opening");
        _canvas.Corners.Clear();
        _canvas.ShowDesign = true;
        Begin(OpeningCapture.Start(_evidence, presetId, name), 0);
        _dirty = true;
        _tabs.SelectedIndex = 2; // Design
    }

    /// <summary>The captured opening's snapshot, placed so it lines up with the design (X from the opening's centre, Z from the wall base).</summary>
    private void ShowEvidenceSnapshot()
    {
        if (_evidence?.Snapshot is not { Png: { } png } snap) { _canvas.SetSnapshot(null, Rect.Empty); return; }
        var c = snap.Crop;
        _canvas.SetSnapshot(ToImage(png), new Rect(c.U0 - _evidence.Center, c.V0, c.U1 - c.U0, c.V1 - c.V0));
    }

    // ================================================================== tracing

    private void SetTool(Tool t)
    {
        if (_creator == null && t is Tool.TraceOutline or Tool.TracePanes) { Status("Start a design first."); _traceOutline.IsChecked = _tracePanes.IsChecked = false; return; }
        if (_tool == Tool.PickCorners && t == Tool.Measure) { _measure.IsChecked = false; Status("Pick the opening's corners first."); return; }
        CancelTrace();
        _canvas.MeasurePoints.Clear();
        _tool = t;
        if (t != Tool.TraceOutline) _traceOutline.IsChecked = false;
        if (t != Tool.TracePanes) _tracePanes.IsChecked = false;
        if (t != Tool.Measure) _measure.IsChecked = false;
        Status(t switch
        {
            Tool.TraceOutline => "Trace the outline: click each corner; Arc for a curved head. Click the first point or press Enter to close.",
            Tool.TracePanes => "Trace each pane, closing each one; then Apply panes.",
            Tool.Measure => "Measure: click two points on the scan. Read the size, type it into the parameter.",
            _ => "Ready",
        });
    }

    private void OnCanvasClick(Vec2 w, MouseButtonEventArgs e)
    {
        switch (_tool)
        {
            case Tool.PickCorners: CornerPicked(w); return;
            case Tool.Measure:
                if (_canvas.MeasurePoints.Count == 2) _canvas.MeasurePoints.Clear();
                _canvas.MeasurePoints.Add(w);
                if (_canvas.MeasurePoints.Count == 2)
                {
                    var (a, b) = (_canvas.MeasurePoints[0], _canvas.MeasurePoints[1]);
                    Status($"Measured {_canvas.MeasureText(a, b).Replace("\n", ", ")}. Heights above the floor: {Length.Format(a.Y, _units)} and {Length.Format(b.Y, _units)}.");
                }
                _canvas.InvalidateVisual();
                return;
            case Tool.TraceOutline:
            case Tool.TracePanes:
                break;
            default: return;
        }

        var trace = _canvas.Trace;
        if (e.ClickCount == 2 && trace.Count >= 3) { CloseTrace(); return; }
        if (trace.Count == 0) { trace.Add(w); _canvas.InvalidateVisual(); return; }

        // a click on the first point closes the loop
        var first = _canvas.ToScreen(trace[0]); var here = _canvas.ToScreen(w);
        if (trace.Count >= 3 && Math.Abs(first.X - here.X) < 8 && Math.Abs(first.Y - here.Y) < 8 && _canvas.ArcThrough == null) { CloseTrace(); return; }

        if (_arc.IsChecked == true && _canvas.ArcThrough == null) { _canvas.ArcThrough = w; _canvas.InvalidateVisual(); return; }
        _canvas.TraceSegments.Add(_canvas.ArcThrough is { } through
            ? SketchSegment.FromThreePoints(trace[^1], through, w)
            : new SketchSegment(trace[^1], w, 0));
        _canvas.ArcThrough = null;
        _arc.IsChecked = false;
        trace.Add(w);
        _canvas.InvalidateVisual();
    }

    private void CloseTrace()
    {
        var trace = _canvas.Trace;
        if (trace.Count < 3 || _creator == null) return;
        var segs = _canvas.TraceSegments.ToList();
        segs.Add(_canvas.ArcThrough is { } through ? SketchSegment.FromThreePoints(trace[^1], through, trace[0]) : new SketchSegment(trace[^1], trace[0], 0));
        var loop = new SketchLoop(segs);
        CancelTrace();

        if (_tool == Tool.TraceOutline)
        {
            double bottom = loop.ToPolygon().Min(q => q.Y);
            var issues = _creator.Edit("Trace outline", () =>
            {
                var found = _creator.TraceOutline(loop);
                if (found.Count == 0 && _creator.Assembly.Kind == OpeningKind.Window) _creator.Set("Sill Height", bottom);
                return found;
            });
            if (issues.Count > 0) { Status("Outline not used: " + string.Join("; ", issues.Select(i => i.Message))); return; }
            if (_evidence != null) foreach (var k in new[] { "Width", "Height" }) _evidence.Provenance[k] = Provenance.Measured;
            _traceOutline.IsChecked = false;
            RebuildDesign(); RebuildParameters(); Changed();
            Status("Outline traced: the design now follows it. Width and Height stretch it; curves warn if stretched out of shape.");
        }
        else
        {
            var pts = loop.ToPolygon();
            _panes.Add(pts);
            _canvas.Traced.Add(pts);
            _canvas.InvalidateVisual();
            Status($"{_panes.Count} pane(s) traced. Trace the next, or Apply panes.");
            _pendingPaneLoops.Add(loop);
        }
    }

    private readonly List<SketchLoop> _pendingPaneLoops = new();

    private void ApplyPanes()
    {
        if (_creator == null || _pendingPaneLoops.Count == 0) { Status("Trace at least one pane first."); return; }
        if (_creator.Assembly.Kind != OpeningKind.Window) { Status("Traced panes are for windows; a door's glass is set by its panel grid."); return; }
        double sill = _creator.Resolve().Num("Sill Height", 0);
        var loops = _pendingPaneLoops.Select(l => l.Map(q => new Vec2(q.X, q.Y - sill))).ToList();
        var issues = _creator.TracePanes(loops);
        if (issues.Count > 0) { Status("Panes not used: " + string.Join("; ", issues.Select(i => i.Message))); return; }
        _pendingPaneLoops.Clear(); _panes.Clear(); _canvas.Traced.Clear();
        _tracePanes.IsChecked = false;
        RebuildDesign(); Changed();
        Status($"{loops.Count} traced pane(s) replace the sash grid.");
    }

    private void CancelTrace()
    {
        _canvas.Trace.Clear();
        _canvas.TraceSegments.Clear();
        _canvas.ArcThrough = null;
        _canvas.InvalidateVisual();
    }

    // ================================================================== catalog actions

    private void StartFromSelectedPreset()
    {
        if (_catalog.SelectedItem is not FrameworkElement { Tag: string id }) { Status("Pick a preset in the list."); return; }
        if (_dirty && MessageBox.Show(this, "Start again from this preset? The current design has not been saved.", Title, MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
        var preset = OpeningPresets.Find(id)!;
        if (_evidence != null)
        {
            Begin(OpeningCapture.Start(_evidence, id, _name.Text.Trim().Length > 0 ? _name.Text.Trim() : UniqueName(preset.Name)), 0);
            _dirty = true;
        }
        else
        {
            Begin(OpeningCreator.FromPreset(id, UniqueName(preset.Name + (preset.Kind == OpeningKind.Door ? " Door" : " Window"))), 0);
            _dirty = false;
        }
        _tabs.SelectedIndex = _tabs.Items.Count - 3; // Design
    }

    // ================================================================== save and place

    private bool Save()
    {
        if (_creator == null) { Status("Nothing to save yet."); return false; }
        var name = _name.Text.Trim();
        if (name.Length == 0) { Status("Give the component a name."); return false; }
        var existing = _doc.Project.Library.Find(name);
        if (_baseRevision == 0 && existing != null)
        {
            Status($"There is already a component called '{name}'. Choose another name, or open that component to change it.");
            return false;
        }
        _creator.Family.Name = name;

        FamilyDefinition built;
        try { built = _creator.Build(); }
        catch (InvalidOperationException e)
        {
            MessageBox.Show(this, e.Message, "Not saved", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        // §6: a change to a family already placed is previewed before the instances take it
        if (_baseRevision > 0)
        {
            built.Version = _baseRevision + 1;
            var preview = OpeningCreator.PreviewUpgrade(_doc.Project, built);
            if (preview.Instances.Count > 0)
            {
                var msg = $"{preview.Instances.Count} placed instance(s) will take this change.\n\n{preview}";
                if (!preview.Safe) msg += "\n\nSome of them will no longer build; they keep showing their last valid state until fixed.";
                if (MessageBox.Show(this, msg, "Update placed instances?", MessageBoxButton.OKCancel, preview.Safe ? MessageBoxImage.Question : MessageBoxImage.Warning) != MessageBoxResult.OK)
                    return false;
            }
        }

        try { _baseRevision = _creator.Save(_doc, _baseRevision); }
        catch (StaleRevisionException e)
        {
            MessageBox.Show(this, e.Message, "Not saved", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        _dirty = false;
        UpdateChip();
        Status($"Saved '{name}' as revision {_baseRevision} with {_creator.Family.Types.Count} type(s).");
        return true;
    }

    private void SaveAndPlace()
    {
        if (!Save() || _creator == null) return;
        var name = _creator.Family.Name; var type = _creator.ActiveType;
        if (_wall != null && _evidence != null && _doc.Project.Elements.OfType<FamilyInstance>().All(i => i.EvidenceId != _evidence.Id))
        {
            try
            {
                double? sill = _creator.Assembly.Kind == OpeningKind.Window ? _creator.Resolve().Num("Sill Height") : null;
                OpeningCreator.Place(_doc, name, type, _wall.Id, _evidence.Center, sill, _evidence);
                Close();
                return;
            }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException)
            {
                MessageBox.Show(this, e.Message + "\n\nThe component is saved; place it by hand from the ribbon.", "Not placed", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        Close();
        _main.StartPlacingOpening(name, type);
    }

    // ================================================================== helpers

    private void UpdateChip()
    {
        (string text, Color colour) = _evidence switch
        {
            { Status: EvidenceStatus.Unverified } => ("UNVERIFIED", Color.FromRgb(0x8A, 0x5A, 0x14)),
            { } e when e.IsStale(_doc.Project) => ("SCAN CHANGED", Color.FromRgb(0x9A, 0x2E, 0x22)),
            { } => ("FROM SCAN", Color.FromRgb(0x1F, 0x6B, 0x4F)),
            null when _creator == null => ("CAPTURE", Color.FromRgb(0x2E, 0x5C, 0x99)),
            null => (_baseRevision > 0 ? $"REVISION {_baseRevision}" : "NEW", Color.FromRgb(0x45, 0x4C, 0x55)),
        };
        _chipText.Text = text;
        _chipText.Foreground = Brushes.White;
        _chip.Background = new SolidColorBrush(colour);
    }

    private string UniqueName(string name)
    {
        string n = name; int k = 2;
        while (_doc.Project.Library.Find(n) != null) n = $"{name} {k++}";
        return n;
    }

    private void Status(string s) => _status.Text = s;

    private Brush Res(string key) => (Brush)_main.FindResource(key);

    private static ImageSource ToImage(byte[] png)
    {
        var b = new BitmapImage();
        using var ms = new MemoryStream(png);
        b.BeginInit();
        b.CacheOption = BitmapCacheOption.OnLoad;
        b.StreamSource = ms;
        b.EndInit();
        b.Freeze();
        return b;
    }

    private static string Spaced(string pascal) =>
        string.Concat(pascal.Select((ch, i) => i > 0 && char.IsUpper(ch) ? " " + char.ToLowerInvariant(ch) : ch.ToString()));

    private TabItem Page(string header, UIElement content) =>
        new() { Header = header, Content = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled } };

    private TextBlock Heading(string s) =>
        new() { Text = s.ToUpperInvariant(), FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Res("AccentBrush"), Margin = new Thickness(0, 12, 0, 4) };

    private TextBlock Note(string s) =>
        new() { Text = s, TextWrapping = TextWrapping.Wrap, Foreground = Res("TextSubtleBrush"), FontSize = 11, Margin = new Thickness(0, 2, 0, 4) };

    private FrameworkElement Labeled(string label, FrameworkElement c)
    {
        var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.Children.Add(new TextBlock { Text = label, Foreground = Res("TextSubtleBrush"), VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(c, 1);
        g.Children.Add(c);
        return g;
    }

    private FrameworkElement KeyValue(string k, string v)
    {
        var g = new Grid { Margin = new Thickness(0, 1, 0, 1) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.Children.Add(new TextBlock { Text = k, Foreground = Res("TextSubtleBrush") });
        var t = new TextBlock { Text = v, Foreground = Res("TextBrush"), TextWrapping = TextWrapping.Wrap };
        Grid.SetColumn(t, 1);
        g.Children.Add(t);
        return g;
    }

    private Button Btn(string text, bool primary = false)
    {
        var b = new Button { Content = text, Padding = new Thickness(12, 4, 12, 4), MinHeight = 26 };
        if (primary) { b.Background = Res("AccentDimBrush"); b.Foreground = Brushes.White; b.FontWeight = FontWeights.SemiBold; }
        return b;
    }

    private Border Sep() => new() { Width = 1, Background = Res("BorderBrush"), Margin = new Thickness(6, 6, 6, 6) };

    /// <summary>A one-line question, for type names.</summary>
    private string? Ask(string title, string prompt, string initial)
    {
        var box = new TextBox { Text = initial, Margin = new Thickness(0, 6, 0, 10), MinWidth = 260 };
        var ok = new Button { Content = "OK", IsDefault = true, Width = 80, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true, Width = 80 };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok); buttons.Children.Add(cancel);
        var panel = new StackPanel { Margin = new Thickness(14) };
        panel.Children.Add(new TextBlock { Text = prompt });
        panel.Children.Add(box);
        panel.Children.Add(buttons);
        var dlg = new Window
        {
            Title = title, Owner = this, Content = panel, SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Res("PanelBrush"), Foreground = Res("TextBrush"),
        };
        ok.Click += (_, _) => dlg.DialogResult = true;
        dlg.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        return dlg.ShowDialog() == true && box.Text.Trim().Length > 0 ? box.Text.Trim() : null;
    }
}
