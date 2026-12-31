-- Turning a paid Stripe checkout into a licence, in one transaction.
--
-- Two callers reach this for the same purchase, by design: the Stripe webhook, and the success
-- page the customer lands on (which cannot wait for the webhook, because the customer is looking
-- at it). Stripe also delivers a webhook more than once. All of them must end with ONE licence.
--
-- Doing the inserts from the application one at a time could not promise that: two callers each
-- see "no order yet", and both issue seats. So the whole of it is one function, serialised on the
-- checkout session id with a transaction-scoped advisory lock, and the order row — unique on the
-- session id — is the record that it has happened.
--
-- The keys come IN as an argument rather than being generated here, because the key format and
-- its check character live in src/lib/license-key.ts beside the code that has to validate them.
-- A caller that loses the race simply has its keys thrown away unused.

create or replace function public.fulfil_licence_purchase(
  p_session_id        text,
  p_payment_intent_id text,
  p_customer_id       text,
  p_org_name          text,
  p_seats             integer,
  p_amount_cents      integer,
  p_currency          text,
  p_keys              text[],
  p_maintenance_ends  timestamptz
)
returns table (org_id uuid, license_id uuid, created boolean)
language plpgsql
security definer
set search_path = public
as $$
declare
  v_org     uuid;
  v_license uuid;
begin
  if p_seats < 1 or coalesce(array_length(p_keys, 1), 0) <> p_seats then
    raise exception 'fulfil_licence_purchase: % seats but % keys', p_seats, coalesce(array_length(p_keys, 1), 0);
  end if;

  perform pg_advisory_xact_lock(hashtextextended('fulfil:' || p_session_id, 0));

  -- Already done: hand back what was made the first time.
  select o.org_id into v_org from public.orders o where o.stripe_checkout_session_id = p_session_id;
  if found then
    select l.id into v_license
      from public.licenses l
     where l.org_id = v_org
     order by l.purchased_at desc
     limit 1;
    return query select v_org, v_license, false;
    return;
  end if;

  -- The firm. A Stripe customer that has bought before is the same organisation.
  select o.id into v_org from public.organizations o where o.stripe_customer_id = p_customer_id;
  if not found then
    insert into public.organizations (name, stripe_customer_id)
    values (coalesce(nullif(trim(p_org_name), ''), 'Unnamed organisation'), p_customer_id)
    returning id into v_org;
  end if;

  insert into public.licenses (org_id) values (v_org) returning id into v_license;

  insert into public.license_seats (license_id, license_key)
  select v_license, k from unnest(p_keys) as k;

  insert into public.orders (
    org_id, stripe_checkout_session_id, stripe_payment_intent_id,
    kind, quantity, amount_cents, currency, status
  ) values (
    v_org, p_session_id, p_payment_intent_id,
    'licence', p_seats, p_amount_cents, p_currency, 'paid'
  );

  -- The first year of maintenance comes with the licence, so it is a covered period from today.
  -- It has no invoice of its own; the renewals that follow each bring theirs.
  insert into public.maintenance_periods (org_id, starts_at, ends_at, seats)
  values (v_org, now(), p_maintenance_ends, p_seats);

  return query select v_org, v_license, true;
end;
$$;

-- Server-side only. The service role calls it; no browser ever should, because it mints seats.
revoke all on function public.fulfil_licence_purchase(text, text, text, text, integer, integer, text, text[], timestamptz)
  from public, anon, authenticated;
grant execute on function public.fulfil_licence_purchase(text, text, text, text, integer, integer, text, text[], timestamptz)
  to service_role;
