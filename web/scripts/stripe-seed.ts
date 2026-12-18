/**
 * Makes Stripe's maintenance price match `src/config/pricing.ts`.
 *
 *   STRIPE_SECRET_KEY=sk_test_... npm run stripe:seed
 *
 * The licence itself needs nothing in Stripe: the checkout sends its price with each order, built
 * by `quote()`. What Stripe has to hold is the RENEWAL, because a subscription renews on a saved
 * price — so this creates a yearly, per-seat, graduated price from `SEAT_TIERS`, the same bands
 * the one-time price uses.
 *
 * Safe to run again. If the active price already matches the config, it changes nothing. If the
 * figures have changed, it makes a new price and moves the lookup key onto it (Stripe prices cannot
 * be edited); subscriptions already sold keep the price they were sold at.
 *
 * Run it once with a test key, then once with the live key.
 */
import Stripe from "stripe";
import { CURRENCY, MAINTENANCE, SEAT_TIERS } from "../src/config/pricing.ts";

const LOOKUP_KEY = "cs4d_maintenance_yearly"; // the same key src/lib/stripe.ts looks up
const PRODUCT_ID = "cs4d_maintenance";

const key = process.env.STRIPE_SECRET_KEY;
if (!key) {
  console.error("Set STRIPE_SECRET_KEY first (a test key, sk_test_..., to begin with).");
  process.exit(1);
}
const stripe = new Stripe(key);
const mode = key.startsWith("sk_live_") ? "LIVE" : "test";

const tiers = SEAT_TIERS.map((t) => ({
  up_to: Number.isFinite(t.upTo) ? (t.upTo as number) : ("inf" as const),
  unit_amount: t.maintenance,
}));

async function product() {
  try {
    return await stripe.products.retrieve(PRODUCT_ID);
  } catch {
    return stripe.products.create({ id: PRODUCT_ID, name: MAINTENANCE.name, description: MAINTENANCE.description });
  }
}

function sameTiers(price: Stripe.Price) {
  const have = (price.tiers ?? []).map((t) => `${t.up_to ?? "inf"}:${t.unit_amount}`).join(",");
  const want = tiers.map((t) => `${t.up_to}:${t.unit_amount}`).join(",");
  return have === want;
}

const p = await product();
const existing = (await stripe.prices.list({ lookup_keys: [LOOKUP_KEY], active: true, expand: ["data.tiers"] })).data[0];

if (existing && sameTiers(existing) && existing.currency === CURRENCY) {
  console.log(`[${mode}] ${LOOKUP_KEY} is already ${existing.id} and matches pricing.ts. Nothing to do.`);
} else {
  const created = await stripe.prices.create({
    product: p.id,
    currency: CURRENCY,
    recurring: { interval: "year" },
    billing_scheme: "tiered",
    tiers_mode: "graduated",
    tiers,
    lookup_key: LOOKUP_KEY,
    transfer_lookup_key: true,
    nickname: "Annual maintenance, per seat, graduated",
  });
  if (existing) await stripe.prices.update(existing.id, { active: false });
  console.log(`[${mode}] ${LOOKUP_KEY} is now ${created.id}${existing ? ` (was ${existing.id}, now archived)` : ""}.`);
}
