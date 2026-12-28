using System.IO;
using Architecture4D.App.Views;
using Architecture4D.Core.Details;
using Architecture4D.Core.Model;
using Architecture4D.Core.Sheets;
using Microsoft.Win32;

namespace Architecture4D.App;

/// <summary>
/// Details and the bid schedule: the details library (DETAILS), a wall's section as a detail (WALLDETAIL) or
/// exported as labelled linework (EXPORTDETAIL), the detail sheets (DETAILSHEET), and the bid schedule of
/// everything in the drawings (BIDSCHEDULE, on a sheet with BIDSHEET).
/// </summary>
public partial class MainWindow
{
    private void RunDetails(string cmd, string[] args)
    {
        switch (cmd)
        {
            case "DETAILS": OpenDetails(); break;
            case "WALLDETAIL":
            {
                if (SelectedWallSection() is not { } det) return;
                Detail added = det;
                _doc.Edit("wall section detail", _ => added = SheetLayout.AddToProject(_doc, det));
                Log($"added the detail '{added.Name}'" + (OnSheetNumber(added) is { } n ? $" to sheet {n}" : ""));
                RefreshAll();
                break;
            }
            case "EXPORTDETAIL":
            {
                if (SelectedWallSection() is not { } det) return;
                string path;
                if (args.Length > 0) path = string.Join(" ", args);
                else
                {
                    var dlg = new SaveFileDialog { Filter = "AutoCAD DXF linework|*.dxf|SVG drawing|*.svg|PNG picture|*.png|JPEG picture|*.jpg|Architecture 4D detail|*" + DetailFiles.Extension, FileName = Path.GetFileNameWithoutExtension(DetailFiles.FileName(det)) };
                    if (dlg.ShowDialog(this) != true) return;
                    path = dlg.FileName;
                }
                DetailsWindow.DetailExportTo(det, path, SaveDetailPicture);
                Log($"exported {det.Name} to {Path.GetFileName(path)}");
                break;
            }
            case "DETAILSHEET":
            {
                var loose = _doc.Project.Details.Where(d => OnSheetNumber(d) == null).ToList();
                if (loose.Count == 0) { Log(_doc.Project.Details.Count == 0 ? "no details in the project yet: DETAILS adds them" : "every detail is on a sheet"); break; }
                _doc.Edit("detail sheets", _ => { foreach (var d in loose) SheetLayout.AddDetail(_doc, d); });
                Log($"placed {loose.Count} detail{(loose.Count == 1 ? "" : "s")} on {string.Join(", ", loose.Select(OnSheetNumber).Distinct())}");
                RefreshAll();
                break;
            }
            case "BIDSCHEDULE": ShowSchedule(Core.Schedules.BidSchedule.Build(_doc)); break;
            case "BIDSHEET":
            {
                Sheet? made = null;
                _doc.Edit("bid schedule sheet", p =>
                {
                    made = SheetLayout.AddSheet(p, SheetLayout.NextNumber(p, "A-6"), "Bid Schedule");
                    SheetLayout.AddSchedule(_doc, made, ScheduleKind.Bid);
                });
                Log($"bid schedule on sheet {made?.Number}");
                if (made != null) _sheetId = made.Id;
                RefreshAll();
                break;
            }
        }
    }

    private string? OnSheetNumber(Detail d) => _doc.Project.Sheets.FirstOrDefault(s => s.Viewports.Any(v => v.DetailId == d.Id))?.Number;

    /// <summary>The selected wall's section as a detail, or null with a note in the log.</summary>
    private Detail? SelectedWallSection()
    {
        var w = SelectedWalls().FirstOrDefault();
        var asm = w != null ? _doc.Project.Assembly(w.Assembly) : null;
        if (asm == null) { Log("Select a wall: its section becomes the detail."); return null; }
        return StandardDetails.WallSection(_doc.Project, asm);
    }

    private void SaveDetailPicture(Detail d, string path) => SavePicture(SheetRenderer.DetailDrawing(d), path, 200);

    private void OpenDetails()
    {
        new DetailsWindow(this, () => _doc.Project,
            addToProject: d =>
            {
                Detail added = d;
                _doc.Edit("add detail", _ => added = SheetLayout.AddToProject(_doc, d));
                Log($"added the detail '{added.Name}'" + (OnSheetNumber(added) is { } n ? $" to sheet {n}" : ""));
                RefreshAll();
            },
            placeOnSheet: d =>
            {
                _doc.Edit("place detail", _ => SheetLayout.AddDetail(_doc, d));
                Log($"placed '{d.Name}' on {OnSheetNumber(d)}");
                RefreshAll();
            },
            removeFromProject: d =>
            {
                _doc.Edit("remove detail", p =>
                {
                    p.Details.RemoveAll(x => x.Id == d.Id);
                    foreach (var s in p.Sheets) s.Viewports.RemoveAll(v => v.DetailId == d.Id);
                });
                Log($"removed the detail '{d.Name}'");
                RefreshAll();
            },
            setAuto: on => { _doc.Edit(on ? "details onto sheets" : "details not onto sheets", p => p.AutoDetailSheets = on); },
            savePicture: SaveDetailPicture).Show();
    }
}

public partial class MainWindow
{
    internal void AddWallSectionDetail(AssemblyType asm)
    {
        var det = StandardDetails.WallSection(_doc.Project, asm);
        Detail added = det;
        _doc.Edit("wall section detail", _ => added = SheetLayout.AddToProject(_doc, det));
        Log($"added the detail '{added.Name}'" + (OnSheetNumber(added) is { } n ? $" to sheet {n}" : ""));
        RefreshAll();
    }

    internal void ExportWallSectionDetail(AssemblyType asm, System.Windows.Window owner)
    {
        var det = StandardDetails.WallSection(_doc.Project, asm);
        var dlg = new SaveFileDialog { Filter = "AutoCAD DXF linework|*.dxf|SVG drawing|*.svg|PNG picture|*.png|JPEG picture|*.jpg|Architecture 4D detail|*" + DetailFiles.Extension, FileName = Path.GetFileNameWithoutExtension(DetailFiles.FileName(det)) };
        if (dlg.ShowDialog(owner) != true) return;
        DetailsWindow.DetailExportTo(det, dlg.FileName, SaveDetailPicture);
        Log($"exported {det.Name} to {Path.GetFileName(dlg.FileName)}");
    }
}
