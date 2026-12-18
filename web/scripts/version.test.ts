/**
 * Version ordering decides whether the program is told an update exists, so it is checked: numeric
 * not alphabetical (1.10.0 is newer than 1.9.0), and the program's four-part 1.2.3.0 reads as 1.2.3.
 */
import { compareVersions, parseVersion } from "../src/lib/version.ts";

let failed = 0;
function check(what: string, got: unknown, want: unknown) {
  const ok = JSON.stringify(got) === JSON.stringify(want);
  if (!ok) failed++;
  console.log(`  ${ok ? "ok  " : "FAIL"}  ${what.padEnd(48)} want ${JSON.stringify(want)}   got ${JSON.stringify(got)}`);
}
const cmp = (a: string, b: string) => Math.sign(compareVersions(parseVersion(a)!, parseVersion(b)!));

console.log("\nreading versions");
check("1.2.3", parseVersion("1.2.3"), [1, 2, 3]);
check("v1.2.3 from a tag", parseVersion("v1.2.3"), [1, 2, 3]);
check("1.2.3.0 from the program", parseVersion("1.2.3.0"), [1, 2, 3]);
check("1.2 is refused", parseVersion("1.2"), null);
check("1.2.3-beta is refused", parseVersion("1.2.3-beta"), null);
check("empty is refused", parseVersion(""), null);

console.log("\nordering");
check("1.10.0 is newer than 1.9.0", cmp("1.10.0", "1.9.0"), 1);
check("1.0.1 is newer than 1.0.0.0", cmp("1.0.1", "1.0.0.0"), 1);
check("2.0.0 is newer than 1.99.99", cmp("2.0.0", "1.99.99"), 1);
check("1.2.3 equals 1.2.3.0", cmp("1.2.3", "1.2.3.0"), 0);
check("1.0.0 is older than 1.0.1", cmp("1.0.0", "1.0.1"), -1);

console.log(failed ? `\n${failed} check(s) FAILED.\n` : "\nAll checks passed.\n");
process.exit(failed ? 1 : 0);
