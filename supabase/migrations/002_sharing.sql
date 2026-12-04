-- Compartir impresoras con otras personas.
--
-- Modelo:
--   * Cada usuario tiene SU cuenta (la que crea al entrar por primera vez), donde es
--     dueño de sus equipos e impresoras.
--   * El dueño puede invitar a otras personas por correo. Si ya tienen cuenta, entran
--     al momento; si no, la invitación queda pendiente y se aplica sola en cuanto se
--     registren con ese correo.
--   * Las impresoras NO se comparten solas: el dueño marca a quién se las da. Quien no
--     está en la lista no ve la impresora ni puede usarla.
--   * Cada miembro ve solo SUS trabajos; el dueño y los administradores ven todos.

-- --- Invitaciones -------------------------------------------------------------

create table if not exists public.account_invites
(
  id          uuid primary key default gen_random_uuid(),
  account_id  uuid not null references public.accounts (id) on delete cascade,
  email       text not null,
  role        text not null default 'member' check (role in ('admin', 'member')),
  invited_by  uuid not null default auth.uid() references auth.users (id) on delete cascade,
  created_at  timestamptz not null default now(),
  accepted_at timestamptz,
  unique (account_id, email)
);

create index if not exists account_invites_email_idx on public.account_invites (lower(email));

alter table public.account_invites enable row level security;

drop policy if exists invites_read on public.account_invites;
create policy invites_read on public.account_invites
  for select using (
    public.is_account_admin(account_id) or lower(email) = lower(auth.email())
  );

drop policy if exists invites_delete on public.account_invites;
create policy invites_delete on public.account_invites
  for delete using (
    public.is_account_admin(account_id) or lower(email) = lower(auth.email())
  );

-- --- Cuenta propia ------------------------------------------------------------

-- La cuenta «de casa» es la que el usuario posee, no la primera en la que esté metido.
-- Así, si te invitan a la cuenta de otro, sigues teniendo la tuya.
create or replace function public.ensure_account()
returns uuid
language plpgsql
security definer
set search_path = public
as $$
declare
  v_user      uuid := auth.uid();
  v_correo    text := auth.email();
  v_account   uuid;
  v_invitacion record;
begin
  if v_user is null then
    raise exception 'Hace falta iniciar sesión';
  end if;

  select a.id into v_account
  from public.accounts a
  where a.owner_id = v_user
  order by a.created_at
  limit 1;

  if v_account is null then
    insert into public.accounts (name, owner_id)
    values ('Mi cuenta', v_user)
    returning id into v_account;

    insert into public.account_members (account_id, user_id, role)
    values (v_account, v_user, 'owner')
    on conflict do nothing;
  end if;

  -- Invitaciones pendientes para este correo: se aplican al entrar.
  if v_correo is not null then
    for v_invitacion in
      select * from public.account_invites i
      where lower(i.email) = lower(v_correo) and i.accepted_at is null
    loop
      insert into public.account_members (account_id, user_id, role)
      values (v_invitacion.account_id, v_user, v_invitacion.role)
      on conflict do nothing;

      update public.account_invites
      set accepted_at = now()
      where id = v_invitacion.id;
    end loop;
  end if;

  return v_account;
end;
$$;

revoke all on function public.ensure_account() from anon;
grant execute on function public.ensure_account() to authenticated;

-- --- Personas -----------------------------------------------------------------

-- Miembros de la cuenta propia, con su correo y su rol.
create or replace function public.list_members()
returns table (user_id uuid, email text, role text, joined_at timestamptz, is_me boolean)
language sql
security definer
set search_path = public
as $$
  select m.user_id,
         coalesce(u.email, 'desconocido')::text,
         m.role,
         m.created_at,
         m.user_id = auth.uid()
  from public.account_members m
  join public.accounts a on a.id = m.account_id
  left join auth.users u on u.id = m.user_id
  where a.owner_id = auth.uid()
  order by m.created_at;
$$;

revoke all on function public.list_members() from anon;
grant execute on function public.list_members() to authenticated;

-- Invita por correo. Devuelve 'member' si ya entró, 'pending' si tiene que registrarse.
create or replace function public.invite_member(p_email text, p_role text default 'member')
returns text
language plpgsql
security definer
set search_path = public
as $$
declare
  v_user      uuid := auth.uid();
  v_account   uuid;
  v_destino   uuid;
  v_correo    text := lower(trim(p_email));
begin
  if v_user is null then
    raise exception 'Hace falta iniciar sesión';
  end if;

  if v_correo is null or v_correo = '' or position('@' in v_correo) = 0 then
    raise exception 'Ese correo no parece válido';
  end if;

  if p_role not in ('admin', 'member') then
    raise exception 'Rol no válido';
  end if;

  v_account := public.ensure_account();

  if not public.is_account_admin(v_account) then
    raise exception 'Solo el dueño de la cuenta puede invitar';
  end if;

  select u.id into v_destino from auth.users u where lower(u.email) = v_correo limit 1;

  if v_destino is not null then
    if v_destino = v_user then
      raise exception 'Ya estás en tu propia cuenta';
    end if;

    insert into public.account_members (account_id, user_id, role)
    values (v_account, v_destino, p_role)
    on conflict (account_id, user_id) do update set role = excluded.role;

    return 'member';
  end if;

  insert into public.account_invites (account_id, email, role, invited_by)
  values (v_account, v_correo, p_role, v_user)
  on conflict (account_id, email) do update set role = excluded.role, accepted_at = null;

  return 'pending';
end;
$$;

revoke all on function public.invite_member(text, text) from anon;
grant execute on function public.invite_member(text, text) to authenticated;

-- Quita a una persona de la cuenta propia (nunca al dueño).
create or replace function public.revoke_member(p_user uuid)
returns boolean
language plpgsql
security definer
set search_path = public
as $$
declare
  v_account uuid := public.ensure_account();
begin
  if not public.is_account_admin(v_account) then
    raise exception 'Solo el dueño de la cuenta puede quitar miembros';
  end if;

  if exists (select 1 from public.accounts a where a.id = v_account and a.owner_id = p_user) then
    raise exception 'El dueño de la cuenta no se puede quitar';
  end if;

  delete from public.account_members
  where account_id = v_account and user_id = p_user;

  delete from public.account_invites
  where account_id = v_account and lower(email) = lower((select u.email from auth.users u where u.id = p_user));

  return true;
end;
$$;

revoke all on function public.revoke_member(uuid) from anon;
grant execute on function public.revoke_member(uuid) to authenticated;

-- Cuentas a las que pertenece el usuario (la suya y las que le comparten).
create or replace function public.list_accounts()
returns table (account_id uuid, name text, role text, is_mine boolean, printer_count bigint)
language sql
security definer
set search_path = public
as $$
  select a.id,
         a.name,
         m.role,
         a.owner_id = auth.uid(),
         (select count(*) from public.printers p where p.account_id = a.id)
  from public.account_members m
  join public.accounts a on a.id = m.account_id
  where m.user_id = auth.uid()
  order by (a.owner_id = auth.uid()) desc, a.created_at;
$$;

revoke all on function public.list_accounts() from anon;
grant execute on function public.list_accounts() to authenticated;

-- --- Qué impresoras ve cada uno -----------------------------------------------

-- Ojo: si la política de `printers` consultara `printer_shares` y la de
-- `printer_shares` consultara `printers`, PostgreSQL detectaría una recursión
-- infinita. Por eso la comprobación vive en una función SECURITY DEFINER.
create or replace function public.can_use_printer(p_printer uuid)
returns boolean
language sql
security definer
set search_path = public
stable
as $$
  select exists (
    select 1
    from public.printers p
    where p.id = p_printer
      and (
        public.is_account_admin(p.account_id)
        or exists (
          select 1 from public.printer_shares s
          where s.printer_id = p.id and s.user_id = auth.uid()
        )
      )
  );
$$;

revoke all on function public.can_use_printer(uuid) from anon;
grant execute on function public.can_use_printer(uuid) to authenticated;

drop policy if exists printers_read on public.printers;
create policy printers_read on public.printers
  for select using (public.can_use_printer(id));

-- Ojo: `for all` incluye SELECT y anularía la política de arriba, así que cada
-- operación va por separado. Solo el dueño (o un administrador) toca las impresoras.
drop policy if exists printers_write on public.printers;
drop policy if exists printers_insert on public.printers;
create policy printers_insert on public.printers
  for insert with check (public.is_account_admin(account_id));

drop policy if exists printers_update on public.printers;
create policy printers_update on public.printers
  for update using (public.is_account_admin(account_id))
  with check (public.is_account_admin(account_id));

drop policy if exists printers_delete on public.printers;
create policy printers_delete on public.printers
  for delete using (public.is_account_admin(account_id));

-- Compartir o dejar de compartir una impresora con una persona.
create or replace function public.set_printer_share(p_printer uuid, p_user uuid, p_shared boolean)
returns boolean
language plpgsql
security definer
set search_path = public
as $$
declare
  v_account uuid;
begin
  select p.account_id into v_account from public.printers p where p.id = p_printer;

  if v_account is null then
    raise exception 'Esa impresora no existe';
  end if;

  if not public.is_account_admin(v_account) then
    raise exception 'Solo el dueño de la cuenta comparte sus impresoras';
  end if;

  if p_shared then
    insert into public.printer_shares (printer_id, user_id)
    values (p_printer, p_user)
    on conflict do nothing;
  else
    delete from public.printer_shares where printer_id = p_printer and user_id = p_user;
  end if;

  return true;
end;
$$;

revoke all on function public.set_printer_share(uuid, uuid, boolean) from anon;
grant execute on function public.set_printer_share(uuid, uuid, boolean) to authenticated;

-- --- Privacidad de los trabajos -----------------------------------------------

-- Un miembro ve solo lo que ha enviado él; el dueño y los administradores ven todo.
drop policy if exists jobs_read on public.print_jobs;
create policy jobs_read on public.print_jobs
  for select using (
    public.is_account_admin(account_id) or created_by = auth.uid()
  );

drop policy if exists jobs_update on public.print_jobs;
create policy jobs_update on public.print_jobs
  for update using (
    public.is_account_admin(account_id) or created_by = auth.uid()
  )
  with check (
    public.is_account_admin(account_id) or created_by = auth.uid()
  );
