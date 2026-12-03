-- =============================================================================
-- πDF · nube de impresión remota
-- Esquema, seguridad (RLS), cola de trabajos y retención de 30 días.
--
-- Cómo aplicarlo: pegar este archivo entero en el editor SQL de Supabase y
-- ejecutarlo. Es idempotente: se puede volver a ejecutar sin romper nada.
-- =============================================================================

create extension if not exists "pgcrypto";

-- --- Tipos -------------------------------------------------------------------

do $$
begin
  if not exists (select 1 from pg_type where typname = 'print_job_status') then
    create type public.print_job_status as enum
    (
      'pending',    -- en cola; se imprimirá cuando haya un equipo disponible
      'claimed',    -- un equipo lo ha tomado
      'printing',   -- se está enviando a la impresora
      'printed',    -- impreso
      'cancelled'   -- cancelado por el usuario
    );
  end if;
end
$$;

-- --- Cuentas y miembros ------------------------------------------------------

create table if not exists public.accounts
(
  id          uuid primary key default gen_random_uuid(),
  name        text not null default 'Mi cuenta',
  owner_id    uuid not null references auth.users (id) on delete cascade,
  created_at  timestamptz not null default now()
);

create table if not exists public.account_members
(
  account_id  uuid not null references public.accounts (id) on delete cascade,
  user_id     uuid not null references auth.users (id) on delete cascade,
  role        text not null default 'member' check (role in ('owner', 'admin', 'member')),
  created_at  timestamptz not null default now(),
  primary key (account_id, user_id)
);

-- --- Dispositivos e impresoras ----------------------------------------------

create table if not exists public.devices
(
  id               uuid primary key default gen_random_uuid(),
  account_id       uuid not null references public.accounts (id) on delete cascade,
  user_id          uuid not null references auth.users (id) on delete cascade,
  name             text not null,
  platform         text not null default 'windows',
  is_print_server  boolean not null default false,
  last_seen_at     timestamptz,
  created_at       timestamptz not null default now()
);

create index if not exists devices_account_idx on public.devices (account_id);

create table if not exists public.printers
(
  id          uuid primary key default gen_random_uuid(),
  account_id  uuid not null references public.accounts (id) on delete cascade,
  device_id   uuid not null references public.devices (id) on delete cascade,
  name        text not null,
  is_label    boolean not null default false,
  label_size  text,
  created_at  timestamptz not null default now(),
  unique (device_id, name)
);

create index if not exists printers_account_idx on public.printers (account_id);

-- Impresoras compartidas con usuarios concretos de la cuenta.
create table if not exists public.printer_shares
(
  printer_id  uuid not null references public.printers (id) on delete cascade,
  user_id     uuid not null references auth.users (id) on delete cascade,
  created_at  timestamptz not null default now(),
  primary key (printer_id, user_id)
);

-- --- Trabajos ----------------------------------------------------------------

create table if not exists public.print_jobs
(
  id              uuid primary key default gen_random_uuid(),
  account_id      uuid not null references public.accounts (id) on delete cascade,
  device_id       uuid references public.devices (id) on delete set null,
  printer_id      uuid references public.printers (id) on delete set null,
  printer_name    text,
  file_name       text not null,
  storage_path    text not null,
  size_bytes      bigint not null default 0,
  sha256          text,
  copies          integer not null default 1 check (copies between 1 and 99),
  paper_size      text,
  is_label        boolean not null default false,
  status          public.print_job_status not null default 'pending',
  attempts        integer not null default 0,
  last_error      text,
  next_attempt_at timestamptz,
  claimed_at      timestamptz,
  printed_at      timestamptz,
  file_deleted    boolean not null default false,
  created_by      uuid not null default auth.uid(),
  created_at      timestamptz not null default now(),
  expires_at      timestamptz not null default now() + interval '30 days'
);

create index if not exists print_jobs_account_created_idx
  on public.print_jobs (account_id, created_at desc);

create index if not exists print_jobs_queue_idx
  on public.print_jobs (device_id, status, next_attempt_at);

-- Traza de lo que le va pasando a cada trabajo (auditoría).
create table if not exists public.job_events
(
  id          bigserial primary key,
  job_id      uuid not null references public.print_jobs (id) on delete cascade,
  status      public.print_job_status,
  detail      text,
  actor       uuid default auth.uid(),
  created_at  timestamptz not null default now()
);

create index if not exists job_events_job_idx on public.job_events (job_id, created_at);

-- --- Utilidades --------------------------------------------------------------

create or replace function public.is_account_member(p_account uuid)
returns boolean
language sql
stable
security definer
set search_path = public
as $$
  select exists
  (
    select 1
    from public.account_members m
    where m.account_id = p_account
      and m.user_id = auth.uid()
  );
$$;

create or replace function public.is_account_admin(p_account uuid)
returns boolean
language sql
stable
security definer
set search_path = public
as $$
  select exists
  (
    select 1
    from public.account_members m
    where m.account_id = p_account
      and m.user_id = auth.uid()
      and m.role in ('owner', 'admin')
  );
$$;

-- Devuelve la cuenta del usuario y la crea si es la primera vez que entra.
create or replace function public.ensure_account()
returns uuid
language plpgsql
security definer
set search_path = public
as $$
declare
  v_user    uuid := auth.uid();
  v_account uuid;
begin
  if v_user is null then
    raise exception 'Hace falta iniciar sesión';
  end if;

  select m.account_id into v_account
  from public.account_members m
  where m.user_id = v_user
  order by m.created_at
  limit 1;

  if v_account is not null then
    return v_account;
  end if;

  insert into public.accounts (name, owner_id)
  values ('Mi cuenta', v_user)
  returning id into v_account;

  insert into public.account_members (account_id, user_id, role)
  values (v_account, v_user, 'owner');

  return v_account;
end;
$$;

-- Reclama el siguiente trabajo de forma atómica.
-- SKIP LOCKED evita que dos equipos impriman el mismo documento.
-- Si un equipo se apagó a mitad, su arriendo caduca y el trabajo vuelve a la cola:
-- nunca se marca como fallido.
create or replace function public.claim_print_job(p_device_id uuid)
returns setof public.print_jobs
language plpgsql
security definer
set search_path = public
as $$
declare
  v_job     public.print_jobs;
  v_account uuid;
begin
  if auth.uid() is null then
    raise exception 'Hace falta iniciar sesión';
  end if;

  -- El dispositivo debe ser del usuario, y solo se pueden reclamar trabajos de SU
  -- cuenta. Sin esta comprobación, la función (que se salta RLS) podría tomar
  -- documentos de otras cuentas.
  select d.account_id into v_account
  from public.devices d
  where d.id = p_device_id
    and d.user_id = auth.uid();

  if v_account is null then
    raise exception 'Ese dispositivo no es tuyo';
  end if;

  -- Arriendos abandonados: vuelven a estar disponibles.
  update public.print_jobs j
  set status = 'pending',
      claimed_at = null,
      next_attempt_at = now()
  where j.account_id = v_account
    and j.status in ('claimed', 'printing')
    and j.claimed_at is not null
    and j.claimed_at < now() - interval '10 minutes';

  select * into v_job
  from public.print_jobs j
  where j.account_id = v_account
    and j.status = 'pending'
    and (j.device_id is null or j.device_id = p_device_id)
    and (j.next_attempt_at is null or j.next_attempt_at <= now())
  order by j.created_at
  limit 1
  for update skip locked;

  if v_job.id is null then
    return;
  end if;

  update public.print_jobs
  set status = 'claimed',
      claimed_at = now(),
      device_id = p_device_id
  where id = v_job.id;

  insert into public.job_events (job_id, status, detail)
  values (v_job.id, 'claimed', 'Tomado por el dispositivo ' || p_device_id::text);

  return query
  select * from public.print_jobs where id = v_job.id;
end;
$$;

-- Registra o actualiza un dispositivo del usuario en su cuenta.
create or replace function public.register_device(p_name text, p_platform text)
returns uuid
language plpgsql
security definer
set search_path = public
as $$
declare
  v_user    uuid := auth.uid();
  v_account uuid;
  v_device  uuid;
begin
  if v_user is null then
    raise exception 'Hace falta iniciar sesión';
  end if;

  v_account := public.ensure_account();

  select d.id into v_device
  from public.devices d
  where d.account_id = v_account
    and d.user_id = v_user
    and d.name = p_name
    and d.platform = p_platform
  limit 1;

  if v_device is null then
    insert into public.devices (account_id, user_id, name, platform, last_seen_at)
    values (v_account, v_user, p_name, p_platform, now())
    returning id into v_device;
  else
    update public.devices set last_seen_at = now() where id = v_device;
  end if;

  return v_device;
end;
$$;

-- Borra los trabajos caducados y sus metadatos. El archivo del bucket lo elimina
-- la aplicación servidor o la tarea programada (ver docs/nube.md).
create or replace function public.purge_expired_jobs()
returns integer
language plpgsql
security definer
set search_path = public
as $$
declare
  v_count integer;
begin
  with borrados as (
    delete from public.print_jobs
    where expires_at < now()
    returning 1
  )
  select count(*) into v_count from borrados;

  return v_count;
end;
$$;

-- --- Seguridad a nivel de fila ----------------------------------------------

alter table public.accounts        enable row level security;
alter table public.account_members enable row level security;
alter table public.devices         enable row level security;
alter table public.printers        enable row level security;
alter table public.printer_shares  enable row level security;
alter table public.print_jobs      enable row level security;
alter table public.job_events      enable row level security;

drop policy if exists accounts_read on public.accounts;
create policy accounts_read on public.accounts
  for select using (public.is_account_member(id));

drop policy if exists accounts_update on public.accounts;
create policy accounts_update on public.accounts
  for update using (public.is_account_admin(id));

drop policy if exists members_read on public.account_members;
create policy members_read on public.account_members
  for select using (public.is_account_member(account_id));

drop policy if exists members_manage on public.account_members;
create policy members_manage on public.account_members
  for all using (public.is_account_admin(account_id))
  with check (public.is_account_admin(account_id));

drop policy if exists devices_read on public.devices;
create policy devices_read on public.devices
  for select using (public.is_account_member(account_id));

drop policy if exists devices_write on public.devices;
create policy devices_write on public.devices
  for all using (public.is_account_member(account_id) and user_id = auth.uid())
  with check (public.is_account_member(account_id) and user_id = auth.uid());

drop policy if exists printers_read on public.printers;
create policy printers_read on public.printers
  for select using (public.is_account_member(account_id));

drop policy if exists printers_write on public.printers;
create policy printers_write on public.printers
  for all using (public.is_account_member(account_id))
  with check (public.is_account_member(account_id));

drop policy if exists shares_read on public.printer_shares;
create policy shares_read on public.printer_shares
  for select using (exists (
    select 1 from public.printers p
    where p.id = printer_id and public.is_account_member(p.account_id)
  ));

drop policy if exists shares_manage on public.printer_shares;
create policy shares_manage on public.printer_shares
  for all using (exists (
    select 1 from public.printers p
    where p.id = printer_id and public.is_account_admin(p.account_id)
  ))
  with check (exists (
    select 1 from public.printers p
    where p.id = printer_id and public.is_account_admin(p.account_id)
  ));

drop policy if exists jobs_read on public.print_jobs;
create policy jobs_read on public.print_jobs
  for select using (public.is_account_member(account_id));

-- Cualquier miembro puede enviar a imprimir; solo se puede crear en su cuenta
-- y el autor queda registrado.
drop policy if exists jobs_insert on public.print_jobs;
create policy jobs_insert on public.print_jobs
  for insert with check (public.is_account_member(account_id) and created_by = auth.uid());

-- Los equipos actualizan el estado de los trabajos de su cuenta.
drop policy if exists jobs_update on public.print_jobs;
create policy jobs_update on public.print_jobs
  for update using (public.is_account_member(account_id))
  with check (public.is_account_member(account_id));

-- Cancelar y borrar: el autor o un administrador de la cuenta.
drop policy if exists jobs_delete on public.print_jobs;
create policy jobs_delete on public.print_jobs
  for delete using (created_by = auth.uid() or public.is_account_admin(account_id));

drop policy if exists events_read on public.job_events;
create policy events_read on public.job_events
  for select using (exists (
    select 1 from public.print_jobs j
    where j.id = job_id and public.is_account_member(j.account_id)
  ));

drop policy if exists events_insert on public.job_events;
create policy events_insert on public.job_events
  for insert with check (exists (
    select 1 from public.print_jobs j
    where j.id = job_id and public.is_account_member(j.account_id)
  ));

-- --- Almacenamiento ----------------------------------------------------------

-- Bucket privado. Los archivos viven en {account_id}/{job_id}/archivo.pdf
insert into storage.buckets (id, name, public, file_size_limit, allowed_mime_types)
values ('print-jobs', 'print-jobs', false, 104857600, array['application/pdf'])
on conflict (id) do nothing;

drop policy if exists print_jobs_files_read on storage.objects;
create policy print_jobs_files_read on storage.objects
  for select using (
    bucket_id = 'print-jobs'
    and public.is_account_member(((storage.foldername(name))[1])::uuid)
  );

drop policy if exists print_jobs_files_insert on storage.objects;
create policy print_jobs_files_insert on storage.objects
  for insert with check (
    bucket_id = 'print-jobs'
    and public.is_account_member(((storage.foldername(name))[1])::uuid)
  );

drop policy if exists print_jobs_files_delete on storage.objects;
create policy print_jobs_files_delete on storage.objects
  for delete using (
    bucket_id = 'print-jobs'
    and public.is_account_member(((storage.foldername(name))[1])::uuid)
  );

-- --- Permisos para la API ----------------------------------------------------

-- Los clientes entran con el rol "authenticated" (usuario con sesión). El rol
-- "anon" no recibe ningún permiso: sin iniciar sesión no se puede leer ni
-- escribir nada, aunque alguien tenga la clave pública.
grant usage on schema public to authenticated;

grant select, insert, update, delete on public.accounts        to authenticated;
grant select, insert, update, delete on public.account_members to authenticated;
grant select, insert, update, delete on public.devices         to authenticated;
grant select, insert, update, delete on public.printers        to authenticated;
grant select, insert, update, delete on public.printer_shares  to authenticated;
grant select, insert, update, delete on public.print_jobs      to authenticated;
grant select, insert                on public.job_events      to authenticated;
grant usage, select on all sequences in schema public to authenticated;

revoke all on public.accounts        from anon;
revoke all on public.account_members from anon;
revoke all on public.devices         from anon;
revoke all on public.printers        from anon;
revoke all on public.printer_shares  from anon;
revoke all on public.print_jobs      from anon;
revoke all on public.job_events      from anon;

-- Las funciones se ejecutan con permisos del propietario y comprueban la sesión
-- por dentro; aun así se limita quién puede llamarlas.
revoke all on function public.ensure_account() from anon;
revoke all on function public.claim_print_job(uuid) from anon;
revoke all on function public.register_device(text, text) from anon;
revoke all on function public.purge_expired_jobs() from anon, authenticated;
grant execute on function public.ensure_account() to authenticated;
grant execute on function public.claim_print_job(uuid) to authenticated;
grant execute on function public.register_device(text, text) to authenticated;
grant execute on function public.is_account_member(uuid) to authenticated;
grant execute on function public.is_account_admin(uuid) to authenticated;
