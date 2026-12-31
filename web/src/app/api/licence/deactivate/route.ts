import { canonical, isWellFormed } from "@/lib/license-key";
import { supabaseAdmin } from "@/lib/supabase-admin";

/**
 * Release a computer from a seat, so the seat can be used on another one.
 *
 * Request:  POST JSON { license_key, machine_id }
 * Answers:  200 { status: "released" | "not_active" }
 *           400 { status: "bad_request" | "malformed_key" }
 *           404 { status: "unknown_key" }
 *
 * Sent by the program when someone deactivates it, or for another computer listed in a "limit"
 * answer — which is how a seat is freed from a laptop that was lost or wiped.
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

  const machineId = typeof body.machine_id === "string" ? body.machine_id.trim().slice(0, 200) : "";
  if (!machineId) return Response.json({ status: "bad_request", detail: "machine_id is required" }, { status: 400 });

  const { data, error } = await supabaseAdmin().rpc("deactivate_seat", {
    p_license_key: key,
    p_machine_id: machineId,
  });
  if (error) {
    console.error("deactivate_seat failed", error);
    return Response.json({ status: "unavailable" }, { status: 503 });
  }

  const status = (data as { status: string }).status;
  return Response.json({ status }, { status: status === "unknown_key" ? 404 : 200 });
}
