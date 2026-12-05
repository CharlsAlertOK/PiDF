-- 010 · El libro de puntos sigue siendo inmutable, pero no bloquea borrar una cuenta
--
-- El disparador de 007 impedía cualquier UPDATE o DELETE, y eso incluía la
-- cascada al borrar una cuenta (por ejemplo, si alguien pide que se borren sus
-- datos). La intención era que la aplicación no pudiera reescribir el historial,
-- no que fuera imposible limpiar.
--
-- Ahora solo la administración de la base (postgres, service_role) puede
-- modificarlo; la app, con el rol `authenticated`, sigue sin poder.

create or replace function public.credit_ledger_immutable()
returns trigger
language plpgsql
as
$$
begin
  if current_user not in ('postgres', 'service_role', 'supabase_admin', 'supabase_storage_admin') then
    raise exception 'El libro de puntos no se puede modificar.';
  end if;

  return coalesce(old, new);
end;
$$;
