import type Stripe from "stripe";
import { fulfilCheckout, NotPaid, recordSubscription } from "@/lib/fulfil";
import { stripe } from "@/lib/stripe";
import { supabaseAdmin } from "@/lib/supabase-admin";

/**
 * Stripe's word on what was paid. The only writer of money-shaped rows besides the success page,
 * which calls the same idempotent fulfilment.
 *
 * An event is recorded in `stripe_events` only AFTER it has been handled. Recording it first would
 * make a handler that failed half way look done, and Stripe's retry would be turned away. Handlers
 * are written to be safe to run twice instead, so a retry just finishes the job.
 */
export async function POST(request: Request) {
  const secret = process.env.STRIPE_WEBHOOK_SECRET;
  if (!secret) return new Response("STRIPE_WEBHOOK_SECRET is not set", { status: 500 });

  const signature = request.headers.get("stripe-signature");
  if (!signature) return new Response("missing signature", { status: 400 });

  let event: Stripe.Event;
  try {
    // The RAW body: the signature is over the exact bytes Stripe sent, so it must not be parsed first.
    event = stripe().webhooks.constructEvent(await request.text(), signature, secret);
  } catch (e) {
    return new Response(`bad signature: ${(e as Error).message}`, { status: 400 });
  }

  const db = supabaseAdmin();
  const { data: seen, error: seenError } = await db.from("stripe_events").select("id").eq("id", event.id).maybeSingle();
  if (seenError) {
    console.error(`webhook ${event.id}: could not read stripe_events`, seenError);
    return new Response("database unavailable", { status: 500 });
  }
  if (seen) return Response.json({ received: true, duplicate: true });

  try {
    await handle(event);
  } catch (e) {
    if (e instanceof NotPaid) return Response.json({ received: true, skipped: e.message });
    console.error(`webhook ${event.type} ${event.id} failed`, e);
    // A 500 makes Stripe retry, with backoff, for up to three days.
    return new Response("handler failed", { status: 500 });
  }

  const { error: recordError } = await db
    .from("stripe_events")
    .upsert({ id: event.id, type: event.type }, { onConflict: "id", ignoreDuplicates: true });
  // The work is done and safe to repeat, so a failure to note it is logged rather than retried.
  if (recordError) console.error(`webhook ${event.id}: handled but not recorded`, recordError);
  return Response.json({ received: true });
}

async function handle(event: Stripe.Event) {
  switch (event.type) {
    case "checkout.session.completed":
    case "checkout.session.async_payment_succeeded":
      await fulfilCheckout(event.data.object.id);
      return;

    case "invoice.paid":
      await recordRenewal(event.data.object);
      return;

    case "customer.subscription.updated":
    case "customer.subscription.deleted":
      await mirrorSubscription(event.data.object);
      return;
  }
}

/**
 * A paid renewal adds a covered period. Periods are appended and never edited, because the
 * entitlement rule reads the whole history: a lapse later must not take this year away.
 */
async function recordRenewal(invoice: Stripe.Invoice) {
  if (invoice.amount_paid <= 0) return; // the $0 invoice that opens the included year's trial
  const subscriptionRef = invoice.parent?.subscription_details?.subscription;
  const subscriptionId = typeof subscriptionRef === "string" ? subscriptionRef : subscriptionRef?.id;
  if (!subscriptionId) return;

  const db = supabaseAdmin();
  const { data: sub, error } = await db
    .from("maintenance_subscriptions")
    .select("org_id")
    .eq("stripe_subscription_id", subscriptionId)
    .maybeSingle();
  if (error) throw new Error(`could not look up subscription ${subscriptionId}: ${error.message}`);
  if (!sub) throw new Error(`invoice ${invoice.id} is for subscription ${subscriptionId}, which is not on file yet`);

  const line = invoice.lines.data.find((l) => (l.quantity ?? 0) > 0) ?? invoice.lines.data[0];
  if (!line) return;

  const { error: periodError } = await db.from("maintenance_periods").upsert(
    {
      org_id: sub.org_id,
      starts_at: new Date(line.period.start * 1000).toISOString(),
      ends_at: new Date(line.period.end * 1000).toISOString(),
      seats: line.quantity ?? 1,
      stripe_invoice_id: invoice.id,
    },
    { onConflict: "stripe_invoice_id", ignoreDuplicates: true },
  );
  if (periodError) throw new Error(`could not record period for ${invoice.id}: ${periodError.message}`);

  const { data: existing } = await db.from("orders").select("id").eq("stripe_invoice_id", invoice.id).maybeSingle();
  if (!existing) {
    const { error: orderError } = await db.from("orders").insert({
      org_id: sub.org_id,
      stripe_invoice_id: invoice.id,
      kind: "maintenance",
      quantity: line.quantity ?? 1,
      amount_cents: invoice.amount_paid,
      currency: invoice.currency,
      status: "paid",
    });
    if (orderError) throw new Error(`could not record order for ${invoice.id}: ${orderError.message}`);
  }
}

async function mirrorSubscription(subscription: Stripe.Subscription) {
  const orgId = subscription.metadata?.org_id;
  if (!orgId) return; // not one of ours
  await recordSubscription(supabaseAdmin(), orgId, subscription);
}
