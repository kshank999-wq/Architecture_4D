using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Architecture4D.Core.Help;

namespace Architecture4D.App.Views;

/// <summary>
/// Help ▸ Help (F1): search every command and guide; read a topic and start its command from here.
/// </summary>
public sealed class HelpWindow : Window
{
    private readonly TextBox _search = new() { FontSize = 13, Padding = new Thickness(4, 3, 4, 3) };
    private readonly ListBox _list = new() { BorderThickness = new Thickness(0) };
    private readonly StackPanel _page = new() { Margin = new Thickness(18, 12, 18, 18) };
    private readonly Action<string> _run;
    private readonly Brush _subtle, _accent;
    private List<HelpTopic> _shown = new();

    public HelpWindow(Window owner, Action<string> run, string? start = null)
    {
        _run = run;
        Owner = owner;
        Title = "Architecture 4D Help";
        Width = 980; Height = 680;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (Brush)owner.FindResource("PanelBrush");
        Foreground = (Brush)owner.FindResource("TextBrush");
        _subtle = (Brush)owner.FindResource("TextSubtleBrush");
        _accent = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xF0));
        _list.Background = Brushes.Transparent;
        _list.Foreground = Foreground;

        var left = new DockPanel { Margin = new Thickness(10) };
        var searchBox = new StackPanel();
        searchBox.Children.Add(new TextBlock { Text = "Search commands and guides", Foreground = _subtle, FontSize = 11, Margin = new Thickness(0, 0, 0, 3) });
        searchBox.Children.Add(_search);
        DockPanel.SetDock(searchBox, Dock.Top);
        left.Children.Add(searchBox);
        _list.Margin = new Thickness(0, 8, 0, 0);
        left.Children.Add(_list);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(320) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(left);
        var scroll = new ScrollViewer { Content = _page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetColumn(scroll, 1);
        grid.Children.Add(scroll);
        Content = grid;

        _search.TextChanged += (_, _) => Fill();
        _list.SelectionChanged += (_, _) => { if (_list.SelectedIndex >= 0 && _list.SelectedIndex < _shown.Count) Show(_shown[_list.SelectedIndex]); };
        Fill();
        var first = start != null ? HelpCatalog.ForCommand(start) : null;
        Show(first ?? HelpCatalog.Topics.First(t => t.Id == "guide-start"));
        if (first != null) _list.SelectedIndex = _shown.IndexOf(first);
        Loaded += (_, _) => _search.Focus();
    }

    private void Fill()
    {
        _shown = HelpCatalog.Search(_search.Text).ToList();
        _list.ItemsSource = _shown.Select(t =>
        {
            var tb = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 1) };
            tb.Inlines.Add(new Run(t.Title) { FontWeight = t.IsGuide ? FontWeights.SemiBold : FontWeights.Normal });
            tb.Inlines.Add(new Run(t.IsGuide ? "   guide" : $"   {t.Command}") { Foreground = _subtle, FontSize = 10.5 });
            return tb;
        }).ToList();
    }

    private void Show(HelpTopic t)
    {
        _page.Children.Clear();
        _page.Children.Add(new TextBlock { Text = t.Category.ToUpperInvariant(), Foreground = _subtle, FontSize = 11, FontWeight = FontWeights.SemiBold });
        _page.Children.Add(new TextBlock { Text = t.Title, FontSize = 22, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 0, 6), TextWrapping = TextWrapping.Wrap });
        if (t.Command != null)
        {
            var where = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = _subtle, Margin = new Thickness(0, 0, 0, 10) };
            where.Inlines.Add(new Run("Command  ") { FontWeight = FontWeights.SemiBold });
            where.Inlines.Add(new Run(t.Command) { FontFamily = new FontFamily("Consolas"), Foreground = Foreground });
            if (t.Where != null) { where.Inlines.Add(new Run("     Where  ") { FontWeight = FontWeights.SemiBold }); where.Inlines.Add(new Run(t.Where)); }
            _page.Children.Add(where);
        }
        _page.Children.Add(new TextBlock { Text = t.Summary.Length > 0 ? t.Summary : "No description yet.", TextWrapping = TextWrapping.Wrap, FontSize = 13.5, LineHeight = 20 });
        if (t.Steps is { Length: > 0 } steps)
        {
            _page.Children.Add(new TextBlock { Text = "How to", FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 16, 0, 4) });
            for (int i = 0; i < steps.Length; i++)
            {
                var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                var n = new TextBlock { Text = $"{i + 1}.", Width = 24, Foreground = _accent, FontWeight = FontWeights.SemiBold };
                DockPanel.SetDock(n, Dock.Left);
                row.Children.Add(n);
                row.Children.Add(new TextBlock { Text = steps[i], TextWrapping = TextWrapping.Wrap, FontSize = 13 });
                _page.Children.Add(row);
            }
        }
        if (t.Command != null)
        {
            var run = new Button { Content = $"Run {t.Command}", Padding = new Thickness(14, 4, 14, 4), Margin = new Thickness(0, 18, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            run.Click += (_, _) => { Close(); _run(t.Command); };
            _page.Children.Add(run);
        }
        var related = HelpCatalog.Topics.Where(x => x != t && x.Category == t.Category && !x.IsGuide).Take(8).ToList();
        if (related.Count > 0)
        {
            _page.Children.Add(new TextBlock { Text = $"More in {t.Category}", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 22, 0, 4) });
            var wrap = new WrapPanel();
            foreach (var r in related)
            {
                var link = new TextBlock { Text = r.Title, Foreground = _accent, Cursor = System.Windows.Input.Cursors.Hand, Margin = new Thickness(0, 0, 14, 4), TextDecorations = TextDecorations.Underline };
                link.MouseLeftButtonUp += (_, _) => Show(r);
                wrap.Children.Add(link);
            }
            _page.Children.Add(wrap);
        }
    }
}
