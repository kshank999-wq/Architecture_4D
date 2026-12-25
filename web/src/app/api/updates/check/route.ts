import { MAINTENANCE_GRACE_DAYS } from "@/config/pricing";
import { newestCoveredRelease } from "@/lib/entitlement";
import { canonical, isWellFormed } from "@/lib/license-key";
import { supabaseAdmin } from "@/lib/supabase-admin";
import { compareVersions, formatVersion, parseVersion } from "@/lib/version";

const PRODUCT = "architecture-4d";
/** How long a download link works. Long enough for a slow connection, short enough not to share. */
const LINK_SECONDS = 60 * 60;

/**
 * The program asks: is there a newer version, and may I have it?
 *
 * Request:  POST JSON { license_key, machine_id, current_version }
 * Answers:  200 { status: "up_to_date", current }
 *           200 { status: "available", current, release: { version, published_at, notes, file_bytes,
 *                 sha256, download_url } }          — download_url expires in an hour
 *           200 { status: "not_covered", current, latest, covered_until } — there is a newer version
 *                 but this licence's maintenance does not cover it
 *           400 { status: "bad_request" | "malformed_key" }
 *           403 { status: "not_activated" }  — this computer does not hold the seat
 *           403 { status: "inactive" }       — licence refunded or revoked
 *           404 { status: "unknown_key" }
 *
 * Only a computer that currently holds the seat gets a link: the key alone is not enough. That keeps
 * a key copied into a forum from being a download link for the world, and it is the same machine id
 * the activation pass carries.
 */
export async function POST(request: Request) {
  let body: Record<string, unknown>;
  try {
    body = await request.json();
  } catch {
    return Response.json({ status: "bad_request", detail: "body must be JSON" }, { status: 400 });
  }

  const key = canonical(String(body.license_key ?? ""));
  if (!key || !isWellFormed(key)) return Response.json({ status: "malformed_key" }, { status: 400 });
  const machineId = typeof body.machine_id === "string" ? body.machine_id.trim() : "";
  const current = parseVersion(String(body.current_version ?? ""));
  if (!machineId || !current) {
    return Response.json({ status: "bad_request", detail: "machine_id and current_version are required" }, { status: 400 });
  }

  const db = supabaseAdmin();
  const { data: seat, error } = await db
    .from("license_seats")
    .select("id, status, licenses ( id, org_id, status ), activations ( machine_id, deactivated_at )")
    .eq("license_key", key)
    .maybeSingle();
  if (error) {
    console.error("update check: seat lookup failed", error.message);
    return Response.json({ status: "unavailable" }, { status: 503 });
  }
  if (!seat) return Response.json({ status: "unknown_key" }, { status: 404 });

  const licence = seat.licenses as unknown as { id: string; org_id: string; status: string } | null;
  if (!licence || licence.status !== "active" || seat.status !== "active") {
    return Response.json({ status: "inactive" }, { status: 403 });
  }
  const activations = (seat.activations ?? []) as { machine_id: string; deactivated_at: string | null }[];
  if (!activations.some((a) => a.machine_id === machineId && !a.deactivated_at)) {
    return Response.json({ status: "not_activated" }, { status: 403 });
  }

  // The newest release of all, and the newest this licence covers. They differ only when maintenance
  // has lapsed and something has been published since.
  const [{ data: newest }, covered] = await Promise.all([
    db
      .from("releases")
      .select("version, published_at")
      .eq("product", PRODUCT)
      .eq("channel", "stable")
      .order("published_at", { ascending: false })
      .limit(1)
      .maybeSingle(),
    newestCoveredRelease(db, licence.org_id, PRODUCT),
  ]);

  const newestVersion = parseVersion(newest?.version);
  const coveredVersion = parseVersion(covered?.version);

  if (coveredVersion && compareVersions(coveredVersion, current) > 0) {
    const { data: file } = await db.from("releases").select("id, file_path").eq("id", covered!.id).single();
    const { data: link, error: linkError } = await db.storage
      .from("releases")
      .createSignedUrl(file!.file_path as string, LINK_SECONDS, { download: true });
    if (linkError || !link) {
      console.error("update check: could not sign a download link", linkError?.message);
      return Response.json({ status: "unavailable" }, { status: 503 });
    }
    await db.from("download_events").insert({ release_id: covered!.id, org_id: licence.org_id });
    return Response.json({
      status: "available",
      current: formatVersion(current),
      release: {
        version: covered!.version,
        published_at: covered!.published_at,
        notes: covered!.notes ?? null,
        file_bytes: covered!.file_bytes ?? null,
        sha256: covered!.sha256 ?? null,
        download_url: link.signedUrl,
      },
    });
  }

  if (newestVersion && compareVersions(newestVersion, current) > 0) {
    const { data: periods } = await db
      .from("maintenance_periods")
      .select("ends_at")
      .eq("org_id", licence.org_id)
      .order("ends_at", { ascending: false })
      .limit(1);
    return Response.json({
      status: "not_covered",
      current: formatVersion(current),
      latest: newest!.version,
      covered_until: periods?.[0]?.ends_at ?? null,
      grace_days: MAINTENANCE_GRACE_DAYS,
    });
  }

  return Response.json({ status: "up_to_date", current: formatVersion(current) });
}
