using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Architecture4D.App.Views;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Landscape;
using Architecture4D.Core.Model;
using Architecture4D.Core.Units;

namespace Architecture4D.App;

/// <summary>
/// The Landscape tab: plants from the library (trees, shrubs, grasses and groundcovers, boulders),
/// rows and hedges, mass planting, lawns, planting beds, paving, gravel and paths, and the planting
/// schedule.
/// </summary>
public partial class MainWindow
{
    private static readonly string[] PlantTools = { "TREE", "SHRUB", "GROUNDCOVER", "PLANT", "BOULDER" };
    private static readonly string[] AreaTools = { "LAWN", "BED", "PAVING", "GRAVEL", "MASSPLANT" };
    private double _rowSpacing = 4, _massSpacing = 3, _pathWidth = 4;
    private double? _plantHeight, _plantSpread;

    /// <summary>The species list for a plant tool, as type choices (Family "plant", Type the species id).</summary>
    private static List<TypeChoice> Species(params PlantForm[] forms) =>
        PlantLibrary.All.Where(s => forms.Length == 0 || forms.Contains(s.Form))
            .Select(s => new TypeChoice($"{PlantLibrary.FormLabel(s.Form)} : {s.Common} ({s.Botanical})", Family: "plant", Type: s.Id)).ToList();

    private static List<TypeChoice> Surfaces(params Surface[] kinds) =>
        kinds.Select(k => new TypeChoice($"{k} — {LandscapeArea.MaterialFor(k)}", Family: "surface", Type: k.ToString())).ToList();

    /// <summary>TREE, SHRUB, GROUNDCOVER, PLANT, BOULDER, PLANTROW, MASSPLANT, LAWN, BED, PAVING, GRAVEL, PATH, PLANTSCHEDULE.</summary>
    private void RunLandscape(string cmd)
    {
        _plantHeight = _plantSpread = null;
        switch (cmd)
        {
            case "TREE": StartTool(cmd, "Click to plant a tree. Pick the species in Properties; keep clicking for more.", Species(PlantForm.ShadeTree, PlantForm.FloweringTree, PlantForm.Conifer, PlantForm.Palm)); break;
            case "SHRUB": StartTool(cmd, "Click to plant a shrub.", Species(PlantForm.Shrub, PlantForm.Hedge, PlantForm.Succulent, PlantForm.Potted)); break;
            case "GROUNDCOVER": StartTool(cmd, "Click to plant a grass, perennial or groundcover.", Species(PlantForm.Grass, PlantForm.Flower, PlantForm.Groundcover)); break;
            case "PLANT": StartTool(cmd, "Click to plant. Pick any species in Properties.", Species()); break;
            case "BOULDER": StartTool(cmd, "Click to set a boulder.", Species(PlantForm.Boulder)); break;
            case "PLANTROW": StartTool(cmd, "Click the two ends of the row; plants go in at the spacing on the bar above.", Species(), rubber: true); break;
            case "MASSPLANT": StartTool(cmd, "Click round the area to fill; right-click or Enter to finish.", Species(PlantForm.Shrub, PlantForm.Grass, PlantForm.Flower, PlantForm.Groundcover, PlantForm.Succulent), rubber: true); Plan.PicksOutline = true; break;
            case "LAWN": StartTool(cmd, "Click round the lawn; right-click or Enter to finish.", Surfaces(Surface.Lawn), rubber: true); Plan.PicksOutline = true; break;
            case "BED": StartTool(cmd, "Click round the planting bed; right-click or Enter to finish.", Surfaces(Surface.PlantingBed, Surface.Soil), rubber: true); Plan.PicksOutline = true; break;
            case "PAVING": StartTool(cmd, "Click round the patio or drive; right-click or Enter to finish.", Surfaces(Surface.Pavers, Surface.Concrete, Surface.Flagstone, Surface.Cobblestone), rubber: true); Plan.PicksOutline = true; break;
            case "GRAVEL": StartTool(cmd, "Click round the gravel area; right-click or Enter to finish.", Surfaces(Surface.Gravel, Surface.DecomposedGranite), rubber: true); Plan.PicksOutline = true; break;
            case "PATH": StartTool(cmd, "Click along the path's centre line; right-click or Enter to finish. Width on the bar above.", Surfaces(Surface.Concrete, Surface.Pavers, Surface.Flagstone, Surface.DecomposedGranite, Surface.Gravel), rubber: true); Plan.PicksOutline = true; break;
            case "PLANTSCHEDULE": ShowSchedule(Core.Schedules.Schedules.Planting(_doc)); break;
            case "RAINBARREL": StartTool(cmd, "Click beside a downspout to set a rain barrel; the downspout turns into it.", Tanks(StorageKind.RainBarrel)); break;
            case "CISTERN": StartTool(cmd, "Click beside a downspout to set a cistern on its gravel pad.", Tanks(StorageKind.Cistern)); break;
            case "RAINGARDEN": StartTool(cmd, "Click round the rain garden; right-click or Enter to finish.", null, rubber: true); Plan.PicksOutline = true; break;
            case "STORMSCHEDULE": ShowSchedule(Core.Schedules.Schedules.Stormwater(_doc)); break;
            case "PLANTMODELS": DownloadPlantModels(); break;
            case "WATER": StartTool(cmd, "Click round the pond, pool or fountain basin; right-click or Enter to finish. Pick the kind in the type box.", Enum.GetValues<WaterKind>().Select(k => new TypeChoice(k.ToString(), Family: "water", Type: k.ToString())).ToList(), rubber: true); Plan.PicksOutline = true; break;
            case "EXPORTUNREAL":
            {
                var dlg = new Microsoft.Win32.SaveFileDialog { Title = "Export for Unreal / Twinmotion: choose a folder name", FileName = _doc.Project.Name + " for Unreal", Filter = "Folder|*." };
                if (dlg.ShowDialog(this) != true) break;
                var folder = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(dlg.FileName)!, System.IO.Path.GetFileNameWithoutExtension(dlg.FileName));
                var r = Core.Export.UnrealExport.Write(_doc, folder);
                Log($"exported for Unreal to {folder}: the GLB, {r.Models} photoscanned models, {r.Plants} plant placements" + (r.Missing.Count > 0 ? $"; not downloaded yet: {string.Join(", ", r.Missing)} (Photoreal Plants)" : ""));
                break;
            }
            case "GUTTERS":
            {
                var roofs = _doc.Project.Elements.OfType<Roof>().Where(r => Plan.Selection.Contains(r.Id)).ToList();
                if (roofs.Count == 0) roofs = _doc.Project.Elements.OfType<Roof>().ToList();
                if (roofs.Count == 0) { Log("no roof to put gutters on"); break; }
                bool on = roofs.Any(r => !r.Gutters);
                var ids = roofs.Select(r => r.Id).ToHashSet();
                _doc.Edit(on ? "gutters" : "no gutters", p => { foreach (var r in p.Elements.OfType<Roof>().Where(r => ids.Contains(r.Id))) r.Gutters = on; });
                var lid = Core.Schedules.Schedules.Stormwater(_doc);
                Log(on ? $"gutters and downspouts on {string.Join(", ", roofs.Select(r => r.Name))}: " + string.Join("; ", lid.Rows.Where(r => r[0].EndsWith("gutters")).Select(r => r[2])) : "gutters removed");
                _model3DStale = true;
                RefreshAll();
                break;
            }
        }
    }

    private static List<TypeChoice> Tanks(StorageKind kind) =>
        LowImpact.Sizes.Where(s => s.Kind == kind).Select(s => new TypeChoice($"{s.Gallons:0} gal — {s.Diameter * 12:0}\" x {s.Height * 12:0}\"", Family: "tank", Type: s.Id)).ToList();

    /// <summary>The options bar for the landscape tools: size of the plant, spacing, path width.</summary>
    private bool LandscapeOptions(string tool)
    {
        if (!PlantTools.Contains(tool) && tool is not ("PLANTROW" or "MASSPLANT" or "PATH")) return false;
        var subtle = (Brush)FindResource("TextSubtleBrush");
        var units = _doc.Project.Units;
        void Box(string label, Func<double?> get, Action<double?> set, string blank)
        {
            OptionsPanel.Children.Add(new TextBlock { Text = label, Foreground = subtle, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0), FontSize = 11 });
            var tb = new TextBox { Width = 70, Text = get() is { } v ? Length.Format(v, units) : "", ToolTip = blank, Margin = new Thickness(0, 0, 12, 0), FontSize = 11 };
            tb.LostFocus += (_, _) =>
            {
                if (tb.Text.Trim().Length == 0) set(null);
                else if (Length.TryParse(tb.Text, units, out var v) && v > 0) set(v);
                tb.Text = get() is { } now ? Length.Format(now, units) : "";
            };
            OptionsPanel.Children.Add(tb);
        }
        if (tool is not "PATH")
        {
            Box("Height", () => _plantHeight, v => _plantHeight = v, "Blank: the species' mature height");
            Box("Spread", () => _plantSpread, v => _plantSpread = v, "Blank: the species' mature spread");
        }
        if (tool == "PLANTROW") Box("Spacing", () => _rowSpacing, v => _rowSpacing = v ?? 4, "On centre");
        if (tool == "MASSPLANT") Box("Spacing", () => _massSpacing, v => _massSpacing = v ?? 3, "About this far apart");
        if (tool == "PATH") Box("Width", () => _pathWidth, v => _pathWidth = v ?? 4, "Path width");
        var info = new TextBlock { Foreground = subtle, VerticalAlignment = VerticalAlignment.Center, FontSize = 11 };
        void Show() => info.Text = Chosen?.Family == "plant" && PlantLibrary.Find(Chosen.Type!) is { } sp
            ? $"{sp.Common}: {Length.Format(sp.Height, units)} × {Length.Format(sp.Spread, units)} mature · {sp.Water} water · {(sp.Model != null ? "photoreal model in renders" : "stand-in in renders")}" : "";
        Show();
        _optionsTypeChanged = (_, _) => Show();
        TypeSelector.SelectionChanged += _optionsTypeChanged;
        OptionsPanel.Children.Add(info);
        OptionsBar.Visibility = Visibility.Visible;
        return true;
    }

    private Plant NewPlant(PlantSpecies sp, Vec2 at, int seed) => new()
    {
        Name = sp.Common, LevelId = CurrentLevel.Id, Species = sp.Id, Location = at,
        Height = _plantHeight ?? sp.Height, Spread = _plantSpread ?? sp.Spread, Seed = seed, Rotation = (seed * 47) % 360,
    };

    private int NextSeed() => _doc.Project.Elements.OfType<Plant>().Count() + 1;

    /// <summary>A click with a landscape tool.</summary>
    private bool LandscapeClick(Vec2 m)
    {
        if (_tool == null) return false;
        var picks = Plan.Picks;
        if (_tool is "RAINBARREL" or "CISTERN")
        {
            var size = LowImpact.Size(Chosen?.Type ?? "") ?? LowImpact.Sizes.First(s => s.Kind == (_tool == "CISTERN" ? StorageKind.Cistern : StorageKind.RainBarrel));
            var tank = new RainwaterTank { Name = _tool == "CISTERN" ? "Cistern" : "Rain Barrel", LevelId = _doc.Project.Levels.OrderBy(l => l.Elevation).First().Id, Location = m, Size = size.Id };
            _doc.Edit(tank.Name.ToLowerInvariant(), p => p.Elements.Add(tank));
            double area = LowImpact.Catchment(_doc, m, size.Diameter / 2 + 3);
            Status(area > 0 ? $"{size.Gallons:0} gal {tank.Name.ToLowerInvariant()}: {area:0} SF of roof drains to it, {LowImpact.Gallons(area, 1):0} gal in a 1\" storm." : $"{tank.Name} set. No downspout reaches it: set it beside one (GUTTERS puts them on a roof).");
            _model3DStale = true;
            return true;
        }
        if (PlantTools.Contains(_tool))
        {
            if (Chosen?.Family != "plant" || PlantLibrary.Find(Chosen.Type!) is not { } sp) return true;
            var plant = NewPlant(sp, m, NextSeed());
            _doc.Edit("plant", p => p.Elements.Add(plant));
            Status($"{sp.Common} planted. Click for another, Esc to finish.");
            return true;
        }
        if (_tool == "PLANTROW")
        {
            if (picks.Count == 0) { picks.Add(m); return true; }
            if (Chosen?.Family != "plant" || PlantLibrary.Find(Chosen.Type!) is not { } sp) return true;
            var pts = PlantLibrary.Row(picks[0], m, _rowSpacing);
            int seed = NextSeed();
            var plants = pts.Select((q, i) => NewPlant(sp, q, seed + i)).ToList();
            _doc.Edit("plant a row", p => p.Elements.AddRange(plants));
            Log($"a row of {plants.Count} {sp.Common} at {Length.Format(_rowSpacing, _doc.Project.Units)} on centre");
            picks.Clear();
            return true;
        }
        if (AreaTools.Contains(_tool) || _tool is "PATH" or "RAINGARDEN" or "WATER")
        {
            if (picks.Count >= 3 && _tool != "PATH" && Plan.ToScreen(m) is var s && (s - Plan.ToScreen(picks[0])).Length < 8) { LandscapeFinish(); return true; }
            picks.Add(m);
            return true;
        }
        return false;
    }

    /// <summary>Right-click or Enter: finishes an outline or a path. True when it did.</summary>
    private bool LandscapeFinish()
    {
        if (_tool == null || !(AreaTools.Contains(_tool) || _tool is "PATH" or "RAINGARDEN" or "WATER")) return false;
        var picks = Plan.Picks.ToList();
        var lvl = CurrentLevel.Id;
        if (_tool == "PATH")
        {
            if (picks.Count < 2) { EndTool(); return true; }
            var surface = Enum.TryParse<Surface>(Chosen?.Type, out var su) ? su : Surface.Concrete;
            var outline = LandscapeArea.PathOutline(picks, _pathWidth);
            var path = new LandscapeArea { Name = "Path", LevelId = lvl, Surface = surface, Boundary = outline, Thickness = LandscapeArea.DefaultThickness(surface) };
            _doc.Edit("path", p => p.Elements.Add(path));
            Log($"{Length.Format(_pathWidth, _doc.Project.Units)} {surface} path");
            Plan.Picks.Clear();
            return true;
        }
        if (picks.Count < 3) { EndTool(); return true; }
        if (_tool == "WATER")
        {
            var wkind = Enum.TryParse<WaterKind>(Chosen?.Type, out var wk) ? wk : WaterKind.Pond;
            var wf = new WaterFeature { Name = wkind.ToString(), LevelId = lvl, Boundary = picks, Kind = wkind, Depth = wkind == WaterKind.Pool ? 5 : wkind == WaterKind.ReflectingPool ? 1 : 2 };
            _doc.Edit("water", p => p.Elements.Add(wf));
            Log($"{wkind}: {Polygon.Area(picks):0} SF, about {_doc.Geometry(wf).Quantities.GetValueOrDefault("Water (gal)"):0} gal");
            Plan.Picks.Clear();
            _model3DStale = true;
            return true;
        }
        if (_tool == "RAINGARDEN")
        {
            var rg = new RainGarden { Name = "Rain Garden", LevelId = lvl, Boundary = picks };
            _doc.Edit("rain garden", p => p.Elements.Add(rg));
            Log($"rain garden: {Polygon.Area(picks):0} SF, holds about {_doc.Geometry(rg).Quantities.GetValueOrDefault("Storage (gal)"):0} gal at 6\" ponding");
            Plan.Picks.Clear();
            return true;
        }
        if (_tool == "MASSPLANT")
        {
            if (Chosen?.Family == "plant" && PlantLibrary.Find(Chosen.Type!) is { } sp)
            {
                int seed = NextSeed();
                var pts = PlantLibrary.Scatter(picks, _massSpacing, seed);
                var plants = pts.Select((q, i) => NewPlant(sp, q, seed + i)).ToList();
                _doc.Edit("mass planting", p => p.Elements.AddRange(plants));
                Log($"{plants.Count} {sp.Common} at about {Length.Format(_massSpacing, _doc.Project.Units)} apart");
            }
            Plan.Picks.Clear();
            return true;
        }
        var kind = Enum.TryParse<Surface>(Chosen?.Type, out var k) ? k : _tool switch { "BED" => Surface.PlantingBed, "PAVING" => Surface.Pavers, "GRAVEL" => Surface.Gravel, _ => Surface.Lawn };
        var area = new LandscapeArea { Name = kind.ToString(), LevelId = lvl, Surface = kind, Boundary = picks, Thickness = LandscapeArea.DefaultThickness(kind), Edging = kind == Surface.PlantingBed };
        _doc.Edit(kind.ToString().ToLowerInvariant(), p => p.Elements.Add(area));
        Log($"{kind}: {Polygon.Area(picks).ToString("0", CultureInfo.CurrentCulture)} SF");
        Plan.Picks.Clear();
        return true;
    }

    /// <summary>A plant's Properties: it in 3D, with its species and sizes.</summary>
    private void ShowPlant(Plant plant)
    {
        if (PlantLibrary.Find(plant.Species) is not { } sp) return;
        var view = new MiniModelView { Height = 200, Fit = 2.2, ToolTip = "Drag to turn it." };
        var g = _doc.Geometry(plant);
        view.Show(g.Meshes.Select(x => (x.Value, _doc.Project.Material(x.Key)?.Color ?? StandardMaterials.All().FirstOrDefault(m => m.Name == x.Key)?.Color ?? "#6E8B4B")));
        PropertiesPanel.Children.Add(view);
        Row("Species", $"{sp.Common} — {sp.Botanical}");
        Row("Form", $"{PlantLibrary.FormLabel(sp.Form)}, {(sp.Evergreen ? "evergreen" : "deciduous")}");
        Row("Water use", sp.Water.ToString());
        Row("In renders", sp.Model != null ? "photoscanned model" : "this stand-in");
        if (sp.Note.Length > 0) Row("Note", sp.Note);
        var species = new ComboBox { ItemsSource = PlantLibrary.All.Select(s => $"{PlantLibrary.FormLabel(s.Form)} : {s.Common}").ToList(), SelectedIndex = PlantLibrary.All.ToList().IndexOf(sp), FontSize = 11 };
        var id = plant.Id;
        species.SelectionChanged += (_, _) =>
        {
            if (species.SelectedIndex < 0) return;
            var to = PlantLibrary.All[species.SelectedIndex];
            _doc.Edit("change species", p => { if (p.Find<Plant>(id) is { } x) { x.Species = to.Id; x.Name = to.Common; x.Height = to.Height; x.Spread = to.Spread; } });
        };
        Editor("Change to", species);
    }

    /// <summary>
    /// PLANTMODELS: downloads the photoscanned model of every species in the project (Poly Haven, CC0). Shrubs,
    /// flowers, groundcovers and rocks then show as the real thing in the 3D view; the dense tree scans are used
    /// in renders and the Unreal export.
    /// </summary>
    private async void DownloadPlantModels()
    {
        var ids = _doc.Project.Elements.OfType<Plant>().Select(x => PlantLibrary.Find(x.Species)?.Model).Where(m => m != null).Distinct().Cast<string>().ToList();
        if (ids.Count == 0) { Log("No plants with photoscanned models in the project yet (each species in the library says whether it has one)."); return; }
        Log($"downloading {ids.Count} photoscanned models from Poly Haven (CC0)…");
        int done = 0;
        foreach (var id in ids)
        {
            try
            {
                var path = await Core.Render.RenderAssets.EnsurePlantModelAsync(id);
                Core.Render.PlantModels.Forget(id);
                double mb = Core.Render.PlantModels.Megabytes(path);
                Log($"  {id}: {mb:0} MB{(mb > Core.Render.PlantModels.MaxViewMegabytes ? " (a dense scan: used in renders, a stand-in in the 3D view)" : "")}");
                done++;
            }
            catch (Exception ex) { Log($"  {id}: could not download ({ex.Message})"); }
        }
        Log($"{done} of {ids.Count} models ready.");
        _model3DStale = true;
        if (ViewTabs.SelectedIndex == 1) Show3D();
    }
}
