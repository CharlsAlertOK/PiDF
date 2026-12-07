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

**Hecho:**

- `buysupply365.com` eliminado de Zoho (el plan *Mail Free* admite un solo dominio, así que
  había que liberar la plaza). Al borrarlo se pierden sus buzones, incluido
  `techsolutionsllc@buysupply365.com`.
- `pidf.app` añadido y **verificado** por TXT. Zoho lo marca como **Completado**.
- **MX** en Cloudflare: `mx.zoho.com` (10), `mx2.zoho.com` (20), `mx3.zoho.com` (50).
- **SPF**: `v=spf1 include:spf.brevo.com include:zoho.com ~all` (sirven Zoho y Brevo).
- **DKIM** de Zoho en `zmail._domainkey` (TXT) y el de Brevo en sus dos CNAME.
- El panel de Zoho muestra **MX 1/1, SPF 1/1 y DKIM 1/1**.

**Pendiente:** nada en Zoho. El buzón ya está creado.

### Buzón `support@pidf.app`

- Usuario creado el 7/12/2026, nombre visible **Support πDF**, estado **Activo** y servicio de
  correo **Habilitado**.
- Se creó con contraseña temporal y **cambio obligatorio en el primer inicio de sesión**.
- Para leerlo: <https://mail.zoho.com> → cerrar la sesión anterior → entrar con
  `support@pidf.app`. La sesión vieja de `techsolutionsllc@buysupply365.com` sigue apareciendo
  hasta que se cierra, porque el navegador guarda esa cuenta.
- Como superadministrador también se puede abrir su bandeja desde la consola:
  **Usuarios → support@pidf.app → ⋯ → Abrir en pestaña nueva**.
- **El reenvío a otra dirección es de pago** en Zoho Mail Free («This feature is available only
  for paid plans»), así que no se puede mandar a un Gmail sin contratar plan. La alternativa
  gratuita sería un grupo, pero también requiere plan para miembros externos.

Si algún día se quiere `support@` reenviando a una bandeja personal sin pagar, la vía gratis es
**Cloudflare Email Routing**: se cambian los MX a los de Cloudflare y se crea la regla
`support@pidf.app → correo personal`. Eso sustituiría a Zoho para recibir (Zoho seguiría
sirviendo para enviar por su SMTP).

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
