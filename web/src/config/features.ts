/**
 * What the program does, for the home and features pages.
 *
 * Every line here is taken from the desktop repository's feature status report
 * (`docs/Architecture 4D - Feature Status.docx`), which is drawn from its README and roadmap
 * (`README.md`, `docs/ROADMAP.md`), and lists only what that report calls WORKING.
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
      "Doors and windows from a library of families, or made in the door and window creator",
      "Storefront and curtain wall: framing, mullions and glass, with doors dropped into a bay and the glass re-dividing",
      "Stairs, columns, beams, ceilings, rooms found from the walls, casework and furniture",
      "Move, copy, rotate, mirror, align and array, with grips, snaps and undo",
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
      "Trees, shrubs, grasses, groundcovers and boulders from 33 species, with rows, mass planting, lawns, beds, paving and paths",
      "Grading from survey points: pads cut and filled out to grade, spot elevations, slope arrows and an earthwork schedule",
      "Irrigation heads, drip and bubblers, with laterals, mainline and valves, pipes sized and zones checked",
      "Planting, earthwork and irrigation schedules",
    ],
  },
  {
    id: "render",
    title: "Rendering",
    summary: "Photoreal pictures of the building on its site.",
    items: [
      "Blender Cycles rendering with the sun from the site and date, 21 photographed skies and a moon",
      "Photographed textures at their real size, and plants as photoscanned models of their species",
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
