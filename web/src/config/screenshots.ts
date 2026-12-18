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

export const SCREENSHOTS: Screenshot[] = [];
