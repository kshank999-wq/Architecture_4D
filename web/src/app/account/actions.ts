"use server";

import { redirect } from "next/navigation";
import { supabaseServer } from "@/lib/supabase-server";

export interface SignInState {
  step: "email" | "code";
  email?: string;
  error?: string;
}

const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

/**
 * Step one: email a sign-in code.
 *
 * `shouldCreateUser` is on because a customer's first sign-in is also their sign-up — their
 * account is the email they bought with, and there is nothing else to fill in.
 */
export async function sendCode(_prev: SignInState, form: FormData): Promise<SignInState> {
  const email = String(form.get("email") ?? "").trim().toLowerCase();
  if (!EMAIL.test(email)) return { step: "email", email, error: "That doesn't look like an email address." };

  const supabase = await supabaseServer();
  const { error } = await supabase.auth.signInWithOtp({ email, options: { shouldCreateUser: true } });
  if (error) {
    console.error("signInWithOtp failed", error.message);
    return {
      step: "email",
      email,
      error: error.status === 429 ? "Too many codes sent just now. Wait a few minutes and try again." : "We couldn't send a code just now. Try again in a minute.",
    };
  }
  return { step: "code", email };
}

/** Step two: check the code, then attach the person to every firm that bought with this email. */
export async function verifyCode(_prev: SignInState, form: FormData): Promise<SignInState> {
  const email = String(form.get("email") ?? "").trim().toLowerCase();
  const token = String(form.get("code") ?? "").replace(/\s/g, "");
  if (!/^\d{6,10}$/.test(token)) return { step: "code", email, error: "Enter the code from the email." };

  const supabase = await supabaseServer();
  const { error } = await supabase.auth.verifyOtp({ email, token, type: "email" });
  if (error) return { step: "code", email, error: "That code didn't work. It may have expired; send a new one." };

  const { error: claimError } = await supabase.rpc("claim_my_organizations");
  if (claimError) console.error("claim_my_organizations failed", claimError.message);

  redirect("/account");
}

export async function signOut() {
  const supabase = await supabaseServer();
  await supabase.auth.signOut();
  redirect("/account");
}
