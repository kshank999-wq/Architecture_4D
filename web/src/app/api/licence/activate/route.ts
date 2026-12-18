import { ACTIVATIONS_PER_SEAT } from "@/config/pricing";
import { canonical, isWellFormed } from "@/lib/license-key";
import { buildPass, signingKeyFromEnv, signPass } from "@/lib/licence-token";
import { supabaseAdmin } from "@/lib/supabase-admin";

/**
 * The desktop program activates, or refreshes, a seat on this computer.
 *
 * Request:  POST JSON { license_key, machine_id, machine_name?, os_version?, app_version? }
 * Answers:  200 { status: "activated" | "active", pass }   — keep the pass; it works offline
 *           400 { status: "bad_request" | "malformed_key" }
 *           403 { status: "inactive" }                       — refunded or revoked
 *           404 { status: "unknown_key" }
 *           409 { status: "limit", limit, machines: [...] }  — release one to make room
 *
 * The contract, for the program's side, is docs/ACTIVATION.md.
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

  const machineId = text(body.machine_id, 200);
  if (!machineId || machineId.length < 8) {
    return Response.json({ status: "bad_request", detail: "machine_id is required" }, { status: 400 });
  }

  let signingKey;
  try {
    signingKey = signingKeyFromEnv();
  } catch (e) {
    console.error("activation is not configured", e);
    return Response.json({ status: "unavailable" }, { status: 503 });
  }

  const { data, error } = await supabaseAdmin().rpc("activate_seat", {
    p_license_key: key,
    p_machine_id: machineId,
    p_machine_name: text(body.machine_name, 100),
    p_os_version: text(body.os_version, 100),
    p_app_version: text(body.app_version, 50),
    p_limit: ACTIVATIONS_PER_SEAT,
  });
  if (error) {
    console.error("activate_seat failed", error);
    return Response.json({ status: "unavailable" }, { status: 503 });
  }

  const result = data as {
    status: string;
    seat_id?: string;
    org_name?: string;
    major_version?: number;
    maintenance_until?: string | null;
  };

  switch (result.status) {
    case "activated":
    case "active": {
      const pass = buildPass(
        {
          seat_id: result.seat_id!,
          license_key: key,
          machine_id: machineId,
          org_name: result.org_name ?? "",
          major_version: result.major_version ?? 1,
          maintenance_until: result.maintenance_until ?? null,
        },
        new Date(),
      );
      return Response.json({ status: result.status, pass: signPass(pass, signingKey) });
    }
    case "limit":
      return Response.json(data, { status: 409 });
    case "inactive":
      return Response.json({ status: "inactive" }, { status: 403 });
    case "unknown_key":
      return Response.json({ status: "unknown_key" }, { status: 404 });
    default:
      console.error("activate_seat answered something unexpected", data);
      return Response.json({ status: "unavailable" }, { status: 503 });
  }
}

/** A short string field, or null. Trimmed, and cut to length rather than refused. */
function text(value: unknown, max: number): string | null {
  if (typeof value !== "string") return null;
  const t = value.trim();
  return t ? t.slice(0, max) : null;
}
