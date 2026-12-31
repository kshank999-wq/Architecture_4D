/**
 * Release versions: MAJOR.MINOR.PATCH, the form the release workflow takes from its git tag.
 *
 * The program reports its own version as the four-part assembly version (1.2.3.0), so a fourth
 * part is accepted and ignored.
 */

export type Version = [number, number, number];

export function parseVersion(text: string | null | undefined): Version | null {
  const m = /^v?(\d+)\.(\d+)\.(\d+)(?:\.\d+)?$/.exec(String(text ?? "").trim());
  return m ? [Number(m[1]), Number(m[2]), Number(m[3])] : null;
}

/** Negative if a is older, zero if equal, positive if a is newer. */
export function compareVersions(a: Version, b: Version): number {
  for (let i = 0; i < 3; i++) if (a[i] !== b[i]) return a[i] - b[i];
  return 0;
}

export const formatVersion = (v: Version) => v.join(".");
