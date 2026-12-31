/**
 * The checkout charges what the pricing page shows.
 *
 * The line items are built from `quote()`, and this checks that they add up to `quote()`'s total
 * for every seat count the form will sell — so a future edit that builds them some other way and
 * drifts by a band fails here rather than on somebody's card.
 */
import {
  addedSeatLines,
  addSeatsNotice,
  addSeatsQuote,
  addSeatsSessionParams,
  checkoutSessionParams,
  lineItems,
  maintenanceEndsAt,
  MAX_ONLINE_SEATS,
  renewalNotice,
  seatsFrom,
} from "../src/lib/checkout-plan.ts";
import { quote } from "../src/config/pricing.ts";

let failed = 0;

function check(what: string, got: unknown, want: unknown) {
  const ok = got === want;
  if (!ok) failed++;
  console.log(`  ${ok ? "ok  " : "FAIL"}  ${what.padEnd(58)} want ${want}   got ${got}`);
}

console.log("\nline items add up to the quote");
let mismatches = 0;
let seatMismatches = 0;
for (let seats = 1; seats <= MAX_ONLINE_SEATS; seats++) {
  const items = lineItems(seats);
  const total = items.reduce((sum, i) => sum + i.price_data.unit_amount * i.quantity, 0);
  if (total !== quote(seats).once) mismatches++;
  if (items.reduce((sum, i) => sum + i.quantity, 0) !== seats) seatMismatches++;
}
check(`charged total = quote() for 1..${MAX_ONLINE_SEATS} seats (mismatches)`, mismatches, 0);
check(`seats charged = seats asked for (mismatches)`, seatMismatches, 0);
check("12 seats is three lines", lineItems(12).length, 3);
check("12 seats: middle band quantity", lineItems(12)[1].quantity, 9);
check("1 seat is one line", lineItems(1).length, 1);

console.log("\nseat counts from a form");
check("'3' is 3", seatsFrom("3"), 3);
check("' 12 ' is 12", seatsFrom(" 12 "), 12);
check("'0' is refused", seatsFrom("0"), null);
check("'-2' is refused", seatsFrom("-2"), null);
check("'2.5' is refused", seatsFrom("2.5"), null);
check("'abc' is refused", seatsFrom("abc"), null);
check("empty is refused", seatsFrom(""), null);
check(`${MAX_ONLINE_SEATS} is allowed`, seatsFrom(String(MAX_ONLINE_SEATS)), MAX_ONLINE_SEATS);
check(`${MAX_ONLINE_SEATS + 1} goes to sales`, seatsFrom(String(MAX_ONLINE_SEATS + 1)), null);

console.log("\nthe included year");
check(
  "bought 30 Nov 2026 -> ends 30 Nov 2027",
  maintenanceEndsAt(new Date("2026-11-30T15:00:00Z")).toISOString(),
  "2027-11-30T15:00:00.000Z",
);
check(
  "bought 29 Feb 2028 -> ends 1 Mar 2029 (no 29 Feb)",
  maintenanceEndsAt(new Date("2028-02-29T00:00:00Z")).toISOString().slice(0, 10),
  "2029-03-01",
);
check(
  "renewal notice states the yearly figure",
  renewalNotice(12, new Date("2026-11-30T00:00:00Z")).includes("$4,640 a year for 12 seats"),
  true,
);
check(
  "renewal notice states the date",
  renewalNotice(1, new Date("2026-11-30T00:00:00Z")).includes("November 30, 2027"),
  true,
);

console.log("\nadding seats continues from the firm's count");
// A firm that buys in two goes pays exactly what it would have paid buying once.
let splitMismatches = 0;
let splitSeatMismatches = 0;
for (let existing = 1; existing <= 40; existing++) {
  for (let adding = 1; adding <= 40; adding++) {
    const q = addSeatsQuote(existing, adding);
    if (quote(existing).once + q.once !== quote(existing + adding).once) splitMismatches++;
    if (addedSeatLines(existing, adding).reduce((s, l) => s + l.seats, 0) !== adding) splitSeatMismatches++;
  }
}
check("bought in two goes = bought at once, 1..40 + 1..40 (mismatches)", splitMismatches, 0);
check("  seats charged = seats added (mismatches)", splitSeatMismatches, 0);
// Hand-worked: 1 seat, adding 2 -> seats 2 and 3, both $995.
check("1 seat + 2: $1,990", addSeatsQuote(1, 2).once, 199_000);
// 9 seats, adding 3 -> seat 10 at $995, seats 11 and 12 at $495.
check("9 seats + 3: $995 + 2 x $495 = $1,985", addSeatsQuote(9, 3).once, 198_500);
check("  in two bands", addedSeatLines(9, 3).length, 2);
check("  one seat in the middle band", addedSeatLines(9, 3)[0].seats, 1);
// 12 seats, adding 5 -> all at $495.
check("12 seats + 5: 5 x $495 = $2,475", addSeatsQuote(12, 5).once, 247_500);
check("renewal 3 -> 5 seats: $1,285 -> $2,075", `${addSeatsQuote(3, 2).yearlyBefore}->${addSeatsQuote(3, 2).yearlyAfter}`, "128500->207500");
check(
  "notice: covered until the renewal date, then the new yearly figure",
  addSeatsNotice(3, 2, new Date("2027-12-01T00:00:00Z")).includes("until December 1, 2027. From then your renewal is $2,075 a year for 5 seats"),
  true,
);
const addParams = addSeatsSessionParams({
  customerId: "cus_x", orgId: "org", licenseId: "lic", existing: 9, adding: 3,
  renewsOn: null, siteUrl: "https://architecture-4d.com",
});
check("add-seats checkout charges the existing customer", addParams.customer, "cus_x");
check("  and says what it is in its metadata", addParams.metadata?.kind, "add_seats");
check("  with the count it was priced from", addParams.metadata?.seats_before, "9");
check(
  "  and the line items add up",
  (addParams.line_items ?? []).reduce((s, l) => s + (l.price_data?.unit_amount ?? 0) * (l.quantity ?? 0), 0),
  198_500,
);
check("  with Managed Payments off (it refuses custom_text)", addParams.managed_payments?.enabled, false);
const buyParams = checkoutSessionParams(3, "https://architecture-4d.com", new Date("2026-12-22T00:00:00Z"));
check("new-licence checkout has Managed Payments off", buyParams.managed_payments?.enabled, false);
check("  and still shows the renewal notice", typeof buyParams.custom_text?.submit?.message, "string");
let refusedZero = false;
try { addedSeatLines(3, 0); } catch { refusedZero = true; }
check("adding no seats is refused", refusedZero, true);

console.log(failed ? `\n${failed} check(s) FAILED.\n` : "\nAll checks passed.\n");
process.exit(failed ? 1 : 0);
