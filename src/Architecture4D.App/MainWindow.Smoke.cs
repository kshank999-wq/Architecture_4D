using System.Reflection;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Architecture4D.App.Views;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.App;

/// <summary>
/// The run-time smoke test (QA-01): <c>Architecture4D.exe --smoke &lt;folder&gt;</c> opens the sample
/// house in the real window and goes through the views, ribbon tabs, the main commands and the
/// creator windows, saving a screenshot after each step and a report. Any exception, whether thrown
/// by a step or reaching the dispatcher, fails the run; the exit code is the number of failures.
/// CI runs it on Windows so that what only shows up at run time (XAML, resources, layout, startup)
/// is caught without a person at the machine.
/// </summary>
public partial class MainWindow
{
    internal static string? SmokeFolder { get; set; }
    private readonly List<string> _smokeReport = new();
    private int _smokeFailures;
    private int _smokeShot;

    /// <summary>Called by the App when an exception reaches the dispatcher during a smoke run.</summary>
    internal void SmokeUnhandled(Exception e)
    {
        _smokeFailures++;
        _smokeReport.Add($"FAIL unhandled: {e}");
    }

    private void StartSmoke()
    {
        if (SmokeFolder == null) return;
        Directory.CreateDirectory(SmokeFolder);
        Width = 1600; Height = 1000; WindowState = WindowState.Normal;
        Left = 0; Top = 0;
        // a run that hangs (a modal dialog nobody can answer) still finishes and says so
        var watchdog = new DispatcherTimer { Interval = TimeSpan.FromMinutes(4) };
        watchdog.Tick += (_, _) =>
        {
            _smokeFailures++;
            _smokeReport.Add("FAIL the run did not finish in 4 minutes (a modal dialog?)");
            FinishSmoke();
        };
        watchdog.Start();
        Dispatcher.BeginInvoke(async () =>
        {
            try { await RunSmoke(); }
            catch (Exception e) { _smokeFailures++; _smokeReport.Add($"FAIL the run stopped: {e}"); }
            FinishSmoke();
        }, DispatcherPriority.ApplicationIdle);
    }

    private async Task Idle()
    {
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
    }

    private async Task Step(string name, Action action, bool shot = true)
    {
        int logBefore = History.Text.Length;
        try
        {
            action();
            await Idle();
            var said = History.Text[Math.Min(logBefore, History.Text.Length)..].Trim();
            _smokeReport.Add($"ok   {name}" + (said.Length > 0 ? $"\n       {said.Replace("\n", "\n       ")}" : ""));
        }
        catch (Exception e)
        {
            _smokeFailures++;
            _smokeReport.Add($"FAIL {name}: {e}");
        }
        if (shot) Shot(this, name);
    }

    private void Shot(Window w, string name)
    {
        try
        {
            w.UpdateLayout();
            double scale = VisualTreeHelper.GetDpi(w).DpiScaleX;
            var content = (FrameworkElement)w.Content;
            int pw = (int)Math.Ceiling(content.ActualWidth * scale), ph = (int)Math.Ceiling(content.ActualHeight * scale);
            if (pw < 10 || ph < 10) { _smokeReport.Add($"     ({name}: nothing to capture, {pw}x{ph})"); return; }
            var bmp = new RenderTargetBitmap(pw, ph, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            // paint the window background first: the content may be transparent where nothing is drawn
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(w.Background ?? Brushes.White, null, new Rect(0, 0, content.ActualWidth, content.ActualHeight));
                dc.DrawRectangle(new VisualBrush(content), null, new Rect(0, 0, content.ActualWidth, content.ActualHeight));
            }
            bmp.Render(dv);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            var file = Path.Combine(SmokeFolder!, $"{++_smokeShot:00}-{Safe(name)}.png");
            using var fs = File.Create(file);
            enc.Save(fs);
        }
        catch (Exception e)
        {
            _smokeFailures++;
            _smokeReport.Add($"FAIL screenshot {name}: {e.Message}");
        }
    }

    private static string Safe(string s) => new string(s.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');

    /// <summary>Opens a window that is normally modal, without blocking, captures it and closes it.</summary>
    private async Task Dialog(string name, Func<Window> make)
    {
        Window? w = null;
        try
        {
            w = make();
            w.Show();
            await Idle();
            Shot(w, name);
            _smokeReport.Add($"ok   {name}");
        }
        catch (Exception e)
        {
            _smokeFailures++;
            _smokeReport.Add($"FAIL {name}: {e}");
        }
        finally
        {
            try { w?.Close(); } catch (Exception e) { _smokeFailures++; _smokeReport.Add($"FAIL closing {name}: {e.Message}"); }
            await Idle();
        }
    }

    private async Task RunSmoke()
    {
        var none = Array.Empty<string>();
        await Step("startup: sample house in plan", () => { Plan.ZoomExtents(); });

        // the ribbon: every tab draws its icons
        foreach (var tab in Ribbon.Items.OfType<TabItem>().ToList())
            await Step($"ribbon tab {tab.Header?.ToString()?.Replace("_", "")}", () => Ribbon.SelectedItem = tab);
        Ribbon.SelectedIndex = 1;

        // selection: properties, grips and temporary dimensions
        var wall = _doc.Project.Elements.OfType<Wall>().First(w => w.LevelId == _levelId);
        await Step("select a wall", () => { Plan.Selection.Clear(); Plan.Selection.Add(wall.Id); ShowProperties(); Plan.InvalidateVisual(); });
        var door = _doc.Project.Elements.OfType<FamilyInstance>().First(f => f.HostId != null);
        await Step("select a door", () => { Plan.Selection.Clear(); Plan.Selection.Add(door.Id); ShowProperties(); Plan.InvalidateVisual(); });
        var room = _doc.Project.Elements.OfType<Room>().First();
        await Step("select a room", () => { Plan.Selection.Clear(); Plan.Selection.Add(room.Id); ShowProperties(); Plan.InvalidateVisual(); });

        // modify tools start and cancel
        foreach (var cmd in new[] { "MOVE", "COPY", "ROTATE", "MIRROR", "ARRAY" })
            await Step($"{cmd} starts and cancels", () =>
            {
                Plan.Selection.Clear(); Plan.Selection.Add(wall.Id);
                Run(cmd, none);
                if (_tool != cmd) throw new InvalidOperationException($"{cmd} did not start (tool is {_tool ?? "none"})");
                EndTool();
            }, shot: cmd == "MOVE");
        // a real edit through the same path the mouse takes, then undo and redo
        await Step("move a wall 2' and undo", () =>
        {
            var before = _doc.Project.Find<Wall>(wall.Id)!.Start;
            _doc.Edit("move", p => Core.Editing.Modify.Move(p, new[] { wall.Id }, new Core.Geometry.Vec2(2, 0)));
            if (_doc.Project.Find<Wall>(wall.Id)!.Start.DistanceTo(before) < 1.9) throw new InvalidOperationException("the wall did not move");
            Run("UNDO", none);
            if (_doc.Project.Find<Wall>(wall.Id)!.Start.DistanceTo(before) > 1e-9) throw new InvalidOperationException("undo did not put it back");
            Run("REDO", none); Run("UNDO", none);
        });
        foreach (var cmd in new[] { "WALL", "DOOR", "WINDOW", "FLOOR", "ROOF", "ROOM", "ROOMRECT", "GRID", "STAIR", "CASEWORK", "LIGHT", "FURNITURE" })
            await Step($"{cmd} tool starts", () =>
            {
                Select(null);
                Run(cmd, none);
                if (_tool != cmd) throw new InvalidOperationException($"{cmd} did not start");
                EndTool();
            }, shot: cmd == "WALL");

        // views
        await Step("3D view", () => Run("3D", none));
        await Step("3D cut through Level 1, a post selected (orange), X-ray", () =>
        {
            var post = _doc.Project.Elements.OfType<FamilyInstance>().First(f => f.Category == Category.Columns);
            Model3D.Cut(_doc.Project.Levels.OrderBy(l => l.Elevation).First().Id);
            Select(post.Id);
            if (Model3D.CutZ == null) throw new InvalidOperationException("no cut");
        });
        await Step("3D cut through Level 2", () => Model3D.Cut(_doc.Project.Levels.OrderBy(l => l.Elevation).Skip(1).First().Id));
        await Step("3D whole building again", () => { Model3D.Cut(null); Select(null); }, shot: false);
        await Step("3D: the roof selected, with its gutters, downspouts, ridge caps and the rain barrel", () =>
        {
            var roof = _doc.Project.Elements.OfType<Roof>().First(r => r.Name == "Main Roof");
            Select(roof.Id);
            if (!roof.Gutters || roof.PlacedDownspouts.Count == 0) throw new InvalidOperationException("no gutters on the sample roof");
        });
        await Step("New elevations as views of their own, listed in the browser", () =>
        {
            Run("NEWELEVATIONS", none);
            if (_doc.Project.Views.Count == 0 && !_doc.Project.Sheets.SelectMany(x => x.Viewports).Any(v => v.Kind == Core.Sheets.ViewportKind.Elevation)) throw new InvalidOperationException("no elevations");
        });
        {
            var view = _doc.Project.Views.FirstOrDefault() ?? _doc.Project.Sheets.SelectMany(x => x.Viewports).First(v => v.Kind == Core.Sheets.ViewportKind.Elevation);
            await Dialog("view editor", () => new ViewEditorWindow(this, view.Id));
        }
        await Step("MEP: draw a cold water line from the lavatory's stub-out; turns snap to fittings", () =>
        {
            ViewTabs.SelectedIndex = 0;
            _levelId = _doc.Project.Levels.OrderBy(l => l.Elevation).First().Id;
            int before = _doc.Project.Elements.OfType<Core.Mep.MepRun>().Count();
            Run("PIPECW", none);
            MepClick(new Vec2(30, 20));
            MepClick(new Vec2(34, 20.3));   // straightened to a fitting's angle
            MepClick(new Vec2(34, 23));
            MepFinish();
            EndTool();
            var run = _doc.Project.Elements.OfType<Core.Mep.MepRun>().Last();
            if (_doc.Project.Elements.OfType<Core.Mep.MepRun>().Count() != before + 1 || run.Fittings(_doc.Project).Any(f => !f.Standard)) throw new InvalidOperationException("the run was not drawn with standard fittings");
            Run("UNDO", none);
        });
        await Step("MEP in 3D: Level 1 cut, plumbing, wiring and the furnace supply", () =>
        {
            Run("3D", none);
            Model3D.Cut(_doc.Project.Levels.OrderBy(l => l.Elevation).First().Id);
            Model3D.FlyTo(_doc.Project.Elements.OfType<Core.Mep.MepRun>().First(r => r.Name == "Cold Water Main").Id);
        });
        await Step("3D back", () => { Model3D.Cut(null); Run("PLAN", none); }, shot: false);
        {
            var wet = _doc.Project.Elements.OfType<Wall>().First(w => w.Start.Y == 28 && w.End.Y == 28 && _doc.Project.Level(w.LevelId)!.Elevation == 0);
            _doc.Geometry(wet);
            await Dialog("framing view of the wet wall", () => new FramingViewWindow(this, wet.Id));
        }
        await Step("framing cut list", () => Run("CUTLISTFRAMING", none), shot: false);
        await Step("Construction sequence video (short, small) and a two-key walkthrough video", () =>
        {
            var steps = Core.Video.BuildSequence.Construction(_doc.Project);
            var path = Path.Combine(SmokeFolder!, "sequence.avi");
            int n = VideoMaker.BuildVideo(path, _doc, steps, 320, 180, 10, 0.3, null);
            var walk = new List<(Vec3, Vec3)> { (new Vec3(-30, -30, 20), new Vec3(20, 14, 5)), (new Vec3(60, -30, 20), new Vec3(20, 14, 5)) };
            int m = VideoMaker.Write(Path.Combine(SmokeFolder!, "walk.avi"), _doc, walk, 320, 180, 10, null, null);
            if (n < steps.Count || m != 2 || new FileInfo(path).Length < 5000) throw new InvalidOperationException("the videos are empty");
            Log($"sequence: {steps.Count} steps, {n} frames, {new FileInfo(path).Length / 1024} KB");
        }, shot: false);
        await Dialog("video window", () => new WalkthroughWindow(this));
        await Step("A pond drawn in the yard, then the project exported for Unreal", () =>
        {
            ViewTabs.SelectedIndex = 0;
            Run("WATER", none);
            foreach (var q in new[] { new Vec2(46, 4), new Vec2(56, 4), new Vec2(57, 11), new Vec2(47, 12) }) LandscapeClick(q);
            LandscapeFinish();
            EndTool();
            if (!_doc.Project.Elements.OfType<Core.Landscape.WaterFeature>().Any()) throw new InvalidOperationException("no pond");
            var r = Core.Export.UnrealExport.Write(_doc, Path.Combine(SmokeFolder!, "unreal"));
            Log($"Unreal folder: {r.Plants} plants, {r.Models} models, {r.Missing.Count} not downloaded");
            Run("3D", none);
        });
        await Step("back to plan after the pond", () => Run("PLAN", none), shot: false);
        await Step("MEP connections and conflicts", () => { Run("MEPCONNECTIONS", none); Run("MEPCHECK", none); }, shot: false);
        await Step("Heating and cooling loads, design conditions and airflow", () =>
        {
            Run("HVACDESIGN", none); Run("HVACLOADS", none); Run("APPLYLOADS", none); Run("LOADSHEET", none);
            if (!_doc.Project.Sheets.Any(s => s.Viewports.Any(v => v.Schedule == Core.Sheets.ScheduleKind.HvacLoads))) throw new InvalidOperationException("no loads sheet");
        });
        await Step("MEP sizing, circuits and the panel schedule", () =>
        {
            Run("MEPSIZE", none); Run("RESIZEMEP", none); Run("AUTOCIRCUIT", none); Run("PANELSCHEDULE", none);
            if (Core.Mep.Electrical.Loads(_doc.Project).Any(l => l.Circuit.Length == 0)) throw new InvalidOperationException("AUTOCIRCUIT left loads without a circuit");
            Run("PANELSHEET", none);
            if (!_doc.Project.Sheets.Any(s => s.Viewports.Any(v => v.Schedule == Core.Sheets.ScheduleKind.PanelSchedule))) throw new InvalidOperationException("no panel schedule sheet");
        });
        foreach (var w in OwnedWindows.OfType<Window>().ToList()) { Shot(w, "mep " + w.Title); w.Close(); }
        await Step("LID schedule", () => Run("STORMSCHEDULE", none), shot: false);
        foreach (var w in OwnedWindows.OfType<Window>().ToList()) { Shot(w, "lid " + w.Title); w.Close(); }
        await Step("back from the roof", () => Select(null), shot: false);
        await Step("zoom extents in 3D", () => Run("ZOOMEXT", none));
        await Step("back to plan", () => Run("PLAN", none), shot: false);
        await Step("level 2 plan", () =>
        {
            LevelBox.SelectedIndex = Math.Min(1, LevelBox.Items.Count - 1);
            Plan.ZoomExtents();
        });
        LevelBox.SelectedIndex = 0;

        // rooms and roofs from walls
        await Step("ROOMS on level 1", () => Run("ROOMS", none), shot: false);
        await Step("ROOFWALLS", () => Run("ROOFWALLS", new[] { "hip" }), shot: false);
        await Step("3D with the new roof", () => { Run("3D", none); Run("ZOOMEXT", none); });
        var newRoof = _doc.Project.Elements.OfType<Roof>().LastOrDefault();
        if (newRoof != null)
        {
            var rf = newRoof;
            int longest = Enumerable.Range(0, rf.Footprint.Count).OrderByDescending(i => rf.Footprint[i].DistanceTo(rf.Footprint[(i + 1) % rf.Footprint.Count])).First();
            int shortest = Enumerable.Range(0, rf.Footprint.Count).OrderBy(i => rf.Footprint[i].DistanceTo(rf.Footprint[(i + 1) % rf.Footprint.Count])).First();
            Vec2 Mid(int i) => (rf.Footprint[i] + rf.Footprint[(i + 1) % rf.Footprint.Count]) / 2;
            await Step("ROOFEDGE makes a gable", () =>
            {
                Select(rf.Id);
                Run("ROOFEDGE", none);
                OnPlanClick(Mid(shortest), MouseButton.Left, ModifierKeys.None);
                if (!((Roof)_doc.Project.Find(rf.Id)!).EdgeAt(shortest).Gable) throw new InvalidOperationException("the edge did not become a gable");
                EndTool();
            }, shot: false);
            await Step("COURTYARD in the middle", () =>
            {
                var c = Polygon.Centroid(rf.Footprint);
                Select(rf.Id);
                Run("COURTYARD", none);
                OnPlanClick(c - new Vec2(2.5, 2.5), MouseButton.Left, ModifierKeys.None);
                OnPlanClick(c + new Vec2(2.5, 2.5), MouseButton.Left, ModifierKeys.None);
                if (((Roof)_doc.Project.Find(rf.Id)!).Holes.Count != 1) throw new InvalidOperationException("no courtyard was cut");
                Run("3D", none); Run("ZOOMEXT", none);
            });
            await Step("undo the courtyard", () => { Run("UNDO", none); Run("PLAN", none); }, shot: false);
            await Step("DORMER on the long side", () =>
            {
                _doc.Edit("steeper roof", p => p.Find<Roof>(rf.Id)!.Pitch = 12);
                var inward = Core.Editing.Modify.Outward(rf.Footprint, longest) * -1;
                Select(rf.Id);
                Run("DORMER", none);
                OnPlanClick(Mid(longest) + inward * 3, MouseButton.Left, ModifierKeys.None);
                EndTool();
                if (((Roof)_doc.Project.Find(rf.Id)!).Dormers.Count != 1) throw new InvalidOperationException("no dormer was added");
            }, shot: false);
            await Step("roof properties", () => { Run("PLAN", none); Select(rf.Id); });
            await Step("3D with a gable and a dormer", () => { Select(null); Run("3D", none); Run("ZOOMEXT", none); });
        }
        await Step("undo the roof", () =>
        {
            for (int i = 0; i < 8 && newRoof != null && _doc.Project.Find(newRoof.Id) != null; i++) Run("UNDO", none);
            Run("PLAN", none);
        }, shot: false);

        // annotation: dimensions, notes and tags, drawn in plan and then on the sheets
        {
            var p = _doc.Project;
            var horiz = p.Elements.OfType<Wall>().Where(w => w.LevelId == _levelId && Math.Abs(w.Start.Y - w.End.Y) < 1e-6 && w.Length > 10).OrderBy(w => w.Start.Y).ToList();
            var (south, north) = (horiz.First(), horiz.Last());
            Core.Geometry.Vec2 Mid(Wall w, int face) { var l = Core.Annotation.Annotator.WallLines(p, w); var s = face < 0 ? l.exterior : face > 0 ? l.interior : l.center; return (s.A + s.B) / 2; }
            void Click(Core.Geometry.Vec2 m, MouseButton b = MouseButton.Left) => OnPlanClick(m, b, ModifierKeys.None);
            int dims = p.Annotations.Dimensions.Count;
            await Step("DIM between two walls", () =>
            {
                Run("DIM", none);
                Click(Mid(south, -1)); Click(Mid(north, -1));
                Click(default, MouseButton.Right); // on to placing the line
                if (!_dimPlacing) throw new InvalidOperationException("right-click did not go on to placing the line");
                _cursor = Mid(south, 0) + new Core.Geometry.Vec2(Math.Max(south.Start.X, south.End.X) - Mid(south, 0).X + 6, 0);
                UpdateGhost();
                Plan.InvalidateVisual();
            });
            await Step("place the dimension", () =>
            {
                Click(_cursor);
                if (_doc.Project.Annotations.Dimensions.Count != dims + 1) throw new InvalidOperationException("no dimension was added");
                var v = Core.Annotation.Annotator.Values(_doc.Project, _doc.Project.Annotations.Dimensions.Last()).Single();
                if (v < 5) throw new InvalidOperationException($"the dimension measured {v}'");
                EndTool();
            });
            var hosted = p.Elements.OfType<FamilyInstance>().Where(f => f.HostId == south.Id).ToList();
            await Step("a chain along the south wall", () =>
            {
                Run("DIM", none);
                var ends = new[] { south.Start, south.End }.OrderBy(q => q.X).ToList();
                Click(ends[0]);
                foreach (var h in hosted) Click(Core.Annotation.Annotator.InstancePoint(_doc.Project, h));
                Click(ends[1]);
                DimPlace();
                Click(new Core.Geometry.Vec2(ends[0].X, ends[0].Y - 5));
                if (_doc.Project.Annotations.Dimensions.Last().Refs.Count != hosted.Count + 2) throw new InvalidOperationException("the chain lost points");
                EndTool();
            });
            await Step("TEXT note", () =>
            {
                Run("TEXT", new[] { "VERIFY", "IN", "FIELD" });
                Click(Mid(north, 1) + new Core.Geometry.Vec2(-4, -3));
                if (_doc.Project.Annotations.Notes.LastOrDefault()?.Text != "VERIFY IN FIELD") throw new InvalidOperationException("no note");
            });
            await Step("LEADER note", () =>
            {
                Run("LEADER", none);
                Click(Mid(north, 1));
                Click(Mid(north, 1) + new Core.Geometry.Vec2(5, -5));
                if (_doc.Project.Annotations.Notes.Last().Leader == null) throw new InvalidOperationException("the note has no leader");
            });
            await Step("TAG a door", () =>
            {
                var d0 = hosted.FirstOrDefault(h => h.Category == Category.Doors) ?? hosted.First();
                Run("TAG", none);
                // the tag tool picks with the mouse; aim at the middle of the door's swing
                var g = _doc.Geometry(d0);
                var c = g.Plan.FirstOrDefault(x => x.Style == PlanStyle.Swing) ?? g.Plan.First();
                Click(c.Points[c.Points.Count / 2]);
                if (_tagElement == null) throw new InvalidOperationException("the tag tool did not pick the door");
                Click(Core.Annotation.Annotator.InstancePoint(_doc.Project, d0) + new Core.Geometry.Vec2(2, 4));
                if (_doc.Project.Annotations.Tags.Count == 0) throw new InvalidOperationException("no tag");
                EndTool();
            });
            await Step("select a dimension", () => Select(_doc.Project.Annotations.Dimensions.First().Id));
            await Step("delete a note and undo", () =>
            {
                var n = _doc.Project.Annotations.Notes.Count;
                Select(_doc.Project.Annotations.Notes.First().Id);
                Run("DELETE", none);
                if (_doc.Project.Annotations.Notes.Count != n - 1) throw new InvalidOperationException("the note was not deleted");
                Run("UNDO", none);
                Select(null);
            }, shot: false);
        }

        // sheets
        await Step("empty sheet tab", () => ViewTabs.SelectedItem = SheetTab);
        await Step("SHEETSET", () => Run("SHEETSET", none));
        await Step("sheet properties", () =>
        {
            var sh = CurrentSheet ?? throw new InvalidOperationException("no sheet open after SHEETSET");
            if (sh.Viewports.Count == 0) throw new InvalidOperationException("the sheet has no views");
            SheetPane.Focus();
            ShowProperties();
        });
        await Step("NORTHARROW: compass rose with the company name", () =>
        {
            Run("NORTHARROW", new[] { "CompassRose", "Acme", "Engineering" });
            if (Core.Preferences.OfficePreferences.Current.Style != Core.Sheets.NorthArrowStyle.CompassRose) throw new InvalidOperationException("the style was not taken");
            OpenSheet(_doc.Project.Sheets.First(s => s.Number == "A-101").Id);
        });
        // ceilings with joists, the structure above, stairs to drafting standards, and the layer selector
        await Step("Framing plan: ceiling joists, the floor joists and beams above, UP stair, through the Layers drop-down", () =>
        {
            ViewTabs.SelectedIndex = 0;
            var l1 = _doc.Project.Levels.OrderBy(l => l.Elevation).First();
            _levelId = l1.Id;
            _doc.Edit("smoke ceiling", p => p.Elements.Add(new Ceiling { Name = "Smoke ceiling", LevelId = l1.Id, Boundary = new() { new(0, 0), new(16, 0), new(16, 14), new(0, 14) }, JoistSize = "2x6", Height = 8.5 }));
            Run("LAYERS", new[] { "OFF", "ALL" });
            Run("LAYERS", new[] { "ON", "A-WALL", "A-CLNG", "A-CLNG-FRAM", "S-FRAM-ABV", "S-BEAM", "A-FLOR-STRS", "A-ANNO-NOTE" });
            if (_doc.Project.LayerShown("A-FURN") || !_doc.Project.LayerShown(DrawingLayers.StructureAbove)) throw new InvalidOperationException("the layers did not change");
            RefreshAll();
            if (_layersButton != null) _layersButton.IsChecked = true;
        });
        var sheetBefore = _sheetId;
        await Step("Details: a wall's section and the standard eave detail onto the detail sheet, exported as DXF and a picture", () =>
        {
            var wall = _doc.Project.Elements.OfType<Wall>().First();
            Select(wall.Id);
            Run("WALLDETAIL", Array.Empty<string>());
            var eave = Core.Details.StandardDetails.Eave();
            _doc.Edit("eave", _ => Core.Sheets.SheetLayout.AddToProject(_doc, eave));
            var sheet = _doc.Project.Sheets.First(s => s.Number.StartsWith("A-5"));
            if (sheet.Viewports.Count(v => v.Kind == Core.Sheets.ViewportKind.Detail) < 2) throw new InvalidOperationException("the details are not on the detail sheet");
            Run("EXPORTDETAIL", new[] { Path.Combine(SmokeFolder!, "wall-section.dxf") });
            Run("EXPORTDETAIL", new[] { Path.Combine(SmokeFolder!, "wall-section.png") });
            if (!File.ReadAllText(Path.Combine(SmokeFolder!, "wall-section.dxf")).Contains("A-DETL-NOTE") || new FileInfo(Path.Combine(SmokeFolder!, "wall-section.png")).Length < 2000) throw new InvalidOperationException("the exports are empty");
            _sheetId = sheet.Id;
            ViewTabs.SelectedIndex = 2;
            RefreshAll();
        });
        await Dialog("details library", () => { ViewTabs.SelectedIndex = 0; return new DetailsWindow(this, () => _doc.Project, _ => { }, _ => { }, _ => { }, _ => { }, (_, _) => { }); });
        await Step("Bid schedule window and sheet", () =>
        {
            Run("BIDSCHEDULE", Array.Empty<string>());
            Run("BIDSHEET", Array.Empty<string>());
            if (!_doc.Project.Sheets.Any(s => s.Viewports.Any(v => v.Schedule == Core.Sheets.ScheduleKind.Bid))) throw new InvalidOperationException("no bid schedule sheet");
        });
        foreach (var w in OwnedWindows.OfType<Window>().ToList()) { Shot(w, "bid " + w.Title); w.Close(); }
        _sheetId = sheetBefore;
        await Step("Layers back to a floor plan", () =>
        {
            if (_layersButton != null) _layersButton.IsChecked = false;
            Run("LAYERS", new[] { "ON", "ALL" });
            Run("LAYERS", new[] { "OFF", "A-CLNG-FRAM", "S-FRAM-ABV" });
            Run("UNDO", Array.Empty<string>()); Run("REDO", Array.Empty<string>());
            if (!_doc.Project.LayerShown("A-FURN")) throw new InvalidOperationException("the layers are not back on");
        });

        // Civil Survey 4D's sheet system: designer, fields, revisions, template, scale bar, plotting
        await Dialog("sheet designer (A-PLAN)", () => { Core.Sheets.Shared.SheetStore.Use(_doc.Project); return new SheetDesignerWindow(Core.Sheets.Shared.SheetTemplates.For("A-PLAN")); });
        await Dialog("sheet fields", () => { Core.Sheets.Shared.SheetStore.Use(_doc.Project); return new ProjectDataDialog(CurrentSheet); });
        await Step("Title block: Civil's template and back, fields, a revision, a scale bar, a plotted picture", () =>
        {
            var sh = CurrentSheet ?? throw new InvalidOperationException("no sheet open");
            Run("SHEETTEMPLATE", new[] { "C-PLAN" });
            if (CurrentSheet!.TemplateId != "C-PLAN" || CurrentSheet.Size != "ANSI D (22 x 34)") throw new InvalidOperationException($"template {CurrentSheet.TemplateId} on {CurrentSheet.Size}");
            Run("SHEETTEMPLATE", new[] { "A-PLAN" });
            EditSheetData("smoke fields", () =>
            {
                Core.Sheets.Shared.ProjectData.Set("CLIENT", "Smoke Client");
                Core.Sheets.Shared.Revisions.All.Add(new Core.Sheets.Shared.RevisionRecord { Id = "1", Date = "2026-12-28", Description = "Issued for review", By = "A4D" });
                return true;
            });
            Run("SCALEBAR", none);
            if (CurrentSheet!.ScaleBar == null) throw new InvalidOperationException("no scale bar");
            var drawing = Core.Sheets.SheetRenderer.Render(_doc, CurrentSheet);
            if (!drawing.Texts.Any(t => t.Text == "Smoke Client") || !drawing.Texts.Any(t => t.Text == "Issued for review")) throw new InvalidOperationException("the title block does not read the fields or the revision");
            string png = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "a4d-smoke-plot.png");
            SavePicture(drawing, png, 60);
            if (new System.IO.FileInfo(png).Length < 2000) throw new InvalidOperationException("the plotted picture is empty");
            Ribbon.SelectedItem = Ribbon.Items.OfType<TabItem>().First(t => (t.Header as string) == "_View");
            RefreshAll();
        });
        await Dialog("revisions", () => { Core.Sheets.Shared.SheetStore.Use(_doc.Project); return new RevisionsWindow(this, _doc.Project.Sheets.Select(x => x.Number).ToList()); });
        // The North Arrow window itself, with its preview: the compass rose, then the modern band, each with the name.
        await Dialog("north arrow window - compass rose with the company name", () => new Views.NorthArrowWindow(this));
        Run("NORTHARROW", new[] { "Modern", "Acme", "Engineering" });
        await Dialog("north arrow window - modern band", () => new Views.NorthArrowWindow(this));
        await Step("schedule sheet", () =>
        {
            var sch = _doc.Project.Sheets.FirstOrDefault(s => s.Number == "A-601") ?? throw new InvalidOperationException("no A-601");
            OpenSheet(sch.Id);
        });
        await Step("elevation sheet", () =>
        {
            var el = _doc.Project.Sheets.FirstOrDefault(s => s.Number == "A-201") ?? throw new InvalidOperationException("SHEETSET made no A-201");
            if (el.Viewports.Count(v => v.Kind == Core.Sheets.ViewportKind.Elevation) != 4) throw new InvalidOperationException("A-201 does not have four elevations");
            OpenSheet(el.Id);
        });
        await Step("select an elevation", () =>
        {
            SheetPane.SelectedViewport = CurrentSheet!.Viewports[0].Id;
            SheetPane.InvalidateVisual();
            ShowProperties();
        });
        await Step("SECTION through the house", () =>
        {
            Run("PLAN", none);
            Run("SECTION", none);
            var walls = _doc.Project.Elements.OfType<Wall>().Where(w => w.LevelId == _levelId).ToList();
            double x0 = walls.Min(w => Math.Min(w.Start.X, w.End.X)) - 3, x1 = walls.Max(w => Math.Max(w.Start.X, w.End.X)) + 3;
            double ym = (walls.Min(w => Math.Min(w.Start.Y, w.End.Y)) + walls.Max(w => Math.Max(w.Start.Y, w.End.Y))) / 2;
            OnPlanClick(new Core.Geometry.Vec2(x0, ym), MouseButton.Left, ModifierKeys.None);
            OnPlanClick(new Core.Geometry.Vec2(x1, ym), MouseButton.Left, ModifierKeys.None);
            if (!_doc.Project.Sheets.Any(s => s.Viewports.Any(v => v.Kind == Core.Sheets.ViewportKind.Section))) throw new InvalidOperationException("no section was made");
            Plan.ZoomExtents();
        });
        await Step("the section sheet", () => OpenSheet(_doc.Project.Sheets.First(s => s.Viewports.Any(v => v.Kind == Core.Sheets.ViewportKind.Section)).Id));
        await Step("section properties", () =>
        {
            SheetPane.SelectedViewport = CurrentSheet!.Viewports.First(v => v.Kind == Core.Sheets.ViewportKind.Section).Id;
            ShowProperties();
        }, shot: false);
        await Step("PLACEVIEW on a new sheet", () => { Run("SHEET", new[] { "A-401" }); Run("PLACEVIEW", none); });
        var pdf = Path.Combine(SmokeFolder!, "sheets.pdf");
        await Step("print the sheets to PDF", () =>
        {
            var sheets = _doc.Project.Sheets.OrderBy(s => s.Number).ToList();
            File.WriteAllBytes(pdf, Core.Sheets.PdfWriter.Write(sheets.Select(s => Core.Sheets.SheetRenderer.Render(_doc, s)), _doc.Project.Name));
        }, shot: false);
        await Step("back to plan", () => Run("PLAN", none), shot: false);

        // the windows that are normally modal
        await Dialog("door and window creator", () => DoorWindowCreatorWindow.New(this, _doc));
        await Dialog("furniture creator", () => new FurnitureCreatorWindow(this, _doc));
        await Dialog("render window", () => new RenderWindow(this, _doc));
        await Step("SHOWFRAMING on level 1", () =>
        {
            Select(null);
            Run("PLAN", none);
            Run("SHOWFRAMING", none);
            if (!_doc.Project.Elements.OfType<Wall>().Any(w => w.ShowFraming)) throw new InvalidOperationException("no wall shows its framing");
        });
        await Step("hide the framing", () => { Run("SHOWFRAMING", none); Run("PLAN", none); }, shot: false);

        // help: every command has a topic, and the help, feedback, update and what's-new windows open
        await Step("every command has a help topic", () =>
        {
            var missing = Commands.Where(c => Core.Help.HelpCatalog.ForCommand(c) == null).ToList();
            if (missing.Count > 0) throw new InvalidOperationException("no help topic for " + string.Join(", ", missing));
            var empty = Core.Help.HelpCatalog.Topics.Where(t => string.IsNullOrWhiteSpace(t.Summary)).Select(t => t.Id).ToList();
            if (empty.Count > 0) throw new InvalidOperationException("help topics with no text: " + string.Join(", ", empty));
        }, shot: false);
        await Dialog("help (wall builder topic)", () => new HelpWindow(this, _ => { }, "WALLBUILDER"));
        await Dialog("help (start page)", () => new HelpWindow(this, _ => { }));
        await Dialog("suggest a feature", () => new FeedbackWindow(this, Core.Licensing.FeedbackKind.Suggestion));
        await Dialog("updates and licence", () => new Updates.UpdateWindow(this, checkNow: false));
        await Step("help tab", () => { Ribbon.SelectedIndex = Ribbon.Items.Count - 1; });
        await Step("what's new", () =>
        {
            Run("WHATSNEW", none);
            var w = OwnedWindows.OfType<Window>().Last();
            var current = Assembly.GetExecutingAssembly().GetName().Version!;
            if (w.Content is not TextBox tb || !tb.Text.Contains($"Version {current.Major}.{current.Minor}.{current.Build}") || !tb.Text.Contains("Version 1.0.1"))
                throw new InvalidOperationException("the release notes are not in the program (this version's and every earlier one)");
            Shot(w, "what's new");
            w.Close();
        }, shot: false);

        // the wall builder: a new type, the section, a wall built with it and its layers switched off in 3D
        await Dialog("wall builder (new wall)", () => new WallBuilderWindow(this, _doc, null, (_, _) => { }));
        await Dialog("wall builder (raised floor, siding)", () => new WallBuilderWindow(this, _doc, WallBuilder.Presets[1].make().Build(), (_, _) => { }));
        await Dialog("wall builder (steel stud, stucco)", () => new WallBuilderWindow(this, _doc, WallBuilder.Presets[5].make().Build(), (_, _) => { }));
        Guid builtWall = Guid.Empty;
        string builtType = "";
        await Step("a built wall type on an exterior wall: profile and layer switches in Properties", () =>
        {
            Run("PLAN", none);
            var spec = WallBuilder.Presets[0].make();
            builtType = spec.Name;
            _doc.Edit("new wall type", p => WallBuilder.SaveTo(p, spec));
            var lv1 = _doc.Project.Levels.OrderBy(l => l.Elevation).First().Id;
            // the south wall, which the 3D view's default camera faces
            var w = _doc.Project.Elements.OfType<Wall>().Where(x => x.LevelId == lv1 && x.Assembly.StartsWith("Exterior")).OrderBy(x => x.ExteriorNormal.Y).First();
            builtWall = w.Id;
            _doc.Edit("apply wall type", p => { var x = p.Find<Wall>(w.Id)!; x.Assembly = builtType; x.HiddenLayers.Clear(); });
            Select(w.Id);
            if (!PropertiesPanel.Children.OfType<MiniModelView>().Any()) throw new InvalidOperationException("no 3D wall in Properties");
            if (PropertiesPanel.Children.OfType<CheckBox>().Count() < 8) throw new InvalidOperationException("no layer check boxes in Properties");
        });
        await Dialog("layer colours (wall builder preferences)", () => new LayerColorsWindow(this, () => { }));
        await Step("a door: its 3D view in Properties", () =>
        {
            Run("PLAN", none);
            var door = _doc.Project.Elements.OfType<FamilyInstance>().First(f => _doc.Project.Library.Find(f.Family)?.Category == Category.Doors);
            Select(door.Id);
            if (!PropertiesPanel.Children.OfType<MiniModelView>().Any()) throw new InvalidOperationException("no 3D door in Properties");
        });
        await Dialog("storefront designer (new)", () => new StorefrontDesignerWindow(this, _doc.Project, null, _ => { }));
        await Dialog("storefront designer (pair door, transom)", () =>
        {
            var design = new Storefront { Width = 24, Height = 11, Horizontals = { 9 } };
            design.AddDoor(12, 6, true, 24);
            design.Doors[0].Pair = true;
            return new StorefrontDesignerWindow(this, _doc.Project, design, _ => { });
        });
        await Step("a storefront set into the south wall, with a door; its 3D in Properties", () =>
        {
            Run("PLAN", none);
            var lv1 = _doc.Project.Levels.OrderBy(l => l.Elevation).First();
            var south = _doc.Project.Elements.OfType<Wall>().Where(x => x.LevelId == lv1.Id && x.Assembly.StartsWith("Exterior")).OrderBy(x => x.ExteriorNormal.Y).First();
            var sf = new Storefront { LevelId = lv1.Id, HostId = south.Id, OffsetAlongHost = south.Length / 2, Width = Math.Min(14, south.Length - 2), Height = 8, Mark = "SF1" };
            sf.AddDoor(sf.Width / 2, 3, false, sf.Width);
            _doc.Edit("place storefront", p => p.Elements.Add(sf));
            Select(sf.Id);
            if (!PropertiesPanel.Children.OfType<MiniModelView>().Any()) throw new InvalidOperationException("no 3D storefront in Properties");
            if (_doc.Geometry(sf).Quantities.GetValueOrDefault("Doors") != 1) throw new InvalidOperationException("the storefront lost its door");
        });
        await Step("the storefront in 3D", () => { Run("3D", none); Model3D.ZoomExtents(_doc); });
        await Step("back to plan after the storefront", () => Run("PLAN", none), shot: false);
        await Step("Landscape: a lawn, a planting bed, a path; trees, a hedge row, a mass planting", () =>
        {
            Run("PLAN", none);
            void Pick(string species) { TypeSelector.SelectedItem = TypeSelector.Items.OfType<TypeChoice>().First(c => c.Type == species); }
            void L(double x, double y, MouseButton b = MouseButton.Left) => OnPlanClick(new Core.Geometry.Vec2(x, y), b, ModifierKeys.None);
            int before = _doc.Project.Elements.Count;
            Run("LAWN", none); L(-40, -40); L(80, -40); L(80, 65); L(-40, 65); L(0, 0, MouseButton.Right); EndTool();
            Run("BED", none); L(24, -12); L(44, -12); L(44, -2); L(24, -2); L(0, 0, MouseButton.Right); EndTool();
            Run("PATH", none); L(12, -8); L(12, -38); L(0, 0, MouseButton.Right); EndTool();
            Run("TREE", none); Pick("oak"); L(-22, 40); Pick("jacaranda"); L(60, -20); EndTool();
            Run("PLANTROW", none); Pick("boxwood"); L(-6, -10); L(8, -10); EndTool();
            Run("MASSPLANT", none); Pick("ornamental-grass"); L(25, -11); L(43, -11); L(43, -3); L(25, -3); L(0, 0, MouseButton.Right); EndTool();
            var plants = _doc.Project.Elements.OfType<Core.Landscape.Plant>().ToList();
            var areas = _doc.Project.Elements.OfType<Core.Landscape.LandscapeArea>().ToList();
            if (areas.Count != 3) throw new InvalidOperationException($"{areas.Count} landscape areas, not 3");
            if (plants.Count(x => x.Species == "boxwood") < 3 || plants.Count(x => x.Species == "ornamental-grass") < 5 || !plants.Any(x => x.Species == "oak"))
                throw new InvalidOperationException($"planting went wrong: {string.Join(", ", plants.GroupBy(x => x.Species).Select(g => $"{g.Count()} {g.Key}"))}");
            Select(plants.First(x => x.Species == "oak").Id);
            if (!PropertiesPanel.Children.OfType<MiniModelView>().Any()) throw new InvalidOperationException("no 3D plant in Properties");
        });
        await Step("the landscape in 3D", () => { Run("3D", none); Model3D.ZoomExtents(_doc); });
        await Step("the planting schedule", () => { Run("PLAN", none); Run("PLANTSCHEDULE", none); });
        await Step("back to plan after the landscape", () => Run("PLAN", none), shot: false);
        await Step("Grading: survey points, a pad, spot elevations, a slope arrow; earthwork", () =>
        {
            Run("PLAN", none);
            Ribbon.SelectedItem = Ribbon.Items.OfType<TabItem>().First(t => (t.Header as string) == "_Landscape");
            LandscapeTabs.SelectedIndex = 1;
            void L(double x, double y, MouseButton b = MouseButton.Left) => OnPlanClick(new Core.Geometry.Vec2(x, y), b, ModifierKeys.None);
            ImportSurveyText(string.Join("\n", Enumerable.Range(0, 11).SelectMany(i => Enumerable.Range(0, 10).Select(j =>
                FormattableString.Invariant($"{-45 + i * 13}, {-45 + j * 12}, {100.6 - 0.02 * (i * 13) + 0.01 * (j * 12)}")))), "smoke survey");
            Run("TERRAIN", none); L(95, 70); EndTool();
            Run("PAD", none); L(-4, -11); L(44, -11); L(44, 32); L(-4, 32); L(0, 0, MouseButton.Right); EndTool();
            Run("SPOT", none); L(12, -25); L(60, 50); EndTool();
            Run("SLOPEARROW", none); L(55, 0); L(70, 0); EndTool();
            var t = _doc.Project.Elements.OfType<Core.Landscape.Terrain>().Single();
            if (t.Points.Count != 111) throw new InvalidOperationException($"{t.Points.Count} survey points, not 111");
            var pad = _doc.Project.Elements.OfType<Core.Landscape.GradingPad>().Single();
            var pg = _doc.Geometry(pad);
            if (pg.Quantities.GetValueOrDefault("Cut (CY)") + pg.Quantities.GetValueOrDefault("Fill (CY)") <= 0) throw new InvalidOperationException("the pad moved no earth");
            if (_doc.Project.Elements.OfType<Core.Landscape.SpotElevation>().Count() != 2 || _doc.Project.Elements.OfType<Core.Landscape.SlopeArrow>().Count() != 1) throw new InvalidOperationException("spots or slope arrow missing");
            Select(t.Id);
            Run("ZOOMEXT", none);
        });
        await Step("the graded ground in 3D", () => { Run("3D", none); Model3D.ZoomExtents(_doc); });
        await Step("the earthwork schedule", () => { Run("PLAN", none); Run("EARTHWORK", none); });
        await Step("Irrigation: backflow, head layout, drip, tree bubblers, valves, laterals, mainline, sizing", () =>
        {
            Run("PLAN", none);
            Ribbon.SelectedItem = Ribbon.Items.OfType<TabItem>().First(t => (t.Header as string) == "_Landscape");
            LandscapeTabs.SelectedIndex = 2;
            void L(double x, double y, MouseButton b = MouseButton.Left) => OnPlanClick(new Core.Geometry.Vec2(x, y), b, ModifierKeys.None);
            void Pick(string type) { TypeSelector.SelectedItem = TypeSelector.Items.OfType<TypeChoice>().First(c => c.Type == type); }
            Run("BACKFLOW", none); L(46, -3);
            Run("CONTROLLER", none); L(40.5, 4);
            _zone = 1;
            Run("HEADLAYOUT", none); Pick("RotaryNozzle:15"); L(50, -45); L(80, -45); L(80, -5); L(50, -5); L(0, 0, MouseButton.Right); EndTool();
            _zone = 2;
            Run("DRIPLINE", none); L(30, -6); EndTool();
            _zone = 3;
            Run("TREEBUBBLERS", none);
            _zone = 1;
            Run("VALVE", none); L(48, -7); L(48, -9); L(48, -11); EndTool();
            _zone = 1; _pipeSize = 1;
            Run("LATERAL", none); L(48, -7); L(65, -7); L(65, -22); L(0, 0, MouseButton.Right); EndTool();
            Run("MAINLINE", none); L(46, -3); L(48, -3); L(48, -11); L(0, 0, MouseButton.Right); EndTool();
            Run("SIZEPIPES", none);
            var heads = _doc.Project.Elements.OfType<Core.Landscape.IrrigationHead>().ToList();
            if (heads.Count(h => h.Kind == Core.Landscape.HeadKind.RotaryNozzle) < 9) throw new InvalidOperationException($"{heads.Count} heads laid out");
            if (!_doc.Project.Elements.OfType<Core.Landscape.IrrigationPipe>().Any(x => x.Kind == Core.Landscape.PipeKind.DripLine)) throw new InvalidOperationException("no drip rows in the bed");
            if (!heads.Any(h => h.Kind == Core.Landscape.HeadKind.Bubbler)) throw new InvalidOperationException("no tree bubblers");
            var zones = Core.Landscape.IrrigationDesign.Zones(_doc.Project);
            if (zones.Count < 3 || zones.Any(z => !z.HasValve)) throw new InvalidOperationException($"zones: {string.Join("; ", zones.Select(z => $"{z.Zone} {string.Join(",", z.Warnings)}"))}");
            var lat = _doc.Project.Elements.OfType<Core.Landscape.IrrigationPipe>().First(x => x.Kind == Core.Landscape.PipeKind.Lateral);
            if (lat.Size < 0.75) throw new InvalidOperationException("the lateral was not sized");
            Select(heads.First().Id);
            Run("ZOOMEXT", none);
        });
        await Step("the irrigation in 3D", () => { Run("3D", none); Model3D.ZoomExtents(_doc); });
        await Step("the irrigation schedule", () => { Run("PLAN", none); Run("IRRIGATIONSCHEDULE", none); });
        await Step("back to plan after grading and irrigation", () => { Run("PLAN", none); LandscapeTabs.SelectedIndex = 0; }, shot: false);
        await Step("Coordinates: set the project center; survey coordinates stay put; sheets centre on it", () =>
        {
            Ribbon.SelectedItem = Ribbon.Items.OfType<TabItem>().First(t => (t.Header as string) == "_Collaborate");
            var loc = _doc.Project.Location;
            var probe = new Core.Geometry.Vec3(7, 3, 0);
            var before = loc.ToSurvey(probe);
            Run("SETCENTER", none);
            OnPlanClick(new Core.Geometry.Vec2(20, 10), MouseButton.Left, ModifierKeys.None);
            if (_doc.Project.Location.Center != new Core.Geometry.Vec2(20, 10)) throw new InvalidOperationException("the center was not set");
            if ((_doc.Project.Location.ToSurvey(probe) - before).Length > 1e-9) throw new InvalidOperationException("setting the center moved survey coordinates");
            var lv = _doc.Project.Levels.OrderBy(l => l.Elevation).First();
            var e = Core.Sheets.SheetRenderer.PlanExtents(_doc, lv.Id)!.Value;
            if (((e.min + e.max) / 2 - new Core.Geometry.Vec2(20, 10)).Length > 1e-6) throw new InvalidOperationException("the plan is not centred on the project center");
            _coordMode = CoordinateMode.Survey;
            if (!Pos(new Core.Geometry.Vec2(20, 10)).StartsWith("E ")) throw new InvalidOperationException("positions don't read in survey coordinates");
            ToggleReadout();
            if (!Pos(new Core.Geometry.Vec2(25, 10)).StartsWith("P  5'-0\"")) throw new InvalidOperationException($"project reading: {Pos(new Core.Geometry.Vec2(25, 10))}");
            ToggleReadout();
            int sections = _doc.Project.Sheets.SelectMany(s => s.Viewports).Count(v => v.Kind == Core.Sheets.ViewportKind.Section);
            Run("WPSECTION", new[] { "EAST" });
            if (_doc.Project.Sheets.SelectMany(s => s.Viewports).Count(v => v.Kind == Core.Sheets.ViewportKind.Section) != sections + 1) throw new InvalidOperationException("WPSECTION made no section");
            Run("ZOOMCENTER", none);
            Select(null);
        });
        await Dialog("coordinates", () => new CoordinatesWindow(this, _doc, _coordMode));
        await Dialog("door creator", () => DoorWindowCreatorWindow.NewOf(this, _doc, Core.Openings.OpeningKind.Door));
        await Dialog("window creator", () => DoorWindowCreatorWindow.NewOf(this, _doc, Core.Openings.OpeningKind.Window));
        await Step("A starts the selection arrow; a crossing box selects the walls it touches", () =>
        {
            Run("WALL", none);
            RunSelect("SELECT");
            if (_tool != null) throw new InvalidOperationException("SELECT did not end the wall tool");
            var lv1 = _doc.Project.Levels.OrderBy(l => l.Elevation).First();
            var b = _doc.Project.Elements.OfType<Wall>().Where(w => w.LevelId == lv1.Id).Select(w => w.Start).ToList();
            double x0 = b.Min(p => p.X) + 2, x1 = x0 + 6, y = b.Min(p => p.Y);
            OnAreaSelected(new List<Vec2> { new(x0, y - 2), new(x1, y - 2), new(x1, y + 2), new(x0, y + 2) }, true, System.Windows.Input.ModifierKeys.None);
            if (Plan.Selection.Count == 0) throw new InvalidOperationException("the crossing box selected nothing");
        });
        await Dialog("wall section view", () => new WallSectionWindow(this, _doc.Project, _doc.Project.Assembly(builtType)!, null));
        await Step("frame and waterproofing only, in 3D", () =>
        {
            var asm = _doc.Project.Assembly(builtType)!;
            _doc.Edit("frame and waterproofing", p =>
            {
                var x = p.Find<Wall>(builtWall)!;
                x.ShowFraming = true;
                x.HiddenLayers = Enumerable.Range(0, asm.Layers.Count).Where(i => asm.Layers[i].Function is not (LayerFunction.Membrane or LayerFunction.Substrate)).ToList();
            });
            Run("3D", none);
            Model3D.ZoomExtents(_doc);
            var g = _doc.Geometry(_doc.Project.Find(builtWall)!);
            if (!g.Meshes.ContainsKey("Wood Stud") || g.Meshes.ContainsKey("Stucco - White")) throw new InvalidOperationException("layers did not switch");
        });
        await Step("all layers back", () =>
        {
            _doc.Edit("all layers", p => { var x = p.Find<Wall>(builtWall)!; x.ShowFraming = false; x.HiddenLayers.Clear(); });
            Run("PLAN", none);
        }, shot: false);
        await Step("the wall tool's options bar: place from centre line or a face", () =>
        {
            Select(null);
            Run("WALL", none);
            if (OptionsBar.Visibility != Visibility.Visible) throw new InvalidOperationException("no options bar for the wall tool");
        });
        await Step("end the wall tool", () => { EndTool(); if (OptionsBar.Visibility == Visibility.Visible) throw new InvalidOperationException("the options bar stayed"); }, shot: false);
        await Step("door schedule window", () => Run("DOORSCHEDULE", none), shot: false);
        await Step("framing takeoff window", () => Run("FRAMING", none), shot: false);
        foreach (var w in OwnedWindows.OfType<Window>().ToList())
        {
            Shot(w, "schedule " + w.Title);
            w.Close();
        }

        // Link CAD: a Civil Survey 4D drawing of the same site, in survey coordinates
        var site = Path.Combine(SmokeFolder!, "site.cs4d");
        await Step("LINKCAD: link the site drawing", () =>
        {
            File.WriteAllText(site, SmokeSite(97));
            File.WriteAllText(Path.ChangeExtension(site, ".dxf"), SmokeSiteDxf());
            LinkCivil(site);
            if (_civil.Count == 0 || _civil[0].data.Solids.Count == 0) throw new InvalidOperationException("the site drawing was not read");
            ViewTabs.SelectedIndex = 0;
            Plan.ZoomExtents();
        });
        await Step("the site plan: civil linework and architectural labels", () =>
        {
            var d = _civil[0].data;
            if (d.Linework.Count == 0 || d.Labels.Count == 0) throw new InvalidOperationException("no linework read: " + string.Join("; ", d.Notes));
            if (!d.Labels.Any(l => l.Architectural.Contains("'-"))) throw new InvalidOperationException("labels not converted: " + string.Join(", ", d.Labels.Select(l => l.Architectural)));
            if (!d.Labels.Any(l => l.Architectural == "80'-0\"" && l.Text == "80.00'")) throw new InvalidOperationException("the civil dimension was not lettered in feet and inches");
            Plan.ZoomExtents();
        });
        await Step("ALIGNCIVIL from two corners of the building pad", () =>
        {
            // knock the survey point off, as a project linked before it was set would be
            _doc.Edit("survey point off", q => { q.Location.SurveyPointOfOrigin = new Core.Geometry.Vec3(5006, 9995, 100); q.Location.AngleToNorth = 2; });
            StartAlignCivil();
            var p = _doc.Project; var link = _civil[0].link;
            Core.Geometry.Vec2 OnCivil(double e, double n) => Core.Interop.CivilOverlay.ToModel(p, link, new Core.Geometry.Vec3(e, n, 0)).XY;
            AlignCivilClick(OnCivil(5000, 10000));
            AlignCivilClick(new Core.Geometry.Vec2(0, 0));
            AlignCivilClick(OnCivil(5040, 10000));
            AlignCivilClick(new Core.Geometry.Vec2(40, 0));
            var loc = _doc.Project.Location;
            if ((loc.SurveyPointOfOrigin - new Core.Geometry.Vec3(5000, 10000, 100)).Length > 1e-6 || Math.Abs(loc.AngleToNorth) > 1e-6)
                throw new InvalidOperationException($"aligned to {loc.SurveyPointOfOrigin} at {loc.AngleToNorth}°");
            Plan.ZoomExtents();
        });
        await Step("SITEPLAN: the site plan sheet", () =>
        {
            Run("SITEPLAN", none);
            var sheet = CurrentSheet ?? throw new InvalidOperationException("no sheet opened");
            if (!sheet.Viewports.Any(v => v.Kind == Core.Sheets.ViewportKind.SitePlan)) throw new InvalidOperationException("the sheet has no site plan");
            var drawn = Core.Sheets.SheetRenderer.Render(_doc, sheet);
            if (!drawn.Texts.Any(t => t.Text == "80'-0\"")) throw new InvalidOperationException("the civil dimension is not on the sheet");
            File.WriteAllBytes(Path.Combine(SmokeFolder!, "site-plan.pdf"), Core.Sheets.PdfWriter.Write(new[] { drawn }, _doc.Project.Name));
        });
        await Step("back to the plan", () => Run("PLAN", none), shot: false);
        var ifcIn = Path.Combine(SmokeFolder!, "round-trip.ifc");
        await Step("IMPORTIFC: a model from another program", () =>
        {
            File.WriteAllText(ifcIn, Core.Export.IfcExporter.Export(new Document(Core.Model.SampleProject.House()), "smoke"));
            Run("IMPORTIFC", new[] { ifcIn });
            int n = _doc.Project.Elements.OfType<ImportedElement>().Count();
            if (n < 50) throw new InvalidOperationException($"only {n} elements imported");
            var w = _doc.Project.Elements.OfType<ImportedElement>().First(e => e.Category == Category.Walls);
            Select(w.Id);
            Run("3D", none);
        });
        await Step("undo the import", () => { Run("UNDO", none); Run("PLAN", none); Select(null); if (_doc.Project.Elements.OfType<ImportedElement>().Any()) throw new InvalidOperationException("the import was not undone"); }, shot: false);
        await Step("LINKCAD menu", () => Run("LINKCAD", none), shot: false);
        await Step("the site in 3D", () => { CloseMenus(); Run("3D", none); Model3D.ZoomExtents(_doc); });
        await Step("Civil saves the drawing: the notice", () =>
        {
            Run("PLAN", none);
            File.WriteAllText(site, SmokeSite(97.5));
            CheckLinks();
            if (LinkNotice.Visibility != Visibility.Visible) throw new InvalidOperationException("no notice for a changed drawing");
        });
        await Step("reload from the notice", () =>
        {
            LinkNotice_Click(LinkNotice, new RoutedEventArgs());
            if (LinkNotice.Visibility == Visibility.Visible) throw new InvalidOperationException("the notice stayed");
        }, shot: false);
        await Step("turn the link off", () => { Run("CIVILVIS", none); if (_doc.Project.CivilLinks[0].Visible) throw new InvalidOperationException("still on"); });
        await Step("and on again", () => Run("CIVILVIS", none), shot: false);

        // clash checks (CLASH-01..03)
        await Step("CLASH on the sample house", () =>
        {
            Select(null);
            Run("PLAN", none);
            Run("CLASH", none);
            if (_issuesWindow == null) throw new InvalidOperationException("CLASH did not open the issue list");
        }, shot: false);
        if (_issuesWindow is { } iw) { Shot(iw, "clash issues"); iw.Close(); }
        await Step("fill the stair well: the edit is checked at once", () =>
        {
            _doc.Edit("fill the stair well", p => { foreach (var f in p.Elements.OfType<Floor>()) f.Holes.Clear(); });
            if (!_liveClashes.Any(c => c.Kind == Core.Clash.ClashKind.Penetration)) throw new InvalidOperationException("the stair through the floor was not reported");
            _levelId = _doc.Project.Levels.OrderBy(l => l.Elevation).Last(l => l.IsStorey).Id;
            RefreshAll();
            Plan.ZoomExtents();
        });
        await Step("CLASH records it; the fix cuts a well and rechecks", () =>
        {
            Run("CLASH", none);
            var issue = _doc.Project.Issues.First(i => i.Kind == Core.Clash.ClashKind.Penetration && i.Status != Core.Clash.IssueStatus.Resolved);
            var finding = Core.Clash.ClashIssues.Finding(_doc, issue, _civil) ?? throw new InvalidOperationException("issue not found again");
            var fix = Core.Clash.ClashIssues.Alternatives(_doc, finding, _civil).FirstOrDefault() ?? throw new InvalidOperationException("no fix offered");
            Plan.Ghost.AddRange(Preview(fix));
            Plan.InvalidateVisual();
            Core.Clash.ClashIssues.Apply(_doc, fix, _civil, issue: issue);
            if (_doc.Project.Issues.First(i => i.Id == issue.Id).Status != Core.Clash.IssueStatus.Resolved) throw new InvalidOperationException("the issue stayed open");
            ShowIssues();
        }, shot: false);
        if (_issuesWindow is { } iw2) { Shot(iw2, "clash issues after the fix"); iw2.Close(); }
        await Step("back to level 1", () => { _levelId = _doc.Project.Levels.OrderBy(l => l.Elevation).First().Id; RefreshAll(); Plan.ZoomExtents(); }, shot: false);

        // the command line
        await Step("typing a command", () =>
        {
            CommandLine.Text = "COMMANDS";
            CommandLine_KeyDown(CommandLine, new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(CommandLine)!, 0, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent });
            if (!History.Text.Contains("SHEETSET")) throw new InvalidOperationException("COMMANDS did not list the commands");
        });
        await Step("the end: plan", () => { Select(null); Plan.ZoomExtents(); });
    }

    /// <summary>A small site in Civil Survey 4D's .cs4d shape around the sample house: ground shots and a water service.</summary>
    private static string SmokeSite(double pipeZ)
    {
        var points = new List<object>();
        int n = 1;
        for (int i = 0; i <= 4; i++)
            for (int j = 0; j <= 4; j++)
                points.Add(new { Number = n++, North = 9970 + j * 20.0, East = 4980 + i * 20.0, Elevation = 99.5 + i * 0.1, Raw = "TOPO" });
        // a 4" water service running north to the front wall at E 5015, in drawing space (E, -N)
        double x0 = 5014.83, x1 = 5015.17, n0 = 9975, n1 = 10000, z0 = pipeZ, z1 = pipeZ + 0.33;
        var c = new[] { (x0, n0, z0), (x1, n0, z0), (x1, n1, z0), (x0, n1, z0), (x0, n0, z1), (x1, n0, z1), (x1, n1, z1), (x0, n1, z1) };
        var pos = c.SelectMany(q => new[] { q.Item1, -q.Item2, q.Item3 }).ToList();
        var idx = new List<int> { 0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7, 0, 1, 5, 0, 5, 4, 1, 2, 6, 1, 6, 5, 2, 3, 7, 2, 7, 6, 3, 0, 4, 3, 4, 7 };
        return System.Text.Json.JsonSerializer.Serialize(new
        {
            Version = 1, Application = "Civil Survey 4D", Units = "Imperial", Points = points,
            Surfaces = new[] { new { Name = "Existing Ground", Kind = "Existing", ColorHex = "#8FBF63", Points = Enumerable.Range(1, 25).ToList(), DataPoints = new List<double>() } },
            Solids = new[] { new { Name = "Water service 4\"", ColorHex = "#3A8FD0", MeshPositions = pos, MeshIndices = idx } },
            PointClouds = Array.Empty<object>(),
            // the lot frontage, dimensioned in Civil (drawing space is easting, minus northing)
            Annotations = new[] { new { Kind = "AlignedDim", X = new[] { 4980.0, 5060.0, 5020.0 }, Y = new[] { -9965.0, -9965.0, -9961.0 }, Text = "", Rotation = 0.0, ColorHex = "#E8ECF0", Layer = "C-DIMS" } },
        });
    }

    /// <summary>The site's linework as Civil Survey 4D writes it: survey easting and northing, in feet ($INSUNITS 2).</summary>
    private static string SmokeSiteDxf()
    {
        var o = new List<string> { "0", "SECTION", "2", "HEADER", "9", "$INSUNITS", "70", "2", "0", "ENDSEC", "0", "SECTION", "2", "ENTITIES" };
        void Poly(string layer, int color, bool closed, params (double e, double n)[] pts)
        {
            o.AddRange(new[] { "0", "LWPOLYLINE", "8", layer, "62", color.ToString(), "90", pts.Length.ToString(), "70", closed ? "1" : "0" });
            foreach (var (e, n) in pts) o.AddRange(new[] { "10", e.ToString(System.Globalization.CultureInfo.InvariantCulture), "20", n.ToString(System.Globalization.CultureInfo.InvariantCulture) });
        }
        void Text(double e, double n, double rot, string t) =>
            o.AddRange(new[] { "0", "TEXT", "8", "C-ANNO", "10", e.ToString(System.Globalization.CultureInfo.InvariantCulture), "20", n.ToString(System.Globalization.CultureInfo.InvariantCulture),
                               "40", "2", "50", rot.ToString(System.Globalization.CultureInfo.InvariantCulture), "1", t });
        Poly("C-PROP", 1, true, (4980, 9965), (5060, 9965), (5060, 10050), (4980, 10050));    // the lot
        Poly("C-CURB", 3, false, (4970, 9958), (5070, 9958));                                  // the curb
        Poly("A-BLDG-A4D", 6, true, (5000, 10000), (5040, 10000), (5040, 10030), (5000, 10030)); // the building pad
        Poly("C-WALK", 8, false, (5012, 9958), (5012, 9993));                                  // the front walk
        Text(5015, 9966.5, 0, "80.00'");
        Text(5061.5, 10000, 90, "85.00'");
        Text(5025, 10033, 0, "FF 100.50");
        Text(4982, 10045, 0, "N 00°00'00\" E");
        o.AddRange(new[] { "0", "ENDSEC", "0", "EOF" });
        return string.Join("\n", o);
    }

    private void CloseMenus() { if (_linkMenu != null) _linkMenu.IsOpen = false; }

    private void FinishSmoke()
    {
        var report = new List<string>
        {
            $"Architecture 4D smoke run, {DateTime.UtcNow:u}",
            $"{_smokeReport.Count(l => l.StartsWith("ok"))} ok, {_smokeFailures} failed, {_smokeShot} screenshots",
            "",
        };
        report.AddRange(_smokeReport);
        report.Add("");
        report.Add("---- command history ----");
        report.Add(History.Text);
        File.WriteAllLines(Path.Combine(SmokeFolder!, "report.txt"), report);
        Application.Current.Shutdown(_smokeFailures);
    }
}
