-- Architecture 4D — what Supabase's own linter found in 0001, and what each one actually was.
--
-- Three findings. One was intentional, one was an oversight, and one was a leak. It is worth
-- writing down which was which, because "the linter is clean" is only worth something if the
-- noise was triaged rather than silenced.
--
--   INTENTIONAL. `public.stripe_events` has row level security on and no policy at all, which
--   the linter reports as RLS_ENABLED_NO_POLICY. That is the design: no policy means no row is
--   visible to anybody but the service role, and the webhook ledger is nobody's business but the
--   webhook's. Nothing to change.
--
--   AN OVERSIGHT. `touch_updated_at` was the one function in 0001 without `set search_path`.
--   Every other function had it. Fixed below.
--
--   A LEAK. `release_is_covered` is SECURITY DEFINER — it has to be, it reads maintenance
--   periods past the asker's row level security — and it takes the organisation id as an
--   ARGUMENT. Supabase publishes every function in `public` at /rest/v1/rpc/, so as written, an
--   anonymous stranger could ask it about any organisation whose id they had, and it would
--   answer. It would not hand over a file, but "does this firm still pay for maintenance" is not
--   a question the internet gets to ask. Fixed two ways below, because either alone is thin.

-- ---------------------------------------------------------------------------------------------
-- the oversight
-- ---------------------------------------------------------------------------------------------

create or replace function public.touch_updated_at()
returns trigger
language plpgsql
set search_path = public
as $$
begin
  new.updated_at = now();
  return new;
end;
$$;

-- ---------------------------------------------------------------------------------------------
-- the leak
-- ---------------------------------------------------------------------------------------------

-- Same rule as 0001, with a gate in front of it: you may only ask about an organisation you
-- belong to.
--
-- `auth.uid() is null` is the server's own path — the service role and the webhook carry no user,
-- and the download route has already established which organisation it is acting for. That
-- clause is only safe BECAUSE the grant below stops `anon` reaching the function at all, since
-- anon also has a null uid. The two halves are one fix and neither works without the other.
create or replace function public.release_is_covered(
  p_org_id uuid,
  p_release_id uuid,
  p_grace interval default '0 days'
)
returns boolean
language sql
stable
security definer
set search_path = public
as $$
  select
    (
      auth.uid() is null
      or exists (
        select 1 from public.memberships m
        where m.org_id = p_org_id and m.user_id = auth.uid()
      )
    )
    and (
      -- Covered if maintenance was live on the day the release was published, in ANY period.
      exists (
        select 1
        from public.releases r
        join public.maintenance_periods m on m.org_id = p_org_id
        where r.id = p_release_id
          and r.published_at >= m.starts_at
          and r.published_at < m.ends_at + p_grace
      )
      -- Or it is at or below the major version bought outright, which never lapses.
      or exists (
        select 1
        from public.releases r
        join public.licenses l on l.org_id = p_org_id and l.status = 'active'
        where r.id = p_release_id
          and r.major_version <= l.major_version
      )
    );
$$;

-- ---------------------------------------------------------------------------------------------
-- who may call what
-- ---------------------------------------------------------------------------------------------
--
-- Postgres grants EXECUTE on a new function to PUBLIC, so revoking from `anon` alone does
-- nothing: anon inherits it. Every revoke here names PUBLIC, and the grants that follow put back
-- exactly what is needed and no more.

revoke all on function public.release_is_covered(uuid, uuid, interval) from public;
grant execute on function public.release_is_covered(uuid, uuid, interval)
  to authenticated, service_role;

revoke all on function public.my_org_ids() from public;
grant execute on function public.my_org_ids() to authenticated, service_role;

revoke all on function public.is_org_admin(uuid) from public;
grant execute on function public.is_org_admin(uuid) to authenticated, service_role;

-- A trigger function, and only a trigger function. There is no caller it should ever have, so
-- nobody gets EXECUTE except the roles that own the table it hangs off. Postgres checks this
-- privilege when the trigger is CREATED rather than each time it fires, so the trigger from 0001
-- keeps working — which is asserted rather than assumed: see the sign-up check in the notes.
revoke all on function public.handle_new_user() from public;
grant execute on function public.handle_new_user() to postgres, supabase_auth_admin, service_role;
