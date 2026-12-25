/**
 * What a checkout is made of, worked out with no network: the line items Stripe is asked to
 * charge, the day the included maintenance ends, and what the customer is told about renewal.
 *
 * Kept apart from the code that talks to Stripe so `scripts/checkout-plan.test.ts` can check it
 * with node alone — and because the figure charged must be `quote()`'s figure, not a second
 * computation that agrees with it today.
 */

import type Stripe from "stripe";
import { CURRENCY, LICENCE, MAINTENANCE, price, quote } from "../config/pricing.ts";

/** Past this many seats in one go, a person should talk to the buyer, not a form. */
export const MAX_ONLINE_SEATS = 100;

/** A seat count from a form field, or null if it is not one this checkout will sell. */
export function seatsFrom(input: unknown): number | null {
  const n = typeof input === "number" ? input : Number(String(input ?? "").trim());
  return Number.isInteger(n) && n >= 1 && n <= MAX_ONLINE_SEATS ? n : null;
}

export interface PlannedLineItem {
  price_data: {
    currency: string;
    unit_amount: number;
    product_data: { name: string; description: string };
  };
  quantity: number;
}

/** One line per seat band, straight from `quote()`, so the invoice shows how the price was made. */
export function lineItems(seats: number): PlannedLineItem[] {
  return quote(seats).lines.map((line) => ({
    price_data: {
      currency: CURRENCY,
      unit_amount: line.tier.amount,
      product_data: {
        name: `${LICENCE.name} (${line.tier.label})`,
        description: "Perpetual licence. Includes the first year of maintenance.",
      },
    },
    quantity: line.seats,
  }));
}

/** The day the maintenance bundled with a purchase on `from` runs out. */
export function maintenanceEndsAt(from: Date): Date {
  const end = new Date(from.getTime());
  end.setUTCMonth(end.getUTCMonth() + LICENCE.includedMaintenanceMonths);
  return end;
}

/** What the customer is told before paying, so the renewal is never a surprise. */
export function renewalNotice(seats: number, from: Date): string {
  const when = maintenanceEndsAt(from).toLocaleDateString("en-US", {
    year: "numeric",
    month: "long",
    day: "numeric",
    timeZone: "UTC",
  });
  return (
    `${MAINTENANCE.name} is included until ${when}. It then renews automatically at ` +
    `${price(quote(seats).yearly)} a year for ${seats} seat${seats === 1 ? "" : "s"}, charged to this card. ` +
    `Cancel any time; the licence keeps working either way.`
  );
}

/**
 * The business sells the licence itself; Stripe only takes the payment. New Stripe accounts turn
 * Managed Payments (Stripe as the merchant of record) on by default, which refuses `custom_text`
 * (the renewal notice beside the Pay button) and would change who invoices the customer, so every
 * session here turns it off explicitly rather than depending on the account's dashboard setting.
 */
const SELLER_OF_RECORD = { managed_payments: { enabled: false } } satisfies Partial<Stripe.Checkout.SessionCreateParams>;

/**
 * The Checkout Session request, exactly as `/api/checkout` sends it.
 *
 * The card is saved for later use (`setup_future_usage`) because the included year of maintenance
 * renews on it automatically, which the customer is told beside the Pay button before paying.
 */
export function checkoutSessionParams(seats: number, siteUrl: string, now: Date): Stripe.Checkout.SessionCreateParams {
  return {
    mode: "payment",
    line_items: lineItems(seats),
    customer_creation: "always",
    billing_address_collection: "required",
    payment_intent_data: { setup_future_usage: "off_session" },
    custom_fields: [
      {
        key: "company",
        label: { type: "custom", custom: "Company name" },
        type: "text",
        optional: true,
      },
    ],
    custom_text: { submit: { message: renewalNotice(seats, now) } },
    ...SELLER_OF_RECORD,
    metadata: { seats: String(seats) },
    success_url: `${siteUrl}/checkout/success?session_id={CHECKOUT_SESSION_ID}`,
    cancel_url: `${siteUrl}/pricing`,
  };
}

/**
 * The renewal subscription. Its trial IS the included year: nothing is charged until `trial_end`,
 * and then the card saved at checkout is.
 */
export function maintenanceSubscriptionParams(args: {
  customerId: string;
  priceId: string;
  seats: number;
  endsAt: Date;
  paymentMethod: string | undefined;
  orgId: string;
  sessionId: string;
}): Stripe.SubscriptionCreateParams {
  return {
    customer: args.customerId,
    items: [{ price: args.priceId, quantity: args.seats }],
    trial_end: Math.floor(args.endsAt.getTime() / 1000),
    default_payment_method: args.paymentMethod,
    proration_behavior: "none",
    metadata: { org_id: args.orgId, checkout_session: args.sessionId },
  };
}

// ---------------------------------------------------------------------------------------------
// adding seats to a licence a firm already has
// ---------------------------------------------------------------------------------------------

/**
 * The bands the NEW seats fall in, for a firm that already has `existing` seats and adds `adding`.
 *
 * Seat numbering continues from the firm's count, so a firm with 9 seats adding 3 buys seat 10 at
 * the middle rate and seats 11 and 12 at the lowest. Worked as the difference of two quotes, band
 * by band, so it can only ever agree with `quote()`: the firm pays, in total, exactly what it would
 * have paid buying all its seats at once.
 */
export function addedSeatLines(existing: number, adding: number): { tier: ReturnType<typeof quote>["lines"][number]["tier"]; seats: number }[] {
  if (!Number.isInteger(existing) || existing < 1) throw new RangeError(`existing seats must be 1 or more; got ${existing}`);
  if (!Number.isInteger(adding) || adding < 1) throw new RangeError(`seats to add must be 1 or more; got ${adding}`);
  const before = new Map(quote(existing).lines.map((l) => [l.tier.label, l.seats]));
  return quote(existing + adding)
    .lines.map((l) => ({ tier: l.tier, seats: l.seats - (before.get(l.tier.label) ?? 0) }))
    .filter((l) => l.seats > 0);
}

/** What adding seats costs now, and what the firm's renewal becomes. */
export function addSeatsQuote(existing: number, adding: number) {
  const lines = addedSeatLines(existing, adding);
  return {
    lines,
    once: lines.reduce((sum, l) => sum + l.seats * l.tier.amount, 0),
    yearlyBefore: quote(existing).yearly,
    yearlyAfter: quote(existing + adding).yearly,
  };
}

/** What the customer is told before paying for added seats. */
export function addSeatsNotice(existing: number, adding: number, renewsOn: Date | null): string {
  const q = addSeatsQuote(existing, adding);
  const when = renewsOn
    ? renewsOn.toLocaleDateString("en-US", { year: "numeric", month: "long", day: "numeric", timeZone: "UTC" })
    : null;
  return (
    `The new seat${adding === 1 ? " is" : "s are"} covered by your current maintenance at no extra charge` +
    (when ? ` until ${when}` : "") +
    `. From then your renewal is ${price(q.yearlyAfter)} a year for ${existing + adding} seats, charged to the card on file.`
  );
}

/** The Checkout Session request for adding seats, exactly as `/api/checkout/add-seats` sends it. */
export function addSeatsSessionParams(args: {
  customerId: string;
  orgId: string;
  licenseId: string;
  existing: number;
  adding: number;
  renewsOn: Date | null;
  siteUrl: string;
}): Stripe.Checkout.SessionCreateParams {
  return {
    mode: "payment",
    customer: args.customerId,
    line_items: addedSeatLines(args.existing, args.adding).map((l) => ({
      price_data: {
        currency: CURRENCY,
        unit_amount: l.tier.amount,
        product_data: {
          name: `${LICENCE.name}, additional seat (${l.tier.label})`,
          description: "Added to your existing licence. Covered by your current maintenance year.",
        },
      },
      quantity: l.seats,
    })),
    custom_text: { submit: { message: addSeatsNotice(args.existing, args.adding, args.renewsOn) } },
    ...SELLER_OF_RECORD,
    metadata: {
      kind: "add_seats",
      org_id: args.orgId,
      license_id: args.licenseId,
      seats_before: String(args.existing),
      seats: String(args.adding),
    },
    success_url: `${args.siteUrl}/checkout/success?session_id={CHECKOUT_SESSION_ID}`,
    cancel_url: `${args.siteUrl}/account`,
  };
}
