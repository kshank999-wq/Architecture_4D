import type { MetadataRoute } from "next";
import { NAV, SITE } from "@/config/site";

export default function sitemap(): MetadataRoute.Sitemap {
  return ["/", ...NAV.map((n) => n.href).filter((h) => h !== "/account")].map((path) => ({ url: new URL(path, SITE.url).toString() }));
}
