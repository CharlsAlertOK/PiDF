# Nube de impresión remota

πDF puede funcionar como **servidor de impresión de tu cuenta**: dejas la app de
Windows en segundo plano, y desde cualquier otro dispositivo (Windows o Android)
mandas un documento a imprimir. El PC lo recoge y lo imprime en la impresora que
elijas.

Este documento es también la **nota de funciones para portar la app** a otras
plataformas (iOS, macOS): lo que hay que implementar en cada una está al final.

---

## Circuito completo

```
   Origen (Windows / Android / iOS)                     Equipo servidor (Windows)
   ───────────────────────────────                      ────────────────────────
   1. Eliges impresora  ──┐                             4. Reclama el trabajo
   2. Se sube el PDF ────┼──►  Supabase  ◄──────────────   (claim_print_job)
      (ya recortado si                     5. Descarga el archivo del bucket
       es etiqueta)                         6. Verifica el SHA-256
   3. Se crea el trabajo ─┘                 7. Imprime en la impresora
                                               8. Marca impreso (o lo devuelve
                                                  a pendiente si falla)
```

Nada se pierde: el archivo se queda en el bucket privado hasta que se imprime o
hasta que caduca la retención.

## Estados de un trabajo

```
                    ┌──────────── fallo (impresora, red, papel) ────────────┐
                    ▼                                                      │
  pending ──► claimed ──► printing ──► printed                            │
     ▲                                                                    │
     └────────────────────────────────────────────────────────────────────┘
     │
     └──► cancelled   (solo el autor o un administrador, antes de imprimir)
```

- **Nunca existe el estado «fallido».** Un fallo devuelve el trabajo a `pending`
  con `last_error`, `attempts + 1` y `next_attempt_at`.
- La espera crece con los intentos: 0 s, 10 s, 30 s, 1 min, 2 min, 5 min y 10 min
  como máximo (`JobPolicy.BackoffFor`).
- Si el equipo se apaga a mitad, su **arriendo** caduca a los 10 minutos
  (`claim_print_job` lo devuelve a `pending`).

## Retención y borrado

| Situación | Qué pasa con el archivo |
|---|---|
| Recién enviado | Se guarda en `print-jobs/{cuenta}/{trabajo}/archivo.pdf` |
| Impreso | Se queda 30 días para poder descargarlo del historial |
| Impreso con «borrar tras imprimir» | Se elimina en cuanto se marca como impreso |
| 30 días | `purge_expired_jobs()` borra la fila; el archivo se elimina con la tarea de limpieza |
| Cancelado | Se queda hasta la caducidad, por si el usuario quiere reenviarlo |
| Borrado manual | Desaparece la fila y el archivo |

## Seguridad

- **Nunca se embarca la clave `service_role`.** Los clientes usan solo la clave
  pública (`anon`) y el token del usuario. Todos los permisos los decide RLS.
- **RLS en todas las tablas**: solo los miembros de la cuenta ven sus trabajos,
  dispositivos e impresoras.
- **Bucket privado** `print-jobs`; el acceso se limita a rutas cuya primera carpeta
  es el identificador de una cuenta a la que pertenece el usuario.
- **TLS** en todas las comunicaciones (Supabase solo sirve por HTTPS).
- **Cifrado en reposo** de Supabase (base de datos y almacenamiento).
- **Integridad**: cada trabajo lleva el SHA-256 del archivo; el servidor de impresión
  lo verifica antes de imprimir y rechaza lo que llegue dañado.
- **Contraseñas**: las gestiona Supabase Auth (bcrypt/scrypt del lado servidor). La
  app nunca las guarda.
- **Restablecimiento con código**: `auth/v1/recover` envía al correo un código
  (`{{ .Token }}` en la plantilla); `auth/v1/verify` lo canjea y `auth/v1/user`
  cambia la contraseña. El código caduca solo.
- **Compartir impresoras**: `printer_shares` permite dar acceso a usuarios concretos
  de la cuenta; los administradores son quienes reparten.

> La opción de **cifrado de extremo a extremo** se descartó a propósito: haría que
> el restablecimiento de contraseña dejara ilegibles los trabajos antiguos. Queda
> anotada como mejora futura con clave de recuperación explícita.

## Modelo de datos

| Tabla | Para qué |
|---|---|
| `accounts` | Cuenta (espacio de trabajo) con su propietario |
| `account_members` | Quién pertenece a la cuenta y con qué rol (`owner` / `admin` / `member`) |
| `devices` | Equipos registrados, plataforma y última conexión |
| `printers` | Impresoras publicadas por cada equipo, con si son de etiquetas |
| `printer_shares` | Impresoras compartidas con usuarios concretos |
| `print_jobs` | Cola e historial: archivo, impresora, estado, intentos, caducidad |
| `job_events` | Traza de cada cambio de estado (auditoría) |

Funciones:

| Función | Qué hace |
|---|---|
| `ensure_account()` | Devuelve la cuenta del usuario y la crea la primera vez |
| `register_device(nombre, plataforma)` | Da de alta o actualiza el equipo |
| `claim_print_job(device_id)` | Reclama el siguiente trabajo con `SKIP LOCKED` |
| `purge_expired_jobs()` | Borra lo que supera la retención |

## Etiquetas 4×6: se recortan en el origen

El requisito es que **lo que llegue al servidor ya esté listo para imprimir**. Por eso:

1. El dispositivo que envía (Windows o Android) abre el PDF.
2. Ejecuta la misma detección de etiquetas del proyecto compartido
   (`PiDF.Labels.LabelDetector`).
3. Recorta a 4×6 con `LabelExtractor` (vectorial, sin reescalar el código de barras).
4. Sube el PDF **ya recortado**, con `is_label = true` y `paper_size = "4x6"`.
5. El equipo servidor solo tiene que imprimir a tamaño exacto.

Así el resultado es idéntico desde cualquier plataforma y el servidor no necesita
lógica de detección.

## Qué debe implementar cada plataforma

Lista de comprobación para Windows, Android, iOS y macOS:

### Común (biblioteca compartida, ya hecho)

- [x] `PiDF.Cloud`: sesión, subida, cola, historial, borrado.
- [x] `PrintQueueAgent`: bucle del servidor de impresión.
- [x] `PiDF.Labels`: detección y recorte de etiquetas.
- [x] `PiDF.Pdfium`: render y texto (PDFium nativo por plataforma).

### Compartir impresoras con otras personas (Fase 2)

| Pieza | Cómo funciona |
|---|---|
| Cuenta propia | `ensure_account()` devuelve la cuenta que el usuario **posee**, no la primera en la que esté metido |
| Invitación | `invite_member(correo)`: si ya tiene cuenta entra al momento; si no, queda pendiente y se aplica sola al registrarse |
| Personas | `list_members()` con correo y rol; el dueño puede quitar a cualquiera menos a sí mismo |
| Cuentas | `list_accounts()`: la propia y las que te comparten, con su número de impresoras |
| Impresoras | **No se comparten solas**: el dueño marca a quién se las da (`set_printer_share`). Quien no está en la lista no la ve |
| Trabajos | Cada miembro ve solo los suyos; el dueño ve todos |
| Interfaz | Sección *Personas* en la ventana de nube (invitar, quitar, rol) y una casilla por persona en cada impresora |

Probado con las dos cuentas: **13 comprobaciones correctas** (miembros, roles, cuentas
compartidas, visibilidad de impresoras antes/después de compartir, prohibición de que el
invitado cambie permisos y privacidad del historial). Además se comprobó desde la
interfaz: marcar la casilla de una persona crea la fila en `printer_shares`.

> Ojo con las políticas RLS: una política `for all` **incluye el SELECT**, así que anulaba
> la restricción de visibilidad. Ahora cada operación (select/insert/update/delete) va
> por separado, y la comprobación de visibilidad vive en una función `SECURITY DEFINER`
> para no provocar recursión entre `printers` y `printer_shares`.

### Windows (hecho)

- [x] Ventana de nube: sesión (se **restaura** al abrir, sin repetir la contraseña),
      servidor de impresión, impresoras publicadas e historial con descargar y borrar.
- [x] Enviar a imprimir desde el visor.
- [x] Servidor que imprime en cuanto hay trabajo y reintenta sin marcar nada como fallido.
- [x] **Bandeja del sistema**: cerrar la ventana no detiene las impresiones; el icono
      muestra el estado (verde activo, rojo con problema) y permite abrir, encender o
      apagar el servidor y salir.
- [x] **Arranque automático** del servidor al abrir si estaba activado, y opción
      «Iniciar πDF con Windows» (arranca en la bandeja con `--tray`).
- [x] **Renovación de sesión**: el token se renueva solo antes de caducar y, si una
      petición recibe 401, se reintenta una vez tras renovar. Verificado con el
      servidor oculto en la bandeja: un trabajo enviado en ese momento se imprimió.
- [x] **Auditoría** de cada cambio de estado en `job_events` (`003_audit.sql`).
- [x] **Compartir impresoras** con las personas de la cuenta: cada impresora lista a
      quién puede usarla y se marca o desmarca desde la ventana de la nube.
### Android

- [ ] Iniciar sesión / restablecer contraseña con código.
- [ ] Elegir impresora de la cuenta y enviar un PDF.
- [ ] Detectar y recortar etiquetas 4×6 antes de enviar.
- [ ] Historial: ver, descargar, reenviar, borrar.
- [ ] Visor básico de PDF (PDFium para Android).
- [ ] Aviso de trabajos pendientes propios.

### iOS / macOS (cuando toque)

- Igual que Android. En iOS no hay servidor de impresión (el sistema no permite
  escuchar impresoras en segundo plano): el móvil **envía** a la nube, y para
  imprimir en local usaría AirPrint.

## Notas de portabilidad

- `PiDF.Cloud` es `net10.0` puro: sirve tal cual en MAUI (Android/iOS/Mac).
- `PiDF.Labels` depende de `PiDF.Pdfium`; para Android/iOS hay que compilar PDFium
  para esa arquitectura y copiarlo como recurso nativo (`libpdfium.so` /
  `pdfium.xcframework`). Está previsto en `build/fetch-pdfium.ps1`.
- La impresión directa (`PiDF.Printing`) es de Windows (`System.Drawing.Printing`). En
  Android se imprime con el marco del sistema (`PrintManager`); en iOS, AirPrint. Lo
  demás sigue igual: el móvil también puede enviar a la nube.
- Nada de la lógica de negocio depende de WPF: se puede reutilizar en MAUI.

## Límites y decisiones

| Decisión | Motivo |
|---|---|
| El servidor de impresión es la app de Windows, no un servicio del sistema | Un servicio exigiría permisos de administrador y complicaría la instalación |
| Un trabajo puede ir dirigido a un equipo concreto o a cualquiera | Si no eliges equipo, lo imprime el primero que esté libre |
| 30 días de retención | Suficiente para revisar el historial sin acumular archivos |
| El bucket es privado y sin enlaces públicos | Un enlace firmado caducaría igualmente; el cliente ya está autenticado |
| Sin cifrado de extremo a extremo en la v1 | Permite el restablecimiento de contraseña sin perder historial |

---

## Configuración actual (proyecto de producción)

| Dato | Valor |
|---|---|
| Proyecto | `pidf-cloud` (organización «Org») |
| Referencia | `gyzzubmlwlgjmvzdbmvi` |
| URL de la API | `https://gyzzubmlwlgjmvzdbmvi.supabase.co` |
| Bucket | `print-jobs` (privado, 100 MB por archivo, solo PDF) |
| Esquema aplicado | `supabase/migrations/001_print_cloud.sql` |
| Región | Americas (plan Free) |

La app de Windows ya viene con la dirección y la clave pública guardadas en
`%LOCALAPPDATA%\PiDF\settings.json`.

### Llaves

- **Pública** (`anon` en el panel heredado, o `sb_publishable_…`): va en los clientes.
  Es segura porque todos los permisos los decide RLS.
- **Secreta** (`service_role` / `sb_secret_…`): **no se usa en ningún cliente** y no
  está escrita en este repositorio. Solo la usarían tareas de administración.

### Comprobaciones de seguridad hechas

| Prueba | Resultado |
|---|---|
| Consultar `print_jobs` sin sesión | **401** (cerrado) |
| Consultar una tabla inexistente sin sesión | 404 (la API responde; la clave es válida) |
| `print_jobs` con clave inválida | 401 |
| `claim_print_job` con un dispositivo ajeno | Lanza «Ese dispositivo no es tuyo» |
| `claim_print_job` sobre trabajos de otra cuenta | **Corregido**: ahora filtra por la cuenta del dispositivo |
| `purge_expired_jobs` | Sin permiso para `anon` ni `authenticated`; solo tareas internas |
| Clave secreta en el repositorio | Ninguna |

### Pruebas de extremo a extremo (contra el proyecto real)

Ejecutadas con el propio código de `PiDF.Cloud` contra `pidf-cloud`, no con simulaciones:
**42 comprobaciones, 42 correctas**. Cubren sesión, cuenta, dispositivos, subida,
cola, impresión, reintentos, historial, borrado y aislamiento entre cuentas.

| Grupo | Qué se comprobó |
|---|---|
| Sesión | Entrar con correo y contraseña, renovar el token, rechazar contraseña incorrecta, 401 sin sesión |
| Cuenta y equipos | `ensure_account` es idempotente, registrar el mismo equipo dos veces no lo duplica, las impresoras se publican sin duplicarse y se marca cuál es de etiquetas 4×6 |
| Envío | El trabajo queda **pendiente** (nunca «fallido»), con SHA-256, tamaño, `is_label`, `4x6` y caducidad a 30 días |
| Impresión | Reclamar, descargar intacto (huella), pasar a «imprimiendo» visible desde otro equipo, marcar impreso con fecha y conservar el archivo |
| Reintentos | Si la impresora falla, el trabajo vuelve a pendiente con el motivo y una espera; no se reintenta antes de tiempo; cuando la impresora vuelve, **se imprime solo** |
| Cancelar y borrar | Cancelar deja el trabajo cancelado; borrar quita la fila **y** el archivo; un trabajo ya impreso no se puede cancelar |
| Aislamiento | Otra cuenta no ve el historial, no puede reclamar trabajos, no puede leer filas ajenas ni descargar archivos ajenos |

### Servidor de segundo plano (probado con la ventana cerrada)

| Prueba | Resultado |
|---|---|
| Cerrar la ventana principal con el servidor activo | El proceso sigue vivo, oculto en la bandeja |
| Enviar un trabajo en ese momento | Reclamado, descargado e **impreso en la CX418** |
| Latido del equipo (`last_seen_at`) con la app oculta | Avanza cada 45 s |
| Arrancar con `--tray` | Proceso vivo y **cero ventanas visibles**; el servidor arranca solo |
| Token caducado a media petición | Se renueva y la petición se repite una vez (probado con el cliente HTTP falso) |
| Token de refresco rechazado | La sesión se cierra con el mensaje «vuelve a iniciar sesión», sin bucle infinito |
| Cambios de estado del trabajo | Quedan en `job_events`: encolado, printing, printed. Se ven en **Historial** dentro de la ventana de la nube. |

Además, en la app de Windows (por automatización de interfaz): entrar, publicar las
impresoras reales del equipo (detecta la CX418 como «Etiquetas · 4×6»), ver el historial
con *Descargar* y *Borrar*, y **restaurar la sesión al abrir la ventana sin escribir la
contraseña**.

### Impresión remota real (no simulada)

1. Se creó un PDF de **288 × 432 pt (4×6)** con el generador de pruebas.
2. Se subió al bucket y se encoló como si viniera del móvil: `is_label`, `4x6`,
   impresora `CX418`, dirigido al equipo `CARLOS-PC`.
3. Se abrió πDF en Windows, la sesión se restauró sola y el servidor se activó.
4. Resultado en la base de datos: el trabajo pasó a **`printed`** en **2 segundos**
   (reclamado 00:13:29, impreso 00:13:31), `attempts 0`, sin errores.
5. El archivo **se conserva** en la nube después de imprimir (2 214 bytes), listo para
   descargarlo desde el historial.

### Desde la app Android, de punta a punta

Con el APK instalado en el emulador (`Medium_Phone_API_36.0`):

1. Se pulsa **Entrar** (Debug trae el correo de prueba relleno) y la app muestra
   **6 impresoras del PC**.
2. Se elige un PDF con el selector del sistema y se envía como etiqueta 4×6.
3. El trabajo aparece en Supabase como **`pending`** con la impresora y el papel
   correctos.
4. Al abrir πDF en el PC (el servidor arranca solo), el trabajo pasa a **`printed`**
   y sale por la CX418.

Es decir: **móvil → Supabase → PC → impresora**, todo real.

> Lección aprendida: si un trabajo apunta a una impresora que existe en la nube pero no
> en el equipo que imprime, antes fallaba con «El nombre de la impresora no es válido».
> Ahora el trabajo sigue pendiente (nunca se pierde) pero el historial dice exactamente
> qué pasa y qué impresoras hay: «La impresora «X» no existe en este equipo.
> Disponibles: …».

### Correcciones que salieron de esas pruebas

1. **El estado viajaba como número.** La columna `status` es un `enum` de PostgreSQL
   (`pending`, `claimed`…), así que escribir un entero lo rechazaba con **400** y leerlo
   hacía que todos los trabajos apareciesen como «Pendiente». Ahora se envía y se lee
   como texto (`PrintJob.ToSql` / `PrintJob.ParseStatus`).
2. **No se podía vaciar un campo.** El cliente omitía los `null` al serializar, y en
   PostgREST un campo ausente significa «no lo toques». Por eso no se podía reiniciar la
   espera de un reintento ni limpiar `last_error` ni `claimed_at`. Los `PATCH` ahora
   escriben los `null` explícitamente.
3. **Publicar impresoras tumbaba el inicio de sesión.** Si la biblioteca de impresión no
   carga (por ejemplo, por el bloqueo de Smart App Control), la sesión ya no se rompe:
   el historial y la nube siguen funcionando y solo se avisa del fallo.

### Cuentas de prueba

Existen dos usuarios creados desde el panel con el correo ya confirmado:

| Correo | Uso |
|---|---|
| `pidf.prueba@example.com` | Cuenta principal de pruebas (dueña del historial de ejemplo) |
| `pidf.ajeno@example.com` | Cuenta vacía, sirve para comprobar el aislamiento |

Se pueden borrar desde *Authentication → Users* cuando ya no hagan falta.

### Pendiente de configurar

1. **Crear tu cuenta** desde la app (botón *Crear cuenta*) y confirmar el correo.
2. **Migrar a claves nuevas**: las claves JWT heredadas se retiran a principios de
   2027. La app acepta ambas (`apikey`), así que solo hay que cambiar el valor en los
   ajustes cuando toque.

### Correo propio (hecho)

El SMTP integrado de Supabase solo deja unos pocos correos por hora y no permite tocar el
remitente. Ya está conectado **Brevo**:

| Dato | Valor |
|---|---|
| Servidor | `smtp-relay.brevo.com`, puerto `587` |
| Usuario | el que da Brevo en *SMTP & API* (`…@smtp-brevo.com`) |
| Remitente | `no-reply@pidf.app` con nombre `πDF` |
| Límite | 30 correos/hora (se puede subir en *Authentication → Rate Limits*) |

El dominio `pidf.app` está **autenticado** en Brevo con DKIM (`brevo1` y `brevo2`), DMARC y
el registro `brevo-code`, todos en Cloudflare. La contraseña SMTP solo existe en el panel de
Supabase; **no** se guarda en el repositorio.

Para que el enlace de confirmación lleve al sitio correcto, en *Authentication → URL
Configuration* el **Site URL** es `https://pidf.app` y las *Redirect URLs* son
`https://pidf.app/**` y `https://www.pidf.app/**`.

### Sitio web (hecho)

`https://pidf.app` está publicado con un Worker de activos estáticos de Cloudflare
(`pidf-web`) servido por dos Routes de la zona. El código del sitio vive en [`web/`](../web).
Desde la portada se puede **crear cuenta, entrar y reenviar el correo de confirmación**.
