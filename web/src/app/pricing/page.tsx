import type { Metadata } from "next";
import { SeatCalculator } from "@/components/SeatCalculator";
import { ButtonLink, Container, PageHeading } from "@/components/ui";
import { ACTIVATIONS_PER_SEAT, MAINTENANCE_GRACE_DAYS, price, SEAT_TIERS } from "@/config/pricing";
import { CHECKOUT_OPEN, EMAIL } from "@/config/site";

export const metadata: Metadata = {
  title: "Pricing",
  description: "A perpetual licence, optional yearly maintenance, and seats that cost less the more you buy.",
};

const FAQ = [
  {
    q: "What happens if I stop paying maintenance?",
    a: "Nothing stops working. You keep every version released while your maintenance was active, for good. You just stop receiving new versions until you renew.",
  },
  {
    q: "What if I renew after a gap?",
    a: "You get every release from the day you renew. Versions released during the gap are not included.",
  },
  {
    q: "Is the first year of maintenance included?",
    a: "Yes. The one-time price includes twelve months of maintenance on every seat.",
  },
  {
    q: "How many computers can one seat use?",
    a: `One seat can be active on ${ACTIVATIONS_PER_SEAT} computers at once, such as an office desktop and a laptop for the field.`,
  },
  {
    q: "Do seats belong to a person?",
    a: "Seats belong to your firm. An administrator can move a seat from one person to another when staff change.",
  },
  {
    q: "What if a renewal payment fails?",
    a: `There is a ${MAINTENANCE_GRACE_DAYS}-day grace period, so an expired card does not cut you off from the release that came out that week.`,
  },
];

export default function PricingPage() {
  return (
    <>
      <PageHeading eyebrow="Pricing" title="Pay once. Renew only if you want new versions.">
        A perpetual licence with the first year of maintenance included. Additional seats are cheaper, and
        the discount applies only to the seats in each band, so adding a seat never raises what you pay
        for the ones you already have.
      </PageHeading>

      <Container className="grid gap-10 py-14 lg:grid-cols-[1fr_1.1fr]">
        <div>
          <h2 className="text-xl font-semibold">Seat prices</h2>
          <div className="mt-4 overflow-hidden rounded-lg border border-line bg-surface">
            <table className="w-full text-sm">
              <thead className="bg-background text-left text-muted">
                <tr>
                  <th className="px-4 py-3 font-normal"> </th>
                  <th className="px-4 py-3 text-right font-normal">Once</th>
                  <th className="px-4 py-3 text-right font-normal">Per year</th>
                </tr>
              </thead>
              <tbody className="tabular-nums">
                {SEAT_TIERS.map((t) => (
                  <tr key={t.label} className="border-t border-line">
                    <td className="px-4 py-3 first-letter:uppercase">{t.label}</td>
                    <td className="px-4 py-3 text-right font-semibold">{price(t.amount)}</td>
                    <td className="px-4 py-3 text-right">{price(t.maintenance)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <p className="mt-4 leading-7 text-muted">
            Twelve seats, for example, are one first seat, nine at the middle rate and two at the lowest:{" "}
            {price(SEAT_TIERS[0].amount + 9 * SEAT_TIERS[1].amount + 2 * SEAT_TIERS[2].amount)} once.
          </p>
          <div className="mt-8 flex flex-wrap gap-3">
            <ButtonLink
              href={`mailto:${EMAIL.sales}?subject=Architecture%204D%20licence`}
              variant={CHECKOUT_OPEN ? "secondary" : "primary"}
            >
              Talk to sales
            </ButtonLink>
          </div>
          <p className="mt-3 text-sm text-muted">
            {CHECKOUT_OPEN
              ? "Buying for a large team, or need an invoice or purchase order? Email us."
              : "Online checkout opens soon. Until then, email us to buy."}
          </p>
        </div>
        <SeatCalculator checkoutOpen={CHECKOUT_OPEN} />
      </Container>

      <section className="border-t border-line bg-surface">
        <Container className="py-14">
          <h2 className="text-2xl font-semibold tracking-tight">Questions</h2>
          <dl className="mt-8 grid gap-8 sm:grid-cols-2">
            {FAQ.map((f) => (
              <div key={f.q}>
                <dt className="font-semibold">{f.q}</dt>
                <dd className="mt-2 leading-7 text-muted">{f.a}</dd>
              </div>
            ))}
          </dl>
        </Container>
      </section>
    </>
  );
}
