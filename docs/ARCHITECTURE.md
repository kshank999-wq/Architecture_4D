# Architecture

Architecture 4D is the building-design companion to Civil Survey 4D. The two programs share a look
and a coordinate system, and they exchange data. Each one owns its own data.

```
 src/Architecture4D.Core     net8.0, no UI. The building model and everything that reads or writes it.
   Geometry/                 vectors, matrices, meshes, polygons (ear clipping, offsets)
   Units/                    lengths: feet-inches and millimetres, parse and format
   Parameters/               formula language and parameter resolution
   Families/                 declarative families (JSON) and their geometry
   Library/families/*.json   the built-in library (embedded)
   Model/                    project, levels, elements, walls, roofs, stairs..., Document (transactions, undo, regen)
   Interiors/                cabinets, casework runs, furniture creator
   Interop/                  Civil Survey 4D link (read only), TIN, coordination package
   AsBuilt/                  scan readers (LAS, XYZ), plane fitting, walls from scans
   Schedules/                schedules and quantities
   Export/                   glTF/GLB, OBJ, IFC4
   Render/                   Blender Cycles bridge, sun position
 src/Architecture4D.Cli      "a4d" command line: export, schedules, publish, render, fit-wall
 src/Architecture4D.App      WPF desktop program (Windows), the same shell as Civil Survey 4D
 tests/Architecture4D.CoreTests   console harness, like Civil Survey 4D's TinTests
```

## Why the core library is separate

Civil Survey 4D is a single WPF project of about 200,000 lines. Its geometry, file formats and UI
are all in that one project. Architecture 4D keeps everything except the screens in a plain .NET 8
library, for three reasons:

- **It can be tested anywhere.** The model, exporters and civil reader run on Linux in CI. The
  WPF program only builds on Windows.
- **The command line, the desktop program and any future service share the same code.**
- **The two programs share files, not code.** They link each other's files the way AutoCAD XRefs
  do (see "Link CAD" below), so neither depends on the other's build.

## What came from Civil Survey 4D

| From Civil Survey 4D | In Architecture 4D | How |
|---|---|---|
| Shell layout: top bar and QAT, ribbon, panels, command line, status bar | `App/MainWindow.xaml` | Same structure and styles. Ribbon buttons carry a command name, and the command line accepts the same names. |
| `Themes/Palette.xaml`, `Themes/Controls.xaml` | `App/Themes/` | Copied. Namespace renamed. The brand plate is recoloured terracotta and reads "A4D". |
| `Icons/VxIcon`, `Icons/RibbonIcon` | `App/Icons/` | Copied. The civil-only design-line badges were removed, and architectural icons were added in `ArchIcons.cs` in the same style. |
| Drawing companion format (`IO/DrawingData.cs`) | `Interop/CivilSurvey.cs` | Read through matching DTOs. The civil code is not referenced, so Architecture 4D never depends on Civil's build. |
| Console test harness style | `tests/Architecture4D.CoreTests` | Same approach: plain checks, non-zero exit code on failure. |
| Windows build-output redirect (`Directory.Build.props`) | Root `Directory.Build.props` | Same fix for sources kept on Google Drive. |

The copies are deliberate. The programs share files, not libraries, so a change to the shared
look is made in both places.

## Link CAD

Each program links the other's file, like an AutoCAD XRef, and nothing is copied in.

- **Architecture reads Civil.** `CivilLink` holds the drawing's path, a path relative to the
  project (`RelativePath`, so a moved job folder still resolves, through `Locate`), the SHA-256
  of the `.cs4d` as last read, and an on/off switch (`Visible`). The app reads every link when
  the project opens. It watches their folders with a `FileSystemWatcher` and compares checksums
  after a one-second settle. A changed drawing raises the status bar notice, and a click
  reloads it. Reloading is not an edit: it is not undone and does not change the project.
  `CivilOverlay` turns a drawing into plan lines in model coordinates (surface edges, solid
  outlines and survey points); the 3D view draws its surfaces and solids. A link that is off is
  neither drawn nor clash checked.
- **Civil linework, units and labels.** `CivilDxf` reads the drawing's DXF, from inside the
  single-file `.cs4d` or beside an older one. Civil writes it in survey easting and northing,
  with `$INSUNITS` set. It reads LINE, LWPOLYLINE (bulges as arcs), POLYLINE, ARC, CIRCLE, TEXT
  and MTEXT; blocks, hatches and dimensions are counted, not drawn. The unit factor comes from
  the link (`CivilLink.Units`), then `$INSUNITS`, then the drawing's metric setting, else feet,
  and the note says which. `CivilLabels.Architectural` rewrites decimal feet and elevations as
  feet and inches. `LinkAlignment.Solve` fits two point pairs rigidly to a survey point and an
  angle to north, and turns a distance ratio into the units that are wrong (12, 1/12, 3.28...).
  `LinkAlignment.Check` reports a drawing that lands far from the building.
- **Translating both ways.** `CivilNotes` reads Civil's annotations from its data file
  (dimensions as points, measured the way Civil measures them) and letters them in feet and
  inches; the DXF entities Civil marks VXNOTE are skipped as a second copy. `CivilLabels.ToCivil`
  is the reverse of `Architectural`: feet and inches to decimal feet, never a bearing's minutes
  and seconds, and inches alone only in a dimension or a bare length (a "6" PVC" note stays in
  inches). Civil's notes made from this program's plan (`SourceId` "plan:" or "a4d:") are not
  read back. `CoordinationPackage.Build(Document)` adds the building in 3D: `Elements`, one mesh
  per element in survey feet, wound outward, with category, storey, type and colour, and
  `Levels` with the plan cut height. Plans on the civil side are cut from these, so no 2D is
  published. Schema 1 is unchanged in meaning and only gains members, which older readers ignore.
- **IFC import** (`Interop/Ifc/`). It uses no outside library, so the core still builds and
  tests on Linux (xBIM's geometry engine only runs on Windows). `StepFile` parses ISO 10303-21.
  `IfcImport` then does the following:
  - reads the length unit from IfcUnitAssignment;
  - composes IfcLocalPlacement chains;
  - builds each element's Body items into a mesh, and subtracts its IfcRelVoidsElement openings
    with `Geometry/Csg.cs` (a BSP CSG after csg.js);
  - assigns storeys through containment, or through an assembly's container;
  - takes the type from IfcRelDefinesByType or ObjectType, and the colour from styled items or
    the associated material.

  IfcMapConversion maps the file's world to survey feet and then, through `ProjectLocation`,
  into the model. An empty project with no survey point adopts the file's. Elements become
  `ImportedElement`: a mesh relative to an origin, with a turn, so `Modify` moves and turns
  them, plus category, type, GlobalId and source. Their plan comes from `MeshSlice` (cut at
  4'-0", or the top outline below the cut). `IfcExporter` writes IfcProjectedCRS and
  IfcMapConversion, and ObjectType with the element's type.
- **Site plan.** `Document.Linked` holds the linked drawings as loaded; the app sets it, and
  `CivilSurveyReader.LoadLinks` does it for the command line. A `SitePlan` viewport draws the
  building's ground-floor outline, its roof plan and the visible links through `CivilOverlay`.
  Labels are 3/32" on paper, and a north arrow is turned by the angle to north. Its extents
  include the linework, and its scale comes from `DrawingScale.Site`.
- **Civil reads Architecture.** `Document.Save` also writes `<project>.a4d-civil.json` beside
  the project (`CoordinationPackage.PathBeside`), unless `Project.PublishOnSave` is off. It is
  written through a temporary file, so a watcher never sees half of it.
- **The same coordinates.** Both sides are in survey coordinates: Architecture places a drawing
  through `ProjectLocation.FromSurvey`, and the package is published through `ToSurvey`.

## Units and axes

- **Model units are feet**, with Z up and X east, Y north in plan. This matches Civil Survey 4D's
  canonical feet. Metric projects only change how lengths are shown and typed.
- **Survey coordinates.** `ProjectLocation` holds the survey point of the model origin (easting,
  northing, elevation) and the angle to true north. `ToSurvey` and `FromSurvey` convert between
  the two, and a test checks the round trip.
- **Civil Survey 4D's drawing space is (easting, −northing).** DXF Y points down, so survey
  points are stored by North/East, while surface data points, breaklines and solids are in drawing
  space. The reader flips Y back and re-winds the solid triangles. "Metric" drawings are in metres
  and are scaled to feet.
- **glTF** is metres with Y up: (x, z, −y) × 0.3048, and the origin is moved to the model's centre
  at ground level. IFC is metres with Z up.

## The building model

- **Elements** (`Model/Element.cs`) are plain data: an id, a level, a phase, parameters and their
  own fields. `Generate(RegenContext)` turns an element into geometry: meshes by material, plan
  linework, lights, quantities, warnings and cut lists. Geometry is never saved. It is always
  regenerated, so the model cannot disagree with its own drawings.
- **Families** are JSON (`Library/families/*.json`). Each one has parameters (type or instance,
  with formulas), types, parts (box, cylinder, sphere or extrusion, with sizes given as formulas),
  a plan symbol, an opening for hosted families, and a light. `FurnitureCreator.Validate` resolves
  every type and builds its geometry before the family can be used. A family with a broken formula
  is refused, not drawn wrong.
- **Formulas** (`Parameters/Formula.cs`) read lengths the way people write them, such as
  `3'-6"`, `1 1/2"` and `900mm`. They support `if`, `min`, `max`, `round`, trigonometry in degrees,
  and `[Names With Spaces]`. Circular references are reported with their path, and the last good
  value is kept.
- **Editing** (`Editing/`) holds the modify commands as plain functions on a project:
  `Modify.Move`, `Copy` (and arrays), `Rotate` and `Align`, the `Snapper`, and `TempDimensions`.
  They change the project in place and are run inside `Document.Edit`, so each command is one
  transaction and one undo step. The plan view only picks points and shows previews.
- **Roofs on any outline** use `Geometry/StraightSkeleton.cs`: the wall line moves in, and each
  edge's face is what it sweeps. Each edge moves at a speed set by its pitch (a gable does not
  move), and courtyards are extra rings that move outward and join the outline's wavefront. The
  result is checked (one face per edge, the faces tile the outline, every corner on its edge's
  plane) and a roof that fails the check is drawn flat with a warning instead of wrong. Every
  plane passes through its wall line at the bearing height; the overhang extends each plane out
  to the eave line, split at each corner along the line where the two planes meet. A mansard
  cuts the same faces at the break. Dormers cut an opening in the plane under them. Rectangles
  with nothing special set keep the original closed-form roofs.
- **Wall framing** (`Framing/WallFraming.cs`) lays out a stud wall's members in wall coordinates
  (along the wall, up from its base) from its length, height, openings, corner joins and tees.
  `Wall.Generate` frames every wood stud wall: the members go on its cut list and quantities, and
  into the 3D model in place of its layers when `ShowFraming` is on. The FRAMING schedule groups
  the cut lists of all walls.
- **Clash checks** (`Clash/`). `ClashDetector` takes each element's meshes, plus the linked
  civil solids moved into model coordinates (`ProjectLocation.FromSurvey` plus the link's
  offset). A sweep on bounding boxes finds the pairs to test, and a clash matrix drops contacts
  that are meant to be there. The exact test welds each element's triangles into closed shells.
  It tries the corners of one solid, and the pieces of its edges between the points where they
  cross the other's faces (Möller–Trumbore). A point is inside if three rays vote by crossing
  parity, and depth is its distance to the other's surface. Touching faces therefore give
  depth 0. `ClashIssues` keeps `Project.Issues` up to date by a key made of the kind and the two
  items, so an issue keeps its number and history between runs. Fixes are tried on a copy of
  the project, with each try undone, and never move a civil solid, a structural member or a
  wall. `Apply` rechecks on the copy first, then makes the change and the issue updates in one
  `Document.Edit`. Issue edits are tracked like sheets (`ChangeSet.IssuesChanged`).
- **Rooms from walls** (`Model/RoomFinder.cs`) split the walls' drawn lines into a planar graph,
  trace the face around a point and move each edge in to its wall's face. `Document.Edit` finds
  bounded rooms again after every change, so they follow their walls in the same undo step.
- **Sheets** (`Sheets/`) are part of the project. `SheetLayout` places views and picks scales;
  `SheetRenderer` turns a sheet into lines and text in paper inches (`SheetDrawing`). The sheet
  view draws that on screen and `PdfWriter` writes the same thing as a PDF, so what is on screen is
  what prints. Sheet edits are tracked like grids (`ChangeSet.SheetsChanged`) and undo.
- **Annotation** (`Annotation/`) is dimensions, notes and tags, stored per level in the project.
  A dimension point keeps a reference to a wall face, grid or instance; `Annotator.Refresh` runs
  in every `Document.Edit` and moves the points with their elements. Sizes are in paper units, so
  the same annotation draws in plan (`PlanFeetPerInch`) and on a sheet at its scale.
- **Elevations and sections** (`Views/ViewProjector.cs`) project the 3D meshes onto a view plane
  and work out exactly which part of each feature edge is hidden; coplanar seams are dropped. A
  section cuts the meshes at its plane for the filled cut shapes and clips what lies past its far
  depth. Results are cached per project revision.
- **Document** (`Model/Document.cs`) wraps a project with transactions. `Edit(name, action)`
  snapshots the project, runs the action, rolls back if it throws, and diffs element hashes into a
  ChangeSet. It also bumps the revision, writes the audit log, pushes the undo stack, and
  invalidates only the elements that read a changed one. Undo is itself a new revision, so history
  never runs backwards.

## Civil Survey 4D link

- **Architecture reads civil data.** `CivilLink` points at a civil drawing's `.cs4d`. That file is
  usually the single-file drawing: a zip of `manifest.json`, `drawing.dxf` and `data.json`, and
  `data.json` is what gets read. It can also be an older drawing's JSON companion, which sits beside
  its `.dxf`. Both kinds are read. A drawing from a newer version is refused.
  - The file is checksummed with SHA-256, and re-read only when the checksum changes.
  - The civil file is never written; a test checks this.
- **Architecture publishes to civil.** `CoordinationPackage` writes `<name>.a4d-civil.json`, which
  holds:
  - the ground-floor footprint and finished-floor elevations, in survey coordinates;
  - utility ports from plumbing fixtures. Their ids derive from the element, so re-publishing
    updates the same ports instead of creating new ones.

  Civil Survey 4D reads it with IMPORTARCH (kshank999-wq/civil-survey-4d#15, in review). It draws
  the footprint and floor labels, links the package by path and checksum, and offers sanitary
  service points to its sewer lateral.
- **Nothing is merged automatically.** Each side decides what to take from the other.

## Rendering

See `docs/RENDERING.md`.

## Rules and limits

The program checks some things against rule values, for example stair risers and treads. Those
values are sample limits from the spec's examples. Each warning carries the rule's source and the
words "not verified". The program never says a design complies with a code.
