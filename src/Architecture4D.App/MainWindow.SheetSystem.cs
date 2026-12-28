using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Architecture4D.App.Views;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Sheets;
using Architecture4D.Core.Sheets.Shared;
using Microsoft.Win32;
using Point = System.Windows.Point;
using Rect = System.Windows.Rect;
using Color = System.Windows.Media.Color;

namespace Architecture4D.App;

/// <summary>
/// Civil Survey 4D's sheet system in Architecture 4D (docs/SHARED-FEATURES.md): the sheet designer, title
/// block templates, the project's and each sheet's field values, revisions, numbering, the scale bar,
/// standards files and plotting - by the same command names.
/// </summary>
public partial class MainWindow
{
    /// <summary>
    /// Changes the project's sheet setup through Civil's stores, as one undoable edit: the stores are worked on,
    /// what they hold afterwards is put back into the project inside an edit, so undo returns to the before.
    /// </summary>
    private bool EditSheetData(string name, Func<bool> change)
    {
        SheetStore.Use(_doc.Project);
        var options = new JsonSerializerOptions();
        string before = JsonSerializer.Serialize(_doc.Project.SheetData, options);
        if (!change()) { _doc.Project.SheetData = JsonSerializer.Deserialize<SheetData>(before, options)!; SheetStore.Use(_doc.Project); return false; }
        string after = JsonSerializer.Serialize(_doc.Project.SheetData, options);
        _doc.Project.SheetData = JsonSerializer.Deserialize<SheetData>(before, options)!;
        if (before == after) { SheetStore.Use(_doc.Project); return false; }
        _doc.Edit(name, p => p.SheetData = JsonSerializer.Deserialize<SheetData>(after, options)!);
        SheetStore.Use(_doc.Project);
        return true;
    }

    private static List<SheetTemplate> AllTemplates()
    {
        var all = new List<SheetTemplate>();
        foreach (var t in SheetTemplates.Project.Concat(SheetTemplates.Library).Concat(SheetTemplates.Office))
            if (!all.Any(a => a.Id.Equals(t.Id, StringComparison.OrdinalIgnoreCase))) all.Add(t);
        return all;
    }

    /// <summary>SHEETDESIGNER, SHEETTEMPLATE (TITLEBLOCK), SHEETFIELDS (PROJECTDATA), REVISIONS, SHEETNUMBER, SCALEBAR, SAVETEMPLATE, EXPORTSTANDARDS, IMPORTSTANDARDS, PLOTSHEET, BATCHPLOT.</summary>
    private void RunSheetSystem(string cmd, string[] args)
    {
        SheetStore.Use(_doc.Project);
        if (SheetTemplates.Library.Count == 0) { foreach (var problem in SheetLibrary.Load()) Log("  template library: " + problem); }
        string arg = string.Join(' ', args).Trim();
        switch (cmd)
        {
            case "SHEETDESIGNER":
            {
                SheetTemplate? start = arg.Length > 0 && AllTemplates().Any(t => t.Id.Equals(arg, StringComparison.OrdinalIgnoreCase)) ? SheetTemplates.For(arg)
                    : CurrentSheet is { } cs ? SheetTemplates.For(cs.TemplateId) : null;
                var designer = new SheetDesignerWindow(start) { Owner = this };
                if (designer.ShowDialog() != true || designer.Result is not { } made) return;
                SheetTemplate? kept = null;
                EditSheetData($"sheet template {made.Id}", () => { kept = SheetTemplates.Keep(made.Copy()); return true; });
                Log($"{made.Id} — {made.Name}: {made.Fields.Count} field(s), {made.Frames.Count} viewport frame(s), {made.Design?.Shapes.Count ?? 0} line(s), box(es) and text, on {made.Size.Name}; kept in this project");
                if (designer.ToLibrary)
                {
                    try { Log("  saved to the template library, which Civil Survey 4D shares: " + SheetLibrary.Save(made)); }
                    catch (Exception e) { Log("  it could not be saved to the library: " + e.Message); }
                }
                int using_ = _doc.Project.Sheets.Count(s => s.TemplateId.Equals(made.Id, StringComparison.OrdinalIgnoreCase));
                if (using_ > 0) Log($"  {using_} sheet(s) use it and now show the new layout");
                RefreshAll();
                break;
            }
            case "SHEETTEMPLATE":
            {
                if (CurrentSheet is not { } sh) { Log("Open a sheet first."); return; }
                var all = AllTemplates();
                var pick = arg.Length > 0 ? all.FirstOrDefault(t => t.Id.Equals(arg, StringComparison.OrdinalIgnoreCase)) : ChooseTemplate(all, sh.TemplateId);
                if (pick == null) { if (arg.Length > 0) Log($"no template {arg}: {string.Join(", ", all.Select(t => t.Id))}"); return; }
                var sid = sh.Id;
                _doc.Edit($"title block {pick.Id}", p =>
                {
                    var s = p.Sheets.First(x => x.Id == sid);
                    s.TemplateId = pick.Id;
                    s.Size = pick.Size.Name;
                });
                Log($"{sh.Number} is drawn with {pick.Id} — {pick.Name}, on {pick.Size.Name}");
                RefreshAll();
                break;
            }
            case "SHEETFIELDS":
            {
                var dlg = new ProjectDataDialog(CurrentSheet) { Owner = this };
                bool ok = false;
                EditSheetData("sheet fields", () => ok = dlg.ShowDialog() == true);
                if (ok) { Log("title block fields entered"); RefreshAll(); }
                break;
            }
            case "REVISIONS":
            {
                var w = new RevisionsWindow(this, _doc.Project.Sheets.Select(s => s.Number).ToList()) { Owner = this };
                bool ok = false;
                EditSheetData("revisions", () => ok = w.ShowDialog() == true);
                if (ok) { Log($"{Revisions.All.Count} revision(s) on record"); foreach (var c in Revisions.Check()) Log("  " + c); RefreshAll(); }
                break;
            }
            case "SHEETNUMBER":
            {
                var words = arg.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (words.Length == 0) { Log($"SHEETNUMBER <prefix> [start]: numbers the {_doc.Project.Sheets.Count} sheets in order. Now: {string.Join(", ", _doc.Project.Sheets.Select(s => s.Number))}"); return; }
                string prefix = words[0].ToUpperInvariant();
                int start = words.Length > 1 && int.TryParse(words[1], out var n) ? Math.Max(n, 0) : 1;
                var order = _doc.Project.Sheets.Select((s, i) => (s.Id, was: s.Number, now: prefix + (start + i).ToString(CultureInfo.InvariantCulture))).ToList();
                EditSheetData("number sheets", () =>
                {
                    // values and revisions follow their sheets to the new numbers
                    foreach (var (_, was, _) in order) ProjectData.Renamed(was, "\u0001" + was);
                    foreach (var (_, was, now) in order) ProjectData.Renamed("\u0001" + was, now);
                    foreach (var r in Revisions.All)
                        for (int i = 0; i < r.Sheets.Count; i++)
                            if (order.FirstOrDefault(o => o.was.Equals(r.Sheets[i], StringComparison.OrdinalIgnoreCase)) is { now: { } now }) r.Sheets[i] = now;
                    return true;
                });
                _doc.Edit("number sheets", p => { foreach (var (id, _, now) in order) p.Sheets.First(s => s.Id == id).Number = now; });
                Log($"numbered {order.Count} sheets {order[0].now} to {order[^1].now}");
                RefreshAll();
                break;
            }
            case "SCALEBAR":
            {
                if (CurrentSheet is not { } sh) { Log("Open a sheet first."); return; }
                var sid = sh.Id;
                if (sh.ScaleBar != null) { _doc.Edit("scale bar off", p => p.Sheets.First(s => s.Id == sid).ScaleBar = null); Log("scale bar removed"); RefreshAll(); return; }
                if (!sh.Viewports.Any(v => v.Kind != ViewportKind.Schedule)) { Log("A scale bar reads its scale from a view: place one first."); return; }
                var d = SheetTemplates.For(sh.TemplateId).Drawable;
                _doc.Edit("scale bar", p => p.Sheets.First(s => s.Id == sid).ScaleBar = new[] { d.Left + 0.4, d.Bottom - 0.55 });
                Log($"scale bar placed, reading {sh.Viewports.First(v => v.Kind != ViewportKind.Schedule).ScaleName} off the first view; SCALEBAR again removes it");
                RefreshAll();
                break;
            }
            case "SAVETEMPLATE":
            {
                if (CurrentSheet is not { } sh) { Log("Open a sheet first."); return; }
                try { Log($"{sh.TemplateId} saved to the template library: {SheetLibrary.Save(SheetTemplates.For(sh.TemplateId))}"); }
                catch (Exception e) { Log("it could not be saved: " + e.Message); }
                break;
            }
            case "EXPORTSTANDARDS":
            {
                var dlg = new SaveFileDialog { Title = "Export standards", Filter = "Standards (*.cs4dstd)|*.cs4dstd|JSON (*.json)|*.json", FileName = "standards.cs4dstd" };
                if (dlg.ShowDialog(this) != true) return;
                File.WriteAllText(dlg.FileName, Standards.Write());
                Log($"wrote {SheetTemplates.Project.Count} template(s), {SmartFields.Project.Count} field(s) and {SheetSets.Project.Count} sheet set(s) to {Path.GetFileName(dlg.FileName)}; Civil Survey 4D reads it with IMPORTSTANDARDS");
                break;
            }
            case "IMPORTSTANDARDS":
            {
                var dlg = new OpenFileDialog { Title = "Import standards", Filter = "Standards (*.cs4dstd;*.cs4dsheet;*.json)|*.cs4dstd;*.cs4dsheet;*.json" };
                if (dlg.ShowDialog(this) != true) return;
                Standards.Taken? taken = null;
                EditSheetData("import standards", () => { taken = Standards.Read(File.ReadAllText(dlg.FileName)); return true; });
                Log($"took {taken!.Describe} from {Path.GetFileName(dlg.FileName)}");
                foreach (var r in taken.Replaced) Log("  replaced " + r);
                RefreshAll();
                break;
            }
            case "PLOTSHEET":
            case "BATCHPLOT":
                Plot(cmd == "BATCHPLOT");
                break;
        }
    }

    private SheetTemplate? ChooseTemplate(List<SheetTemplate> all, string current)
    {
        var list = new ListBox { ItemsSource = all.Select(t => $"{t.Id} — {t.Name}  ({t.Size.Name}{(t.Design != null ? ", designed" : "")})").ToList(), Height = 260, SelectedIndex = Math.Max(0, all.FindIndex(t => t.Id.Equals(current, StringComparison.OrdinalIgnoreCase))) };
        var ok = new Button { Content = "Use", IsDefault = true, Padding = new Thickness(16, 3, 16, 3), Margin = new Thickness(0, 10, 8, 0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(16, 3, 16, 3), Margin = new Thickness(0, 10, 0, 0) };
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        bar.Children.Add(ok); bar.Children.Add(cancel);
        var panel = new StackPanel { Margin = new Thickness(14) };
        panel.Children.Add(new TextBlock { Text = "The title block template this sheet is drawn with. The same templates as Civil Survey 4D; SHEETDESIGNER makes your own.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        panel.Children.Add(list); panel.Children.Add(bar);
        var w = new Window { Owner = this, Title = "Sheet Template", Width = 520, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = panel,
                             Background = (Brush)FindResource("PanelBrush"), Foreground = (Brush)FindResource("TextBrush") };
        ok.Click += (_, _) => w.DialogResult = true;
        return w.ShowDialog() == true && list.SelectedIndex >= 0 ? all[list.SelectedIndex] : null;
    }

    /// <summary>PLOTSHEET (the open sheet) and BATCHPLOT (every sheet): PDF, or PNG / JPG pictures, as Civil Survey 4D plots.</summary>
    private void Plot(bool every)
    {
        var sheets = every ? _doc.Project.Sheets.OrderBy(s => s.Number, StringComparer.OrdinalIgnoreCase).ToList()
                           : CurrentSheet is { } one ? new List<Sheet> { one } : new List<Sheet>();
        if (sheets.Count == 0) { Log(every ? "No sheets yet. SHEETSET makes a starting set." : "Open a sheet first."); return; }
        var dlg = new SaveFileDialog { Title = every ? "Plot every sheet" : $"Plot {sheets[0].Number}", Filter = "PDF (*.pdf)|*.pdf|PNG picture (*.png)|*.png|JPEG picture (*.jpg)|*.jpg",
                                       FileName = every ? _doc.Project.Name : sheets[0].Number };
        if (dlg.ShowDialog(this) != true) return;
        string ext = Path.GetExtension(dlg.FileName).ToLowerInvariant();
        if (ext == ".pdf")
        {
            File.WriteAllBytes(dlg.FileName, PdfWriter.Write(sheets.Select(s => SheetRenderer.Render(_doc, s)), _doc.Project.Name));
            Log($"plotted {sheets.Count} sheet(s) to {Path.GetFileName(dlg.FileName)}");
            return;
        }
        string dir = Path.GetDirectoryName(dlg.FileName)!, stem = Path.GetFileNameWithoutExtension(dlg.FileName);
        foreach (var s in sheets)
        {
            string path = sheets.Count == 1 ? dlg.FileName : Path.Combine(dir, $"{stem} {s.Number}{ext}");
            SavePicture(SheetRenderer.Render(_doc, s), path, 150);
            Log($"plotted {s.Number} to {Path.GetFileName(path)}");
        }
    }

    /// <summary>Draws a sheet drawing at a resolution (pixels per inch of paper), its top-left at the origin.</summary>
    internal static void Paint(DrawingContext dc, SheetDrawing d, double dpi)
    {
        Point S(Vec2 v) => new(v.X * dpi, (d.Height - v.Y) * dpi);
        var regular = new Typeface(new FontFamily("Arial"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var bold = new Typeface(new FontFamily("Arial"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        Color G(double g) { byte b = (byte)Math.Round(Math.Clamp(g, 0, 1) * 255); return Color.FromRgb(b, b, b); }

            foreach (var l in d.Lines)
            {
                if (l.Points.Count < 2) continue;
                var pen = new Pen(new SolidColorBrush(G(l.Gray)), Math.Max(0.6, l.Weight / 72 * dpi));
                if (l.Dashed) pen.DashStyle = DashStyles.Dash;
                var geo = new StreamGeometry();
                using (var g = geo.Open()) { g.BeginFigure(S(l.Points[0]), l.Filled, l.Closed); g.PolyLineTo(l.Points.Skip(1).Select(S).ToList(), true, true); }
                dc.DrawGeometry(l.Filled ? pen.Brush : null, l.Filled && l.Weight <= 0 ? null : pen, geo);
            }
            foreach (var t in d.Texts)
            {
                double px = t.Size / 72 * dpi;
                if (px < 1 || string.IsNullOrEmpty(t.Text)) continue;
                var ft = new FormattedText(t.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, t.Bold ? bold : regular, px, new SolidColorBrush(G(t.Gray)), 1.0);
                var at = S(t.At);
                double x = t.Align switch { TextAlign.Center => at.X - ft.Width / 2, TextAlign.Right => at.X - ft.Width, _ => at.X };
                if (Math.Abs(t.Angle) > 1e-9) dc.PushTransform(new RotateTransform(-t.Angle, at.X, at.Y));
                dc.DrawText(ft, new Point(x, at.Y - ft.Baseline));
                if (Math.Abs(t.Angle) > 1e-9) dc.Pop();
            }
            }

    /// <summary>A sheet as a picture at a resolution (dots per inch), white paper and black ink.</summary>
    internal static void SavePicture(SheetDrawing d, string path, double dpi)
    {
        int w = (int)Math.Round(d.Width * dpi), h = (int)Math.Round(d.Height * dpi);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, w, h));
            Paint(dc, d, dpi);
        }
        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        BitmapEncoder enc = Path.GetExtension(path).Equals(".jpg", StringComparison.OrdinalIgnoreCase) ? new JpegBitmapEncoder { QualityLevel = 92 } : new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(path);
        enc.Save(fs);
    }
}
