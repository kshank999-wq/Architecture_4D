/**
 * Licence keys: how one is made, and how one is checked without a network.
 *
 * Format: `AR4D-XXXXX-XXXXX-XXXXX-XXXXX`
 *
 * Four groups of five from a 29-character alphabet, the last character being a check character
 * over the rest. Nineteen random characters is about 92 bits, far beyond guessing, and the check
 * character is not there for security at all.
 *
 * **The check character is there so a typo fails offline.** A surveyor reading a key off a
 * printed invoice into a dialog on a site hut's laptop with no signal needs "that key is
 * mistyped" at once, not "could not reach the licence server" after a thirty second timeout. The
 * desktop app runs `isWellFormed` with no network and can say which of the two it is.
 *
 * ---- why twenty-nine characters ----
 *
 * Because 29 is prime, and that is the whole reason the scheme works.
 *
 * The check is a weighted sum mod the alphabet length: position i carries weight i+2, the check
 * character itself carries weight 1, and the total is zero. Two guarantees fall out of a prime
 * modulus and out of nothing else:
 *
 *   ONE WRONG CHARACTER always fails. A character wrong by d at weight w shifts the sum by d·w,
 *   and d·w ≡ 0 (mod p) with d ≠ 0 and w ≠ 0 is impossible when p is prime. With a composite
 *   modulus it is not: at 30 characters, being wrong by 15 at an even weight shifts the sum by a
 *   multiple of 30 and the key still validates. That is not a corner case — it is one wrong
 *   character in thirty passing silently.
 *
 *   TWO ADJACENT CHARACTERS SWAPPED always fails, the check character included. Swapping
 *   neighbours shifts the sum by (aᵢ − aⱼ)(wⱼ − wᵢ), and neither factor can be zero mod a prime:
 *   the first because the characters differ, the second because consecutive weights differ by
 *   one — and the check character's own weight of 1 differs from its neighbour's 20 by 19, which
 *   is likewise nonzero mod 29.
 *
 * The first version of this used thirty characters and no weight on the check character. Its
 * tests looked clean because they tried ONE wrong character per position rather than all
 * twenty-nine, and transposition was only ever measured among the data. Driven properly it
 * missed one swap in fifteen at the last position. Both faults were the modulus.
 *
 * I, L, O, U, S, 0 and 1 are out of the alphabet and forgiven on the way in. Those are the
 * characters people actually transpose reading a key aloud — I/1/L, O/0, S/5, U/V — so a key
 * dictated over a phone and typed wrong still resolves to the right one.
 */

/** Prime. See above — this is load-bearing, not a round number. */
const ALPHABET = "23456789ABCDEFGHJKMNPQRTVWXYZ";
const MOD = ALPHABET.length; // 29

const GROUPS = 4;
const GROUP_LEN = 5;
const BODY_LEN = GROUPS * GROUP_LEN; // 19 random + 1 check
const PREFIX = "AR4D";

/** What the check character itself weighs. Distinct from every data weight, which is 2..20. */
const CHECK_WEIGHT = 1;

/** Characters that are not in the alphabet, mapped to what they were almost certainly meant to be. */
const FORGIVE: Record<string, string> = {
  I: "J", L: "J", "1": "J",
  O: "Q", "0": "Q",
  U: "V",
  S: "5",
};

/**
 * A new key, from the platform's cryptographic random source.
 *
 * `crypto.getRandomValues` and not `Math.random`, which is not a matter of being careful: a key
 * generated from a predictable source is a key anybody can generate, and this is the only thing
 * between the software and being copied.
 *
 * Rejection sampling rather than a modulo, because 256 is not a multiple of 29 and taking the
 * remainder would make the first few letters of the alphabet turn up measurably more often than
 * the rest. The bias is small and it is also entirely avoidable.
 */
export function newLicenseKey(): string {
  const body: string[] = [];
  const limit = 256 - (256 % MOD);

  while (body.length < BODY_LEN - 1) {
    const bytes = new Uint8Array(32);
    crypto.getRandomValues(bytes);

    for (const byte of bytes) {
      if (body.length >= BODY_LEN - 1) break;
      if (byte >= limit) continue; // rejected, not folded
      body.push(ALPHABET[byte % MOD]);
    }
  }

  const raw = body.join("");

  return [PREFIX, ...chunk(raw + checkChar(raw), GROUP_LEN)].join("-");
}

/**
 * Is this a key at all?
 *
 * Says nothing about whether it was ever sold, which is the server's business. This is the
 * question the desktop app can answer on its own with no signal: is what the customer typed even
 * a key, or did they fumble a character.
 */
export function isWellFormed(key: string): boolean {
  const body = normalise(key);

  return body !== null && checkChar(body.slice(0, -1)) === body.slice(-1);
}

/**
 * The canonical form of what somebody typed, or null if it is not a key.
 *
 * Case, dashes and spaces are ignored and the seven confusable characters are forgiven. What is
 * NOT forgiven is the wrong NUMBER of characters: that is a dropped character rather than a
 * misread one, and guessing where it went would be inventing a key rather than reading one.
 */
export function canonical(key: string): string | null {
  const body = normalise(key);

  return body === null ? null : [PREFIX, ...chunk(body, GROUP_LEN)].join("-");
}

function normalise(key: string): string | null {
  const typed = (key ?? "").toUpperCase().replace(/[\s-]/g, "");
  const body = [...(typed.startsWith(PREFIX) ? typed.slice(PREFIX.length) : typed)]
    .map((c) => FORGIVE[c] ?? c)
    .join("");

  if (body.length !== BODY_LEN) return null;
  if ([...body].some((c) => !ALPHABET.includes(c))) return null;

  return body;
}

/** The character that makes the weighted sum come to zero, mod a prime. */
function checkChar(body: string): string {
  let sum = 0;

  for (let i = 0; i < body.length; i++) {
    sum += ALPHABET.indexOf(body[i]) * (i + 2);
  }

  // c·CHECK_WEIGHT ≡ −sum. CHECK_WEIGHT is 1, so the inverse is 1 and this is a negation; it is
  // written as a division anyway so that changing the weight cannot silently stop working.
  const c = (((-sum % MOD) + MOD) % MOD) * modInverse(CHECK_WEIGHT, MOD);

  return ALPHABET[c % MOD];
}

/** a⁻¹ mod p, by Fermat. Valid because MOD is prime and a is never a multiple of it. */
function modInverse(a: number, p: number): number {
  let result = 1;
  let base = ((a % p) + p) % p;
  let exp = p - 2;

  while (exp > 0) {
    if (exp & 1) result = (result * base) % p;
    base = (base * base) % p;
    exp >>= 1;
  }

  return result;
}

function chunk(s: string, n: number): string[] {
  const out: string[] = [];
  for (let i = 0; i < s.length; i += n) out.push(s.slice(i, i + n));
  return out;
}
