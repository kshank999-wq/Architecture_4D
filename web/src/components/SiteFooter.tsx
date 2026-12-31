import Link from "next/link";
import { EMAIL, NAV, SITE } from "@/config/site";
import { Container } from "./ui";

export function SiteFooter() {
  return (
    <footer className="mt-auto border-t border-line bg-surface text-sm text-muted">
      <Container className="grid gap-8 py-10 sm:grid-cols-3">
        <div>
          <p className="font-semibold text-foreground">{SITE.name}</p>
          <p className="mt-2 max-w-xs">{SITE.tagline}</p>
        </div>
        <nav aria-label="Footer" className="flex flex-col gap-2">
          {NAV.map((item) => (
            <Link key={item.href} href={item.href} className="hover:text-foreground">
              {item.label}
            </Link>
          ))}
        </nav>
        <div className="flex flex-col gap-2">
          <a href={`mailto:${EMAIL.sales}`} className="hover:text-foreground">
            {EMAIL.sales}
          </a>
          <a href={`mailto:${EMAIL.support}`} className="hover:text-foreground">
            {EMAIL.support}
          </a>
        </div>
      </Container>
      <Container className="border-t border-line py-6 text-xs leading-5">
        Autodesk, AutoCAD and Revit are registered trademarks of Autodesk, Inc.; ArchiCAD is a trademark of Graphisoft. {SITE.name} is
        independent software and is not affiliated with or endorsed by Autodesk or Graphisoft.
      </Container>
    </footer>
  );
}
