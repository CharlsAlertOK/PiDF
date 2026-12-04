-- 004 · Licencias del servicio en la nube
--
-- El programa πDF es libre (GPL-3.0) y se puede usar entero sin pagar: abrir,
-- editar, anotar, recortar etiquetas e imprimir en el propio equipo. Lo que se
-- vende es **el servicio**: imprimir a distancia, compartir impresoras con otras
-- cuentas y usar la misma cuenta desde Windows, Android o iOS.
--
-- Por eso el candado vive aquí y no en la aplicación. Un cliente GPL se puede
-- modificar y recompilar (es legal), así que cualquier comprobación hecha en el
-- programa no protege nada. Lo que no se puede tocar es el servidor: estas
-- funciones y disparadores se ejecutan siempre, venga la petición del cliente que
-- venga.
--
-- Nada de esto rompe lo que ya funciona: las cuentas que existen hoy reciben una
-- licencia de cortesía, y las nuevas empiezan en el plan gratuito.

create table if not exists public.licenses
(
  account_id   uuid primary key references public.accounts (id) on delete cascade,
  plan         text not null default 'free' check (plan in ('free', 'pro')),
  status       text not null default 'active' check (status in ('active', 'past_due', 'cancelled')),
  valid_until  timestamptz,
  seats        int  not null default 5,
  note         text,
  created_at   timestamptz not null default now(),
  updated_at   timestamptz not null default now()
);

comment on table public.licenses is
  'Licencia del servicio en la nube por cuenta. Sin fila = plan gratuito.';

alter table public.licenses enable row level security;

-- El cliente solo puede LEER su licencia. Escribir es cosa del panel de la web
-- (con la clave de servicio) o del administrador, nunca de la app.
drop policy if exists licenses_read on public.licenses;
create policy licenses_read on public.licenses
  for select using (public.is_account_member(account_id));

-- --- ¿Esta cuenta tiene servicio activo? -------------------------------------
create or replace function public.has_premium(p_account uuid)
returns boolean
language sql
stable
security definer
set search_path = public
as
$$
select exists (
  select 1
  from public.licenses l
  where l.account_id = p_account
    and l.plan = 'pro'
    and l.status = 'active'
    and (l.valid_until is null or l.valid_until > now())
);
$$;

revoke all on function public.has_premium(uuid) from public;
grant execute on function public.has_premium(uuid) to authenticated;

-- --- Estado de la licencia de quien llama (lo que muestra la app) ------------
create or replace function public.my_license()
returns table (plan text, status text, valid_until timestamptz, seats int)
language sql
stable
security definer
set search_path = public
as
$$
select coalesce(l.plan, 'free')          as plan,
       coalesce(l.status, 'active')      as status,
       l.valid_until,
       coalesce(l.seats, 0)              as seats
from public.account_members m
       left join public.licenses l on l.account_id = m.account_id
where m.user_id = auth.uid()
order by (l.plan = 'pro') desc nulls last
limit 1;
$$;

revoke all on function public.my_license() from public;
grant execute on function public.my_license() to authenticated;

-- --- Candados ---------------------------------------------------------------
-- 1) No se puede enviar un trabajo si la cuenta no tiene servicio activo.
create or replace function public.enforce_premium_jobs()
returns trigger
language plpgsql
security definer
set search_path = public
as
$$
begin
  if not public.has_premium(new.account_id) then
    raise exception 'La impresión remota necesita una licencia activa. Actívala en la web de πDF.'
      using errcode = 'P0001';
  end if;

  return new;
end;
$$;

drop trigger if exists print_jobs_premium on public.print_jobs;
create trigger print_jobs_premium
  before insert
  on public.print_jobs
for each row
execute function public.enforce_premium_jobs();

-- 2) Tampoco se puede compartir una impresora con otra persona.
create or replace function public.enforce_premium_shares()
returns trigger
language plpgsql
security definer
set search_path = public
as
$$
declare
  v_account uuid;
begin
  select p.account_id into v_account
  from public.printers p
  where p.id = new.printer_id;

  if v_account is null or not public.has_premium(v_account) then
    raise exception 'Compartir impresoras necesita una licencia activa. Actívala en la web de πDF.'
      using errcode = 'P0001';
  end if;

  return new;
end;
$$;

drop trigger if exists printer_shares_premium on public.printer_shares;
create trigger printer_shares_premium
  before insert
  on public.printer_shares
for each row
execute function public.enforce_premium_shares();

-- --- Cortesía para lo que ya existe ----------------------------------------
insert into public.licenses (account_id, plan, status, valid_until, note)
select a.id, 'pro', 'active', now() + interval '1 year', 'Licencia de cortesía (cuenta anterior a las licencias)'
from public.accounts a
on conflict (account_id) do nothing;
