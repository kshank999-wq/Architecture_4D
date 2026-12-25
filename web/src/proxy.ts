import { createServerClient } from "@supabase/ssr";
import { NextResponse, type NextRequest } from "next/server";

/**
 * Keeps a signed-in customer's session fresh.
 *
 * Supabase's access token lasts an hour. A Server Component can read cookies but not write them,
 * so the account page could not save a refreshed token itself; this runs first, on the account
 * pages only, asks Supabase for the user (which refreshes the token when it is due) and writes
 * the new cookies onto both the request the page sees and the response the browser keeps.
 *
 * It decides nothing about access. The account page checks the user again itself, and row level
 * security decides what that user can read.
 */
export async function proxy(request: NextRequest) {
  let response = NextResponse.next({ request });

  const supabase = createServerClient(
    process.env.NEXT_PUBLIC_SUPABASE_URL!,
    process.env.NEXT_PUBLIC_SUPABASE_PUBLISHABLE_KEY!,
    {
      cookies: {
        getAll: () => request.cookies.getAll(),
        setAll: (toSet) => {
          for (const { name, value } of toSet) request.cookies.set(name, value);
          response = NextResponse.next({ request });
          for (const { name, value, options } of toSet) response.cookies.set(name, value, options);
        },
      },
    },
  );

  await supabase.auth.getUser();
  return response;
}

export const config = {
  matcher: ["/account/:path*", "/api/checkout/add-seats"],
};
