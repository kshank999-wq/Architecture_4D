/**
 * What the program does, for the home and features pages.
 *
 * Every line here is taken from the desktop repository's feature status report
 * (`docs/Architecture 4D - Feature Status.docx`), which is drawn from its README and roadmap
 * (`README.md`, `docs/ROADMAP.md`), and lists only what that report calls WORKING; the 1.0.10
 * lines come from its release notes (`docs/release-notes/1.0.10.md`), each covered by the tests
 * and the Windows smoke run that release passed.
 * Anything part done or not started stays off the site until the report says otherwise: a
 * feature claimed on a sales page and missing from the program is a refund.
 */

export interface FeatureGroup {
  id: string;
  title: string;
  summary: string;
  items: string[];
}

export const FEATURE_GROUPS: FeatureGroup[] = [
  {
    id: "model",
    title: "The building model",
    summary: "Walls, floors, roofs, openings and stairs that stay joined when you edit them.",
    items: [
      "Walls by layered assembly, with mitred corners and tees, and floors with stair wells",
      "Roofs on any outline: hip, gable, shed, mansard and gambrel, with per-edge pitch, courtyards and dormers",
      "Doors and windows from the component library, or made in the door and window creator",
      "Storefront and curtain wall: framing, mullions and glass, with doors dropped into a bay and the glass re-dividing",
      "Stairs, columns, beams, rooms found from the walls, casework and furniture",
      "Ceilings at a height above their floor or hung from the floor above, with ceiling joists",
      "Roofs that find their ridges, hips and valleys, with ridge caps; asphalt shingle, standing seam, clay tile, concrete tile, slate, corrugated metal and low-slope roofing",
      "Gutters and downspouts from the roof's properties: downspouts at the corners, onto splash blocks or into rain barrels",
      "Move, copy, rotate, mirror, align and array, with grips, snaps and undo",
      "A 3D view you can work in: cut through any level to see inside, X-ray the walls, walk through at eye height, and click anything to select and edit it",
      "A layers drop-down with National CAD Standard layers to turn walls, ceilings, joists, the structure above, furniture, site and annotation on and off",
    ],
  },
  {
    id: "framing",
    title: "Framing and quantities",
    summary: "The stud walls framed for you, and the takeoff to order from.",
    items: [
      "Every wood stud wall framed: plates, studs at 16\" or 24\", king and jack studs, headers and sills",
      "A framing takeoff with board feet and the stock lengths to order",
      "Door, window, room, lighting and furniture schedules, a casework cut list and wall paint",
      "A framing view of the whole wall: add, move and delete studs by hand, and see the pipes and boxes running through it",
      "A framing cut list of every piece, cut to the 1/16\", with the stock board each comes from",
      "Floor and ceiling joists counted, and the floor joists and beams above drawn dashed with framing notes",
      "A bid schedule of everything in the drawings by trade, with what to order: concrete, lumber, sheathing, roofing, drywall, paint, doors, windows, fixtures and landscape",
    ],
  },
  {
    id: "documents",
    title: "Drawings and sheets",
    summary: "Plans, elevations and sections on sheets that print to PDF.",
    items: [
      "Sheets with a title block, plans at standard scales, elevations and sections",
      "Dimensions that follow their walls, notes, leaders and tags",
      "A site plan over the civil drawing, at architectural or engineer's scales",
      "Every sheet printed to one vector PDF",
      "The same sheet designer, title blocks, smart fields and revisions as Civil Survey 4D",
      "Stairs in plan drawn to drafting standards: break line, walk line, UP and DN",
      "Every elevation and section in the project browser, each opened and edited on its own",
      "A details library: a wall section of every wall type and standard footing, framing, connection, eave, ceiling, window, door, stair and drainage details, as labelled linework placed on detail sheets for you",
      "Details and wall sections exported as DXF linework, SVG or a picture",
      "Your office's north arrow, in six styles with your company name in the middle, on every plan and site plan, turned to true north",
    ],
  },
  {
    id: "site",
    title: "Linked to the civil site",
    summary: "The architect's building and the engineer's site in the same survey coordinates.",
    items: [
      "Link CAD: link a Civil Survey 4D drawing like an XRef, turn it on and off, and reload it when it is saved",
      "The civil drawing's units, labels and dimensions shown in feet and inches",
      "Line the model up with the site from two points",
      "A project center that every plan, elevation, section and site plan centres on, with the survey coordinates untouched, shared with Civil Survey 4D along with project north",
      "The building published in 3D for the civil drawing on every save",
    ],
  },
  {
    id: "landscape",
    title: "Landscape",
    summary: "Planting, grading and irrigation around the building, on the finished grade.",
    items: [
      "Trees, shrubs, grasses, groundcovers and rocks from 53 species and stones, with rows, mass planting, lawns, beds, paving and paths",
      "Grading from survey points: pads cut and filled out to grade, spot elevations, slope arrows and an earthwork schedule",
      "Irrigation heads, drip and bubblers, with laterals, mainline and valves, pipes sized and zones checked",
      "Planting, earthwork and irrigation schedules",
      "Low impact development: rain barrels, cisterns and rain gardens, with the roof area draining to each and how much of a storm it keeps",
      "Photoscanned trees, shrubs, flowers, groundcovers and rocks; shrubs, flowers and rocks show as the scanned model in the 3D view",
      "Ponds, pools, fountains and reflecting pools",
    ],
  },
  {
    id: "render",
    title: "Rendering",
    summary: "Photoreal pictures of the building on its site.",
    items: [
      "Blender Cycles rendering with the sun from the site and date, 21 photographed skies and a moon",
      "Photographed textures at their real size, and plants as photoscanned models of their species",
      "Clear, rippled water in renders",
      "Walkthrough videos: camera keys from the 3D view, made into a video straight away or photoreal through Blender",
      "Build-sequence videos: foundation, framing, roof, rough-in, close-in, finishes and landscape, step by step and captioned",
      "Export for Unreal Engine and Twinmotion: the building as glTF, the scanned plant models and every plant's placement",
    ],
  },
  {
    id: "mep",
    title: "Plumbing, mechanical and electrical",
    summary: "Systems drawn the way they are built, and checked against the framing.",
    items: [
      "Pipe, duct, conduit and cable that turn only at the angles real fittings make: 1/16, 1/8 and 1/4 bends for waste, 45s and 90s for supply and duct",
      "Fittings drawn in 3D with their hubs and couplings; waste lines that fall 1/4\" per foot",
      "Runs that connect to fixtures, water heaters, furnaces, diffusers, receptacles, switches and the panel",
      "A connections schedule of every bend, tee, wye, stub-out and box connector",
      "A conflict check: holes bored through studs, plates and joists against the framing limits, and anything through a header, beam, column or another run",
      "A section through any wall showing the pipes, cable and boxes inside it",
    ],
  },
  {
    id: "coordination",
    title: "Clash checks and IFC",
    summary: "Find the clashes before they are built, and trade models with everyone else.",
    items: [
      "Clash checks between the building, the structure and the civil utilities, with issues and fixes",
      "IFC import from ArchiCAD, Revit and other programs, in the file's units, placed on the survey",
      "IFC4, glTF and OBJ export",
    ],
  },
];
