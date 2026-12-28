using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Architecture4D.Core.Annotation;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;
using Architecture4D.Core.Sheets;
using Architecture4D.Core.Views;
using Architecture4D.Core.Units;

namespace Architecture4D.App;

/// <summary>
/// Annotation tools (DOC-02) and the elevation and section views (DOC-03): dimensions by picking walls, grids, doors or points; text notes, with
/// or without a leader; and tags on elements. All are drawn in plan and on sheets at the view scale.
/// </summary>
public partial class MainWindow
{
    private readonly List<DimRef> _dimRefs = new();
    private bool _dimPlacing, _dimAligned;
    private string _noteText = "NOTE";
    private Guid? _tagElement;


    private void StartAnnotate(string cmd, string[] args)
    {
        switch (cmd)
        {
            case "DIM": case "DIMALIGNED":
                _dimAligned = cmd == "DIMALIGNED";
                StartTool("DIM", _dimAligned
                    ? "Click the points to measure between; Enter or right-click when done, then click where the line goes. Aligned: measured along the first two points."
                    : "Click the walls, grid lines, doors or points to measure between; Enter or right-click when done, then click where the line goes.", null, rubber: true);
                _dimRefs.Clear();
                _dimPlacing = false;
                break;
            case "TEXT":
                _noteText = args.Length > 0 ? string.Join(' ', args) : "NOTE";
                StartTool("TEXT", "Click where the note goes; then type its words in Properties.", null);
                break;
            case "LEADER":
                _noteText = args.Length > 0 ? string.Join(' ', args) : "NOTE";
                StartTool("LEADER", "Click the point the arrow points at, then where the note goes.", null, rubber: true);
                break;
            case "SECTION":
                StartTool("SECTION", "Click the two ends of the section line. It looks to the left of the way you draw it (Shift holds 0/90°); it goes on a sections sheet.", null, rubber: true);
                break;
            case "ELEVATIONS":
            {
                var made = new List<Sheet>();
                _doc.Edit("exterior elevations", _ => made = SheetLayout.AddElevationSheets(_doc));
                Log($"the four exterior elevations on {string.Join(", ", made.Select(x => x.Number))} at {DrawingScale.LabelFor(made[0].Viewports[0].FeetPerInch)}");
                RefreshAll();
                OpenSheet(made[0].Id);
                break;
            }
            case "PLACEELEVATION":
            {
                if (CurrentSheet is not { } sh) { Log("Open a sheet first (SHEET makes one), or use ELEVATIONS for a sheet of all four."); break; }
                var side = ViewDirection.South;
                if (args.Length > 0 && !Enum.TryParse(args[0], true, out side)) { Log($"'{args[0]}' is not a side: north, south, east or west"); break; }
                var sid = sh.Id;
                Viewport? vp = null;
                _doc.Edit($"place {side.ToString().ToLowerInvariant()} elevation", p => vp = SheetLayout.AddElevation(_doc, p.Sheets.First(x => x.Id == sid), side));
                if (!OnSheet) ViewTabs.SelectedItem = SheetTab;
                Log($"placed the {side.ToString().ToLowerInvariant()} elevation on {sh.Number} at {DrawingScale.LabelFor(vp!.FeetPerInch)}");
                LogIssues();
                break;
            }
            case "TAG":
                _tagElement = null;
                StartTool("TAG", "Click the element to tag, then where the tag goes. Esc to finish.", null);
                Plan.Snapping = false;
                break;
        }
    }

    /// <summary>A left click for an annotation tool; false if the active tool is not one.</summary>
    private bool AnnotateClick(Vec2 m)
    {
        var lvl = CurrentLevel;
        var p = _doc.Project;
        switch (_tool)
        {
            case "DIM" when !_dimPlacing:
            {
                var r = Annotator.Pick(p, lvl.Id, m, Plan.ModelUnits(8));
                var at = Annotator.Resolve(p, r);
                if (_dimRefs.Any(x => Annotator.Resolve(p, x).DistanceTo(at) < 1e-6)) { Status("That point is already in the dimension."); return true; }
                _dimRefs.Add(r);
                Plan.Picks.Add(at);
                Status($"{_dimRefs.Count} point{(_dimRefs.Count == 1 ? "" : "s")} (last: {Annotator.Describe(p, r)}). " +
                       (_dimRefs.Count < 2 ? "Click the next." : "Click more, or press Enter or right-click to place the line."));
                return true;
            }
            case "DIM":
            {
                var refs = _dimRefs.ToList();
                double angle = Annotator.ChooseAngle(p, refs, m, _dimAligned);
                var dim = new Dimension { LevelId = lvl.Id, Refs = refs, Angle = angle, LinePoint = m };
                _doc.Edit(refs.Count > 2 ? "dimension string" : "dimension", q => q.Annotations.Dimensions.Add(dim));
                Log("dimension " + string.Join(" + ", Annotator.Values(_doc.Project, dim).Select(v => Length.Format(v, _doc.Project.Units))));
                _dimRefs.Clear();
                _dimPlacing = false;
                Plan.Picks.Clear();
                Plan.Preview = null;
                Plan.Snapping = true;
                Plan.RubberBand = true;
                Status("Click the first point of the next dimension, or Esc to finish.");
                return true;
            }
            case "TEXT":
            {
                var note = new TextNote { LevelId = lvl.Id, At = m, Text = _noteText };
                _doc.Edit("text note", q => q.Annotations.Notes.Add(note));
                EndTool();
                Select(note.Id);
                return true;
            }
            case "LEADER" when Plan.Picks.Count == 0:
                Plan.Picks.Add(m);
                Status("Click where the note goes.");
                return true;
            case "LEADER":
            {
                var note = new TextNote { LevelId = lvl.Id, At = m, Text = _noteText, Leader = Plan.Picks[0] };
                _doc.Edit("note with leader", q => q.Annotations.Notes.Add(note));
                EndTool();
                Select(note.Id);
                return true;
            }
            case "SECTION" when Plan.Picks.Count == 0:
                Plan.Picks.Add(m);
                Status("Click the other end of the section line.");
                return true;
            case "SECTION":
            {
                var a = Plan.Picks[0];
                if (a.DistanceTo(m) < 0.5) { Status("Make the section line longer."); return true; }
                MakeSection(a, m);
                EndTool();
                RefreshAll();
                return true;
            }
            case "TAG" when _tagElement == null:
            {
                var hit = Plan.HitTest(Plan.ToScreen(m));
                if (hit is not { } id || p.Find(id) is not { } e) { Status("Click on an element (a door, window, wall, room...)."); return true; }
                _tagElement = id;
                Plan.Selection.Clear();
                Plan.Selection.Add(id);
                Plan.InvalidateVisual();
                Status($"Click where the tag for {e} goes.");
                return true;
            }
            case "TAG":
            {
                var e = p.Find(_tagElement.Value);
                _tagElement = null;
                Plan.Selection.Clear();
                if (e == null) return true;
                var tag = new Tag { LevelId = lvl.Id, ElementId = e.Id, At = m };
                _doc.Edit("tag", q => q.Annotations.Tags.Add(tag));
                Log($"tagged {e}: {Annotator.TagText(_doc.Project, tag).Replace('\n', ' ')}");
                Status("Click the next element to tag, or Esc to finish.");
                return true;
            }
        }
        return false;
    }

    /// <summary>Right-click or Enter while picking dimension points: go on to placing the line.</summary>
    private bool DimPlace()
    {
        if (_tool != "DIM" || _dimPlacing || _dimRefs.Count < 2) return false;
        _dimPlacing = true;
        Plan.Snapping = false;
        Plan.RubberBand = false;
        Status("Click where the dimension line goes" + (_dimAligned ? "." : " (type A for aligned)."));
        UpdateDimPreview();
        return true;
    }

    private void UpdateDimPreview()
    {
        if (_tool != "DIM" || !_dimPlacing) { Plan.Preview = null; return; }
        var dim = new Dimension
        {
            LevelId = CurrentLevel.Id, Refs = _dimRefs.ToList(), LinePoint = _cursor,
            Angle = Annotator.ChooseAngle(_doc.Project, _dimRefs, _cursor, _dimAligned),
        };
        Plan.Preview = Annotator.Draw(_doc.Project, dim, Annotator.PlanFeetPerInch);
    }

    /// <summary>A word typed while an annotation tool runs.</summary>
    private bool AnnotateValue(string text)
    {
        if (_tool == "DIM" && text.Equals("A", StringComparison.OrdinalIgnoreCase))
        {
            _dimAligned = !_dimAligned;
            Status(_dimAligned ? "Aligned: measured along the first two points." : "Linear: square to parallel walls, else horizontal or vertical.");
            UpdateDimPreview();
            Plan.InvalidateVisual();
            return true;
        }
        if (_tool is "TEXT" or "LEADER")
        {
            _noteText = text;
            Status($"The note will say \"{text}\". Click where it goes.");
            return true;
        }
        return false;
    }

    private void ShowAnnotationProperties(object a)
    {
        TypeSelector.ItemsSource = null;
        var p = _doc.Project;
        var units = p.Units;
        void Set<T>(Guid id, string action, Action<T> change) where T : class =>
            _doc.Edit(action, q => { if (q.Annotations.Find(id) is T x) change(x); });
        bool Number(string v, out double d) => double.TryParse(v.TrimEnd('°'), NumberStyles.Float, CultureInfo.InvariantCulture, out d) && double.IsFinite(d);

        switch (a)
        {
            case Dimension d:
            {
                var id = d.Id;
                var values = Annotator.Values(p, d);
                Heading(values.Count > 1 ? $"Dimension string  ·  {values.Count} values" : "Dimension");
                Row(values.Count > 1 ? "Values" : "Value", string.Join("   ", values.Select(v => Length.Format(v, units))));
                if (values.Count > 1) Row("Overall", Length.Format(values.Sum(), units));
                if (values.Count == 1)
                    TextEditor("Text", d.Text, v => { Set<Dimension>(id, "set dimension text", x => x.Text = v); return true; });
                TextEditor("Angle", d.Angle.ToString("0.###", CultureInfo.InvariantCulture), v =>
                {
                    if (!Number(v, out var deg)) return false;
                    Set<Dimension>(id, "set dimension angle", x => x.Angle = deg);
                    return true;
                });
                for (int i = 0; i < d.Refs.Count; i++) Row($"Point {i + 1}", Annotator.Describe(p, d.Refs[i]));
                Row("", "Drag the grip to move the line. Points fixed to walls, grids or doors follow them.");
                break;
            }
            case TextNote n:
            {
                var id = n.Id;
                Heading(n.Leader != null ? "Note with leader" : "Text note");
                var box = new TextBox { Text = n.Text, FontSize = 11, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 44 };
                string last = n.Text;
                box.LostKeyboardFocus += (_, _) =>
                {
                    if (box.Text == last || box.Text.Trim().Length == 0) return;
                    last = box.Text;
                    var text = box.Text.Replace("\r", "").TrimEnd('\n');
                    Set<TextNote>(id, "edit note", x => x.Text = text);
                };
                Editor("Text", box);
                TextEditor("Size (pt)", n.Size.ToString("0.##", CultureInfo.InvariantCulture), v =>
                {
                    if (!Number(v, out var s) || s < 3 || s > 72) return false;
                    Set<TextNote>(id, "set note size", x => x.Size = s);
                    return true;
                });
                TextEditor("Angle", n.Angle.ToString("0.###", CultureInfo.InvariantCulture), v =>
                {
                    if (!Number(v, out var deg)) return false;
                    Set<TextNote>(id, "set note angle", x => x.Angle = deg);
                    return true;
                });
                var leader = new CheckBox { IsChecked = n.Leader != null };
                leader.Click += (_, _) => Set<TextNote>(id, leader.IsChecked == true ? "add leader" : "remove leader",
                    x => x.Leader = leader.IsChecked == true ? x.At + new Vec2(-3, -3) : null);
                Editor("Leader", leader);
                Row("", "Enter starts a new line; the note is saved when you click away. Drag the grips to move it or its arrow.");
                break;
            }
            case Tag t:
            {
                var id = t.Id;
                Heading($"Tag  ·  {p.Find(t.ElementId)}");
                Row("Says", Annotator.TagText(p, t).Replace('\n', ' '));
                var shows = new ComboBox { ItemsSource = Enum.GetNames<TagShows>(), SelectedItem = t.Shows.ToString(), FontSize = 11 };
                shows.SelectionChanged += (_, _) =>
                {
                    if (shows.SelectedItem is string v && Enum.Parse<TagShows>(v) is var s && s != t.Shows)
                        Set<Tag>(id, "set tag", x => x.Shows = s);
                };
                Editor("Shows", shows);
                var leader = new CheckBox { IsChecked = t.Leader };
                leader.Click += (_, _) => Set<Tag>(id, "set tag leader", x => x.Leader = leader.IsChecked == true);
                Editor("Leader", leader);
                Row("", "Drag the grip to move the tag. It goes when its element is deleted.");
                break;
            }
        }
    }

    /// <summary>A section from a to b (looking to the left), on the last sections sheet if it fits, else a new one.</summary>
    private void MakeSection(Vec2 a, Vec2 b)
    {
                Sheet? target = null;
                Viewport? vp = null;
                _doc.Edit("section", q =>
                {
                    // on the last sections sheet if it fits there, else on a new one
                    var sh = q.Sheets.Where(x => x.Number.StartsWith("A-3", StringComparison.OrdinalIgnoreCase)).OrderBy(x => x.Number).LastOrDefault();
                    if (sh != null)
                    {
                        vp = SheetLayout.AddSection(_doc, sh, a, b);
                        if (SheetLayout.Issues(_doc, sh).Count > 0) { sh.Viewports.Remove(vp); sh = null; }
                    }
                    if (sh == null)
                    {
                        sh = SheetLayout.AddSheet(q, SheetLayout.NextNumber(q, "A-3"), "Sections");
                        vp = SheetLayout.AddSection(_doc, sh, a, b);
                    }
                    target = sh;
                });
                Log($"section {vp!.Number} on {target!.Number} at {DrawingScale.LabelFor(vp.FeetPerInch)}; its mark is on the plans");
    }
}
