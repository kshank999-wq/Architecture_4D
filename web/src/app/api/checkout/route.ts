import { CHECKOUT_OPEN, EMAIL, SITE } from "@/config/site";
import { checkoutSessionParams, seatsFrom } from "@/lib/checkout-plan";
import { stripe } from "@/lib/stripe";

/**
 * The pricing page's Buy button posts here with a seat count; this answers with a redirect to
 * Stripe's hosted checkout.
 * The request itself is `checkoutSessionParams`, kept beside the tests that check it.
 */
export async function POST(request: Request) {
  if (!CHECKOUT_OPEN) return redirect(`${SITE.url}/pricing`);

  const form = await request.formData();
  const seats = seatsFrom(form.get("seats"));
  if (seats === null) {
    return redirect(`mailto:${EMAIL.sales}?subject=${encodeURIComponent("Architecture 4D: a large order")}`);
  }

  const session = await stripe().checkout.sessions.create(checkoutSessionParams(seats, SITE.url, new Date()));

  if (!session.url) throw new Error("Stripe returned a checkout session with no URL");
  return redirect(session.url);
}

/** 303, so the browser follows a POST with a GET. */
function redirect(location: string) {
  return new Response(null, { status: 303, headers: { Location: location } });
}
