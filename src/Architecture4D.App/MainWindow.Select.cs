using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Architecture4D.App.Icons;
using Architecture4D.Core.Editing;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.App;

/// <summary>
/// Selecting: the selection toolbar beside the views (the arrow, a box, a lasso, select similar,
/// select all, clear), the A key for the arrow, and what a box or lasso picks up.
/// </summary>
public partial class MainWindow
{
    private readonly Dictionary<string, Button> _selectButtons = new();

    /// <summary>Builds the vertical selection toolbar.</summary>
    private void BuildSelectBar()
    {
        void Add(string cmd, string icon, string tip)
        {
            var b = new Button
            {
                Width = 34, Height = 34, Margin = new Thickness(2, 2, 2, 0), Padding = new Thickness(0), ToolTip = tip,
                Background = Brushes.Transparent, BorderThickness = new Thickness(1), BorderBrush = Brushes.Transparent,
                Content = new VxIcon { Kind = icon, Width = 22, Height = 22 }, Cursor = System.Windows.Input.Cursors.Hand,
            };
            b.Click += (_, _) => Run(cmd, Array.Empty<string>());
            _selectButtons[cmd] = b;
            SelectBar.Children.Add(b);
        }
        void Gap() => SelectBar.Children.Add(new Border { Height = 1, Margin = new Thickness(4, 6, 4, 4), Background = (Brush)FindResource("BorderBrush") });
        Add("SELECT", "ArchSelect", "Select (A): click an element; drag in empty space for a box — left to right takes what's wholly inside, right to left what it touches. Ctrl adds, Shift removes. Esc ends any tool.");
        Add("SELECTBOX", "ArchSelectBox", "Box select: drag a box. Left to right: wholly inside. Right to left: anything it touches.");
        Add("LASSO", "ArchLasso", "Lasso select: drag a freehand outline around what you want (hold Alt to take what it touches).");
        Gap();
        Add("SELECTSIMILAR", "ArchSelectSimilar", "Select similar: everything on this level of the same type as the selection (the same wall type, the same door …).");
        Add("SELECTALL", "ArchSelectAll", "Select everything on this level.");
        Add("SELECTNONE", "ArchSelectNone", "Clear the selection (Esc).");
        Plan.AreaSelected += OnAreaSelected;
        ShowSelectMode();
    }

    private void ShowSelectMode()
    {
        var accent = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xF0));
        foreach (var (cmd, b) in _selectButtons)
        {
            bool on = _tool == null && (cmd == "SELECTBOX" && Plan.SelectMode == Views.PlanView.SelectShape.Box
                                        || cmd == "LASSO" && Plan.SelectMode == Views.PlanView.SelectShape.Lasso
                                        || cmd == "SELECT" && Plan.SelectMode == Views.PlanView.SelectShape.Box);
            b.BorderBrush = on ? accent : Brushes.Transparent;
            b.Background = on ? new SolidColorBrush(Color.FromArgb(0x30, 0x4C, 0x8D, 0xF0)) : Brushes.Transparent;
        }
    }

    /// <summary>SELECT, SELECTBOX, LASSO, SELECTSIMILAR, SELECTALL, SELECTNONE.</summary>
    private void RunSelect(string cmd)
    {
        switch (cmd)
        {
            case "SELECT":
            case "SELECTBOX":
                if (_tool != null) EndTool();
                Plan.SelectMode = Views.PlanView.SelectShape.Box;
                Status(cmd == "SELECT" ? "Select: click an element, or drag a box (left to right: inside; right to left: touching). Ctrl adds, Shift removes."
                                       : "Box select: drag a box. Left to right takes what's wholly inside; right to left, what it touches.");
                break;
            case "LASSO":
                if (_tool != null) EndTool();
                Plan.SelectMode = Views.PlanView.SelectShape.Lasso;
                Status("Lasso: drag an outline around what you want. Hold Alt to take what it touches.");
                break;
            case "SELECTALL":
                if (_tool != null) EndTool();
                Plan.Selection.Clear();
                foreach (var e in _doc.Project.Elements.Where(e => e.LevelId == CurrentLevel.Id)) Plan.Selection.Add(e.Id);
                Log($"{Plan.Selection.Count} selected on {CurrentLevel.Name}");
                break;
            case "SELECTNONE":
                if (_tool != null) EndTool();
                Plan.Selection.Clear();
                break;
            case "SELECTSIMILAR":
            {
                var picked = _doc.Project.Elements.Where(e => Plan.Selection.Contains(e.Id)).ToList();
                if (picked.Count == 0) { Log("Select something first: SELECTSIMILAR then picks everything of the same type on this level."); break; }
                var keys = picked.Select(TypeKey).ToHashSet();
                foreach (var e in _doc.Project.Elements.Where(e => e.LevelId == CurrentLevel.Id && keys.Contains(TypeKey(e)))) Plan.Selection.Add(e.Id);
                Log($"{Plan.Selection.Count} selected: the same type as the selection");
                break;
            }
        }
        Plan.InvalidateVisual();
        ShowProperties();
        ShowSelectMode();
    }

    /// <summary>What "the same type" means: the wall type, the family and type, otherwise the category.</summary>
    private static string TypeKey(Element e) => e switch
    {
        Wall w => "wall:" + w.Assembly,
        Floor f => "floor:" + f.Assembly,
        Roof r => "roof:" + r.Assembly,
        FamilyInstance fi => $"fam:{fi.Family}:{fi.TypeName}",
        _ => "cat:" + e.Category,
    };

    private void OnAreaSelected(List<Vec2> outline, bool crossing, System.Windows.Input.ModifierKeys mods)
    {
        if (_tool != null) return;
        var ids = AreaSelection.Select(_doc, CurrentLevel.Id, outline, crossing);
        bool add = (mods & System.Windows.Input.ModifierKeys.Control) != 0, remove = (mods & System.Windows.Input.ModifierKeys.Shift) != 0;
        if (!add && !remove) Plan.Selection.Clear();
        foreach (var id in ids) { if (remove) Plan.Selection.Remove(id); else Plan.Selection.Add(id); }
        Status($"{Plan.Selection.Count} selected");
        Plan.InvalidateVisual();
        ShowProperties();
    }
}
