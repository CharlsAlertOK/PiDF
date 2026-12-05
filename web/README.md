# Sitio web de πDF (pidf.app)

Sitio estático para `pidf.app`: presentación, descargas y cuenta del usuario. No necesita
PHP ni base de datos: la sesión, la licencia y el historial salen de **Supabase**, el mismo
proyecto que usa la app.

**En producción:** https://pidf.app (y `https://www.pidf.app`).

## Archivos

| Archivo | Qué es |
|---|---|
| `index.html` | Portada: qué es πDF, descargas y formulario de entrar/crear cuenta |
| `panel.html` | Panel del usuario: plan y licencia, dispositivos, últimos envíos |
| `config.js` | URL del proyecto y clave pública (publishable). **No** contiene secretos |

La clave de `config.js` es la **anon/publishable**: está pensada para el navegador. Lo que
protege los datos son las políticas RLS de Supabase, no esa clave. La clave `service_role`
**nunca** se pone aquí.

## Cómo está publicado (todo gratis)

```
Dynadot  ->  nameservers  ->  Cloudflare (DNS + CDN + SSL)
                                   |- Route  pidf.app/*      -> Worker "pidf-web" (activos estaticos)
                                   |- Route  www.pidf.app/*  -> Worker "pidf-web"
                                   |- CNAME  brevo1._domainkey -> b1.pidf-app.dkim.brevo.com
                                   |- CNAME  brevo2._domainkey -> b2.pidf-app.dkim.brevo.com
                                   |- TXT    @                 -> brevo-code:...
                                   `- TXT    _dmarc            -> v=DMARC1; p=none; rua=mailto:rua@dmarc.brevo.com
```

- **DNS**: Cloudflare, plan Free. Los *nameservers* estan puestos en Dynadot
  (`kareem.ns.cloudflare.com`, `nancy.ns.cloudflare.com`).
- **Hosting**: Worker con activos estaticos llamado `pidf-web` (Workers & Pages -> pidf-web).
  Un Worker de solo activos **no** admite "dominios personalizados"; por eso se sirve con
  **Routes** de la zona (`pidf.app/*` y `www.pidf.app/*`), que exigen que el nombre tenga un
  registro proxied. Los A `185.53.179.149` que hay en la zona son los del antiguo parking:
  el proxy los tapa y la Route responde antes, asi que no interfieren.
- **Correo**: Brevo con el dominio `pidf.app` **autenticado** (DKIM + DMARC + brevo-code).
- **Auth**: Supabase `pidf-cloud`. *Site URL* = `https://pidf.app`,
  *Redirect URLs* = `https://pidf.app/**` y `https://www.pidf.app/**`.
- **SMTP**: Supabase envia con el relay de Brevo (`smtp-relay.brevo.com:587`) desde
  `no-reply@pidf.app`, con nombre `πDF`. Sube el limite a 30 correos/hora.
  La contrasena SMTP vive **solo** en el panel de Supabase; no se versiona aqui.

## Cómo actualizar el sitio

1. Edita los archivos de esta carpeta.
2. Cloudflare -> **Workers & Pages** -> `pidf-web` -> **Nueva implementación**.
3. Arrastra `index.html`, `panel.html` y `config.js` -> **Implementar**.
4. Comprueba con `curl -s https://pidf.app/` que aparece el cambio.

> Alternativa con CLI: `npx wrangler deploy` apuntando a esta carpeta.

## Notas

- `InfinityFree` se descarto: la cuenta ya tiene 5 dominios personalizados y el alta de
  `pidf.app` no se completa (Livewire responde 200 pero no guarda). El Worker es mas rapido,
  no tiene FTP y despliega en segundos.
- No hace falta el archivo `CNAME` (era del plan de GitHub Pages).
