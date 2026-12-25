-- Graphics reports sent from the desktop program's GRAPHICSCHECK command.
--
-- The program checks, on a customer's own graphics card, that frames shown straight from the card match frames
-- read back, and times both. The automatic checks only ever run on Windows' software Direct3D, so these reports
-- are the only word there is on real cards and drivers. Sending one is the customer's choice, asked each time.
--
-- A report says the card, the driver's Windows version and what matched; it holds nothing about the person or
-- their drawings. It is tied to the seat it came from so a run of failures on one office's machines can be
-- followed up, and so the endpoint can refuse anything without a real licence key.
--
-- Only the server writes and reads them, with the service role. Row level security is on with no policies, and
-- the table is revoked from the browser roles by name, as 0003 explains is necessary on Supabase.

create table public.graphics_reports (
  id          uuid primary key default gen_random_uuid(),
  created_at  timestamptz not null default now(),
  seat_id     uuid not null references public.license_seats (id) on delete cascade,
  app_version text,
  adapter     text,
  windows     text,
  passed      boolean not null,
  report      text not null check (char_length(report) <= 20000)
);

create index graphics_reports_seat_idx on public.graphics_reports (seat_id, created_at desc);
create index graphics_reports_failed_idx on public.graphics_reports (created_at desc) where not passed;

alter table public.graphics_reports enable row level security;
revoke all on table public.graphics_reports from anon, authenticated;
