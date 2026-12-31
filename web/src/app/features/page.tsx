import type { Metadata } from "next";
import { Container, ButtonLink, PageHeading } from "@/components/ui";
import { FEATURE_GROUPS } from "@/config/features";
import { ScreenshotGallery } from "@/components/ScreenshotGallery";

export const metadata: Metadata = {
  title: "Features",
  description: "Walls, roofs, doors and windows, framing, sheets, schedules, clash checks, IFC and the link to the civil site.",
};

export default function FeaturesPage() {
  return (
    <>
      <PageHeading eyebrow="Features" title="Everything a building design office uses every day">
        One Windows program for the building, from walls to sheets, linked to the civil site. It reads
        and writes IFC.
      </PageHeading>
      <Container className="py-14">
        <div className="grid gap-6 lg:grid-cols-2">
          {FEATURE_GROUPS.map((g) => (
            <section key={g.id} id={g.id} className="rounded-lg border border-line bg-surface p-6 sm:p-8">
              <h2 className="text-xl font-semibold">{g.title}</h2>
              <p className="mt-2 leading-7 text-muted">{g.summary}</p>
              <ul className="mt-5 space-y-3">
                {g.items.map((item) => (
                  <li key={item} className="flex gap-3 leading-7">
                    <span aria-hidden="true" className="mt-3 h-1.5 w-1.5 shrink-0 rounded-full bg-accent" />
                    <span>{item}</span>
                  </li>
                ))}
              </ul>
            </section>
          ))}
        </div>
        <div className="mt-12 flex flex-wrap gap-3">
          <ButtonLink href="/pricing">See pricing</ButtonLink>
          <ButtonLink href="/contact" variant="secondary">
            Ask about a feature
          </ButtonLink>
        </div>
      </Container>
      <ScreenshotGallery title="Screens from the program" />
    </>
  );
}
