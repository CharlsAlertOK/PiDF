# Sitio web de πDF (pidf.app)

Sitio estático para `pidf.app`: presentación, descargas y cuenta del usuario. No necesita
PHP ni base de datos: la sesión, la licencia y el historial salen de **Supabase**, el mismo
proyecto que usa la app.

## Archivos

| Archivo | Qué es |
|---|---|
| `index.html` | Portada: qué es πDF, descargas y formulario de entrar/crear cuenta |
| `panel.html` | Panel del usuario: plan y licencia, dispositivos, últimos envíos |
| `config.js` | URL del proyecto y clave pública (publishable). **No** contiene secretos |

La clave de `config.js` es la **anon/publishable**: está pensada para el navegador. Lo que
protege los datos son las políticas RLS de Supabase, no esa clave. La clave `service_role`
**nunca** se pone aquí.

## Cómo se publica

### 1. DNS en Cloudflare (gratis)

1. En Cloudflare: **Add a site** → `pidf.app` → plan **Free**.
2. Cloudflare te da dos *nameservers* (algo como `ada.ns.cloudflare.com`).
3. En **Dynadot** → el dominio → *Nameservers* → pega esos dos y guarda.
4. Espera a que Cloudflare diga **Active** (de minutos a unas horas).

No hace falta crear registros A a mano si más adelante se usa un CNAME al hosting.

### 2. Hosting en InfinityFree (gratis)

1. En InfinityFree: **Add domain** → `pidf.app` (o el subdominio que se use).
2. En Cloudflare, crea el registro que indique InfinityFree (normalmente un **CNAME** al
   host que te dan, o sus dos *nameservers* si prefieres delegar el DNS entero allí).
3. Cuando esté verificado, entra en el **File Manager** o conecta por **FTP**:

   | Dato | Dónde está |
   |---|---|
   | Host FTP | Panel de InfinityFree → *FTP details* (`ftpupload.net`) |
   | Usuario | `if0_XXXXXXXX` |
   | Contraseña | La de la cuenta de hosting |
   | Carpeta | `htdocs/` |

4. Sube **el contenido** de esta carpeta `web/` dentro de `htdocs/`:
   `index.html`, `panel.html`, `config.js`.

### 3. Correo (Brevo)

Para enviar el correo de confirmación de cuenta con el dominio propio:

1. Brevo → **Senders & IP** → *Domains* → añadir `pidf.app`.
2. Brevo da unos registros DNS (DKIM/SPF). Se añaden en **Cloudflare**.
3. En **Supabase** → *Authentication* → *Email* se puede usar el SMTP de Brevo para que los
   correos salgan desde `no-reply@pidf.app`.

Mientras el dominio no esté verificado, Supabase envía los correos de confirmación con su
propio remitente (funciona igual, solo que el remitente no es `pidf.app`).

## Qué falta por hacer (requiere entrar a los paneles)

- [ ] Poner los nameservers de Cloudflare en Dynadot
- [ ] Añadir `pidf.app` en InfinityFree y verificar
- [ ] Subir los tres archivos por FTP a `htdocs/`
- [ ] Verificar el dominio en Brevo y añadir sus DNS
- [ ] Configurar el SMTP de Brevo en Supabase para los correos de confirmación
- [ ] Activar HTTPS en InfinityFree (lo dan gratis) y forzarlo en Cloudflare (SSL → Full)

## Actualizaciones

Las descargas apuntan a `https://github.com/CharlsAlertOK/PiDF/releases/latest`, que es
gratis y no consume espacio del hosting. Cuando haya web propia, se puede cambiar ese enlace
por `pidf.app/descargas`.
