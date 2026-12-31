"use client";

import { useActionState } from "react";
import { sendCode, verifyCode, type SignInState } from "@/app/account/actions";

const field = "h-11 w-full rounded-md border border-line bg-background px-3 text-base";
const submit =
  "inline-flex h-11 items-center justify-center rounded-md bg-accent px-5 text-sm font-semibold text-accent-ink transition hover:opacity-90 disabled:opacity-60";

/** Email, then the code that was emailed. No password to set or forget. */
export function SignIn() {
  const [sent, send, sending] = useActionState<SignInState, FormData>(sendCode, { step: "email" });
  const [checked, check, checking] = useActionState<SignInState, FormData>(verifyCode, { step: "code" });

  if (sent.step === "code") {
    return (
      <form action={check} className="max-w-sm space-y-4">
        <p className="leading-7 text-muted">
          We emailed a code to <strong className="text-foreground">{sent.email}</strong>. It may take a minute to arrive.
        </p>
        <input type="hidden" name="email" value={sent.email} />
        <label className="block">
          <span className="text-sm font-semibold">Code</span>
          <input
            name="code"
            inputMode="numeric"
            autoComplete="one-time-code"
            required
            className={`${field} mt-1 tracking-[0.3em]`}
          />
        </label>
        {checked.error && <p className="text-sm text-red-600 dark:text-red-400">{checked.error}</p>}
        <div className="flex flex-wrap items-center gap-4">
          <button type="submit" className={submit} disabled={checking}>
            {checking ? "Checking…" : "Sign in"}
          </button>
          <button type="button" className="text-sm text-accent underline" onClick={() => location.reload()}>
            Use a different email
          </button>
        </div>
      </form>
    );
  }

  return (
    <form action={send} className="max-w-sm space-y-4">
      <p className="leading-7 text-muted">
        Use the email address you bought with. We will send you a code; there is no password.
      </p>
      <label className="block">
        <span className="text-sm font-semibold">Email</span>
        <input
          name="email"
          type="email"
          autoComplete="email"
          defaultValue={sent.email}
          required
          className={`${field} mt-1`}
        />
      </label>
      {sent.error && <p className="text-sm text-red-600 dark:text-red-400">{sent.error}</p>}
      <button type="submit" className={submit} disabled={sending}>
        {sending ? "Sending…" : "Email me a code"}
      </button>
    </form>
  );
}
