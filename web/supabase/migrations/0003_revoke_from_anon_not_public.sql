-- The revokes in 0002 did nothing, and the reason is worth a file of its own.
--
-- 0002 said `revoke all on function ... from public`, on the ordinary Postgres understanding that
-- a new function is granted to PUBLIC and that anonymous callers reach it that way. Checked
-- afterwards with `has_function_privilege('anon', ...)`, every one of them still came back TRUE.
--
-- Supabase does not rely on the PUBLIC grant. It sets
--
--     alter default privileges in schema public grant all on functions
--       to postgres, anon, authenticated, service_role;
--
-- so every function created in `public` gets a DIRECT grant to `anon`. Revoking PUBLIC takes away
-- a grant that was never the one carrying the privilege, and the linter stays quiet about it
-- because the function is, in fact, still callable. The revoke has to name the role.
--
-- The general lesson, and the reason this is a migration rather than an edit to 0002: a privilege
-- change that is not read back is a privilege change that might not have happened. "The migration
-- succeeded" only says the statements ran.

revoke all on function public.release_is_covered(uuid, uuid, interval) from anon;
revoke all on function public.my_org_ids() from anon;
revoke all on function public.is_org_admin(uuid) from anon;

-- A trigger function has no caller. Neither role gets it.
revoke all on function public.handle_new_user() from anon, authenticated;

-- And stop the default privileges handing it straight back to the next function added here.
-- Functions this site adds later are server-side rules; any that a browser is meant to call will
-- be granted deliberately, by name, in the migration that creates it.
alter default privileges in schema public revoke execute on functions from anon;
