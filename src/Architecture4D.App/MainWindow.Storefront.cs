using System.Windows;
using System.Windows.Controls;
using Architecture4D.App.Views;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.App;

/// <summary>Storefronts and curtain walls (STOREFRONT): design, place in a wall or on a line, edit.</summary>
public partial class MainWindow
{
    private Storefront? _storefrontDesign;

    /// <summary>STOREFRONT: edits the selected storefront, or designs a new one and places it.</summary>
    private void RunStorefront()
    {
        var selected = Plan.Selection.Count == 1 ? _doc.Project.Find(Plan.Selection.First()) as Storefront : null;
        if (selected != null) { EditStorefront(selected); return; }
        new StorefrontDesignerWindow(this, _doc.Project, null, design =>
        {
            _storefrontDesign = design;
            StartTool("STOREFRONT", "Click on a wall to set the storefront into it (centred where you click), or click two points for a freestanding storefront.", null, rubber: true);
        }).ShowDialog();
    }

    private void EditStorefront(Storefront sf)
    {
        new StorefrontDesignerWindow(this, _doc.Project, sf, design =>
        {
            var id = sf.Id;
            _doc.Edit("edit storefront", p =>
            {
                int i = p.Elements.FindIndex(e => e.Id == id);
                if (i < 0) return;
                var old = (Storefront)p.Elements[i];
                var copy = design.CloneDesign();
                copy.Id = id; copy.LevelId = old.LevelId; copy.HostId = old.HostId; copy.OffsetAlongHost = old.OffsetAlongHost;
                copy.Start = old.Start; copy.End = old.End; copy.Mark = old.Mark;
                p.Elements[i] = copy;
            });
            Log($"storefront {sf.Mark ?? sf.Name} updated");
        }).ShowDialog();
    }

    /// <summary>A click with the storefront tool: on a wall it is set in; otherwise the first of two points of a freestanding one.</summary>
    private bool StorefrontClick(Vec2 m)
    {
        if (_tool != "STOREFRONT" || _storefrontDesign is not { } design) return false;
        var lvl = CurrentLevel;
        var picks = Plan.Picks;
        if (picks.Count == 0)
        {
            var (wall, along) = NearestWall(m, lvl.Id);
            if (wall != null)
            {
                var sf = design.CloneDesign();
                sf.LevelId = lvl.Id; sf.HostId = wall.Id;
                sf.OffsetAlongHost = Math.Clamp(along, sf.Width / 2, Math.Max(sf.Width / 2, wall.Length - sf.Width / 2));
                sf.Mark = NextStorefrontMark();
                _doc.Edit("place storefront", p => p.Elements.Add(sf));
                Log($"storefront {sf.Mark} set into {wall.Name}: {sf.Doors.Count} door(s)");
                EndTool();
                Select(sf.Id);
                return true;
            }
            picks.Add(m);
            return true;
        }
        var free = design.CloneDesign();
        free.LevelId = lvl.Id; free.HostId = null; free.Start = picks[0]; free.End = m;
        free.Mark = NextStorefrontMark();
        _doc.Edit("place storefront", p => p.Elements.Add(free));
        Log($"freestanding storefront {free.Mark}, {Core.Units.Length.Format(free.ActualWidth(_doc.Project), _doc.Project.Units)} long");
        EndTool();
        Select(free.Id);
        return true;
    }

    private string NextStorefrontMark() => $"SF{_doc.Project.Elements.OfType<Storefront>().Count() + 1}";

    /// <summary>In a storefront's Properties: it in 3D (double-click to design it) and the designer button.</summary>
    private void ShowStorefront(Storefront sf)
    {
        var view = new MiniModelView { Height = 220, Fit = 1.9, ToolTip = "Drag to turn it; double-click to open the Storefront Designer." };
        var g = _doc.Geometry(sf);
        view.Show(g.Meshes.Select(x => (x.Value, _doc.Project.Material(x.Key)?.Color ?? StandardMaterials.All().FirstOrDefault(m => m.Name == x.Key)?.Color ?? "#BFBFBF")));
        view.Opened += () => EditStorefront(sf);
        PropertiesPanel.Children.Add(view);
        var b = new Button { Content = "Storefront Designer…", Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(0, 4, 0, 0), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Left };
        b.Click += (_, _) => EditStorefront(sf);
        PropertiesPanel.Children.Add(b);
    }
}
