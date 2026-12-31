using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Mep;
using Architecture4D.Core.Model;
using Architecture4D.Core.Units;

namespace Architecture4D.App;

/// <summary>
/// The MEP tab: pipe, duct and cable drawn in plan the way they are built - every turn one a fitting makes, a
/// height you set (change it between clicks for a riser), starting and ending on fixture and device connectors -
/// and devices and equipment placed (receptacles and switches in walls), with the connection and conflict schedules.
/// </summary>
public partial class MainWindow
{
    private static readonly Dictionary<string, MepSystem> RunTools = new()
    {
        ["PIPECW"] = MepSystem.DomesticCold, ["PIPEHW"] = MepSystem.DomesticHot, ["PIPESAN"] = MepSystem.Sanitary, ["PIPEVENT"] = MepSystem.Vent,
        ["PIPEGAS"] = MepSystem.Gas, ["DUCTSA"] = MepSystem.SupplyAir, ["DUCTRA"] = MepSystem.ReturnAir, ["DUCTEA"] = MepSystem.ExhaustAir,
        ["CABLE"] = MepSystem.Power, ["CONDUIT"] = MepSystem.Power,
    };
    private static readonly Dictionary<string, DeviceKind> DeviceTools = new()
    {
        ["RECEPTACLE"] = DeviceKind.Receptacle, ["GFCI"] = DeviceKind.GfciReceptacle, ["SWITCH"] = DeviceKind.Switch, ["SWITCH3"] = DeviceKind.ThreeWaySwitch,
        ["JBOX"] = DeviceKind.JunctionBox, ["PANEL"] = DeviceKind.Panel, ["WATERHEATER"] = DeviceKind.WaterHeater, ["TANKLESS"] = DeviceKind.TanklessWaterHeater,
        ["FURNACE"] = DeviceKind.Furnace, ["AIRHANDLER"] = DeviceKind.AirHandler, ["CONDENSER"] = DeviceKind.Condenser, ["DIFFUSER"] = DeviceKind.SupplyDiffuser,
        ["RETURNGRILLE"] = DeviceKind.ReturnGrille, ["EXHAUSTFAN"] = DeviceKind.ExhaustFan, ["THERMOSTAT"] = DeviceKind.Thermostat,
        ["FLOORDRAIN"] = DeviceKind.FloorDrain, ["CLEANOUT"] = DeviceKind.Cleanout, ["HOSEBIBB"] = DeviceKind.HoseBibb, ["GASMETER"] = DeviceKind.GasMeter,
    };
    private static readonly HashSet<DeviceKind> InWall = new() { DeviceKind.Receptacle, DeviceKind.GfciReceptacle, DeviceKind.Switch, DeviceKind.ThreeWaySwitch, DeviceKind.JunctionBox, DeviceKind.Panel, DeviceKind.Thermostat, DeviceKind.HoseBibb };

    private MepSystem _mepSystem = MepSystem.DomesticCold;
    private string _mepMaterial = "PEX";
    private double _mepSize = 0.75, _mepHeight = 1.0, _mepWidth, _mepDepth;
    private readonly List<Vec3> _mepPath = new();

    private void RunMep(string cmd)
    {
        if (RunTools.TryGetValue(cmd, out var sys))
        {
            _mepSystem = sys;
            _mepMaterial = cmd == "CONDUIT" ? "EMT Conduit" : MepCatalog.DefaultMaterial(sys);
            _mepSize = cmd == "CONDUIT" ? 0.75 : MepCatalog.DefaultSize(sys);
            _mepHeight = sys switch { MepSystem.Sanitary => -1.0, MepSystem.Vent => 4.0, MepSystem.SupplyAir or MepSystem.ReturnAir or MepSystem.ExhaustAir => 8.3, MepSystem.Power => 1.5, _ => 1.0 };
            _mepWidth = _mepDepth = 0;
            _mepPath.Clear();
            StartTool(cmd, $"{sys}: click along the run. Each turn snaps to a {MepCatalog.Material(_mepMaterial).Name} fitting; change Height on the bar between clicks for a riser. Start or end on a fixture or device to connect. Right-click or Enter to finish.", null, rubber: true);
            return;
        }
        if (DeviceTools.TryGetValue(cmd, out var kind))
        {
            StartTool(cmd, InWall.Contains(kind) ? $"Click on a wall to set the {kind} in it at its mounting height." : $"Click to place the {kind}.", null);
            return;
        }
        switch (cmd)
        {
            case "MEPCONNECTIONS": ShowSchedule(Core.Schedules.Schedules.MepConnections(_doc)); break;
            case "MEPCHECK":
            {
                var s = Core.Schedules.Schedules.MepConflicts(_doc);
                Log(s.Totals.FirstOrDefault() ?? "");
                ShowSchedule(s);
                break;
            }
            case "HVACDESIGN":
            {
                var w = new Views.HvacDesignWindow(_doc.Project.Hvac) { Owner = this };
                if (SmokeFolder != null) { w.Show(); w.Close(); Log("design conditions window opened and closed"); break; }  // the smoke run cannot answer a dialog
                if (w.ShowDialog() == true)
                {
                    var r = w.Result;
                    _doc.Edit("design conditions", p => p.Hvac = r);
                    Log($"design conditions: {r.HeatingOutdoor:0}°F winter, {r.CoolingOutdoor:0}°F summer outdoors");
                }
                break;
            }
            case "HVACLOADS":
            {
                var s = Core.Schedules.Schedules.HvacLoads(_doc);
                Log(s.Totals.Skip(1).FirstOrDefault() ?? s.Totals.FirstOrDefault() ?? "");
                ShowSchedule(s);
                break;
            }
            case "APPLYLOADS":
            {
                int n = HvacLoads.Apply(_doc);
                Log(n == 0 ? "no diffusers or equipment to set: place supply diffusers in the rooms and a furnace or air handler" : $"set {n} diffuser{(n == 1 ? "" : "s")} and equipment from the loads (Undo puts them back); MEPSIZE sizes the ducts for the new airflow");
                RefreshAll();
                break;
            }
            case "LOADSHEET":
            {
                Core.Sheets.Sheet? made = null;
                _doc.Edit("loads sheet", p =>
                {
                    made = Core.Sheets.SheetLayout.AddSheet(p, Core.Sheets.SheetLayout.NextNumber(p, "M-6"), "Heating & Cooling Loads");
                    Core.Sheets.SheetLayout.AddSchedule(_doc, made, Core.Sheets.ScheduleKind.HvacLoads);
                });
                Log($"loads on sheet {made?.Number}");
                if (made != null) _sheetId = made.Id;
                RefreshAll();
                break;
            }
            case "MEPSIZE":
            {
                var s = Core.Schedules.Schedules.MepSizing(_doc);
                Log(s.Totals.FirstOrDefault() ?? "");
                ShowSchedule(s);
                break;
            }
            case "RESIZEMEP":
            {
                int n = MepSizing.Apply(_doc);
                Log(n == 0 ? "every run is big enough for what it carries" : $"resized {n} run{(n == 1 ? "" : "s")} to the size each load needs (Undo puts them back)");
                RefreshAll();
                break;
            }
            case "AUTOCIRCUIT":
            {
                if (Electrical.Panels(_doc.Project).Count == 0) Log("no panel yet: circuits are numbered as if on one; place a Panel from the MEP tab");
                int n = Electrical.AutoCircuit(_doc);
                Log(n == 0 ? "every load is already on a circuit" : $"put {n} load{(n == 1 ? "" : "s")} on circuits - PANELSCHEDULE shows them");
                RefreshAll();
                break;
            }
            case "PANELSCHEDULE":
            {
                var panels = Electrical.Schedules(_doc);
                if (panels.Count == 0) { Log("no panel or electrical loads yet"); break; }
                for (int i = 0; i < panels.Count; i++) ShowSchedule(Core.Schedules.Schedules.PanelSchedule(_doc, i));
                Log(string.Join("; ", panels.Select(x => $"{x.Name}: {x.Circuits.Count} circuits, demand {x.ServiceAmps:0} A" + (x.MainAmps > 0 ? $" on {x.MainAmps} A" : ""))));
                break;
            }
            case "PANELSHEET":
            {
                Core.Sheets.Sheet? made = null;
                _doc.Edit("panel schedule sheet", p =>
                {
                    made = Core.Sheets.SheetLayout.AddSheet(p, Core.Sheets.SheetLayout.NextNumber(p, "E-6"), "Panel Schedule");
                    Core.Sheets.SheetLayout.AddSchedule(_doc, made, Core.Sheets.ScheduleKind.PanelSchedule);
                });
                Log($"panel schedule on sheet {made?.Number}");
                if (made != null) _sheetId = made.Id;
                RefreshAll();
                break;
            }
        }
    }

    private bool MepOptions(string tool)
    {
        if (!RunTools.ContainsKey(tool)) return false;
        var subtle = (Brush)FindResource("TextSubtleBrush");
        var units = _doc.Project.Units;
        void L(string t) => OptionsPanel.Children.Add(new TextBlock { Text = t, Foreground = subtle, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0), FontSize = 11 });
        L("System");
        var sys = new ComboBox { ItemsSource = MepCatalog.Systems(MepCatalog.KindOf(_mepSystem)), SelectedItem = _mepSystem, Width = 110, Margin = new Thickness(0, 0, 12, 0), FontSize = 11 };
        sys.SelectionChanged += (_, _) => { if (sys.SelectedItem is MepSystem s) _mepSystem = s; };
        OptionsPanel.Children.Add(sys);
        L("Material");
        var kind = MepCatalog.Material(_mepMaterial).Kind;
        var mats = MepCatalog.Materials.Where(m => m.Kind == kind || (kind == MepKind.Cable && m.Kind == MepKind.Conduit) || (kind == MepKind.Conduit && m.Kind == MepKind.Cable)).Select(m => m.Name).ToList();
        var mat = new ComboBox { ItemsSource = mats, SelectedItem = _mepMaterial, Width = 130, Margin = new Thickness(0, 0, 12, 0), FontSize = 11 };
        var size = new ComboBox { Width = 80, Margin = new Thickness(0, 0, 12, 0), FontSize = 11 };
        void Sizes()
        {
            var m = MepCatalog.Material(_mepMaterial);
            size.ItemsSource = m.Sizes.Select(x => MepCatalog.SizeName(x, m.Kind)).ToList();
            if (!m.Sizes.Contains(_mepSize)) _mepSize = m.Sizes.OrderBy(x => Math.Abs(x - _mepSize)).First();
            size.SelectedIndex = Array.IndexOf(m.Sizes, _mepSize);
        }
        mat.SelectionChanged += (_, _) => { if (mat.SelectedItem is string n) { _mepMaterial = n; Sizes(); } };
        size.SelectionChanged += (_, _) => { var m = MepCatalog.Material(_mepMaterial); if (size.SelectedIndex >= 0) _mepSize = m.Sizes[size.SelectedIndex]; };
        OptionsPanel.Children.Add(mat);
        L("Size");
        Sizes();
        OptionsPanel.Children.Add(size);
        L("Height");
        var h = new TextBox { Width = 70, Text = Length.Format(_mepHeight, units), Margin = new Thickness(0, 0, 12, 0), FontSize = 11, ToolTip = "Centre line above this level's floor (below zero: under the slab). Change it between clicks for a riser." };
        h.LostFocus += (_, _) => { if (Length.TryParse(h.Text, units, out var v)) _mepHeight = v; h.Text = Length.Format(_mepHeight, units); };
        h.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter && Length.TryParse(h.Text, units, out var v)) { _mepHeight = v; Status($"height {Length.Format(v, units)}: the next click rises or drops to it"); e.Handled = true; Plan.Focus(); } };
        OptionsPanel.Children.Add(h);
        if (kind == MepKind.Duct)
        {
            L("Rect W x H (blank: round)");
            var wh = new TextBox { Width = 70, Text = _mepWidth > 0 ? $"{_mepWidth:0}x{_mepDepth:0}" : "", FontSize = 11 };
            wh.LostFocus += (_, _) =>
            {
                var parts = wh.Text.ToLowerInvariant().Split('x');
                if (parts.Length == 2 && double.TryParse(parts[0], out var w) && double.TryParse(parts[1], out var d)) { _mepWidth = w; _mepDepth = d; } else { _mepWidth = _mepDepth = 0; }
            };
            OptionsPanel.Children.Add(wh);
        }
        OptionsBar.Visibility = Visibility.Visible;
        return true;
    }

    /// <summary>A click with an MEP tool.</summary>
    private bool MepClick(Vec2 m)
    {
        if (_tool == null) return false;
        var p = _doc.Project;
        double lvl = p.LevelElevation(CurrentLevel.Id);
        if (RunTools.ContainsKey(_tool))
        {
            var spec = MepCatalog.Material(_mepMaterial);
            // a connector or run end near the click: start or end exactly on it, at its height
            var snap = MepNetwork.Connectors(p).Where(c => c.At.XY.DistanceTo(m) < 1.0 && MepCatalog.KindOf(c.Connector.System) == MepCatalog.KindOf(_mepSystem))
                .OrderBy(c => c.At.XY.DistanceTo(m)).FirstOrDefault();
            if (_mepPath.Count == 0)
            {
                var start = snap != null ? new Vec3(snap.At.X, snap.At.Y, snap.At.Z - lvl) : new Vec3(m.X, m.Y, _mepHeight);
                if (snap != null) { _mepSystem = snap.Connector.System; Status($"from {snap.Element} {snap.Connector.Name}; click on"); }
                _mepPath.Add(start);
                Plan.Picks.Add(start.XY);
                Plan.SnapFrom = start.XY;
                return true;
            }
            var last = _mepPath[^1];
            Vec2? dir = _mepPath.Count >= 2 && _mepPath[^2].XY.DistanceTo(last.XY) > 1e-6 ? (last.XY - _mepPath[^2].XY).Normalized() : null;
            // a change of height first: a riser at the last point
            if (snap == null && Math.Abs(_mepHeight - last.Z) > 1e-6) { last = new Vec3(last.X, last.Y, _mepHeight); _mepPath.Add(last); }
            if (snap != null)
            {
                var target = new Vec3(snap.At.X, snap.At.Y, snap.At.Z - lvl);
                foreach (var q in MepRouting.Reach(spec, last.XY, dir, target.XY)) { _mepPath.Add(new Vec3(q.X, q.Y, last.Z)); Plan.Picks.Add(q); }
                if (Math.Abs(_mepPath[^1].Z - target.Z) > 1e-6) _mepPath.Add(target);
                else _mepPath[^1] = target;
                Status($"to {snap.Element} {snap.Connector.Name}");
                MepFinish();
                return true;
            }
            var next = MepRouting.Next(spec, last.XY, dir, m);
            if (next.DistanceTo(last.XY) < 0.1) return true;
            _mepPath.Add(new Vec3(next.X, next.Y, last.Z));
            Plan.Picks.Add(next);
            Plan.SnapFrom = next;
            return true;
        }
        if (DeviceTools.TryGetValue(_tool, out var kind))
        {
            var dev = new MepDevice { Name = Words(kind.ToString()), Kind = kind, LevelId = CurrentLevel.Id, Location = new Vec3(m.X, m.Y, MepDevice.MountingHeight(kind) + kind switch { DeviceKind.Furnace or DeviceKind.AirHandler or DeviceKind.WaterHeater or DeviceKind.Condenser => 0, _ => 0 }) };
            if (kind is DeviceKind.Furnace or DeviceKind.AirHandler or DeviceKind.WaterHeater or DeviceKind.Condenser or DeviceKind.GasMeter)
                dev.Location = new Vec3(m.X, m.Y, dev.Box.h / 2);
            if (kind == DeviceKind.TanklessWaterHeater) dev.Location = new Vec3(m.X, m.Y, 5);
            if (InWall.Contains(kind))
            {
                var wall = p.Elements.OfType<Wall>().Where(w => w.LevelId == CurrentLevel.Id).Select(w => (w, d: SegDist(w.Start, w.End, m))).Where(x => x.d < 2).OrderBy(x => x.d).FirstOrDefault().w;
                if (wall == null) { Status($"Click on a wall: a {kind} goes in one."); return true; }
                dev.HostId = wall.Id;
            }
            _doc.Edit(dev.Name.ToLowerInvariant(), q => q.Elements.Add(dev));
            Status($"{dev.Name} placed. Click for another, Esc to finish.");
            _model3DStale = true;
            return true;
        }
        return false;

        static double SegDist(Vec2 a, Vec2 b, Vec2 q) { var ab = b - a; double t = Math.Clamp((q - a).Dot(ab) / Math.Max(ab.Dot(ab), 1e-12), 0, 1); return (a + ab * t - q).Length; }
    }

    private static string Words(string s) => string.Concat(s.Select((c, i) => i > 0 && char.IsUpper(c) && char.IsLower(s[i - 1]) ? " " + c : c.ToString()));

    /// <summary>Right-click or Enter: makes the run drawn so far.</summary>
    private bool MepFinish()
    {
        if (_tool == null || !RunTools.ContainsKey(_tool)) return false;
        if (_mepPath.Count < 2) { _mepPath.Clear(); Plan.Picks.Clear(); EndTool(); return true; }
        var run = new MepRun
        {
            Name = $"{MepCatalog.Abbrev(_mepSystem)} {MepCatalog.SizeName(_mepSize, MepCatalog.Material(_mepMaterial).Kind)}", LevelId = CurrentLevel.Id, System = _mepSystem, Material = _mepMaterial, Size = _mepSize,
            DuctWidth = _mepWidth, DuctHeight = _mepDepth, Points = _mepPath.ToList(), Slope = _mepSystem is MepSystem.Sanitary or MepSystem.Storm ? 0.25 : 0,
        };
        // a gravity run falls along its length as drawn
        if (run.Slope > 0)
        {
            double fall = 0;
            for (int i = 1; i < run.Points.Count; i++)
            {
                if (Math.Abs(run.Points[i].Z - run.Points[i - 1].Z) > 1e-6) continue;
                fall += run.Points[i].XY.DistanceTo(run.Points[i - 1].XY) * run.Slope / 12;
                run.Points[i] = new Vec3(run.Points[i].X, run.Points[i].Y, run.Points[i].Z - fall);
            }
        }
        _doc.Edit("run", q => q.Elements.Add(run));
        var g = _doc.Geometry(run);
        var joints = MepNetwork.Joints(_doc).Where(j => j.RunId == run.Id).ToList();
        Log($"{run.Name}: {g.Quantities["Length"]:0.#}', {joints.Count(j => j.Type.Contains("bend") || j.Type.Contains("elbow"))} bends; " + string.Join(", ", joints.Where(j => j.OtherId != null).Select(j => $"{j.Type} to {j.Other}")) + (g.Warnings.Count > 0 ? " — " + string.Join("; ", g.Warnings) : ""));
        _mepPath.Clear();
        Plan.Picks.Clear();
        Plan.SnapFrom = null;
        _model3DStale = true;
        return true;
    }
}
