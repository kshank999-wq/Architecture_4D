import Image from "next/image";
import { SCREENSHOTS } from "@/config/screenshots";
import { Container } from "./ui";

/** Real captures of the program, or nothing at all. See src/config/screenshots.ts. */
export function ScreenshotGallery({ title = "See it working" }: { title?: string }) {
  if (SCREENSHOTS.length === 0) return null;
  const [lead, ...rest] = SCREENSHOTS;

  return (
    <section className="border-t border-line">
      <Container className="py-16">
        <h2 className="text-2xl font-semibold tracking-tight sm:text-3xl">{title}</h2>
        <figure className="mt-8">
          <Image
            src={`/screenshots/${lead.file}`}
            alt={lead.alt}
            width={lead.width}
            height={lead.height}
            sizes="(min-width: 1152px) 1104px, 100vw"
            className="w-full rounded-lg border border-line"
          />
          <figcaption className="mt-3 text-sm text-muted">{lead.caption}</figcaption>
        </figure>
        {rest.length > 0 && (
          <div className="mt-10 grid gap-8 sm:grid-cols-2">
            {rest.map((s) => (
              <figure key={s.file}>
                <Image
                  src={`/screenshots/${s.file}`}
                  alt={s.alt}
                  width={s.width}
                  height={s.height}
                  sizes="(min-width: 640px) 50vw, 100vw"
                  className="w-full rounded-lg border border-line"
                />
                <figcaption className="mt-3 text-sm text-muted">{s.caption}</figcaption>
              </figure>
            ))}
          </div>
        )}
      </Container>
    </section>
  );
}
