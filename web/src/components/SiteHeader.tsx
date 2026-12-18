import Image from "next/image";
import Link from "next/link";
import { NAV, SITE } from "@/config/site";
import { Container } from "./ui";

/** The emblem from the Architecture 4D logo. Full logo is public/brand/logo.webp. */
export function Mark({ size = 32 }: { size?: number }) {
  return <Image src="/brand/mark-96.webp" alt="" width={size} height={size} className="rounded-md" priority />;
}

export function SiteHeader() {
  return (
    <header className="sticky top-0 z-10 border-b border-line bg-background/90 backdrop-blur">
      <Container className="flex h-14 items-center justify-between gap-4">
        <Link href="/" className="flex items-center gap-2 font-semibold tracking-tight" aria-label={`${SITE.name} home`}>
          <Mark />
          <span className="hidden whitespace-nowrap min-[360px]:inline">{SITE.name}</span>
        </Link>
        <nav aria-label="Main" className="flex items-center gap-3 text-sm sm:gap-6">
          {NAV.map((item) => (
            <Link
              key={item.href}
              href={item.href}
              className={`text-muted hover:text-foreground ${item.href === "/features" || item.href === "/download" || item.href === "/contact" ? "hidden sm:inline" : ""}`}
            >
              {item.label}
            </Link>
          ))}
        </nav>
      </Container>
    </header>
  );
}
