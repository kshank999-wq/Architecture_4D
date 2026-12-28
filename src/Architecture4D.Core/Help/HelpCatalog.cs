namespace Architecture4D.Core.Help;

/// <summary>
/// A help topic: a command (how to start it, where it is on the ribbon, what it does and the steps),
/// or a guide to a task that uses several commands.
/// </summary>
public sealed record HelpTopic(string Id, string Title, string Category, string Summary, string? Command = null, string? Where = null,
                               string[]? Steps = null, string[]? Keywords = null)
{
    public bool IsGuide => Command == null;
}

/// <summary>
/// Help ▸ Help (F1): a topic for every command and guides for the main tasks. Every command the
/// program accepts must have a topic here — the smoke run fails when one is missing — so help grows
/// with the program. Ribbon commands start from their tooltip; commands typed only on the command
/// line, and the guides, are written out below.
/// </summary>
public static class HelpCatalog
{
    /// <summary>From the ribbon: the command, its label, its tab, what its tooltip says and where it is.</summary>
    private static readonly HelpTopic[] Ribbon =
    {
        new("ABOUT", "About", "Files", "Architecture 4D", "ABOUT", "Quick access toolbar ▸ About"),
        new("OPEN", "Open", "Files", "Open a project", "OPEN", "Quick access toolbar ▸ Open"),
        new("SAVE", "Save", "Files", "Save the project", "SAVE", "Quick access toolbar ▸ Save"),
        new("UNDO", "Undo", "Files", "Undo", "UNDO", "Quick access toolbar ▸ Undo"),
        new("REDO", "Redo", "Files", "Redo", "REDO", "Quick access toolbar ▸ Redo"),
        new("NEW", "New", "Files", "New project", "NEW", "Files ▸ Project ▸ New"),
        new("SAVEAS", "Save As", "Files", "Save under a new name", "SAVEAS", "Files ▸ Project ▸ Save As"),
        new("SAMPLE", "Sample", "Files", "Open the sample house", "SAMPLE", "Files ▸ Project ▸ Sample"),
        new("EXPORTGLB", "glTF", "Files", "Export a binary glTF (.glb) with PBR materials, lights and BIM properties", "EXPORTGLB", "Files ▸ Export ▸ glTF"),
        new("EXPORTOBJ", "OBJ", "Files", "Export Wavefront OBJ + MTL", "EXPORTOBJ", "Files ▸ Export ▸ OBJ"),
        new("IMPORTIFC", "Import IFC", "Files", "Import IFC from ArchiCAD, Revit, Vectorworks, Allplan or any IFC 2x3 / 4 program: walls, slabs, roofs, doors, windows, stairs and more, in the file's units, placed on the survey", "IMPORTIFC", "Files ▸ Export ▸ Import IFC"),
        new("EXPORTIFC", "IFC4", "Files", "Export IFC4 (STEP) with spatial structure, openings and property sets", "EXPORTIFC", "Files ▸ Export ▸ IFC4"),
        new("WALL", "Wall", "Architecture", "Draw walls: click points, Esc to finish", "WALL", "Architecture ▸ Build ▸ Wall"),
        new("DOOR", "Door", "Architecture", "Place a door in a wall", "DOOR", "Architecture ▸ Build ▸ Door"),
        new("WINDOW", "Window", "Architecture", "Place a window in a wall", "WINDOW", "Architecture ▸ Build ▸ Window"),
        new("COMPONENT", "Component", "Architecture", "Place any component (what other programs call a family or a library object): a door, window, column, fixture, furniture or equipment from the component library.", "COMPONENT", "Architecture ▸ Build ▸ Component"),
        new("COLUMN", "Column", "Architecture", "Place a column", "COLUMN", "Architecture ▸ Build ▸ Column"),
        new("OPENINGCREATOR", "Creator", "Architecture", "Door and window creator: design a parametric door or window from presets, or edit the selected one", "OPENINGCREATOR", "Architecture ▸ Openings ▸ Creator"),
        new("CAPTURE", "Capture", "Architecture", "Capture a door or window from the scan: click its wall, then two corners on the scan", "CAPTURE", "Architecture ▸ Openings ▸ Capture"),
        new("FLOOR", "Floor", "Architecture", "Floor by rectangle", "FLOOR", "Architecture ▸ Enclose ▸ Floor"),
        new("CEILING", "Ceiling", "Architecture", "Ceiling by rectangle", "CEILING", "Architecture ▸ Enclose ▸ Ceiling"),
        new("ROOF", "Roof", "Architecture", "Roof by rectangle (shape and pitch in Properties). ROOFWALLS roofs the outline of the walls; grips reshape it to any outline.", "ROOF", "Architecture ▸ Enclose ▸ Roof"),
        new("ROOFEDGE", "Roof Edge", "Architecture", "Give one roof edge its own pitch or make it a gable (type a pitch, G or H first).", "ROOFEDGE", "Architecture ▸ Enclose ▸ Roof Edge"),
        new("COURTYARD", "Courtyard", "Architecture", "Cut a courtyard through a roof: two corners inside its wall line.", "COURTYARD", "Architecture ▸ Enclose ▸ Courtyard"),
        new("DORMER", "Dormer", "Architecture", "Add a gable dormer on a sloped roof plane; size it in the roof's Properties.", "DORMER", "Architecture ▸ Enclose ▸ Dormer"),
        new("STAIR", "Stair", "Architecture", "Stair: click the start, then the direction of travel", "STAIR", "Architecture ▸ Circulation ▸ Stair"),
        new("ROOM", "Room", "Architecture", "Room: click inside a space enclosed by walls (ROOMRECT draws one by corners)", "ROOM", "Architecture ▸ Room ▸ Room"),
        new("ROOMSCHEDULE", "Rooms", "Architecture", "Room finish schedule", "ROOMSCHEDULE", "Architecture ▸ Room ▸ Rooms"),
        new("MOVE", "Move", "Architecture", "Move the selection by a base point and a destination, or a typed distance (MV)", "MOVE", "Architecture ▸ Modify ▸ Move"),
        new("COPY", "Copy", "Architecture", "Copy the selection; each click makes another copy (CO)", "COPY", "Architecture ▸ Modify ▸ Copy"),
        new("ROTATE", "Rotate", "Architecture", "Rotate the selection about a picked centre, or by a typed angle (RO)", "ROTATE", "Architecture ▸ Modify ▸ Rotate"),
        new("MIRROR", "Mirror", "Architecture", "Mirror a copy of the selection about an axis by two points; MIRROR MOVE mirrors in place (MM)", "MIRROR", "Architecture ▸ Modify ▸ Mirror"),
        new("ALIGN", "Align", "Architecture", "Bring a line of an element onto a parallel reference line (AL)", "ALIGN", "Architecture ▸ Modify ▸ Align"),
        new("ARRAY", "Array", "Architecture", "Copy the selection into an evenly spaced row (ARRAY n)", "ARRAY", "Architecture ▸ Modify ▸ Array"),
        new("SNAP", "Snap", "Architecture", "Turn object snaps on or off (F3). Shift holds 0/90° while picking.", "SNAP", "Architecture ▸ Modify ▸ Snap"),
        new("LEVEL", "Level", "Architecture", "Add a level above the highest", "LEVEL", "Architecture ▸ Datum ▸ Level"),
        new("GRID", "Grid", "Architecture", "Grid line by two points", "GRID", "Architecture ▸ Datum ▸ Grid"),
        new("DIM", "Linear", "Annotate", "Dimension: click walls, grids, doors or points, Enter or right-click, then click where the line goes. Between parallel walls it measures square to them; otherwise horizontal or vertical as you pull it.", "DIM", "Annotate ▸ Dimension ▸ Linear"),
        new("DIMALIGNED", "Aligned", "Annotate", "Dimension along the line through the first two points", "DIMALIGNED", "Annotate ▸ Dimension ▸ Aligned"),
        new("TEXT", "Text", "Annotate", "A text note: click where it goes, then type it in Properties (TEXT words... sets the words)", "TEXT", "Annotate ▸ Text ▸ Text"),
        new("LEADER", "Leader", "Annotate", "A note with a leader: click the point the arrow points at, then where the text goes", "LEADER", "Annotate ▸ Text ▸ Leader"),
        new("TAG", "Tag", "Annotate", "Tag an element: click it, then where the tag goes. Doors and windows show their mark, walls and others their type, rooms their name and number.", "TAG", "Annotate ▸ Tag ▸ Tag"),
        new("SCOLUMN", "Column", "Structure", "Place a structural column", "SCOLUMN", "Structure ▸ Structure ▸ Column"),
        new("BEAM", "Beam", "Structure", "Beam by two points", "BEAM", "Structure ▸ Structure ▸ Beam"),
        new("SELECT", "Select", "Selection", "The selection arrow (press A). Click an element to select it — anywhere on it, even the middle of a thick wall. Drag in empty space for a box: left to right takes what is wholly inside, right to left what the box touches. Ctrl adds to the selection, Shift takes away. Esc ends any tool and clears the selection.", "SELECT", "Selection toolbar beside the view ▸ Select  (A)",
            new[] { "Press A, or click the arrow on the toolbar beside the view.", "Click an element, or drag a box.", "Selected elements show their properties on the right." }, new[] { "pick", "arrow", "window", "crossing", "choose" }),
        new("SELECTBOX", "Box Select", "Selection", "Drag a box. Left to right selects what is wholly inside it (a solid blue box); right to left selects anything it touches (a dashed green box).", "SELECTBOX", "Selection toolbar ▸ Box"),
        new("LASSO", "Lasso Select", "Selection", "Drag a freehand outline around what you want; what is wholly inside is selected. Hold Alt to take anything the lasso touches.", "LASSO", "Selection toolbar ▸ Lasso  (LA)"),
        new("SELECTSIMILAR", "Select Similar", "Selection", "Adds everything on this level of the same type as what is selected: the same wall type, the same door or window type, the same component.", "SELECTSIMILAR", "Selection toolbar ▸ Select Similar"),
        new("SELECTALL", "Select All", "Selection", "Selects everything on the current level.", "SELECTALL", "Selection toolbar ▸ Select All  (SA)"),
        new("SELECTNONE", "Clear Selection", "Selection", "Clears the selection (Esc does the same).", "SELECTNONE", "Selection toolbar ▸ Clear"),
        new("DOORCREATOR", "Door Creator", "Architecture", "Designs a parametric door: start from a preset (panel, glazed, French, barn, sliding, with sidelites or transoms), set sizes and parts, see it in elevation and 3D, and add it to the project. With a door selected it opens that door. Double-click a door's 3D view in Properties to open it too.", "DOORCREATOR", "Architecture ▸ Openings ▸ Door Creator"),
        new("WINDOWCREATOR", "Window Creator", "Architecture", "Designs a parametric window: start from a preset (hung, casement, slider, fixed, awning, arched), set sizes, lites and parts, see it in elevation and 3D, and add it to the project. With a window selected it opens that window. Double-click a window's 3D view in Properties to open it too.", "WINDOWCREATOR", "Architecture ▸ Openings ▸ Window Creator"),
        new("STOREFRONT", "Storefront and Curtain Wall", "Architecture", "Designs an aluminum storefront or curtain wall — jambs, head, sill, vertical and horizontal mullions and glass — and sets it into a wall or along its own line. Click a glass bay to drop a door in (single or pair, narrow, medium or wide stile, push bar and pull); the glass either side re-divides into equal bays no wider than the maximum. Drag a door to move it. With a storefront selected, it opens that storefront; double-click its 3D view in Properties to do the same. Commercial and storefront doors on their own are in the Door Creator.", "STOREFRONT", "Architecture ▸ Openings ▸ Storefront",
            new[] { "STOREFRONT (or select one to edit it).", "Pick the framing system, width, height and widest bay; add transom heights if you want them.", "Click a glass bay to put a door there; set it single or pair, its width, stile and swing.", "Place in a wall: click on the wall, or two points for a freestanding storefront." },
            new[] { "curtain wall", "commercial", "mullion", "glazing", "aluminum", "shop front", "entrance" }),
        new("TREE", "Tree", "Landscape", "Plants a tree where you click: shade and flowering trees, conifers and palms from the plant library. Pick the species in Properties; set height and spread on the bar above (blank for the mature size). Most trees render with a photoscanned model.", "TREE", "Landscape ▸ Plants ▸ Tree", new[] { "TREE, pick the species.", "Click to plant; keep clicking for more; Esc to finish." }, new[] { "plant", "oak", "maple", "pine", "palm", "landscape" }),
        new("SHRUB", "Shrub", "Landscape", "Plants a shrub, hedge plant, succulent or potted plant where you click.", "SHRUB", "Landscape ▸ Plants ▸ Shrub", null, new[] { "plant", "boxwood", "hedge", "hydrangea", "pot" }),
        new("GROUNDCOVER", "Grasses and Groundcovers", "Landscape", "Plants ornamental grasses, perennials such as lavender, wildflowers and groundcovers where you click.", "GROUNDCOVER", "Landscape ▸ Plants ▸ Grass & Groundcover", null, new[] { "grass", "lavender", "flowers", "perennial" }),
        new("PLANT", "Plant", "Landscape", "Plants any species from the library where you click.", "PLANT", "Command line: PLANT"),
        new("BOULDER", "Boulder", "Landscape", "Sets a boulder or a group of mossy rocks.", "BOULDER", "Landscape ▸ Plants ▸ Boulder", null, new[] { "rock", "stone" }),
        new("PLANTROW", "Row or Hedge", "Landscape", "Plants a row between two points at an even spacing on centre (set on the bar above): a hedge, a line of trees, an edge of grasses.", "PLANTROW", "Landscape ▸ Arrange ▸ Row / Hedge", new[] { "Pick the species.", "Set the spacing on the bar above.", "Click the two ends of the row." }, new[] { "hedge", "row", "spacing", "allee" }),
        new("MASSPLANT", "Mass Planting", "Landscape", "Fills an outline with plants scattered at about a spacing, none closer than 8/10 of it, the same way every time — for drifts of grasses, groundcover and shrubs.", "MASSPLANT", "Landscape ▸ Arrange ▸ Mass Planting", new[] { "Pick the species and set the spacing.", "Click round the area.", "Right-click or Enter to fill it." }, new[] { "drift", "scatter", "fill", "groundcover" }),
        new("LAWN", "Lawn", "Landscape", "Draws a lawn: click round it, right-click or Enter to finish (or click the first point). Lawns finish half an inch below paving and beds.", "LAWN", "Landscape ▸ Areas ▸ Lawn", null, new[] { "turf", "grass", "sod" }),
        new("BED", "Planting Bed", "Landscape", "Draws a planting bed of mulch (or soil) with a steel edge; the schedule gives its square feet and the cubic yards of mulch to order.", "BED", "Landscape ▸ Areas ▸ Planting Bed", null, new[] { "mulch", "edging", "bed" }),
        new("PAVING", "Paving", "Landscape", "Draws a patio, terrace or drive in brick pavers, concrete, flagstone or cobblestone.", "PAVING", "Landscape ▸ Areas ▸ Paving", null, new[] { "patio", "pavers", "flagstone", "driveway", "hardscape" }),
        new("GRAVEL", "Gravel", "Landscape", "Draws an area of gravel or decomposed granite.", "GRAVEL", "Landscape ▸ Areas ▸ Gravel", null, new[] { "dg", "decomposed granite", "rock" }),
        new("PATH", "Path", "Landscape", "Draws a path along a centre line at a width (on the bar above), mitred at the bends, in concrete, pavers, flagstone, decomposed granite or gravel.", "PATH", "Landscape ▸ Areas ▸ Path", new[] { "Pick the surface and set the width.", "Click along the centre line.", "Right-click or Enter to finish." }, new[] { "walk", "walkway", "trail" }),
        new("PLANTSCHEDULE", "Planting Schedule", "Landscape", "Every species with its botanical name, form, size, quantity and water use, and every kind of area with its square feet and the cubic yards to order.", "PLANTSCHEDULE", "Landscape ▸ Schedule ▸ Planting Schedule", null, new[] { "plant list", "legend", "quantities" }),
        new("TERRAIN", "Terrain (existing ground)", "Landscape", "Click survey points at the elevation on the bar above to build the existing ground; three or more make a surface, triangulated between the points. Elevations are survey elevations: level 1's floor is the terrain's Datum (100.00 unless you change it in Properties). Contour interval, major contours and the ground's material are in Properties.", "TERRAIN", "Landscape ▸ Grading ▸ Terrain", new[] { "Type the elevation on the bar above.", "Click each survey point; change the elevation between clicks.", "Select the terrain to set the contour interval and datum." }, new[] { "topography", "survey", "contours", "existing grade", "tin" }),
        new("TERRAINIMPORT", "Import Survey Points", "Landscape", "Reads survey points from a CSV or text file: one point a line as x, y, elevation, or point number, x, y, elevation (comma, tab or space separated). Points add to the terrain, or start one.", "TERRAINIMPORT", "Landscape ▸ Grading ▸ Import Points", null, new[] { "csv", "pnezd", "xyz", "survey" }),
        new("PAD", "Grading Pad", "Landscape", "Draws a flat pad at a survey elevation (a building pad, patio, drive or play area). The ground is cut down or filled up to it, with cut and fill slopes (H:V, on the bar above) running out from its edge to the existing ground; the daylight line shows where they meet. Pads report their cut and fill and warn of more than 4' at an edge.", "PAD", "Landscape ▸ Grading ▸ Grading Pad", new[] { "Set the elevation and the cut and fill slopes on the bar above.", "Click round the pad; right-click or Enter to finish." }, new[] { "cut", "fill", "building pad", "daylight", "finished grade" }),
        new("SPOT", "Spot Elevation", "Landscape", "Places a spot elevation that labels the finished grade (FG) and, where it differs, the existing grade (EG) at a point.", "SPOT", "Landscape ▸ Grading ▸ Spot Elevation", null, new[] { "fg", "eg", "elevation" }),
        new("SLOPEARROW", "Slope Arrow", "Landscape", "Click two points: an arrow pointing downhill labelled with the finished grade's slope in percent. Slopes under 1% are flagged, since water may stand.", "SLOPEARROW", "Landscape ▸ Grading ▸ Slope Arrow", null, new[] { "drainage", "percent", "fall" }),
        new("EARTHWORK", "Earthwork", "Landscape", "Cut and fill in cubic yards for each pad and for the whole site, and whether the site must import or export soil (bank volumes, before shrink and swell).", "EARTHWORK", "Landscape ▸ Grading ▸ Earthwork", null, new[] { "cut and fill", "volume", "cubic yards" }),
        new("SPRAY", "Spray", "Landscape", "Places pop-up sprays (4' to 17') or rotary nozzles (8' to 30'). The type sets the radius; the bar above sets the arc, where it starts and the zone. Each head shows its coverage and works out its flow in gpm.", "SPRAY", "Landscape ▸ Irrigation ▸ Spray", null, new[] { "sprinkler", "head", "nozzle", "pop-up" }),
        new("ROTOR", "Rotor", "Landscape", "Places gear-drive rotors (18' to 55') for large lawns.", "ROTOR", "Landscape ▸ Irrigation ▸ Rotor", null, new[] { "sprinkler", "head" }),
        new("BUBBLER", "Bubbler", "Landscape", "Places bubblers (0.5 gpm) or drip emitters (1 gph).", "BUBBLER", "Landscape ▸ Irrigation ▸ Bubbler", null, new[] { "emitter", "drip", "tree" }),
        new("HEADLAYOUT", "Head Layout", "Landscape", "Lays heads out head to head over a lawn: a head on every corner turning through its angle, half circles along the edges no further apart than the radius, and full circles inside, so each head throws to the next. Click inside a lawn, or click round an area and right-click.", "HEADLAYOUT", "Landscape ▸ Irrigation ▸ Head Layout", new[] { "Pick the head and radius, and set the zone.", "Click inside a lawn (or draw an outline)." }, new[] { "layout", "head to head", "coverage" }),
        new("TREEBUBBLERS", "Tree Bubblers", "Landscape", "Puts two bubblers at every tree that has none, either side of the trunk, on the zone on the bar above.", "TREEBUBBLERS", "Landscape ▸ Irrigation ▸ Tree Bubblers", null, new[] { "trees", "bubblers" }),
        new("LATERAL", "Lateral", "Landscape", "Draws a lateral (the pipe downstream of a valve) from its valve out to its heads, on a zone. SIZE PIPES works out its size.", "LATERAL", "Landscape ▸ Irrigation ▸ Lateral", null, new[] { "pipe", "pvc" }),
        new("MAINLINE", "Mainline", "Landscape", "Draws the mainline from the backflow preventer to the valves; it is sized for the largest zone, since one zone runs at a time.", "MAINLINE", "Landscape ▸ Irrigation ▸ Mainline", null, new[] { "pipe", "main" }),
        new("DRIPLINE", "Drip Line", "Landscape", "Fills a planting bed with rows of inline drip tubing 18\" apart along its longest side; click inside a bed, or click round an area and right-click.", "DRIPLINE", "Landscape ▸ Irrigation ▸ Drip Line", null, new[] { "drip", "inline", "tubing", "bed" }),
        new("VALVE", "Valve", "Landscape", "Places zone valves in valve boxes; the zone number counts up with each one.", "VALVE", "Landscape ▸ Irrigation ▸ Valve", null, new[] { "zone", "valve box" }),
        new("CONTROLLER", "Controller", "Landscape", "Places the irrigation controller, with enough stations for the zones.", "CONTROLLER", "Landscape ▸ Irrigation ▸ Controller", null, new[] { "timer", "clock", "stations" }),
        new("BACKFLOW", "Backflow Preventer", "Landscape", "Places the backflow preventer at the point of connection; its Supply GPM (in Properties) is what each zone is checked against.", "BACKFLOW", "Landscape ▸ Irrigation ▸ Backflow", null, new[] { "poc", "point of connection", "supply" }),
        new("SIZEPIPES", "Size Pipes", "Landscape", "Works out the flow in every lateral (its heads plus the laterals that branch off it) and the mainline (the largest zone), sizes each for no more than 5 ft/s in Class 200 PVC, sizes the valves, and lists any zone that mixes head types, exceeds the supply or has no valve.", "SIZEPIPES", "Landscape ▸ Irrigation ▸ Size Pipes", null, new[] { "pipe size", "velocity", "hydraulics", "gpm" }),
        new("IRRIGATIONSCHEDULE", "Irrigation Schedule", "Landscape", "The head legend (kind, radius, arc, gpm, count), every zone with its flow, precipitation and weekly run time, the pipe by kind and size, and the equipment.", "IRRIGATIONSCHEDULE", "Landscape ▸ Irrigation ▸ Irrigation Schedule", null, new[] { "legend", "zones", "run time" }),
        new("COORDINATES", "Coordinates", "Collaborate", "The survey control and the project center. Every position is a survey easting, northing and elevation, shared with Civil Survey 4D; working in the drawing never moves it. The project center is a working point on the project, tied to the survey: plans of every level, elevations, sections and site plans are centred on it, so sheets line up. Positions (the status bar and Properties) read as survey coordinates (E 5020.0560, N 10018.6740) or as distances from the center (P  east, north); click the status bar's reading to switch. Project north is given in degrees clockwise of true north and shown as a bearing, as in Civil Survey 4D. The center can be typed in survey coordinates, picked, set to the building's middle, or taken from a linked Civil Survey 4D drawing.", "COORDINATES", "Collaborate ▸ Coordinates ▸ Coordinates", new[] { "Check the survey control (Align to Civil sets it from a linked drawing).", "Set the project center: type E and N, pick it, or use the building center.", "Choose how positions show: survey or project." }, new[] { "survey", "coordinate system", "project base point", "shared coordinates", "origin", "easting", "northing", "datum" }),
        new("SETCENTER", "Set Project Center", "Collaborate", "Click the project center in the plan. Views and sheets centre on it; no survey coordinate changes.", "SETCENTER", "Collaborate ▸ Coordinates ▸ Set Center", null, new[] { "center point", "base point", "working point" }),
        new("WPSECTION", "Section Through the Project Center", "Collaborate", "A quick section through the project center along project north (WPSECTION EAST: along project east), centred on it, as long as the building is wide or the length given (WPSECTION NORTH 120'). It goes on the sections sheet. The same command as in Civil Survey 4D.", "WPSECTION", "Command line: WPSECTION [NORTH|EAST] [length]", null, new[] { "section", "working point", "project center" }),
        new("ZOOMCENTER", "Zoom to Project Center", "Collaborate", "Centres the plan on the project center.", "ZOOMCENTER", "Collaborate ▸ Coordinates ▸ Zoom to Center", null, new[] { "zoom", "center" }),
        new("SHEETDESIGNER", "Sheet Designer", "Sheets", "Draws a title block template: the border (thin, single, heavy, double, heavy-and-thin), the zone grid round the edge, lines, boxes and lettering, fields placed where they read, viewport frames, the revision block, and where the north arrow and scale bar go. The same designer, and the same template files, as Civil Survey 4D: a template drawn in either program draws the same sheets in both. Save keeps it in this project; Save to Library puts it in the shared library (Documents\\Civil Survey 4D\\Library\\Sheets).", "SHEETDESIGNER", "View ▸ Title Block ▸ Sheet Designer", new[] { "Pick a tool on the left: Line, Box, Text, Field, Viewport, Revisions, North Arrow, Scale Bar.", "Drag on the sheet to place; drag handles to size; the properties on the right.", "Save, or Save to Library to share it." }, new[] { "title block", "template", "border", "layout", "cs4dsheet" }),
        new("SHEETTEMPLATE", "Sheet Template", "Sheets", "Chooses the title block template the open sheet is drawn with: Civil Survey 4D's (C-PLAN, C-DETAIL, S-BOUNDARY, C-TITLE), Architecture 4D's (A-PLAN, A-ELEV, A-SECT, A-SCHED, A-TITLE), the shared library's, or the project's own. TITLEBLOCK does the same.", "SHEETTEMPLATE", "View ▸ Title Block ▸ Template", null, new[] { "title block", "template" }),
        new("SHEETFIELDS", "Title Block Fields", "Sheets", "What the title blocks read: the project's values (project, client, address, job number, firm, architect, surveyor, permit...) and each sheet's own (title, number, drawn, checked, date). The same fields as Civil Survey 4D. A field left blank reads what the sheet already knows: its title, drawn and checked by, date, the project's name and the office's company name. PROJECTDATA does the same.", "SHEETFIELDS", "View ▸ Title Block ▸ Fields", null, new[] { "smart fields", "project data", "title block" }),
        new("REVISIONS", "Revisions", "Sheets", "The revision record: number or letter, date, what changed, by whom, its status, and the sheets it touches (blank for all). Each sheet's revision block shows the newest that touch it, and its REVISION field reads the latest.", "REVISIONS", "View ▸ Title Block ▸ Revisions", null, new[] { "revision", "issue", "clouds" }),
        new("SHEETNUMBER", "Number Sheets", "Sheets", "SHEETNUMBER <prefix> [start] numbers every sheet in order (A-1, A-2... or A-101 with start 101), carrying each sheet's field values and revisions to its new number.", "SHEETNUMBER", "Command line: SHEETNUMBER A- 101", null, new[] { "renumber", "sheet numbers" }),
        new("SCALEBAR", "Scale Bar", "Sheets", "Places a scale bar on the open sheet, reading the first view's scale and divided as Civil Survey 4D divides it: four round divisions coming to about two and a half inches. Run it again to remove it.", "SCALEBAR", "View ▸ Title Block ▸ Scale Bar", null, new[] { "graphic scale" }),
        new("SAVETEMPLATE", "Save Template to Library", "Sheets", "Saves the open sheet's template to the shared template library, as a .cs4dsheet file Civil Survey 4D reads too.", "SAVETEMPLATE", "Command line: SAVETEMPLATE", null, new[] { "library" }),
        new("EXPORTSTANDARDS", "Export Standards", "Sheets", "Writes the project's own templates, fields and sheet sets as a standards file (.cs4dstd) an office can share; Civil Survey 4D imports the same file.", "EXPORTSTANDARDS", "Command line: EXPORTSTANDARDS", null, new[] { "standards", "share" }),
        new("IMPORTSTANDARDS", "Import Standards", "Sheets", "Reads a standards file (.cs4dstd or .cs4dsheet, from either program) into the project, naming anything it replaces.", "IMPORTSTANDARDS", "Command line: IMPORTSTANDARDS", null, new[] { "standards" }),
        new("PLOTSHEET", "Plot Sheet", "Sheets", "Plots the open sheet to PDF, or to a PNG or JPEG picture at 150 dpi.", "PLOTSHEET", "View ▸ Title Block ▸ Plot", null, new[] { "print", "png", "jpg", "pdf" }),
        new("BATCHPLOT", "Batch Plot", "Sheets", "Plots every sheet: one PDF, or a picture per sheet. PUBLISH and PLOTALL do the same.", "BATCHPLOT", "Command line: BATCHPLOT", null, new[] { "publish", "plot all" }),
        new("GUTTERS", "Gutters and Downspouts", "Landscape", "Gutters along every eave of the selected roof (or every roof, run again to take them off), with downspouts inside the wall corners and between so no gutter run is over 35' (the roof's Downspout Spacing, a rule of thumb, not a sizing check). Each downspout elbows back to the wall, runs down it and kicks out onto a splash block, or into a rain barrel or cistern set beside it. The roof's Properties set the gutter style (5\" or 6\" K-style, half-round, box), material and the downspout size. Roofs also find their ridges, hips, valleys, eaves and rakes: ridge and hip caps in 3D, ridges heavy and valleys dashed in plan, and the lengths in the bid schedule.", "GUTTERS", "Landscape ▸ Stormwater / LID ▸ Gutters", null, new[] { "gutter", "downspout", "ridge", "hip", "valley", "eave", "drainage" }),
        new("RAINBARREL", "Rain Barrel", "Landscape", "Low impact development (LID): a rain barrel on its stand beside a downspout, which turns into its screened inlet. Common sizes (50 to 80 gal); enter the manufacturer and model of the product chosen in Properties. The LID schedule shows the roof area draining to it and how much of the design storm it keeps.", "RAINBARREL", "Landscape ▸ Stormwater / LID ▸ Rain Barrel", null, new[] { "LID", "rain barrel", "rainwater", "harvesting" }),
        new("CISTERN", "Cistern", "Landscape", "LID: an above-ground cistern (165 to 1,500 gal) on a gravel pad beside a downspout, with its capture in the LID schedule.", "CISTERN", "Landscape ▸ Stormwater / LID ▸ Cistern", null, new[] { "LID", "cistern", "tank", "rainwater" }),
        new("RAINGARDEN", "Rain Garden", "Landscape", "LID: a planted basin that takes overflow and lets it soak in: 6\" ponding over 18\" of soil mix over 12\" of drain rock, with its storage and the soil and rock to order.", "RAINGARDEN", "Landscape ▸ Stormwater / LID ▸ Rain Garden", null, new[] { "LID", "rain garden", "bioretention", "infiltration" }),
        new("STORMSCHEDULE", "LID Schedule", "Schedules", "Gutters and downspouts per roof; each rain barrel, cistern and rain garden with the roof area draining to it, the design storm's runoff (plan area x inches x 0.623 gal per SF-inch), its capacity and how much it keeps. Planning figures: confirm with the local stormwater manual.", "STORMSCHEDULE", "Landscape ▸ Stormwater / LID ▸ LID Schedule", null, new[] { "LID", "stormwater", "runoff", "capture" }),
        new("NEWELEVATIONS", "New Elevations", "Views", "North, south, east and west elevations, as views of their own for the sides that have none. The project browser lists every elevation and section under Views, placed on a sheet or not; double-click one to open it large and edit its title, scale, the side it looks at, the section line and how deep it sees, flip it, duplicate it, place it on a sheet or delete it. Changes show on its sheet too.", "NEWELEVATIONS", "Project browser ▸ Views ▸ Elevations ▸ + New elevations", null, new[] { "elevation", "section", "view", "browser", "edit view" }),
        new("DETAILS", "Details Library", "Sheets", "The details library: the project's details; standard details drawn to drafting practice (a wall section of every wall type, continuous and pad footings, floor framing at a bearing wall, joist hanger, beam on post, eave, ceiling joists at a bearing wall, window head, sill and jamb, door threshold, stair at floor framing); and the office library folder (Documents\\Architecture 4D\\Library\\Details, or the office's shared folder). Add a detail to the project and it goes onto the detail sheets (A-501...) by itself, numbered, with its title and scale; save it to the office library; export it as DXF linework for CAD, SVG, or a PNG/JPEG picture.", "DETAILS", "View ▸ Details ▸ Details", null, new[] { "detail", "standard details", "connection", "wall section", "footing", "eave", "head", "sill", "jamb", "library" }),
        new("WALLDETAIL", "Wall Section Detail", "Sheets", "The selected wall's section, cut through its base and top plates with every layer named at its thickness, as labelled linework in standard lettering at 1\" = 1'-0\": added to the project's details and the detail sheet. Also in the wall's Properties (Section → Detail) and the Section View window.", "WALLDETAIL", "Wall Properties ▸ Section → Detail", null, new[] { "wall section", "detail", "linework" }),
        new("EXPORTDETAIL", "Export Wall Section", "Sheets", "The selected wall's section as labelled linework: DXF (real inches, layers A-DETL-MCUT, A-DETL-MBND, A-DETL-HTCH, A-DETL-HIDD, A-DETL-NOTE, notes at the height that plots right), SVG, a PNG or JPEG picture, or an Architecture 4D detail file for the library.", "EXPORTDETAIL", "Wall Properties ▸ Export Section…", null, new[] { "export", "dxf", "png", "picture", "wall section" }),
        new("DETAILSHEET", "Detail Sheet", "Sheets", "Places every project detail that is not on a sheet yet on the detail sheets: the first free spot, top-left first, on the last A-5 sheet, starting A-502 when it is full.", "DETAILSHEET", "View ▸ Details ▸ Detail Sheet", null, new[] { "detail sheet", "A-501" }),
        new("BIDSCHEDULE", "Bid Schedule", "Schedules", "Everything in the drawings, measured from the model and grouped by trade in MasterFormat order: concrete (CY), framing (studs, plates, joists, board feet), sheathing (sheets), insulation, weather barriers, roofing (squares), siding, doors and windows by type, storefront, gypsum board (sheets), flooring, paint (gallons, from the coats; gypsum faces painted two coats), casework, furniture, plumbing fixtures, lighting, plants, paving and irrigation. Each line shows the quantity drawn, what to order with waste, and where it is. Export to CSV from the window; BIDSHEET puts it on a schedule sheet.", "BIDSCHEDULE", "View ▸ Details ▸ Bid Schedule", null, new[] { "bid", "takeoff", "quantities", "estimate", "paint", "materials", "CSV" }),
        new("BIDSHEET", "Bid Schedule Sheet", "Schedules", "The bid schedule on a new schedule sheet (A-601...), kept up to date with the model like every schedule.", "BIDSHEET", "View ▸ Details ▸ Bid Sheet", null, new[] { "bid", "schedule sheet" }),
        new("LAYERS", "Layers", "View", "The layer selector beside Plan, 3D and Sheet, as in Civil Survey 4D: every architectural layer, named by the US National CAD Standard (A-WALL walls, A-DOOR doors, A-GLAZ windows, A-CLNG ceilings, A-CLNG-FRAM ceiling joists, S-BEAM beams, S-FRAM-ABV the structure above, A-FURN furniture, L-PLNT planting, A-ANNO-DIMS dimensions...), turned on and off in the plan, the 3D view and the sheets. Floor plan and Framing plan set the usual mix. Saved with the project; each change can be undone. LAYERS OFF A-FURN A-EQPM, LAYERS ON ALL from the command line.", "LAYERS", "The Layers drop-down beside Plan, 3D and Sheet", null, new[] { "layer", "visibility", "on off", "freeze", "NCS", "framing plan" }),
        new("WALLBUILDER", "Wall Builder", "Structure", "Wall Builder: pick the framing, what the wall sits on, and every layer — sheathing, waterproofing, insulation, stucco, brick, drywall, coats of paint — at its real thickness.", "WALLBUILDER", "Structure ▸ Framing ▸ Wall Builder"),
        new("WALLSECTION", "Wall Section", "Structure", "Wall section of the selected wall's type: every layer named at its thickness, on its foundation.", "WALLSECTION", "Structure ▸ Framing ▸ Wall Section"),
        new("SHOWFRAMING", "Show Framing", "Structure", "Show or hide the stud framing of the selected walls (or of every stud wall on this level) in 3D.", "SHOWFRAMING", "Structure ▸ Framing ▸ Show Framing"),
        new("FRAMING", "Takeoff", "Structure", "Framing takeoff: every stud, plate, header and sill, with board feet and the lumber to order.", "FRAMING", "Structure ▸ Framing ▸ Takeoff"),
        new("LIGHT", "Fixture", "Systems", "Place a lighting fixture", "LIGHT", "Systems ▸ Lighting ▸ Fixture"),
        new("LIGHTSCHEDULE", "Schedule", "Systems", "Lighting fixture schedule with power density", "LIGHTSCHEDULE", "Systems ▸ Lighting ▸ Schedule"),
        new("PLUMBING", "Fixture", "Systems", "Place a plumbing fixture", "PLUMBING", "Systems ▸ Plumbing ▸ Fixture"),
        new("CASEWORK", "Base Run", "Interiors", "Base cabinet run between two points (wall on your left)", "CASEWORK", "Interiors ▸ Casework ▸ Base Run"),
        new("UPPERS", "Wall Run", "Interiors", "Wall cabinet run between two points", "UPPERS", "Interiors ▸ Casework ▸ Wall Run"),
        new("CUTLIST", "Cut List", "Interiors", "Casework cut list with sheet estimate", "CUTLIST", "Interiors ▸ Casework ▸ Cut List"),
        new("FURNITURE", "Furniture", "Interiors", "Place furniture or equipment", "FURNITURE", "Interiors ▸ Furniture ▸ Furniture"),
        new("CREATOR", "Creator", "Interiors", "Furniture and millwork creator", "CREATOR", "Interiors ▸ Furniture ▸ Creator"),
        new("PAINT", "Paint", "Interiors", "Wall areas and paint quantities", "PAINT", "Interiors ▸ Finishes ▸ Paint"),
        new("FURNSCHEDULE", "FF&E", "Interiors", "Furniture and equipment schedule", "FURNSCHEDULE", "Interiors ▸ Finishes ▸ FF&E"),
        new("CLOUD", "Import", "As-Built", "Load a scan (LAS, XYZ, PTS) for tracing", "CLOUD", "As-Built ▸ Point Cloud ▸ Import"),
        new("CLOUDCLEAR", "Clear", "As-Built", "Hide the scan", "CLOUDCLEAR", "As-Built ▸ Point Cloud ▸ Clear"),
        new("FITWALL", "Fit Wall", "As-Built", "Fit an existing wall to the scan: click two points along its face", "FITWALL", "As-Built ▸ Extract ▸ Fit Wall"),
        new("RENDER", "Render", "Render", "Photoreal render with Blender Cycles", "RENDER", "Render ▸ Render ▸ Render"),
        new("SUN", "Sun", "Render", "Sun position from site, date and time", "SUN", "Render ▸ Render ▸ Sun"),
        new("PLAN", "Plan", "View", "Floor plan of the current level", "PLAN", "View ▸ Views ▸ Plan"),
        new("3D", "3D", "View", "Shaded 3D view", "3D", "View ▸ Views ▸ 3D"),
        new("ZOOMEXT", "Extents", "View", "Zoom to the whole model", "ZOOMEXT", "View ▸ Views ▸ Extents"),
        new("SHEET", "Sheet", "View", "New drawing sheet with a title block", "SHEET", "View ▸ Sheets ▸ Sheet"),
        new("SHEETSET", "Sheet Set", "View", "A plan sheet per storey and a schedule sheet", "SHEETSET", "View ▸ Sheets ▸ Sheet Set"),
        new("PLACEVIEW", "Place Plan", "View", "Place the current level's plan on the open sheet", "PLACEVIEW", "View ▸ Sheets ▸ Place Plan"),
        new("PLACESCHEDULE", "Place Sched.", "View", "Place a schedule on the open sheet (PLACESCHEDULE doors|windows|rooms|lighting|furniture)", "PLACESCHEDULE", "View ▸ Sheets ▸ Place Sched."),
        new("EXPORTPDF", "PDF", "View", "Print every sheet to one PDF", "EXPORTPDF", "View ▸ Sheets ▸ PDF"),
        new("ELEVATIONS", "Elevations", "View", "A sheet of the four exterior elevations, hidden lines removed (PLACEELEVATION north|south|east|west puts one on the open sheet)", "ELEVATIONS", "View ▸ Views ▸ Elevations"),
        new("SECTION", "Section", "View", "Draw a section line in plan: it looks to the left of the way you draw it, cuts walls, floors and roofs with a poché, and goes on a sections sheet", "SECTION", "View ▸ Views ▸ Section"),
        new("DOORSCHEDULE", "Doors", "View", "Door schedule", "DOORSCHEDULE", "View ▸ Schedules ▸ Doors"),
        new("WINDOWSCHEDULE", "Windows", "View", "Window schedule", "WINDOWSCHEDULE", "View ▸ Schedules ▸ Windows"),
        new("LINKCAD", "Link CAD ▾", "Collaborate", "Link CAD: link a Civil Survey 4D drawing of the same site, turn links on and off, reload, unlink. Both programs share survey coordinates.", "LINKCAD", "Collaborate ▸ Link CAD ▸ Link CAD ▾"),
        new("REFRESHCIVIL", "Reload", "Collaborate", "Reload linked drawings that were saved since they were read", "REFRESHCIVIL", "Collaborate ▸ Link CAD ▸ Reload"),
        new("PUBLISHCIVIL", "Publish", "Collaborate", "Publish footprint, floors and utility ports for Civil Survey 4D now (saving publishes them too)", "PUBLISHCIVIL", "Collaborate ▸ Link CAD ▸ Publish"),
        new("CLASH", "Clash Check", "Collaborate", "Clash check: walls, floors, doors, stairs, furniture and linked civil utilities against each other, with clearances and duplicates.", "CLASH", "Collaborate ▸ Coordination ▸ Clash Check"),
        new("ISSUES", "Issues", "Collaborate", "Clash issues: severity, owner and status, with fixes to preview and approve.", "ISSUES", "Collaborate ▸ Coordination ▸ Issues"),
        new("AUDIT", "Audit", "Collaborate", "Who changed what, by revision", "AUDIT", "Collaborate ▸ History ▸ Audit"),
        new("COMMANDS", "Commands", "Help", "List every command", "COMMANDS", "Help ▸ Help ▸ Commands"),
    };

    /// <summary>Commands with more to say than a tooltip, and those typed only on the command line.</summary>
    private static readonly HelpTopic[] Written =
    {
        new("ABOUT", "About Architecture 4D", "Help", "The version, the licence this copy runs on, and the credits.", "ABOUT", "Help ▸ Help ▸ About"),
        new("HELP", "Help", "Help", "This window: search every command and guide. F1 opens it at the command you are in.", "HELP", "Help ▸ Help ▸ Help  (F1)",
            new[] { "Type in the search box: a command (WALL), a word (stucco, anchor bolts) or a task.", "Pick a topic to read it; Run starts the command." }),
        new("SUGGEST", "Suggest a Feature", "Help", "Send an idea for Architecture 4D straight to the people who build it. Say what you are trying to do; a screenshot of the problem helps.", "SUGGEST", "Help ▸ Feedback ▸ Suggest a Feature",
            new[] { "Choose Suggestion, Problem or Question.", "Give it a short title and describe it.", "Leave an email if you want an answer.", "Send. The version and Windows version go with it; nothing from your project does." },
            new[] { "feedback", "idea", "request", "wish" }),
        new("REPORTPROBLEM", "Report a Problem", "Help", "Tell us about something that went wrong: what you did, what you expected and what happened instead.", "REPORTPROBLEM", "Help ▸ Feedback ▸ Report a Problem",
            new[] { "Describe the steps that lead to it.", "Send. The version and Windows version go with it." }, new[] { "bug", "crash", "error" }),
        new("CHECKUPDATES", "Check for Updates", "Help", "Looks for a newer version your licence's maintenance covers. Install downloads it, checks its signature, closes Architecture 4D, installs and starts the new version. Architecture 4D also checks by itself once a day and shows a notice in the status bar when there is one.", "CHECKUPDATES", "Help ▸ Updates ▸ Check for Updates",
            new[] { "Check for Updates.", "If a version is available, read what's new and press Install.", "Save your work when asked; Architecture 4D closes, installs and reopens." }, new[] { "update", "upgrade", "new version", "install" }),
        new("WHATSNEW", "What's New", "Help", "What changed in this version.", "WHATSNEW", "Help ▸ Help ▸ What's New"),
        new("LICENCE", "Licence", "Help", "Who this copy is licensed to, the licence key, until when updates are included, and releasing this computer to move the licence to another.", "LICENCE", "Help ▸ Updates ▸ Licence",
            null, new[] { "license", "key", "activate", "deactivate", "seat", "maintenance" }),
        new("COMMANDS", "Command List", "Help", "Lists every command on the command line. Type a command, or its short form (WA for WALL, WB for WALLBUILDER), and press Enter.", "COMMANDS", "Help ▸ Help ▸ Commands"),
        new("DELETE", "Delete", "Architecture", "Deletes the selected elements. Doors and windows hosted in a deleted wall go with it. Undo brings everything back.", "DELETE", "Select, then press Delete"),
        new("IFCPLACE", "Place IFC Model", "Collaborate", "Moves and turns the last imported IFC model into place: click a point on it, then where that point belongs.", "IFCPLACE", "Command line: IFCPLACE",
            new[] { "Import a model with IMPORTIFC.", "IFCPLACE, then click a point on the model.", "Click where that point belongs in this project." }),
        new("ROOFWALLS", "Roof the Walls", "Architecture", "Puts a hipped roof over the outline of the walls on the current level, with an overhang, in one step. Change pitch, overhang or gable ends in Properties afterwards.", "ROOFWALLS", "Command line: ROOFWALLS"),
        new("ROOMS", "Rooms from Walls", "Architecture", "Places a room in every space the walls on this level enclose, numbered in order. Rooms follow their walls when the walls move.", "ROOMS", "Command line: ROOMS"),
        new("ROOMRECT", "Rectangular Room", "Architecture", "Draws a room as a rectangle (two corners) where there are no walls to find it from.", "ROOMRECT", "Command line: ROOMRECT"),
        new("SITEPLAN", "Site Plan Sheet", "View", "Makes (or opens) a site plan sheet: the building's footprint on the linked civil drawing's linework, at the largest site scale that fits.", "SITEPLAN", "View ▸ Sheets, or command line: SITEPLAN"),
        new("DELETESHEET", "Delete Sheet", "View", "Deletes the open sheet. Undo brings it back.", "DELETESHEET", "Command line: DELETESHEET"),
        new("PLACEELEVATION", "Place an Elevation", "View", "Places one exterior elevation (north, south, east or west) on the open sheet. ELEVATIONS makes a sheet of all four.", "PLACEELEVATION", "Command line: PLACEELEVATION [north|south|east|west]"),
        new("LINKCIVIL", "Link a Civil Survey 4D Drawing", "Collaborate", "Links a Civil Survey 4D drawing (.cs4d) like an XRef: shown, never changed, reloaded when it is saved. LINKCAD is the same with a file picker and the list of links.", "LINKCIVIL", "Collaborate ▸ Link CAD"),
        new("ALIGNCIVIL", "Align the Site", "Collaborate", "Moves and turns a linked drawing onto the building: pick a line or point on the drawing, then the line or point of the building it belongs on.", "ALIGNCIVIL", "Collaborate ▸ Link CAD ▸ Align",
            new[] { "Link a drawing (LINKCAD) and turn it on.", "ALIGNCIVIL, then click a line or point on the drawing.", "Click the matching line or point of the building." }),
        new("NORTHARROW", "North Arrow", "View", "Chooses the office's north arrow - survey arrow, classic, compass rose, needle, modern or star, the same six Civil Survey 4D offers - and the company name set in its middle. Kept for every project; every plan and site plan draws it turned to true north.", "NORTHARROW", "View ▸ North Arrow, or command line: NORTHARROW [style] [company name]",
            null, new[] { "north", "compass", "company", "logo", "preferences" }),
        new("CIVILUNITS", "Civil Drawing Units", "Collaborate", "Says what units a linked drawing is in: Auto (believe the drawing), Feet, US Survey Feet, Inches, Metres or Millimetres. A drawing in feet is scaled ×12 into architectural inches.", "CIVILUNITS", "Command line: CIVILUNITS units [drawing]"),
        new("UNLINKCIVIL", "Unlink a Drawing", "Collaborate", "Removes a linked drawing from the project. The drawing itself is not touched.", "UNLINKCIVIL", "Command line: UNLINKCIVIL [drawing]"),
        new("CIVILVIS", "Show or Hide a Linked Drawing", "Collaborate", "Turns a linked drawing on or off in the plan and 3D views.", "CIVILVIS", "Command line: CIVILVIS [drawing]"),
        new("WALLBUILDER", "Wall Builder", "Architecture", "Builds a wall type from the frame out: wood or steel studs (or block or concrete), spacing, top plates and what the wall sits on; then every layer on each side — sheathing, building paper, house wrap, membranes, insulation, lath and stucco coats, brick, stone, siding, drywall, tile, primer and coats of paint — at its real thickness, with the wall section drawn as you build.", "WALLBUILDER", "Architecture ▸ Framing ▸ Wall Builder  (WB)",
            new[] { "Pick a wall to start from, or keep the selected wall's type.", "Choose the structure, stud size, spacing and top plates.", "Choose what it sits on: a slab, a raised floor or the floor below.", "Add layers to the exterior side (outside face first) and the interior side (frame first); set thicknesses and coats.", "Save the wall type, apply it to the selected walls, or start drawing with it." },
            new[] { "wall type", "assembly", "stud", "steel", "stucco", "brick", "siding", "drywall", "paint", "coats", "sheathing", "waterproofing", "foundation", "slab", "raised floor" }),
        new("WALLSECTION", "Wall Section", "Architecture", "The wall section of the selected wall's type: every layer labelled with its thickness, on its slab, stem wall or floor, with the plates, sill and anchor bolts. Exports to SVG.", "WALLSECTION", "Architecture ▸ Framing ▸ Wall Section, or Section View in a wall's Properties",
            null, new[] { "detail", "section", "profile" }),
    };

    /// <summary>How to do the main tasks, across commands.</summary>
    private static readonly HelpTopic[] Guides =
    {
        new("guide-start", "Getting started", "Guides", "Architecture 4D draws a building as a model: walls, floors, roofs, doors and windows that know what they are. Plans, 3D, sections, elevations, schedules and sheets all come from the same model.",
            Steps: new[] { "Files ▸ Sample opens a finished house to look around.", "Files ▸ New starts a project with two levels.", "Draw walls (WALL), add doors and windows (DOOR, WINDOW), floors and a roof.", "Switch between Plan and 3D with the tabs above the view.", "Type commands on the command line at the bottom; COMMANDS lists them, F1 opens help." }),
        new("guide-walls", "Drawing walls", "Guides", "Walls are drawn by clicking their corners. Each wall is built from its wall type, a layered assembly made in the Wall Builder.",
            Steps: new[] { "Start WALL (WA). Pick the wall type in Properties.", "In the bar above the view choose to place from the center line, exterior face or interior face.", "Click the start and each corner; Esc or right-click finishes. Drawn clockwise, the exterior faces out.", "Select a wall to change its type, height or top level in Properties." },
            Keywords: new[] { "location line", "center line", "face", "draw" }),
        new("guide-layers", "Seeing a wall's layers and framing in 3D", "Guides", "Select a wall: Properties shows it standing in 3D, every layer stepped back and in its own colour, and a check box for every layer and for the frame. Double-click the 3D view to open the Wall Builder; Wall Builder ▸ Layer colours sets the colours. Untick layers to see the framing, the waterproofing or any layer on its own in 3D. Plans and quantities always keep every layer.",
            Steps: new[] { "Select the wall.", "Tick Framing to show the studs, plates and headers (with the cavity insulation between them).", "Untick the layers you want to see through, or use Frame only / Waterproofing / All layers.", "SHOWFRAMING does the same for every stud wall on the level at once." },
            Keywords: new[] { "hide layer", "framing", "x-ray", "waterproofing", "insulation" }),
        new("guide-civil", "Working with Civil Survey 4D", "Guides", "Link the civil drawing of the site so the building sits on the real survey: LINKCAD links it, ALIGNCIVIL lines it up, SITEPLAN puts both on a sheet, and the project publishes a coordination package Civil Survey 4D reads back.",
            Steps: new[] { "LINKCAD and pick the .cs4d drawing.", "If its units are wrong, CIVILUNITS.", "ALIGNCIVIL to line the site up with the building.", "SITEPLAN for a site plan sheet.", "Saving publishes the coordination package for Civil Survey 4D." }),
        new("guide-landscape", "Landscaping the site", "Guides", "The Landscape tab plants and surfaces the site: trees, shrubs, grasses and groundcovers from the plant library, rows and hedges, mass planting, lawns, mulched beds, paving, gravel and paths. Plants show as light stand-ins while you work and as photoscanned models in renders; the planting schedule lists them all.",
            Steps: new[] { "LAWN round the yard; BED for planting beds; PAVING and PATH for hardscape.", "TREE, SHRUB and GROUNDCOVER to plant; PLANTROW for hedges; MASSPLANT to fill a bed.", "Select a plant to change its species or size.", "PLANTSCHEDULE for the plant list; RENDER with plants for the photoreal view." },
            Keywords: new[] { "landscape", "planting", "garden", "yard", "site" }),
        new("guide-grading", "Grading and irrigating the site", "Guides", "Landscape ▸ Grading builds the existing ground from survey points and grades it with pads; Landscape ▸ Irrigation lays out heads, drip, pipe and valves, and checks every zone. Plants, lawns, beds and heads sit on the finished grade.",
            Steps: new[] { "TERRAIN or Import Points for the existing ground.", "PAD for the building pad, patio and drive; EARTHWORK for cut and fill.", "SPOT and SLOPE ARROW to label grades and drainage.", "BACKFLOW, then HEAD LAYOUT in each lawn, DRIP LINE in each bed, TREE BUBBLERS.", "VALVE for each zone, LATERAL and MAINLINE, CONTROLLER.", "SIZE PIPES, then the IRRIGATION SCHEDULE." },
            Keywords: new[] { "grading", "irrigation", "sprinkler", "drainage", "earthwork" }),
        new("guide-render", "Photoreal rendering", "Guides", "RENDER sends the model to Blender's Cycles path tracer (free, from blender.org) for photoreal images with real light, soft shadows, reflections and glass. Pick a photographed HDRI sky — sun, partly cloudy, overcast, sunset or dawn, night with a moon, a city, or an interior studio — and turn on realistic textures: brick, stucco, lap siding, stone, wood floors, tile, roofing and a lawn, each at its real size. Skies and textures are Poly Haven's (CC0) and download once.",
            Steps: new[] { "Install Blender 4.x once.", "Set the sun for the site, date and time (SUN).", "RENDER: pick a sky, its brightness and turn, the exposure and quality.", "Tick realistic textures and the ground, and render." },
            Keywords: new[] { "render", "photoreal", "cycles", "blender", "lighting", "shadows" }),
        new("guide-updates", "Updates and your licence", "Guides", "Architecture 4D checks for updates once a day. When one is available a notice appears in the status bar; Install downloads it, checks it is signed by the publisher, closes, installs and reopens. Updates are included while maintenance is active; the licence itself never expires.",
            Keywords: new[] { "update", "maintenance", "licence", "license" }),
        new("guide-feedback", "Suggestions and problems", "Guides", "Help ▸ Suggest a Feature and Help ▸ Report a Problem send your note straight to the people who build Architecture 4D. Suggestions shape what comes next.",
            Keywords: new[] { "feedback", "idea", "bug" }),
    };

    /// <summary>Every topic: written entries win over ribbon entries for the same command; guides last.</summary>
    public static IReadOnlyList<HelpTopic> Topics { get; } = Written
        .Concat(Ribbon.Where(r => !Written.Any(w => w.Id == r.Id)))
        .Concat(Guides)
        .ToList();

    public static HelpTopic? ForCommand(string command) =>
        Topics.FirstOrDefault(t => string.Equals(t.Command, command, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Topics matching every word of the query, best first: a command named exactly, then words in
    /// the title, then keywords, then anywhere in the text.
    /// </summary>
    public static IEnumerable<HelpTopic> Search(string query)
    {
        var words = (query ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0) return Topics.OrderBy(t => t.IsGuide ? 0 : 1).ThenBy(t => t.Category).ThenBy(t => t.Title);
        int Score(HelpTopic t)
        {
            int s = 0;
            foreach (var w in words)
            {
                bool Has(string? x) => x != null && x.Contains(w, StringComparison.OrdinalIgnoreCase);
                if (string.Equals(t.Command, w, StringComparison.OrdinalIgnoreCase)) s += 100;
                else if (Has(t.Title)) s += 20;
                else if (t.Keywords?.Any(Has) == true) s += 12;
                else if (Has(t.Command)) s += 10;
                else if (Has(t.Summary) || t.Steps?.Any(Has) == true || Has(t.Where)) s += 3;
                else return 0;
            }
            return s;
        }
        return Topics.Select(t => (t, s: Score(t))).Where(x => x.s > 0).OrderByDescending(x => x.s).ThenBy(x => x.t.Title).Select(x => x.t);
    }
}
