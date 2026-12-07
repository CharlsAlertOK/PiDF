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
- `Main.techsolutions.llc@gmail.com`: dirección de soporte que se muestra en la web y en el
  panel, y **buzón real** que recibe el correo. Las consultas también entran por el
  formulario del panel del usuario y se atienden en la pestaña **Soporte** de la consola.

Antes se mostraba `support@pidf.app`, pero el dominio no tiene buzón entrante: con los
planes gratuitos de Brevo solo se puede enviar, no recibir. Si algún día se contrata correo
(Zoho, Gmail Workspace o el plan de pago de Brevo), basta con cambiar la dirección en
`web/index.html`, `web/panel.html` y este documento.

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
