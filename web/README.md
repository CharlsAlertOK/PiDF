# Sitio web de πDF (pidf.app)

Sitio estático para `pidf.app`: presentación, demos, descargas y cuenta del usuario. No
necesita PHP ni base de datos: la sesión, la licencia y el historial salen de **Supabase**,
el mismo proyecto que usa la app.

**En producción:** https://pidf.app (y `https://www.pidf.app`).

## Archivos

| Archivo | Qué es |
|---|---|
| `index.html` | Portada: portada, demos, descargas, precio, preguntas y formulario de cuenta |
| `panel.html` | Panel del usuario: licencia, dispositivos, envíos, facturas, soporte y contraseña |
| `admin.html` | Consola de administración: usuarios, licencias, pedidos, devoluciones, soporte, versiones y auditoría |
| `admin.js` | Lógica de la consola (solo funciona si `is_admin()` es cierto) |
| `estilos.css` | Todo el diseño (tema oscuro, rejillas, demos, adaptación a movil) |
| `app.js` | Aparicion al hacer scroll, demos interactivos y formulario de cuenta |
| `panel.js` | Carga la licencia, los dispositivos y el historial |
| `config.js` | URL del proyecto y clave publica (publishable). **No** contiene secretos |
| `i18n.js` | Idioma de la web: español o inglés según el navegador, con selector ES / EN arriba |

La clave de `config.js` es la **anon/publishable**: esta pensada para el navegador. Lo que
protege los datos son las politicas RLS de Supabase, no esa clave. La clave `service_role`
**nunca** se pone aqui.

Sin dependencias: no hay framework, ni fuentes externas, ni imagenes. Los iconos son SVG en
linea y las capturas de la app se sustituyeron por demos hechos con HTML y CSS para no
publicar datos de documentos reales. La unica libreria externa es `supabase-js` (CDN) para
el formulario de cuenta.

## Demos de la portada

1. **Etiqueta 4x6**: al pulsar «Detectar la etiqueta» el marco de recorte se ajusta a la
   etiqueta de la hoja y aparece la bandeja de impresion.
2. **Anotar y firmar**: botones que aplican resaltado, subrayado y una firma dibujada con
   animacion de trazo (`stroke-dashoffset`).
3. **Impresion remota**: diagrama movil -> nube -> PC con un punto que viaja.

## Idiomas (español / inglés)

Toda la web (portada, panel, consola, demos y mensajes de los JS) está en los dos idiomas.

- **Idioma inicial**: el del navegador (`navigator.language`). Si empieza por `es` se
  carga en español; en cualquier otro caso, en inglés.
- **Selector**: el botón `ES / EN` de la barra superior (en las tres páginas) cambia el
  idioma y lo recuerda en `localStorage` (`pidf_idioma`) para las siguientes visitas.
- **Cómo se traduce el HTML**: cada texto lleva sus dos versiones en atributos del propio
  elemento: `data-es` / `data-en` (texto), `data-es-html` / `data-en-html` (con
  etiquetas), `data-es-ph` / `data-en-ph` (placeholder), `data-es-title` /
  `data-en-title` (title), `data-es-content` / `data-en-content` (meta) y `data-es-aria` /
  `data-en-aria` (aria-label). `i18n.js` los aplica al cargar.
- **Cómo se traducen los JS**: con `T('texto en español', 'text in English')` (lo define
  `i18n.js`) y con `PiDFlocale` para las fechas (`es-ES` o `en-US`).

Al añadir un texto nuevo hay que darle siempre sus dos versiones; si falta una, se usa la
otra como respaldo.

## Como esta publicado (todo gratis)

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
  Un Worker de solo activos **no** admite «dominios personalizados»; por eso se sirve con
  **Routes** de la zona (`pidf.app/*` y `www.pidf.app/*`).
- **Correo**: Brevo con el dominio `pidf.app` **autenticado** (DKIM + DMARC + brevo-code).
- **Auth**: Supabase `pidf-cloud`. *Site URL* = `https://pidf.app`,
  *Redirect URLs* = `https://pidf.app/**` y `https://www.pidf.app/**`.
- **SMTP**: Supabase envia con el relay de Brevo (`smtp-relay.brevo.com:587`) desde
  `no-reply@pidf.app`, con nombre `piDF`. Sube el limite a 30 correos/hora.

## Como actualizar el sitio

1. Edita los archivos de esta carpeta.
2. Cloudflare -> **Workers & Pages** -> `pidf-web` -> **Nueva implementación**. Se abre una
   pantalla que dice «Carga archivos estáticos para actualizar tu Worker».
3. Carga **todos los archivos** de esta carpeta menos `README.md`: `index.html`, `panel.html`,
   `admin.html`, `estilos.css`, `app.js`, `panel.js`, `admin.js`, `config.js`, `i18n.js` y `.assetsignore`.
   Vale soltar la carpeta entera, o elegir los archivos uno a uno con el selector.
4. Pulsa **Implementar** y espera a que vuelva a la pantalla del Worker.
5. Comprueba con `curl -s https://pidf.app/` que aparece el cambio.

> Si olvidas subir un archivo, el Worker lo pierde: la carga reemplaza el contenido entero.

El flujo `.github/workflows/web.yml` **despliega solo** en cada push a `main`:
el secreto `CLOUDFLARE_API_TOKEN` del repositorio ya está configurado (token «GitHub Actions -
pidf-web», acotado a la zona `pidf.app`) y `npx wrangler@4 deploy` publica el Worker
`pidf-web`. También se puede lanzar a mano desde GitHub → **Actions → Web → Run workflow**.
Los pasos manuales de arriba quedan como plan B si algún día falta el token.

## Notas

- `InfinityFree` se descarto: la cuenta ya tiene 5 dominios personalizados y el alta de
  `pidf.app` no se completa (Livewire responde 200 pero no guarda).
- Los enlaces de descarga apuntan a `releases/latest/download/<archivo>`, asi que siguen
  funcionando aunque cambie la version.
- La portada anuncia **v0.4.4**. Esa cifra sale de `Version` en `Directory.Build.props`: cambia
  las dos etiquetas `class="version"` de `index.html` a la vez que subas la version del proyecto.
  Los botones de descarga siguen sirviendo la ultima release publicada, asi que conviene publicar
  la release de la misma version antes de dar la nota por buena.


