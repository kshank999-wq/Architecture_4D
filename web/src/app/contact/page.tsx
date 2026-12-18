import type { Metadata } from "next";
import { Container, PageHeading } from "@/components/ui";
import { EMAIL } from "@/config/site";

export const metadata: Metadata = {
  title: "Contact",
  description: "Email sales or support.",
};

const CHANNELS = [
  {
    title: "Sales",
    body: "Pricing, quotes for several seats, invoices and purchase orders.",
    email: EMAIL.sales,
  },
  {
    title: "Support",
    body: "Installing, activating, moving a seat, or a question about how something works.",
    email: EMAIL.support,
  },
];

export default function ContactPage() {
  return (
    <>
      <PageHeading eyebrow="Contact" title="Talk to a person">
        A person reads every email.
      </PageHeading>
      <Container className="grid gap-6 py-14 sm:grid-cols-2">
        {CHANNELS.map((c) => (
          <a
            key={c.title}
            href={`mailto:${c.email}`}
            className="group rounded-lg border border-line bg-surface p-6 transition hover:border-accent sm:p-8"
          >
            <h2 className="text-xl font-semibold">{c.title}</h2>
            <p className="mt-2 leading-7 text-muted">{c.body}</p>
            <p className="mt-6 break-all font-medium text-accent group-hover:underline">{c.email}</p>
          </a>
        ))}
      </Container>
    </>
  );
}
