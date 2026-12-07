-- 011 · El registro de equipos no funcionaba
--
-- `register_device` hace `insert ... on conflict (device_key) do update`, pero el
-- índice único se creó parcial (`where device_key is not null`) y PostgreSQL no
-- acepta un índice parcial en `on conflict (columna)`: devolvía
-- 42P10 «there is no unique or exclusion constraint matching the ON CONFLICT
-- specification», así que ningún equipo podía darse de alta y la app no podía
-- entrar (fallaba al continuar la sesión).
--
-- En PostgreSQL un índice único admite varios NULL, así que el predicado sobra:
-- el índice pasa a ser único a secas y el `on conflict` funciona.

drop index if exists public.devices_key_uidx;

create unique index if not exists devices_key_uidx on public.devices (device_key);
