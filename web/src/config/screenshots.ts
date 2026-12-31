/**
 * Screenshots of the desktop program, shown on the home and features pages.
 *
 * ONLY REAL ONES. Each entry must be a capture of Architecture 4D itself, saved in
 * `public/screenshots/` under the file name given here. The gallery hides itself while this list
 * is empty, so the site never shows a placeholder or a mock-up passed off as the product.
 *
 * `public/screenshots/README.md` lists the shots worth taking and how to take them.
 */

export interface Screenshot {
  /** File in public/screenshots/, e.g. "surface-contours.png". */
  file: string;
  /** What is on screen, for people who cannot see the image. */
  alt: string;
  /** One line shown under it. */
  caption: string;
  /** Pixel size of the file, so the page reserves the space before it loads. */
  width: number;
  height: number;
}

export const SCREENSHOTS: Screenshot[] = [
  ["house-3d.webp", "The sample house in the 3D view, with the project browser listing its views, schedules and sheets", "The building model in 3D."],
  ["elevations.webp", "A sheet with the house's four exterior elevations, hidden lines removed, with level marks", "Elevations on a sheet, drawn from the model."],
  ["storefront-3d.webp", "The house in 3D with a storefront set into its south wall, and the storefront's own 3D view in Properties", "Storefront and curtain wall, set into a wall."],
  ["landscape-3d.webp", "The house on a lawn in 3D with trees, a hedge, a planting bed and a path, a coast live oak selected in Properties", "Landscape: planting around the building."],
  ["irrigation.webp", "Irrigation laid out around the house in plan: heads with their coverage, drip, tree bubblers, valves, laterals and the mainline", "Irrigation: heads, drip and pipes sized for their flow."],
  ["coordinates.webp", "The Collaborate tab with Coordinates, Set Center and Zoom to Center; in the plan the project center is marked with an orange ring and cross, labelled with its name and survey coordinates, with a section line cut through it, and the status bar reads the cursor's easting and northing", "Coordinates: a project center over the survey, marked the same way as in Civil Survey 4D."],
  ["site-plan.webp", "The house over the linked civil drawing in plan, with the civil linework and its labels lettered in feet and inches", "Linked to the civil site."],
  ["clash.webp", "The clash issues list, with each issue's elements, depth, severity and status", "Clash checks with the civil utilities and the structure."],
].map(([file, alt, caption]) => ({ file, alt, caption, width: 1028, height: 749 }));

/** The North Arrow window, captured at its own smaller size. */
SCREENSHOTS.push(...[
  ["north-arrow-compass.webp", "The North Arrow window with the compass rose chosen and Acme Engineering typed as the company name, its preview showing the eight-point rose with the name in a white disc at its centre", "North arrows: your company name in the middle of the office's arrow."],
  ["north-arrow-modern.webp", "The North Arrow window with the modern band chosen: a heavy ring with a solid arrowhead and Acme Engineering in its centre", "Six styles to choose from, kept for every project."],
].map(([file, alt, caption]) => ({ file, alt, caption, width: 612, height: 340 })));

/** The Coordinates window, captured at its own size. */
SCREENSHOTS.push(...[
  ["coordinates-window.webp", "The Coordinates window: the survey's coordinate system and vertical datum, the model origin's easting, northing and elevation, project north in degrees clockwise of true north with a True north button, the project center by name and survey coordinates with Pick in plan and Building center, and whether positions read in survey or project coordinates", "The Coordinates window: survey control, project north and the project center in one place."],
].map(([file, alt, caption]) => ({ file, alt, caption, width: 552, height: 382 })));
