import type { Metadata } from "next";
import { ButtonLink, Container, PageHeading } from "@/components/ui";
import { EMAIL } from "@/config/site";

export const metadata: Metadata = {
  title: "Download",
  description: "System requirements, and how licence holders download Architecture 4D.",
};

const STEPS = [
  {
    title: "Buy a licence",
    body: "Your licence keys appear as soon as payment goes through, and are always in your account.",
  },
  {
    title: "Sign in and download",
    body: "Sign in to your account with the email you bought with. The download is the newest version your licence covers.",
  },
  {
    title: "Install and activate",
    body: "Run the installer and enter your key. After that, Help ▸ Check for Updates keeps it current.",
  },
];

export default function DownloadPage() {
  return (
    <>
      <PageHeading eyebrow="Download" title="Downloads are in your account">
        The installer is for licence holders. Sign in with the email address you bought with, and the download
        is at the top of your licence.
      </PageHeading>

      <Container className="py-10">
        <div className="flex flex-wrap gap-3">
          <ButtonLink href="/account">Sign in to download</ButtonLink>
          <ButtonLink href="/pricing" variant="secondary">
            Buy a licence
          </ButtonLink>
        </div>
      </Container>

      <Container className="grid gap-10 pb-16 lg:grid-cols-[1.2fr_1fr]">
        <ol className="space-y-6">
          {STEPS.map((s, i) => (
            <li key={s.title} className="flex gap-4">
              <span className="flex h-8 w-8 shrink-0 items-center justify-center rounded-full bg-accent text-sm font-semibold text-accent-ink">
                {i + 1}
              </span>
              <div>
                <h2 className="font-semibold">{s.title}</h2>
                <p className="mt-1 leading-7 text-muted">{s.body}</p>
              </div>
            </li>
          ))}
        </ol>

        <aside className="rounded-lg border border-line bg-surface p-6">
          <h2 className="font-semibold">System requirements</h2>
          <ul className="mt-4 space-y-2 leading-7 text-muted">
            <li>Windows 10 or Windows 11, 64-bit</li>
            <li>Windows only — there is no Mac version</li>
          </ul>
          <p className="mt-6 text-sm leading-6 text-muted">
            Can&apos;t sign in, or bought by invoice? Write to{" "}
            <a className="text-accent underline" href={`mailto:${EMAIL.support}`}>
              {EMAIL.support}
            </a>{" "}
            and we will send your installer.
          </p>
        </aside>
      </Container>
    </>
  );
}
