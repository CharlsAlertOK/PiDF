-- 008 · Dispositivos y cierre de sesiones
--
-- Una cuenta puede estar abierta en todos los equipos que se quiera. Lo que sí
-- hay es una lista clara y botones para cerrar sesiones, pensados para cuando
-- alguien entra en la cuenta sin permiso:
--
--   · cerrar un equipo concreto,
--   · desde el equipo más antiguo, cerrar todos los posteriores,
--   · cerrar todos menos este.
--
-- Cada equipo se identifica con una clave propia (un GUID que genera la app y
-- guarda en su almacenamiento seguro). Al arrancar, y cada 15 minutos, la app
-- llama a `device_heartbeat`; si allí aparece revocado, borra la sesión y vuelve
-- al inicio. La Edge Function `session-revoke` cierra además los refresh tokens
-- de Supabase, así que el equipo no puede renovar la sesión ni aunque no abra la
-- app.

create table if not exists public.devices
(
  id          uuid primary key default gen_random_uuid(),
  account_id  uuid not null references public.accounts (id) on delete cascade,
  user_id     uuid not null references auth.users (id) on delete cascade,
  device_key  text,
  name        text,
  platform    text,
  app_version text,
  created_at  timestamptz not null default now(),
  last_seen_at timestamptz not null default now(),
  revoked_at  timestamptz,
  revoked_by  uuid
);

-- `devices` ya existía para el servidor de impresión en segundo plano: se le
-- añaden las columnas del control de sesiones sin tocar lo que había.
alter table public.devices add column if not exists device_key  text;
alter table public.devices add column if not exists app_version text;
alter table public.devices add column if not exists revoked_at  timestamptz;
alter table public.devices add column if not exists revoked_by  uuid;

create unique index if not exists devices_key_uidx
  on public.devices (device_key) where device_key is not null;

create index if not exists devices_account_idx on public.devices (account_id, created_at);
create index if not exists devices_user_idx on public.devices (user_id);

alter table public.devices enable row level security;

-- Se ven los equipos de la cuenta a la que perteneces.
drop policy if exists devices_read on public.devices;
create policy devices_read on public.devices
  for select using (public.is_account_member(account_id));

-- ---------------------------------------------------------------- alta
-- La app llama a esto al entrar. Devuelve el id y si el equipo está revocado
-- (para echarlo en el acto si alguien cerró su sesión desde otro sitio).
create or replace function public.register_device(
  p_key text,
  p_name text default null,
  p_platform text default null,
  p_version text default null)
returns table (device_id uuid, revoked boolean)
language plpgsql
security definer
set search_path = public
as
$$
declare
  v_account uuid;
  v_device  public.devices;
begin
  select m.account_id into v_account
  from public.account_members m
  where m.user_id = auth.uid()
  order by m.created_at
  limit 1;

  if v_account is null then
    raise exception 'La cuenta no está dada de alta.' using errcode = 'P0001';
  end if;

  insert into public.devices (account_id, user_id, device_key, name, platform, app_version)
  values (v_account, auth.uid(), p_key, p_name, p_platform, p_version)
  on conflict (device_key) do update
    set name         = coalesce(excluded.name, public.devices.name),
        platform     = coalesce(excluded.platform, public.devices.platform),
        app_version  = coalesce(excluded.app_version, public.devices.app_version),
        last_seen_at = now(),
        user_id      = auth.uid()
  returning * into v_device;

  return query select v_device.id, v_device.revoked_at is not null;
end;
$$;

revoke all on function public.register_device(text, text, text, text) from public;
grant execute on function public.register_device(text, text, text, text) to authenticated;

-- ---------------------------------------------------------------- latido
create or replace function public.device_heartbeat(p_key text)
returns table (revoked boolean, plan text, balance int)
language plpgsql
security definer
set search_path = public
as
$$
declare
  v_device public.devices;
begin
  select d.* into v_device
  from public.devices d
  where d.device_key = p_key
    and d.user_id = auth.uid();

  if v_device.id is null then
    return query select false, 'free'::text, 0;
    return;
  end if;

  if v_device.revoked_at is null then
    update public.devices set last_seen_at = now() where id = v_device.id;
  end if;

  return query
    select v_device.revoked_at is not null,
           coalesce((select l.plan from public.licenses l where l.account_id = v_device.account_id), 'free')::text,
           public.credit_balance(v_device.account_id);
end;
$$;

revoke all on function public.device_heartbeat(text) from public;
grant execute on function public.device_heartbeat(text) to authenticated;

-- ---------------------------------------------------------------- lista
create or replace function public.my_devices(p_key text default null)
returns table (id uuid, name text, platform text, app_version text,
               created_at timestamptz, last_seen_at timestamptz, revoked boolean, is_current boolean)
language sql
stable
security definer
set search_path = public
as
$$
select d.id,
       d.name,
       d.platform,
       d.app_version,
       d.created_at,
       d.last_seen_at,
       d.revoked_at is not null            as revoked,
       p_key is not null and d.device_key = p_key as is_current
from public.devices d
where d.user_id = auth.uid()
order by d.created_at;
$$;

revoke all on function public.my_devices(text) from public;
grant execute on function public.my_devices(text) to authenticated;

-- ---------------------------------------------------------------- cierres
-- Cerrar un equipo concreto.
create or replace function public.revoke_device(p_id uuid)
returns void
language plpgsql
security definer
set search_path = public
as
$$
begin
  update public.devices d
  set revoked_at = now(),
      revoked_by = auth.uid()
  where d.id = p_id
    and d.user_id = auth.uid()
    and d.revoked_at is null;

  if not found then
    raise exception 'Ese equipo no existe o no es tuyo.';
  end if;
end;
$$;

revoke all on function public.revoke_device(uuid) from public;
grant execute on function public.revoke_device(uuid) to authenticated;

-- Desde este equipo (el más antiguo que tengo delante), cerrar todos los que se
-- abrieron después: es lo que se hace cuando alguien ha entrado sin permiso.
create or replace function public.revoke_devices_after(p_key text)
returns int
language plpgsql
security definer
set search_path = public
as
$$
declare
  v_created timestamptz;
  v_count   int;
begin
  select d.created_at into v_created
  from public.devices d
  where d.device_key = p_key
    and d.user_id = auth.uid();

  if v_created is null then
    raise exception 'Este equipo no está registrado.';
  end if;

  update public.devices d
  set revoked_at = now(),
      revoked_by = auth.uid()
  where d.user_id = auth.uid()
    and d.device_key <> p_key
    and d.created_at > v_created
    and d.revoked_at is null;

  get diagnostics v_count = row_count;
  return v_count;
end;
$$;

revoke all on function public.revoke_devices_after(text) from public;
grant execute on function public.revoke_devices_after(text) to authenticated;

-- El botón de pánico: todos menos este.
create or replace function public.revoke_other_devices(p_key text)
returns int
language plpgsql
security definer
set search_path = public
as
$$
declare
  v_count int;
begin
  update public.devices d
  set revoked_at = now(),
      revoked_by = auth.uid()
  where d.user_id = auth.uid()
    and d.device_key <> p_key
    and d.revoked_at is null;

  get diagnostics v_count = row_count;
  return v_count;
end;
$$;

revoke all on function public.revoke_other_devices(text) from public;
grant execute on function public.revoke_other_devices(text) to authenticated;

-- Un equipo revocado puede volver a entrar (con su contraseña) y se le perdona
-- la revocación: si no, quedaría muerto para siempre.
create or replace function public.clear_device_revocation(p_key text)
returns void
language plpgsql
security definer
set search_path = public
as
$$
begin
  update public.devices d
  set revoked_at = null,
      revoked_by = null,
      last_seen_at = now()
  where d.device_key = p_key
    and d.user_id = auth.uid();
end;
$$;

revoke all on function public.clear_device_revocation(text) from public;
grant execute on function public.clear_device_revocation(text) to authenticated;
