import type { Metadata } from "next";
import { connection } from "next/server";
import { Suspense } from "react";
import { ButtonLink, Container, PageHeading } from "@/components/ui";
import { EMAIL } from "@/config/site";
import { fulfilCheckout, NotPaid, type Fulfilment } from "@/lib/fulfil";

export const metadata: Metadata = {
  title: "Thank you",
  // A page holding licence keys has no business in a search index.
  robots: { index: false, follow: false },
};

export default function SuccessPage({ searchParams }: PageProps<"/checkout/success">) {
  return (
    <>
      <PageHeading eyebrow="Order complete" title="Thank you for buying Architecture 4D" />
      <Container className="py-14">
        <Suspense fallback={<p className="text-muted">Setting up your licence…</p>}>
          <Keys searchParams={searchParams} />
        </Suspense>
      </Container>
    </>
  );
}

async function Keys({ searchParams }: { searchParams: PageProps<"/checkout/success">["searchParams"] }) {
  // Request time only: fulfilling the order calls Stripe and Supabase and reads the clock, none of
  // which Next.js allows in a prefetch prerender (it aborted the first attempt on every visit).
  await connection();
  const raw = (await searchParams).session_id;
  const sessionId = typeof raw === "string" && raw.startsWith("cs_") ? raw : null;
  if (!sessionId) return <Problem>This page needs the link Stripe sent you here with.</Problem>;

  let result: Fulfilment;
  try {
    // The same fulfilment the webhook runs. Whichever gets there first makes the licence; the
    // other gets it back.
    result = await fulfilCheckout(sessionId);
  } catch (e) {
    if (e instanceof NotPaid) {
      return <Problem>We have not received payment for this order yet. If you paid by bank transfer, your keys will follow once it clears.</Problem>;
    }
    console.error(`success page could not fulfil ${sessionId}`, e);
    return <Problem>Your payment went through, but we could not show your keys just now. Refresh this page in a minute.</Problem>;
  }

  const renews = result.maintenanceEndsAt
    ? new Date(result.maintenanceEndsAt).toLocaleDateString("en-US", {
        year: "numeric",
        month: "long",
        day: "numeric",
        timeZone: "UTC",
      })
    : null;
  const added = result.kind === "add_seats";
  const keysAre = result.seats === 1 ? "key is" : `${result.seats} keys are`;

  return (
    <div className="max-w-3xl">
      <p className="text-lg leading-8">
        {added ? `Your new ${keysAre} below, added to your licence.` : `Your licence ${keysAre} below.`} Keep them
        somewhere safe: each one activates one seat, on up to two computers.
      </p>
      <ol className="mt-8 space-y-3">
        {result.keys.map((key, i) => (
          <li key={key} className="flex items-center gap-4 rounded-lg border border-line bg-surface px-4 py-3">
            <span className="w-14 shrink-0 text-sm text-muted">{added ? "New" : `Seat ${i + 1}`}</span>
            <code className="break-all font-mono text-base tracking-wide select-all sm:text-lg">{key}</code>
          </li>
        ))}
      </ol>
      <div className="mt-8 space-y-3 leading-7 text-muted">
        {added ? (
          <p>
            The new seats are covered by your current maintenance at no extra charge
            {renews ? (
              <>
                {" "}until <strong className="text-foreground">{renews}</strong>
              </>
            ) : null}
            , and your renewal now includes them. All your keys are in{" "}
            <a className="text-accent underline" href="/account">
              your account
            </a>
            .
          </p>
        ) : (
          <p>
            Maintenance is included until <strong className="text-foreground">{renews}</strong>, then renews yearly on
            the same card. Your licence keeps working whether or not you renew. Sign in to{" "}
            <a className="text-accent underline" href="/account">
              your account
            </a>{" "}
            with this order&apos;s email address to see your keys again or add seats.
          </p>
        )}
        <p>
          Your installer is not online yet. Email{" "}
          <a className="text-accent underline" href={`mailto:${EMAIL.support}`}>
            {EMAIL.support}
          </a>{" "}
          and we will send it, or with any question about your order.
        </p>
      </div>
      <div className="mt-10">
        <ButtonLink href="/" variant="secondary">
          Back to the home page
        </ButtonLink>
      </div>
    </div>
  );
}

function Problem({ children }: { children: React.ReactNode }) {
  return (
    <div className="max-w-2xl rounded-lg border border-line bg-surface p-6 leading-7">
      <p>{children}</p>
      <p className="mt-3 text-muted">
        Need help? Email{" "}
        <a className="text-accent underline" href={`mailto:${EMAIL.support}`}>
          {EMAIL.support}
        </a>
        .
      </p>
    </div>
  );
}
