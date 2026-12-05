-- Crea la cuenta y el miembro "owner" en cuanto se registra un usuario.
--
-- Sin esto, un usuario nuevo no tiene fila en public.accounts (falla el INSERT en
-- public.licenses con "violates foreign key constraint licenses_account_id_fkey") y
-- tampoco tiene fila en public.account_members, asi que public.my_license() le
-- devuelve "free" aunque su cuenta tenga licencia pro.
--
-- Se aplico en produccion el 2026-12-05 y se comprobo que el panel de pidf.app
-- muestra "Plan con licencia":
--   select u.email, m.role, l.plan
--   from public.account_members m
--   join auth.users u on u.id = m.user_id
--   left join public.licenses l on l.account_id = m.account_id
--   order by u.email;

create or replace function public.pidf_account_on_signup() returns trigger
language plpgsql security definer set search_path = public as $$
declare
  acc uuid;
begin
  select id into acc from public.accounts where owner_id = new.id limit 1;
  if acc is null then
    insert into public.accounts (owner_id) values (new.id) returning id into acc;
  end if;

  if not exists (
    select 1 from public.account_members where account_id = acc and user_id = new.id
  ) then
    insert into public.account_members (account_id, user_id, role)
    values (acc, new.id, 'owner');
  end if;

  return new;
end $$;

drop trigger if exists on_auth_user_created_account on auth.users;

create trigger on_auth_user_created_account
after insert on auth.users
for each row execute function public.pidf_account_on_signup();

-- Rellena las cuentas y los miembros que se quedaron sin fila antes del disparador.
insert into public.accounts (owner_id)
select u.id
from auth.users u
where not exists (select 1 from public.accounts a where a.owner_id = u.id);

insert into public.account_members (account_id, user_id, role)
select a.id, a.owner_id, 'owner'
from public.accounts a
where not exists (
  select 1 from public.account_members m
  where m.account_id = a.id and m.user_id = a.owner_id
);
