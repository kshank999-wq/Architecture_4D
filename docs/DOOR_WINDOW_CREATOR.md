# Door and window creator

This implements the *Architecture 4D Door and Window Creator* spec in two places:

- **The core library** (`src/Architecture4D.Core/Openings/`) does the work. It runs and is tested
  on Linux.
- **The creator window** in the desktop program (`src/Architecture4D.App/Views/`) is the screen
  you use it from. It compiles in CI but has not yet been run on Windows.

## The creator window

Open it from the ribbon: **Architecture › Openings**.

- **Creator** (`OPENINGCREATOR`) starts a new design. If one creator-made door or window is
  selected, it opens that family instead, with its scan capture shown underneath.
- **Capture** (`CAPTURE`) needs a scan loaded with `CLOUD`. Click the wall the opening is in. The
  window opens on that wall's scan, drawn in elevation.

**Header.** It shows:

- the Architecture 4D logo;
- the family name;
- a status chip: NEW, REVISION n, FROM SCAN, UNVERIFIED or SCAN CHANGED;
- the **Save to project** and **Save and place** buttons.

**Canvas (left).** It has three views:

- **Elevation**, drawn over the scan snapshot;
- **Plan**, with swing arcs and sliding arrows;
- **3D**, with the design placed in a short wall of its own so the cut, casing and sill show in
  context.

The design is drawn with dimensions, and hovering names the part under the cursor. The wheel
zooms; the right or middle button pans.

**Matching the scan by eye.** The snapshot is only a picture under the design. Nothing snaps or
attaches to it. You match the model to it with the ordinary parameters: the lever's height, the
stile and rail widths, the row heights, the mullion count. Two tools help:

- **Design** slider: fades the design so the scan shows through.
- **Measure**: click two points on the scan to read the distance, how far across, how far up, and
  each point's height above the floor. Type the number into the parameter. Esc clears it.

**Tracing.** These tools work on the canvas:

- **Trace outline:** click the corners. **Arc** makes the next segment a three-click arc. Click
  the first point, double-click or press Enter to close; Esc cancels.
- **Trace panes:** trace each pane, then **Apply panes**.
- The **Scan** checkbox shows or hides the snapshot.

**Panels (right).**

- **Capture** (capture only): pick the two corners, then say what they are the corners of.
  - It shows the measurements, confidence, edge support and warnings.
  - It then starts a design from a preset, sized from the capture.
- **Catalog:** the presets, with thumbnails drawn by the generator, searchable and filtered by
  doors or windows.
- **Design:** the settings that change what is built:
  - operation, shape and arch rule;
  - for doors, panel style, the panel grid (`PP PP PP`) and row heights;
  - for windows, the grille;
  - casing, threshold, sill, stool and apron;
  - hardware, placed on anchors.
- **Parameters:**
  - the type picker, with **New** and **Duplicate**;
  - every parameter, grouped, with formulas shown worked out;
  - a tag beside each value from a capture: *measured*, *inferred* or *manual*.
- **Checks:** errors and warnings naming the parameter at fault, derived sizes, and the capture
  record.

**When a design doesn't build.** The canvas keeps showing the last design that built, faded, with
the reason in a red banner. A design that doesn't build is never saved.

**Saving.** **Save to project** has some safeguards:

- it refuses a name already in use by another family;
- before changing a family that is already placed, it shows which instances the change affects;
- it refuses to overwrite a newer revision.

**Save and place** puts a captured opening exactly where it was measured, in one undo step, and
records the capture with it. Without a capture, it starts the Door or Window tool with the new type
chosen.

**What it doesn't do yet.** Edits inside the creator have no undo of their own; saving is the undo
step in the project.

## What a creator-made family is

A creator-made door or window is an ordinary `FamilyDefinition` with an `Assembly`
(`OpeningAssembly`) on it:

- **The assembly** says what is built: kind, operation, shape, panel grid, glazing, grille,
  trim and hardware on anchors.
- **The family's parameters** hold the numbers (Width, Stile Width, Arch Rise and so on), so types
  and instances size it exactly as they size any family.
- **Regeneration.** `FamilyGeometry.Build` hands the family to `OpeningGenerator`, which rebuilds
  every part from the parameters each time.
- **Saved with the project.** It is saved inside the project like any project family.

It is a parametric family, not a mesh (DW-05).

## Out of scope

The spec's Phase 5, automatic detection of edges, panels and glazing from the scan, has been dropped.
The scan is a backdrop: the model is matched to it by eye, through its parameters, and nothing is
read from the points except the two picked corners.

## Units

The spec asks for canonical metres. Architecture 4D and Civil Survey 4D both keep every length in
**feet** internally and convert only for display (see `Units/Length.cs`). The creator follows the
program, not the spec, so the two programs never need a scale factor between them. Values can be
typed in any unit (`36"`, `914mm`, `3'`).

## Capture (Phase 1, DW-01, DW-02)

`OpeningCapture.Capture(project, wall, a, b, points, scan)` takes two diagonal corners. Either
diagonal works, in either order.

**What it measures.** Both corners are projected onto the wall's frame (U along the wall, V up,
W out of the wall). From that it gives:

- the width, height, sill and centre;
- which face the corners were picked on.

**What it refuses.**

- corners that are degenerate or not numbers;
- corners off the wall;
- a scan with no usable registration.

**What it warns about.**

- a sparse scan, with the resulting uncertainty;
- an edge with few points (occluded or ambiguous);
- an opening full of points level with the wall face;
- a scanned wall face that is not where the model's is (registration mismatch).

A capture with no points is kept, but marked **Unverified** with manual provenance. Hidden geometry
is never made up.

**The evidence record.** The result is an `OpeningEvidence`, stored in `Project.Evidence` and linked
from the placed instance by `FamilyInstance.EvidenceId`. It holds:

- the original measurements, which never change afterwards;
- edge support, confidence and uncertainty;
- provenance for each value;
- the crop as a re-runnable `SpatialQuery`;
- the scan's id and checksum. `IsStale` reports when the scan has changed since the capture.

**The snapshot.** `ReferenceSnapshot` is an orthographic PNG of the cropped scan:

- coloured by RGB, by intensity, or by depth;
- calibrated, so `PixelToWall` and `PixelToModel` turn a traced pixel back into a point.

`OpeningCapture.ReadPoints` reads colour and intensity from LAS (formats 0–10) and from PTS or XYZ
text files.

**What the corners are corners of.** `Classify` records it: Observed (the default), Rough opening,
Frame outside, Clear opening or Casing outside. `SizeFor` turns that into the family's Width,
Height and Sill, using the family's own frame and casing sizes. Values worked out that way are
marked *Inferred*.

## Creator (Phases 2–4, DW-03, DW-04, DW-06)

**Starting a design.** `OpeningCreator.FromPreset(id, name)` starts from the catalog
(`OpeningPresets`):

- **Doors:** flush, two, four and six panel, half glass, full glass, French pair, double panel
  pair, louvered, sliding glass, pocket, bifold and arched entry.
- **Windows:** fixed, picture, single hung, double hung, colonial, casement, awning, hopper,
  slider, twin casement, transom, arched, round top and round.

`OpeningCapture.Start(evidence, preset, name)` starts the same way, sized from a capture.

**Editing.** These calls change the design:

- `Set` changes a parameter;
- `Change` changes the assembly;
- `Hardware` adds hardware;
- `TraceOutline` and `TracePanes` take traced sketches.

**Traced sketches.** `Sketch` holds lines, and arcs as bulges. Traced sketches are:

- simplified (Douglas–Peucker);
- closed within a tolerance;
- checked for self-intersection, naming the segments at fault;
- checked that panes sit inside the outline without overlapping.

Traced outlines are stored as fractions of Width and Height. Stretching a traced curve away from
the aspect it was drawn at is allowed, but it raises a warning.

**Types.** `AddType` and `DuplicateType` make new types and leave the existing ones unchanged.

**Resizing.** Each component follows its own rule:

- frames, stiles, rails and muntins keep their widths;
- panels and glass take up the change;
- grilles keep their count and are clipped to their pane;
- hardware stays at its anchor (for example a lever 36" up and 2 3/4" in from the latch edge, on
  whichever side the handing puts it);
- an arch keeps a fixed rise or a rise in proportion to the width.

Nothing is scaled uniformly. A size that cannot be built is refused, naming the parameter at
fault, and `Resize` offers the nearest size that does build.

**Checking.** `Validate` and `Build` check every type before saving.

**What the generator produces.** `OpeningGenerator.Evaluate` returns an `OpeningLayout`:

- the pieces, each with its component and material;
- panes and grille bars;
- plan symbols: swing arcs, sliding arrows, the pocket, bifold folds, and the sill and stool;
- derived values: rough, frame-outside and clear sizes, panel sizes and glass area;
- anchors;
- diagnostics;
- an SVG front elevation (`ToSvg`).

## Library and placement (Phase 4)

- **`SaveFamily(project, family, expectedRevision)`** refuses a stale save
  (`StaleRevisionException`) rather than overwriting a newer revision. `Save(document, rev)` makes
  the save one undo step.
- **`PreviewTypeEdit`** shows which placed instances a type change would break, before anything
  changes.
- **`PreviewUpgrade`** shows the same for a new family revision: added, removed and changed
  parameters and types.
- **`Place(document, family, type, wall, offset, sill, evidence)`** is one undoable step. It
  refuses a placement that runs off the wall or overlaps another opening. The wall cuts itself from
  the family's frame-outside size.
- **Non-rectangular windows** fill the corners between their outline and the wall's rectangular
  cut with wall infill.

## Tests

`tests/Architecture4D.CoreTests` ("Door and window creator") covers:

- **Both acceptance examples:**
  - the 36×80 six-panel oak door with casing and lever, duplicated as 32×80 (the original type is
    unchanged);
  - the arched window with a sill and a three-column grille, widened under both arch rules, with
    everything inside the profile.
- **Every preset.**
- **The capture checks:** clean, either diagonal, degenerate, not a number, off the wall,
  unregistered, sparse, occluded, misregistered, manual.
- **Pixel calibration.**
- **Saving and placement:** stale saves, placement and undo, previews, and the project round trip.

## IFC export

Doors and windows made in the creator export as `IfcDoor` and `IfcWindow` made of their parts
(`IfcRelAggregates`): frame, leaf or sash, panels, casing, sill and the rest as
`IfcBuildingElementPart`, glazing as `IfcPlate`, and hardware as `IfcDiscreteAccessory`. Each
part has its own body and a stable GlobalId.

- The overall width and height are the rough opening.
- How it opens is written on the door (single swing left or right, double, sliding, folding)
  and as panel properties on the window type (side-hung, top-hung, bottom-hung, sliding, fixed).
  Pocket and fixed doors have no IFC4 value and are written as USERDEFINED.
- Left and right follow Architecture 4D's convention (unflipped is left), which may not match
  the receiving program's. The export's loss list says so.
- Each family type is one `IfcDoorType` or `IfcWindowType`, shared by its instances. Library
  doors and windows get types and sizes too, but export whole, without parts.
- Each opening in a wall carries its rough-opening box, so programs that cut walls themselves
  cut them correctly. Arched heads are cut square there.

The exported files pass IfcOpenShell's IFC4 schema and rule validation.

## Undo

Every edit in the creator is one undo step: a parameter, a design choice, a hardware item, a
trace, a new or duplicated type, a resize, a rename. Undo and Redo are on the toolbar, and
**Ctrl+Z** / **Ctrl+Y** (or **Ctrl+Shift+Z**) work anywhere except inside a text box, which
keeps its own undo for what is being typed. The tooltips name the step ("Undo Frame Width").

- Steps are snapshots of the family, so undo always returns exactly what was there.
- An edit that changes nothing, or that the creator refuses, is not a step.
- An edit that fails part-way is rolled back whole.
- A new edit clears Redo. The history keeps the last 200 steps and starts empty each time the
  creator opens. Switching the active type is navigation, not a step.

## Not done yet

- **Run the creator window on Windows.** It compiles but has not been opened.
- **Exports:**
  - Per-component loss reports on export.
- **Shared (multi-project) library revisions.** Revisions are per project for now.
