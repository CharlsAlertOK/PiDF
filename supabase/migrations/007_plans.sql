-- 007 · Planes, precios de Stripe y puntos
--
-- El catálogo de precios vive en Stripe; aquí solo se guarda el identificador
-- (`price_…`) y qué significa cada plan, para que ni la web ni la app tengan
-- números escritos a mano. Los importes están en dólares (USD) porque la cuenta
-- que cobra es Tech Solutions LLC (Florida).
--
-- Los puntos se guardan por lotes: cada compra o renovación crea un lote con su
-- propia caducidad, y al gastar se consumen primero los que caducan antes. Así
-- los puntos de la suscripción no se acumulan de un mes a otro (caducan a los 30
-- días) y los comprados duran un año, sin necesidad de dos contadores.

-- ---------------------------------------------------------------- catálogo
create table if not exists public.plans
(
  code           text primary key,
  name           text not null,
  kind           text not null check (kind in ('points', 'unlimited')),
  interval       text not null check (interval in ('month', 'year', 'once')),
  points         int  not null default 0,
  price_cents    int  not null,
  currency       text not null default 'usd',
  stripe_product text,
  stripe_price   text unique,
  active         boolean not null default true,
  created_at     timestamptz not null default now()
);

comment on table public.plans is
  'Planes que se pueden comprar. stripe_price es el price_… de Stripe.';

alter table public.plans enable row level security;

drop policy if exists plans_read on public.plans;
create policy plans_read on public.plans
  for select to anon, authenticated using (true);

-- Los cinco precios creados en Stripe el 5 de diciembre de 2026.
insert into public.plans (code, name, kind, interval, points, price_cents, stripe_product, stripe_price)
values ('puntos_100_mes', 'πDF Puntos', 'points', 'month', 100, 199,
        'prod_Vkwtl0HUYHchHV', 'price_1UjQzWItT0zQfkmZGgFefNgZ'),
       ('puntos_100_ano', 'πDF Puntos (anual)', 'points', 'year', 100, 1999,
        'prod_Vkwtl0HUYHchHV', 'price_1UjQzWItT0zQfkmZxN1dYn3e'),
       ('puntos_300_unico', 'πDF Puntos sueltos', 'points', 'once', 300, 499,
        'prod_Vkwt9dvLZyQugt', 'price_1UjR02ItT0zQfkmZqRtSvF3L'),
       ('ilimitado_mes', 'πDF Ilimitado', 'unlimited', 'month', 0, 399,
        'prod_VkwucG2sq27pQM', 'price_1UjR0XItT0zQfkmZyYRZytrz'),
       ('ilimitado_ano', 'πDF Ilimitado (anual)', 'unlimited', 'year', 0, 2999,
        'prod_VkwucG2sq27pQM', 'price_1UjR0XItT0zQfkmZC10IK7L3')
on conflict (code) do update
  set name           = excluded.name,
      kind           = excluded.kind,
      interval       = excluded.interval,
      points         = excluded.points,
      price_cents    = excluded.price_cents,
      stripe_product = excluded.stripe_product,
      stripe_price   = excluded.stripe_price,
      active         = true;

-- Qué plan tiene contratado la cuenta (además de plan/status de 004).
alter table public.licenses add column if not exists plan_code text references public.plans (code);
alter table public.licenses add column if not exists stripe_customer text;
alter table public.licenses add column if not exists stripe_subscription text;

-- Los pedidos del panel se cobran en dólares de aquí en adelante.
do $$
begin
  if to_regclass('public.orders') is not null then
    alter table public.orders alter column currency set default 'USD';
  end if;
end
$$;

-- ---------------------------------------------------------------- puntos
create table if not exists public.credit_lots
(
  id          uuid primary key default gen_random_uuid(),
  account_id  uuid not null references public.accounts (id) on delete cascade,
  points      int  not null check (points > 0),
  remaining   int  not null check (remaining >= 0),
  source      text not null default 'grant' check (source in ('subscription', 'purchase', 'grant', 'refund')),
  reason      text,
  expires_at  timestamptz,
  created_at  timestamptz not null default now()
);

create index if not exists credit_lots_account_idx
  on public.credit_lots (account_id, expires_at nulls last);

alter table public.credit_lots enable row level security;

drop policy if exists credit_lots_read on public.credit_lots;
create policy credit_lots_read on public.credit_lots
  for select using (public.is_account_member(account_id));

-- Libro de movimientos: solo se añade, nunca se edita ni se borra.
create table if not exists public.credit_ledger
(
  id         bigserial primary key,
  account_id uuid not null references public.accounts (id) on delete cascade,
  delta      int  not null,
  kind       text not null check (kind in ('grant', 'spend', 'refund', 'expire')),
  reason     text,
  ref        text,
  balance    int,
  created_at timestamptz not null default now()
);

create index if not exists credit_ledger_account_idx
  on public.credit_ledger (account_id, created_at desc);

alter table public.credit_ledger enable row level security;

drop policy if exists credit_ledger_read on public.credit_ledger;
create policy credit_ledger_read on public.credit_ledger
  for select using (public.is_account_member(account_id));

create or replace function public.credit_ledger_immutable()
returns trigger
language plpgsql
as
$$
begin
  raise exception 'El libro de puntos no se puede modificar.';
end;
$$;

drop trigger if exists credit_ledger_no_update on public.credit_ledger;
create trigger credit_ledger_no_update
  before update or delete
  on public.credit_ledger
for each row
execute function public.credit_ledger_immutable();

-- --- Saldo vigente de una cuenta --------------------------------------------
create or replace function public.credit_balance(p_account uuid)
returns int
language sql
stable
security definer
set search_path = public
as
$$
select coalesce(sum(l.remaining), 0)::int
from public.credit_lots l
where l.account_id = p_account
  and l.remaining > 0
  and (l.expires_at is null or l.expires_at > now());
$$;

revoke all on function public.credit_balance(uuid) from public;
grant execute on function public.credit_balance(uuid) to authenticated;

-- --- Lo que consulta la app --------------------------------------------------
create or replace function public.my_credits()
returns table (balance int, next_expiry timestamptz, plan_code text, plan_status text, valid_until timestamptz)
language sql
stable
security definer
set search_path = public
as
$$
select public.credit_balance(m.account_id)                                     as balance,
       (select min(l.expires_at)
        from public.credit_lots l
        where l.account_id = m.account_id
          and l.remaining > 0
          and l.expires_at is not null
          and l.expires_at > now())                                            as next_expiry,
       l.plan_code,
       coalesce(l.status, 'active')                                            as plan_status,
       l.valid_until
from public.account_members m
       left join public.licenses l on l.account_id = m.account_id
where m.user_id = auth.uid()
order by (l.plan = 'pro') desc nulls last
limit 1;
$$;

revoke all on function public.my_credits() from public;
grant execute on function public.my_credits() to authenticated;

-- --- Añadir puntos -----------------------------------------------------------
-- Solo la clave de servicio (webhook de Stripe, panel) puede llamarla.
create or replace function public.grant_credits(
  p_account uuid,
  p_points int,
  p_source text default 'grant',
  p_reason text default null,
  p_expires_at timestamptz default null,
  p_ref text default null)
returns int
language plpgsql
security definer
set search_path = public
as
$$
declare
  v_balance int;
begin
  if p_points is null or p_points <= 0 then
    raise exception 'Los puntos a añadir tienen que ser positivos.';
  end if;

  insert into public.credit_lots (account_id, points, remaining, source, reason, expires_at)
  values (p_account, p_points, p_points, coalesce(p_source, 'grant'), p_reason, p_expires_at);

  v_balance := public.credit_balance(p_account);

  insert into public.credit_ledger (account_id, delta, kind, reason, ref, balance)
  values (p_account, p_points, 'grant', p_reason, p_ref, v_balance);

  return v_balance;
end;
$$;

revoke all on function public.grant_credits(uuid, int, text, text, timestamptz, text) from public;

-- --- Gastar puntos -----------------------------------------------------------
-- Una sola operación con bloqueo: dos envíos a la vez no pueden gastar el mismo
-- punto. Consume primero los lotes que caducan antes.
create or replace function public.spend_credits(
  p_account uuid,
  p_points int,
  p_reason text default null,
  p_ref text default null)
returns int
language plpgsql
security definer
set search_path = public
as
$$
declare
  v_lote     record;
  v_falta    int := p_points;
  v_balance  int;
begin
  if p_points is null or p_points <= 0 then
    raise exception 'Los puntos a gastar tienen que ser positivos.';
  end if;

  for v_lote in
    select l.id, l.remaining
    from public.credit_lots l
    where l.account_id = p_account
      and l.remaining > 0
      and (l.expires_at is null or l.expires_at > now())
    order by l.expires_at nulls last, l.created_at
    for update
    loop
      exit when v_falta <= 0;

      if v_lote.remaining >= v_falta then
        update public.credit_lots set remaining = remaining - v_falta where id = v_lote.id;
        v_falta := 0;
      else
        update public.credit_lots set remaining = 0 where id = v_lote.id;
        v_falta := v_falta - v_lote.remaining;
      end if;
    end loop;

  if v_falta > 0 then
    raise exception 'No hay puntos suficientes. Compra más en la web de πDF.' using errcode = 'P0001';
  end if;

  v_balance := public.credit_balance(p_account);

  insert into public.credit_ledger (account_id, delta, kind, reason, ref, balance)
  values (p_account, -p_points, 'spend', p_reason, p_ref, v_balance);

  return v_balance;
end;
$$;

revoke all on function public.spend_credits(uuid, int, text, text) from public;

-- --- Devolver puntos si el servidor falla -----------------------------------
create or replace function public.refund_credits(
  p_account uuid,
  p_points int,
  p_reason text default null,
  p_ref text default null)
returns int
language plpgsql
security definer
set search_path = public
as
$$
declare
  v_balance int;
begin
  insert into public.credit_lots (account_id, points, remaining, source, reason, expires_at)
  values (p_account, p_points, p_points, 'refund', p_reason, now() + interval '1 year');

  v_balance := public.credit_balance(p_account);

  insert into public.credit_ledger (account_id, delta, kind, reason, ref, balance)
  values (p_account, p_points, 'refund', p_reason, p_ref, v_balance);

  return v_balance;
end;
$$;

revoke all on function public.refund_credits(uuid, int, text, text) from public;

-- ---------------------------------------------------------------- Stripe
-- Avisos ya procesados. Stripe puede repetir un evento: sin esta tabla, un
-- reintento regalaría puntos dos veces.
create table if not exists public.stripe_events
(
  id           text primary key,
  type         text not null,
  processed_at timestamptz not null default now(),
  payload      jsonb
);

alter table public.stripe_events enable row level security;

drop policy if exists stripe_events_admin on public.stripe_events;
create policy stripe_events_admin on public.stripe_events
  for select to authenticated using (public.is_admin());
