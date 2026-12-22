import { canonical, isWellFormed } from "@/lib/license-key";
import { supabaseAdmin } from "@/lib/supabase-admin";

/** Notes one seat may send in a day: plenty for a person, not a firehose. */
const PER_SEAT_PER_DAY = 30;
const KINDS = new Set(["suggestion", "problem", "question"]);
const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

/**
 * A suggestion, problem report or question from the desktop program (Help ▸ Suggest a Feature,
 * Help ▸ Report a Problem).
 *
 * Request:  POST JSON { license_key, kind, title, body, email?, app_version?, windows? }
 * Answers:  200 { status: "received" }
 *           400 { status: "bad_request" | "malformed_key" }
 *           404 { status: "unknown_key" }
 *           429 { status: "too_many" }
 *
 * The licence key is what keeps the open internet out; the note is kept against its seat
 * (supabase/migrations/0009_feedback.sql).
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

  const kind = String(body.kind ?? "");
  const title = text(body.title, 200);
  const note = typeof body.body === "string" ? body.body.trim().slice(0, 10000) : "";
  if (!KINDS.has(kind) || !title || !note) {
    return Response.json({ status: "bad_request", detail: "kind, title and body are required" }, { status: 400 });
  }
  const rawEmail = text(body.email, 254);
  const email = rawEmail && EMAIL.test(rawEmail) ? rawEmail : null;

  const db = supabaseAdmin();
  const { data: seat, error: seatError } = await db.from("license_seats").select("id").eq("license_key", key).maybeSingle();
  if (seatError) {
    console.error("feedback: seat lookup failed", seatError);
    return Response.json({ status: "unavailable" }, { status: 503 });
  }
  if (!seat) return Response.json({ status: "unknown_key" }, { status: 404 });

  const since = new Date(Date.now() - 24 * 60 * 60 * 1000).toISOString();
  const { count, error: countError } = await db
    .from("feedback")
    .select("id", { count: "exact", head: true })
    .eq("seat_id", seat.id)
    .gte("created_at", since);
  if (countError) {
    console.error("feedback: count failed", countError);
    return Response.json({ status: "unavailable" }, { status: 503 });
  }
  if ((count ?? 0) >= PER_SEAT_PER_DAY) return Response.json({ status: "too_many" }, { status: 429 });

  const { error } = await db.from("feedback").insert({
    seat_id: seat.id,
    kind,
    title,
    body: note,
    email,
    app_version: text(body.app_version, 50),
    windows: text(body.windows, 100),
  });
  if (error) {
    console.error("feedback: insert failed", error);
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
