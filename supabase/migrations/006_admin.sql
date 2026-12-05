-- Consola de administración de πDF: roles, pedidos, facturas, devoluciones,
-- soporte, versiones publicadas y auditoría.
--
-- Todo se apoya en RLS: el cliente nunca decide si eres admin, lo decide
-- public.is_admin(), que lee la tabla public.admins.

-- ---------------------------------------------------------------- admins

create table if not exists public.admins (
  user_id uuid primary key references auth.users(id) on delete cascade,
  note text,
  created_at timestamptz not null default now()
);

alter table public.admins enable row level security;

create or replace function public.is_admin() returns boolean
language sql stable security definer set search_path = public as $$
  select exists (select 1 from public.admins where user_id = auth.uid());
$$;

drop policy if exists "solo admin lee admins" on public.admins;
create policy "solo admin lee admins" on public.admins
  for select to authenticated using (public.is_admin());

-- ---------------------------------------------------------------- pedidos y facturas

create table if not exists public.orders (
  id uuid primary key default gen_random_uuid(),
  account_id uuid references public.accounts(id) on delete set null,
  email text not null,
  concept text not null default 'Licencia de la nube',
  amount_cents integer not null default 0,
  currency text not null default 'USD',
  status text not null default 'pending' check (status in ('pending', 'paid', 'refunded', 'cancelled')),
  invoice_number text,
  invoice_date timestamptz,
  method text,
  reference text,
  notes text,
  created_at timestamptz not null default now(),
  updated_at timestamptz not null default now()
);

create index if not exists orders_email_idx on public.orders (lower(email));
create index if not exists orders_account_idx on public.orders (account_id);

alter table public.orders enable row level security;

drop policy if exists "usuario ve sus pedidos" on public.orders;
create policy "usuario ve sus pedidos" on public.orders
  for select to authenticated
  using (
    public.is_admin()
    or account_id in (select account_id from public.account_members where user_id = auth.uid())
    or lower(email) = lower(coalesce(auth.email(), ''))
  );

drop policy if exists "admin gestiona pedidos" on public.orders;
create policy "admin gestiona pedidos" on public.orders
  for all to authenticated using (public.is_admin()) with check (public.is_admin());

-- ---------------------------------------------------------------- devoluciones

create table if not exists public.refunds (
  id uuid primary key default gen_random_uuid(),
  order_id uuid references public.orders(id) on delete cascade,
  email text,
  amount_cents integer not null default 0,
  reason text,
  status text not null default 'requested' check (status in ('requested', 'approved', 'rejected', 'done')),
  created_at timestamptz not null default now(),
  resolved_at timestamptz
);

alter table public.refunds enable row level security;

drop policy if exists "usuario ve sus devoluciones" on public.refunds;
create policy "usuario ve sus devoluciones" on public.refunds
  for select to authenticated
  using (
    public.is_admin()
    or lower(email) = lower(coalesce(auth.email(), ''))
    or order_id in (select id from public.orders o where o.account_id in
        (select account_id from public.account_members where user_id = auth.uid()))
  );

drop policy if exists "admin gestiona devoluciones" on public.refunds;
create policy "admin gestiona devoluciones" on public.refunds
  for all to authenticated using (public.is_admin()) with check (public.is_admin());

-- ---------------------------------------------------------------- soporte

create table if not exists public.tickets (
  id uuid primary key default gen_random_uuid(),
  account_id uuid references public.accounts(id) on delete set null,
  email text not null,
  subject text not null,
  body text not null,
  category text not null default 'otro' check (category in ('tecnico', 'licencia', 'factura', 'sugerencia', 'otro')),
  status text not null default 'open' check (status in ('open', 'answered', 'closed')),
  priority text not null default 'normal' check (priority in ('baja', 'normal', 'alta')),
  created_at timestamptz not null default now(),
  updated_at timestamptz not null default now()
);

create index if not exists tickets_status_idx on public.tickets (status, created_at desc);

alter table public.tickets enable row level security;

drop policy if exists "usuario ve sus tickets" on public.tickets;
create policy "usuario ve sus tickets" on public.tickets
  for select to authenticated
  using (public.is_admin() or lower(email) = lower(coalesce(auth.email(), '')));

drop policy if exists "usuario crea sus tickets" on public.tickets;
create policy "usuario crea sus tickets" on public.tickets
  for insert to authenticated
  with check (lower(email) = lower(coalesce(auth.email(), '')));

drop policy if exists "admin gestiona tickets" on public.tickets;
create policy "admin gestiona tickets" on public.tickets
  for all to authenticated using (public.is_admin()) with check (public.is_admin());

create table if not exists public.ticket_messages (
  id uuid primary key default gen_random_uuid(),
  ticket_id uuid not null references public.tickets(id) on delete cascade,
  author text not null default 'user' check (author in ('user', 'staff')),
  author_email text,
  body text not null,
  created_at timestamptz not null default now()
);

alter table public.ticket_messages enable row level security;

drop policy if exists "usuario ve los mensajes de sus tickets" on public.ticket_messages;
create policy "usuario ve los mensajes de sus tickets" on public.ticket_messages
  for select to authenticated
  using (
    public.is_admin()
    or ticket_id in (select id from public.tickets t where lower(t.email) = lower(coalesce(auth.email(), '')))
  );

drop policy if exists "usuario responde en sus tickets" on public.ticket_messages;
create policy "usuario responde en sus tickets" on public.ticket_messages
  for insert to authenticated
  with check (
    public.is_admin()
    or (
      author = 'user'
      and ticket_id in (select id from public.tickets t where lower(t.email) = lower(coalesce(auth.email(), '')))
    )
  );

-- ---------------------------------------------------------------- versiones

create table if not exists public.releases (
  id uuid primary key default gen_random_uuid(),
  version text not null,
  channel text not null default 'stable' check (channel in ('stable', 'beta')),
  notes text,
  win_x64_url text,
  win_arm64_url text,
  android_url text,
  published boolean not null default false,
  created_at timestamptz not null default now()
);

create unique index if not exists releases_version_canal_idx on public.releases (version, channel);

alter table public.releases enable row level security;

drop policy if exists "todos ven las versiones publicadas" on public.releases;
create policy "todos ven las versiones publicadas" on public.releases
  for select using (published or public.is_admin());

drop policy if exists "admin gestiona versiones" on public.releases;
create policy "admin gestiona versiones" on public.releases
  for all to authenticated using (public.is_admin()) with check (public.is_admin());

-- ---------------------------------------------------------------- auditoría

create table if not exists public.admin_audit (
  id bigserial primary key,
  admin_email text,
  action text not null,
  detail text,
  created_at timestamptz not null default now()
);

alter table public.admin_audit enable row level security;

drop policy if exists "admin lee la auditoria" on public.admin_audit;
create policy "admin lee la auditoria" on public.admin_audit
  for select to authenticated using (public.is_admin());

drop policy if exists "admin escribe la auditoria" on public.admin_audit;
create policy "admin escribe la auditoria" on public.admin_audit
  for insert to authenticated with check (public.is_admin());

-- ---------------------------------------------------------------- resumen

create or replace function public.admin_overview() returns json
language plpgsql stable security definer set search_path = public as $$
declare
  resultado json;
begin
  if not public.is_admin() then
    raise exception 'Hace falta ser administrador';
  end if;

  select json_build_object(
    'usuarios', (select count(*) from auth.users),
    'cuentas', (select count(*) from public.accounts),
    'pro', (select count(*) from public.licenses where plan = 'pro' and status = 'active'),
    'dispositivos', (select count(*) from public.devices),
    'tickets_abiertos', (select count(*) from public.tickets where status <> 'closed'),
    'pedidos_pendientes', (select count(*) from public.orders where status = 'pending'),
    'devoluciones_abiertas', (select count(*) from public.refunds where status in ('requested', 'approved')),
    'ingresos_centimos', (select coalesce(sum(amount_cents), 0) from public.orders where status = 'paid'),
    'envios', (select count(*) from public.print_jobs)
  ) into resultado;

  return resultado;
end $$;

-- ---------------------------------------------------------------- quién es admin

insert into public.admins (user_id, note)
select id, 'cuenta del dueño'
from auth.users
-- El correo del administrador se pone al aplicar esta migración y no se guarda aquí.
-- Ejemplo: where lower(email) = 'admin@tu-dominio';
where lower(email) = current_setting('pidf.admin_email', true)
on conflict (user_id) do nothing;

-- ---------------------------------------------------------------- permisos para los roles de la API
-- Sin esto, PostgREST responde «permission denied for table …» aunque las políticas RLS
-- permitan la fila. Las tablas creadas por SQL no heredan los permisos del panel.

grant usage on schema public to authenticated;
grant select, insert, update, delete on public.admins to authenticated;
grant select, insert, update, delete on public.orders to authenticated;
grant select, insert, update, delete on public.refunds to authenticated;
grant select, insert, update, delete on public.tickets to authenticated;
grant select, insert, update, delete on public.ticket_messages to authenticated;
grant select, insert, update, delete on public.releases to authenticated;
grant select on public.releases to anon;
grant select, insert on public.admin_audit to authenticated;
grant usage, select on sequence public.admin_audit_id_seq to authenticated;
grant select on public.licenses to authenticated;
