using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Architecture4D.Core.Editing;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;
using Architecture4D.Core.Units;

namespace Architecture4D.App;

/// <summary>
/// Roof details (ROOF-03): a pitch or a gable for one edge, courtyards cut through a roof, and gable
/// dormers on its sloped planes. The roof's own Properties list its edges and dormers for editing.
/// </summary>
public partial class MainWindow
{
    /// <summary>What ROOFEDGE does to the edge clicked: null pitch with gable false resets it.</summary>
    private RoofEdge? _edgeSetting;
    /// <summary>The roof that was selected when the tool started: it is tried first.</summary>
    private Guid? _roofTarget;

    private void StartRoofTool(string cmd, string[] args)
    {
        _roofTarget = Plan.Selection.Count == 1 && _doc.Project.Find(Plan.Selection.First()) is Roof chosen ? chosen.Id : null;
        switch (cmd)
        {
            case "ROOFEDGE":
                _edgeSetting = args.Length > 0 ? ParseEdge(args[0]) : null;
                if (args.Length > 0 && _edgeSetting == null) { Log($"'{args[0]}' is not a pitch, G (gable) or H (back to the roof's pitch)"); return; }
                StartTool(cmd, "Click a roof edge to make it a gable (or back). Type a pitch such as 9 first to give it its own slope, H for the roof's pitch.", null);
                Plan.Snapping = false;
                break;
            case "COURTYARD":
                StartTool(cmd, "Click two opposite corners of the courtyard, inside the roof's wall line.", null, rubber: true, rect: true);
                break;
            case "DORMER":
                StartTool(cmd, "Click a sloped roof plane where the front of the dormer goes. Esc to finish.", null);
                Plan.Snapping = false;
                break;
        }
    }

    private static RoofEdge? ParseEdge(string text)
    {
        if (text.Equals("G", StringComparison.OrdinalIgnoreCase) || text.Equals("GABLE", StringComparison.OrdinalIgnoreCase)) return new RoofEdge { Gable = true };
        if (text.Equals("H", StringComparison.OrdinalIgnoreCase) || text.Equals("HIP", StringComparison.OrdinalIgnoreCase)) return new RoofEdge();
        return double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out var p) && p > 0 && p <= 48 ? new RoofEdge { Pitch = p } : null;
    }

    /// <summary>A value typed while a roof tool runs.</summary>
    private bool RoofValue(string text)
    {
        if (_tool != "ROOFEDGE") return false;
        var e = ParseEdge(text);
        if (e == null) { Status($"'{text}' is not a pitch (rise per 12), G for a gable or H for the roof's pitch."); return true; }
        _edgeSetting = e;
        Status(e.Gable ? "Click the edges to make gables." : e.Pitch is { } p ? $"Click the edges to slope at {p:0.##}/12." : "Click the edges to give back the roof's pitch.");
        return true;
    }

    /// <summary>The roofs to pick from: the one selected when the tool started, those on the current level, then the rest.</summary>
    private IEnumerable<Roof> RoofsHere() =>
        _doc.Project.Elements.OfType<Roof>().OrderBy(r => r.Id == _roofTarget ? 0 : r.LevelId == CurrentLevel.Id ? 1 : 2);

    /// <summary>A left click for a roof tool; false if the active tool is not one.</summary>
    private bool RoofClick(Vec2 m)
    {
        switch (_tool)
        {
            case "ROOFEDGE":
            {
                double tol = Plan.ModelUnits(10);
                (Roof roof, int edge, double d)? best = null;
                foreach (var r in RoofsHere())
                    for (int i = 0; i < r.Footprint.Count; i++)
                    {
                        double d = new Seg2(r.Footprint[i], r.Footprint[(i + 1) % r.Footprint.Count]).DistanceTo(m);
                        if (d < tol && (best == null || d < best.Value.d - 1e-9)) best = (r, i, d);
                    }
                if (best is not { } hit) { Status("Click on the wall line of a roof (its footprint edge)."); return true; }
                var now = hit.roof.EdgeAt(hit.edge);
                var set = _edgeSetting ?? (now.Gable ? new RoofEdge() : new RoofEdge { Gable = true });
                if (hit.roof.Shape is RoofShape.Flat or RoofShape.Shed or RoofShape.Mansard or RoofShape.Gambrel)
                    Status($"A {hit.roof.Shape.ToString().ToLowerInvariant()} roof does not read edge settings; make it a hip or gable roof to see them.");
                var rid = hit.roof.Id; int ei = hit.edge;
                _doc.Edit("roof edge", p => p.Find<Roof>(rid)?.SetEdge(ei, new RoofEdge { Pitch = set.Pitch, Gable = set.Gable }));
                Log($"edge {ei + 1} of {hit.roof.Name}: {(set.Gable ? "gable" : set.Pitch is { } sp ? $"{sp:0.##}/12" : "the roof's pitch")}");
                ReportRoof(rid);
                return true;
            }
            case "COURTYARD" when Plan.Picks.Count == 0:
                Plan.Picks.Add(m);
                Status("Click the opposite corner.");
                return true;
            case "COURTYARD":
            {
                var a = Plan.Picks[0];
                if (Math.Abs(a.X - m.X) < 1 || Math.Abs(a.Y - m.Y) < 1) { Status("Make the courtyard bigger."); return true; }
                var rect = new List<Vec2> { new(Math.Min(a.X, m.X), Math.Min(a.Y, m.Y)), new(Math.Max(a.X, m.X), Math.Min(a.Y, m.Y)), new(Math.Max(a.X, m.X), Math.Max(a.Y, m.Y)), new(Math.Min(a.X, m.X), Math.Max(a.Y, m.Y)) };
                var roof = RoofsHere().FirstOrDefault(r => rect.All(q => Polygon.Contains(r.Footprint, q)));
                if (roof == null) { Status("The courtyard must lie inside a roof's wall line."); Plan.Picks.Clear(); return true; }
                var rid = roof.Id;
                _doc.Edit("courtyard", p => p.Find<Roof>(rid)?.Holes.Add(rect));
                Log($"courtyard {Length.Format(rect[1].X - rect[0].X, _doc.Project.Units)} x {Length.Format(rect[2].Y - rect[1].Y, _doc.Project.Units)} in {roof.Name}");
                ReportRoof(rid);
                EndTool();
                Select(rid);
                return true;
            }
            case "DORMER":
            {
                var roof = RoofsHere().FirstOrDefault(r => r.Shape != RoofShape.Flat && Polygon.Contains(r.Footprint, m));
                if (roof == null) { Status("Click inside the wall line of a sloped roof."); return true; }
                var rid = roof.Id;
                int n = roof.Dormers.Count + 1;
                _doc.Edit("dormer", p => p.Find<Roof>(rid)?.Dormers.Add(new Dormer { At = m }));
                var warn = _doc.Geometry(_doc.Project.Find(rid)!).Warnings.FirstOrDefault(w => w.StartsWith($"dormer {n} ") || w.StartsWith($"dormer {n}:"));
                if (warn != null)
                {
                    _doc.Undo();
                    Status($"No room for a dormer there: {warn.Substring(warn.IndexOf(' ', 7) + 1)}");
                    return true;
                }
                Log($"dormer {n} on {roof.Name}");
                return true;
            }
        }
        return false;
    }

    private void ReportRoof(Guid id)
    {
        if (_doc.Project.Find(id) is not Roof r) return;
        foreach (var w in _doc.Geometry(r).Warnings) Log("  " + w);
    }

    /// <summary>The roof's edges, courtyards and dormers in its Properties.</summary>
    private void ShowRoofDetails(Roof roof)
    {
        var units = _doc.Project.Units;
        var rid = roof.Id;
        void Edit(string action, Action<Roof> change) => _doc.Edit(action, p => { if (p.Find<Roof>(rid) is { } r) change(r); });
        bool usesEdges = roof.Shape is RoofShape.Hip or RoofShape.Gable;

        Heading(usesEdges ? "Edges" : $"Edges (a {roof.Shape.ToString().ToLowerInvariant()} roof does not use them)");
        for (int i = 0; i < roof.Footprint.Count; i++)
        {
            int ei = i;
            var e = roof.EdgeAt(i);
            double len = roof.Footprint[i].DistanceTo(roof.Footprint[(i + 1) % roof.Footprint.Count]);
            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            var pitch = new TextBox { Text = e.Pitch?.ToString("0.##", CultureInfo.CurrentCulture) ?? "", Width = 44, FontSize = 11, ToolTip = "Pitch, rise per 12; blank for the roof's", IsEnabled = !e.Gable };
            void CommitPitch()
            {
                var t = pitch.Text.Trim();
                double? v = null;
                if (t.Length > 0)
                {
                    if (!double.TryParse(t, NumberStyles.Float, CultureInfo.CurrentCulture, out var d) || d <= 0 || d > 48) { pitch.BorderBrush = System.Windows.Media.Brushes.IndianRed; return; }
                    v = d;
                }
                if (v == roof.EdgeAt(ei).Pitch) return;
                Edit("edge pitch", r => r.SetEdge(ei, new RoofEdge { Pitch = v, Gable = r.EdgeAt(ei).Gable }));
            }
            pitch.KeyDown += (_, a) => { if (a.Key == System.Windows.Input.Key.Enter) CommitPitch(); };
            pitch.LostKeyboardFocus += (_, _) => CommitPitch();
            var gable = new CheckBox { Content = "Gable", IsChecked = e.Gable, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, FontSize = 11 };
            gable.Click += (_, _) => Edit("edge gable", r => r.SetEdge(ei, new RoofEdge { Pitch = r.EdgeAt(ei).Pitch, Gable = gable.IsChecked == true }));
            panel.Children.Add(pitch);
            panel.Children.Add(new TextBlock { Text = "/12", FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 0, 0) });
            panel.Children.Add(gable);
            Editor($"{i + 1}  ({Length.Format(len, units)})", panel);
        }

        if (roof.Holes.Count > 0)
        {
            Heading("Courtyards");
            for (int i = 0; i < roof.Holes.Count; i++)
            {
                int hi = i;
                var h = roof.Holes[i];
                var remove = new Button { Content = "Remove", FontSize = 11, Padding = new Thickness(6, 0, 6, 0), HorizontalAlignment = HorizontalAlignment.Left };
                remove.Click += (_, _) => Edit("remove courtyard", r => { if (hi < r.Holes.Count) r.Holes.RemoveAt(hi); });
                Editor($"{i + 1}  ({Polygon.Area(h):0} SF)", remove);
            }
        }

        if (roof.Dormers.Count > 0)
        {
            Heading("Dormers");
            for (int i = 0; i < roof.Dormers.Count; i++)
            {
                int di = i;
                var d = roof.Dormers[i];
                Row($"Dormer {i + 1}", $"{Length.Format(d.At.X, units)}, {Length.Format(d.At.Y, units)}");
                void LengthField(string name, double value, Action<Dormer, double> set, bool isLength = true) =>
                    TextEditor($"  {name}", isLength ? Length.Format(value, units) : value.ToString("0.##", CultureInfo.CurrentCulture), text =>
                    {
                        double v;
                        if (isLength) { if (!Length.TryParse(text, units, out v)) return false; }
                        else if (!double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out v)) return false;
                        if (v <= 0) return false;
                        Edit($"dormer {name.ToLowerInvariant()}", r => { if (di < r.Dormers.Count) set(r.Dormers[di], v); });
                        return true;
                    });
                LengthField("Width", d.Width, (x, v) => x.Width = v);
                LengthField("Wall height", d.WallHeight, (x, v) => x.WallHeight = v);
                LengthField("Pitch", d.Pitch, (x, v) => x.Pitch = v, false);
                LengthField("Overhang", d.Overhang, (x, v) => x.Overhang = v);
                LengthField("Window width", d.WindowWidth, (x, v) => x.WindowWidth = v);
                LengthField("Window height", d.WindowHeight, (x, v) => x.WindowHeight = v);
                var remove = new Button { Content = "Remove dormer", FontSize = 11, Padding = new Thickness(6, 0, 6, 0), HorizontalAlignment = HorizontalAlignment.Left };
                remove.Click += (_, _) => Edit("remove dormer", r => { if (di < r.Dormers.Count) r.Dormers.RemoveAt(di); });
                Editor("", remove);
            }
        }
    }
}
