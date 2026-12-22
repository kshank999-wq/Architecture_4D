-- Suggestions, problem reports and questions sent from the desktop program's Help ▸ Suggest a Feature and
-- Help ▸ Report a Problem.
--
-- Each is tied to the seat it came from, so the endpoint refuses anything without a real licence key and a run of
-- reports from one office can be read together. The customer may leave an email for an answer; nothing from
-- their project is sent. Status is for whoever reads them: new, read, planned, done or declined.
--
-- Only the server writes and reads them, with the service role. Row level security is on with no policies, and
-- the table is revoked from the browser roles by name, as 0003 explains is necessary on Supabase.

create table public.feedback (
  id          uuid primary key default gen_random_uuid(),
  created_at  timestamptz not null default now(),
  seat_id     uuid not null references public.license_seats (id) on delete cascade,
  kind        text not null check (kind in ('suggestion', 'problem', 'question')),
  title       text not null check (char_length(title) between 1 and 200),
  body        text not null check (char_length(body) between 1 and 10000),
  email       text check (email is null or char_length(email) <= 254),
  app_version text,
  windows     text,
  status      text not null default 'new' check (status in ('new', 'read', 'planned', 'done', 'declined'))
);

create index feedback_new_idx on public.feedback (created_at desc) where status = 'new';
create index feedback_seat_idx on public.feedback (seat_id, created_at desc);

alter table public.feedback enable row level security;
revoke all on table public.feedback from anon, authenticated;
