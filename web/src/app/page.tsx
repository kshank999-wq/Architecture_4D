import Image from "next/image";
import { Commercial } from "@/components/Commercial";
import { ScreenshotGallery } from "@/components/ScreenshotGallery";
import { Container, ButtonLink } from "@/components/ui";
import { FEATURE_GROUPS } from "@/config/features";
import { LICENCE, MAINTENANCE_GRACE_DAYS, price, SEAT_TIERS } from "@/config/pricing";
import { COMMERCIAL, SITE } from "@/config/site";

const PROMISES = [
  {
    title: "Yours to keep",
    body: "A perpetual licence. The version you buy keeps working whether or not you renew maintenance.",
  },
  {
    title: "Works with what you have",
    body: "A ribbon and command line, and IFC in and out, so ArchiCAD and Revit models come in and go back out.",
  },
  {
    title: "Building and site together",
    body: "The building and the site in one coordinate space: the civil drawing links in, and the building links back.",
  },
];

export default function Home() {
  return (
    <>
      <section className="border-b border-line bg-surface">
        <Container className="grid items-center gap-10 py-10 sm:py-24 lg:grid-cols-[1.1fr_1fr] lg:gap-12">
          <div>
            <p className="text-sm font-semibold uppercase tracking-wider text-accent">
              For architects and building designers
            </p>
            <h1 className="mt-3 text-4xl font-semibold tracking-tight sm:text-6xl">
              Design the building, on the real site.
            </h1>
            <p className="mt-6 max-w-xl text-lg leading-8 text-muted">{SITE.description}</p>
            <div className="mt-8 flex flex-wrap gap-3">
              <ButtonLink href="/pricing">See pricing</ButtonLink>
              <ButtonLink href="/features" variant="secondary">
                What it does
              </ButtonLink>
            </div>
          </div>
          {/* First on a phone: the commercial opens the page. Beside the headline on a wide screen. */}
          <div className="order-first lg:order-none">
          {COMMERCIAL.youtubeId ? (
            <Commercial youtubeId={COMMERCIAL.youtubeId} title={COMMERCIAL.title} />
          ) : (
            <div className="overflow-hidden rounded-xl shadow-sm ring-1 ring-line">
              <Image
                src="/brand/logo.webp"
                alt="Architecture 4D logo"
                width={1550}
                height={834}
                sizes="(min-width: 1024px) 520px, 100vw"
                priority
                className="h-auto w-full"
              />
            </div>
          )}
          </div>
        </Container>
      </section>

      <section>
        <Container className="grid gap-6 py-16 sm:grid-cols-3">
          {PROMISES.map((p) => (
            <div key={p.title} className="rounded-lg border border-line bg-surface p-6">
              <h2 className="font-semibold">{p.title}</h2>
              <p className="mt-2 leading-7 text-muted">{p.body}</p>
            </div>
          ))}
        </Container>
      </section>

      <ScreenshotGallery />

      <section className="border-y border-line bg-surface">
        <Container className="py-16">
          <h2 className="text-2xl font-semibold tracking-tight sm:text-3xl">What is in it</h2>
          <div className="mt-8 grid gap-x-10 gap-y-8 sm:grid-cols-2 lg:grid-cols-3">
            {FEATURE_GROUPS.map((g) => (
              <div key={g.id}>
                <h3 className="font-semibold">{g.title}</h3>
                <p className="mt-2 leading-7 text-muted">{g.summary}</p>
              </div>
            ))}
          </div>
          <div className="mt-10">
            <ButtonLink href="/features" variant="secondary">
              The full list
            </ButtonLink>
          </div>
        </Container>
      </section>

      <section>
        <Container className="py-16">
          <div className="rounded-xl bg-accent-soft p-8 sm:p-12">
            <h2 className="text-2xl font-semibold tracking-tight sm:text-3xl">
              {price(LICENCE.amount)} once. Then {price(SEAT_TIERS[0].maintenance)} a year, if you want new versions.
            </h2>
            <p className="mt-4 max-w-2xl leading-7 text-muted">
              The first year of maintenance is included. Let it lapse and the program keeps working; renew
              and you get every release from then on. A {MAINTENANCE_GRACE_DAYS}-day grace period covers
              a card that expired. Extra seats cost less the more you buy.
            </p>
            <div className="mt-6">
              <ButtonLink href="/pricing">Work out your price</ButtonLink>
            </div>
          </div>
        </Container>
      </section>
    </>
  );
}
