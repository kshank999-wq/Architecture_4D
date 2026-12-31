import { canonical, isWellFormed } from "@/lib/license-key";
import { supabaseAdmin } from "@/lib/supabase-admin";

/** Reports one seat may send in a day: plenty for a person running the check, not a firehose. */
const REPORTS_PER_SEAT_PER_DAY = 20;

/**
 * A graphics report from the desktop program's GRAPHICSCHECK, sent when the customer says yes.
 *
 * Request:  POST JSON { license_key, report, passed, app_version?, adapter?, windows? }
 * Answers:  200 { status: "received" }
 *           400 { status: "bad_request" | "malformed_key" }
 *           404 { status: "unknown_key" }
 *           429 { status: "too_many" }
 *
 * The licence key is what keeps the open internet out; the report is kept against its seat
 * (supabase/migrations/0008_graphics_reports.sql).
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

  const report = typeof body.report === "string" ? body.report.slice(0, 20000) : "";
  if (!report.trim() || typeof body.passed !== "boolean") {
    return Response.json({ status: "bad_request", detail: "report and passed are required" }, { status: 400 });
  }

  const db = supabaseAdmin();
  const { data: seat, error: seatError } = await db
    .from("license_seats")
    .select("id")
    .eq("license_key", key)
    .maybeSingle();
  if (seatError) {
    console.error("graphics report: seat lookup failed", seatError);
    return Response.json({ status: "unavailable" }, { status: 503 });
  }
  if (!seat) return Response.json({ status: "unknown_key" }, { status: 404 });

  const since = new Date(Date.now() - 24 * 60 * 60 * 1000).toISOString();
  const { count, error: countError } = await db
    .from("graphics_reports")
    .select("id", { count: "exact", head: true })
    .eq("seat_id", seat.id)
    .gte("created_at", since);
  if (countError) {
    console.error("graphics report: count failed", countError);
    return Response.json({ status: "unavailable" }, { status: 503 });
  }
  if ((count ?? 0) >= REPORTS_PER_SEAT_PER_DAY) return Response.json({ status: "too_many" }, { status: 429 });

  const { error } = await db.from("graphics_reports").insert({
    seat_id: seat.id,
    app_version: text(body.app_version, 50),
    adapter: text(body.adapter, 200),
    windows: text(body.windows, 100),
    passed: body.passed,
    report,
  });
  if (error) {
    console.error("graphics report: insert failed", error);
    return Response.json({ status: "unavailable" }, { status: 503 });
  }
  return Response.json({ status: "received" });
}

/** A short string field, or null. Trimmed, and cut to length rather than refused. */
function text(value: unknown, max: number): string | null {
  if (typeof value !== "string") return null;
  const t = value.trim();
  return t ? t.slice(0, max) : null;
}
