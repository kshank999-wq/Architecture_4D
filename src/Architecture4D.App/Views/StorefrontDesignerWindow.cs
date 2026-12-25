using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Architecture4D.Core.Model;
using Architecture4D.Core.Units;
using Architecture4D.Core.Views;

namespace Architecture4D.App.Views;

/// <summary>
/// The storefront and curtain wall designer: the framing system, size, maximum bay, transom lines
/// and finish; click a bay in the elevation to drop a door in it (the glass either side re-divides),
/// drag a door to move it, select one to change or remove it. Places a new storefront or updates
/// the one being edited.
/// </summary>
public sealed class StorefrontDesignerWindow : Window
{
    private readonly Storefront _sf;
    private readonly Project _project;
    private readonly bool _editing;
    private readonly Action<Storefront> _done;
    private readonly UnitSystem _units;
    private readonly ElevationView _elev;
    private readonly MiniModelView _preview = new() { Height = 230, Fit = 1.9 };
    private readonly TextBlock _info = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
    private readonly TextBlock _message = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Foreground = new SolidColorBrush(Color.FromRgb(0xF0, 0xA0, 0x20)) };
    private readonly StackPanel _doorPanel = new();
    private int _selected = -1;

    public StorefrontDesignerWindow(Window owner, Project project, Storefront? editing, Action<Storefront> done)
    {
        _project = project;
        _units = project.Units;
        _editing = editing != null;
        _sf = editing?.CloneDesign() ?? new Storefront { Name = "Storefront" };
        _done = done;
        _elev = new ElevationView(this);
        Owner = owner;
        Title = _editing ? $"Storefront Designer — {_sf.Mark ?? _sf.Name}" : "Storefront Designer";
        Width = 1260; Height = 820;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (Brush)owner.FindResource("PanelBrush");
        Foreground = (Brush)owner.FindResource("TextBrush");
        var subtle = (Brush)owner.FindResource("TextSubtleBrush");

        var form = new StackPanel { Margin = new Thickness(12) };
        void Label(string t) => form.Children.Add(new TextBlock { Text = t, Foreground = subtle, FontSize = 11, Margin = new Thickness(0, 8, 0, 2) });
        TextBox Len(string label, Func<double> get, Action<double> set, double min)
        {
            Label(label);
            var tb = new TextBox { Text = Length.Format(get(), _units) };
            tb.LostFocus += (_, _) =>
            {
                if (Length.TryParse(tb.Text, _units, out var v) && v >= min) { set(v); Changed(); }
                tb.Text = Length.Format(get(), _units);
            };
            form.Children.Add(tb);
            return tb;
        }

        Label("Framing system");
        var system = new ComboBox { ItemsSource = StorefrontSystem.All.Select(s => s.Name).ToList(), SelectedItem = _sf.System };
        if (system.SelectedIndex < 0) system.SelectedIndex = 0;
        system.SelectionChanged += (_, _) =>
        {
            var s = StorefrontSystem.All[system.SelectedIndex];
            _sf.System = s.Name; _sf.FaceWidth = s.FaceInches / 12; _sf.Depth = s.DepthInches / 12;
            Changed();
        };
        form.Children.Add(system);
        if (_sf.HostId != null || _sf.Start.DistanceTo(_sf.End) <= 0.5) Len("Width", () => _sf.Width, v => _sf.Width = v, 1);
        Len("Height", () => _sf.Height, v => _sf.Height = v, 1);
        Len("Sill above the floor", () => _sf.SillHeight, v => _sf.SillHeight = v, 0);
        Len("Widest glass bay (the glass is divided into equal bays no wider)", () => _sf.MaxBayWidth, v => _sf.MaxBayWidth = v, 0.5);
        Label("Horizontal mullions, heights above the sill (comma separated)");
        var hz = new TextBox { Text = string.Join(", ", _sf.Horizontals.Select(h => Length.Format(h, _units))) };
        hz.LostFocus += (_, _) =>
        {
            var list = new List<double>();
            foreach (var part in hz.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (Length.TryParse(part, _units, out var v) && v > 0) list.Add(v);
            _sf.Horizontals = list.OrderBy(x => x).ToList();
            hz.Text = string.Join(", ", _sf.Horizontals.Select(h => Length.Format(h, _units)));
            Changed();
        };
        form.Children.Add(hz);
        var align = new CheckBox { Content = "Carry the door head across as a transom line", IsChecked = _sf.AlignTransom, Margin = new Thickness(0, 8, 0, 0), Foreground = Foreground };
        align.Click += (_, _) => { _sf.AlignTransom = align.IsChecked == true; Changed(); };
        form.Children.Add(align);
        Label("Finish");
        var finish = new ComboBox { ItemsSource = new[] { "Aluminum - Clear", "Aluminum - Anodized Black", "Steel - Painted" }, SelectedItem = _sf.FrameMaterial };
        finish.SelectionChanged += (_, _) => { if (finish.SelectedItem is string m) { _sf.FrameMaterial = m; Changed(); } };
        form.Children.Add(finish);

        form.Children.Add(new TextBlock { Text = "Doors", FontWeight = FontWeights.SemiBold, FontSize = 13, Margin = new Thickness(0, 16, 0, 2) });
        form.Children.Add(new TextBlock { Text = "Click a glass bay in the elevation to put a door there. Drag a door to move it; click one to select it.", TextWrapping = TextWrapping.Wrap, Foreground = subtle, FontSize = 11 });
        form.Children.Add(_doorPanel);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) };
        var ok = new Button { Content = _editing ? "Apply" : "Place in a wall…", Padding = new Thickness(14, 4, 14, 4), IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(14, 4, 14, 4), IsCancel = true };
        ok.Click += (_, _) => { _done(_sf); Close(); };
        buttons.Children.Add(ok); buttons.Children.Add(cancel);
        form.Children.Add(buttons);
        form.Children.Add(_info);
        form.Children.Add(_message);

        var right = new DockPanel { Margin = new Thickness(0, 12, 12, 12) };
        var bottom = new StackPanel();
        bottom.Children.Add(new TextBlock { Text = "3D (drag to turn)", Foreground = subtle, FontSize = 11, Margin = new Thickness(0, 8, 0, 4) });
        bottom.Children.Add(_preview);
        DockPanel.SetDock(bottom, Dock.Bottom);
        right.Children.Add(bottom);
        right.Children.Add(new Border { Child = _elev, Background = Brushes.White, BorderBrush = new SolidColorBrush(Color.FromRgb(0xC8, 0xC8, 0xC8)), BorderThickness = new Thickness(1) });

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(360) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);
        Content = grid;
        Loaded += (_, _) => Changed();
    }

    internal Storefront Design => _sf;
    /// <summary>A placed freestanding storefront is as long as its line; anything else (new, hosted, not yet placed) has its own width.</summary>
    internal double LayoutWidth => _sf.HostId == null && _sf.Start.DistanceTo(_sf.End) > 0.5 ? _sf.Start.DistanceTo(_sf.End) : _sf.Width;
    internal int Selected { get => _selected; set { _selected = value; ShowDoors(); _elev.InvalidateVisual(); } }

    internal void Message(string? text) => _message.Text = text ?? "";

    internal void Changed()
    {
        var warnings = new List<string>();
        var bays = Storefront.Layout(LayoutWidth, _sf.FaceWidth, _sf.MaxBayWidth, _sf.Doors, warnings);
        _info.Text = $"{bays.Count} bays · {bays.Count(b => b.Door != null)} door(s) · {Length.Format(LayoutWidth, _units)} × {Length.Format(_sf.Height, _units)}";
        _message.Text = string.Join("\n", warnings);
        _elev.InvalidateVisual();
        ShowDoors();
        // the 3D: build it in a scratch project so a freestanding design needs no wall
        var scratch = Project.CreateNew("preview");
        var copy = _sf.CloneDesign();
        copy.HostId = null; copy.LevelId = scratch.Levels[0].Id; copy.Start = new(0, 0); copy.End = new(LayoutWidth, 0); copy.SillHeight = 0;
        scratch.Elements.Add(copy);
        var g = new Document(scratch).Geometry(copy);
        _preview.Show(g.Meshes.Select(m => (m.Value, _project.Material(m.Key)?.Color ?? StandardMaterials.All().FirstOrDefault(x => x.Name == m.Key)?.Color ?? "#BFBFBF")));
    }

    private void ShowDoors()
    {
        _doorPanel.Children.Clear();
        for (int i = 0; i < _sf.Doors.Count; i++)
        {
            var d = _sf.Doors[i];
            int index = i;
            var box = new Border
            {
                BorderThickness = new Thickness(1), Padding = new Thickness(6), Margin = new Thickness(0, 6, 0, 0), CornerRadius = new CornerRadius(3),
                BorderBrush = i == _selected ? new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xF0)) : new SolidColorBrush(Color.FromArgb(0x50, 0x80, 0x80, 0x80)),
            };
            var p = new StackPanel();
            p.Children.Add(new TextBlock { Text = $"Door {i + 1}: {(d.Pair ? "pair" : "single")}, centred {Length.Format(d.Center, _units)} from the left", FontWeight = FontWeights.SemiBold });
            var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            TextBox Field(string label, Func<double> get, Action<double> set)
            {
                row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0), FontSize = 11 });
                var tb = new TextBox { Width = 64, Text = Length.Format(get(), _units), Margin = new Thickness(0, 0, 10, 0) };
                tb.LostFocus += (_, _) => { if (Length.TryParse(tb.Text, _units, out var v) && v > 0.5) { set(v); Changed(); } };
                row.Children.Add(tb);
                return tb;
            }
            Field("Width", () => d.Width, v => d.Width = v);
            Field("Height", () => d.Height, v => d.Height = v);
            p.Children.Add(row);
            var opts = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            CheckBox Opt(string text, bool value, Action<bool> set)
            {
                var cb = new CheckBox { Content = text, IsChecked = value, Margin = new Thickness(0, 0, 10, 0), FontSize = 11, Foreground = Foreground };
                cb.Click += (_, _) => { set(cb.IsChecked == true); Changed(); };
                opts.Children.Add(cb);
                return cb;
            }
            Opt("Pair", d.Pair, v => { d.Pair = v; d.Width = v ? Math.Max(d.Width, 6) : Math.Min(d.Width, 3.5); });
            Opt("Hinge right", d.HingeRight, v => d.HingeRight = v);
            Opt("Swing in", d.SwingIn, v => d.SwingIn = v);
            var stile = new ComboBox { ItemsSource = new[] { "Narrow stile 2-1/8\"", "Medium stile 3-1/2\"", "Wide stile 5\"" }, FontSize = 11, Margin = new Thickness(0, 4, 0, 0) };
            stile.SelectedIndex = d.StileWidth < 2.5 / 12 ? 0 : d.StileWidth < 4.5 / 12 ? 1 : 2;
            stile.SelectionChanged += (_, _) =>
            {
                (d.StileWidth, d.BottomRail) = stile.SelectedIndex switch { 0 => (2.125 / 12, 4.0 / 12), 2 => (5.0 / 12, 10.0 / 12), _ => (3.5 / 12, 6.5 / 12) };
                Changed();
            };
            p.Children.Add(opts);
            p.Children.Add(stile);
            var remove = new Button { Content = "Remove door", Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            remove.Click += (_, _) => { _sf.Doors.RemoveAt(index); _selected = -1; Changed(); };
            p.Children.Add(remove);
            box.Child = p;
            box.MouseLeftButtonUp += (_, _) => Selected = index;
            _doorPanel.Children.Add(box);
        }
    }

    /// <summary>The storefront in elevation, seen from outside, with its bay widths.</summary>
    private sealed class ElevationView : FrameworkElement
    {
        private readonly StorefrontDesignerWindow _w;
        private double _scale = 1, _ox, _oy;
        private int _drag = -1;
        private double _dragFrom;
        private bool _moved;

        public ElevationView(StorefrontDesignerWindow w) { _w = w; Cursor = Cursors.Hand; ClipToBounds = true; }

        private double U(Point p) => (p.X - _ox) / _scale;

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, ActualWidth, ActualHeight));
            var sf = _w.Design;
            double W = _w.LayoutWidth, H = sf.Height, f = sf.FaceWidth;
            if (W <= 0 || H <= 0) return;
            _scale = Math.Min((ActualWidth - 60) / W, (ActualHeight - 90) / H);
            _ox = (ActualWidth - W * _scale) / 2;
            _oy = 30 + H * _scale;
            Rect R(double u0, double z0, double u1, double z1) => new(new Point(_ox + u0 * _scale, _oy - z1 * _scale), new Point(_ox + u1 * _scale, _oy - z0 * _scale));
            var frameB = new SolidColorBrush(Color.FromRgb(0x8A, 0x90, 0x96));
            var glassB = new SolidColorBrush(Color.FromRgb(0xCF, 0xE8, 0xF4));
            var pen = new Pen(Brushes.Black, 0.8);
            var dim = new Pen(new SolidColorBrush(Color.FromRgb(0x50, 0x50, 0x50)), 0.7);
            var face = new Typeface("Segoe UI");
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            void Text(string s, Point at, double size = 11, bool center = true)
            {
                var ft = new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, Brushes.Black, dpi);
                dc.DrawText(ft, new Point(center ? at.X - ft.Width / 2 : at.X, at.Y));
            }
            var bays = Storefront.Layout(W, f, sf.MaxBayWidth, sf.Doors);
            var hs = sf.GlassHorizontals(bays);
            dc.DrawRectangle(glassB, null, R(0, 0, W, H));
            dc.DrawRectangle(frameB, pen, R(0, H - f, W, H));
            foreach (var e in bays.SelectMany(b => new[] { b.U0, b.U1 }).Distinct())
                dc.DrawRectangle(frameB, pen, R(Math.Max(0, e - f / 2), 0, Math.Min(W, e + f / 2), H - f));
            foreach (var bay in bays)
            {
                double a = bay.U0 + f / 2, b = bay.U1 - f / 2;
                if (bay.Door is { } d)
                {
                    int index = sf.Doors.IndexOf(d);
                    double head = Math.Min(d.Height, H - 2 * f);
                    dc.DrawRectangle(frameB, pen, R(a, head, b, head + f));
                    int leaves = d.Pair ? 2 : 1;
                    for (int k = 0; k < leaves; k++)
                    {
                        double la = a + (b - a) * k / leaves, lb = a + (b - a) * (k + 1) / leaves, s = d.StileWidth;
                        dc.DrawRectangle(frameB, pen, R(la, 0, lb, head));
                        dc.DrawRectangle(glassB, pen, R(la + s, d.BottomRail, lb - s, head - s));
                        // hinge side mark: the swing's triangle, apex at the latch
                        bool hingeAtA = d.Pair ? k == 0 : !d.HingeRight;
                        var tip = new Point(_ox + (hingeAtA ? lb : la) * _scale, _oy - head / 2 * _scale);
                        var dash = new Pen(Brushes.Black, 0.6) { DashStyle = DashStyles.Dash };
                        dc.DrawLine(dash, new Point(_ox + (hingeAtA ? la : lb) * _scale, _oy - head * _scale), tip);
                        dc.DrawLine(dash, new Point(_ox + (hingeAtA ? la : lb) * _scale, _oy), tip);
                        dc.DrawRectangle(Brushes.Silver, pen, R(la + s * 0.5, 39.0 / 12, lb - s * 0.5, 41.0 / 12));
                    }
                    if (index == _w.Selected) dc.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xF0)), 3), R(bay.U0, 0, bay.U1, head + f));
                }
                else
                {
                    dc.DrawRectangle(frameB, pen, R(a, 0, b, f));
                    foreach (var h in hs) dc.DrawRectangle(frameB, pen, R(a, h - f / 2, b, h + f / 2));
                }
                // bay width, centre to centre
                var y = _oy + 8;
                dc.DrawLine(dim, new Point(_ox + bay.U0 * _scale, y + 6), new Point(_ox + bay.U1 * _scale, y + 6));
                dc.DrawLine(dim, new Point(_ox + bay.U0 * _scale, y), new Point(_ox + bay.U0 * _scale, y + 12));
                Text(Length.Format(bay.Width, _w._units), new Point(_ox + (bay.U0 + bay.U1) / 2 * _scale, y + 8), 10);
            }
            Text($"{Length.Format(W, _w._units)} overall · {bays.Count} bays", new Point(_ox + W / 2 * _scale, 8), 12);
            Text("Click a glass bay to put a door in it", new Point(_ox, _oy + 34), 10.5, center: false);
        }

        private int DoorAt(double u)
        {
            var sf = _w.Design;
            var bays = Storefront.Layout(_w.LayoutWidth, sf.FaceWidth, sf.MaxBayWidth, sf.Doors);
            var hit = bays.FirstOrDefault(b => b.Door != null && u >= b.U0 && u <= b.U1);
            return hit?.Door is { } d ? sf.Doors.IndexOf(d) : -1;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            double u = U(e.GetPosition(this));
            _drag = DoorAt(u);
            _dragFrom = u;
            _moved = false;
            CaptureMouse();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_drag < 0 || e.LeftButton != MouseButtonState.Pressed) return;
            double u = U(e.GetPosition(this));
            if (Math.Abs(u - _dragFrom) * _scale < 3 && !_moved) return;
            _moved = true;
            var d = _w.Design.Doors[_drag];
            double old = d.Center;
            d.Center += u - _dragFrom;
            _dragFrom = u;
            var warn = new List<string>();
            Storefront.Layout(_w.LayoutWidth, _w.Design.FaceWidth, _w.Design.MaxBayWidth, _w.Design.Doors, warn);
            if (warn.Count > 0) d.Center = old; // stop at the ends and at the next door
            _w.Changed();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (IsMouseCaptured) ReleaseMouseCapture();
            double u = U(e.GetPosition(this));
            if (_drag >= 0) { _w.Selected = _drag; _drag = -1; return; }
            if (u < 0 || u > _w.LayoutWidth) return;
            var problem = _w.Design.AddDoor(u, 3, false, _w.LayoutWidth);
            _w.Message(problem == null ? null : "No door there: " + problem);
            if (problem == null) _w.Selected = _w.Design.Doors.Count - 1;
            _w.Changed();
        }
    }
}
