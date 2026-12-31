-- Customer accounts, and adding seats to a licence a firm already has.
--
-- A purchase is made at Stripe's checkout without signing in, so the only thing that ties a person
-- to a firm is the email address the purchase was made with. That address is recorded on the
-- organisation as `billing_email`; signing in proves control of an address (Supabase sends a code
-- to it); and `claim_my_organizations` then makes the signed-in person an owner of every firm that
-- bought with it. Nobody can claim a firm by typing its name or its email — only by reading the
-- code sent to that email.

alter table public.organizations add column if not exists billing_email text;
create index if not exists organizations_billing_email_idx on public.organizations (lower(billing_email));

-- Which checkout a seat was bought in, so the page after an "add seats" payment can show exactly
-- the keys that payment bought, however many times it is reloaded.
alter table public.license_seats add column if not exists checkout_session_id text;
create index if not exists license_seats_session_idx on public.license_seats (checkout_session_id);

-- Make the signed-in person an owner of every organisation that bought with their email.
-- Called right after sign-in. Returns how many organisations they now belong to.
create or replace function public.claim_my_organizations()
returns integer
language plpgsql
security definer
set search_path = public
as $$
declare
  v_user  uuid := auth.uid();
  v_email text := lower(auth.jwt() ->> 'email');
  v_count integer;
begin
  if v_user is null or v_email is null or v_email = '' then
    return 0;
  end if;

  -- A profile exists for every auth user (the on_auth_user_created trigger), but make sure, since
  -- the membership's foreign key depends on it.
  insert into public.profiles (id, email) values (v_user, v_email) on conflict (id) do nothing;

  insert into public.memberships (org_id, user_id, role)
  select o.id, v_user, 'owner'
    from public.organizations o
   where lower(o.billing_email) = v_email
  on conflict (org_id, user_id) do nothing;

  select count(*) into v_count from public.memberships where user_id = v_user;
  return v_count;
end;
$$;

revoke all on function public.claim_my_organizations() from public, anon;
grant execute on function public.claim_my_organizations() to authenticated;

-- Seats added to an existing licence, after a paid "add seats" checkout. As with
-- fulfil_licence_purchase: one transaction, serialised on the checkout session, and the order row
-- (unique on the session) is the record that it has happened, so the webhook and the success page
-- can both call it and only one set of seats is made.
create or replace function public.add_seats_purchase(
  p_session_id        text,
  p_payment_intent_id text,
  p_org_id            uuid,
  p_license_id        uuid,
  p_seats             integer,
  p_amount_cents      integer,
  p_currency          text,
  p_keys              text[]
)
returns boolean
language plpgsql
security definer
set search_path = public
as $$
begin
  if p_seats < 1 or coalesce(array_length(p_keys, 1), 0) <> p_seats then
    raise exception 'add_seats_purchase: % seats but % keys', p_seats, coalesce(array_length(p_keys, 1), 0);
  end if;

  perform pg_advisory_xact_lock(hashtextextended('fulfil:' || p_session_id, 0));

  if exists (select 1 from public.orders where stripe_checkout_session_id = p_session_id) then
    return false;
  end if;

  if not exists (
    select 1 from public.licenses where id = p_license_id and org_id = p_org_id and status = 'active'
  ) then
    raise exception 'add_seats_purchase: licence % is not an active licence of organisation %', p_license_id, p_org_id;
  end if;

  insert into public.license_seats (license_id, license_key, checkout_session_id)
  select p_license_id, k, p_session_id from unnest(p_keys) as k;

  insert into public.orders (
    org_id, stripe_checkout_session_id, stripe_payment_intent_id,
    kind, quantity, amount_cents, currency, status
  ) values (
    p_org_id, p_session_id, p_payment_intent_id,
    'additional_seat', p_seats, p_amount_cents, p_currency, 'paid'
  );

  return true;
end;
$$;

revoke all on function public.add_seats_purchase(text, text, uuid, uuid, integer, integer, text, text[])
  from public, anon, authenticated;
grant execute on function public.add_seats_purchase(text, text, uuid, uuid, integer, integer, text, text[])
  to service_role;
