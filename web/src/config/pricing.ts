/**
 * What Architecture 4D costs, in one place.
 *
 * Every figure lives HERE, read by the marketing pages, the checkout routes and the Stripe
 * seeding script alike. Changing a price is an edit to this file and a re-run of
 * `npm run stripe:seed`, never a search through the site for a number written twice.
 *
 * Amounts are in CENTS, because that is what Stripe takes and a float dollar amount is how a
 * price comes to be out by a penny in one place and not another.
 *
 * ---- the shape of the thing ----
 *
 * A perpetual licence paid once, plus yearly maintenance per seat, and seats get cheaper in
 * bands as a firm buys more of them:
 *
 *     the first seat      $4,995 once   +  $495 a year
 *     seats 2 to 10         $995 once   +  $395 a year
 *     seat 11 onward        $495 once   +  $295 a year
 *
 * The bands are GRADUATED, not a cliff: a firm with twelve seats pays the first-seat rate once,
 * the middle rate nine times and the top rate twice. Crossing ten does not reprice the seats
 * already bought. That is the reading of "after 10 licences $495 per seat" that cannot surprise
 * anybody with a bill, and it is the one Stripe's own graduated tiers implement, so the same
 * arithmetic runs on both sides of the checkout.
 */

export const CURRENCY = "usd";

/**
 * The seat bands, cheapest-last, as a single list.
 *
 * `upTo` is inclusive and counts TOTAL seats, so the first band covers seat 1, the second covers
 * seats 2 through 10, and the last runs to infinity. Both the one-time amount and the yearly
 * maintenance for a seat come from the same row, which is why they cannot drift apart: there is
 * no second table of maintenance rates to forget to edit.
 *
 * Stripe's graduated tiers take these boundaries verbatim. See `scripts/stripe-seed.ts`.
 */
export const SEAT_TIERS = [
  {
    upTo: 1,
    amount: 499_500,
    maintenance: 49_500,
    label: "the first seat",
  },
  {
    upTo: 10,
    amount: 99_500,
    maintenance: 39_500,
    label: "seats 2 to 10",
  },
  {
    upTo: Number.POSITIVE_INFINITY,
    amount: 49_500,
    maintenance: 29_500,
    label: "seat 11 onward",
  },
] as const;

export type SeatTier = (typeof SEAT_TIERS)[number];

/**
 * The licence itself: paid once, owned for ever.
 *
 * A perpetual licence does not stop working when maintenance lapses. It stops receiving NEW
 * versions. That distinction is the whole of this pricing model and it is decided in one place
 * — `release_is_covered` in the first migration, asked by `src/lib/entitlement.ts`.
 */
export const LICENCE = {
  /** The first seat. Same figure as `SEAT_TIERS[0].amount`, named for the checkout. */
  amount: SEAT_TIERS[0].amount,
  name: "Architecture 4D — perpetual licence",
  description:
    "One seat, owned outright. Includes the first year of maintenance and every release " +
    "published during it.",
  /** Maintenance bundled with the first purchase, in months. Zero to sell it separately. */
  includedMaintenanceMonths: 12,
} as const;

/** How many machines one seat may be activated on at once. */
export const ACTIVATIONS_PER_SEAT = 2;

/**
 * A grace period after maintenance lapses, in days.
 *
 * Renewals fail for dull reasons — an expired card, a finance department. Cutting a paying firm
 * off from downloads the hour a charge bounces is a support ticket and a bad first impression,
 * so a release published inside the grace window still counts as covered.
 */
export const MAINTENANCE_GRACE_DAYS = 14;

/** What maintenance is called where a customer sees it. */
export const MAINTENANCE = {
  name: "Architecture 4D — annual maintenance",
  description:
    "Every release published while it is active, per seat. The licence keeps working for ever " +
    "either way; without maintenance it stays on the last version it was entitled to.",
  interval: "year",
} as const;

/** One band's worth of a quote: how many seats fell in it, and what they cost. */
export interface QuoteLine {
  tier: SeatTier;
  /** How many seats landed in this band. Always at least one; empty bands are not listed. */
  seats: number;
  once: number;
  yearly: number;
}

export interface Quote {
  seats: number;
  lines: QuoteLine[];
  /** Paid once, for the licence and the seats. */
  once: number;
  /** Paid every year, for maintenance on all of them. */
  yearly: number;
}

/**
 * What a given number of seats costs, broken down by band.
 *
 * THIS IS THE ONLY PLACE THE ARITHMETIC HAPPENS. The pricing page renders this, the checkout
 * builds its Stripe line items from this, and the seeding script derives the tiered maintenance
 * price from the same `SEAT_TIERS` it walks. A quote shown to a customer and the quote they are
 * charged are therefore the same computation, not two that agree today.
 *
 * Throws on anything that is not a whole number of seats, one or more. A checkout that silently
 * rounds 2.5 seats is worse than one that refuses it.
 */
export function quote(seats: number): Quote {
  if (!Number.isInteger(seats) || seats < 1) {
    throw new RangeError(`seats must be a whole number, one or more; got ${seats}`);
  }

  const lines: QuoteLine[] = [];
  let allocated = 0;

  for (const tier of SEAT_TIERS) {
    const upTo = Math.min(tier.upTo, seats);
    const inBand = upTo - allocated;

    if (inBand > 0) {
      lines.push({
        tier,
        seats: inBand,
        once: inBand * tier.amount,
        yearly: inBand * tier.maintenance,
      });
      allocated = upTo;
    }

    if (allocated >= seats) break;
  }

  return {
    seats,
    lines,
    once: lines.reduce((sum, l) => sum + l.once, 0),
    yearly: lines.reduce((sum, l) => sum + l.yearly, 0),
  };
}

/** Formatted for a page, from the figure above rather than typed out again beside it. */
export function price(cents: number): string {
  return new Intl.NumberFormat("en-US", {
    style: "currency",
    currency: CURRENCY.toUpperCase(),
    minimumFractionDigits: cents % 100 === 0 ? 0 : 2,
  }).format(cents / 100);
}

/** The figures above are the real ones: settled 2026-11-18, revised 2026-12-01 to match the Stripe catalog. */
export const PRICES_ARE_PROVISIONAL = false;
