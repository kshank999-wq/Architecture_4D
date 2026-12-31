using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Architecture4D.App.Views;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Landscape;
using Architecture4D.Core.Model;
using Architecture4D.Core.Units;
using Microsoft.Win32;

namespace Architecture4D.App;

/// <summary>
/// Landscape ▸ Grading and Landscape ▸ Irrigation: survey points and the existing ground, grading
/// pads, spot elevations and slope arrows, earthwork; sprinkler heads, head-to-head layout, drip,
/// tree bubblers, laterals and mainline, valves, controller and backflow, pipe sizing and the
/// irrigation schedule.
/// </summary>
public partial class MainWindow
{
    private static readonly string[] OutlineTools = { "PAD", "HEADLAYOUT", "DRIPLINE", "LATERAL", "MAINLINE" };
    private static readonly string[] HeadTools = { "SPRAY", "ROTOR", "BUBBLER" };
    private double _gradeElevation = double.NaN, _cutSlope = 2, _fillSlope = 3, _arc = 360, _arcStart, _pipeSize = 1;
    private int _zone = 1;

    private Terrain? CurrentTerrain => _doc.Project.Elements.OfType<Terrain>().FirstOrDefault();
    private double Datum => CurrentTerrain?.Datum ?? 100;
    private Guid GroundLevel => _doc.Project.Levels.OrderBy(l => l.Elevation).First().Id;

    private static List<TypeChoice> HeadChoices(params HeadKind[] kinds)
    {
        var list = new List<TypeChoice>();
        foreach (var k in kinds)
        {
            var radii = k switch
            {
                HeadKind.Spray => new[] { 15.0, 12, 10, 8, 5 },
                HeadKind.RotaryNozzle => new[] { 15.0, 20, 25, 30 },
                HeadKind.Rotor => new[] { 25.0, 30, 35, 45, 55 },
                HeadKind.Bubbler => new[] { 1.0 },
                _ => new[] { 0.5 },
            };
            foreach (var r in radii)
            {
                var spec = IrrigationCatalog.Spec(k);
                string label = k is HeadKind.Bubbler or HeadKind.Emitter
                    ? $"{spec.Name} ({IrrigationCatalog.Gpm(k, r, 360):0.##} gpm)"
                    : $"{spec.Name} {r:0}' ({IrrigationCatalog.Gpm(k, r, 360):0.0} gpm full)";
                list.Add(new TypeChoice(label, Family: "head", Type: $"{k}:{r.ToString(CultureInfo.InvariantCulture)}"));
            }
        }
        return list;
    }

    private (HeadKind kind, double radius)? ChosenHead =>
        Chosen?.Family == "head" && Chosen.Type!.Split(':') is { Length: 2 } parts && Enum.TryParse<HeadKind>(parts[0], out var k)
            ? (k, double.Parse(parts[1], CultureInfo.InvariantCulture)) : null;

    /// <summary>TERRAIN … IRRIGATIONSCHEDULE.</summary>
    private void RunGrading(string cmd)
    {
        if (double.IsNaN(_gradeElevation)) _gradeElevation = Datum;
        switch (cmd)
        {
            case "TERRAIN": StartTool(cmd, "Click survey points at the elevation on the bar above (change it between clicks). Three or more make the ground.", null); break;
            case "TERRAINIMPORT": ImportSurvey(); break;
            case "PAD": StartTool(cmd, "Click round the pad; right-click or Enter to finish. Elevation and slopes on the bar above.", null, rubber: true); Plan.PicksOutline = true; break;
            case "SPOT": StartTool(cmd, "Click to place spot elevations (finished and existing grade).", null); break;
            case "SLOPEARROW": StartTool(cmd, "Click two points; the arrow points downhill with the slope in percent.", null, rubber: true); break;
            case "EARTHWORK": ShowSchedule(Core.Schedules.Schedules.Earthwork(_doc)); break;
            case "SPRAY": StartTool(cmd, "Click to place sprays. Radius from the type, arc and start on the bar above.", HeadChoices(HeadKind.Spray, HeadKind.RotaryNozzle)); break;
            case "ROTOR": StartTool(cmd, "Click to place rotors.", HeadChoices(HeadKind.Rotor)); break;
            case "BUBBLER": StartTool(cmd, "Click to place bubblers or drip emitters.", HeadChoices(HeadKind.Bubbler, HeadKind.Emitter)); break;
            case "HEADLAYOUT": StartTool(cmd, "Click inside a lawn to lay heads out head to head, or click round an area and right-click.", HeadChoices(HeadKind.Spray, HeadKind.RotaryNozzle, HeadKind.Rotor), rubber: true); Plan.PicksOutline = true; break;
            case "TREEBUBBLERS": AddTreeBubblers(); break;
            case "LATERAL": StartTool(cmd, "Click along the lateral from its valve; right-click or Enter to finish.", null, rubber: true); Plan.PicksOutline = true; break;
            case "MAINLINE": StartTool(cmd, "Click along the mainline from the backflow; right-click or Enter to finish.", null, rubber: true); Plan.PicksOutline = true; break;
            case "DRIPLINE": StartTool(cmd, "Click inside a planting bed to fill it with drip rows, or click round an area and right-click.", null, rubber: true); Plan.PicksOutline = true; break;
            case "VALVE": StartTool(cmd, "Click to place zone valves (the zone on the bar above; it counts up).", null); break;
            case "CONTROLLER": StartTool(cmd, "Click where the controller hangs.", null); break;
            case "BACKFLOW": StartTool(cmd, "Click the point of connection: the backflow preventer.", null); break;
            case "SIZEPIPES": SizePipes(); break;
            case "IRRIGATIONSCHEDULE": ShowSchedule(Core.Schedules.Schedules.Irrigation(_doc)); break;
        }
    }

    private bool GradingOptions(string tool)
    {
        bool grading = tool is "TERRAIN" or "PAD";
        bool heads = HeadTools.Contains(tool) || tool == "HEADLAYOUT";
        bool zoned = heads || tool is "LATERAL" or "DRIPLINE" or "VALVE";
        if (!grading && !zoned && tool != "MAINLINE") return false;
        var subtle = (Brush)FindResource("TextSubtleBrush");
        void Box(string label, Func<double> get, Action<double> set, string tip, string fmt = "0.##")
        {
            OptionsPanel.Children.Add(new TextBlock { Text = label, Foreground = subtle, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0), FontSize = 11 });
            var tb = new TextBox { Width = 60, Text = get().ToString(fmt, CultureInfo.CurrentCulture), ToolTip = tip, Margin = new Thickness(0, 0, 12, 0), FontSize = 11 };
            void Commit() { if (double.TryParse(tb.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var v)) set(v); tb.Text = get().ToString(fmt, CultureInfo.CurrentCulture); }
            tb.LostFocus += (_, _) => Commit();
            tb.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) Commit(); };
            OptionsPanel.Children.Add(tb);
        }
        if (grading) Box("Elevation", () => _gradeElevation, v => _gradeElevation = v, $"Survey elevation; level 1's floor is {Datum:0.00}", "0.00");
        if (tool == "PAD")
        {
            Box("Cut slope", () => _cutSlope, v => _cutSlope = Math.Max(0.5, v), "Horizontal to vertical: 2 is a 2:1 slope");
            Box("Fill slope", () => _fillSlope, v => _fillSlope = Math.Max(0.5, v), "Horizontal to vertical: 3 is a 3:1 slope");
        }
        if (zoned) Box("Zone", () => _zone, v => _zone = Math.Max(1, (int)Math.Round(v)), "The valve zone", "0");
        if (HeadTools.Contains(tool) && tool != "BUBBLER")
        {
            Box("Arc°", () => _arc, v => _arc = Math.Clamp(v, 10, 360), "360 full, 180 half, 90 quarter", "0");
            Box("Start°", () => _arcStart, v => _arcStart = v, "Where the arc starts, counter-clockwise from east", "0");
        }
        if (tool is "LATERAL" or "MAINLINE") Box("Size \"", () => _pipeSize, v => _pipeSize = Math.Max(0.5, v), "Nominal size in inches (SIZE PIPES works it out)", "0.##");
        OptionsBar.Visibility = Visibility.Visible;
        return true;
    }

    private Terrain EnsureTerrain(Core.Model.Project p)
    {
        var t = p.Elements.OfType<Terrain>().FirstOrDefault();
        if (t != null) return t;
        t = new Terrain { Name = "Existing ground", LevelId = GroundLevel };
        p.Elements.Add(t);
        return t;
    }

    private bool GradingClick(Vec2 m)
    {
        if (_tool == null) return false;
        var picks = Plan.Picks;
        var lvl = GroundLevel;
        switch (_tool)
        {
            case "TERRAIN":
            {
                double z = _gradeElevation - Datum;
                _doc.Edit("survey point", p => EnsureTerrain(p).Points.Add(new Vec3(m.X, m.Y, z)));
                int n = CurrentTerrain?.Points.Count ?? 0;
                Status(n < 3 ? $"{n} survey point{(n == 1 ? "" : "s")}: the ground appears at three." : $"{n} survey points.");
                return true;
            }
            case "SPOT":
                _doc.Edit("spot elevation", p => p.Elements.Add(new SpotElevation { LevelId = lvl, Location = m }));
                return true;
            case "SLOPEARROW":
                if (picks.Count == 0) { picks.Add(m); return true; }
                var arrow = new SlopeArrow { LevelId = lvl, Start = picks[0], End = m };
                _doc.Edit("slope arrow", p => p.Elements.Add(arrow));
                if (arrow.Slope(_doc.Project) is { } sl) Log($"slope {sl.percent:0.0}%{(sl.percent < 1 ? " — under 1%, water may stand" : "")}");
                picks.Clear();
                return true;
            case "SPRAY" or "ROTOR" or "BUBBLER":
            {
                if (ChosenHead is not { } h) return true;
                var head = new IrrigationHead { LevelId = lvl, Kind = h.kind, Radius = h.radius, Location = m, Zone = _zone, Arc = h.kind is HeadKind.Bubbler or HeadKind.Emitter ? 360 : _arc, ArcStart = _arcStart };
                _doc.Edit("head", p => p.Elements.Add(head));
                Status($"{IrrigationCatalog.Spec(h.kind).Name}, zone {_zone}, {head.Gpm:0.00} gpm");
                return true;
            }
            case "VALVE":
                _doc.Edit("valve", p => p.Elements.Add(new IrrigationEquipment { LevelId = lvl, Kind = EquipmentKind.ZoneValve, Location = m, Zone = _zone }));
                Log($"zone {_zone} valve");
                _zone++;
                ShowToolOptions(_tool);
                return true;
            case "CONTROLLER":
                _doc.Edit("controller", p => p.Elements.Add(new IrrigationEquipment { LevelId = lvl, Kind = EquipmentKind.Controller, Location = m, Stations = Math.Max(4, (int)Math.Ceiling(Math.Max(1, IrrigationDesign.Zones(p).Count) / 4.0) * 4) }));
                EndTool();
                return true;
            case "BACKFLOW":
                _doc.Edit("backflow", p => p.Elements.Add(new IrrigationEquipment { LevelId = lvl, Kind = EquipmentKind.Backflow, Location = m }));
                EndTool();
                return true;
        }
        if (OutlineTools.Contains(_tool))
        {
            if (picks.Count == 0 && _tool is "HEADLAYOUT" or "DRIPLINE")
            {
                bool lawn = _tool == "HEADLAYOUT";
                var area = _doc.Project.Elements.OfType<LandscapeArea>().LastOrDefault(a => (lawn ? a.Surface == Surface.Lawn : a.Surface is Surface.PlantingBed or Surface.Soil) && Core.Editing.AreaSelection.Inside(a.Boundary, m));
                if (area != null) { LayOut(area.Boundary); return true; }
            }
            if (picks.Count >= 3 && _tool is "PAD" or "HEADLAYOUT" or "DRIPLINE" && (Plan.ToScreen(m) - Plan.ToScreen(picks[0])).Length < 8) { GradingFinish(); return true; }
            picks.Add(m);
            return true;
        }
        return false;
    }

    /// <summary>Right-click or Enter for the outline and line tools.</summary>
    private bool GradingFinish()
    {
        if (_tool == null || !OutlineTools.Contains(_tool)) return false;
        var picks = Plan.Picks.ToList();
        var lvl = GroundLevel;
        if (_tool is "LATERAL" or "MAINLINE")
        {
            if (picks.Count < 2) { EndTool(); return true; }
            var kind = _tool == "MAINLINE" ? PipeKind.Mainline : PipeKind.Lateral;
            var pipe = new IrrigationPipe { Name = _tool == "MAINLINE" ? "Mainline" : $"Zone {_zone} lateral", LevelId = lvl, Kind = kind, Path = picks, Size = _pipeSize, Zone = kind == PipeKind.Mainline ? 0 : _zone };
            _doc.Edit(kind.ToString().ToLowerInvariant(), p => p.Elements.Add(pipe));
            Log($"{IrrigationCatalog.SizeLabel(_pipeSize)} {kind.ToString().ToLowerInvariant()}, {pipe.Length:0} LF");
            Plan.Picks.Clear();
            return true;
        }
        if (picks.Count < 3) { EndTool(); return true; }
        if (_tool == "PAD")
        {
            var pad = new GradingPad { Name = $"Pad {_doc.Project.Elements.OfType<GradingPad>().Count() + 1}", LevelId = lvl, Boundary = picks, Elevation = _gradeElevation - Datum, CutSlope = _cutSlope, FillSlope = _fillSlope };
            _doc.Edit("grading pad", p => p.Elements.Add(pad));
            var g = _doc.Geometry(pad);
            Log($"{pad.Name} at {_gradeElevation:0.00}: cut {g.Quantities.GetValueOrDefault("Cut (CY)"):0.0} CY, fill {g.Quantities.GetValueOrDefault("Fill (CY)"):0.0} CY");
            foreach (var w in g.Warnings) Log("  " + w);
        }
        else LayOut(picks);
        Plan.Picks.Clear();
        return true;
    }

    /// <summary>Heads head to head, or drip rows, over an area.</summary>
    private void LayOut(IReadOnlyList<Vec2> area)
    {
        var lvl = GroundLevel;
        if (_tool == "DRIPLINE")
        {
            var rows = IrrigationDesign.DripRows(area);
            var pipes = rows.Select(r => new IrrigationPipe { Name = $"Zone {_zone} drip", LevelId = lvl, Kind = PipeKind.DripLine, Path = r, Zone = _zone, Size = 0.5 }).ToList();
            _doc.Edit("drip rows", p => p.Elements.AddRange(pipes));
            Log($"{pipes.Count} drip rows, {pipes.Sum(x => x.Length):0} LF, {pipes.Sum(x => x.DripGpm):0.0} gpm on zone {_zone}");
            return;
        }
        if (ChosenHead is not { } h) return;
        var spots = IrrigationDesign.HeadToHead(area, h.radius);
        var heads = spots.Select(s => new IrrigationHead { LevelId = lvl, Kind = h.kind, Radius = h.radius, Location = s.at, ArcStart = s.start, Arc = s.arc, Zone = _zone }).ToList();
        _doc.Edit("head layout", p => p.Elements.AddRange(heads));
        double gpm = heads.Sum(x => x.Gpm);
        Log($"{heads.Count} {IrrigationCatalog.Spec(h.kind).Name.ToLowerInvariant()}s head to head at {h.radius:0}', {gpm:0.0} gpm on zone {_zone}");
        var supply = _doc.Project.Elements.OfType<IrrigationEquipment>().FirstOrDefault(e => e.Kind == EquipmentKind.Backflow)?.SupplyGpm ?? 12;
        if (gpm > supply) Log($"  more than the {supply:0.#} gpm supply: split these heads over more zones (select some and change their Zone)");
    }

    private void AddTreeBubblers()
    {
        var trees = _doc.Project.Elements.OfType<Plant>().Where(x => PlantLibrary.Find(x.Species) is { } sp && PlantLibrary.IsTree(sp.Form)).ToList();
        var existing = _doc.Project.Elements.OfType<IrrigationHead>().Where(h => h.Kind == HeadKind.Bubbler).Select(h => h.Location).ToList();
        trees = trees.Where(t => !existing.Any(b => b.DistanceTo(t.Location) < Math.Max(2, t.Spread / 3))).ToList();
        if (trees.Count == 0) { Log("every tree already has bubblers"); return; }
        if (double.IsNaN(_gradeElevation)) _gradeElevation = Datum;
        var lvl = GroundLevel;
        var bubblers = IrrigationDesign.TreeBubblers(trees).Select(q => new IrrigationHead { LevelId = lvl, Kind = HeadKind.Bubbler, Radius = 1, Location = q, Zone = _zone }).ToList();
        _doc.Edit("tree bubblers", p => p.Elements.AddRange(bubblers));
        Log($"{bubblers.Count} bubblers at {trees.Count} trees on zone {_zone}");
    }

    private void SizePipes()
    {
        var sizes = IrrigationDesign.SizePipes(_doc.Project);
        if (sizes.Count == 0) { Log("draw laterals and a mainline first"); return; }
        var zones = IrrigationDesign.Zones(_doc.Project).ToDictionary(z => z.Zone);
        int changed = 0;
        _doc.Edit("size pipes", p =>
        {
            foreach (var pipe in p.Elements.OfType<IrrigationPipe>())
                if (sizes.TryGetValue(pipe.Id, out var s) && Math.Abs(pipe.Size - s.size) > 1e-9) { pipe.Size = s.size; changed++; }
            foreach (var v in p.Elements.OfType<IrrigationEquipment>().Where(e => e.Kind is EquipmentKind.ZoneValve or EquipmentKind.DripValveKit))
                if (zones.TryGetValue(v.Zone, out var z)) v.Size = Math.Max(0.75, Math.Min(2, IrrigationCatalog.SizeFor(z.Gpm)));
        });
        Log($"sized {sizes.Count} pipes ({changed} changed) for no more than 5 ft/s:");
        foreach (var pipe in _doc.Project.Elements.OfType<IrrigationPipe>().Where(x => sizes.ContainsKey(x.Id)))
            Log($"  {pipe.Name}: {sizes[pipe.Id].gpm:0.0} gpm, {IrrigationCatalog.SizeLabel(pipe.Size)}, {IrrigationCatalog.Velocity(sizes[pipe.Id].gpm, pipe.Size):0.0} ft/s");
        foreach (var z in zones.Values.Where(z => z.Warnings.Count > 0)) Log($"  zone {z.Zone} {string.Join("; ", z.Warnings)}");
    }

    private void ImportSurvey()
    {
        var dlg = new OpenFileDialog { Filter = "Survey points (*.csv;*.txt;*.xyz;*.pnezd)|*.csv;*.txt;*.xyz;*.pnezd|All files|*.*", Title = "Import survey points (x, y, elevation or id, x, y, elevation)" };
        if (dlg.ShowDialog(this) != true) return;
        ImportSurveyText(File.ReadAllText(dlg.FileName), Path.GetFileName(dlg.FileName));
    }

    private void ImportSurveyText(string text, string from)
    {
        var pts = Terrain.ParsePoints(text, Datum);
        if (pts.Count == 0) { Log($"no points found in {from}: each line needs x, y, elevation"); return; }
        _doc.Edit("import survey", p => EnsureTerrain(p).Points.AddRange(pts));
        Log($"{pts.Count} survey points from {from}");
        Model3D.ZoomExtents(_doc);
    }

    /// <summary>Properties for grading and irrigation: what the element works out to.</summary>
    private void ShowSiteWork(Element el)
    {
        var units = _doc.Project.Units;
        switch (el)
        {
            case Terrain t:
                if (SiteSurface.For(_doc.Project) is { } s)
                {
                    Row("Ground", $"{t.Format(s.Verts.Min(v => v.Z))} to {t.Format(s.Verts.Max(v => v.Z))}");
                    Row("Earthwork", $"cut {s.CutCY:0.0} CY, fill {s.FillCY:0.0} CY");
                }
                break;
            case GradingPad pad:
                Row("Survey elevation", (pad.Elevation + Datum).ToString("0.00", CultureInfo.CurrentCulture));
                var pg = _doc.Geometry(pad);
                Row("Earthwork", $"cut {pg.Quantities.GetValueOrDefault("Cut (CY)"):0.0} CY, fill {pg.Quantities.GetValueOrDefault("Fill (CY)"):0.0} CY");
                break;
            case IrrigationHead h:
                Row("Flow", $"{h.Gpm:0.00} gpm at {IrrigationCatalog.Spec(h.Kind).Psi:0} psi");
                if (IrrigationDesign.Zones(_doc.Project).FirstOrDefault(z => z.Zone == h.Zone) is { } zr)
                    Row($"Zone {h.Zone}", $"{zr.Heads} heads, {zr.Gpm:0.0} gpm{(zr.Warnings.Count > 0 ? " — " + string.Join("; ", zr.Warnings) : "")}");
                break;
            case IrrigationPipe pipe:
                Row("Length", Length.Format(pipe.Length, units));
                if (IrrigationDesign.SizePipes(_doc.Project).TryGetValue(pipe.Id, out var f))
                    Row("Carries", $"{f.gpm:0.0} gpm: {IrrigationCatalog.Velocity(f.gpm, pipe.Size):0.0} ft/s in {IrrigationCatalog.SizeLabel(pipe.Size)} (SIZE PIPES suggests {IrrigationCatalog.SizeLabel(f.size)})");
                break;
        }
    }
}
