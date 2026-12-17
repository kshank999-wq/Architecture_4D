using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Architecture4D.App.Views;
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
        await Step("undo the roof", () => { Run("UNDO", none); Run("PLAN", none); }, shot: false);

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
        await Step("schedule sheet", () =>
        {
            var sch = _doc.Project.Sheets.FirstOrDefault(s => s.Number == "A-601") ?? throw new InvalidOperationException("no A-601");
            OpenSheet(sch.Id);
        });
        await Step("PLACEVIEW on a new sheet", () => { Run("SHEET", new[] { "A-201" }); Run("PLACEVIEW", none); });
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
        await Step("door schedule window", () => Run("DOORSCHEDULE", none), shot: false);
        foreach (var w in OwnedWindows.OfType<Window>().ToList())
        {
            Shot(w, "schedule " + w.Title);
            w.Close();
        }

        // the command line
        await Step("typing a command", () =>
        {
            CommandLine.Text = "COMMANDS";
            CommandLine_KeyDown(CommandLine, new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(CommandLine)!, 0, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent });
            if (!History.Text.Contains("SHEETSET")) throw new InvalidOperationException("COMMANDS did not list the commands");
        });
        await Step("the end: plan", () => { Select(null); Plan.ZoomExtents(); });
    }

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
