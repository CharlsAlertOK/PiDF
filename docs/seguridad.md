# Seguridad de πDF

Resumen de lo que protege la web, la cuenta y la consola. Todo con planes gratuitos.

## Cloudflare (la puerta de entrada)

Aplicado por API sobre la zona `pidf.app`:

| Medida | Valor |
|---|---|
| Nivel de seguridad | **Alto** (desafía el tráfico sospechoso) |
| HTTPS obligatorio | **Sí** (`always_use_https`) |
| TLS mínimo | **1.2** |
| HSTS | **Sí**: `max-age=15552000; includeSubDomains` + `nosniff` |
| Comprobación de navegador | **Sí** |
| TTL del desafío | 1800 s |

**Límite de peticiones** (`http_ratelimit`, el plan Free solo permite periodo y bloqueo de 10 s):

- 60 peticiones por IP cada 10 segundos → bloqueo de 10 segundos.
- Es margen de sobra: cargar la portada entera son unas 8 peticiones.

**Reglas WAF** (`http_request_firewall_custom`):

1. Bloquea escaneos típicos: `/.env`, `/.git`, `/wp-`, `/phpmyadmin`, `/xmlrpc.php`, `/vendor/`, `/config.php`.
2. Bloquea métodos que la web no usa: `PUT`, `DELETE`, `PATCH`, `TRACE`, `CONNECT`.
3. Desafía peticiones sin `User-Agent`.

> **Bot Fight Mode**: la API del panel rechaza el cambio con la sesión del navegador
> (`405 Method not allowed for this authentication scheme`) y su diálogo no muestra control
> en este plan. Para activarlo hace falta un **API Token** de Cloudflare con permiso
> *Zone → Bot Management → Edit*:
>
> ```
> curl -X PUT "https://api.cloudflare.com/client/v4/zones/13ffb2f73adb7da22928162e7efc017a/bot_management" \
>   -H "Authorization: Bearer <TOKEN>" -H "Content-Type: application/json" \
>   --data '{"fight_mode":true}'
> ```

## Cuentas (Supabase Auth)

- **Confirmación de correo obligatoria** antes del primer acceso.
- **Contraseña mínima de 8 caracteres** en la web (registro, cambio y recuperación).
  El servidor de Supabase sigue aceptando 6 por defecto; la validación estricta está en el
  cliente. Para forzarla también en el servidor: *Authentication → Sign In / Providers →
  Email → Password requirements*.
- **Recuperación con código de 6 dígitos**, no con enlace:
  1. La web llama a `resetPasswordForEmail`.
  2. La plantilla *Reset password* envía `{{ .Token }}` (caduca en 1 hora y sirve una vez).
  3. La web comprueba con `verifyOtp({ type: 'recovery' })` y cambia con `updateUser`.
  4. Ponerse a adivinar 6 dígitos no es viable: Supabase limita los intentos y el código
     muere al usarlo.
- **Sesiones**: el panel y la consola exigen sesión; sin ella redirigen a la portada.
- **RLS en todo**: cada tabla tiene políticas. Un usuario solo ve sus filas; la consola
  depende de `public.is_admin()`.
- **El candado de las licencias está en el servidor** (disparadores en `print_jobs` y
  `printer_shares`), no en el binario, que es GPL y se puede modificar.

### Pendiente (requiere un clic en el panel o plan de pago)

- **Secure password change** (pedir sesión reciente para cambiar la contraseña):
  *Authentication → Sign In / Providers → Email*. La interfaz no guarda el cambio por API
  sin token; está a un interruptor.
- **Prevent use of leaked passwords** (HaveIBeenPwned): aparece en *Attack Protection* pero
  el interruptor no está disponible en el plan Free.
- **Captcha (Turnstile)**: se activa en *Authentication → Attack Protection* creando antes
  un sitio en Cloudflare Turnstile (gratis) y pegando la clave. Después hay que añadir el
  widget a la web y pasar el token en `signUp`, `signInWithPassword` y
  `resetPasswordForEmail`. No se ha activado para no romper el acceso hasta probarlo.
- **MFA (TOTP)**: *Authentication → Multi-Factor*. Recomendable para la cuenta de
  administración.

## Limitaciones conocidas

- La dirección de contacto que se muestra en la web y en el panel es
  **`Main.techsolutions.llc@gmail.com`**, un buzón real que sí recibe correo. Las consultas
  también entran por el formulario del panel y se atienden en la consola.
- El dominio `pidf.app` **no tiene buzón entrante**: con los planes gratuitos de Brevo no hay
  bandeja, así que una dirección `@pidf.app` solo serviría para enviar. Si algún día se
  contrata correo (Zoho, Gmail Workspace o el plan de pago de Brevo), hay que cambiar el
  correo en `web/index.html` y `web/panel.html`.
- La cuenta de administración se da de alta en `public.admins` con el correo del operador. Ese correo no se publica en el repositorio.
  Para dar acceso a otra persona, inserta su `user_id` en `public.admins`.
