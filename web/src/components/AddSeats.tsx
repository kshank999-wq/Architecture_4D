"use client";

import { useState } from "react";
import { price } from "@/config/pricing";
import { addSeatsQuote, MAX_ONLINE_SEATS } from "@/lib/checkout-plan";

/**
 * How many seats to add, and what that costs. The figures are `addSeatsQuote`, the same function
 * the checkout charges from, continuing from the firm's current seat count.
 */
export function AddSeats({ orgId, existing, renewsOn }: { orgId: string; existing: number; renewsOn: string | null }) {
  const [adding, setAdding] = useState(1);
  const max = MAX_ONLINE_SEATS;
  const set = (n: number) => setAdding(Math.min(max, Math.max(1, Math.round(n) || 1)));
  const q = addSeatsQuote(existing, adding);
  const when = renewsOn
    ? new Date(renewsOn).toLocaleDateString("en-US", { year: "numeric", month: "long", day: "numeric", timeZone: "UTC" })
    : null;

  return (
    <form action="/api/checkout/add-seats" method="post" className="rounded-lg border border-line bg-background p-5">
      <input type="hidden" name="org_id" value={orgId} />
      <input type="hidden" name="seats" value={adding} />
      <h3 className="font-semibold">Add seats</h3>
      <div className="mt-3 flex items-center gap-3">
        <button type="button" onClick={() => set(adding - 1)} className="h-10 w-10 rounded-md border border-line text-lg" aria-label="One seat fewer">
          −
        </button>
        <input
          aria-label="Seats to add"
          type="number"
          inputMode="numeric"
          min={1}
          max={max}
          value={adding}
          onChange={(e) => set(Number(e.target.value))}
          className="h-10 w-20 rounded-md border border-line bg-surface px-2 text-center tabular-nums"
        />
        <button type="button" onClick={() => set(adding + 1)} className="h-10 w-10 rounded-md border border-line text-lg" aria-label="One seat more">
          +
        </button>
      </div>
      <ul className="mt-4 space-y-1 text-sm tabular-nums text-muted">
        {q.lines.map((l) => (
          <li key={l.tier.label}>
            {l.seats} × {l.tier.label}: {price(l.seats * l.tier.amount)}
          </li>
        ))}
      </ul>
      <p className="mt-3 text-sm leading-6 text-muted">
        Covered by your current maintenance{when ? ` until ${when}` : ""} at no extra charge. Then your renewal becomes{" "}
        <strong className="text-foreground">{price(q.yearlyAfter)}</strong> a year for {existing + adding} seats (now{" "}
        {price(q.yearlyBefore)}).
      </p>
      <button
        type="submit"
        className="mt-4 inline-flex h-11 w-full items-center justify-center rounded-md bg-accent px-5 text-sm font-semibold text-accent-ink transition hover:opacity-90 sm:w-auto"
      >
        Add {adding} seat{adding === 1 ? "" : "s"} — {price(q.once)}
      </button>
    </form>
  );
}
