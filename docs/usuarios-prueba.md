# Usuarios de prueba

Cuentas creadas directamente en Supabase para probar el login de las apps sin depender del
correo de confirmación.

> **Las credenciales concretas no se guardan en este repositorio**, que es público. Se
> apuntan en las notas privadas del proyecto. Aquí queda solo el procedimiento, con
> `<correo>` y `<contraseña>` como marcadores.

## Cómo se crean

No se usa el registro normal porque obliga a confirmar por correo. Se insertan en
`auth.users` con `crypt()` de pgcrypto y su fila en `auth.identities`:

```sql
create extension if not exists pgcrypto with schema extensions;

do $$
declare
  datos record;
  v_id uuid;
begin
  -- Cambia la lista por los correos que quieras crear.
  for datos in select * from (values ('<correo>')) as t(correo)
  loop
    select id into v_id from auth.users where email = datos.correo;

    if v_id is null then
      v_id := gen_random_uuid();

      insert into auth.users (
        instance_id, id, aud, role, email, encrypted_password,
        email_confirmed_at, created_at, updated_at,
        raw_app_meta_data, raw_user_meta_data,
        confirmation_token, recovery_token, email_change_token_new, email_change
      ) values (
        '00000000-0000-0000-0000-000000000000', v_id, 'authenticated', 'authenticated',
        datos.correo, extensions.crypt('<contraseña>', extensions.gen_salt('bf')),
        now(), now(), now(),
        '{"provider":"email","providers":["email"]}'::jsonb, '{}'::jsonb,
        '', '', '', ''
      );

      insert into auth.identities (id, user_id, identity_data, provider, provider_id,
                                   last_sign_in_at, created_at, updated_at)
      values (gen_random_uuid(), v_id,
              json_build_object('sub', v_id::text, 'email', datos.correo, 'email_verified', true),
              'email', v_id::text, now(), now(), now());
    end if;
  end loop;
end $$;
```

Después hay que crear su cuenta y su miembro (o dejar que el disparador
`on_auth_user_created_account` lo haga) y, si toca, su licencia:

```sql
insert into public.licenses (account_id, plan, status, seats, note)
select a.id, 'pro', 'active', 5, 'usuario de prueba'
from public.accounts a join auth.users u on u.id = a.owner_id
where u.email = '<correo>'
on conflict (account_id) do update set plan = 'pro', status = 'active';
```

Para cambiar la contraseña de una cuenta de prueba sin pasar por la web:

```sql
update auth.users
set encrypted_password = extensions.crypt('<contraseña nueva>', extensions.gen_salt('bf')),
    updated_at = now()
where email = '<correo>';
```

## Borrarlas

```sql
delete from auth.users where email in ('<correo>');
```

Las filas de `accounts`, `account_members`, `devices` y `licenses` caen en cascada.

## Comprobado con estas cuentas

- Login por API (`/auth/v1/token?grant_type=password`): devuelve token.
- Login en la **app Android**: «Sesión iniciada como …».
- Login en la **web**: el panel muestra «Plan con licencia» y no da acceso a la consola de
  administración.

## Regla para no repetirlo

- Ninguna credencial, correo personal ni identificador de cuenta va al repositorio.
- Los correos de ejemplo en el código usan `example.com`, que no existe.
- Si alguna vez se filtra una contraseña de prueba: se cambia o se borra la cuenta; el
  historial de git no se puede considerar limpio aunque se edite el archivo.
