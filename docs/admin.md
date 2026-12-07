# Consola de administración

Está en **https://pidf.app/admin** y se entra con una cuenta normal que tenga permiso de
administración. No es una contraseña aparte: es tu usuario de siempre.

## Quién puede entrar

La tabla `public.admins` guarda qué usuarios son administradores. La función
`public.is_admin()` es la única que decide, y todo lo demás (políticas RLS y funciones)
la consulta. Ahora mismo solo está tu cuenta.

Para dar acceso a otra persona, añade su `user_id` a `public.admins` desde el SQL Editor:

```sql
insert into public.admins (user_id, note)
select id, 'soporte' from auth.users where email = 'alguien@pidf.app';
```

Para quitárselo: `delete from public.admins where user_id = '...';`

## Qué se puede hacer

| Pestaña | Para qué sirve |
|---|---|
| **Resumen** | Usuarios, licencias activas, ingresos cobrados, tickets, pedidos pendientes, devoluciones, dispositivos y envíos |
| **Usuarios y licencias** | Lista con alta, último acceso, si confirmó el correo, plan y dispositivos. Botones **Dar pro** y **Quitar pro** |
| **Pedidos y facturas** | Registrar un pedido, numerar factura (`PIDF-AÑO-####`), marcar pagado, cancelar o iniciar una devolución |
| **Devoluciones** | Aprobar, rechazar o marcar como devuelta |
| **Soporte** | Leer los tickets de los clientes, contestarles y cerrarlos |
| **Versiones** | Registrar una versión y **publicarla**; la portada usa esos enlaces |
| **Auditoría** | Qué hizo cada administrador y cuándo |

## Cómo se publican las actualizaciones

Los binarios (ZIP y APK) **no** se suben a Supabase: el plan gratuito limita cada archivo a
50 MB y el ZIP de Windows pesa 74 MB. El circuito es:

1. Compilas y subes los binarios a **GitHub Releases** con el botón *Subir una versión a
   GitHub* de la consola (o con `git tag` + el flujo de `.github/workflows/release.yml`).
2. En **Versiones** registras el número y pegas los enlaces de descarga.
3. Pulsas **Publicar**. En ese momento la portada cambia sus botones de descarga para
   apuntar a esos enlaces (los lee de `public.releases` con `published = true`).

Mientras no haya ninguna versión publicada, la portada usa los enlaces de
`releases/latest`, que siempre apuntan a la última release de GitHub.

## Correo

- `no-reply@pidf.app`: es el remitente de los correos de Supabase (confirmación y
  restablecer contraseña). Sale por el SMTP de Brevo.
- `support@pidf.app`: dirección de soporte que se muestra en la web y en el panel. La bandeja
  se está montando con **Zoho Mail** sobre el dominio; hasta que esté lista, las consultas
  entran por el formulario del panel del usuario y se atienden en la pestaña **Soporte** de la
  consola.

Brevo sigue haciendo falta aunque el correo entrante esté en Zoho: se usa como relay SMTP de
Supabase para los correos que **envía** la aplicación.

### Estado del cambio a `pidf.app` (7 de diciembre de 2026)

En la cuenta de Zoho hay un solo dominio, `buysupply365.com`, que ocupa la plaza del plan
gratuito (*Mail Free*: un dominio). Para poner `pidf.app` hay que quitar antes el viejo:

1. Entrar en <https://mailadmin.zoho.com> con la cuenta de superadministrador
   (`main.techsolutions.llc@gmail.com`).
2. **Dominios → ⋯ → Eliminar dominio** sobre `buysupply365.com`. Zoho pedirá **confirmar la
   contraseña** (y un código si hay verificación en dos pasos): es una reautenticación
   obligatoria, sin ella la operación devuelve `400 / Z223 Invalid Access`.
   Si la ventana de confirmación se cierra, hay que volver a iniciar sesión en Zoho.
3. **Dominios → Añadir** y escribir `pidf.app`. Zoho muestra un TXT de verificación.
4. En Cloudflare → `pidf.app` → DNS: añadir ese TXT, esperar a que verifique.
5. Añadir los MX que indique Zoho (`mx.zoho.com` 10, `mx2.zoho.com` 20, `mx3.zoho.com` 50) y
   el CNAME de DKIM que genere el panel (`zmail._domainkey`).
6. **Usuarios → Añadir**: `support@pidf.app`, con la contraseña que se quiera.

Ya hecho: el **SPF** de `pidf.app` incluye a los dos proveedores
(`v=spf1 include:spf.brevo.com include:zoho.com ~all`), así que los correos que envíe Zoho y
los que envía Brevo pasan la autenticación. El DKIM de Brevo sigue en sus dos CNAME.

## Lo que un usuario ve en su panel

- Su plan y validez.
- Sus dispositivos (cuando la app se conecte).
- Sus últimos envíos a la nube.
- **Sus facturas**, con número, importe y estado.
- **Soporte**: formulario para abrir un ticket y el hilo con las respuestas.
- **Seguridad**: cambiar la contraseña.

## Migración

Todo el esquema está en `supabase/migrations/006_admin.sql`: tablas `admins`, `orders`,
`refunds`, `tickets`, `ticket_messages`, `releases`, `admin_audit`, las funciones
`is_admin`, `admin_overview`, `admin_users`, `admin_set_license` y `admin_log`, las
políticas RLS y los `grant` que necesita PostgREST.
