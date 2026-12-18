import Stripe from "stripe";

/**
 * The Stripe client, made on first use rather than at import.
 *
 * Built at import, a missing key would fail the whole site's build — including every page that
 * has nothing to do with money. Made here, it fails only the request that needed Stripe, with an
 * error that names the variable.
 */
let client: Stripe | null = null;

export function stripe(): Stripe {
  if (client) return client;
  const key = process.env.STRIPE_SECRET_KEY;
  if (!key) throw new Error("STRIPE_SECRET_KEY is not set");
  client = new Stripe(key);
  return client;
}

/**
 * How the maintenance price is found: by this lookup key, not by an id in an environment variable.
 *
 * Stripe prices cannot be edited, so changing maintenance makes a new price. `npm run stripe:seed`
 * moves this key onto it, and from then on new subscriptions use the new price without anybody
 * pasting an id into Vercel. Existing subscriptions keep the price they were sold at.
 */
export const MAINTENANCE_LOOKUP_KEY = "cs4d_maintenance_yearly";

export async function maintenancePriceId(): Promise<string> {
  const prices = await stripe().prices.list({ lookup_keys: [MAINTENANCE_LOOKUP_KEY], active: true, limit: 1 });
  const id = prices.data[0]?.id;
  if (!id) throw new Error(`no active Stripe price has lookup key ${MAINTENANCE_LOOKUP_KEY}; run npm run stripe:seed`);
  return id;
}
