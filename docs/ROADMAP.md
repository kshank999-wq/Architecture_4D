# Roadmap and requirement status

Every requirement in *Architecture 4D Development Spec v1.0* (`docs/Architecture 4D Development Spec v1.0.docx`)
with what exists today. The spec's rule applies here too: a requirement is **Done** only when real
code does the work and a test checks it. A screen or a stub doesn't count.

- **Done**: implemented and covered by `tests/Architecture4D.CoreTests` (initial scope, noted).
- **Partial**: real and working, but some of the requirement is missing (listed).
- **Not started**: nothing yet.

"Compiled only" means the WPF program builds in CI but nobody has run it on Windows yet.

| ID | Requirement | Status | What exists / what is missing | Where |
|---|---|---|---|---|
| PRD-01 | Project initiation | Partial | New project with levels, survey origin, Civil link, sample house. No templates or setup wizard. | `Model/Project.cs`, `SampleProject.cs` |
| PRD-02 | Architectural authoring | Partial | Walls, openings, floors, roofs, stairs, rooms, casework, furniture and lighting. See the rows below. | |
| PRD-03 | Coordination and delivery | Partial | IFC4, glTF, the Civil coordination package, and sheets printed to PDF. | `Export/`, `Interop/` |
| PRD-04 | Roles and scope | Not started | | |
| INT-01 | Separate authoritative datasets | **Done** | Link CAD: each program links the other's file like an XRef, and nothing is copied in. Civil drawings are read only and checksummed (SHA-256), and a test confirms the file is never changed. Links reload on open, and a notice reloads a drawing saved while the project is open. Links keep relative paths. Every save publishes the coordination package beside the project. | `Interop/CivilSurvey.cs`, `Interop/CivilOverlay.cs`, `App/MainWindow.Links.cs` |
| INT-05 | IFC import | Partial | ArchiCAD, Revit and other IFC 2x3/4 models come in as categorised elements: storeys, types, names, marks and colours; the file's units; placement by IfcMapConversion or two points; swept solids, breps, face sets, mapped items, half-space clipping and openings cut. The shapes are meshes, not parametric walls; revolved solids, NURBS (advanced breps) and spaces are not read, and are reported. | `Interop/Ifc/` |
| INT-02 | Native package | Partial | `.a4d` JSON is saved atomically, with a `.bak`. It is not yet a package holding textures and scans. | `Model/Project.cs` |
| INT-03 | Layer and view controls | Partial | Each civil link can be turned on and off from the Link CAD menu (CIVILVIS); a link that is off is not drawn or clash checked. No per-layer control inside a link yet. | `CivilLink.Visible` |
| INT-04 | Coordinates | Partial | Survey point and angle to north, both directions, are tested. A project center is the working center that plans, elevations, sections and site plans centre on, with survey coordinates unchanged; positions read in survey coordinates or from the center; the center and project north are exchanged with Civil Survey 4D as `ProjectCenter` both ways. Civil's drawing axes (E, −N) are handled. ALIGNCIVIL sets the survey point from two point pairs with a rigid fit and names wrong units instead of stretching. Linked drawings' units come from `$INSUNITS` or the link (feet read as feet, so a civil foot is 12 architectural inches; inches ÷12; metres and US survey feet converted). No geodetic coordinate system. | `ProjectLocation`, `Interop/LinkAlignment.cs`, `Interop/CivilDxf.cs` |
| SYNC-01 | Revision protocol | Partial | Revisions, ChangeSets (added, modified and removed by element hash) and an audit log. Single user only. | `Model/Document.cs` |
| SYNC-02 | Ownership and conflict policy | Not started | | |
| SYNC-03 | Dependency propagation | **Done** (local) | Each element declares what it depends on, and a change rebuilds only its dependents. A test confirms that editing a door rebuilds exactly that door and its wall. | `Element.DependsOn`, `Document.Dependents` |
| SYNC-04 | Offline and failure handling | Partial | Edits run as transactions with rollback, and saves are atomic. No server, so there is nothing to sync yet. | |
| CORE-01 | Repository discovery | **Done** | See `docs/ARCHITECTURE.md`: what was reused from Civil Survey 4D and how. | |
| CORE-02 | Modeling commands | Partial | Draw, place, type selector, properties, delete, undo and redo. Move, copy, array, rotate, mirror and align, grips on wall, beam and grid ends and on floor, ceiling, room and roof corners, grid selection in plan, with joined walls following and hosted openings sliding in their wall. Object snaps, polar steps, typed values, and temporary dimensions you can type into. These are tested in the core; the plan view wiring is compiled only. Outline corners can be added (edge grips) and removed (Ctrl+click, or drop on a neighbour). Edges slide in or out with an offset grip, corners following the neighbouring edges. | `Editing/`, `App/MainWindow.xaml.cs` |
| CORE-03 | Parametric engine | **Done** | Formulas with units, `if`, maths and `[names]`. Type, instance and formula precedence. Cycle detection with the path reported. Last-good fallback. Range checks. | `Parameters/` |
| UI-01 | Workspace | Partial | Civil Survey 4D's shell, theme and icons: ribbon, browser, plan and 3D views, properties, command line. Compiled only. | `src/Architecture4D.App` |
| BLD-01 | Levels and grids | Partial | Levels and grid lines exist, with bubbles on sheets. No dimensions between grids. | |
| BLD-02 | Foundations and slabs | Partial | Layered slabs and floors. No footings or thickened edges. | `Floor` |
| BLD-03 | Structural framing | Partial | Rectangular, wide-flange and glulam beams, plus column families, with cut lists. No analysis or bracing. | `Beam` |
| BLD-04 | Circulation | Partial | Straight stairs, riser layout and rule warnings. The limits are sample values, labelled as not verified. No landings, railings or ramps. | `Stair` |
| WALL-01 | Assembly designer | Partial | Layered assemblies with functions, materials, R-values and fire rating, as data. No designer screen. | `AssemblyType` |
| WALL-02 | Placement and joins | **Done** (straight walls) | Location line, flip, L mitres, T butts, hosted openings that cut the wall, and overlap warnings, all tested. Three-way junctions warn and end square. No curved walls. | `Model/Wall.cs` |
| WALL-03 | Framing generation | Partial | Wood stud walls are framed from their assembly: bottom plate and double top plate, studs on the wall's spacing, doubled corner studs, backing at tees, and at openings king and jack studs, headers sized by span (a flat 2x close under the plates), rough sills and cripples. Shown bare in 3D with SHOWFRAMING. No engineered header sizing, fire blocking, or floor and roof framing. | `Framing/WallFraming.cs` |
| WALL-04 | Code-aware templates | Not started | | |
| FAM-01 | Doors and windows | **Done** (initial library) | 5 door and 5 window families with types, rough openings, frames, swings and sills. Every type is checked by tests. | `Library/families/` |
| DW-01..06 | Door and window creator | Partial (core done) | Capture from two scan corners, with an evidence record and a calibrated snapshot. 13 door and 14 window presets, panels, glazing, grilles, traced outlines, types, resize rules, stale-safe saving, previews and transactional placement. Lengths are in feet, not the spec's metres. The creator window (canvas over the scan, catalog, design, parameters, checks, capture) is compiled but not yet run on Windows. Phase 5 (automatic detection from the scan) is dropped: the scan is a backdrop matched by eye. See DOOR_WINDOW_CREATOR.md. | `Openings/` |
| ROOF-01 | Roof creator | Partial | All six shapes on any simple outline, with overhangs: hips and valleys come from a straight skeleton, a gable roof gables the end of each wing, and mansard and gambrel cut the planes at the break. ROOFWALLS roofs the outline of a level's walls. Per-edge pitch and gables, courtyards and gable dormers (ROOF-03). No shed or hipped dormers, no curved roofs, no roof joins between separate roofs. | `Roof`, `Geometry/StraightSkeleton.cs` |
| ENV-01 | Floors, ceilings and facade | Partial | Floors (with openings for stair wells and shafts) and ceilings. Storefront and curtain wall: framing, mullions, glass and doors in bays, set into a wall or on its own line. No general facade or panel system. | `Storefront` |
| FAM-02 | Family editor | Partial | Declarative JSON families, validation before use, and copy-and-modify. The furniture creator covers furniture. No general visual family editor. | `Families/`, `Interiors/FurnitureCreator.cs` |
| ID-01 | Rooms and finishes | Partial | Rooms with finishes, area, perimeter, volume, an overlap check and a finish schedule. Click inside walls to place a room (ROOM), or fill every enclosed space (ROOMS); bounded rooms follow their walls when they move or change type, in the same undo step. Rooms can still be drawn by corners (ROOMRECT). No room separation lines yet. | `Room`, `Model/RoomFinder.cs` |
| ID-02 | Texture and pattern designer | Not started | Materials already carry texture and tile sizes, which are used in glTF. | |
| ID-03 | Furniture and equipment | **Done** (initial) | Library of 9 furniture, 2 appliance and 3 plumbing families. Creator templates for tables, built-ins and banquettes. Parametric cabinets, casework runs with fillers, and cut lists. | `Interiors/` |
| VIS-01 | Presentation | Partial | glTF with PBR, glass transmission, real light fixtures (lumens, colour temperature, beam) and cameras. Headless Blender Cycles rendering with the sun from site and date, 21 photographed skies and a moon, photographed textures at real size, and photoscanned plant models. The generated script is tested, but **a Cycles render has not been run in CI**. | `Export/GltfExporter.cs`, `Render/` |
| MEP-01 | Plumbing and wet walls | Partial | Fixtures with a utility service. No piping. | |
| MEP-02 | HVAC | Not started | | |
| MEP-03 | Electrical | Not started | Only lighting watts. | |
| MEP-04 | Civil handoff | Partial | Utility ports, with stable ids, are published to Civil. Civil Survey 4D reads them (kshank999-wq/civil-survey-4d#15, in review): its sewer lateral starts at a sanitary port. Civil has no water service command yet. | `CoordinationPackage` |
| LGT-01 | Fixture modeling | **Done** (initial) | 5 fixture families with lumens, colour temperature, beam angle and watts. | |
| LGT-02 | Calculation engine | Not started | Only lighting power density. No illuminance grid. | |
| LGT-03 | Design assistance | Not started | | |
| LGT-04 | Documentation | Partial | Lighting fixture schedule. | `Schedules.Lighting` |
| CLASH-01..03 | Clash detection | Partial | CLASH-01: hard clashes by depth past a 1/2" tolerance, penetrations of walls and floors with no opening, utility clearance, door clear floor and duplicates, between elements and linked civil solids, with intended contacts filtered. CLASH-02: the elements an edit changed are checked at once. CLASH-03: issues with element ids, location, depth, severity, owner, the revision found and status, saved with the project, listed in a window and as CSV. Fixes are proven on a copy and applied in one undo step when approved, then rechecked; civil, structure and walls are never moved. No pipe slopes, bends or network connectivity (Architecture has no piping), no screenshots on issues, and no maintenance-access zones. | `Clash/`, `a4d clash` |
| CODE-01 | Rule management | Not started | The rule values that exist carry their source and are marked "not verified". The program never claims code compliance. | |
| SCAN-01 | Asset ingestion | Partial | LAS 1.0–1.4 and XYZ/PTS in the core library. E57 stays in Civil Survey 4D; its scans show here through the linked drawing. | `AsBuilt/AsBuilt.cs` |
| SCAN-02 | Processing and viewing | Partial | Thinned display in plan and 3D. No octree and no GPU path (Civil's Direct3D renderer is the plan). | |
| SCAN-03 | Shared access | Not started | | |
| SCAN-04 | Measurement | Partial | Least-squares plane fitting with residuals. | `ScanFitting.FitPlane` |
| ASB-01 | Assisted extraction | Partial | A wall from three picks: extent, height and thickness from the far face (or "unknown"), with confidence and notes. The user accepts it as Existing. Tested on synthetic scans. | `ScanFitting.WallFromPicks` |
| ASB-02..04 | Roofs, floors, stairs; workflow; deliverables | Not started | | |
| DOC-01 | Sheets | Partial | Sheets with a title block, plans at standard scales, schedules as tables, vector PDF, the sheet view with draggable viewports, and the office's north arrow (six styles, company name) on plans and site plans. Elevations and sections go on sheets (DOC-03). No 3D views on sheets, and no crop regions. | `Sheets/`, `Views/SheetView.cs` |
| DOC-02 | Annotation | Partial | Dimensions (linear and aligned, chained, attached to walls, grids and instances), text notes, leaders and tags placed by hand, in plan and on sheets. Spot elevations and slope arrows on the site (LAND-01). No keynotes, and no annotation in elevations and sections. | `Annotation/` |
| DOC-03 | Elevations and sections | Partial | Hidden-line elevations from four sides and sections with filled cut shapes, far clip, level marks and section marks in plan. No interior elevations, callouts, crop regions or materials hatching. | `Views/ViewProjector.cs`, `Views/ViewMarks.cs` |
| DOC-04 | Details | Not started | | |
| LIB-01 | Catalog system | Partial | Built-in and project families with search, tags, source, licence and status. | `FamilyLibrary` |
| LIB-02 | Manufacturer models | Not started | | |
| SCH-01 | Schedule engine | **Done** (initial) | Doors, windows, rooms, lighting, furniture, cut list, and walls and paint, with CSV export. | `Schedules/` |
| SCH-02 | Editing and reconciliation | Not started | Schedules are read only. | |
| QTO-01 | Measurement rules | Partial | Quantities per element. The rules are fixed, not configurable. | |
| QTO-02 | Material calculations | Partial | Volumes per material, paint gallons. | |
| QTO-03 | Framing and fabrication | Partial | Casework cut list with a sheet estimate, beam cut lists, and the framing takeoff (members by size and cut length, board feet, stock lengths to order), which can go on a sheet. No joist or rafter takeoff. | |
| COST-01 | Construction breakdown | Not started | | |
| XCH-01 | BIM exchange | Partial | IFC4 export: storeys, spaces, openings with voids, fills and rough-opening boxes, property sets, stable GlobalIds. Doors and windows carry size, operation and IfcDoorType/IfcWindowType; creator-made ones are aggregates of their parts. Exports pass IfcOpenShell schema and rule validation. Geometry is tessellated. The losses are listed on every export. No IFC import. | `Export/IfcExporter.cs` |
| XCH-02 | CAD and 3D | Partial | glTF/GLB and OBJ export. No DXF, FBX or USD yet. DWG is deliberately left out until release because it needs a paid library; until then the formats are DXF and the programs' own JSON (`.a4d` here, `.cs4d` in Civil Survey 4D). | |
| XCH-03 | Revit interoperability | Not started | IFC is the path for now. | |
| XCH-04 | Import safety | Partial | The only importers (Civil companion file, scans) are read only. | |
| DATA-01 | Entities | Partial | Project, levels, grids, elements, assemblies, materials, families and links. | `Model/` |
| DATA-02 | Specialized records | Not started | | |
| SVC-01/02 | Services | Not started | Desktop and command line only. | |
| NFR-01 | Performance | Not measured | Regeneration is incremental. Nothing has been benchmarked. | |
| NFR-02 | Data integrity and security | Partial | Transactions, atomic save with backup, SHA-256 checksums. | |
| NFR-03 | AI assistance | Not started | | |
| LAND-01 | Landscape (beyond the spec) | Partial | Planting from 33 species with a planting schedule; grading from survey points with pads, spot elevations, slope arrows and an earthwork schedule; irrigation heads, drip, bubblers, laterals, mainline, valves and pipe sizing with an irrigation schedule. Shown in 3D on the finished grade. No soil or plant-health data, no hydrozone water budget. | `Landscape/` |
| QA-01 | Verification | Partial | The 1,075-check harness, a CLI smoke test, and CI on Linux and Windows. On Windows, CI also starts the desktop program (`--smoke`) and drives it through the ribbon, tools, views, sheets and dialogs, failing on any exception and keeping a screenshot of each step. | `tests/`, `.github/workflows/build.yml` |

## Next, in order

1. **Use the desktop program on Windows.** CI now starts it and checks every screen for crashes and unreadable styling, and the problems it found are fixed. What it cannot judge is how it feels: mouse picking, grips, snapping, keyboard focus, and real drawing sessions.
2. **Civil Survey 4D side of Link CAD** (in the Civil project): draw the published plan lines, dimensions and notes, lettered in Civil's units from the length and civil text the package carries. Linking, on/off, reload and unlink are in review as kshank999-wq/civil-survey-4d#15.
3. **Site work on the site plan.** The site plan shows the civil drawing under the building; next are the architect's own site elements (walks, drives, setbacks drawn as model lines) and spot grades taken from the civil surface.
4. **Clash checks on real drawings.** Run CLASH against a Civil Survey 4D drawing with a water service and sewer lateral, tune the clearances, and add issue viewpoints (a saved 3D camera) and the pipe checks of CLASH-02 once there is piping.
