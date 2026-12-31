using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Architecture4D.App.Views;
using Architecture4D.Core.AsBuilt;
using Architecture4D.Core.Editing;
using Architecture4D.Core.Export;
using Architecture4D.Core.Families;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Interiors;
using Architecture4D.Core.Interop;
using Architecture4D.Core.Model;
using Architecture4D.Core.Openings;
using Architecture4D.Core.Render;
using Architecture4D.Core.Schedules;
using Architecture4D.Core.Sheets;
using Architecture4D.Core.Units;
using Microsoft.Win32;

namespace Architecture4D.App;

/// <summary>
/// The main window. Every ribbon button carries a command name in its Tag, and the command line
/// takes the same names, so anything the ribbon does can be typed (as in Civil Survey 4D). Drawing
/// tools collect picks in the plan view and then make one undoable edit through <see cref="Document.Edit"/>.
/// </summary>
public partial class MainWindow : Window
{
    private Document _doc = new(Project.CreateNew());
    private Guid _levelId;
    /// <summary>The sheet shown in the Sheet tab.</summary>
    private Guid? _sheetId;
    private string? _tool;
    private Vec2 _cursor;
    /// <summary>The selection's plan linework when a modify tool starts, for its preview.</summary>
    private List<PlanCurve> _ghostSource = new();
    private HashSet<Guid> _modifying = new();
    private (Guid id, Seg2 seg, string what)? _alignRef;
    private bool _model3DStale = true;
    private bool _refreshingLevels;
    private IReadOnlyList<Vec3> _cloud = Array.Empty<Vec3>();
    /// <summary>The loaded scan with its colour and intensity, for capturing doors and windows.</summary>
    private IReadOnlyList<ScanPoint> _scanPoints = Array.Empty<ScanPoint>();
    private Guid? _scanId;
    private readonly List<(CivilLink link, CivilData data)> _civil = new();
    internal SunSettings Sun { get; set; } = new(40.0, -105.0, new DateTime(DateTime.Now.Year, 6, 21, 15, 0, 0), -6);

    /// <summary>A choice in the type selector: an assembly (walls, floors, roofs) or a family type.</summary>
    private sealed record TypeChoice(string Label, string? Assembly = null, string? Family = null, string? Type = null)
    {
        public override string ToString() => Label;
    }

    public MainWindow()
    {
        InitializeComponent();
        Plan.ModelClick += OnPlanClick;
        BuildSelectBar();
        BuildLayersMenu();
        Plan.GripMoved += (id, grip, to) =>
        {
            try
            {
                ModifyResult res = new();
                _doc.Edit(grip.Kind switch { GripKind.Edge => "add corner", GripKind.Offset => "move edge", _ => "drag grip" }, p => res = Modify.DragGrip(p, id, grip, to));
                Report(res, "reshaped");
            }
            catch (ArgumentException ex) { Status(ex.Message); Log(ex.Message); }
        };
        Plan.GripPreview = (id, grip, to) => Modify.Preview(_doc.Project, id, grip, to);
        Plan.GripRemoved += (id, grip) =>
        {
            try
            {
                ModifyResult res = new();
                _doc.Edit("remove corner", p => res = Modify.RemoveCorner(p, id, grip.Index));
                Report(res, "removed a corner from");
            }
            catch (ArgumentException ex) { Status(ex.Message); Log(ex.Message); }
        };
        Plan.ModelMouseMove += m =>
        {
            _cursor = m;
            CoordText.Text = Pos(m);
            UpdateGhost();
        };
        Model3D.Picked += id => Select(id);
        SheetPane.ViewportSelected += _ => ShowProperties();
        SheetPane.ViewportMoved += (vid, to) =>
        {
            if (_sheetId is not { } sid) return;
            _doc.Edit("move view", p => p.Sheets.First(s => s.Id == sid).Viewports.First(v => v.Id == vid).Center = to);
            foreach (var i in CurrentSheet is { } sh ? SheetLayout.Issues(_doc, sh) : new()) Status(i);
        };
        Loaded += (_, _) => { Attach(new Document(SampleProject.House())); Plan.ZoomExtents(); StartSmoke(); QuietUpdateCheck(); };
        Log("Architecture 4D. Type a command (COMMANDS lists them) or use the ribbon.");
    }

    // ================================================================== document
    private void Attach(Document doc)
    {
        _doc.Changed -= OnChanged;
        _doc = doc;
        _doc.Changed += OnChanged;
        _doc.Linked = _civil; // the site plan draws the linked drawings as they are loaded
        _doc.RegenerateAll();
        _liveClashes.Clear();
        _clashWatch = _doc.Project.Issues.Count > 0;
        Plan.ClashMarks = ClashMarks;
        Plan.Underlay = CivilUnderlay;
        Plan.UnderlayLabels = CivilUnderlayLabels;
        _levelId = _doc.Project.Levels.OrderBy(l => l.Elevation).First().Id;
        LoadLinks();
        Plan.Selection.Clear();
        _sheetId = _doc.Project.Sheets.FirstOrDefault()?.Id;
        RefreshAll();
    }

    private void OnChanged(ChangeSet cs)
    {
        _doc.RegenerateAll();
        // undo replaces the project's objects: keep the loaded civil drawings with the live links
        for (int i = 0; i < _civil.Count; i++)
            if (_doc.Project.CivilLinks.FirstOrDefault(l => l.Id == _civil[i].link.Id) is { } live) _civil[i] = (live, _civil[i].data);
        CheckAfterEdit(cs);
        Plan.Selection.RemoveWhere(id => _doc.Project.Elements.All(e => e.Id != id));
        RefreshAll();
    }

    private void RefreshAll()
    {
        _refreshingLevels = true;
        LevelBox.ItemsSource = _doc.Project.Levels.OrderBy(l => l.Elevation).Select(l => l.Name).ToList();
        LevelBox.SelectedItem = _doc.Project.Level(_levelId)?.Name;
        _refreshingLevels = false;
        Plan.Show(_doc, _levelId);
        RefreshViewEditors();
        _model3DStale = true;
        if (ViewTabs.SelectedIndex == 1) Show3D();
        if (CurrentSheet == null) _sheetId = null;
        SheetPane.Show(_doc, CurrentSheet);
        BuildBrowser();
        ShowProperties();
        ProjectNameText.Text = (_doc.FilePath != null ? Path.GetFileNameWithoutExtension(_doc.FilePath) : _doc.Project.Name) + (_doc.IsDirty ? " *" : "");
        BtnUndo.IsEnabled = _doc.CanUndo; BtnUndo.ToolTip = _doc.UndoName is { } u ? "Undo " + u : "Undo";
        BtnRedo.IsEnabled = _doc.CanRedo; BtnRedo.ToolTip = _doc.RedoName is { } r ? "Redo " + r : "Redo";
    }

    private void Show3D()
    {
        if (!_model3DStale) return;
        Model3D.Show(_doc, _cloud, _civil);
        _model3DStale = false;
    }

    private Sheet? CurrentSheet => _sheetId is { } id ? _doc.Project.Sheets.FirstOrDefault(s => s.Id == id) : null;
    private bool OnSheet => ViewTabs.SelectedItem == SheetTab;

    private Level CurrentLevel => _doc.Project.Level(_levelId) ?? _doc.Project.Levels[0];

    // ================================================================== commands
    private void Ribbon_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string cmd }) Run(cmd, Array.Empty<string>());
    }

    private void CommandLine_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        var text = CommandLine.Text.Trim();
        CommandLine.Clear();
        if (text.Length == 0) { DimPlace(); return; }
        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Log("> " + text);
        if (_tool != null && (ToolValue(text) || AnnotateValue(text) || RoofValue(text))) return;
        var cmd = parts[0].ToUpperInvariant();
        Run(Aliases.TryGetValue(cmd, out var full) ? full : cmd, parts.Skip(1).ToArray());
    }

    /// <summary>Short forms typed on the command line.</summary>
    private static readonly Dictionary<string, string> Aliases = new()
    {
        ["MV"] = "MOVE", ["M"] = "MOVE", ["CO"] = "COPY", ["CP"] = "COPY", ["RO"] = "ROTATE", ["AL"] = "ALIGN", ["MM"] = "MIRROR", ["MI"] = "MIRROR",
        ["DI"] = "DIM", ["DLI"] = "DIM", ["DAL"] = "DIMALIGNED", ["TX"] = "TEXT", ["LE"] = "LEADER", ["TG"] = "TAG",
        ["LAYER"] = "LAYERS", ["WALKTHROUGH"] = "VIDEO", ["ANIMATION"] = "VIDEO", ["SEQUENCE"] = "BUILDVIDEO", ["FV"] = "FRAMINGVIEW", ["FRAMEVIEW"] = "FRAMINGVIEW", ["FRAMINGCUTLIST"] = "CUTLISTFRAMING", ["PIPE"] = "PIPECW", ["DUCT"] = "DUCTSA", ["WIRE"] = "CABLE", ["OUTLET"] = "RECEPTACLE", ["MEPCLASH"] = "MEPCHECK", ["SIZING"] = "MEPSIZE", ["MANUALJ"] = "HVACLOADS", ["LOADS"] = "HVACLOADS", ["HEATLOSS"] = "HVACLOADS", ["DESIGNCONDITIONS"] = "HVACDESIGN", ["AIRFLOW"] = "APPLYLOADS", ["PIPESIZE"] = "MEPSIZE", ["DUCTSIZE"] = "MEPSIZE", ["CIRCUITS"] = "AUTOCIRCUIT", ["PANELSCHED"] = "PANELSCHEDULE", ["LOADCALC"] = "PANELSCHEDULE", ["FITTINGS"] = "MEPCONNECTIONS", ["GUTTER"] = "GUTTERS", ["DOWNSPOUTS"] = "GUTTERS", ["LID"] = "STORMSCHEDULE", ["RB"] = "RAINBARREL", ["DETAIL"] = "DETAILS", ["DETAILLIBRARY"] = "DETAILS", ["BID"] = "BIDSCHEDULE", ["TAKEOFF"] = "BIDSCHEDULE", ["QUANTITIES"] = "BIDSCHEDULE", ["LAYERSTATE"] = "LAYERS", ["TITLEBLOCK"] = "SHEETTEMPLATE", ["PROJECTDATA"] = "SHEETFIELDS", ["PUBLISH"] = "BATCHPLOT", ["PLOTALL"] = "BATCHPLOT",
        ["PROJECTCENTER"] = "SETCENTER", ["PROJECTCENTRE"] = "SETCENTER", ["SITECENTER"] = "SETCENTER",
        ["PROJECTCOORDINATES"] = "COORDINATES", ["WORKINGPOINT"] = "COORDINATES", ["PROJECTLOCATION"] = "COORDINATES",
        ["AR"] = "ARRAY", ["SN"] = "SNAP", ["WA"] = "WALL", ["WB"] = "WALLBUILDER", ["A"] = "SELECT", ["LA"] = "LASSO", ["SA"] = "SELECTALL", ["DR"] = "DOOR", ["WN"] = "WINDOW",
    };

    private static readonly string[] Commands =
    {
        "MOVE", "COPY", "ROTATE", "MIRROR", "ALIGN", "ARRAY", "SNAP",
        "NEW", "OPEN", "SAVE", "SAVEAS", "SAMPLE", "EXPORTGLB", "EXPORTOBJ", "EXPORTIFC", "IMPORTIFC", "IFCPLACE", "UNDO", "REDO", "DELETE",
        "WALL", "DOOR", "WINDOW", "COMPONENT", "COLUMN", "SCOLUMN", "BEAM", "FLOOR", "CEILING", "ROOF", "ROOFWALLS", "ROOFEDGE", "COURTYARD", "DORMER", "STAIR", "ROOM", "ROOMS", "ROOMRECT", "LEVEL", "GRID",
        "LIGHT", "PLUMBING", "CASEWORK", "UPPERS", "FURNITURE", "CREATOR", "OPENINGCREATOR", "DOORCREATOR", "WINDOWCREATOR", "STOREFRONT",
        "TREE", "SHRUB", "GROUNDCOVER", "PLANT", "BOULDER", "PLANTROW", "MASSPLANT", "LAWN", "BED", "PAVING", "GRAVEL", "PATH", "PLANTSCHEDULE", "RAINBARREL", "CISTERN", "RAINGARDEN", "STORMSCHEDULE", "GUTTERS", "PLANTMODELS", "WATER", "EXPORTUNREAL",
        "TERRAIN", "TERRAINIMPORT", "PAD", "SPOT", "SLOPEARROW", "EARTHWORK", "SPRAY", "ROTOR", "BUBBLER", "HEADLAYOUT", "TREEBUBBLERS",
        "LATERAL", "MAINLINE", "DRIPLINE", "VALVE", "CONTROLLER", "BACKFLOW", "SIZEPIPES", "IRRIGATIONSCHEDULE",
        "COORDINATES", "SETCENTER", "ZOOMCENTER", "WPSECTION",
        "LAYERS", "NEWELEVATIONS", "VIDEO", "BUILDVIDEO", "FRAMINGVIEW", "CUTLISTFRAMING", "PIPECW", "PIPEHW", "PIPESAN", "PIPEVENT", "PIPEGAS", "DUCTSA", "DUCTRA", "DUCTEA", "CABLE", "CONDUIT", "RECEPTACLE", "GFCI", "SWITCH", "SWITCH3", "JBOX", "PANEL", "WATERHEATER", "TANKLESS", "FURNACE", "AIRHANDLER", "CONDENSER", "DIFFUSER", "RETURNGRILLE", "EXHAUSTFAN", "THERMOSTAT", "FLOORDRAIN", "CLEANOUT", "HOSEBIBB", "GASMETER", "MEPCONNECTIONS", "MEPCHECK", "HVACDESIGN", "HVACLOADS", "APPLYLOADS", "LOADSHEET", "MEPSIZE", "RESIZEMEP", "AUTOCIRCUIT", "PANELSCHEDULE", "PANELSHEET", "DETAILS", "WALLDETAIL", "EXPORTDETAIL", "DETAILSHEET", "BIDSCHEDULE", "BIDSHEET", "SHEETDESIGNER", "SHEETTEMPLATE", "SHEETFIELDS", "REVISIONS", "SHEETNUMBER", "SCALEBAR", "SAVETEMPLATE", "EXPORTSTANDARDS", "IMPORTSTANDARDS", "PLOTSHEET", "BATCHPLOT", "NORTHARROW", "CAPTURE",
        "DOORSCHEDULE", "WINDOWSCHEDULE", "ROOMSCHEDULE", "LIGHTSCHEDULE", "FURNSCHEDULE", "CUTLIST", "FRAMING", "SHOWFRAMING", "WALLBUILDER", "WALLSECTION", "PAINT",
        "CLOUD", "CLOUDCLEAR", "FITWALL", "RENDER", "SUN", "PLAN", "3D", "ZOOMEXT",
        "SHEET", "SHEETSET", "SITEPLAN", "PLACEVIEW", "PLACESCHEDULE", "EXPORTPDF", "DELETESHEET",
        "DIM", "DIMALIGNED", "TEXT", "LEADER", "TAG", "ELEVATIONS", "PLACEELEVATION", "SECTION",
        "LINKCAD", "LINKCIVIL", "ALIGNCIVIL", "CIVILUNITS", "REFRESHCIVIL", "UNLINKCIVIL", "CIVILVIS", "PUBLISHCIVIL", "CLASH", "ISSUES", "AUDIT", "COMMANDS", "ABOUT",
        "HELP", "SUGGEST", "REPORTPROBLEM", "CHECKUPDATES", "LICENCE", "WHATSNEW",
        "SELECT", "SELECTBOX", "LASSO", "SELECTSIMILAR", "SELECTALL", "SELECTNONE",
    };

    private void Run(string cmd, string[] args)
    {
        try
        {
            switch (cmd)
            {
                case "NEW": if (ConfirmDiscard()) Attach(new Document(Project.CreateNew())); break;
                case "SAMPLE": if (ConfirmDiscard()) { Attach(new Document(SampleProject.House())); Plan.ZoomExtents(); } break;
                case "OPEN": OpenProject(); break;
                case "SAVE": SaveProject(false); break;
                case "SAVEAS": SaveProject(true); break;
                case "EXPORTGLB": Export("glTF binary (*.glb)|*.glb", ".glb", p => File.WriteAllBytes(p, GltfExporter.ToGlb(Scene.From(_doc)))); break;
                case "EXPORTOBJ":
                    Export("Wavefront OBJ (*.obj)|*.obj", ".obj", p =>
                    {
                        var mtl = Path.ChangeExtension(Path.GetFileName(p), ".mtl");
                        var (obj, m) = ObjExporter.Write(Scene.From(_doc), mtl);
                        File.WriteAllText(p, obj);
                        File.WriteAllText(Path.Combine(Path.GetDirectoryName(p)!, mtl), m);
                    });
                    break;
                case "EXPORTIFC":
                    Export("IFC4 (*.ifc)|*.ifc", ".ifc", p =>
                    {
                        File.WriteAllText(p, IfcExporter.Export(_doc, Environment.UserName));
                        foreach (var l in IfcExporter.Losses) Log("  IFC note: " + l);
                    });
                    break;
                case "UNDO": if (_doc.Undo() is { } u) Log(u.Action); break;
                case "REDO": if (_doc.Redo() is { } r) Log(r.Action); break;
                case "DELETE": DeleteSelection(); break;

                case "MOVE": case "COPY":
                    if (!NeedSelection(cmd)) break;
                    StartModify(cmd, $"Click the base point, then where it goes (or type a distance along the cursor). {(cmd == "COPY" ? "Each click makes another copy; " : "")}Shift holds 0/90°.");
                    break;
                case "ARRAY":
                    if (!NeedSelection(cmd)) break;
                    _arrayCount = args.Length > 0 && int.TryParse(args[0], out var nArr) ? nArr : 3;
                    StartModify(cmd, $"Click the base point, then where the first of {_arrayCount} copies goes (ARRAY n sets how many).");
                    break;
                case "ROTATE":
                    if (!NeedSelection(cmd)) break;
                    StartModify(cmd, "Click the centre of rotation, then a start direction and an end direction (or type an angle, counter-clockwise).");
                    break;
                case "MIRROR":
                    if (!NeedSelection(cmd)) break;
                    _mirrorCopy = !(args.Length > 0 && args[0].Equals("move", StringComparison.OrdinalIgnoreCase));
                    StartModify(cmd, $"Click two points on the mirror axis{(_mirrorCopy ? " (the original stays; MIRROR MOVE mirrors in place)" : "")}. Shift holds 0/90°.");
                    break;
                case "ALIGN":
                    StartTool(cmd, "Click the line to align to, then the line of each element to bring onto it. Esc to finish.", null);
                    Plan.Snapping = false;
                    break;
                case "SNAP":
                    Plan.Snapper.Enabled = args.Length > 0 ? args[0].Equals("on", StringComparison.OrdinalIgnoreCase) : !Plan.Snapper.Enabled;
                    Log($"Snapping {(Plan.Snapper.Enabled ? "on" : "off")} (F3 toggles; Shift holds 0/90°).");
                    Status($"Snapping {(Plan.Snapper.Enabled ? "on" : "off")}");
                    break;

                case "WALL": StartTool(cmd, "Click the start of the wall, then each corner. Esc or right-click to finish.",
                    Assemblies(Category.Walls), rubber: true); break;
                case "DOOR": StartTool(cmd, "Click on a wall to place the door.", FamilyTypes(Category.Doors)); break;
                case "WINDOW": StartTool(cmd, "Click on a wall to place the window.", FamilyTypes(Category.Windows)); break;
                case "COMPONENT": StartTool(cmd, "Click to place. Set rotation in Properties.", FamilyTypes(null)); break;
                case "COLUMN": case "SCOLUMN": StartTool(cmd, "Click to place the column.", FamilyTypes(Category.Columns)); break;
                case "LIGHT": StartTool(cmd, "Click to place the fixture (on the ceiling for ceiling types).", FamilyTypes(Category.LightingFixtures)); break;
                case "PLUMBING": StartTool(cmd, "Click to place the fixture.", FamilyTypes(Category.PlumbingFixtures)); break;
                case "FURNITURE": StartTool(cmd, "Click to place.", FamilyTypes(Category.Furniture).Concat(FamilyTypes(Category.Casework)).Concat(FamilyTypes(Category.SpecialtyEquipment)).ToList()); break;
                case "BEAM": StartTool(cmd, "Click the two ends of the beam.", null, rubber: true); break;
                case "GRID": StartTool(cmd, "Click the two ends of the grid line.", null, rubber: true); break;
                case "FLOOR": StartTool(cmd, "Click two opposite corners.", Assemblies(Category.Floors), rubber: true, rect: true); break;
                case "CEILING": StartTool(cmd, "Click two opposite corners.", Assemblies(Category.Ceilings), rubber: true, rect: true); break;
                case "ROOF": StartTool(cmd, "Click two opposite corners of the footprint (the wall line).", Assemblies(Category.Roofs), rubber: true, rect: true); break;
                case "ROOM":
                    StartTool(cmd, "Click inside a space enclosed by walls. The room follows the walls when they move. Esc to finish.", null);
                    Plan.Snapping = false; // a click inside the space, not on a wall
                    break;
                case "ROOFWALLS":
                {
                    var lvl = CurrentLevel;
                    var outline = RoomFinder.Outline(_doc.Project, lvl.Id);
                    if (outline == null) { Log("The walls on this level do not close, so there is no outline to roof. Draw the roof by corners (ROOF)."); break; }
                    var shape = args.Length > 0 && Enum.TryParse<RoofShape>(args[0], true, out var sh) ? sh : RoofShape.Hip;
                    _doc.Edit("roof on walls", p =>
                    {
                        var top = p.LevelAbove(lvl.Id);
                        var wallTop = p.Elements.OfType<Wall>().Where(w => w.LevelId == lvl.Id).Select(w => w.ResolvedHeight(p) + w.BaseOffset).DefaultIfEmpty(9).Max();
                        p.Elements.Add(new Roof { Name = "Roof", LevelId = (top ?? lvl).Id, BaseOffset = top == null ? wallTop : 0, Footprint = outline, Shape = shape });
                    });
                    Log($"{shape.ToString().ToLowerInvariant()} roof on the {outline.Count}-sided outline of the {lvl.Name} walls (ROOFWALLS gable|hip|shed|flat chooses the shape)");
                    break;
                }
                case "ROOMS":
                {
                    var made = new List<string>();
                    _doc.Edit("rooms from walls", p => made = RoomFinder.PlaceAll(p, CurrentLevel.Id).Select(r => r.Mark ?? "").ToList());
                    Log(made.Count == 0 ? "Every enclosed space on this level already has a room." : $"placed rooms {string.Join(", ", made)}");
                    break;
                }
                case "ROOMRECT": StartTool(cmd, "Click two opposite corners of the room.", null, rubber: true, rect: true); break;
                case "STAIR": StartTool(cmd, "Click the foot of the stair, then a point in the direction of travel.", null, rubber: true); break;
                case "CASEWORK": StartTool(cmd, "Click the two ends of the run, with the wall on your left.", null, rubber: true); break;
                case "UPPERS": StartTool(cmd, "Click the two ends of the run, with the wall on your left.", null, rubber: true); break;
                case "FITWALL":
                    if (_cloud.Count == 0) { Log("Load a scan first (CLOUD)."); break; }
                    StartTool(cmd, "Click two points along the scanned wall face.", Assemblies(Category.Walls), rubber: true);
                    break;
                case "LEVEL": AddLevel(args); break;

                case "DOORSCHEDULE": ShowSchedule(Schedules.Openings(_doc, Category.Doors)); break;
                case "WINDOWSCHEDULE": ShowSchedule(Schedules.Openings(_doc, Category.Windows)); break;
                case "ROOMSCHEDULE": ShowSchedule(Schedules.Rooms(_doc)); break;
                case "LIGHTSCHEDULE": ShowSchedule(Schedules.Lighting(_doc)); break;
                case "FURNSCHEDULE": ShowSchedule(Schedules.Furniture(_doc)); break;
                case "CUTLIST": ShowSchedule(Schedules.CaseworkCutList(_doc)); break;
                case "FRAMING": ShowSchedule(Schedules.FramingTakeoff(_doc)); break;
                case "SHOWFRAMING": ToggleFraming(); break;
                case "WALLBUILDER": OpenWallBuilder(); break;
                case "WALLSECTION": OpenWallSection(); break;
                case "CLASH": CheckClashes(); break;
                case "ISSUES": ShowIssues(); break;
                case "PAINT": ShowSchedule(Schedules.WallsAndPaint(_doc)); break;
                case "CREATOR": new FurnitureCreatorWindow(this, _doc).ShowDialog(); break;
                case "OPENINGCREATOR": OpenOpeningCreator(); break;
                case "DOORCREATOR": OpenOpeningCreator(Core.Openings.OpeningKind.Door); break;
                case "STOREFRONT": RunStorefront(); break;
                case "TREE": case "SHRUB": case "GROUNDCOVER": case "PLANT": case "BOULDER": case "PLANTROW": case "MASSPLANT":
                case "LAWN": case "BED": case "PAVING": case "GRAVEL": case "PATH": case "PLANTSCHEDULE": case "RAINBARREL": case "CISTERN": case "RAINGARDEN": case "STORMSCHEDULE": case "GUTTERS": case "PLANTMODELS": case "WATER": case "EXPORTUNREAL": RunLandscape(cmd); break;
                case "TERRAIN": case "TERRAINIMPORT": case "PAD": case "SPOT": case "SLOPEARROW": case "EARTHWORK": case "SPRAY": case "ROTOR":
                case "BUBBLER": case "HEADLAYOUT": case "TREEBUBBLERS": case "LATERAL": case "MAINLINE": case "DRIPLINE": case "VALVE":
                case "CONTROLLER": case "BACKFLOW": case "SIZEPIPES": case "IRRIGATIONSCHEDULE": RunGrading(cmd); break;
                case "LAYERS": RunLayers(args); break;
                case "PIPECW": case "PIPEHW": case "PIPESAN": case "PIPEVENT": case "PIPEGAS": case "DUCTSA": case "DUCTRA": case "DUCTEA": case "CABLE": case "CONDUIT": case "RECEPTACLE": case "GFCI": case "SWITCH": case "SWITCH3": case "JBOX": case "PANEL": case "WATERHEATER": case "TANKLESS": case "FURNACE": case "AIRHANDLER": case "CONDENSER": case "DIFFUSER": case "RETURNGRILLE": case "EXHAUSTFAN": case "THERMOSTAT": case "FLOORDRAIN": case "CLEANOUT": case "HOSEBIBB": case "GASMETER": case "MEPCONNECTIONS": case "MEPCHECK": case "HVACDESIGN": case "HVACLOADS": case "APPLYLOADS": case "LOADSHEET": case "MEPSIZE": case "RESIZEMEP": case "AUTOCIRCUIT": case "PANELSCHEDULE": case "PANELSHEET": RunMep(cmd); break;
                case "NEWELEVATIONS": NewElevations(); break;
                case "VIDEO": case "BUILDVIDEO": new WalkthroughWindow(this).Show(); break;
                case "FRAMINGVIEW": OpenFramingView(); break;
                case "CUTLISTFRAMING": ShowSchedule(Core.Schedules.Schedules.FramingCutList(_doc)); break;
                case "DETAILS": case "WALLDETAIL": case "EXPORTDETAIL": case "DETAILSHEET": case "BIDSCHEDULE": case "BIDSHEET": RunDetails(cmd, args); break;
                case "COORDINATES": case "SETCENTER": case "ZOOMCENTER": case "WPSECTION": RunCoordinates(cmd, args); break;
                case "SHEETDESIGNER": case "SHEETTEMPLATE": case "SHEETFIELDS": case "REVISIONS": case "SHEETNUMBER": case "SCALEBAR":
                case "SAVETEMPLATE": case "EXPORTSTANDARDS": case "IMPORTSTANDARDS": case "PLOTSHEET": case "BATCHPLOT": RunSheetSystem(cmd, args); break;
                case "NORTHARROW": NorthArrow(args); break;
                case "WINDOWCREATOR": OpenOpeningCreator(Core.Openings.OpeningKind.Window); break;
                case "CAPTURE":
                    if (_scanPoints.Count == 0) { Log("Load a scan first (CLOUD). Without one, use the door and window creator to model it by hand."); break; }
                    StartTool(cmd, "Click the wall the door or window is in.", null);
                    break;

                case "CLOUD": LoadCloud(); break;
                case "CLOUDCLEAR": _cloud = Array.Empty<Vec3>(); _scanPoints = Array.Empty<ScanPoint>(); _scanId = null; Plan.ShowCloud(_cloud); _model3DStale = true; if (ViewTabs.SelectedIndex == 1) Show3D(); break;
                case "RENDER": case "SUN": new RenderWindow(this, _doc).ShowDialog(); break;
                case "PLAN": ViewTabs.SelectedIndex = 0; break;
                case "3D": ViewTabs.SelectedIndex = 1; break;
                case "ZOOMEXT": if (ViewTabs.SelectedIndex == 0) Plan.ZoomExtents(); else if (OnSheet) SheetPane.Fit(); else Model3D.ZoomExtents(_doc); break;

                case "SHEET": NewSheet(args); break;
                case "SHEETSET": SheetSet(args); break;
                case "DIM": case "DIMALIGNED": case "TEXT": case "LEADER": case "TAG":
                case "ELEVATIONS": case "PLACEELEVATION": case "SECTION":
                    StartAnnotate(cmd, args); break;
                case "ROOFEDGE": case "COURTYARD": case "DORMER": StartRoofTool(cmd, args); break;
                case "PLACEVIEW": PlaceView(args); break;
                case "PLACESCHEDULE": PlaceSchedule(args); break;
                case "EXPORTPDF": ExportPdf(); break;
                case "DELETESHEET":
                    if (CurrentSheet is not { } gone) { Log("No sheet is open."); break; }
                    _doc.Edit($"delete sheet {gone.Number}", p => p.Sheets.RemoveAll(s => s.Id == gone.Id));
                    _sheetId = _doc.Project.Sheets.FirstOrDefault()?.Id;
                    RefreshAll();
                    Log($"deleted sheet {gone.Number}");
                    break;

                case "LINKCAD": ShowLinkCadMenu(); break;
                case "ALIGNCIVIL": StartAlignCivil(); break;
                case "IMPORTIFC": ImportIfc(args.Length > 0 ? string.Join(' ', args) : null); break;
                case "IFCPLACE": StartIfcPlace(); break;
                case "SITEPLAN": SitePlanSheet(); break;
                case "CIVILUNITS": CivilUnits(args); break;
                case "LINKCIVIL": LinkCivil(); break;
                case "UNLINKCIVIL": UnlinkCivil(args.Length > 0 ? string.Join(' ', args) : null); break;
                case "CIVILVIS": ToggleCivil(args.Length > 0 ? string.Join(' ', args) : null); break;
                case "REFRESHCIVIL": RefreshCivil(); break;
                case "PUBLISHCIVIL": PublishCivil(); break;
                case "AUDIT":
                    ShowTable("Audit Log", new[] { "Revision", "When (UTC)", "Author", "Action", "Added", "Modified", "Removed" },
                        _doc.Project.Audit.AsEnumerable().Reverse().Select(a => new[] { a.Revision.ToString(), a.Utc.ToString("u"), a.Author, a.Action, a.Added.ToString(), a.Modified.ToString(), a.Removed.ToString() }), Array.Empty<string>());
                    break;
                case "COMMANDS": Log(string.Join("  ", Commands)); break;
                case "ABOUT": MessageBox.Show(this, AboutText(), "About Architecture 4D", MessageBoxButton.OK, MessageBoxImage.Information); break;
                case "HELP": ShowHelp(args.Length > 0 ? args[0].ToUpperInvariant() : null); break;
                case "SUGGEST": ShowFeedback(Core.Licensing.FeedbackKind.Suggestion); break;
                case "REPORTPROBLEM": ShowFeedback(Core.Licensing.FeedbackKind.Problem); break;
                case "CHECKUPDATES": ShowUpdates(checkNow: true); break;
                case "LICENCE": ShowUpdates(checkNow: false); break;
                case "WHATSNEW": ShowWhatsNew(); break;
                case "SELECT": case "SELECTBOX": case "LASSO": case "SELECTSIMILAR": case "SELECTALL": case "SELECTNONE": RunSelect(cmd); break;
                default: Log($"Unknown command '{cmd}'. Type COMMANDS for the list."); break;
            }
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or ArgumentException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            Log($"{cmd}: {e.Message}");
            Status(e.Message);
        }
    }

    // ================================================================== tools
    private void StartTool(string tool, string prompt, List<TypeChoice>? types, bool rubber = false, bool rect = false)
    {
        _tool = tool;
        Plan.Picks.Clear();
        Plan.RubberBand = rubber;
        Plan.RubberRectangle = rect;
        Plan.Snapping = true;
        Plan.SnapFrom = null;
        Plan.SnapIgnore.Clear();
        Plan.TempDims.Clear();
        Plan.Grips.Clear();
        Plan.CancelGrip();
        ViewTabs.SelectedIndex = 0;
        TypeLabel.Text = types == null ? "Type" : $"Type — {tool.ToLowerInvariant()}";
        TypeSelector.ItemsSource = types;
        if (types is { Count: > 0 } && TypeSelector.SelectedIndex < 0) TypeSelector.SelectedIndex = 0;
        ShowToolOptions(tool);
        Status(prompt);
        Log(tool + ": " + prompt);
        Plan.Focus();
    }

    /// <summary>Pre-selects a family in the type selector, for the browser and the furniture creator.</summary>
    internal void StartPlacing(string family)
    {
        Run("COMPONENT", Array.Empty<string>());
        if (TypeSelector.ItemsSource is List<TypeChoice> list && list.FindIndex(c => c.Family == family) is var i and >= 0)
            TypeSelector.SelectedIndex = i;
    }

    /// <summary>Starts the door or window tool with a family's type chosen, for the creator.</summary>
    internal void StartPlacingOpening(string family, string type)
    {
        var fam = _doc.Project.Library.Find(family);
        Run(fam?.Category == Category.Windows ? "WINDOW" : "DOOR", Array.Empty<string>());
        if (TypeSelector.ItemsSource is List<TypeChoice> list && list.FindIndex(c => c.Family == family && c.Type == type) is var i and >= 0)
            TypeSelector.SelectedIndex = i;
    }

    /// <summary>The creator: on the selected creator-made door or window if there is one, else a new design.</summary>
    /// <summary>The creator for the selected door or window, or a new one (of the kind asked for).</summary>
    private void OpenOpeningCreator(Core.Openings.OpeningKind? kind = null)
    {
        var selected = Plan.Selection.Count == 1 ? _doc.Project.Find(Plan.Selection.First()) as FamilyInstance : null;
        if (kind != null && selected != null && _doc.Project.Library.Find(selected.Family)?.Category != (kind == Core.Openings.OpeningKind.Door ? Category.Doors : Category.Windows))
            selected = null;
        if (kind != null && selected == null) { DoorWindowCreatorWindow.NewOf(this, _doc, kind.Value).ShowDialog(); return; }
        var fam = selected != null ? _doc.Project.Library.Find(selected.Family) : null;
        if (fam?.Assembly != null)
        {
            var own = _doc.Project.Families.FirstOrDefault(f => f.Name == fam.Name) ?? fam;
            DoorWindowCreatorWindow.Edit(this, _doc, own, selected).ShowDialog();
        }
        else
        {
            if (selected != null && fam != null && fam.Category is Category.Doors or Category.Windows)
                Log($"{fam.Name} is a library component, not made in the creator; starting a new design.");
            DoorWindowCreatorWindow.New(this, _doc).ShowDialog();
        }
    }

    private void EndTool()
    {
        _tool = null;
        Plan.PicksOutline = false;
        ShowToolOptions(null);
        Plan.Picks.Clear();
        Plan.RubberBand = false;
        Plan.Snapping = false;
        Plan.SnapFrom = null;
        Plan.SnapIgnore.Clear();
        Plan.Ghost.Clear();
        Plan.Highlight = null;
        Plan.Preview = null;
        _dimRefs.Clear();
        _dimPlacing = false;
        _tagElement = null;
        _alignRef = null;
        _ghostSource.Clear();
        Plan.InvalidateVisual();
        TypeSelector.ItemsSource = null;
        TypeLabel.Text = "Type";
        Status("Ready");
        ShowProperties();
    }

    private List<TypeChoice> Assemblies(Category cat) =>
        _doc.Project.Assemblies.Where(a => a.Category == cat).Select(a => new TypeChoice(a.Name, Assembly: a.Name)).ToList();

    private List<TypeChoice> FamilyTypes(Category? cat) =>
        (cat == null ? _doc.Project.Library.All.Where(f => f.Host == null) : _doc.Project.Library.InCategory(cat.Value))
            .OrderBy(f => f.Name)
            .SelectMany(f => f.Types.Keys.Select(t => new TypeChoice($"{f.Name} : {t}", Family: f.Name, Type: t)))
            .ToList();

    private TypeChoice? Chosen => TypeSelector.SelectedItem as TypeChoice;

    private void OnPlanClick(Vec2 m, MouseButton button, ModifierKeys mods)
    {
        if (button == MouseButton.Right) { if (_tool != null && !MepFinish() && !LandscapeFinish() && !GradingFinish() && !DimPlace()) EndTool(); return; }
        if (button != MouseButton.Left) return;
        if (_tool == null)
        {
            if (Plan.TempDimAt(Plan.ToScreen(m)) is { } dim) { EditTempDim(dim, Plan.ToScreen(m)); return; }
            var hit = Plan.HitTest(Plan.ToScreen(m));
            if ((mods & ModifierKeys.Control) == 0) Plan.Selection.Clear();
            if (hit is { } hid) Plan.Selection.Add(hid);
            Plan.InvalidateVisual();
            ShowProperties();
            return;
        }

        if (MepClick(m) || AnnotateClick(m) || RoofClick(m) || AlignCivilClick(m) || IfcPlaceClick(m) || StorefrontClick(m) || LandscapeClick(m) || GradingClick(m) || CoordinatesClick(m)) return;
        var lvl = CurrentLevel;
        var picks = Plan.Picks;
        switch (_tool)
        {
            case "WALL":
                if (picks.Count > 0 && Chosen?.Assembly is { } asm && picks[^1].DistanceTo(m) > 1.0 / 48)
                {
                    var start = picks[^1];
                    var line = _wallLocation;
                    _doc.Edit("draw wall", p => p.Elements.Add(new Wall { Name = "Wall", LevelId = lvl.Id, Start = start, End = m, Assembly = asm, LocationLine = line, TopLevelId = p.LevelAbove(lvl.Id)?.Id }));
                }
                picks.Add(m);
                break;

            case "CAPTURE":
            {
                var (wall, _) = NearestWall(m, lvl.Id);
                if (wall == null) { Status("Click on a wall."); return; }
                EndTool();
                var scan = _scanId is { } sid ? _doc.Project.Scans.FirstOrDefault(s => s.Id == sid) : null;
                DoorWindowCreatorWindow.Capture(this, _doc, wall, _scanPoints, scan).ShowDialog();
                break;
            }

            case "DOOR": case "WINDOW":
            {
                if (Chosen is not { Family: { } fam, Type: { } type }) return;
                var (wall, along) = NearestWall(m, lvl.Id);
                if (wall == null) { Status("Click on a wall."); return; }
                _doc.Edit($"place {fam}", p =>
                {
                    var fi = FamilyInstance.Create(p, fam, type);
                    fi.LevelId = lvl.Id; fi.HostId = wall.Id; fi.OffsetAlongHost = along;
                    fi.Mark = NextMark(p, fi.Category);
                    p.Elements.Add(fi);
                });
                break;
            }

            case "COMPONENT": case "COLUMN": case "SCOLUMN": case "LIGHT": case "PLUMBING": case "FURNITURE":
            {
                if (Chosen is not { Family: { } fam, Type: { } type }) return;
                _doc.Edit($"place {fam}", p =>
                {
                    var fi = FamilyInstance.Create(p, fam, type);
                    fi.LevelId = lvl.Id;
                    // ceiling fixtures go at the room's ceiling height; everything else on the floor
                    double z = fi.Category == Category.LightingFixtures && !fam.Contains("Sconce") ? CeilingHeightAt(p, m, lvl) : 0;
                    fi.Location = m.At(z);
                    if (fi.Category == Category.Columns) fi.TopLevelId = p.LevelAbove(lvl.Id)?.Id;
                    if (fi.Category is Category.LightingFixtures or Category.PlumbingFixtures) fi.Mark = NextMark(p, fi.Category);
                    p.Elements.Add(fi);
                });
                break;
            }

            case "MOVE": case "COPY": case "ARRAY":
                if (picks.Count == 0)
                {
                    picks.Add(m);
                    Plan.SnapIgnore.UnionWith(_modifying);
                    Plan.RubberBand = true;
                    Status(_tool == "MOVE" ? "Click where the base point goes, or type a distance." : "Click where the copy goes, or type a distance.");
                    break;
                }
                FinishMove(m - picks[0]);
                return;

            case "MIRROR":
                if (picks.Count == 0)
                {
                    picks.Add(m);
                    Plan.RubberBand = true;
                    Status("Click the second point on the axis.");
                    break;
                }
                if (m.DistanceTo(picks[0]) < 1e-6) return;
                FinishMirror(new Seg2(picks[0], m));
                return;

            case "ROTATE":
                if (picks.Count == 0)
                {
                    picks.Add(m);
                    Plan.SnapFrom = m;
                    Plan.RubberBand = true;
                    Status("Click the start direction, or type an angle (counter-clockwise).");
                    break;
                }
                if (picks.Count == 1)
                {
                    if (m.DistanceTo(picks[0]) < 1e-6) return;
                    picks.Add(m);
                    Status("Click the end direction, or type an angle.");
                    break;
                }
                FinishRotate(RotateAngle(m));
                return;

            case "ALIGN":
            {
                double tol = Plan.ModelUnits(8);
                if (_alignRef == null)
                {
                    _alignRef = Modify.NearestLine(_doc, lvl.Id, m, tol);
                    if (_alignRef == null) { Status("Click on a line: a wall face or centreline, a grid line, an edge."); return; }
                    Plan.Highlight = _alignRef.Value.seg;
                    Status($"Aligning to the {_alignRef.Value.what}. Click the line on the element to move onto it.");
                    break;
                }
                // the line under the cursor on another element, preferring one parallel to the reference
                var refId = _alignRef.Value.id;
                var near = Modify.Lines(_doc, lvl.Id)
                    .Where(l => l.id != refId && l.seg.DistanceTo(m) < tol)
                    .OrderBy(l => Seg2.Parallel(l.seg, _alignRef.Value.seg) ? 0 : 1).ThenBy(l => l.seg.DistanceTo(m))
                    .ToList();
                if (near.Count == 0) { Status("Click on a line of the element to move."); return; }
                var target = near[0];
                var refLine = _alignRef.Value.seg;
                ModifyResult res = new();
                _doc.Edit("align", p => res = Modify.Align(p, refLine, target.id, target.seg));
                Report(res, "aligned");
                break;
            }

            case "ROOM":
                try
                {
                    string mark = "";
                    _doc.Edit("place room", p => mark = RoomFinder.Place(p, lvl.Id, m).Mark ?? "");
                    var placed = _doc.Project.Elements.OfType<Room>().First(r => r.Mark == mark && r.LevelId == lvl.Id);
                    Log($"room {mark}: {Polygon.Area(placed.Boundary):0.#} SF");
                }
                catch (ArgumentException ex) { Status(ex.Message); Log(ex.Message); }
                break;
            case "BEAM": case "GRID": case "FLOOR": case "CEILING": case "ROOF": case "ROOMRECT": case "STAIR": case "CASEWORK": case "UPPERS": case "FITWALL":
                if (picks.Count == 0) { picks.Add(m); break; }
                var a = picks[0];
                if (a.DistanceTo(m) < 0.25) return;
                FinishTwoPointTool(_tool, a, m, lvl);
                picks.Clear();
                break;
        }
        Plan.InvalidateVisual();
    }

    // ================================================================== modify
    private int _arrayCount = 3;
    private bool _mirrorCopy = true;

    private void FinishMirror(Seg2 axis)
    {
        var ids = _modifying.ToList();
        ModifyResult res = new();
        bool copy = _mirrorCopy;
        _doc.Edit($"mirror {ids.Count} element(s)", p => res = Modify.Mirror(p, ids, axis, copy));
        Report(res, copy ? "mirrored a copy of" : "mirrored");
        EndTool();
    }

    private bool NeedSelection(string cmd)
    {
        if (Plan.Selection.Count > 0) return true;
        Log($"{cmd}: select what to {cmd.ToLowerInvariant()} first (click, Ctrl+click for more), then run {cmd} again.");
        Status("Select elements first.");
        return false;
    }

    private void StartModify(string cmd, string prompt)
    {
        _modifying = Plan.Selection.ToHashSet();
        StartTool(cmd, prompt, null);
        _ghostSource = new List<PlanCurve>();
        foreach (var (e, g) in _doc.All())
            if (_modifying.Contains(e.Id) || e is FamilyInstance { HostId: { } h } && _modifying.Contains(h))
                _ghostSource.AddRange(g.Plan);
        foreach (var gl in _doc.Project.Grids.Where(g => _modifying.Contains(g.Id)))
            _ghostSource.Add(new PlanCurve(new[] { gl.Start, gl.End }, false, PlanStyle.Hidden));
    }

    /// <summary>The preview of a move, copy or rotate, following the cursor.</summary>
    private void UpdateGhost()
    {
        if (_tool == "DIM") { UpdateDimPreview(); return; }
        if (_tool == "MIRROR" && Plan.Picks.Count == 1)
        {
            Plan.Ghost.Clear();
            if (_cursor.DistanceTo(Plan.Picks[0]) < 1e-6) return;
            var mi = new Mirror2(Plan.Picks[0], _cursor);
            foreach (var c in _ghostSource) Plan.Ghost.Add(c with { Points = c.Points.Select(mi.Apply).ToList() });
            return;
        }
        if (_tool is not ("MOVE" or "COPY" or "ARRAY" or "ROTATE") || Plan.Picks.Count == 0) return;
        Rigid2? t = _tool == "ROTATE"
            ? Plan.Picks.Count >= 2 ? Rigid2.Rotation(Plan.Picks[0], RotateAngle(_cursor)) : null
            : Rigid2.Translation(_cursor - Plan.Picks[0]);
        Plan.Ghost.Clear();
        if (t is not { } tr) return;
        int n = _tool == "ARRAY" ? _arrayCount : 1;
        for (int k = 1; k <= n; k++)
        {
            var step = new Rigid2(tr.Center, tr.Degrees * k, tr.Offset * k);
            foreach (var c in _ghostSource) Plan.Ghost.Add(c with { Points = c.Points.Select(step.Apply).ToList() });
        }
    }

    private double RotateAngle(Vec2 m)
    {
        var c = Plan.Picks[0];
        var a = Plan.Picks[1] - c; var b = m - c;
        double deg = (Math.Atan2(b.Y, b.X) - Math.Atan2(a.Y, a.X)) * 180 / Math.PI;
        while (deg <= -180) deg += 360;
        while (deg > 180) deg -= 360;
        return deg;
    }

    /// <summary>A value typed on the command line while a modify tool waits for a pick.</summary>
    private bool ToolValue(string text)
    {
        var picks = Plan.Picks;
        switch (_tool)
        {
            case "MOVE" or "COPY" or "ARRAY" when picks.Count == 1:
            {
                if (!Length.TryParse(text, _doc.Project.Units, out double d)) return false;
                var dir = (_cursor - picks[0]).Normalized();
                if (dir.Length < 0.5) { Status("Point the cursor the way to move, then type the distance."); return true; }
                FinishMove(dir * d);
                return true;
            }
            case "ROTATE" when picks.Count >= 1:
            {
                if (!double.TryParse(text.TrimEnd('°'), NumberStyles.Float, CultureInfo.InvariantCulture, out double deg)) return false;
                FinishRotate(deg);
                return true;
            }
            case "WALL" or "BEAM" or "GRID" or "STAIR" or "CASEWORK" or "UPPERS" when picks.Count >= 1:
            {
                // a typed length along the cursor direction finishes the segment
                if (!Length.TryParse(text, _doc.Project.Units, out double d) || d <= 0) return false;
                var dir = (_cursor - picks[^1]).Normalized();
                if (dir.Length < 0.5) { Status("Point the cursor the way to draw, then type the length."); return true; }
                OnPlanClick(picks[^1] + dir * d, MouseButton.Left, ModifierKeys.None);
                return true;
            }
        }
        return false;
    }

    private void FinishMove(Vec2 delta)
    {
        if (delta.Length < 1e-9) return;
        var ids = _modifying.ToList();
        ModifyResult res = new();
        switch (_tool)
        {
            case "MOVE":
                _doc.Edit($"move {ids.Count} element(s)", p => res = Modify.Move(p, ids, delta));
                Report(res, "moved");
                EndTool();
                break;
            case "COPY":
                _doc.Edit($"copy {ids.Count} element(s)", p => res = Modify.Copy(p, ids, Rigid2.Translation(delta)));
                Report(res, "copied");
                Status("Click where the next copy goes, or Esc to finish.");
                break;
            case "ARRAY":
                int n = _arrayCount;
                _doc.Edit($"array {ids.Count} element(s) x{n}", p => res = Modify.Copy(p, ids, Rigid2.Translation(delta), n));
                Report(res, "arrayed");
                EndTool();
                break;
        }
        Plan.InvalidateVisual();
    }

    private void FinishRotate(double degrees)
    {
        if (Math.Abs(degrees) < 1e-9) return;
        var ids = _modifying.ToList();
        var center = Plan.Picks[0];
        ModifyResult res = new();
        _doc.Edit($"rotate {ids.Count} element(s) {degrees:0.##}°", p => res = Modify.Rotate(p, ids, center, degrees));
        Report(res, $"rotated {degrees:0.##}°");
        EndTool();
    }

    private void Report(ModifyResult res, string verb)
    {
        int n = res.Moved.Count + res.Created.Count;
        var msg = $"{verb} {n} element(s)" + (res.Stretched.Count > 0 ? $"; {res.Stretched.Count} joined wall(s) followed" : "");
        Log(msg);
        foreach (var note in res.Notes) Log("  " + note);
        Status(res.Notes.Count > 0 ? msg + " — " + res.Notes[0] : msg);
    }

    /// <summary>Type a new value for a temporary dimension; the element moves to match.</summary>
    private void EditTempDim(TempDim dim, Point at)
    {
        var box = new TextBox { Text = Length.Format(dim.Value, _doc.Project.Units), MinWidth = 90, Padding = new Thickness(3, 1, 3, 1) };
        var popup = new Popup
        {
            PlacementTarget = Plan, Placement = PlacementMode.Relative, HorizontalOffset = at.X - 45, VerticalOffset = at.Y - 12,
            StaysOpen = false, Child = box, AllowsTransparency = true,
        };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { popup.IsOpen = false; e.Handled = true; }
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            if (!Length.TryParse(box.Text, _doc.Project.Units, out double v)) { Status($"'{box.Text}' is not a length."); return; }
            popup.IsOpen = false;
            try
            {
                ModifyResult res = new();
                _doc.Edit($"set {dim.What} to {Length.Format(v, _doc.Project.Units)}", p => res = TempDimensions.Set(p, dim, v));
                Report(res, "moved");
            }
            catch (ArgumentException ex) { Status(ex.Message); Log(ex.Message); }
        };
        popup.Opened += (_, _) => { box.Focus(); box.SelectAll(); };
        popup.IsOpen = true;
    }

    private void FinishTwoPointTool(string tool, Vec2 a, Vec2 b, Level lvl)
    {
        var rect = new List<Vec2> { new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)), new(Math.Max(a.X, b.X), Math.Min(a.Y, b.Y)),
                                    new(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)), new(Math.Min(a.X, b.X), Math.Max(a.Y, b.Y)) };
        double deg = Math.Atan2(b.Y - a.Y, b.X - a.X) * 180 / Math.PI;
        string? asm = Chosen?.Assembly;
        switch (tool)
        {
            case "BEAM":
                _doc.Edit("draw beam", p => p.Elements.Add(new Beam { Name = "Beam", LevelId = (p.LevelAbove(lvl.Id) ?? lvl).Id, Start = a, End = b }));
                break;
            case "GRID":
                _doc.Edit("draw grid", p => p.Grids.Add(new GridLine { Name = NextGridName(p), Start = a, End = b }));
                break;
            case "FLOOR":
                _doc.Edit("draw floor", p => p.Elements.Add(new Floor { Name = "Floor", LevelId = lvl.Id, Boundary = rect, Assembly = asm ?? "Slab on Grade - 4\" Concrete" }));
                break;
            case "CEILING":
                _doc.Edit("draw ceiling", p => p.Elements.Add(new Ceiling { Name = "Ceiling", LevelId = lvl.Id, Boundary = rect }));
                break;
            case "ROOF":
                _doc.Edit("draw roof", p =>
                {
                    var top = p.LevelAbove(lvl.Id);
                    p.Elements.Add(new Roof { Name = "Roof", LevelId = (top ?? lvl).Id, BaseOffset = top == null ? 9 : 0, Footprint = rect, Assembly = asm ?? "Roof - Asphalt Shingle on Rafters" });
                });
                break;
            case "ROOMRECT":
                _doc.Edit("place room", p => p.Elements.Add(new Room { Name = "Room", Mark = NextRoomNumber(p, lvl), LevelId = lvl.Id, Boundary = rect }));
                break;
            case "STAIR":
                _doc.Edit("place stair", p => p.Elements.Add(new Stair { Name = "Stair", LevelId = lvl.Id, Start = a, Rotation = deg, TopLevelId = p.LevelAbove(lvl.Id)?.Id }));
                break;
            case "CASEWORK": case "UPPERS":
            {
                var (widths, filler) = CaseworkLayout.Fill(a.DistanceTo(b));
                if (widths.Count == 0) { Status("The run is too short for a cabinet."); return; }
                var kind = tool == "CASEWORK" ? CabinetKind.Base : CabinetKind.Wall;
                _doc.Edit($"casework run ({widths.Count} boxes)", p => p.Elements.AddRange(CaseworkLayout.Run(lvl.Id, a, deg, widths, kind)));
                Log($"{widths.Count} cabinets: {string.Join(", ", widths.Select(w => Length.Format(w, UnitSystem.Imperial)))}" +
                    (filler > 1e-6 ? $", filler {Length.Format(filler, UnitSystem.Imperial)}" : ""));
                break;
            }
            case "FITWALL": FitWall(a, b, lvl, asm); break;
        }
    }

    private (Wall? wall, double along) NearestWall(Vec2 m, Guid levelId)
    {
        Wall? best = null; double bestD = 1.0, along = 0;
        foreach (var w in _doc.Project.Elements.OfType<Wall>().Where(w => w.LevelId == levelId))
        {
            var d = w.End - w.Start; double len = d.Length;
            if (len < 1e-6) continue;
            double t = Math.Clamp((m - w.Start).Dot(d / len), 0, len);
            double dist = (w.Start + d / len * t).DistanceTo(m);
            if (dist < bestD) { bestD = dist; best = w; along = t; }
        }
        return (best, along);
    }

    private static double CeilingHeightAt(Project p, Vec2 m, Level lvl)
    {
        var room = p.Elements.OfType<Room>().FirstOrDefault(r => r.LevelId == lvl.Id && Polygon.Contains(r.Boundary, m));
        if (room != null) return room.Height;
        var above = p.LevelAbove(lvl.Id);
        return above != null ? above.Elevation - lvl.Elevation - 1 : 9;
    }

    private static string NextMark(Project p, Category cat) => Modify.NextMark(p, cat);

    private static string NextRoomNumber(Project p, Level lvl) => Modify.NextRoomNumber(p, lvl.Id);

    private static string NextGridName(Project p) => Modify.NextGridName(p);

    private void AddLevel(string[] args)
    {
        var top = _doc.Project.Levels.OrderBy(l => l.Elevation).Last();
        string name = args.Length > 0 ? args[0] : $"Level {_doc.Project.Levels.Count(l => l.IsStorey) + 1}";
        double elev = top.Elevation + 10;
        if (args.Length > 1 && !Length.TryParse(args[1], _doc.Project.Units, out elev)) { Log($"'{args[1]}' is not a length"); return; }
        _doc.Edit($"add level {name}", p => p.Levels.Add(new Level { Name = name, Elevation = elev }));
        Log($"added {name} at {Length.Format(elev, _doc.Project.Units)}");
    }

    private void DeleteSelection()
    {
        if (OnSheet)
        {
            if (CurrentSheet is not { } sh || SheetPane.SelectedViewport is not { } vid) return;
            var sid = sh.Id;
            _doc.Edit("remove view from sheet", p => p.Sheets.First(s => s.Id == sid).Viewports.RemoveAll(v => v.Id == vid));
            return;
        }
        if (Plan.Selection.Count == 0) return;
        var ids = Plan.Selection.ToHashSet();
        _doc.Edit($"delete {ids.Count} element(s)", p =>
        {
            // openings go with their wall
            p.Elements.RemoveAll(e => ids.Contains(e.Id) || (e is FamilyInstance { HostId: { } h } && ids.Contains(h)));
            p.Grids.RemoveAll(g => ids.Contains(g.Id));
            p.Annotations.Remove(ids);
        });
        Plan.Selection.Clear();
    }

    private void Select(Guid? id)
    {
        Plan.Selection.Clear();
        if (id is { } i) Plan.Selection.Add(i);
        Plan.InvalidateVisual();
        Model3D.Highlight(Plan.Selection);
        ShowProperties();
    }

    // ================================================================== as-built
    private async void LoadCloud()
    {
        var dlg = new OpenFileDialog { Filter = "Point clouds (*.las;*.xyz;*.pts;*.txt)|*.las;*.xyz;*.pts;*.txt" };
        if (dlg.ShowDialog(this) != true) return;
        Status("Reading scan…");
        var path = dlg.FileName;
        long size = new FileInfo(path).Length;
        int stride = (int)Math.Max(1, size / 200_000_000); // keep roughly ten million points in memory at most
        _scanPoints = await Task.Run(() => OpeningCapture.ReadPoints(path, stride));
        _cloud = _scanPoints.Select(q => q.Position).ToList();
        var sum = await Task.Run(() => CivilSurveyReader.Checksum(path));
        var link = new ScanLink { Name = Path.GetFileNameWithoutExtension(path), SourcePath = path, Checksum = sum, PointCount = _cloud.Count };
        _doc.Edit("reference scan", p =>
        {
            // a scan already linked keeps its id and registration, so captures from it stay linked
            if (p.Scans.FirstOrDefault(s => string.Equals(s.SourcePath, path, StringComparison.OrdinalIgnoreCase)) is { } old)
            {
                old.Checksum = sum; old.PointCount = _cloud.Count;
                link = old;
            }
            else p.Scans.Add(link);
        });
        _scanId = link.Id;
        Plan.ShowCloud(_cloud);
        _model3DStale = true;
        if (ViewTabs.SelectedIndex == 1) Show3D();
        Log($"scan {Path.GetFileName(path)}: {_cloud.Count:N0} points (every {stride}). The scan file is only read.");
        Status("Ready");
    }

    private void FitWall(Vec2 a, Vec2 b, Level lvl, string? asm)
    {
        // the points near the picked line, then three picks on that face: two low, one high
        var dir = (b - a) / a.DistanceTo(b);
        var near = _cloud.Where(q =>
        {
            var r = q.XY - a; double t = r.Dot(dir);
            return t > -0.5 && t < a.DistanceTo(b) + 0.5 && Math.Abs(r.Dot(dir.Perp)) < 0.35;
        }).ToList();
        if (near.Count < 50) { Log($"only {near.Count} scan points near that line; pick along the scanned face"); return; }
        var zs = near.Select(q => q.Z).OrderBy(z => z).ToList();
        double zLow = zs[(int)(zs.Count * 0.1)], zHigh = zs[(int)(zs.Count * 0.9)];
        Vec3 Nearest(Vec3 target) => near.MinBy(q => (q - target).Length);
        var mid = (a + b) / 2;
        var w = ScanFitting.WallFromPicks(Nearest(a.At(zLow)), Nearest(b.At(zLow)), Nearest(mid.At(zHigh)), _cloud);
        string thickness = w.Thickness is { } t ? Length.Format(t, _doc.Project.Units) : "unknown (far face not scanned)";
        string msg = $"Length {Length.Format(w.Start.DistanceTo(w.End), _doc.Project.Units)}, height {Length.Format(w.Height, _doc.Project.Units)}, thickness {thickness}\n" +
                     $"Confidence {w.Confidence:P0} from {w.SupportingPoints:N0} points.\n\n" + string.Join("\n", w.Notes) +
                     "\n\nAdd it as an existing wall? The scan is not changed.";
        if (MessageBox.Show(this, msg, "Fit wall to scan", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        _doc.Edit("as-built wall from scan", p => p.Elements.Add(ScanFitting.ToWall(w, p, lvl.Id, asm ?? "Generic - 8\" Concrete")));
    }

    // ================================================================== civil survey 4D
    // ================================================================== files
    private bool ConfirmDiscard()
    {
        if (!_doc.IsDirty || SmokeFolder != null) return true;
        var r = MessageBox.Show(this, "Save changes to the project first?", "Architecture 4D", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (r == MessageBoxResult.Cancel) return false;
        if (r == MessageBoxResult.Yes) return SaveProject(false);
        return true;
    }

    private void OpenProject()
    {
        if (!ConfirmDiscard()) return;
        var dlg = new OpenFileDialog { Filter = "Architecture 4D project (*.a4d)|*.a4d" };
        if (dlg.ShowDialog(this) != true) return;
        Attach(Document.Open(dlg.FileName));
        Plan.ZoomExtents();
        Log("opened " + dlg.FileName);
    }

    private bool SaveProject(bool saveAs)
    {
        string? path = _doc.FilePath;
        if (saveAs || path == null)
        {
            var dlg = new SaveFileDialog { Filter = "Architecture 4D project (*.a4d)|*.a4d", FileName = _doc.Project.Name };
            if (dlg.ShowDialog(this) != true) return false;
            path = dlg.FileName;
        }
        _doc.Save(path);
        Log("saved " + path);
        if (_doc.Published is { } pub) Log($"  published {Path.GetFileName(pub)} for Civil Survey 4D drawings that link this project");
        if (_doc.PublishError is { } err) Log($"  the Civil Survey 4D package was not written: {err}");
        RefreshAll();
        return true;
    }

    private void Export(string filter, string ext, Action<string> write)
    {
        var dlg = new SaveFileDialog { Filter = filter, FileName = (_doc.FilePath != null ? Path.GetFileNameWithoutExtension(_doc.FilePath) : _doc.Project.Name) + ext };
        if (dlg.ShowDialog(this) != true) return;
        write(dlg.FileName);
        Log($"wrote {dlg.FileName} ({new FileInfo(dlg.FileName).Length:N0} bytes)");
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (!ConfirmDiscard()) e.Cancel = true;
    }

    // ================================================================== schedules
    private void ShowSchedule(Schedule s) => ShowTable(s.Title, s.Columns, s.Rows, s.Totals, s.ToCsv());

    private void ShowTable(string title, IEnumerable<string> columns, IEnumerable<IEnumerable<string>> rows, IEnumerable<string> totals, string? csv = null)
    {
        // columns get unique keys (a panel schedule has VA, Wire, Brkr on both sides); the headers show the names
        var names = columns.ToList();
        var table = new System.Data.DataTable();
        for (int i = 0; i < names.Count; i++) table.Columns.Add($"c{i}");
        foreach (var r in rows) table.Rows.Add(r.Cast<object>().Take(names.Count).ToArray());
        // dark like the rest: the TextBlock default makes cell text light, so the grid must not be white
        Brush B(string key) => (Brush)FindResource(key);
        var grid = new DataGrid
        {
            ItemsSource = table.DefaultView, IsReadOnly = true, AutoGenerateColumns = true, FontSize = 12, HeadersVisibility = DataGridHeadersVisibility.Column,
            Background = B("PanelBrush"), RowBackground = B("PanelBrush"), AlternatingRowBackground = B("WindowBrush"),
            Foreground = B("TextBrush"), BorderBrush = B("BorderBrush"),
            HorizontalGridLinesBrush = B("BorderSoftBrush"), VerticalGridLinesBrush = B("BorderSoftBrush"),
        };
        grid.AutoGeneratingColumn += (_, e) => { if (e.PropertyName.Length > 1 && int.TryParse(e.PropertyName[1..], out var k) && k < names.Count) e.Column.Header = names[k]; };
        var header = new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader));
        header.Setters.Add(new Setter(BackgroundProperty, B("PanelHeaderBrush")));
        header.Setters.Add(new Setter(ForegroundProperty, B("TextBrush")));
        header.Setters.Add(new Setter(PaddingProperty, new Thickness(6, 4, 6, 4)));
        header.Setters.Add(new Setter(BorderBrushProperty, B("BorderBrush")));
        header.Setters.Add(new Setter(BorderThicknessProperty, new Thickness(0, 0, 1, 1)));
        grid.ColumnHeaderStyle = header;
        var cell = new Style(typeof(DataGridCell));
        cell.Setters.Add(new Setter(BorderThicknessProperty, new Thickness(0)));
        cell.Setters.Add(new Setter(PaddingProperty, new Thickness(4, 2, 4, 2)));
        var selected = new Trigger { Property = DataGridCell.IsSelectedProperty, Value = true };
        selected.Setters.Add(new Setter(BackgroundProperty, B("AccentDimBrush")));
        selected.Setters.Add(new Setter(ForegroundProperty, B("TextBrush")));
        cell.Triggers.Add(selected);
        grid.CellStyle = cell;
        var bottom = new DockPanel { Margin = new Thickness(8) };
        var save = new Button { Content = "Export CSV…", Padding = new Thickness(10, 3, 10, 3) };
        DockPanel.SetDock(save, Dock.Right);
        bottom.Children.Add(save);
        bottom.Children.Add(new TextBlock { Text = string.Join("     ", totals), VerticalAlignment = VerticalAlignment.Center });
        var root = new DockPanel();
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);
        root.Children.Add(grid);
        var w = new Window { Title = title, Owner = this, Width = 900, Height = 520, Content = root, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = B("WindowBrush") };
        csv ??= string.Join("\n", new[] { string.Join(",", columns) }.Concat(rows.Select(r => string.Join(",", r.Select(v => v.Contains(',') ? $"\"{v}\"" : v)))));
        save.Click += (_, _) =>
        {
            var dlg = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = title + ".csv" };
            if (dlg.ShowDialog(w) == true) File.WriteAllText(dlg.FileName, csv);
        };
        w.Show();
    }

    // ================================================================== sheets
    private void OpenSheet(Guid id)
    {
        _sheetId = id;
        SheetPane.Show(_doc, CurrentSheet);
        if (!OnSheet) ViewTabs.SelectedItem = SheetTab; else ShowProperties();
    }

    private string SizeArg(string[] args, int from) =>
        args.Length > from ? SheetSize.Find(string.Join(' ', args.Skip(from))).Name : CurrentSheet?.Size ?? SheetSize.Standard[0].Name;

    /// <summary>SHEET [number] [size]: a new sheet with a title block.</summary>
    private void NewSheet(string[] args)
    {
        string size = SizeArg(args, 1);
        Guid id = Guid.Empty;
        _doc.Edit("new sheet", p => id = SheetLayout.AddSheet(p, args.Length > 0 ? args[0].ToUpperInvariant() : null, "Untitled", size).Id);
        OpenSheet(id);
        Log($"sheet {CurrentSheet!.Number} on {size}. PLACEVIEW puts the current level's plan on it; PLACESCHEDULE a schedule.");
    }

    /// <summary>SHEETSET [size]: a plan sheet per storey and a schedule sheet.</summary>
    private void SheetSet(string[] args)
    {
        string size = SizeArg(args, 0);
        var made = new List<Guid>();
        _doc.Edit("sheet set", p => made = SheetLayout.DefaultSet(_doc, size).Select(s => s.Id).ToList());
        if (made.Count == 0) { Log("The set's sheets are already there."); return; }
        OpenSheet(made[0]);
        Log("made " + string.Join(", ", _doc.Project.Sheets.Where(s => made.Contains(s.Id)).Select(s => $"{s.Number} {s.Title}")));
        LogIssues();
    }

    /// <summary>PLACEVIEW [level]: the plan of a level (the current one by default) on the open sheet.</summary>
    private void PlaceView(string[] args)
    {
        if (CurrentSheet is not { } sh) { Log("Open a sheet first (SHEET makes one)."); return; }
        var name = string.Join(' ', args);
        var lvl = args.Length == 0 ? CurrentLevel : _doc.Project.Levels.FirstOrDefault(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (lvl == null) { Log($"There is no level '{name}'."); return; }
        var sid = sh.Id;
        double fpi = 0;
        _doc.Edit($"place {lvl.Name} plan", p => fpi = SheetLayout.AddPlan(_doc, p.Sheets.First(s => s.Id == sid), lvl.Id).FeetPerInch);
        if (!OnSheet) ViewTabs.SelectedItem = SheetTab;
        Log($"placed the {lvl.Name} plan on {sh.Number} at {DrawingScale.LabelFor(fpi)}");
        LogIssues();
    }

    /// <summary>PLACESCHEDULE [doors|windows|rooms|lighting|furniture] on the open sheet.</summary>
    private void PlaceSchedule(string[] args)
    {
        if (CurrentSheet is not { } sh) { Log("Open a sheet first (SHEET makes one)."); return; }
        var kind = ScheduleKind.Doors;
        if (args.Length > 0 && !Enum.TryParse(args[0], true, out kind))
        {
            Log($"'{args[0]}' is not a schedule: {string.Join(", ", Enum.GetNames<ScheduleKind>()).ToLowerInvariant()}");
            return;
        }
        var sid = sh.Id;
        _doc.Edit($"place {kind.ToString().ToLowerInvariant()} schedule", p => SheetLayout.AddSchedule(_doc, p.Sheets.First(s => s.Id == sid), kind));
        if (!OnSheet) ViewTabs.SelectedItem = SheetTab;
        Log($"placed the {kind.ToString().ToLowerInvariant()} schedule on {sh.Number}");
        LogIssues();
    }

    private void LogIssues()
    {
        foreach (var sh in _doc.Project.Sheets)
            foreach (var i in SheetLayout.Issues(_doc, sh))
                Log($"  {sh.Number}: {i}");
    }

    private void ExportPdf()
    {
        if (_doc.Project.Sheets.Count == 0) { Log("No sheets yet. SHEETSET makes a starting set."); return; }
        var sheets = _doc.Project.Sheets.OrderBy(s => s.Number, StringComparer.OrdinalIgnoreCase).ToList();
        Export("PDF (*.pdf)|*.pdf", ".pdf", path =>
            File.WriteAllBytes(path, PdfWriter.Write(sheets.Select(s => SheetRenderer.Render(_doc, s)), _doc.Project.Name)));
        LogIssues();
    }

    private void ShowSheetProperties()
    {
        TypeSelector.ItemsSource = null;
        if (CurrentSheet is not { } sh)
        {
            Heading("No sheet open");
            Row("", "SHEET adds a sheet; SHEETSET makes a plan sheet per storey and a schedule sheet.");
            return;
        }
        var sid = sh.Id;
        void SetSheet(string action, Action<Sheet> change) => _doc.Edit(action, p => change(p.Sheets.First(s => s.Id == sid)));
        ComboBox Combo(IEnumerable<string> items, string? selected, Action<string> changed)
        {
            var box = new ComboBox { ItemsSource = items.ToList(), SelectedItem = selected, FontSize = 11 };
            box.SelectionChanged += (_, _) => { if (box.SelectedItem is string v && v != selected) changed(v); };
            return box;
        }

        if (SheetPane.SelectedViewport is { } vid && sh.Viewports.FirstOrDefault(v => v.Id == vid) is { } vp)
        {
            void SetView(string action, Action<Viewport> change) => SetSheet(action, s => change(s.Viewports.First(v => v.Id == vid)));
            Heading($"View {vp.Number}  ·  {SheetLayout.Name(_doc, vp)}");
            TextEditor("Title", vp.Title, v => { SetView("set view title", x => x.Title = v); return true; });
            TextEditor("Number", vp.Number.ToString(CultureInfo.CurrentCulture), v =>
            {
                if (!int.TryParse(v, out var n) || n < 1) return false;
                if (sh.Viewports.Any(o => o.Id != vid && o.Number == n)) { Status($"View {n} is already on {sh.Number}."); return false; }
                SetView("renumber view", x => x.Number = n);
                return true;
            });
            if (vp.Kind == ViewportKind.Elevation)
            {
                Editor("Side", Combo(Enum.GetNames<Core.Views.ViewDirection>(), (vp.Direction ?? Core.Views.ViewDirection.South).ToString(),
                    v => SetView("set elevation side", x => x.Direction = Enum.Parse<Core.Views.ViewDirection>(v))));
            }
            if (vp.Kind == ViewportKind.Section)
            {
                TextEditor("Far clip", Length.Format(vp.FarClip, _doc.Project.Units), v =>
                {
                    if (!Length.TryParse(v, _doc.Project.Units, out var far) || far <= 0) return false;
                    SetView("set section depth", x => x.FarClip = far);
                    return true;
                });
                var flip = new Button { Content = "Look the other way", FontSize = 11, Padding = new Thickness(6, 1, 6, 1), HorizontalAlignment = HorizontalAlignment.Left };
                flip.Click += (_, _) => SetView("flip section", x => (x.SectionStart, x.SectionEnd) = (x.SectionEnd, x.SectionStart));
                Editor("Direction", flip);
                if (vp.SectionStart is { } s0 && vp.SectionEnd is { } s1)
                    Row("Cut line", $"{Length.Format(s0.X, _doc.Project.Units)}, {Length.Format(s0.Y, _doc.Project.Units)} to {Length.Format(s1.X, _doc.Project.Units)}, {Length.Format(s1.Y, _doc.Project.Units)}");
            }
            if (vp.Kind is ViewportKind.Elevation or ViewportKind.Section)
            {
                var scales = DrawingScale.Standard.Select(x => x.Label).ToList();
                var current = DrawingScale.LabelFor(vp.FeetPerInch);
                if (!scales.Contains(current)) scales.Add(current);
                Editor("Scale", Combo(scales, current,
                    v => SetView("set view scale", x => x.FeetPerInch = DrawingScale.Standard.First(d => d.Label == v).FeetPerInch)));
            }
            else if (vp.Kind == ViewportKind.SitePlan)
            {
                var scales = DrawingScale.Site.Select(x => x.Label).ToList();
                var current = DrawingScale.LabelFor(vp.FeetPerInch);
                if (!scales.Contains(current)) scales.Add(current);
                Editor("Scale", Combo(scales, current,
                    v => SetView("set view scale", x => x.FeetPerInch = DrawingScale.Site.First(d => d.Label == v).FeetPerInch)));
                Row("Shows", _civil.Count(c => c.link.Visible) is var n && n > 0 ? $"the building over {n} linked drawing{(n == 1 ? "" : "s")}" : "the building (no linked drawing is on)");
            }
            else if (vp.Kind == ViewportKind.Plan)
            {
                var levels = _doc.Project.Levels.OrderBy(l => l.Elevation).ToList();
                Editor("Level", Combo(levels.Select(l => l.Name), vp.LevelId is { } l0 ? _doc.Project.Level(l0)?.Name : null,
                    v => SetView("set view level", x => x.LevelId = levels.First(l => l.Name == v).Id)));
                var scales = DrawingScale.Standard.Select(x => x.Label).ToList();
                var current = DrawingScale.LabelFor(vp.FeetPerInch);
                if (!scales.Contains(current)) scales.Add(current);
                Editor("Scale", Combo(scales, current,
                    v => SetView("set view scale", x => x.FeetPerInch = DrawingScale.Standard.First(d => d.Label == v).FeetPerInch)));
            }
            else
                Editor("Schedule", Combo(Enum.GetNames<ScheduleKind>(), vp.Schedule?.ToString(),
                    v => SetView("set schedule", x => x.Schedule = Enum.Parse<ScheduleKind>(v))));
            Row("Centre", $"{vp.Center.X:0.###}\", {vp.Center.Y:0.###}\" from the lower left");
            Row("", "Drag to move it; Delete takes it off the sheet.");
        }
        else
        {
            Heading($"Sheet  ·  {sh.Number}");
            TextEditor("Number", sh.Number, v =>
            {
                if (v.Length == 0) return false;
                if (_doc.Project.Sheets.Any(o => o.Id != sid && o.Number.Equals(v, StringComparison.OrdinalIgnoreCase))) { Status($"There is already a sheet {v}."); return false; }
                SetSheet("renumber sheet", s => s.Number = v);
                return true;
            });
            TextEditor("Title", sh.Title, v => { SetSheet("set sheet title", s => s.Title = v); return true; });
            Editor("Size", Combo(SheetSize.Standard.Select(z => z.Name), SheetSize.Find(sh.Size).Name, v => SetSheet("set sheet size", s => s.Size = v)));
            Core.Sheets.Shared.SheetStore.Use(_doc.Project);
            var templates = AllTemplates();
            Editor("Template", Combo(templates.Select(t => t.Id), sh.TemplateId, v => SetSheet("set title block template", s => { s.TemplateId = v; s.Size = Core.Sheets.Shared.SheetTemplates.For(v).Size.Name; })));
            var tools = new WrapPanel();
            foreach (var (label, cmd) in new[] { ("Sheet Designer…", "SHEETDESIGNER"), ("Fields…", "SHEETFIELDS"), ("Revisions…", "REVISIONS") })
            {
                var b = new Button { Content = label, FontSize = 11, Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(0, 0, 4, 2) };
                b.Click += (_, _) => Run(cmd, Array.Empty<string>());
                tools.Children.Add(b);
            }
            Editor("Title block", tools);
            TextEditor("Drawn by", sh.DrawnBy, v => { SetSheet("set drawn by", s => s.DrawnBy = v); return true; });
            TextEditor("Checked by", sh.CheckedBy, v => { SetSheet("set checked by", s => s.CheckedBy = v); return true; });
            TextEditor("Date", sh.Date, v => { SetSheet("set sheet date", s => s.Date = v); return true; });
            TextEditor("Revision", sh.Revision, v => { SetSheet("set revision", s => s.Revision = v); return true; });
            Row("Views", sh.Viewports.Count == 0 ? "none: PLACEVIEW, PLACESCHEDULE" : string.Join(", ", sh.Viewports.Select(v => SheetLayout.Name(_doc, v))));
        }
        foreach (var issue in SheetLayout.Issues(_doc, sh)) Warn(issue);
    }

    // ================================================================== browser
    private void BuildBrowser()
    {
        Browser.Items.Clear();
        TreeViewItem Node(string header, object? tag = null, bool open = false) => new() { Header = header, Tag = tag, IsExpanded = open, Foreground = Foreground };
        var views = Node("Views", open: true);
        foreach (var l in _doc.Project.Levels.OrderBy(l => l.Elevation))
            views.Items.Add(Node($"Floor Plan: {l.Name}", ("level", l.Id)));
        views.Items.Add(Node("3D View", ("cmd", "3D")));
        // every elevation and section: on sheets and not yet placed, each opened and edited on its own
        var all = _doc.Project.Views.Select(v => (vp: v, sheet: (Sheet?)null))
            .Concat(_doc.Project.Sheets.SelectMany(sh => sh.Viewports.Select(v => (vp: v, sheet: (Sheet?)sh)))).ToList();
        var elev = Node("Elevations", open: true);
        foreach (var (vp, sh) in all.Where(x => x.vp.Kind == ViewportKind.Elevation).OrderBy(x => x.vp.Direction))
            elev.Items.Add(Node($"{SheetLayout.Name(_doc, vp)}{(sh != null ? $"  ({sh.Number})" : "")}", ("view", vp.Id)));
        elev.Items.Add(Node("+ New elevations (N, S, E, W)", ("cmd", "NEWELEVATIONS")));
        views.Items.Add(elev);
        var secs = Node("Sections", open: true);
        foreach (var (vp, sh) in all.Where(x => x.vp.Kind == ViewportKind.Section))
            secs.Items.Add(Node($"{SheetLayout.Name(_doc, vp)}{(sh != null ? $"  ({sh.Number})" : "")}", ("view", vp.Id)));
        secs.Items.Add(Node("+ New section (draw it in plan)", ("cmd", "SECTION")));
        views.Items.Add(secs);
        Browser.Items.Add(views);

        var sched = Node("Schedules / Quantities", open: true);
        foreach (var (name, cmd) in new[] { ("Doors", "DOORSCHEDULE"), ("Windows", "WINDOWSCHEDULE"), ("Rooms", "ROOMSCHEDULE"), ("Lighting", "LIGHTSCHEDULE"),
                                            ("Furniture & Equipment", "FURNSCHEDULE"), ("Casework Cut List", "CUTLIST"), ("Walls & Paint", "PAINT") })
            sched.Items.Add(Node(name, ("cmd", cmd)));
        Browser.Items.Add(sched);

        var sheets = Node("Sheets", open: true);
        foreach (var sh in _doc.Project.Sheets.OrderBy(s => s.Number, StringComparer.OrdinalIgnoreCase))
            sheets.Items.Add(Node($"{sh.Number} - {sh.Title}", ("sheet", sh.Id)));
        if (sheets.Items.Count == 0) sheets.Items.Add(Node("(none: SHEETSET makes a set)", ("cmd", "SHEETSET")));
        Browser.Items.Add(sheets);

        var fams = Node("Components");
        foreach (var g in _doc.Project.Library.All.GroupBy(f => f.Category).OrderBy(g => g.Key.ToString()))
        {
            var c = Node(g.Key.ToString());
            foreach (var f in g.OrderBy(f => f.Name)) c.Items.Add(Node(f.Name + (f.Status == "Draft" ? "  (project)" : ""), ("family", f.Name)));
            fams.Items.Add(c);
        }
        Browser.Items.Add(fams);

        var links = Node("Links", open: true);
        foreach (var l in _doc.Project.CivilLinks) links.Items.Add(Node("Civil: " + Path.GetFileName(l.Path)));
        foreach (var s in _doc.Project.Scans) links.Items.Add(Node($"Scan: {s.Name} ({s.PointCount:N0} pts)"));
        if (links.Items.Count == 0) links.Items.Add(Node("(none)"));
        Browser.Items.Add(links);
    }

    private void Browser_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Browser.SelectedItem is not TreeViewItem { Tag: ValueTuple<string, Guid> or ValueTuple<string, string> } item) return;
        switch (item.Tag)
        {
            case ("level", Guid id): _levelId = id; ViewTabs.SelectedIndex = 0; RefreshAll(); Plan.ZoomExtents(); break;
            case ("cmd", string cmd): Run(cmd, Array.Empty<string>()); break;
            case ("family", string fam): StartPlacing(fam); break;
            case ("sheet", Guid sid): OpenSheet(sid); break;
            case ("view", Guid vid): OpenView(vid); break;
        }
    }

    private void LevelBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_refreshingLevels || LevelBox.SelectedItem is not string name) return;
        var l = _doc.Project.Levels.FirstOrDefault(x => x.Name == name);
        if (l == null) return;
        _levelId = l.Id;
        Plan.Show(_doc, _levelId);
    }

    private void ViewTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.Source != ViewTabs) return;
        if (ViewTabs.SelectedIndex == 1)
        {
            bool first = _model3DStale;
            Show3D();
            if (first) Model3D.ZoomExtents(_doc);
        }
        if (OnSheet && CurrentSheet == null && _doc.Project.Sheets.Count > 0) _sheetId = _doc.Project.Sheets[0].Id;
        if (OnSheet) SheetPane.Show(_doc, CurrentSheet);
        ShowProperties();
    }

    // ================================================================== properties
    private static readonly HashSet<string> NotLengths = new(StringComparer.OrdinalIgnoreCase)
        { "Rotation", "Pitch", "LowerPitch", "Doors", "Drawers", "Shelves", "Pulls", "StudSpacing", "JoistSpacing", "JoistDirection",
          "Arc", "ArcStart", "CutSlope", "FillSlope", "Datum", "Size", "SupplyGpm", "StaticPsi", "EmitterGph" };
    private static readonly HashSet<string> Hidden = new(StringComparer.OrdinalIgnoreCase)
        { "Id", "LevelId", "Params", "Category", "FamilyCategory", "HostId", "Family", "GlobalId", "ImportId", "Source", "SourceClass", "Color", "ShowFraming", "HiddenLayers", "StudsAdded", "StudsRemoved" };

    private void ShowProperties()
    {
        PropertiesPanel.Children.Clear();
        if (_tool != null) return;
        Plan.TempDims.Clear();
        Plan.Grips.Clear();
        if (Plan.Selection.Count == 1) Plan.TempDims.AddRange(TempDimensions.For(_doc, Plan.Selection.First()));
        foreach (var id in Plan.Selection)
            foreach (var grip in Modify.Grips(_doc.Project, id))
                Plan.Grips.Add((id, grip));
        Plan.InvalidateVisual();
        if (OnSheet) { ShowSheetProperties(); return; }
        if (Plan.Selection.Count != 1)
        {
            TypeSelector.ItemsSource = null;
            Heading(Plan.Selection.Count == 0 ? $"{_doc.Project.Name}" : $"{Plan.Selection.Count} elements selected");
            if (Plan.Selection.Count == 0)
            {
                Row("Units", _doc.Project.Units.ToString());
                Row("Revision", _doc.Project.Revision.ToString());
                var sl = _doc.Project.Location;
                Row("Coordinate system", sl.CoordinateSystem);
                Row("Model origin", $"E {Coordinates.N(sl.SurveyPointOfOrigin.X)}, N {Coordinates.N(sl.SurveyPointOfOrigin.Y)}, elev. {Coordinates.N(sl.SurveyPointOfOrigin.Z)}");
                Row("Project center", sl.CenterSurvey is { } pcs ? $"{sl.CenterName}: E {Coordinates.N(pcs.X)}, N {Coordinates.N(pcs.Y)}" : "not set (Collaborate ▸ Coordinates)");
                Row("Elements", _doc.Project.Elements.Count.ToString());
            }
            return;
        }
        var el = _doc.Project.Elements.FirstOrDefault(e => e.Id == Plan.Selection.First());
        if (el == null && _doc.Project.Grids.FirstOrDefault(g => g.Id == Plan.Selection.First()) is { } grid)
        {
            TypeSelector.ItemsSource = null;
            Heading($"Grid  ·  {grid.Name}");
            var gid = grid.Id;
            TextEditor("Name", grid.Name, v =>
            {
                if (v.Length == 0) return false;
                if (_doc.Project.Grids.Any(g => g.Id != gid && g.Name == v)) { Status($"There is already a grid {v}."); return false; }
                _doc.Edit("rename grid", p => p.Grids.First(g => g.Id == gid).Name = v);
                return true;
            });
            Row("Start", $"{Length.Format(grid.Start.X, _doc.Project.Units)}, {Length.Format(grid.Start.Y, _doc.Project.Units)}");
            Row("End", $"{Length.Format(grid.End.X, _doc.Project.Units)}, {Length.Format(grid.End.Y, _doc.Project.Units)}");
            Row("Length", Length.Format(grid.Start.DistanceTo(grid.End), _doc.Project.Units));
            return;
        }
        if (el == null && _doc.Project.Annotations.Find(Plan.Selection.First()) is { } note) { ShowAnnotationProperties(note); return; }
        if (el == null) return;
        Heading($"{el.Category}  ·  {el.Name}");
        var units = _doc.Project.Units;

        if (el is FamilyInstance fi && _doc.Project.Library.Find(fi.Family) is { } fam)
        {
            var types = fam.Types.Keys.Select(t => new TypeChoice($"{fam.Name} : {t}", Family: fam.Name, Type: t)).ToList();
            TypeSelector.ItemsSource = types;
            TypeSelector.SelectedIndex = types.FindIndex(t => t.Type == fi.TypeName);
            TypeSelector.SelectionChanged -= TypeSelector_Changed;
            TypeSelector.SelectionChanged += TypeSelector_Changed;
        }
        else if (el is Wall or Floor or Roof)
        {
            var cat = el.Category;
            var types = Assemblies(cat);
            TypeSelector.ItemsSource = types;
            string current = el switch { Wall w => w.Assembly, Floor f => f.Assembly, Roof r => r.Assembly, _ => "" };
            TypeSelector.SelectedIndex = types.FindIndex(t => t.Assembly == current);
            TypeSelector.SelectionChanged -= TypeSelector_Changed;
            TypeSelector.SelectionChanged += TypeSelector_Changed;
        }
        else TypeSelector.ItemsSource = null;

        if (el is Wall wallEl) ShowWallLayers(wallEl);
        if (el is Storefront sfEl) ShowStorefront(sfEl);
        if (el is Core.Landscape.Plant plantEl) ShowPlant(plantEl);
        if (el is Core.Landscape.Terrain or Core.Landscape.GradingPad or Core.Landscape.IrrigationHead or Core.Landscape.IrrigationPipe) ShowSiteWork(el);
        if (el is FamilyInstance opening && _doc.Project.Library.Find(opening.Family) is { Category: Category.Doors or Category.Windows } openingFam)
        {
            bool isDoor = openingFam.Category == Category.Doors;
            var view = new MiniModelView { Height = 220, Fit = 2.6, ToolTip = $"Drag to turn it; double-click to open the {(isDoor ? "Door" : "Window")} Creator." };
            var g = _doc.Geometry(opening);
            view.Show(g.Meshes.Select(m => (m.Value, _doc.Project.Material(m.Key)?.Color ?? "#BFBFBF")));
            view.Opened += () => OpenOpeningCreator(isDoor ? OpeningKind.Door : OpeningKind.Window);
            PropertiesPanel.Children.Add(view);
        }

        foreach (var prop in el.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if ((Hidden.Contains(prop.Name) && !(prop.Name == "ShowFraming" && el is Floor or Ceiling)) || !prop.CanWrite || prop.GetIndexParameters().Length > 0) continue;
            if (prop.Name is "Assembly" or "TypeName") continue; // in the type selector
            if (!Applies(el, prop.Name)) continue;
            var t = Nullable.GetUnderlyingType(prop.PropertyType) ?? prop.PropertyType;
            object? value = prop.GetValue(el);
            if (prop.Name.EndsWith("LevelId") && t == typeof(Guid))
            {
                var levels = new List<string> { "(none)" };
                levels.AddRange(_doc.Project.Levels.OrderBy(l => l.Elevation).Select(l => l.Name));
                var box = new ComboBox { ItemsSource = levels, SelectedItem = value is Guid g ? _doc.Project.Level(g)?.Name ?? "(none)" : "(none)", FontSize = 11 };
                box.SelectionChanged += (_, _) =>
                {
                    var lv = _doc.Project.Levels.FirstOrDefault(l => l.Name == box.SelectedItem as string);
                    SetProp(el.Id, prop, lv?.Id);
                };
                Editor(prop.Name, box);
            }
            else if (t == typeof(bool))
            {
                var cb = new CheckBox { IsChecked = (bool)value!, VerticalAlignment = VerticalAlignment.Center };
                cb.Click += (_, _) => SetProp(el.Id, prop, cb.IsChecked == true);
                Editor(prop.Name, cb);
            }
            else if (t.IsEnum)
            {
                var box = new ComboBox { ItemsSource = Enum.GetNames(t), SelectedItem = value?.ToString(), FontSize = 11 };
                box.SelectionChanged += (_, _) => { if (box.SelectedItem is string s) SetProp(el.Id, prop, Enum.Parse(t, s)); };
                Editor(prop.Name, box);
            }
            else if (t == typeof(double) || t == typeof(int) || t == typeof(string))
            {
                bool isLength = t == typeof(double) && !NotLengths.Contains(prop.Name);
                string shown = value switch
                {
                    double d when isLength => Length.Format(d, units),
                    double d => d.ToString("0.###", CultureInfo.CurrentCulture),
                    null => "",
                    _ => value.ToString() ?? "",
                };
                TextEditor(prop.Name, shown, text =>
                {
                    object? v;
                    if (t == typeof(string)) v = text.Length == 0 && prop.Name == "Mark" ? null : text;
                    else if (isLength) { if (!Length.TryParse(text, units, out var f)) return false; v = f; }
                    else if (t == typeof(int)) { if (!int.TryParse(text, out var i)) return false; v = i; }
                    else { if (!double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out var d)) return false; v = d; }
                    SetProp(el.Id, prop, v);
                    return true;
                });
            }
            else if (t == typeof(Vec2) || t == typeof(Vec3))
                Row(prop.Name, value is Vec2 v2 ? Pos(v2) : value is Vec3 v3 ? $"{Pos(v3.XY)}, {Length.Format(v3.Z, units)}" : "");
        }

        if (el is FamilyInstance inst && _doc.Project.Library.Find(inst.Family) is { } def)
        {
            Heading("Instance parameters");
            var resolved = def.Resolve(inst.TypeName, inst.Params, new Dictionary<string, object> { ["HostThickness"] = 0.5, ["HostHeight"] = 9.0, ["LevelHeight"] = 10.0 });
            foreach (var pd in def.Parameters.Where(d => !d.IsType && d.Formula == null))
            {
                string shown = resolved.Values.TryGetValue(pd.Name, out var v) ? pd.Format(v, units) : "";
                TextEditor(pd.Name, shown, text =>
                {
                    object val = text;
                    if (pd.Kind == Architecture4D.Core.Parameters.ParamKind.Length) { if (!Length.TryParse(text, units, out var f)) return false; val = f; }
                    _doc.Edit($"set {pd.Name}", p => { if (p.Find<FamilyInstance>(inst.Id) is { } x) x.Params[pd.Name] = val; });
                    return true;
                });
            }
            Heading("Type parameters");
            foreach (var pd in def.Parameters.Where(d => d.IsType || d.Formula != null))
                if (resolved.Values.TryGetValue(pd.Name, out var v)) Row(pd.Name, pd.Format(v, units));
            foreach (var issue in resolved.Issues) Warn($"{issue.Parameter}: {issue.Message}");
        }

        if (el is ImportedElement imported)
        {
            Heading("From IFC");
            Row("File", imported.Source);
            Row("IFC class", imported.SourceClass);
            if (imported.GlobalId != null) Row("GlobalId", imported.GlobalId);
            Row("Colour", imported.Color);
            foreach (var (k, v) in imported.Properties.Take(30)) Row(k, v);
        }
        if (el is Roof roofEl) ShowRoofDetails(roofEl);
        var geo = _doc.Geometry(el);
        if (geo.Quantities.Count > 0)
        {
            Heading("Quantities");
            foreach (var (k, v) in geo.Quantities) Row(k, v.ToString("0.##", CultureInfo.CurrentCulture));
        }
        foreach (var w in geo.Warnings) Warn(w);
    }

    private void TypeSelector_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_tool != null || Plan.Selection.Count != 1 || TypeSelector.SelectedItem is not TypeChoice choice) return;
        var id = Plan.Selection.First();
        var el = _doc.Project.Elements.FirstOrDefault(x => x.Id == id);
        bool same = el switch
        {
            FamilyInstance fi => fi.TypeName == choice.Type,
            Wall w => w.Assembly == choice.Assembly,
            Floor f => f.Assembly == choice.Assembly,
            Roof r => r.Assembly == choice.Assembly,
            _ => true,
        };
        if (same) return;
        _doc.Edit("change type", p =>
        {
            switch (p.Elements.First(x => x.Id == id))
            {
                case FamilyInstance fi when choice.Type != null: fi.TypeName = choice.Type; break;
                case Wall w when choice.Assembly != null: w.Assembly = choice.Assembly; w.HiddenLayers.Clear(); break;
                case Floor f when choice.Assembly != null: f.Assembly = choice.Assembly; break;
                case Roof r when choice.Assembly != null: r.Assembly = choice.Assembly; break;
            }
        });
    }

    /// <summary>Fields that only some elements use: circuits for lights and electrical devices, airflow for air devices, gas for gas appliances, a panel's main and spaces.</summary>
    private static bool Applies(Element el, string prop) => (el, prop) switch
    {
        (FamilyInstance fi, "Circuit" or "Panel") => fi.Category == Category.LightingFixtures,
        (Core.Mep.MepDevice d, "MainAmps" or "Spaces") => d.Kind == Core.Mep.DeviceKind.Panel,
        (Core.Mep.MepDevice d, "Circuit" or "Panel" or "LoadVA" or "Volts" or "Breaker") => d.Kind != Core.Mep.DeviceKind.Panel
            && (Core.Mep.MepDevice.DefaultLoad(d.Kind) > 0 || d.LoadVA > 0 || d.Kind is Core.Mep.DeviceKind.Switch or Core.Mep.DeviceKind.ThreeWaySwitch or Core.Mep.DeviceKind.JunctionBox or Core.Mep.DeviceKind.WaterHeater),
        (Core.Mep.MepDevice d, "Cfm") => Core.Mep.MepDevice.DefaultCfm(d.Kind) > 0,
        (Core.Mep.MepDevice d, "GasMbh") => Core.Mep.MepDevice.DefaultGas(d.Kind) > 0,
        _ => true,
    };

    private void SetProp(Guid id, PropertyInfo prop, object? value) =>
        _doc.Edit($"set {prop.Name}", p => { if (p.Elements.FirstOrDefault(e => e.Id == id) is { } e) prop.SetValue(e, value); });

    private void Heading(string text) =>
        PropertiesPanel.Children.Add(new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 4), Foreground = (Brush)FindResource("TextBrush"), TextWrapping = TextWrapping.Wrap });

    private void Row(string name, string value) => Editor(name, new TextBlock { Text = value, Foreground = (Brush)FindResource("TextSubtleBrush"), TextWrapping = TextWrapping.Wrap });

    private void Warn(string text) =>
        PropertiesPanel.Children.Add(new TextBlock { Text = "⚠ " + text, Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0x60, 0x4E)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) });

    private void Editor(string name, FrameworkElement control)
    {
        var g = new Grid { Margin = new Thickness(0, 1, 0, 1) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.Children.Add(new TextBlock { Text = name, Foreground = (Brush)FindResource("TextSubtleBrush"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = name });
        Grid.SetColumn(control, 1);
        g.Children.Add(control);
        PropertiesPanel.Children.Add(g);
    }

    /// <summary>A text field that commits on Enter or when focus leaves; red if the value is refused.</summary>
    private void TextEditor(string name, string value, Func<string, bool> commit)
    {
        var tb = new TextBox { Text = value, FontSize = 11 };
        string last = value;
        void Commit()
        {
            if (tb.Text == last) return;
            if (commit(tb.Text.Trim())) last = tb.Text;
            else tb.BorderBrush = Brushes.IndianRed;
        }
        tb.KeyDown += (_, e) => { if (e.Key == Key.Enter) Commit(); };
        tb.LostKeyboardFocus += (_, _) => Commit();
        Editor(name, tb);
    }

    // ================================================================== keys and messages
    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F1) { ShowHelp(); e.Handled = true; return; }
        if (CommandLine.IsKeyboardFocused && e.Key != Key.Escape) return;
        if (Keyboard.FocusedElement is TextBox && !CommandLine.IsKeyboardFocused) return;
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        switch (e.Key)
        {
            case Key.Escape:
                if (OnSheet) SheetPane.CancelDrag();
                else if (Plan.DraggingGrip) Plan.CancelGrip();
                else if (_tool != null) EndTool();
                else Select(null);
                e.Handled = true;
                break;
            case Key.Delete: Run("DELETE", Array.Empty<string>()); e.Handled = true; break;
            case Key.Enter when MepFinish() || LandscapeFinish() || GradingFinish() || DimPlace(): e.Handled = true; break;
            case Key.F3: Run("SNAP", Array.Empty<string>()); e.Handled = true; break;
            case Key.Z when ctrl: Run("UNDO", Array.Empty<string>()); e.Handled = true; break;
            case Key.Y when ctrl: Run("REDO", Array.Empty<string>()); e.Handled = true; break;
            case Key.S when ctrl: Run("SAVE", Array.Empty<string>()); e.Handled = true; break;
            default:
                // A is the selection arrow at once; any letter (A too) also starts a command, as in Civil Survey 4D
                if (!ctrl && e.Key == Key.A && CommandLine.Text.Length == 0) RunSelect("SELECT");
                if (!ctrl && e.Key >= Key.A && e.Key <= Key.Z) CommandLine.Focus();
                break;
        }
    }

    internal void Log(string text)
    {
        History.AppendText((History.Text.Length > 0 ? "\n" : "") + text);
        History.ScrollToEnd();
    }

    internal void Status(string text) => StatusText.Text = text;
}
