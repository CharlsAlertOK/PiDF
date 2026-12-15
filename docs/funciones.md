# Catálogo de funciones de πDF

Este documento es **la lista completa de lo que hace πDF**, dónde vive cada cosa y qué
necesita cada plataforma para hacerlo igual. Sirve para dos cosas:

1. Saber de un vistazo qué está hecho y qué falta.
2. Poder sacar la versión de iPhone, iPad o Mac sin tener que reconstruir el
   conocimiento: aquí está **qué hace falta en cada sistema operativo**.

Estados: **Hecho** (funciona y está probado) · **En curso** · **Planificado**.

---

## 1. Cómo está organizado el código

| Proyecto | Qué contiene | ¿Compartido? |
|---|---|---|
| `shared/PiDF.Pdfium` | Interoperabilidad con PDFium: abrir, renderizar, texto, operaciones de página | Sí, salvo el binario nativo |
| `shared/PiDF.Pdf` | Documentos completos: unir, dividir, extraer y anotaciones | Sí |
| `shared/PiDF.Labels` | Detección y recorte de etiquetas 4×6 | Sí, sin cambios |
| `shared/PiDF.Core` | Utilidades: PNG, CRC32 | Sí |
| `shared/PiDF.Cloud` | Sesión, cola de impresión remota, historial, reintentos | Sí, sin cambios |
| `windows/PiDF.Printing` | Impresión real con la cola de Windows | **Solo Windows** |
| `windows/PiDF.App` | Interfaz WPF | **Solo Windows** |
| `windows/PiDF.Cli` | Línea de comandos y automatización | **Solo Windows** |
| `android/PiDF.Mobile` | Interfaz MAUI (Android primero, iOS después) | **Android / iOS** |

Regla de oro: **toda la lógica va en `shared/`**. Una plataforma nueva solo aporta
interfaz, archivos, notificaciones y el binario de PDFium.

---

## 2. Módulos y funciones

### Módulo 1 · Visor y lectura

| Función | Dónde | Windows | Android | iOS |
|---|---|---|---|---|
| Abrir PDF (incluidos protegidos con contraseña) | `PiDF.Pdfium` | Hecho | Hecho | Planificado |
| Render por teselas con caché | `PiDF.App` (WPF) / MAUI | Hecho | Hecho (página completa, sin teselas) | Planificado |
| Zoom, ajuste de ancho, rotación de vista | igual | Hecho | Hecho (pellizco y doble toque, 100–400 %; falta la rotación de vista) | Planificado |
| Miniaturas de páginas | `PiDF.App` + `PdfiumPage` | Hecho | Planificado | Planificado |
| Selección de texto, copiar | `PdfTextPage`, `PdfTextLayout` | Hecho | Planificado | Planificado |
| Buscar en todo el documento | `PdfTextMatch` | Hecho | Hecho | Planificado |
| Diseños de página y panel de propiedades | `PiDF.App` | **Hecho** (tamaño, rotación, objetos y metadatos) | — | — |
| Navegación por teclado y lector de pantalla | `PiDF.App` | **Hecho** (Ctrl+Inicio/Fin, Ctrl+RePág/AvPág, barra de estado anunciada y páginas como documento) | Planificado | Planificado |

### Módulo 2 · Anotar y comentar (E2)

| Función | Dónde | Windows | Android | iOS |
|---|---|---|---|---|
| Resaltar, subrayar, tachar | `PiDF.Annotations` | **Hecho** (arrastrar sobre la página) | Hecho (resaltar) | Planificado |
| Notas y comentarios con autor y fecha | igual | **Hecho** (se leen con doble clic o con el botón derecho, y se pueden quitar) | En curso (nota simple, sin autor) | Planificado |
| Lápiz, rectángulo, flecha, texto, sello | igual | **Hecho** (el recuadro usa el color y el grosor elegidos; las marcas se pintan dentro de la página) | Hecho (lápiz, recuadro, flecha, texto y tapar) | Planificado |
| Guardar como anotaciones reales del PDF | `FPDFPage_CreateAnnot` | **Hecho** (probado) | Hecho | Planificado |
| Importar / exportar XFDF | `PiDF.Annotations` | **Hecho** (lee las anotaciones del PDF y las devuelve al documento) | Planificado | Planificado |

### Módulo 3 · Firmar (E5)

| Función | Dónde | Windows | Android | iOS |
|---|---|---|---|---|
| Firma dibujada con ratón o dedo | `PiDF.Annotations` | **Hecho** | **Hecho** (Más → Firmar dibujando, con el dedo) | Planificado |
| Sellos de firma reutilizables | igual | **Hecho** (la firma se recuerda en el equipo) | En curso (sello con usuario y fecha) | Planificado |
| Firma con certificado PKCS#12 (`.pfx`) | `PiDF.PdfWrite` | **Hecho** (PKCS#7 detached, SHA-256, con apariencia propia) | Planificado | Planificado |
| Certificado del almacén del sistema | `PiDF.PdfWrite` | **Hecho** (archivo `.pfx` o el almacén de Windows) | vía Keystore | vía Keychain |
| PAdES B-B / B-T con sello de tiempo RFC 3161 | igual | **Hecho** (B-B siempre; B-T si se indica el servidor de sello) | Planificado | Planificado |
| Validación honesta del resultado | `PdfSignatureReader` | **Hecho** (dice si cuadra, si se tocó después y si el certificado es de confianza) | Planificado | Planificado |

### Módulo 4 · Editar texto e imágenes (E4)

| Función | Dónde | Windows | Android | iOS |
|---|---|---|---|---|
| Escribir texto nuevo encima de la página | `PiDF.Pdfium` | **Hecho** (recuadro, tamaño y color) | **Hecho** (Más → Escribir texto) | Planificado |
| Tapar una zona para corregirla sin borrarla | `PiDF.Pdfium` | **Hecho** (relleno opaco; el contenido sigue debajo) | **Hecho** (Más → Tapar una zona) | Planificado |
| Mover y editar líneas de texto existentes | `PiDF.Pdf` + PDFium | **Hecho** (clic derecho → Editar el texto: cambia el texto del propio objeto, conservando fuente, tamaño y posición) | Planificado | Planificado |
| Mover, escalar y sustituir imágenes | igual | **Hecho** (herramienta de mano: el contorno sigue al ratón; también con el botón derecho) | Planificado | Planificado |
| Mover un bloque entero de una vez | `PdfStamping.MoveArea` | **Hecho** (marca la zona y, con «Mover», arrastra dentro: se recoloca todo lo que cabe en ella) | Planificado | Planificado |
| Editar enlaces | igual | **Hecho** (cinta: Enlace, arrastra la zona y escribe la dirección) | Planificado | Planificado |

### Módulo 5 · Formularios (E6)

| Función | Dónde | Windows | Android | iOS |
|---|---|---|---|---|
| Rellenar campos (texto y casilla) | `PiDF.Pdfium` | **Hecho** | **Hecho** (Más → Documento y seguridad → Rellenar el formulario) | Planificado |
| Crear campos nuevos | `PiDF.PdfWrite` | **Hecho** (texto, casilla con varias opciones y zona de firma; en columna o en fila) | — | — |
| Aplanar el formulario | igual | **Hecho** | **Hecho** | Planificado |
| Importar / exportar FDF y XFDF | `Fdf`, `Xfdf` | **Hecho** (FDF de datos de formulario y XFDF de anotaciones) | **Hecho** (FDF de datos; XFDF todavía no) | Planificado |

> Los valores se leen y escriben en el diccionario de cada widget (`/T`, `/V`, `/FT`). Las
> funciones `FPDFAnnot_GetFormField*` necesitan `FPDFDOC_InitFormFillEnvironment` y sin él el
> proceso se cae (comprobado); el diccionario hace lo mismo sin ese riesgo. Falta por cubrir la
> lista desplegable (`/Ch`) con sus opciones, que necesita leer el array `/Opt`.
>
> **Comprobado el 5 de diciembre de 2026:** crear un campo nuevo no se puede con PDFium
> (`FPDFPage_CreateAnnot(page, 20)` devuelve `0`), pero sí escribiendo el widget a mano con
> PDFsharp: el objeto `/Widget` con `/FT`, `/T`, `/V`, `/DA`, `/Rect` y su apariencia `/AP`,
> añadido a `/Annots` de la página y a `/AcroForm /Fields`. PDFium lee el campo resultante y la
> aplicación puede rellenarlo como cualquier otro.

### Módulo 6 · Organizar páginas (E3)

| Función | Dónde | Windows | Android | iOS |
|---|---|---|---|---|
| Mover, duplicar y eliminar páginas | `PiDF.Pdf` | Hecho (eliminar, extraer, girar) | Hecho (girar, extraer, borrar, mover) | Planificado |
| Crear un PDF en blanco | `PdfPageOperations.CreateBlankDocument` | **Hecho** (botón «Nuevo») | **Hecho** («Crear una hoja en blanco») | Planificado |
| Insertar páginas desde otro PDF | `PiDF.Pdf` | **Hecho** | **Hecho** (unir e insertar tras la página actual) | Planificado |
| Añadir una página en blanco | `PdfPageOperations.AppendBlankPage` | **Hecho** | **Hecho** («Más → Añadir una página en blanco») | Planificado |
| Añadir imágenes como páginas completas | `ImageToPdf` + `DocumentTools.Merge` | **Hecho** («Imagen a página») | Hecho (imágenes a PDF) | Planificado |
| Unir, dividir y extraer rangos | `PiDF.Pdf` | **Hecho** (dividir pregunta: una página por archivo, partes iguales o los tramos que escribas) | **Hecho** (dividir pregunta: una página por archivo o por tramos) | Planificado |
| Marcas de agua y numeración | `PiDF.Pdfium` | **Hecho** (texto girado, con opacidad, y numeración por posición) | **Hecho** (diagonal transparente y formato `{n} / {total}`) | Planificado |
| Guardado seguro con copia `.bak` | `PiDF.App` | Hecho | Planificado | Planificado |

### Módulo 7 · OCR (E8)

| Función | Dónde | Windows | Android | iOS |
|---|---|---|---|---|
| Reconocer texto en un PDF escaneado | `PiDF.Ocr` + `PiDF.Ocr.Tesseract` | **Hecho** (motor propio) | Planificado | Planificado |
| Añadir capa de texto invisible y buscable | igual | **Hecho** | Planificado | Planificado |
| Convertir imágenes en un PDF de texto | `PiDF.Pdf.OcrTextPdf` | **Hecho** («OCR imágenes»: solo texto o imagen con texto buscable) | Planificado | Planificado |
| Detectar el idioma | igual | **Hecho** (prueba los instalados y elige el de más confianza) | Planificado | Planificado |
> El motor es **Tesseract 5** (Apache-2.0 con Leptonica, BSD-2-Clause): viaja con la
> aplicación, no depende de los paquetes de idioma de Windows y funciona sin internet. Los
> datos de idioma (`tessdata_fast`, ~2-4 MB por idioma) viajan junto al ejecutable y no se
> versionan. Si faltan, la aplicación los descarga sola la primera vez en
> `%LOCALAPPDATA%\PiDF\tessdata`; si no hay internet, sigue con el OCR de Windows como
> respaldo.

### Módulo 8 · Seguridad (E7)

| Función | Dónde | Windows | Android | iOS |
|---|---|---|---|---|
| Cifrado AES-256 al guardar | `PiDF.PdfWrite` | **Hecho** (revisión 6 del estándar) | **Hecho** (`/Encrypt` + `/AESV3`, comprobado en el móvil) | Planificado |
| Contraseña de apertura | `PiDF.PdfWrite` | **Hecho** | **Hecho** (Más → Documento y seguridad) | Planificado |
| Permisos (imprimir, copiar, modificar) | `PiDF.PdfWrite` | **Hecho** (imprimir, copiar, modificar, anotar, rellenar y reorganizar) | **Hecho** (todo o solo lectura) | Planificado |

> PDFium no expone el cifrado al guardar, así que lo hace **PDFsharp 6** (MIT), que reescribe el
> archivo con AES-256 y conserva el contenido. Comprobado con PDFium: sin contraseña no se abre,
> con la correcta sí y con una incorrecta se rechaza.

### Módulo 9 · Redacción real (E7)

| Función | Dónde | Windows | Android | iOS |
|---|---|---|---|---|
| Marcar zonas y eliminar el contenido de verdad | `PiDF.Pdfium` | **Hecho** | **Hecho** (Más → Redactar una zona) | Planificado |
| Comprobar que no queda recuperable | `PiDF.Pdfium` | **Hecho** (el texto desaparece de la extracción) | **Hecho** (cuenta los objetos borrados y lo avisa) | Planificado |

> **Comprobado el 5 de diciembre de 2026.** La clave que faltaba era
> `FPDFPage_GenerateContent`: sin esa llamada PDFium no escribe nada, y con ella **sí** aplica
> los cambios de los objetos de **texto**. Lo que sigue sin escribirse son las imágenes y las
> formas creadas por API (`FPDFPageObj_NewImageObj`, `FPDFPageObj_CreateNewRect`): el objeto
> existe en memoria, `GenerateContent` devuelve `true`, pero al volver a abrir el archivo no
> está. PDFium genera el *content stream* pero no añade objetos indirectos nuevos (XObjects) al
> documento.
>
> Funciona, y es lo que usa la aplicación:
>
> - **Texto** dentro de la página: marcas de agua y numeración.
> - **Anotaciones** (`FPDFPage_CreateAnnot`): resaltados, tinta para la firma dibujada y el
>   recuadro opaco que tapa lo redactado.
> - **Borrado** de objetos del contenido con `FPDFPage_RemoveObject` + `GenerateContent`: es la
>   redacción real, y se comprueba extrayendo el texto otra vez.
> - **Aplanado** con `FPDFPage_Flatten`.
>
> Insertar imágenes (logos, sellos con imagen o firmas escaneadas) necesita escribir el XObject
> a mano en el PDF; queda como la pieza pendiente para cerrar del todo la edición de contenido.

### Módulo 10 · Comprimir y optimizar (E8)

| Función | Dónde | Windows | Android | iOS |
|---|---|---|---|---|
| Recomprimir imágenes | `PiDF.Pdf` | **Hecho** | Planificado | Planificado |
| Subconjuntos de fuentes y limpieza de objetos | `PdfOptimizer` | En curso (limpieza de objetos hecha; falta reducir las fuentes) | En curso (limpieza de objetos hecha; falta reducir las fuentes) | Planificado |

### Módulo 11 · Comparar (E9)

| Función | Dónde | Windows | Android | iOS |
|---|---|---|---|---|
| Comparar dos versiones (informe de cambios) | `PiDF.Pdf` | **Hecho** (página a página, por texto) | — | — |

### Módulo 12 · Convertir (E9)

| Función | Dónde | Windows | Android | iOS |
|---|---|---|---|---|
| PDF a imagen (PNG, JPEG, TIFF) | `PiDF.Pdfium` | Hecho (`render`) | Hecho (compartir PNG) | Planificado |
| PDF a texto | `PiDF.Pdfium` | Hecho (`text`) | Hecho (compartir texto) | Planificado |
| Imagen a PDF | `PiDF.Pdf` | **Hecho** | **Hecho** (Crear un PDF con fotos, una página por foto) | Planificado |

---

## 3. Impresión de etiquetas 4×6 (lo que nos hace distintos)

| Función | Dónde | Windows | Android | iOS |
|---|---|---|---|---|
| Detectar etiquetas 4×6 dentro de una hoja | `PiDF.Labels` | Hecho | Hecho | Planificado |
| Detección por bloques con umbral de estructura | `LabelDetector` | Hecho | Hecho | Planificado |
| Recorte vectorial sin perder calidad | `LabelExtractor` | Hecho | Hecho | Planificado |
| Girar para que salga vertical (288×432) | `LabelExportOptions` | Hecho | Hecho | Planificado |
| Recorte manual arrastrando sobre la hoja | `PiDF.App` | Hecho | **Hecho** (Más → Recortar zona: dos esquinas) | Planificado |
| Lote: todas las etiquetas del documento | `LabelAssistantWindow` | Hecho | Hecho (envía todas las que encuentra) | Planificado |
| Quedarse solo con las páginas de etiquetas | `LabelExtractor.CreateDocument` | Hecho (pestaña Nube → «Solo etiquetas») | Hecho (visor → Más → «Escanear las etiquetas 4×6») | Planificado |
| Historial de los últimos PDF abiertos | `RecentDocuments` (Windows) / `Recientes` (Android) | Hecho (inicio, con miniatura, origen y fecha) | Hecho (inicio, con miniatura y fecha) | Planificado |
| Imprimir a tamaño exacto sin escalar | `PiDF.Printing` | Hecho | — | — |
| Elegir impresora e imprimir | `PiDF.Printing` | Hecho | — | — |

**Importante para portar:** en la impresión remota el PC es quien imprime: el móvil
detecta, recorta y **envía** el PDF ya recortado. Además, el móvil puede imprimir
directamente en las impresoras del propio teléfono con el marco de impresión del
sistema (en Android, `PrintManager`). Por eso `PiDF.Labels` y `PiDF.Cloud` tienen que
ser idénticos en todas las plataformas.

---

## 4. Nube e impresión remota

| Función | Dónde | Windows | Android | iOS |
|---|---|---|---|---|
| Entrar con correo y contraseña | `SupabaseClient` | Hecho | Hecho | Planificado |
| Crear cuenta | igual | Hecho | Hecho | Planificado |
| Crear cuenta y entrar desde la web | `web/` | Hecho (pidf.app) | Hecho (crear la cuenta o entrar, desde «Cuenta») | — |
| Restablecer contraseña con código | igual | Hecho | Hecho (código por correo, en «Cuenta») | Planificado |
| Restaurar la sesión sin escribir la contraseña | `ResumeAsync` | Hecho | Hecho | Planificado |
| Registrar el dispositivo | `register_device` | Hecho | Hecho | Planificado |
| Publicar las impresoras del equipo | `PublishPrintersAsync` | Hecho | — | — |
| Enviar un documento a imprimir | `CloudPrintService.SendAsync` | Hecho | Hecho (desde el propio documento, con las impresoras de todas tus cuentas) | Planificado |
| Imprimir en las impresoras del propio dispositivo | `ImpresoraSistema` / `PrintManager` | Hecho (diálogo de Windows) | Hecho (diálogo de Android: Wi-Fi, USB/OTG, «Guardar como PDF») | Planificado (AirPrint) |
| Cola con reintentos que nunca falla | `PrintQueueAgent` | Hecho | — | — |
| Servidor en segundo plano con bandeja | `TrayIcon` | **Hecho** (al cerrar se queda en la bandeja; su menú abre la cuenta, los equipos, las impresoras compartidas y el servidor) | — | — |
| Elegir impresora para etiquetas y para documentos | `Settings/PrintersWindow` | **Hecho** (se asigna una vez; al imprimir una etiqueta sale el diálogo completo con esa impresora ya elegida) | Planificado | — |
| Historial de 30 días: ver, descargar, borrar | `CloudPrintService` | Hecho | Hecho | Planificado |
| Compartir impresoras con otras personas | `printer_shares` | **Hecho** (panel de la nube: quién puede usar cada impresora y nombre para reconocerla) | Planificado | Planificado |
| Auditoría de cada cambio de estado | `job_events` | **Hecho** (la base de datos la registra y la ventana la muestra) | — | — |
| Plan gratuito y plan con licencia | `my_license` | Hecho | Hecho | Planificado |
| Comprar o renovar la licencia desde la web | Stripe Checkout | **Hecho** (pidf.app/panel, en dólares) | — | — |
| Comprar o renovar desde la app, sin salir a buscar la web | Deeplink `pidf://` + sondeo | **Hecho** (ventana Mi cuenta → Comprar abre el pago) | Hecho (el pago se abre en el navegador, eligiendo puntos o ilimitado) | Planificado |
| Saldo de puntos y su histórico de movimientos | `credit_ledger` | **Hecho** (ventana Mi cuenta) | Hecho (plan y puntos en «Cuenta») | Planificado |
| Plan ilimitado con uso razonable | `licenses.plan` | **Hecho** | Planificado | Planificado |
| Ver los dispositivos con la cuenta abierta | `my_devices` | **Hecho** (ventana Mi cuenta y panel web) | Hecho | Planificado |
| Cerrar la sesión de otros dispositivos | `revoke_device` | **Hecho** (ventana Mi cuenta y panel web) | Hecho | Planificado |

### Contrato para cualquier cliente nuevo

Para enviar algo a imprimir desde una plataforma nueva hacen falta exactamente seis pasos:

1. `POST /auth/v1/token?grant_type=password` → `access_token` y `refresh_token`.
2. `rpc/ensure_account` → identificador de cuenta.
3. `POST /storage/v1/object/print-jobs/{cuenta}/{trabajo}/{archivo}.pdf` → subir el PDF.
4. `POST /rest/v1/print_jobs` con `status: "pending"`, `is_label`, `paper_size`, `sha256`.
5. `GET /rest/v1/print_jobs?select=*` → historial.
6. `DELETE /rest/v1/storage/v1/object/…` y `DELETE /rest/v1/print_jobs?id=eq.…` → borrar.

El estado **se escribe como texto** (`"pending"`, `"claimed"`, `"printing"`, `"printed"`,
`"cancelled"`), porque en la base de datos es un `enum` de PostgreSQL.

---

## 5. Servicios del sistema: qué usa cada plataforma

Esta es la tabla que hay que mirar al añadir un sistema operativo nuevo.

| Necesidad | Windows | Android | iOS / iPadOS |
|---|---|---|---|
| Motor PDF | `pdfium.dll` (x64/ARM64) | `libpdfium.so` (arm64-v8a, x86_64) | `Pdfium.framework` (xcframework) |
| Imprimir | Cola de impresión (`System.Printing`) | Marco de impresión de Android (`PrintManager`); también envía a la nube | No imprime en local: envía a la nube |
| Abrir archivos | `OpenFileDialog` | `FilePicker` de MAUI | `UIDocumentPicker` |
| Guardar archivos | `SaveFileDialog` | `MediaStore` / carpeta Descargas | `UIDocumentPicker` |
| Ajustes | `%LOCALAPPDATA%\PiDF\settings.json` | `Preferences` de MAUI | `NSUserDefaults` |
| Sesión guardada | Ajustes (token de refresco) | `SecureStorage` (Keystore) | `SecureStorage` (Keychain) |
| Segundo plano | `NotifyIcon` en la bandeja | Servicio en primer plano + notificación | No permitido para esto |
| Avisos | Globo de la bandeja | `NotificationCompat` | `UNUserNotificationCenter` |
| Criptografía | CNG / `X509Store` | Keystore + BouncyCastle | Keychain / Secure Enclave |
| OCR | `Windows.Media.Ocr` | ML Kit o Tesseract | Vision (`VNRecognizeTextRequest`) |
| Fuentes | Las del sistema | Las del sistema + `assets/fonts` | Las del sistema |
| Interfaz | WPF + WPF-UI | MAUI | MAUI |
| Textos (i18n) | `.resx` | `.resx` | `.resx` |

---

## 6. Estado por plataforma

| | Windows | Android | iOS |
|---|---|---|---|
| Visor | Hecho | Hecho | Planificado |
| Etiquetas 4×6 | Hecho | Hecho | Planificado |
| Impresión local | Hecho | — | — |
| Nube | Hecho | Hecho | Planificado |
| Servidor de impresión | En curso | — | — |
| Editor completo | En curso (faltan E8–E10) | En curso (herramientas básicas) | Después |

---

## 7. Lista de comprobación para añadir una plataforma

1. Copiar el binario de PDFium para sus arquitecturas y comprobar que `PiDF.Pdfium`
   lo carga con el mismo código.
2. Referenciar `shared/PiDF.Cloud`, `shared/PiDF.Labels` y `shared/PiDF.Core`.
3. Interfaz: visor con paginación, miniaturas, búsqueda y selección.
4. Archivos: abrir y guardar con el selector del sistema.
5. Sesión: guardar el token de refresco en el almacén seguro del sistema.
6. Nube: entrar, enviar, historial, descargar, borrar (los seis pasos del apartado 4).
7. Etiquetas: detectar y recortar **antes** de enviar.
8. Si el sistema lo permite: servidor de impresión (solo Windows y Linux lo permiten
   de forma razonable; Android necesitaría un servicio en primer plano y un plugin de
   impresión del fabricante, e iOS no lo permite).




