/**
 * The seat bands, checked.
 *
 * Graduated pricing is arithmetic nobody does in their head, and it goes wrong at exactly one
 * place: the boundary. Seat ten and seat eleven are priced from different rows, and an off-by-one
 * there is invisible — the total still looks like a plausible number, it is just the wrong one,
 * and the customer finds out on their invoice.
 *
 * So the totals below are HAND-COMPUTED from the figures the owner gave, written out longhand in
 * the comments, and the sweep at the end rebuilds every total by an unrelated route: pricing each
 * seat one at a time by its own index, rather than a band at a time by its width. Two ways of
 * counting the same money that agree for two hundred seats is worth more than one way checked
 * twice.
 */
import { quote, price, SEAT_TIERS, type SeatTier } from "../src/config/pricing.ts";

let failed = 0;

function check(what: string, got: unknown, want: unknown) {
  const ok = got === want;
  if (!ok) failed++;
  console.log(`  ${ok ? "ok  " : "FAIL"}  ${what.padEnd(54)} want ${want}   got ${got}`);
}

function throws(what: string, fn: () => unknown) {
  let threw = false;
  try {
    fn();
  } catch {
    threw = true;
  }
  check(what, threw, true);
}

console.log("\nThe seat bands\n--------------");

// ---- the bands themselves ----
check("three bands", SEAT_TIERS.length, 3);
check("  the first covers seat 1 alone", SEAT_TIERS[0].upTo, 1);
check("  the second runs to seat 10", SEAT_TIERS[1].upTo, 10);
check("  the third never ends", SEAT_TIERS[2].upTo, Number.POSITIVE_INFINITY);

check("each band is cheaper than the one before it",
      SEAT_TIERS.every((t, i) => i === 0 || t.amount < SEAT_TIERS[i - 1].amount), true);
check("  and so is its maintenance",
      SEAT_TIERS.every((t, i) => i === 0 || t.maintenance < SEAT_TIERS[i - 1].maintenance), true);

// ---- the figures, as the owner gave them ----
check("the first seat is $4,995", SEAT_TIERS[0].amount, 499_500);
check("  with $495 a year", SEAT_TIERS[0].maintenance, 49_500);
check("seats 2 to 10 are $995", SEAT_TIERS[1].amount, 99_500);
check("  with $395 a year", SEAT_TIERS[1].maintenance, 39_500);
check("seat 11 onward is $495", SEAT_TIERS[2].amount, 49_500);
check("  with $295 a year", SEAT_TIERS[2].maintenance, 29_500);

// ---- totals, hand-computed ----
//
//   1 seat    4995                        = 4,995      495                     =   495
//   2 seats   4995 +  995                 = 5,990      495 + 395               =   890
//  10 seats   4995 +  995x9               = 13,950     495 + 395x9             = 4,050
//  11 seats   4995 +  995x9 + 495         = 14,445     495 + 395x9 + 295       = 4,345
//  25 seats   4995 +  995x9 + 495x15      = 21,375     495 + 395x9 + 295x15    = 8,475
console.log("\n  totals");
check("one seat, once", quote(1).once, 499_500);
check("one seat, a year", quote(1).yearly, 49_500);
check("two seats, once", quote(2).once, 599_000);
check("two seats, a year", quote(2).yearly, 89_000);
check("ten seats, once", quote(10).once, 1_395_000);
check("ten seats, a year", quote(10).yearly, 405_000);
check("eleven seats, once", quote(11).once, 1_444_500);
check("eleven seats, a year", quote(11).yearly, 434_500);
check("twenty-five seats, once", quote(25).once, 2_137_500);
check("twenty-five seats, a year", quote(25).yearly, 847_500);

// ---- the boundary ----
//
// The whole scheme turns on ten, so it is worth saying out loud what happens either side of it.
console.log("\n  the boundary at ten");
check("ten seats fill two bands", quote(10).lines.length, 2);
check("  eleven reach into the third", quote(11).lines.length, 3);
check("  and the third holds exactly one seat", quote(11).lines[2].seats, 1);
check("the eleventh seat costs $495 and no more",
      quote(11).once - quote(10).once, 49_500);
check("  and adds $295 to the renewal", quote(11).yearly - quote(10).yearly, 29_500);
check("the tenth seat still costs $995", quote(10).once - quote(9).once, 99_500);
check("crossing ten does not reprice the first ten",
      quote(20).lines[0].once + quote(20).lines[1].once, quote(10).once);

// ---- what is refused ----
console.log("\n  refused");
throws("no seats at all", () => quote(0));
throws("  a negative count", () => quote(-3));
throws("  half a seat", () => quote(2.5));
throws("  not a number", () => quote(Number.NaN));

// ---- the sweep: the same money, counted the other way ----
//
// Above, a band at a time. Here, a seat at a time: seat n is priced by finding the first band
// whose ceiling it does not exceed. Nothing in this loop shares code with `quote` except the
// table of rates itself, so if the band-walk has an off-by-one, these two disagree.
function rateForSeat(n: number): SeatTier {
  return SEAT_TIERS.find((t) => n <= t.upTo)!;
}

console.log("\n  counted the other way, 1 to 200 seats");
let onceMismatch = 0;
let yearlyMismatch = 0;
let seatsMismatch = 0;
let notMonotonic = 0;
let marginalRose = 0;
let previousMarginal = Number.POSITIVE_INFINITY;

for (let seats = 1; seats <= 200; seats++) {
  let once = 0;
  let yearly = 0;
  for (let n = 1; n <= seats; n++) {
    const tier = rateForSeat(n);
    once += tier.amount;
    yearly += tier.maintenance;
  }

  const q = quote(seats);
  if (q.once !== once) onceMismatch++;
  if (q.yearly !== yearly) yearlyMismatch++;
  if (q.lines.reduce((a, l) => a + l.seats, 0) !== seats) seatsMismatch++;

  if (seats > 1) {
    const marginal = q.once - quote(seats - 1).once;
    if (marginal <= 0) notMonotonic++;
    if (marginal > previousMarginal) marginalRose++;
    previousMarginal = marginal;
  }
}

check("every total agrees, seat by seat", onceMismatch, 0);
check("  every renewal too", yearlyMismatch, 0);
check("  and the bands always account for every seat", seatsMismatch, 0);
check("one more seat always costs something", notMonotonic, 0);
check("  and never more than the seat before it", marginalRose, 0);

// ---- what a page will print ----
console.log("\n  formatting");
check("the licence reads as money", price(499_500), "$4,995");
check("  a renewal too", price(49_500), "$495");
check("  and cents show when there are any", price(39_599), "$395.99");

console.log(failed ? `\n${failed} check(s) failed.\n` : "\nAll checks passed.\n");
process.exit(failed ? 1 : 0);
