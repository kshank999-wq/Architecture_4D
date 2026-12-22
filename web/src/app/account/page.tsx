import type { Metadata } from "next";
import { connection } from "next/server";
import { Suspense } from "react";
import { AddSeats } from "@/components/AddSeats";
import { SignIn } from "@/components/SignIn";
import { ButtonLink, Container, PageHeading } from "@/components/ui";
import { ACTIVATIONS_PER_SEAT } from "@/config/pricing";
import { EMAIL } from "@/config/site";
import { newestCoveredRelease } from "@/lib/entitlement";
import { supabaseAdmin } from "@/lib/supabase-admin";
import { supabaseServer } from "@/lib/supabase-server";
import { signOut } from "./actions";

export const metadata: Metadata = {
  title: "Your account",
  robots: { index: false, follow: false },
};

export default function AccountPage() {
  return (
    <>
      <PageHeading eyebrow="Account" title="Your licences" />
      <Container className="py-12">
        <Suspense fallback={<p className="text-muted">Loading your account…</p>}>
          <Account />
        </Suspense>
      </Container>
    </>
  );
}

interface Seat {
  id: string;
  license_key: string;
  status: string;
  created_at: string;
  activations: { machine_name: string | null; last_seen_at: string; deactivated_at: string | null }[];
}

interface Org {
  id: string;
  name: string;
  licenses: { id: string; status: string; purchased_at: string; license_seats: Seat[] }[];
  maintenance_periods: { ends_at: string }[];
  maintenance_subscriptions: { status: string; quantity: number; current_period_end: string | null; cancel_at_period_end: boolean }[];
  memberships: { role: string; user_id: string }[];
}

const day = (iso: string) =>
  new Date(iso).toLocaleDateString("en-US", { year: "numeric", month: "long", day: "numeric", timeZone: "UTC" });

async function Account() {
  // Request time only, never a prefetch prerender: the Supabase session check reads the clock
  // (Date.now), which Next.js refuses while prerendering and logs as an error on every visit.
  await connection();
  const supabase = await supabaseServer();
  const {
    data: { user },
  } = await supabase.auth.getUser();
  if (!user) return <SignIn />;

  // Cheap and idempotent: catches a firm that bought with this email after the person signed in.
  await supabase.rpc("claim_my_organizations");

  const { data, error } = await supabase
    .from("organizations")
    .select(
      `id, name,
       licenses ( id, status, purchased_at,
         license_seats ( id, license_key, status, created_at,
           activations ( machine_name, last_seen_at, deactivated_at ) ) ),
       maintenance_periods ( ends_at ),
       maintenance_subscriptions ( status, quantity, current_period_end, cancel_at_period_end ),
       memberships ( role, user_id )`,
    )
    .order("created_at");
  if (error) console.error("account page could not load organisations", error.message);
  const orgs = (data ?? []) as Org[];

  // The installer each firm's licence covers. Read with the admin client, because the bucket has no
  // policies; safe because row level security has just shown this person belongs to each of these
  // firms. The link expires in an hour.
  const downloads = new Map<string, { version: string; url: string; bytes: number | null }>();
  const admin = supabaseAdmin();
  for (const org of orgs) {
    try {
      const release = await newestCoveredRelease(admin, org.id);
      if (!release) continue;
      const { data: file } = await admin.from("releases").select("file_path").eq("id", release.id).single();
      const { data: link } = await admin.storage
        .from("releases")
        .createSignedUrl(file!.file_path as string, 3600, { download: true });
      if (link) downloads.set(org.id, { version: release.version, url: link.signedUrl, bytes: release.file_bytes ?? null });
    } catch (e) {
      console.error(`account page: no download for ${org.id}`, e);
    }
  }

  return (
    <div className="space-y-10">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <p className="text-muted">
          Signed in as <strong className="text-foreground">{user.email}</strong>
        </p>
        <form action={signOut}>
          <button type="submit" className="text-sm text-accent underline">
            Sign out
          </button>
        </form>
      </div>

      {orgs.length === 0 && (
        <div className="max-w-2xl rounded-lg border border-line bg-surface p-6 leading-7">
          <p>No licences are linked to {user.email}.</p>
          <p className="mt-2 text-muted">
            Your account shows the licences bought with this email address. If you bought with a different one, sign out
            and sign in with that. Otherwise email{" "}
            <a className="text-accent underline" href={`mailto:${EMAIL.support}`}>
              {EMAIL.support}
            </a>
            .
          </p>
          <div className="mt-4">
            <ButtonLink href="/pricing">See pricing</ButtonLink>
          </div>
        </div>
      )}

      {orgs.map((org) => {
        const active = org.licenses.filter((l) => l.status === "active");
        const seats = active.flatMap((l) => l.license_seats).filter((s) => s.status === "active");
        seats.sort((a, b) => a.created_at.localeCompare(b.created_at));
        const coveredUntil = org.maintenance_periods.map((p) => p.ends_at).sort().at(-1) ?? null;
        const renewal = org.maintenance_subscriptions.find((s) => !["canceled", "incomplete_expired"].includes(s.status));
        const isAdmin = org.memberships.some((m) => m.user_id === user.id && ["owner", "admin"].includes(m.role));

        return (
          <section key={org.id} className="rounded-xl border border-line bg-surface p-5 sm:p-8">
            <h2 className="text-xl font-semibold">{org.name}</h2>
            <dl className="mt-4 grid gap-4 text-sm sm:grid-cols-3">
              <div>
                <dt className="text-muted">Seats</dt>
                <dd className="mt-1 text-lg font-semibold">{seats.length}</dd>
              </div>
              <div>
                <dt className="text-muted">Maintenance covered until</dt>
                <dd className="mt-1 text-lg font-semibold">{coveredUntil ? day(coveredUntil) : "—"}</dd>
              </div>
              <div>
                <dt className="text-muted">Renewal</dt>
                <dd className="mt-1 text-lg font-semibold">
                  {renewal?.current_period_end
                    ? renewal.cancel_at_period_end
                      ? `Ends ${day(renewal.current_period_end)}`
                      : `${day(renewal.current_period_end)}, ${renewal.quantity} seat${renewal.quantity === 1 ? "" : "s"}`
                    : "—"}
                </dd>
              </div>
            </dl>

            {/* Always shown, so there is never a licence with no way to get the program. */}
            <div className="mt-6 rounded-lg border border-line bg-background px-4 py-4">
              <h3 className="font-semibold">Download</h3>
              {downloads.has(org.id) ? (
                <div className="mt-3 flex flex-wrap items-center gap-4">
                  <a
                    href={downloads.get(org.id)!.url}
                    className="inline-flex h-10 items-center justify-center rounded-md bg-accent px-4 text-sm font-semibold text-accent-ink hover:opacity-90"
                  >
                    Download Architecture 4D {downloads.get(org.id)!.version}
                  </a>
                  <span className="text-sm text-muted">
                    Windows 10 or 11, 64-bit
                    {downloads.get(org.id)!.bytes ? ` · ${Math.round(downloads.get(org.id)!.bytes! / 1048576)} MB` : ""}. Once
                    installed, Help ▸ Check for Updates keeps it current.
                  </span>
                </div>
              ) : (
                <p className="mt-2 text-sm leading-6 text-muted">
                  The installer isn&apos;t published yet. It will appear here, ready to download, as soon as the first
                  version is released. Need it sooner? Email{" "}
                  <a className="text-accent underline" href={`mailto:${EMAIL.support}`}>
                    {EMAIL.support}
                  </a>
                  .
                </p>
              )}
            </div>

            <h3 className="mt-8 font-semibold">Licence keys</h3>
            <ol className="mt-3 space-y-2">
              {seats.map((s, i) => {
                const on = s.activations.filter((a) => !a.deactivated_at);
                return (
                  <li key={s.id} className="rounded-lg border border-line bg-background px-4 py-3">
                    <div className="flex flex-wrap items-baseline gap-x-4 gap-y-1">
                      <span className="w-14 shrink-0 text-sm text-muted">Seat {i + 1}</span>
                      <code className="break-all font-mono select-all">{s.license_key}</code>
                    </div>
                    <p className="mt-1 text-sm text-muted">
                      {on.length === 0
                        ? "Not activated on any computer yet."
                        : `On ${on.length} of ${ACTIVATIONS_PER_SEAT} computers: ${on
                            .map((a) => `${a.machine_name ?? "unnamed"} (last seen ${day(a.last_seen_at)})`)
                            .join(", ")}`}
                    </p>
                  </li>
                );
              })}
            </ol>

            {isAdmin && seats.length > 0 && (
              <div className="mt-8 max-w-xl">
                <AddSeats orgId={org.id} existing={seats.length} renewsOn={renewal?.current_period_end ?? coveredUntil} />
              </div>
            )}
          </section>
        );
      })}
    </div>
  );
}
