/**
 * Who may download what.
 *
 * **The rule is not written here.** It is written once, in SQL, as `release_is_covered` in
 * `supabase/migrations/0001_initial_schema.sql`, and this asks the database. That is deliberate
 * and it is the same discipline the desktop app is built on: a rule computed in two places
 * eventually disagrees with itself, and when it does, the two answers are a customer who can
 * download a file on one page and cannot on another — with no way to tell which page is lying.
 *
 * The rule itself, stated once more in English because it is the whole pricing model:
 *
 *   A release is covered if the organisation's maintenance was live ON THE DAY IT WAS PUBLISHED,
 *   in any period it has ever paid for — or if the release is at or below the major version the
 *   perpetual licence was bought outright.
 *
 * Not "is the customer paid up today". A firm that bought in 2026, lapsed through 2027 and came
 * back in 2028 keeps every 2026 and 2028 release for ever and never gets the 2027 ones. Perpetual
 * means the software does not stop working; maintenance is what buys the NEXT version.
 */

import { MAINTENANCE_GRACE_DAYS } from "@/config/pricing";
import type { SupabaseClient } from "@supabase/supabase-js";

/** The grace window as a Postgres interval, from the figure in the pricing config. */
const GRACE = `${MAINTENANCE_GRACE_DAYS} days`;

/**
 * May this organisation have this release?
 *
 * Asks the database rather than deciding. A `false` here is a real answer — the customer is
 * outside their covered window — and is not an error; an error is thrown only when the question
 * could not be put.
 */
export async function releaseIsCovered(
  db: SupabaseClient,
  orgId: string,
  releaseId: string,
): Promise<boolean> {
  const { data, error } = await db.rpc("release_is_covered", {
    p_org_id: orgId,
    p_release_id: releaseId,
    p_grace: GRACE,
  });

  if (error) throw new Error(`could not decide entitlement: ${error.message}`);

  return data === true;
}

/**
 * The newest release this organisation is entitled to, which is what the download page offers.
 *
 * Walks newest first and stops at the first covered one, rather than filtering the whole
 * catalogue: the answer is nearly always the first row, and a lapsed customer's answer is the
 * last release before they lapsed, which is exactly what they should be offered.
 */
export async function newestCoveredRelease(
  db: SupabaseClient,
  orgId: string,
  product = "architecture-4d",
  channel: "stable" | "beta" = "stable",
) {
  const { data: releases, error } = await db
    .from("releases")
    .select("id, version, major_version, published_at, notes, file_bytes, sha256")
    .eq("product", product)
    .eq("channel", channel)
    .order("published_at", { ascending: false })
    .limit(50);

  if (error) throw new Error(`could not list releases: ${error.message}`);
  if (!releases?.length) return null;

  for (const release of releases) {
    if (await releaseIsCovered(db, orgId, release.id)) return release;
  }

  return null;
}

/**
 * Whether there is something newer that maintenance would unlock, for the nudge on the account
 * page.
 *
 * Phrased as a fact and not a sales line: "4 releases since your maintenance lapsed on 12 March"
 * is something a customer can act on, where "Upgrade now!" is something they ignore.
 */
export async function releasesBehind(
  db: SupabaseClient,
  orgId: string,
  product = "architecture-4d",
): Promise<number> {
  const covered = await newestCoveredRelease(db, orgId, product);

  const since = covered?.published_at ?? "1970-01-01";

  const { count, error } = await db
    .from("releases")
    .select("id", { count: "exact", head: true })
    .eq("product", product)
    .eq("channel", "stable")
    .gt("published_at", since);

  if (error) throw new Error(`could not count releases: ${error.message}`);

  return count ?? 0;
}
