/**
 * What the program does, for the home and features pages.
 *
 * Every line here is taken from the desktop repository's README and roadmap
 * (`README.md`, `docs/ROADMAP.md`) and lists only what that report calls WORKING.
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
      "The building published in 3D for the civil drawing on every save",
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
