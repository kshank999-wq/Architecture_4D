import { CHECKOUT_OPEN, EMAIL, SITE } from "@/config/site";
import { addSeatsSessionParams, seatsFrom } from "@/lib/checkout-plan";
import { stripe } from "@/lib/stripe";
import { supabaseAdmin } from "@/lib/supabase-admin";
import { supabaseServer } from "@/lib/supabase-server";

/**
 * The account page's "Add seats" posts here: `org_id` and `seats`. Answers with a redirect to
 * Stripe's checkout, charged to the firm's existing Stripe customer and priced from its current
 * seat count.
 *
 * Who may: a signed-in owner or admin of that organisation, checked as THAT user (is_org_admin reads
 * auth.uid()), so a forged org_id from anyone else is refused. The counts and the Stripe customer
 * are then read with the admin client, because they decide the price and must not depend on what
 * the user's own view happens to include.
 */
export async function POST(request: Request) {
  if (!CHECKOUT_OPEN) return redirect(`${SITE.url}/account`);

  const form = await request.formData();
  const orgId = String(form.get("org_id") ?? "");
  const adding = seatsFrom(form.get("seats"));
  if (adding === null) {
    return redirect(`mailto:${EMAIL.sales}?subject=${encodeURIComponent("Architecture 4D: adding seats")}`);
  }

  const asUser = await supabaseServer();
  const {
    data: { user },
  } = await asUser.auth.getUser();
  if (!user) return redirect(`${SITE.url}/account`);

  const { data: isAdmin, error: roleError } = await asUser.rpc("is_org_admin", { p_org_id: orgId });
  if (roleError || isAdmin !== true) return new Response("Only an owner or admin of this firm can add seats.", { status: 403 });

  const db = supabaseAdmin();
  const { data: org, error: orgError } = await db
    .from("organizations")
    .select("id, stripe_customer_id, licenses ( id, status, purchased_at, license_seats ( status ) ), maintenance_subscriptions ( status, current_period_end ), maintenance_periods ( ends_at )")
    .eq("id", orgId)
    .maybeSingle();
  if (orgError || !org) return new Response("That firm was not found.", { status: 404 });
  if (!org.stripe_customer_id) return new Response("This firm has no Stripe customer on file; email support.", { status: 409 });

  const active = (org.licenses ?? []).filter((l) => l.status === "active");
  if (active.length === 0) return new Response("This firm has no active licence to add seats to.", { status: 409 });
  // New seats go on the newest active licence; the price counts every active seat the firm has.
  const licence = [...active].sort((a, b) => b.purchased_at.localeCompare(a.purchased_at))[0];
  const existing = active.flatMap((l) => l.license_seats ?? []).filter((s) => s.status === "active").length;
  if (existing < 1) return new Response("This firm has no active seats to add to.", { status: 409 });

  const live = (org.maintenance_subscriptions ?? []).find((s) => !["canceled", "incomplete_expired"].includes(s.status));
  const coveredUntil = (org.maintenance_periods ?? []).map((p) => p.ends_at).sort().at(-1) ?? null;
  const renewsOn = live?.current_period_end ?? coveredUntil;

  const session = await stripe().checkout.sessions.create(
    addSeatsSessionParams({
      customerId: org.stripe_customer_id,
      orgId: org.id,
      licenseId: licence.id,
      existing,
      adding,
      renewsOn: renewsOn ? new Date(renewsOn) : null,
      siteUrl: SITE.url,
    }),
  );
  if (!session.url) throw new Error("Stripe returned a checkout session with no URL");
  return redirect(session.url);
}

function redirect(location: string) {
  return new Response(null, { status: 303, headers: { Location: location } });
}
