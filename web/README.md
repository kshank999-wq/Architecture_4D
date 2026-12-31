# architecture-4d.com

The product site and licence portal for **Architecture 4D**, the Windows building design and BIM
program that links to Civil Survey 4D. The desktop program lives in this repository's `src/`; this
folder sells it, licenses it and hands out the installer. It started as a copy of the Civil Survey
4D site (kshank999-wq/civil-survey-4d-web) and keeps its pricing model, schema and licence rules.

- **Next.js 16** (App Router, TypeScript, Tailwind 4) on **Vercel**
- **Supabase** for auth, the database and the installer storage
- **Stripe** for payment
- **Resend** for email

## The pricing model, because the schema follows from it

A **perpetual licence** paid once, **yearly maintenance per seat**, and **seats that get cheaper
in bands**:

| | once | every year |
|---|---:|---:|
| the first seat | $4,995 | $495 |
| seats 2 to 10 | $995 each | $395 each |
| seat 11 onward | $495 each | $295 each |

The bands are **graduated**, not a cliff. A firm with twelve seats pays the first-seat rate once,
the middle rate nine times and the top rate twice — crossing ten does not reprice the seats
already bought. Twelve seats is therefore $14,940 once and $4,640 a year, and nobody opens an
invoice to find that hiring one more person made the other eleven more expensive.

Each clause has a consequence worth stating plainly:

**Perpetual** means the licence never expires and nothing may revoke it when a payment lapses.
What lapses is the right to *new* releases.

**Maintenance is therefore a covered window, not an access flag.** The question a download asks is
not *is this customer paid up today* but *was this customer paid up on the day this release came
out*. A firm that bought in 2026, let maintenance go through 2027 and came back in 2028 keeps
every version shipped in 2026 and 2028, for ever, and never gets the 2027 ones.

**Additional seats** means an organisation, not a user. A sole trader is an organisation of one; a
survey firm needs somebody who can reassign a seat when staff change.

Each of those rules is written **once**. The bands live in `src/config/pricing.ts` and only
`quote()` does the arithmetic, so the figure on the pricing page and the figure on the invoice are
the same computation rather than two that agree today. The entitlement rule lives in SQL as
`release_is_covered`, and `src/lib/entitlement.ts` asks the database rather than re-implementing
it — because a rule computed in two places eventually disagrees with itself, and when it does the
customer sees a file they can download on one page and cannot on another, with no way to tell
which page is lying.

## Layout

```
src/config/pricing.ts     every figure, in one file. Edit here, re-run stripe:seed.
src/lib/entitlement.ts    who may download what — asks the database, decides nothing
src/lib/license-key.ts    the key format, and how a typo fails without a network
scripts/                  checks that run outside the app
supabase/migrations/      the schema, and the one rule
```

## Checks

```bash
npm test
```

Node runs the TypeScript directly, so there is no build step and no test framework to configure.

`license-key.test.ts` is exhaustive where exhaustive is possible: every wrong character at every
position of five thousand keys (2.8 million mistyped keys, none may pass) and every adjacent swap
including the one against the check character itself.

It is worth saying what that test caught, because it caught the code and then it caught itself.
The first alphabet had **thirty** characters, and thirty is composite: being wrong by fifteen at
an even weight shifts the sum by a multiple of thirty and the key still validates. Measured, that
was **289,930 of 2.8 million wrong characters passing silently** — one in ten. The first test
missed it by trying one wrong character per position instead of all twenty-eight, so the test and
the code were wrong in the same direction. Twenty-nine is prime, and that is load-bearing.

Then the fixed test turned out to be flaky — the uniformity check failed about one run in five on
correct code, because its threshold sat barely one standard deviation above the ordinary spread.
A check that cries wolf one time in five is worse than no check. What makes rejection sampling
uniform is not a measurement but a fact about 232 and 29, so that is asserted outright, with a
chi-squared backstop at p = 1e-6.

## Status

Deployed and connected to a database. The public pages are written: home, features, pricing with a seat calculator
running `quote()`, download and contact. Buying is by email until checkout opens
(`CHECKOUT_OPEN` in `src/config/site.ts`).

| | |
|---|---|
| Next.js app, pricing, licence keys, checkout, activation, account | copied from the Civil Survey 4D site, rebranded; checks pass |
| Code | `web/` in kshank999-wq/Architecture_4D |
| Supabase project | `architecture-4d` (`qsqjrjvreldpotjuagnk`), us-east-1; migrations 0001–0008 applied 18 Dec 2026 |
| Vercel project | `architecture-4d-web`, root directory `web` |
| `architecture-4d.com` | registered through Vercel, which serves its DNS |
| Stripe | waiting for an Architecture 4D sandbox to be created and connected |
| Email (`sales@`, `support@architecture-4d.com`) | not set up |
| Desktop licence checks | not in the Architecture 4D program yet; the activation API is ready for it |

### Selling online

The code is in place; these turn it on. Do them with Stripe's **test** keys first, buy with the
card `4242 4242 4242 4242`, and only then repeat them with the live keys.

1. ~~Apply the migration~~ `supabase/migrations/0004_fulfil_licence_purchase.sql`. Applied
   18 Dec 2026 to the `architecture-4d` project with the others.
2. **Create the renewal price:** `STRIPE_SECRET_KEY=sk_test_... npm run stripe:seed`. The licence
   needs nothing in Stripe; its price is sent with each order from `quote()`.
3. **Add a webhook endpoint** in Stripe at `https://architecture-4d.com/api/stripe/webhook`, for the
   events `checkout.session.completed`, `checkout.session.async_payment_succeeded`,
   `invoice.paid`, `customer.subscription.updated` and `customer.subscription.deleted`.
4. **Set in Vercel** (Production), the first three as *Sensitive*: `STRIPE_SECRET_KEY`,
   `STRIPE_WEBHOOK_SECRET` (from step 3), `SUPABASE_SERVICE_ROLE_KEY`, and then
   `NEXT_PUBLIC_CHECKOUT_OPEN=true`, which puts the Buy button on the pricing page. Redeploy.

How it fits together: the Buy button posts the seat count to `/api/checkout`, which sends the
customer to Stripe's hosted checkout with one line per seat band and saves the card. When the
payment lands, the webhook **and** the success page both call `fulfilCheckout`; the database
function serialises them on the checkout session, so whichever is first makes the organisation,
the licence, one key per seat and the first year's covered period, and the other gets the same
licence back. It then opens a yearly maintenance subscription whose trial is the included year,
so the saved card is first charged a year later. Each paid renewal appends a covered period.

Not done yet, and worth knowing before launch:

- **Keys are shown on the success page only.** Emailing them waits on Fastmail.
- **A returning customer buying more seats** gets a second licence priced from the first seat.
  Adding seats to an existing licence needs its own flow.
- **No sales tax.** Stripe Tax can be switched on once registrations are known.
- **Refunds and cancellations** are not mirrored onto the licence; revoke by hand for now.

### What the database linter said, and what was done about it

Worth recording, because "the linter is clean" means nothing if the noise was silenced rather
than triaged. Three findings on the first migration:

- **`stripe_events` has RLS on and no policy.** Intentional. No policy means no row is visible to
  anything but the service role, and a webhook ledger is nobody else's business. Still reported,
  still correct.
- **`touch_updated_at` had no `search_path`.** A genuine oversight — every other function had
  one. Fixed in `0002`.
- **Four `SECURITY DEFINER` functions were callable by anonymous strangers.** The real one.
  `release_is_covered` takes the organisation id as an *argument*, and Supabase publishes every
  function in `public` at `/rest/v1/rpc/`, so anyone with an org id could ask whether that firm
  still paid for maintenance. Closed twice over: the function now refuses to answer about an
  organisation the caller does not belong to, and `anon` no longer has `EXECUTE` on it at all.

`0002` tried to revoke those privileges from `PUBLIC` and **did nothing**, which `0003` explains:
Supabase's default privileges grant `EXECUTE` directly to `anon`, so revoking `PUBLIC` takes away
a grant that was never the one carrying the privilege. It looked like it had worked. Reading the
privileges back with `has_function_privilege` is what caught it — a privilege change that is not
read back is a privilege change that might not have happened.

The three `SECURITY DEFINER` warnings that remain are for signed-in callers of `my_org_ids`,
`is_org_admin` and `release_is_covered`. Those are intentional: each one answers only about the
caller, and the first two are what the row level security policies themselves run on.

### Needs a human

1. **Copy the Supabase service-role key** into Vercel as `SUPABASE_SERVICE_ROLE_KEY` (Supabase →
   Settings → API → `service_role`). It bypasses row level security, so it is never handed to a tool.
2. **Create an Architecture 4D sandbox in Stripe** and connect it, then follow *Selling online*.
3. **Generate the licence signing key** (`npm run licence:keygen`) and put the private half in
   Vercel as `LICENCE_SIGNING_KEY`; the public half goes into the desktop program.
4. **Upgrade the Vercel account past Hobby before launch:** a site that sells licences is commercial.
5. **Set up mail** for `sales@` and `support@architecture-4d.com`.
