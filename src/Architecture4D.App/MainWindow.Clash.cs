using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Architecture4D.Core.Clash;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;
using Microsoft.Win32;

namespace Architecture4D.App;

/// <summary>
/// Clash checks (CLASH-01..03): CLASH runs the check and records issues; ISSUES lists them with
/// the fixes the checker can prove clear, applied only when approved. After any edit the changed
/// elements are checked again and new clashes are reported straight away.
/// </summary>
public partial class MainWindow
{
    /// <summary>Clashes the last edit made that are not yet recorded as issues; shown in plan until CLASH records them.</summary>
    private List<ClashFinding> _liveClashes = new();
    private bool _clashWatch;
    private Window? _issuesWindow;

    private void CheckClashes()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var found = ClashDetector.Check(_doc, _civil);
        (int added, int resolved) r = default;
        _doc.Edit("Check clashes", p => r = ClashIssues.Update(p, found));
        _liveClashes.Clear();
        _clashWatch = true;
        int open = _doc.Project.Issues.Count(i => i.Status != IssueStatus.Resolved);
        Log($"clash check: {found.Count} found in {sw.ElapsedMilliseconds} ms ({found.Count(c => c.Kind == ClashKind.Hard)} hard, {found.Count(c => c.Kind == ClashKind.Penetration)} penetrations, " +
            $"{found.Count(c => c.Kind == ClashKind.Clearance)} clearances, {found.Count(c => c.Kind == ClashKind.Duplicate)} duplicates); {r.added} new, {r.resolved} resolved, {open} open");
        foreach (var c in found.Take(8)) Log($"  {c.Severity}: {c.Description}");
        if (_civil.Count == 0) Log("  (no civil drawing is linked; LINKCIVIL brings in its utilities)");
        Plan.InvalidateVisual();
        ShowIssues();
    }

    /// <summary>CLASH-02: after an edit, checks what it changed and reports clashes the issue list does not have yet.</summary>
    private void CheckAfterEdit(ChangeSet cs)
    {
        if (!_clashWatch || cs.Action.Contains("clash", StringComparison.OrdinalIgnoreCase)) return;
        var changed = cs.Added.Concat(cs.Modified).ToList();
        if (changed.Count == 0) { _liveClashes.RemoveAll(c => cs.Removed.Any(id => c.A.ElementId == id || c.B.ElementId == id)); return; }
        var focus = _doc.Dependents(changed);
        var known = _doc.Project.Issues.Where(i => i.Status != IssueStatus.Resolved).Select(i => i.Key).ToHashSet();
        var found = ClashDetector.Check(_doc, _civil, only: focus);
        _liveClashes.RemoveAll(c => focus.Contains(c.A.ElementId ?? Guid.Empty) || focus.Contains(c.B.ElementId ?? Guid.Empty));
        foreach (var c in found.Where(c => !known.Contains(c.Key)))
        {
            _liveClashes.Add(c);
            Log($"clash: {c.Description} (CLASH records it as an issue)");
        }
        var cleared = _doc.Project.Issues.Count(i => i.Status != IssueStatus.Resolved && i.Elements.Any(focus.Contains) && found.All(c => c.Key != i.Key));
        if (cleared > 0) Log($"{cleared} clash issue{(cleared == 1 ? "" : "s")} no longer found; CLASH marks {(cleared == 1 ? "it" : "them")} resolved");
    }

    /// <summary>The marks the plan draws: open issues on the level, and fresh clashes not yet recorded.</summary>
    private IEnumerable<(Vec3 at, string label, ClashSeverity severity)> ClashMarks(Guid levelId)
    {
        foreach (var i in _doc.Project.Issues.Where(i => i.Status != IssueStatus.Resolved && i.LevelId == levelId))
            yield return (i.Location, i.Number.ToString(), i.Severity);
        foreach (var c in _liveClashes.Where(c => c.A.LevelId == levelId || c.B.LevelId == levelId))
            yield return (c.Location, "!", c.Severity);
    }

    private sealed class IssueRow
    {
        public required ClashIssue Issue { get; init; }
        public int No => Issue.Number;
        public string Status => Issue.Status.ToString();
        public string Severity => Issue.Severity.ToString();
        public string Kind => Issue.Kind.ToString();
        public string A => Issue.A;
        public string B => Issue.B;
        public string Depth => ClashDetector.Feet(Issue.Depth);
        public string Owner => Issue.Owner;
        public string Found => $"r{Issue.FoundAt}";
        public string Description => Issue.Description;
        public string Note => Issue.Note ?? "";
    }

    private void ShowIssues()
    {
        _issuesWindow?.Close();
        Brush B(string key) => (Brush)FindResource(key);
        var grid = new DataGrid
        {
            IsReadOnly = true, AutoGenerateColumns = true, FontSize = 12, HeadersVisibility = DataGridHeadersVisibility.Column, SelectionMode = DataGridSelectionMode.Single,
            Background = B("PanelBrush"), RowBackground = B("PanelBrush"), AlternatingRowBackground = B("WindowBrush"),
            Foreground = B("TextBrush"), BorderBrush = B("BorderBrush"),
            HorizontalGridLinesBrush = B("BorderSoftBrush"), VerticalGridLinesBrush = B("BorderSoftBrush"),
        };
        grid.AutoGeneratingColumn += (_, e) => { if (e.PropertyName == nameof(IssueRow.Issue)) e.Cancel = true; };
        var header = new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader));
        header.Setters.Add(new Setter(BackgroundProperty, B("PanelHeaderBrush")));
        header.Setters.Add(new Setter(ForegroundProperty, B("TextBrush")));
        header.Setters.Add(new Setter(PaddingProperty, new Thickness(6, 4, 6, 4)));
        header.Setters.Add(new Setter(BorderBrushProperty, B("BorderBrush")));
        header.Setters.Add(new Setter(BorderThicknessProperty, new Thickness(0, 0, 1, 1)));
        grid.ColumnHeaderStyle = header;
        var cell = new Style(typeof(DataGridCell));
        cell.Setters.Add(new Setter(BorderThicknessProperty, new Thickness(0)));
        cell.Setters.Add(new Setter(PaddingProperty, new Thickness(4, 2, 4, 2)));
        var selected = new Trigger { Property = DataGridCell.IsSelectedProperty, Value = true };
        selected.Setters.Add(new Setter(BackgroundProperty, B("AccentDimBrush")));
        selected.Setters.Add(new Setter(ForegroundProperty, B("TextBrush")));
        cell.Triggers.Add(selected);
        grid.CellStyle = cell;

        var fixes = new ListBox { Height = 96, Background = B("PanelBrush"), Foreground = B("TextBrush"), BorderBrush = B("BorderBrush"), Margin = new Thickness(8, 0, 8, 0) };
        var status = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), TextWrapping = TextWrapping.Wrap };
        Button Btn(string text, string tip) => new() { Content = text, ToolTip = tip, Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 6, 0) };
        var show = Btn("Show", "Go to the clash in plan and select what clashes");
        var find = Btn("Find fixes", "Try moves that clear the clash, on a copy of the project");
        var apply = Btn("Approve fix", "Apply the chosen fix as one undoable step, then check again");
        var active = Btn("Mark active", "Someone is working on it");
        var resolve = Btn("Resolve", "Close the issue by hand (a later check reopens it if the clash is still there)");
        var recheck = Btn("Check again", "Run the clash check again");
        var csv = Btn("Export CSV…", "Save the issue list");
        var buttons = new WrapPanel { Margin = new Thickness(8, 8, 8, 4) };
        foreach (var b in new[] { show, find, apply, active, resolve, recheck, csv }) buttons.Children.Add(b);
        var bottom = new StackPanel();
        bottom.Children.Add(buttons);
        bottom.Children.Add(fixes);
        bottom.Children.Add(status);
        var root = new DockPanel();
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);
        root.Children.Add(grid);
        var w = new Window { Title = "Clash Issues", Owner = this, Width = 1000, Height = 560, Content = root, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = B("WindowBrush") };
        _issuesWindow = w;
        w.Closed += (_, _) => { if (_issuesWindow == w) _issuesWindow = null; Plan.Ghost.Clear(); Plan.InvalidateVisual(); };

        List<ClashFix> offered = new();
        void Fill(Guid? keep = null)
        {
            var rows = _doc.Project.Issues.OrderBy(i => i.Status == IssueStatus.Resolved).ThenByDescending(i => i.Severity).ThenBy(i => i.Number)
                          .Select(i => new IssueRow { Issue = i }).ToList();
            grid.ItemsSource = rows;
            grid.SelectedItem = rows.FirstOrDefault(r => r.Issue.Id == keep) ?? rows.FirstOrDefault();
            int open = rows.Count(r => r.Issue.Status != IssueStatus.Resolved);
            status.Text = rows.Count == 0 ? "No clash issues." : $"{open} open, {rows.Count - open} resolved.";
        }
        ClashIssue? Current() => (grid.SelectedItem as IssueRow)?.Issue is { } i ? _doc.Project.Issues.FirstOrDefault(x => x.Id == i.Id) : null;
        void SetStatus(IssueStatus s)
        {
            if (Current() is not { } i) return;
            _doc.Edit($"Clash issue {i.Number}: {s}", p => { var x = p.Issues.First(y => y.Id == i.Id); x.Status = s; x.ResolvedAt = s == IssueStatus.Resolved ? p.Revision : null; });
            Fill(i.Id);
        }
        grid.SelectionChanged += (_, _) => { fixes.ItemsSource = null; offered.Clear(); Plan.Ghost.Clear(); Plan.InvalidateVisual(); };
        show.Click += (_, _) => { if (Current() is { } i) ShowIssue(i); };
        grid.MouseDoubleClick += (_, _) => { if (Current() is { } i) ShowIssue(i); };
        find.Click += (_, _) =>
        {
            if (Current() is not { } i) return;
            var f = ClashIssues.Finding(_doc, i, _civil);
            if (f == null) { status.Text = $"Issue {i.Number} is no longer found; Check again resolves it."; return; }
            offered = ClashIssues.Alternatives(_doc, f, _civil);
            fixes.ItemsSource = offered.Select(x => x.Description + (x.Remaining.Count > 0 ? $" (leaves {x.Remaining.Count} clearance note{(x.Remaining.Count == 1 ? "" : "s")})" : "")).ToList();
            if (offered.Count > 0) fixes.SelectedIndex = 0;
            status.Text = offered.Count > 0
                ? $"{offered.Count} fix{(offered.Count == 1 ? "" : "es")} that clear issue {i.Number}; nothing changes until one is approved. The dashed outline shows it in plan."
                : ClashIssues.Movable(f) == null
                    ? $"Nothing here may be moved for issue {i.Number} (a civil line, the structure or a wall): it needs {i.Owner} to decide."
                    : $"No clear position nearby for issue {i.Number}.";
        };
        fixes.SelectionChanged += (_, _) =>
        {
            Plan.Ghost.Clear();
            if (fixes.SelectedIndex >= 0 && fixes.SelectedIndex < offered.Count) Plan.Ghost.AddRange(Preview(offered[fixes.SelectedIndex]));
            Plan.InvalidateVisual();
        };
        apply.Click += (_, _) =>
        {
            if (Current() is not { } i || fixes.SelectedIndex < 0 || fixes.SelectedIndex >= offered.Count) { status.Text = "Find fixes and pick one first."; return; }
            var fix = offered[fixes.SelectedIndex];
            var (_, again) = ClashIssues.Apply(_doc, fix, _civil, issue: i);
            Plan.Ghost.Clear();
            Log($"clash issue {i.Number}: {fix.Description}; rechecked, {again.Count} clash{(again.Count == 1 ? "" : "es")} left around it");
            Fill(i.Id);
            fixes.ItemsSource = null; offered.Clear();
        };
        active.Click += (_, _) => SetStatus(IssueStatus.Active);
        resolve.Click += (_, _) => SetStatus(IssueStatus.Resolved);
        recheck.Click += (_, _) => { var keep = Current()?.Id; w.Close(); CheckClashes(); };
        csv.Click += (_, _) =>
        {
            var dlg = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "Clash Issues.csv" };
            if (dlg.ShowDialog(w) == true) File.WriteAllText(dlg.FileName, ClashIssues.Report(_doc.Project).ToCsv());
        };
        Fill();
        w.Show();
    }

    /// <summary>The fix drawn in plan before it is approved: the moved element's outline, or the opening.</summary>
    private IEnumerable<PlanCurve> Preview(ClashFix fix)
    {
        if (fix.Opening != null) { yield return new PlanCurve(fix.Opening, true, PlanStyle.Projection); yield break; }
        if (_doc.Project.Find(fix.ElementId) is not { } e) yield break;
        foreach (var c in _doc.Geometry(e).Plan)
            yield return c with { Points = c.Points.Select(p => p + fix.Delta).ToList() };
    }

    private void ShowIssue(ClashIssue i)
    {
        if (i.LevelId != Guid.Empty && _doc.Project.Level(i.LevelId) != null && i.LevelId != _levelId) { _levelId = i.LevelId; RefreshAll(); }
        ViewTabs.SelectedIndex = 0;
        Plan.Selection.Clear();
        foreach (var id in i.Elements) Plan.Selection.Add(id);
        Plan.CenterOn(i.Location.XY);
        ShowProperties();
        Log($"clash issue {i.Number} ({i.Status}, {i.Severity}): {i.Description}");
    }
}
