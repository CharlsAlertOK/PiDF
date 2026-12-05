-- 009 · Permisos de las tablas nuevas
--
-- Las migraciones 007 y 008 crean tablas con `create table`, que no concede
-- permisos a nadie. En Supabase, el papel `service_role` se salta las reglas de
-- fila (RLS) pero **no** los GRANT: sin esto, las Edge Functions fallaban con
-- «permission denied for table account_members» y el panel no podía leer los
-- equipos. Las funciones `security definer` sí funcionaban porque se ejecutan
-- como su dueño (postgres), que es lo que despistaba.
--
-- RLS sigue mandando: estos permisos solo dicen «puedes tocar la tabla», y las
-- políticas deciden qué filas ve cada usuario.

-- --- Servidor (Edge Functions, panel de administración) ----------------------
grant usage on schema public to service_role;

grant all privileges on all tables in schema public to service_role;
grant all privileges on all sequences in schema public to service_role;
grant execute on all functions in schema public to service_role;

alter default privileges in schema public grant all on tables to service_role;
alter default privileges in schema public grant all on sequences to service_role;
alter default privileges in schema public grant execute on functions to service_role;

-- --- Usuarios con sesión ----------------------------------------------------
-- Con RLS activo, cada uno solo verá sus filas.
grant select, insert, update, delete on all tables in schema public to authenticated;
grant usage, select on all sequences in schema public to authenticated;
grant execute on all functions in schema public to authenticated;

-- --- Visitantes sin sesión --------------------------------------------------
-- Solo el catálogo de planes, para poder pintar los precios sin entrar.
grant select on public.plans to anon;
