/**
 * A paid checkout becomes a licence: an organisation, seats with keys, the first year of
 * maintenance, and the Stripe subscription that renews it.
 *
 * Two callers, on purpose. The webhook is the one that must happen whatever the customer does; the
 * success page is the one the customer is watching, and it cannot wait for the webhook to arrive.
 * Both call `fulfilCheckout`, and the database function it ends in is what guarantees one licence
 * however many times, and in whatever order, they run.
 */

import type Stripe from "stripe";
import { maintenanceEndsAt, maintenanceSubscriptionParams, seatsFrom } from "@/lib/checkout-plan";
import { newLicenseKey } from "@/lib/license-key";
import { maintenancePriceId, stripe } from "@/lib/stripe";
import { supabaseAdmin } from "@/lib/supabase-admin";

export interface Fulfilment {
  /** A first purchase, or seats added to a licence the firm already had. */
  kind: "licence" | "add_seats";
  orgId: string;
  licenseId: string;
  /** Seats bought in THIS checkout. */
  seats: number;
  /** The keys bought in THIS checkout, and only those. */
  keys: string[];
  maintenanceEndsAt: string;
  email: string | null;
}

/** Why a session was not turned into a licence. Not an error: an unpaid session is a normal state. */
export class NotPaid extends Error {}

export async function fulfilCheckout(sessionId: string): Promise<Fulfilment> {
  const session = await stripe().checkout.sessions.retrieve(sessionId, { expand: ["payment_intent"] });

  if (session.status !== "complete" || session.payment_status !== "paid") {
    throw new NotPaid(`checkout ${sessionId} is ${session.status}/${session.payment_status}`);
  }

  if (session.metadata?.kind === "add_seats") return fulfilAddedSeats(session);

  const seats = seatsFrom(session.metadata?.seats);
  if (seats === null) throw new Error(`checkout ${sessionId} has no valid seat count in its metadata`);

  const customerId = typeof session.customer === "string" ? session.customer : session.customer?.id;
  if (!customerId) throw new Error(`checkout ${sessionId} has no customer`);

  const intent = session.payment_intent as Stripe.PaymentIntent | null;
  // The day the money was taken is the day the year starts, whichever caller gets here first.
  const paidAt = new Date((intent?.created ?? session.created) * 1000);
  const endsAt = maintenanceEndsAt(paidAt);

  const company = session.custom_fields.find((f) => f.key === "company")?.text?.value;
  const orgName = company || session.customer_details?.name || session.customer_details?.email || "";

  const db = supabaseAdmin();
  const { data, error } = await db.rpc("fulfil_licence_purchase", {
    p_session_id: session.id,
    p_payment_intent_id: intent?.id ?? null,
    p_customer_id: customerId,
    p_org_name: orgName,
    p_seats: seats,
    p_amount_cents: session.amount_total ?? 0,
    p_currency: session.currency ?? "usd",
    p_keys: Array.from({ length: seats }, () => newLicenseKey()),
    p_maintenance_ends: endsAt.toISOString(),
  });
  if (error) throw new Error(`could not record checkout ${sessionId}: ${error.message}`);
  const row = (data as { org_id: string; license_id: string; created: boolean }[])[0];

  // The email the firm bought with is what signing in to the account matches against. Kept if one
  // is already on file: the first purchase's address stays the firm's address.
  const email = session.customer_details?.email?.toLowerCase() ?? null;
  if (email) {
    const { error: emailError } = await db
      .from("organizations")
      .update({ billing_email: email })
      .eq("id", row.org_id)
      .is("billing_email", null);
    if (emailError) throw new Error(`could not record the billing email for ${row.org_id}: ${emailError.message}`);
  }

  // Tag this purchase's seats with its checkout, so this page keeps showing exactly these keys
  // after more seats are added to the same licence later.
  const { error: tagError } = await db
    .from("license_seats")
    .update({ checkout_session_id: session.id })
    .eq("license_id", row.license_id)
    .is("checkout_session_id", null);
  if (tagError) throw new Error(`could not tag the seats of ${session.id}: ${tagError.message}`);

  await ensureMaintenanceSubscription({
    sessionId: session.id,
    orgId: row.org_id,
    customerId,
    seats,
    endsAt,
    paymentMethod: typeof intent?.payment_method === "string" ? intent.payment_method : intent?.payment_method?.id,
  });

  return {
    kind: "licence",
    orgId: row.org_id,
    licenseId: row.license_id,
    seats,
    keys: await keysBoughtIn(session.id),
    maintenanceEndsAt: endsAt.toISOString(),
    email: session.customer_details?.email ?? null,
  };
}

/**
 * Seats added to a licence the firm already has.
 *
 * The price was fixed when the checkout was made (`seats_before` is in its metadata), so nothing
 * here re-prices. The new seats go on the licence, then the renewal subscription's quantity is set
 * to the firm's total seat count with no proration: the new seats ride on the current maintenance
 * year for free, and the next renewal bills them all.
 */
async function fulfilAddedSeats(session: Stripe.Checkout.Session): Promise<Fulfilment> {
  const seats = seatsFrom(session.metadata?.seats);
  const orgId = session.metadata?.org_id;
  const licenseId = session.metadata?.license_id;
  if (seats === null || !orgId || !licenseId) {
    throw new Error(`add-seats checkout ${session.id} is missing its seat count, organisation or licence`);
  }
  const intent = session.payment_intent as Stripe.PaymentIntent | null;

  const db = supabaseAdmin();
  const { error } = await db.rpc("add_seats_purchase", {
    p_session_id: session.id,
    p_payment_intent_id: intent?.id ?? null,
    p_org_id: orgId,
    p_license_id: licenseId,
    p_seats: seats,
    p_amount_cents: session.amount_total ?? 0,
    p_currency: session.currency ?? "usd",
    p_keys: Array.from({ length: seats }, () => newLicenseKey()),
  });
  if (error) throw new Error(`could not record added seats for ${session.id}: ${error.message}`);

  const total = await activeSeatCount(orgId);
  const renewsOn = await raiseRenewalTo(orgId, total);

  return {
    kind: "add_seats",
    orgId,
    licenseId,
    seats,
    keys: await keysBoughtIn(session.id),
    maintenanceEndsAt: renewsOn ?? "",
    email: session.customer_details?.email ?? null,
  };
}

async function keysBoughtIn(sessionId: string): Promise<string[]> {
  const { data, error } = await supabaseAdmin()
    .from("license_seats")
    .select("license_key")
    .eq("checkout_session_id", sessionId)
    .order("created_at");
  if (error) throw new Error(`could not read the seats bought in ${sessionId}: ${error.message}`);
  return (data ?? []).map((s) => s.license_key as string);
}

/** Every active seat on every active licence of the organisation. */
async function activeSeatCount(orgId: string): Promise<number> {
  const { data, error } = await supabaseAdmin()
    .from("licenses")
    .select("license_seats ( status )")
    .eq("org_id", orgId)
    .eq("status", "active");
  if (error) throw new Error(`could not count the seats of ${orgId}: ${error.message}`);
  return (data ?? []).flatMap((l) => (l.license_seats as { status: string }[]) ?? []).filter((s) => s.status === "active").length;
}

/**
 * Set the firm's renewal to `seats`. Setting an absolute number rather than adding to it is what
 * makes this safe to repeat: a second call finds it already right. Returns when it renews.
 */
async function raiseRenewalTo(orgId: string, seats: number): Promise<string | null> {
  const db = supabaseAdmin();
  const { data: row, error } = await db
    .from("maintenance_subscriptions")
    .select("stripe_subscription_id")
    .eq("org_id", orgId)
    .not("status", "in", "(canceled,incomplete_expired)")
    .limit(1)
    .maybeSingle();
  if (error) throw new Error(`could not find the renewal for ${orgId}: ${error.message}`);
  if (!row?.stripe_subscription_id) return null;

  const subscription = await stripe().subscriptions.retrieve(row.stripe_subscription_id);
  const item = subscription.items.data[0];
  if (item && item.quantity !== seats) {
    await stripe().subscriptionItems.update(item.id, { quantity: seats, proration_behavior: "none" });
  }
  const updated = await stripe().subscriptions.retrieve(row.stripe_subscription_id);
  await recordSubscription(db, orgId, updated);
  const end = updated.items.data[0]?.current_period_end;
  return end ? new Date(end * 1000).toISOString() : null;
}

/**
 * The renewal: a yearly subscription for the seats, starting when the included year ends.
 *
 * Its trial IS the included year — nothing is charged until `trial_end`, then the saved card is.
 *
 * Two guards against a second subscription, because a second one would bill the firm twice:
 * the organisation's live subscription on file, checked first, and Stripe's idempotency key for
 * two callers racing. The key alone is not enough — Stripe forgets it after 24 hours, and Stripe
 * keeps retrying a failed webhook for three days.
 */
async function ensureMaintenanceSubscription(args: {
  sessionId: string;
  orgId: string;
  customerId: string;
  seats: number;
  endsAt: Date;
  paymentMethod: string | undefined;
}) {
  const db = supabaseAdmin();

  const { data: existing, error } = await db
    .from("maintenance_subscriptions")
    .select("stripe_subscription_id")
    .eq("org_id", args.orgId)
    .not("status", "in", "(canceled,incomplete_expired)")
    .limit(1)
    .maybeSingle();
  if (error) throw new Error(`could not check the subscription for ${args.orgId}: ${error.message}`);
  if (existing) return;

  const subscription = await stripe().subscriptions.create(
    maintenanceSubscriptionParams({ ...args, priceId: await maintenancePriceId() }),
    { idempotencyKey: `maintenance-${args.sessionId}` },
  );

  await recordSubscription(db, args.orgId, subscription);
}

/** Mirror a Stripe subscription onto its row. Written only from Stripe's own object. */
export async function recordSubscription(
  db: ReturnType<typeof supabaseAdmin>,
  orgId: string,
  subscription: Stripe.Subscription,
) {
  const item = subscription.items.data[0];
  const { error } = await db.from("maintenance_subscriptions").upsert(
    {
      org_id: orgId,
      stripe_subscription_id: subscription.id,
      status: subscription.status,
      quantity: item?.quantity ?? 1,
      current_period_start: item ? new Date(item.current_period_start * 1000).toISOString() : null,
      current_period_end: item ? new Date(item.current_period_end * 1000).toISOString() : null,
      cancel_at_period_end: subscription.cancel_at_period_end,
    },
    { onConflict: "stripe_subscription_id" },
  );
  if (error) throw new Error(`could not record subscription ${subscription.id}: ${error.message}`);
}
