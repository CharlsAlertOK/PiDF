# Usuarios de prueba

Cuentas creadas directamente en Supabase para probar el login en las apps, sin depender del
correo de confirmación.

| Correo | Contraseña | Plan | Para qué |
|---|---|---|---|
| `ana@pidf.app` | `Pidfprueba2026` | **pro** | Probar la nube con licencia |
| `bruno@pidf.app` | `Pidfprueba2026` | **pro** | Segunda cuenta con licencia (compartir impresoras) |
| `carla@pidf.app` | `Pidfprueba2026` | gratis | Comprobar que sin licencia la nube se bloquea |

Ya están **confirmadas** (`email_confirmed_at` puesto) y tienen su fila en `accounts`,
`account_members` y (las dos primeras) en `licenses`.

> ⚠️ Son cuentas de prueba con contraseña conocida. Antes de abrir πDF al público hay que
> borrarlas o cambiarles la contraseña.

## Cómo se crearon

No se usó el registro normal porque eso obliga a confirmar por correo. Se insertaron en
`auth.users` con `crypt()` de pgcrypto y su fila en `auth.identities`:

```sql
create extension if not exists pgcrypto with schema extensions;

do $$
declare
  datos record;
  v_id uuid;
begin
  for datos in select * from (values ('ana@pidf.app')) as t(correo)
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
        datos.correo, extensions.crypt('Pidfprueba2026', extensions.gen_salt('bf')),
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

Después hay que crear su cuenta y miembro (o dejar que el disparador
`on_auth_user_created_account` lo haga) y, si toca, su licencia:

```sql
insert into public.licenses (account_id, plan, status, seats, note)
select a.id, 'pro', 'active', 5, 'usuario de prueba'
from public.accounts a join auth.users u on u.id = a.owner_id
where u.email = 'ana@pidf.app'
on conflict (account_id) do update set plan = 'pro', status = 'active';
```

Para cambiar la contraseña de una cuenta de prueba sin pasar por la web:

```sql
update auth.users
set encrypted_password = extensions.crypt('NuevaClave2026', extensions.gen_salt('bf')),
    updated_at = now()
where email = 'ana@pidf.app';
```

## Borrarlas

```sql
delete from auth.users where email in ('ana@pidf.app', 'bruno@pidf.app', 'carla@pidf.app');
```

Las filas de `accounts`, `account_members`, `devices` y `licenses` caen en cascada.

## Comprobado

- Login por API (`/auth/v1/token?grant_type=password`): las tres devuelven token.
- Login en la **app Android** con `ana@pidf.app`: «Sesión iniciada como ana@pidf.app».
- Login en la **web** con `ana@pidf.app`: panel con «Plan con licencia», sin acceso a la
  consola de administración.
