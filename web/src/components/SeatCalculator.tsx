"use client";

import { useState } from "react";
import { price, quote } from "@/config/pricing";
import { MAX_ONLINE_SEATS as MAX_SEATS } from "@/lib/checkout-plan";

/**
 * Seats in, price out. The arithmetic is `quote()` itself — the same function the checkout will
 * charge from — so the figure here cannot drift from the figure on the invoice.
 */
export function SeatCalculator({ checkoutOpen = false }: { checkoutOpen?: boolean }) {
  const [seats, setSeats] = useState(1);
  const q = quote(seats);

  const set = (n: number) => setSeats(Math.min(MAX_SEATS, Math.max(1, Math.round(n) || 1)));

  return (
    <div className="rounded-xl border border-line bg-surface p-6 sm:p-8">
      <label htmlFor="seats" className="font-semibold">
        How many seats?
      </label>
      <div className="mt-3 flex items-center gap-3">
        <button
          type="button"
          onClick={() => set(seats - 1)}
          className="h-11 w-11 rounded-md border border-line text-xl hover:border-muted"
          aria-label="One seat fewer"
        >
          −
        </button>
        <input
          id="seats"
          type="number"
          inputMode="numeric"
          min={1}
          max={MAX_SEATS}
          value={seats}
          onChange={(e) => set(Number(e.target.value))}
          className="h-11 w-24 rounded-md border border-line bg-background px-3 text-center text-lg tabular-nums"
        />
        <button
          type="button"
          onClick={() => set(seats + 1)}
          className="h-11 w-11 rounded-md border border-line text-xl hover:border-muted"
          aria-label="One seat more"
        >
          +
        </button>
      </div>

      <table className="mt-6 w-full text-sm">
        <thead className="text-left text-muted">
          <tr>
            <th className="pb-2 font-normal">Seats</th>
            <th className="pb-2 text-right font-normal">Once</th>
            <th className="pb-2 text-right font-normal">Per year</th>
          </tr>
        </thead>
        <tbody className="tabular-nums">
          {q.lines.map((l) => (
            <tr key={l.tier.label} className="border-t border-line">
              <td className="py-2">
                {l.seats} × {l.tier.label}
              </td>
              <td className="py-2 text-right">{price(l.once)}</td>
              <td className="py-2 text-right">{price(l.yearly)}</td>
            </tr>
          ))}
        </tbody>
        <tfoot className="tabular-nums">
          <tr className="border-t-2 border-foreground font-semibold">
            <td className="pt-3">Total</td>
            <td className="pt-3 text-right" aria-live="polite">
              {price(q.once)}
            </td>
            <td className="pt-3 text-right">{price(q.yearly)}</td>
          </tr>
        </tfoot>
      </table>
      <p className="mt-4 text-sm leading-6 text-muted">
        The first year of maintenance is included in the one-time price. The yearly figure is what renewal
        costs from the second year on. Prices in US dollars, before any sales tax.
      </p>
      {checkoutOpen && (
        <form action="/api/checkout" method="post" className="mt-6">
          <input type="hidden" name="seats" value={seats} />
          <button
            type="submit"
            className="inline-flex h-11 w-full items-center justify-center rounded-md bg-accent px-5 text-sm font-semibold text-accent-ink transition hover:opacity-90 sm:w-auto"
          >
            Buy {seats} seat{seats === 1 ? "" : "s"} — {price(q.once)}
          </button>
          <p className="mt-3 text-xs leading-5 text-muted">
            Secure payment by Stripe. Maintenance renews automatically after the first year at {price(q.yearly)} a
            year; cancel any time and the licence keeps working.
          </p>
        </form>
      )}
    </div>
  );
}
