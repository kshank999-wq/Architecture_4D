import { createServerClient } from "@supabase/ssr";
import { cookies } from "next/headers";

/**
 * A Supabase client acting AS the signed-in customer, from their session cookie.
 *
 * Unlike `supabaseAdmin`, this one is bound by row level security: it can read only the
 * organisations the customer belongs to, which is what the account page shows. Use it for anything
 * a customer asks for; keep the admin client for what Stripe says.
 *
 * In a Server Component the cookie store is read-only, so a refreshed session cannot be written
 * back from there; `src/proxy.ts` refreshes it on the way in instead, and server actions and route
 * handlers (which can write cookies) do it themselves.
 */
export async function supabaseServer() {
  const store = await cookies();
  return createServerClient(
    process.env.NEXT_PUBLIC_SUPABASE_URL!,
    process.env.NEXT_PUBLIC_SUPABASE_PUBLISHABLE_KEY!,
    {
      cookies: {
        getAll: () => store.getAll(),
        setAll: (toSet) => {
          try {
            for (const { name, value, options } of toSet) store.set(name, value, options);
          } catch {
            // Called from a Server Component, where cookies are read-only. The proxy refreshes them.
          }
        },
      },
    },
  );
}
