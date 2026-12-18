import { createClient, type SupabaseClient } from "@supabase/supabase-js";

/**
 * The service-role client: it bypasses row level security entirely.
 *
 * Only for server code acting on Stripe's word — the webhook and the checkout success page —
 * never for anything a signed-in customer asks for directly. Never import this from a file with
 * "use client" in it: the key would be shipped to every browser.
 */
let admin: SupabaseClient | null = null;

export function supabaseAdmin(): SupabaseClient {
  if (admin) return admin;
  const url = process.env.NEXT_PUBLIC_SUPABASE_URL;
  const key = process.env.SUPABASE_SERVICE_ROLE_KEY;
  if (!url) throw new Error("NEXT_PUBLIC_SUPABASE_URL is not set");
  if (!key) throw new Error("SUPABASE_SERVICE_ROLE_KEY is not set");
  admin = createClient(url, key, { auth: { persistSession: false, autoRefreshToken: false } });
  return admin;
}
