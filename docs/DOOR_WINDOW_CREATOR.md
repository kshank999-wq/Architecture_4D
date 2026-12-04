# Door and window creator

This implements the *Architecture 4D Door and Window Creator* spec in the core library
(`src/Architecture4D.Core/Openings/`). The core runs and is tested on Linux. The creator's WPF
window (canvas, catalog panel, inspector) is not built yet; everything it needs is below.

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

## Not done yet

- **The creator's WPF window:** canvas, catalog panel, inspector and the trace tools on the
  snapshot.
- **Phase 5:** assisted detection of edges, panels and glazing from the scan.
- **Exports:**
  - IFC export of creator families as `IfcDoor` and `IfcWindow` with their parts. Today they
    export as meshes through the existing exporters.
  - Per-component loss reports on export.
- **Shared (multi-project) library revisions.** Revisions are per project for now.
