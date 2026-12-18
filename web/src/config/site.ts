/**
 * The facts about the site that more than one page states: its name, where mail goes, and
 * whether the checkout is open yet.
 *
 * The mailboxes live at Fastmail. They have to exist there before the site goes live — a contact
 * address that bounces is worse than none.
 */

export const SITE = {
  name: "Architecture 4D",
  tagline: "Building design and BIM on Windows, linked to the site.",
  description:
    "Architecture 4D is a Windows desktop application for building design and BIM: walls, roofs, " +
    "doors and windows, sheets, schedules and IFC, linked live to the civil site, with a perpetual licence.",
  url: process.env.NEXT_PUBLIC_SITE_URL ?? "https://architecture-4d.com",
} as const;

export const EMAIL = {
  sales: "sales@architecture-4d.com",
  support: "support@architecture-4d.com",
} as const;

/**
 * Whether the site sells online. Off until `NEXT_PUBLIC_CHECKOUT_OPEN` is "true" in Vercel, which
 * is set only once the Stripe keys, the webhook and the Supabase service key are all in place.
 * While it is off every "Buy" becomes "Talk to sales", so the site never shows a button that fails.
 */
export const CHECKOUT_OPEN = process.env.NEXT_PUBLIC_CHECKOUT_OPEN === "true";

/**
 * The opening commercial at the top of the home page, from YouTube.
 *
 * `youtubeId` is the part after `v=` in the video's address (youtube.com/watch?v=THIS_PART). While
 * it is empty the logo stands in its place. The source file is
 * the commercial on the Google Drive; it is on YouTube rather than
 * in this repository because a 38 MB video served from here would cost bandwidth on every visit.
 */
export const COMMERCIAL = {
  youtubeId: "",
  title: "Architecture 4D — the commercial",
};

export const NAV = [
  { href: "/features", label: "Features" },
  { href: "/pricing", label: "Pricing" },
  { href: "/download", label: "Download" },
  { href: "/contact", label: "Contact" },
  { href: "/account", label: "Account" },
] as const;
