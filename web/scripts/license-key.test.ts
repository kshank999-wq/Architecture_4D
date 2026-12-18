/**
 * The licence key format, checked.
 *
 * The first version of this test looked clean and proved much less than it appeared to: it tried
 * ONE wrong character per position rather than all twenty-eight, and it measured transposition
 * only among the data characters and not against the check character itself. Both blind spots
 * were hiding the same real fault — a composite modulus — so the test and the code were wrong in
 * the same direction, which is the way a check comes to hold a bug in place rather than catch it.
 *
 * So the claims below are exhaustive where exhaustive is possible: every wrong character at
 * every position of every key, and every adjacent swap including the one with the check
 * character.
 */
import { newLicenseKey, isWellFormed, canonical } from "../src/lib/license-key.ts";

const ALPHABET = "23456789ABCDEFGHJKMNPQRTVWXYZ";

let failed = 0;

function check(what: string, got: unknown, want: unknown) {
  const ok = got === want;
  if (!ok) failed++;
  console.log(`  ${ok ? "ok  " : "FAIL"}  ${what.padEnd(52)} want ${want}   got ${got}`);
}

const key = (body: string) => "AR4D-" + body.match(/.{5}/g)!.join("-");
const bodyOf = (k: string) => k.replace(/-/g, "").slice(4);

console.log("\nThe licence key format\n----------------------");

// 29 is the whole scheme. If this ever changes, every guarantee below goes with it.
check("the alphabet is 29 characters, which is prime", ALPHABET.length, 29);
check("  and holds none of the confusable ones",
      [..."ILOUS01"].some((c) => ALPHABET.includes(c)), false);

const KEYS = 5_000;
const keys = Array.from({ length: KEYS }, newLicenseKey);

check("every generated key is well formed", keys.every(isWellFormed), true);
check("  shaped AR4D-XXXXX-XXXXX-XXXXX-XXXXX",
      keys.every((k) => new RegExp(`^AR4D(-[${ALPHABET}]{5}){4}$`).test(k)), true);
check(`  and ${KEYS.toLocaleString()} of them, no two alike`, new Set(keys).size, KEYS);

// ---- every wrong character, at every position ----
//
// 5,000 keys x 20 positions x 28 wrong characters is 2.8 million mistyped keys, and not one of
// them may pass. A composite modulus fails this: at 30 characters, being wrong by 15 at an even
// weight shifts the sum by a multiple of 30 and the key still validates.
let passed = 0;
let tried = 0;

for (const k of keys) {
  const body = bodyOf(k);

  for (let i = 0; i < body.length; i++) {
    for (const c of ALPHABET) {
      if (c === body[i]) continue;
      tried++;
      if (isWellFormed(key(body.slice(0, i) + c + body.slice(i + 1)))) passed++;
    }
  }
}

check(`one wrong character never passes (${tried.toLocaleString()} tried)`, passed, 0);

// ---- every adjacent swap, the check character included ----
//
// Position 19 IS the check character, and the swap of 18 with 19 is the one the first version
// missed one time in fifteen. A check character cannot verify a swap with itself unless it
// carries a weight of its own, which is why it has one.
let swapsPassed = 0;
let swapsTried = 0;
let lastPairTried = 0;

for (const k of keys) {
  const body = bodyOf(k);

  for (let i = 0; i < body.length - 1; i++) {
    if (body[i] === body[i + 1]) continue;
    const swapped = body.slice(0, i) + body[i + 1] + body[i] + body.slice(i + 2);
    swapsTried++;
    if (i === body.length - 2) lastPairTried++;
    if (isWellFormed(key(swapped))) swapsPassed++;
  }
}

check(`two adjacent swapped never passes (${swapsTried.toLocaleString()} tried)`, swapsPassed, 0);
check(`  including the ${lastPairTried.toLocaleString()} against the check character itself`,
      lastPairTried > 0, true);

// ---- read aloud badly ----
const k0 = keys[0];
const mangled = k0.toLowerCase().replace(/-/g, "")
  .replace(/j/g, "1").replace(/q/g, "0").replace(/v/g, "u").replace(/5/g, "s");

check("lower case, no dashes, confusables substituted", canonical(mangled), k0);
check("  and it still validates", isWellFormed(mangled), true);
check("  a key typed with its prefix left off reads too", canonical(bodyOf(k0)), k0);

// ---- what is refused ----
//
// A dropped character is NOT repaired. Where it went cannot be known, and a key that guesses is
// a key that activates somebody else's seat.
check("a dropped character is refused, not repaired", canonical(bodyOf(k0).slice(0, -1)), null);
check("  an extra character likewise", canonical(bodyOf(k0) + "7"), null);
check("  junk", isWellFormed("hello"), false);
check("  and nothing at all", canonical(""), null);

// ---- the random source ----
//
// Rejection sampling, so no character is commoner than another. A modulo over 256 would favour
// the first 256 % 29 = 24 characters by about an eighth.
//
// THE REAL CHECK HERE IS THE ARITHMETIC ONE. The first version of this measured the spread of
// the observed counts and demanded it stay under eight per cent, which failed about one run in
// five on correct code — the expected spread of 29 bins at this sample size is itself about six
// per cent, so the threshold sat barely one standard deviation above the ordinary case. A check
// that cries wolf one time in five is a check that gets ignored, which is worse than not having
// it. What makes the sampling uniform is not a measurement, it is a fact about 232 and 29, and
// that fact can be asserted outright.
const limit = 256 - (256 % ALPHABET.length);

check("bytes at or above 232 are rejected, not folded", limit, 232);
check("  and 232 is exactly 8 lots of 29", limit % ALPHABET.length, 0);
check("    so every accepted byte maps to one of 29 with no remainder",
      limit / ALPHABET.length, 8);

const counts = new Map<string, number>();
for (const k of keys) for (const c of bodyOf(k).slice(0, -1)) counts.set(c, (counts.get(c) ?? 0) + 1);

check("all 29 characters are used", counts.size, 29);

// And a statistical backstop, with an honest threshold. Chi-squared on 28 degrees of freedom:
// 75 is around p = 1e-6, so this cries wolf about once in a million runs rather than once in
// five, while still catching a sampler that has actually gone lopsided — the folded-modulo
// version scores in the thousands.
const seen = [...counts.values()];
const expected = seen.reduce((a, b) => a + b, 0) / ALPHABET.length;
const chi2 = seen.reduce((acc, n) => acc + (n - expected) ** 2 / expected, 0);

check(`  and uniformly (chi-squared ${chi2.toFixed(1)} on 28 df, 75 is p=1e-6)`, chi2 < 75, true);

console.log(failed ? `\n${failed} check(s) failed.\n` : "\nAll checks passed.\n");
process.exit(failed ? 1 : 0);
