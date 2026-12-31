# Architecture 4D

Building design and BIM for architects and interior designers. It is the companion to
**Civil Survey 4D**:

- **Same workspace.** It uses Civil Survey 4D's workspace: ribbon, command line, panels, theme and
  icons.
- **Shared coordinates.** It shares Civil Survey 4D's survey coordinates.
- **Two-way link.** It reads Civil Survey 4D's site data and publishes the building back to it.

It is built to replace Revit for residential and light-commercial work. This first version is the
foundation. `docs/ROADMAP.md` lists every requirement in the development spec and how far each one
has got.

The sample house, exported to glTF and viewed in three.js:

![The sample house](docs/images/sample-house.png)
![Its ground floor, with the upper floor and roof hidden](docs/images/sample-house-ground-floor.png)

## What it does today

- **Parametric building elements:**
  - layered walls with mitred corners and T-joins;
  - doors and windows that cut their host wall;
  - floors, with joists from their assembly or a set size, shown in 3D on request;
  - ceilings at a height above their floor or hung from the floor above, with ceiling joists
    (size, spacing, direction); the plan of the floor below shows the joists and beams above dashed,
    with framing notes;
  - roofs: flat, shed, gable, hip, mansard and gambrel, on any outline (L, T, U, bays), with
    valleys where wings meet; ROOFWALLS roofs the outline of the walls. ROOFEDGE gives one edge
    its own pitch or makes it a gable, COURTYARD cuts an open courtyard through a roof, and DORMER
    adds a gable dormer with a window; the roof's Properties list its edges and dormers. Roofs find
    their ridges, hips, valleys, eaves and rakes: ridge and hip caps in 3D, ridges heavy and valleys
    dashed in plan. Roofing types: asphalt shingle, standing seam, clay tile, concrete tile, slate,
    corrugated metal and low-slope modified bitumen. GUTTERS (or the roof's Properties) puts gutters
    on every eave and downspouts inside the corners and between, onto splash blocks or into a rain
    barrel or cistern beside them;
  - stairs, with riser layout and rule warnings, drawn in plan to drafting standards: a break line
    at the 4' cut, treads beyond it dashed, a walk line with UP on its floor and DN on the floor above;
  - beams and columns;
  - rooms, levels and grids. Click inside walls to place a room; it follows the walls when they move.
- **Component library** (what other programs call families) of 33 built-in parametric components:
  - doors and windows;
  - columns;
  - light fixtures;
  - plumbing fixtures;
  - furniture and appliances.

  Components are JSON with formula-driven geometry (`3'-6"`, `1 1/2"`, `900mm`, `if(...)`). Every
  component is validated before use. Every component has an editable base offset.
- **The 3D view.** Cut through any level (4' above its floor) to see inside, X-ray the walls and
  roofs, or Walk through at eye height (W A S D, Page Up/Down between levels). Click anything to
  select it (it shows orange) and edit it in Properties; click the same spot again for what is
  behind; double-click to fly to it.
- **Layers.** The Layers drop-down beside Plan, 3D and Sheet turns National CAD Standard layers on
  and off (walls, doors, ceilings, ceiling joists, the structure above, furniture, MEP, site,
  annotation...) in plan, 3D and on sheets; Floor plan and Framing plan presets; saved with the
  project and undoable. LAYERS from the command line.
- **Furniture and millwork creator.** Make tables, built-ins, media walls and banquettes to any
  size. They become real families that schedule and export.
- **Wall framing.** Every wood stud wall is framed: plates, studs on 16" or 24" centres, doubled
  corners, backing where walls tee in, and king and jack studs, a header, a sill and cripples at
  each opening. SHOWFRAMING shows the bare frame in 3D; FRAMING lists the takeoff with board feet
  and the stock lengths to order.
- **Framing view (FRAMINGVIEW).** A wall's framing large, with the pipes, cable and boxes in it and
  the holes bored for them: select, delete, add and drag studs (the hand edits stay with the wall),
  its conflicts, its cut list, and a systems section cut wherever you click. CUTLISTFRAMING lists
  every piece of every wall by mark, cut to the 1/16", with the stock board each is cut from (packed
  longest first with a saw kerf) and the boards to order.
- **Help tab.** Help (F1) has a topic for every command — where it is, what it does, the steps,
  and a Run button — and guides to the main tasks, all searchable. What's New shows the release
  notes. Suggest a Feature and Report a Problem send a note straight to us (website `/api/feedback`,
  kept in Supabase against the seat). Check for Updates, and a quiet check once a day, offer a new
  version in the status bar; Install downloads it, checks its signature, closes, installs and
  restarts. Every command must have a help topic: the smoke run fails without one.
- **Wall Builder (WALLBUILDER, WB).** Build a wall type from the frame out:
  - framing: wood studs (2x4 to 2x12) or steel studs (SSMA sizes), spacing, one or two top
    plates; or a concrete block or concrete core;
  - what it sits on: a slab (pressure-treated sill and anchor bolts), a raised floor on a stem
    wall over a crawl space, or the floor below;
  - every layer at its real thickness: sheathing, building paper, house wrap and membranes,
    rigid insulation, lath and stucco coats, brick, stone, siding, drywall, tile, primer and coats
    of paint (each coat adds its dry film);
  - a live wall section and profile as it is built.

  Draw walls from their center line, exterior face or interior face (the options bar above the
  view). In Properties a selected wall shows its profile, opens its section view (WALLSECTION, with
  SVG export) and has a check box for every layer and the frame, so the frame, the waterproofing
  or any layer can be seen alone in 3D. `a4d wall-section` draws a section as SVG.
- **Clash checks.** CLASH tests the model against itself and against the pipes and structures of
  linked Civil Survey 4D drawings. Only solids that run into each other by more than 1/2" count,
  so faces that touch do not; doors in their own walls, walls with their floors and roofs, and
  beams on their bearings are never tested. It also finds utilities and stairs through walls and
  floors with no opening, utilities closer than 6" to the building, furniture in the clear floor
  at a door, and copies modelled twice. Each clash becomes a numbered issue with its severity,
  owner and status, saved with the project. For an issue, the program proposes fixes it has
  proven clear on a copy: slide a door or window along its wall, move furniture within its room,
  or cut a floor opening. Nothing changes until a fix is approved; it is then applied as one undo
  step and checked again. After every edit the changed elements are checked at once.
- **Parametric cabinets** with casework runs that fill a wall with standard boxes and a filler.
  Cut lists include a sheet estimate.
- **Schedules** as CSV:
  - doors;
  - windows;
  - room finishes;
  - lighting (with power density);
  - furniture and equipment;
  - casework cut list;
  - framing takeoff and the framing cut list;
  - wall paint;
  - the bid schedule (BIDSCHEDULE): everything in the drawings by MasterFormat trade, with the
    quantity drawn, what to order with waste (cubic yards, 4x8 sheets, gallons, squares, pieces) and
    where it is - concrete, framing, sheathing, insulation, roofing, siding, gutters, doors and
    windows, drywall, flooring, paint, casework, fixtures, lighting, MEP pipe and fittings, plants,
    paving, irrigation and LID;
  - stormwater and LID; MEP connections and fittings; MEP conflicts.
- **Sheets and PDF.** Drawing sheets (ARCH D, ARCH C, Letter, ISO A1 and others) with a title
  block. Floor plans go on at a standard scale (1/4" = 1'-0", 1/8" = 1'-0"...), with room tags,
  door and window marks, grid bubbles and a view title. Door, window and room schedules go on as
  tables. SHEETSET makes a plan sheet per storey, an elevation sheet and a schedule sheet. Drag
  views on the sheet; EXPORTPDF prints every sheet to one vector PDF. Title blocks are Civil Survey
  4D's: the same sheet designer (SHEETDESIGNER), templates, smart fields (SHEETFIELDS), revision
  block (REVISIONS), sheet sets, scale bar and standards files, so an office's sheets match in both
  programs; PLOTSHEET and BATCHPLOT print to PNG or JPEG as well.
- **Details library (DETAILS).** Standard details drawn as labelled linework in capitals: a wall
  section of every wall type, continuous and pad footings, floor framing at a bearing wall, joist
  hanger, beam on post, eave, ceiling joists at a bearing wall, window head, sill and jamb, door
  threshold, stair at floor framing, gutter, splash block, rain barrel, cistern and rain garden.
  Add one to the project and it goes onto the detail sheets (A-501...) by itself; save details to
  the office library; export DXF (detail layers, notes at plotting height), SVG or a picture. A
  wall's Properties add its section as a detail (WALLDETAIL) or export it (EXPORTDETAIL).
- **Annotation.** DIM measures between walls (face or center), grid lines, doors, windows or
  points, and stays attached when they move; DIMALIGNED measures along a slope. TEXT and LEADER
  place notes; TAG labels a door, window, fixture or cabinet. All of it prints on sheets.
- **Elevations and sections.** ELEVATIONS puts all four elevations on one sheet; SECTION draws a
  cut line in plan and puts the section on a sheet. Both are hidden-line views from the model,
  with level marks and a ground line; sections fill the cut walls and floors. The section line
  shows in plan with its view and sheet number. The project browser lists every elevation and
  section, on a sheet or not; double-click one to edit it on its own (title, scale, side, section
  line, depth, flip, duplicate, place on a sheet). NEWELEVATIONS makes N, S, E and W views.
- **MEP (MEP tab).** Pipe, duct, conduit and cable drawn the way they are built: each turn snaps to
  a fitting the material makes (waste 1/16, 1/8 and 1/4 bends; PEX, copper and duct 45s and 90s;
  conduit field bends), and an odd angle is flagged. Fittings are drawn with their hubs and
  couplings; waste falls 1/4" per foot. Runs start and end on connectors: fixture rough-ins, water
  heaters, furnaces, air handlers, diffusers, receptacles, switches and the panel (set in the stud
  cavity). MEPCONNECTIONS lists every bend, tee, wye, coupling, stub-out, trap adapter, boot and box
  connector, and open ends; MEPCHECK lists the holes bored through studs, plates and joists against
  the framing limits (IRC R602.6 and R502.8 as samples) and every conflict with headers, beams,
  columns and other runs. A systems section through any wall shows what runs inside it.
  MEPSIZE sizes every run from what it serves, traced from its source: drainage fixture units for
  waste (a water closet needs 3"; a drain never shrinks downstream), supply fixture units and gallons
  per minute for cold and hot water, vents at half their drain, airflow for duct, gas input over the
  longest run from the meter, and the wire a circuit's breaker needs; RESIZEMEP fixes what is
  undersized in one undo step. AUTOCIRCUIT puts receptacles, lights and equipment on circuits, and
  PANELSCHEDULE lists each panel space by space - breaker, wire, load and phase - with the dwelling
  demand load (NEC 220.82) against the main; PANELSHEET puts it on a sheet. The code tables are
  samples, labelled as such.
  HVACLOADS works out heating and cooling loads room by room from the model - exterior walls found
  where no room is beyond them, their windows with the sun on each by the way it faces, the attic
  ceiling, the slab edge, infiltration, people, appliances and lights - for the design conditions
  set in HVACDESIGN, with each room's airflow and the furnace and air conditioner sizes. APPLYLOADS
  sets the diffusers and equipment to match, so MEPSIZE sizes the ducts for real airflow. A
  simplified method on the lines of ACCA Manual J, labelled as such.
- **Export:**
  - IFC4, with storeys, spaces, openings and property sets;
  - glTF/GLB, with PBR materials, glass, real light fixtures and BIM data;
  - OBJ.
- **Photoreal rendering** through Blender Cycles, with a sun computed from the site and date, a
  library of 21 photographed skies (day, overcast, sunset, night and interior light) and a moon for
  night scenes, photographed textures at their real size, and plants rendered as photoscanned models
  of their species, one of a model's variants per plant. Water renders clear and rippled. The glTF
  also opens in Twinmotion, Unreal, D5, Enscape, KeyShot and others; EXPORTUNREAL writes a folder
  with the GLB, the scanned plant models and every plant's placement. See `docs/RENDERING.md`.
- **Video (Render tab).** Walkthroughs from camera keys taken in the 3D view, as a video straight
  from the 3D view (Motion-JPEG AVI) or photoreal through Blender (MP4); and build-sequence videos:
  site, foundation, bare framing, floors, roof, MEP rough-in, close-in, openings, finishes, fixtures,
  furniture and landscape, step by step and captioned, or the design in the order it was drawn.
- **Storefront and curtain wall (Architecture ▸ Openings ▸ Storefront):** aluminum jambs, head, sill,
  mullions and glass in storefront or curtain wall framing. Click a glass bay to drop in a door
  (single or pair, narrow, medium or wide stile) and the glass re-divides into equal bays; set it into
  a wall, which cuts its opening, or along its own line.
- **Landscape (Planting, Grading and Irrigation tabs):**
  - trees, shrubs, grasses, flowers, groundcovers, boulders, stones and stumps from a library of 53
    with botanical names, sizes and water use, most with a photoscanned model (Poly Haven, CC0)
    that PLANTMODELS downloads; shrubs, flowers, groundcovers and rocks then show as the scanned
    model in the 3D view (the dense tree scans are used in renders); rows and hedges, mass planting, lawns, planting beds, paving, gravel
    and paths; a planting schedule with quantities and the cubic yards to order;
  - grading: the existing ground from survey points or a CSV, with contours; pads that cut and fill
    out to the existing grade at a slope; spot elevations, slope arrows and an earthwork schedule;
    plants, lawns, beds, paths and sprinklers sit on the finished grade;
  - irrigation: sprays, rotary nozzles, rotors, bubblers and emitters with coverage and flow; head
    layout head to head, drip lines, tree bubblers; laterals, mainline, valves, controller and
    backflow; pipes sized for their flow and each zone checked; an irrigation schedule;
  - low impact development: rain barrels and cisterns in common sizes (manufacturer and model
    entered from the product chosen), rain gardens, and the LID schedule with the roof area draining
    to each, the design storm's runoff and how much is kept;
  - water features: ponds with a stone edge, pools and reflecting pools with coping, fountains.
- **Coordinates (Collaborate tab):** the survey stays the one coordinate system, shared with Civil
  Survey 4D. A project center is the working center: plans, elevations, sections and site plans centre
  on it, so sheets line up, and positions read in survey coordinates or from the center. The center
  and the building's rotation (project north) are shared with Civil Survey 4D both ways.
- **North arrows (NORTHARROW):** six styles with the company name in the middle, kept as an office
  preference, drawn on every plan and site plan turned to true north.
- **Link CAD (Civil Survey 4D).** The two programs link each other's files the way AutoCAD XRefs
  do; they share no code. Both work in the same survey coordinates, through the project's survey
  point. The Link CAD menu (Collaborate tab) does the following:
  - links the civil drawing of the same site. It is read only and checksummed. Its lot lines,
    curbs and other linework, its labels, its terrain, pipes, structures and survey points show
    on the site plan (the lowest storey) and in 3D;
  - **converts the units.** The drawing's own units (`$INSUNITS`) are believed. Civil feet are
    read as feet, so one civil foot is 12 architectural inches; the ×12 is done by reading feet
    as feet. A drawing in inches is divided by 12, and metres and US survey feet are converted.
    The units can be set on the link (CIVILUNITS);
  - **converts the labels to architectural.** Decimal feet and elevations become feet and inches
    (`125.43'` → `125'-5 3/16"`, `FF 100.25` → `FF 100'-3"`). They are drawn at 3/32" on the
    plan's scale, the size of this program's own notes; bearings and stations are left alone;
  - **translates dimensions.** Civil's dimensions and courses are measured again from their
    points and lettered in feet and inches (`100.00'` → `100'-0"`; bearings are kept). Civil's
    own DXF picture of them is skipped, so they aren't drawn twice;
  - **works the other way too, in 3D.** Every save publishes the building for Civil as 3D
    elements: one mesh per wall, floor, roof, door, window, stair and fixture, with its category,
    storey, type and colour, plus the storeys with their plan cut height (4'-0"), all in survey
    coordinates. Civil Survey 4D shows them in 3D and cuts its plans and sections from them, the
    way Revit cuts plans from the model;
  - **makes a site plan sheet.** SITEPLAN (and SHEETSET, when a drawing is linked) puts the
    site plan on A-001. It shows the building's outline and roof plan over the civil linework,
    with Civil's dimensions and labels in feet and inches at 3/32", a north arrow true to the
    survey, and the survey point. The scale is the largest that fits: 1/8" or 1/16" = 1'-0", or
    an engineer's scale (1" = 20', 30', 40'...). It prints to PDF with the rest of the set;
  - **aligns the site.** ALIGNCIVIL takes two corners on the civil drawing and the model points
    that belong there, and sets the project's survey point and angle to north. Civil Survey 4D
    reads the same survey point. The fit only moves and turns. If the distances disagree, it
    names the units that are wrong (for example, a foot drawing read as inches is 12 times too
    small) instead of stretching. A drawing that lands far from the building is reported when it
    is linked;
  - turns each link on or off. A link that is off is not drawn and not clash checked;
  - reloads and unlinks drawings, and publishes this project for Civil.

  Links reload whenever the project opens. While it is open, a notice in the status bar says when
  the civil drawing has been saved again, and a click reloads it. Links keep a path relative to
  the project, so a job folder can be moved. Every save also writes `<project>.a4d-civil.json`
  beside the project, with the footprint, floor elevations and utility ports. Civil Survey 4D
  links that file the same way.
- **IFC import** from ArchiCAD, Revit, Vectorworks, Allplan or any program that writes IFC 2x3 or
  IFC4 (IMPORTIFC, or `a4d import-ifc`):
  - **what comes in:** walls, slabs, roofs, doors, windows, stairs, railings, columns, beams,
    ceilings, furniture and fixtures, as elements of this model. Each keeps its category, storey,
    type, name, mark and colour; storeys become levels;
  - **units:** the file's own (millimetres, metres, feet, inches), converted to feet;
  - **shapes:** swept profiles (rectangle, circle, I-beam, any outline, outlines with voids),
    faceted and shell breps, triangulated and polygonal face sets, mapped items, roofs clipped by
    half spaces, blocks and rails. Door and window openings are cut out of their walls;
  - **placement:** the file's map conversion puts the model on the survey; a project without a
    survey point takes the file's. Without one, IFCPLACE lines the model up by two points,
    moving and turning only, and says when the distances disagree;
  - **as elements of this model:** imported elements are cut in plan 4'-0" above their storey,
    shown in 3D, clash checked, scheduled and exported. Importing the same file again replaces
    them. Their shape is edited in the program they came from. This program's own IFC export
    now writes its survey placement (IfcMapConversion), so others place it the same way.
- **As-built from scans:**
  - load LAS or XYZ point clouds;
  - fit an existing wall to the scan with a measured thickness and a confidence score;
  - accept it into the model as Existing.
- **Editing in plan:**
  - move, copy, rotate, mirror, align and array the selection (MOVE, COPY, ROTATE, MIRROR, ALIGN,
    ARRAY, or MV, CO, RO, MM, AL), each as one undo step;
  - mirror keeps a mirrored copy by default (MIRROR MOVE mirrors in place); walls keep their
    exterior on the mirrored side and doors swap hands;
  - drag the grips of the selection (or click a grip, then the new point): wall, beam and grid
    ends, and the corners of floors, ceilings, rooms and roofs. A wall's corner moves with its end
    and doors stay where they are; an outline that would cross itself is refused;
  - outlines have a diamond grip mid-edge: drag it to add a corner there. Ctrl+click a corner, or
    drop it on the corner next to it, to remove it (three corners at least);
  - an arrow grip just outside each edge slides the whole edge in or out; the corners at its ends
    move along the neighbouring edges, and the new outline is previewed while dragging;
  - grid lines can be selected in plan (on the line or its bubble), then renamed, moved, copied,
    rotated, mirrored, deleted, or spaced by typing into their temporary dimension;
  - joined walls follow a moved wall, and doors and windows go with their wall or slide along it;
  - object snaps (endpoint, intersection, midpoint, perpendicular, nearest), 15° polar steps and
    rounded lengths while picking; Shift holds 0/90°, F3 turns snaps off;
  - temporary dimensions on the selection: click a value and type a new one to move the element;
  - typed distances, lengths and angles on the command line while a tool waits for a pick.
- **Transactions:** every edit is undoable, revisioned and audited. Only what changed is rebuilt.

## Projects

| Project | What it is | Runs on |
|---|---|---|
| `src/Architecture4D.Core` | The building model, families, exporters, civil link, as-built, rendering bridge | .NET 8, any OS |
| `src/Architecture4D.Cli` | `a4d`, the command line | .NET 8, any OS |
| `src/Architecture4D.App` | The desktop program (WPF) | Windows |
| `tests/Architecture4D.CoreTests` | 173 checks on the core | .NET 8, any OS |

## Build and run

```
dotnet build Architecture4D.sln
dotnet run --project tests/Architecture4D.CoreTests
dotnet run --project src/Architecture4D.App              # Windows
```

The command line:

```
a4d sample house.a4d
a4d info house.a4d
a4d export house.a4d house.ifc        # or .glb, .obj
a4d import-ifc house.a4d archicad.ifc
a4d schedules house.a4d schedules/
a4d sheets house.a4d house.pdf      # --size letter, --save
a4d link-civil house.a4d site.cs4d
a4d clash house.a4d clashes.csv     # --save records the issues; exits 2 on a high-severity clash
a4d publish-civil house.a4d
a4d render house.a4d house.png --samples 256
a4d fit-wall scan.las 1,0,1 10,0,1.5 5,0,8
```

## Documents

- `docs/Architecture 4D Development Spec v1.0.docx`: the development spec
- `docs/ROADMAP.md`: requirement-by-requirement status, and what comes next
- `docs/ARCHITECTURE.md`: structure, what was reused from Civil Survey 4D, units and axes, the civil link
- `docs/RENDERING.md`: rendering with Blender Cycles and other renderers

Rule checks such as stair limits use sample values that are labelled "not verified".
Architecture 4D never claims that a design complies with a building code.
