-- Activating a seat on a computer, and releasing it.
--
-- A seat is one key, and one key may run on a limited number of computers at once
-- (ACTIVATIONS_PER_SEAT in src/config/pricing.ts, passed in as p_limit, because the limit is a
-- product decision that lives with the prices). That limit is the thing that stops one purchase
-- becoming a hundred installs, so it has to hold when two computers ask at the same moment.
-- Counting in the application and then inserting would let both through; so, as with
-- fulfil_licence_purchase, the check and the insert are one function serialised on the seat.
--
-- Both functions answer with a jsonb status rather than raising, because "this key is already on
-- two computers" is an answer the desktop program shows to its user, not a failure.

create or replace function public.activate_seat(
  p_license_key  text,
  p_machine_id   text,
  p_machine_name text,
  p_os_version   text,
  p_app_version  text,
  p_limit        integer
)
returns jsonb
language plpgsql
security definer
set search_path = public
as $$
declare
  v_seat      public.license_seats%rowtype;
  v_license   public.licenses%rowtype;
  v_org_name  text;
  v_existing  public.activations%rowtype;
  v_active    integer;
  v_until     timestamptz;
  v_status    text;
  v_had_row   boolean;
begin
  select * into v_seat from public.license_seats where license_key = p_license_key;
  if not found then
    return jsonb_build_object('status', 'unknown_key');
  end if;

  perform pg_advisory_xact_lock(hashtextextended('seat:' || v_seat.id::text, 0));

  select * into v_license from public.licenses where id = v_seat.license_id;
  if v_license.status <> 'active' or v_seat.status <> 'active' then
    return jsonb_build_object('status', 'inactive');
  end if;

  select * into v_existing from public.activations
   where seat_id = v_seat.id and machine_id = p_machine_id;
  -- Kept now, because FOUND only describes the most recent statement and the count below resets it.
  v_had_row := found;

  if v_had_row and v_existing.deactivated_at is null then
    -- This computer already holds the seat: a refresh, not a new activation.
    update public.activations
       set last_seen_at = now(),
           machine_name = coalesce(p_machine_name, machine_name),
           os_version   = coalesce(p_os_version, os_version),
           app_version  = coalesce(p_app_version, app_version)
     where id = v_existing.id;
    v_status := 'active';
  else
    select count(*) into v_active from public.activations
     where seat_id = v_seat.id and deactivated_at is null;

    if v_active >= p_limit then
      return jsonb_build_object(
        'status', 'limit',
        'limit', p_limit,
        'machines', (
          select coalesce(jsonb_agg(jsonb_build_object(
                   'machine_id', a.machine_id,
                   'machine_name', a.machine_name,
                   'last_seen_at', a.last_seen_at) order by a.last_seen_at desc), '[]'::jsonb)
            from public.activations a
           where a.seat_id = v_seat.id and a.deactivated_at is null
        )
      );
    end if;

    if v_had_row then
      -- The same computer, back after being released: reuse its row (machine ids are unique per seat).
      update public.activations
         set deactivated_at = null, last_seen_at = now(),
             machine_name = p_machine_name, os_version = p_os_version, app_version = p_app_version
       where id = v_existing.id;
    else
      insert into public.activations (seat_id, machine_id, machine_name, os_version, app_version)
      values (v_seat.id, p_machine_id, p_machine_name, p_os_version, p_app_version);
    end if;
    v_status := 'activated';
  end if;

  select name into v_org_name from public.organizations where id = v_license.org_id;
  select max(ends_at) into v_until from public.maintenance_periods where org_id = v_license.org_id;

  return jsonb_build_object(
    'status', v_status,
    'seat_id', v_seat.id,
    'org_name', v_org_name,
    'major_version', v_license.major_version,
    'maintenance_until', v_until
  );
end;
$$;

-- Release a computer from a seat. Whoever holds the key may do it: holding the key is what owning
-- the seat means, and it is how somebody frees a seat from a laptop that was lost or wiped.
create or replace function public.deactivate_seat(
  p_license_key text,
  p_machine_id  text
)
returns jsonb
language plpgsql
security definer
set search_path = public
as $$
declare
  v_seat_id uuid;
  v_count   integer;
begin
  select id into v_seat_id from public.license_seats where license_key = p_license_key;
  if not found then
    return jsonb_build_object('status', 'unknown_key');
  end if;

  perform pg_advisory_xact_lock(hashtextextended('seat:' || v_seat_id::text, 0));

  update public.activations
     set deactivated_at = now()
   where seat_id = v_seat_id and machine_id = p_machine_id and deactivated_at is null;
  get diagnostics v_count = row_count;

  return jsonb_build_object('status', case when v_count > 0 then 'released' else 'not_active' end);
end;
$$;

revoke all on function public.activate_seat(text, text, text, text, text, integer) from public, anon, authenticated;
revoke all on function public.deactivate_seat(text, text) from public, anon, authenticated;
grant execute on function public.activate_seat(text, text, text, text, text, integer) to service_role;
grant execute on function public.deactivate_seat(text, text) to service_role;
