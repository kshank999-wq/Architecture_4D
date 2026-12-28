using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Architecture4D.Core.Sheets.Shared;

namespace Architecture4D.App.Views;

/// <summary>
/// REVISIONS: the project's revision record, as Civil Survey 4D keeps it - number or letter, date, what changed,
/// by whom, its status, and the sheets it touches (none for the whole set). The sheets' revision blocks show it.
/// </summary>
public sealed class RevisionsWindow : Window
{
    public sealed class Row
    {
        public string Id { get; set; } = "";
        public string Date { get; set; } = DateTime.Today.ToString("yyyy-MM-dd");
        public string Description { get; set; } = "";
        public string By { get; set; } = "";
        public RevisionStatus Status { get; set; } = RevisionStatus.Draft;
        /// <summary>Sheet numbers, comma separated; blank for every sheet.</summary>
        public string Sheets { get; set; } = "";
    }

    private readonly ObservableCollection<Row> _rows = new();

    public RevisionsWindow(Window owner, IReadOnlyList<string> sheets)
    {
        Title = "Revisions";
        Width = 820; Height = 460;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (Brush)owner.FindResource("PanelBrush");
        Foreground = (Brush)owner.FindResource("TextBrush");
        foreach (var r in Revisions.All.OrderBy(r => r.Order))
            _rows.Add(new Row { Id = r.Id, Date = r.Date, Description = r.Description, By = r.By, Status = r.Status, Sheets = r.Scope == RevisionScope.Project ? "" : string.Join(", ", r.Sheets) });

        var grid = new DataGrid { ItemsSource = _rows, AutoGenerateColumns = false, CanUserAddRows = true, CanUserDeleteRows = true, HeadersVisibility = DataGridHeadersVisibility.Column, FontSize = 12 };
        grid.Columns.Add(new DataGridTextColumn { Header = "No.", Binding = new System.Windows.Data.Binding(nameof(Row.Id)), Width = 50 });
        grid.Columns.Add(new DataGridTextColumn { Header = "Date", Binding = new System.Windows.Data.Binding(nameof(Row.Date)), Width = 95 });
        grid.Columns.Add(new DataGridTextColumn { Header = "Description", Binding = new System.Windows.Data.Binding(nameof(Row.Description)), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        grid.Columns.Add(new DataGridTextColumn { Header = "By", Binding = new System.Windows.Data.Binding(nameof(Row.By)), Width = 55 });
        grid.Columns.Add(new DataGridComboBoxColumn { Header = "Status", ItemsSource = Enum.GetValues<RevisionStatus>(), SelectedItemBinding = new System.Windows.Data.Binding(nameof(Row.Status)), Width = 90 });
        grid.Columns.Add(new DataGridTextColumn { Header = "Sheets (blank: all)", Binding = new System.Windows.Data.Binding(nameof(Row.Sheets)), Width = 150 });

        var note = new TextBlock { Text = $"Numbers and letters are separate series. Sheets: {string.Join(", ", sheets)}.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), FontSize = 11, Foreground = (Brush)owner.FindResource("TextSubtleBrush") };
        var ok = new Button { Content = "OK", IsDefault = true, Padding = new Thickness(18, 3, 18, 3), Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(18, 3, 18, 3) };
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        bar.Children.Add(ok); bar.Children.Add(cancel);
        var dock = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(bar, Dock.Bottom); DockPanel.SetDock(note, Dock.Bottom);
        dock.Children.Add(bar); dock.Children.Add(note); dock.Children.Add(grid);
        Content = dock;

        ok.Click += (_, _) =>
        {
            grid.CommitEdit(DataGridEditingUnit.Row, true);
            Revisions.All.Clear();
            int order = 0;
            foreach (var r in _rows.Where(r => r.Id.Trim().Length > 0))
            {
                var rec = new RevisionRecord { Id = r.Id.Trim(), Date = r.Date.Trim(), Description = r.Description.Trim(), By = r.By.Trim(), Status = r.Status, Order = ++order };
                var on = r.Sheets.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                rec.Scope = on.Count == 0 ? RevisionScope.Project : RevisionScope.Sheets;
                rec.Sheets.AddRange(on);
                Revisions.All.Add(rec);
            }
            DialogResult = true;
        };
    }
}
