# CatÃ¡logo de funciones de Ï€DF

Este documento es **la lista completa de lo que hace Ï€DF**, dÃ³nde vive cada cosa y quÃ©
necesita cada plataforma para hacerlo igual. Sirve para dos cosas:

1. Saber de un vistazo quÃ© estÃ¡ hecho y quÃ© falta.
2. Poder sacar la versiÃ³n de iPhone, iPad o Mac sin tener que reconstruir el
   conocimiento: aquÃ­ estÃ¡ **quÃ© hace falta en cada sistema operativo**.

Estados: **Hecho** (funciona y estÃ¡ probado) Â· **En curso** Â· **Planificado**.

---

## 1. CÃ³mo estÃ¡ organizado el cÃ³digo

| Proyecto | QuÃ© contiene | Â¿Compartido? |
|---|---|---|
| `shared/PiDF.Pdfium` | Interoperabilidad con PDFium: abrir, renderizar, texto, operaciones de pÃ¡gina | SÃ­, salvo el binario nativo |
| `shared/PiDF.Pdf` | Capa documental propia (xref, objetos, escritura) â€” **aÃºn vacÃ­a**, llega en E3 | SÃ­ |
| `shared/PiDF.Labels` | DetecciÃ³n y recorte de etiquetas 4Ã—6 | SÃ­, sin cambios |
| `shared/PiDF.Core` | Utilidades: PNG, CRC32 | SÃ­ |
| `shared/PiDF.Cloud` | SesiÃ³n, cola de impresiÃ³n remota, historial, reintentos | SÃ­, sin cambios |
| `windows/PiDF.Printing` | ImpresiÃ³n real con la cola de Windows | **Solo Windows** |
| `windows/PiDF.App` | Interfaz WPF | **Solo Windows** |
| `windows/PiDF.Cli` | LÃ­nea de comandos y automatizaciÃ³n | **Solo Windows** |
| `android/PiDF.Mobile` | Interfaz MAUI (Android primero, iOS despuÃ©s) | **Android / iOS** |

Regla de oro: **toda la lÃ³gica va en `shared/`**. Una plataforma nueva solo aporta
interfaz, archivos, notificaciones y el binario de PDFium.

---

## 2. MÃ³dulos y funciones

### MÃ³dulo 1 Â· Visor y lectura

| FunciÃ³n | DÃ³nde | Windows | Android | iOS |
|---|---|---|---|---|
| Abrir PDF (incluidos protegidos con contraseÃ±a) | `PiDF.Pdfium` | Hecho | Planificado | Planificado |
| Render por teselas con cachÃ© | `PiDF.App` (WPF) / MAUI | Hecho | Planificado | Planificado |
| Zoom, ajuste de ancho, rotaciÃ³n de vista | igual | Hecho | Planificado | Planificado |
| Miniaturas de pÃ¡ginas | `PiDF.App` + `PdfiumPage` | Hecho | Planificado | Planificado |
| SelecciÃ³n de texto, copiar | `PdfTextPage`, `PdfTextLayout` | Hecho | Planificado | Planificado |
| Buscar en todo el documento | `PdfTextMatch` | Hecho | Planificado | Planificado |
| DiseÃ±os de pÃ¡gina y panel de propiedades | `PiDF.App` | En curso | â€” | â€” |
| NavegaciÃ³n por teclado y lector de pantalla | `PiDF.App` | Planificado (E10) | Planificado | Planificado |

### MÃ³dulo 2 Â· Anotar y comentar (E2)

| FunciÃ³n | DÃ³nde | Windows | Android | iOS |
|---|---|---|---|---|
| Resaltar, subrayar, tachar | `PiDF.Annotations` | **Hecho** (arrastrar sobre la página) | Planificado | Planificado |
| Notas y comentarios con autor y fecha | igual | Planificado | Planificado | Planificado |
| LÃ¡piz, rectÃ¡ngulo, flecha, texto, sello | igual | Planificado | Planificado | Planificado |
| Guardar como anotaciones reales del PDF | `FPDFPage_CreateAnnot` | **Hecho** (probado) | Planificado | Planificado |
| Importar / exportar XFDF | `PiDF.Annotations` | **Hecho** (7 pruebas) | Planificado | Planificado |

### MÃ³dulo 3 Â· Firmar (E5)

| FunciÃ³n | DÃ³nde | Windows | Android | iOS |
|---|---|---|---|---|
| Firma dibujada con ratÃ³n o dedo | `PiDF.Annotations` | Planificado | Planificado | Planificado |
| Sellos de firma reutilizables | igual | Planificado | Planificado | Planificado |
| Firma con certificado PKCS#12 (`.pfx`) | `PiDF.Signing` (nuevo) | Planificado | Planificado | Planificado |
| Certificado del almacÃ©n del sistema | `PiDF.Signing` | Planificado | vÃ­a Keystore | vÃ­a Keychain |
| PAdES B-B / B-T con sello de tiempo RFC 3161 | igual | Planificado | Planificado | Planificado |
| ValidaciÃ³n honesta del resultado | igual | Planificado | Planificado | Planificado |

### MÃ³dulo 4 Â· Editar texto e imÃ¡genes (E4)

| FunciÃ³n | DÃ³nde | Windows | Android | iOS |
|---|---|---|---|---|
| Mover y editar lÃ­neas de texto existentes | `PiDF.Pdf` + PDFium | Planificado | Planificado | Planificado |
| Mover, escalar y sustituir imÃ¡genes | igual | Planificado | Planificado | Planificado |
| Editar enlaces | igual | Planificado | Planificado | Planificado |

### MÃ³dulo 5 Â· Formularios (E6)

| FunciÃ³n | DÃ³nde | Windows | Android | iOS |
|---|---|---|---|---|
| Rellenar campos (texto, casilla, lista, fecha) | `PiDF.Forms` (nuevo) | Planificado | Planificado | Planificado |
| Crear campos nuevos | igual | Planificado | â€” | â€” |
| Aplanar el formulario | igual | Planificado | Planificado | Planificado |
| Importar / exportar FDF y XFDF | igual | Planificado | Planificado | Planificado |

### MÃ³dulo 6 Â· Organizar pÃ¡ginas (E3)

| FunciÃ³n | DÃ³nde | Windows | Android | iOS |
|---|---|---|---|---|
| Mover, duplicar y eliminar pÃ¡ginas | `PiDF.Pdf` | Hecho (eliminar, extraer, girar) | Planificado | Planificado |
| Insertar pÃ¡ginas desde otro PDF | `PiDF.Pdf` | Planificado | Planificado | Planificado |
| Unir, dividir y extraer rangos | `PiDF.Pdf` | Planificado | Planificado | Planificado |
| Marcas de agua y numeraciÃ³n | `PiDF.Pdf` | Planificado | Planificado | Planificado |
| Guardado seguro con copia `.bak` | `PiDF.App` | Hecho | Planificado | Planificado |

### MÃ³dulo 7 Â· OCR (E8)

| FunciÃ³n | DÃ³nde | Windows | Android | iOS |
|---|---|---|---|---|
| Reconocer texto en un PDF escaneado | `PiDF.Ocr` (nuevo) | Planificado | Planificado | Planificado |
| AÃ±adir capa de texto invisible y buscable | igual | Planificado | Planificado | Planificado |
| Detectar el idioma | igual | Planificado | Planificado | Planificado |

### MÃ³dulo 8 Â· Seguridad (E7)

| FunciÃ³n | DÃ³nde | Windows | Android | iOS |
|---|---|---|---|---|
| Cifrado AES-256 al guardar | `PiDF.Pdf` | Planificado | Planificado | Planificado |
| ContraseÃ±a de apertura | `PiDF.Pdf` | Planificado | Planificado | Planificado |
| Permisos (imprimir, copiar, modificar) | `PiDF.Pdf` | Planificado | Planificado | Planificado |

### MÃ³dulo 9 Â· RedacciÃ³n real (E7)

| FunciÃ³n | DÃ³nde | Windows | Android | iOS |
|---|---|---|---|---|
| Marcar zonas y eliminar el contenido de verdad | `PiDF.Pdf` | Planificado | Planificado | Planificado |
| Comprobar que no queda recuperable | `PiDF.Pdf` | Planificado | Planificado | Planificado |

### MÃ³dulo 10 Â· Comprimir y optimizar (E8)

| FunciÃ³n | DÃ³nde | Windows | Android | iOS |
|---|---|---|---|---|
| Recomprimir imÃ¡genes | `PiDF.Pdf` | Planificado | Planificado | Planificado |
| Subconjuntos de fuentes y limpieza de objetos | igual | Planificado | Planificado | Planificado |

### MÃ³dulo 11 Â· Comparar (E9)

| FunciÃ³n | DÃ³nde | Windows | Android | iOS |
|---|---|---|---|---|
| Comparar dos versiones lado a lado | `PiDF.Compare` (nuevo) | Planificado | â€” | â€” |

### MÃ³dulo 12 Â· Convertir (E9)

| FunciÃ³n | DÃ³nde | Windows | Android | iOS |
|---|---|---|---|---|
| PDF a imagen (PNG, JPEG, TIFF) | `PiDF.Pdfium` | Hecho (`render`) | Planificado | Planificado |
| PDF a texto | `PiDF.Pdfium` | Hecho (`text`) | Planificado | Planificado |
| Imagen a PDF | `PiDF.Pdf` | Planificado | Planificado | Planificado |

---

## 3. ImpresiÃ³n de etiquetas 4Ã—6 (lo que nos hace distintos)

| FunciÃ³n | DÃ³nde | Windows | Android | iOS |
|---|---|---|---|---|
| Detectar etiquetas 4Ã—6 dentro de una hoja | `PiDF.Labels` | Hecho | Planificado | Planificado |
| DetecciÃ³n por bloques con umbral de estructura | `LabelDetector` | Hecho | Planificado | Planificado |
| Recorte vectorial sin perder calidad | `LabelExtractor` | Hecho | Planificado | Planificado |
| Girar para que salga vertical (288Ã—432) | `LabelExportOptions` | Hecho | Planificado | Planificado |
| Recorte manual arrastrando sobre la hoja | `PiDF.App` | Hecho | Planificado | Planificado |
| Lote: todas las etiquetas del documento | `LabelAssistantWindow` | Hecho | Planificado | Planificado |
| Imprimir a tamaÃ±o exacto sin escalar | `PiDF.Printing` | Hecho | â€” | â€” |
| Elegir impresora e imprimir | `PiDF.Printing` | Hecho | â€” | â€” |

**Importante para portar:** el mÃ³vil **no imprime**. Detecta, recorta y **envÃ­a** el PDF
ya recortado. La impresiÃ³n la hace el PC. Por eso `PiDF.Labels` y `PiDF.Cloud` tienen que
ser idÃ©nticos en todas las plataformas.

---

## 4. Nube e impresiÃ³n remota

| FunciÃ³n | DÃ³nde | Windows | Android | iOS |
|---|---|---|---|---|
| Entrar con correo y contraseÃ±a | `SupabaseClient` | Hecho | Planificado | Planificado |
| Crear cuenta | igual | Hecho | Planificado | Planificado |
| Restablecer contraseÃ±a con cÃ³digo | igual | Hecho (falta SMTP) | Planificado | Planificado |
| Restaurar la sesiÃ³n sin escribir la contraseÃ±a | `ResumeAsync` | Hecho | Planificado | Planificado |
| Registrar el dispositivo | `register_device` | Hecho | Planificado | Planificado |
| Publicar las impresoras del equipo | `PublishPrintersAsync` | Hecho | â€” | â€” |
| Enviar un documento a imprimir | `CloudPrintService.SendAsync` | Hecho | Planificado | Planificado |
| Cola con reintentos que nunca falla | `PrintQueueAgent` | Hecho | â€” | â€” |
| Servidor en segundo plano con bandeja | `PiDF.App` | En curso (Fase 1) | â€” | â€” |
| Historial de 30 dÃ­as: ver, descargar, borrar | `CloudPrintService` | Hecho | Planificado | Planificado |
| Compartir impresoras con otras personas | `printer_shares` | Planificado (Fase 2) | Planificado | Planificado |
| AuditorÃ­a de cada cambio de estado | `job_events` | Planificado (Fase 1) | â€” | â€” |

### Contrato para cualquier cliente nuevo

Para enviar algo a imprimir desde una plataforma nueva hacen falta exactamente seis pasos:

1. `POST /auth/v1/token?grant_type=password` â†’ `access_token` y `refresh_token`.
2. `rpc/ensure_account` â†’ identificador de cuenta.
3. `POST /storage/v1/object/print-jobs/{cuenta}/{trabajo}/{archivo}.pdf` â†’ subir el PDF.
4. `POST /rest/v1/print_jobs` con `status: "pending"`, `is_label`, `paper_size`, `sha256`.
5. `GET /rest/v1/print_jobs?select=*` â†’ historial.
6. `DELETE /rest/v1/storage/v1/object/â€¦` y `DELETE /rest/v1/print_jobs?id=eq.â€¦` â†’ borrar.

El estado **se escribe como texto** (`"pending"`, `"claimed"`, `"printing"`, `"printed"`,
`"cancelled"`), porque en la base de datos es un `enum` de PostgreSQL.

---

## 5. Servicios del sistema: quÃ© usa cada plataforma

Esta es la tabla que hay que mirar al aÃ±adir un sistema operativo nuevo.

| Necesidad | Windows | Android | iOS / iPadOS |
|---|---|---|---|
| Motor PDF | `pdfium.dll` (x64/ARM64) | `libpdfium.so` (arm64-v8a, x86_64) | `Pdfium.framework` (xcframework) |
| Imprimir | Cola de impresiÃ³n (`System.Printing`) | No imprime: envÃ­a a la nube | No imprime: envÃ­a a la nube |
| Abrir archivos | `OpenFileDialog` | `FilePicker` de MAUI | `UIDocumentPicker` |
| Guardar archivos | `SaveFileDialog` | `MediaStore` / carpeta Descargas | `UIDocumentPicker` |
| Ajustes | `%LOCALAPPDATA%\PiDF\settings.json` | `Preferences` de MAUI | `NSUserDefaults` |
| SesiÃ³n guardada | Ajustes (token de refresco) | `SecureStorage` (Keystore) | `SecureStorage` (Keychain) |
| Segundo plano | `NotifyIcon` en la bandeja | Servicio en primer plano + notificaciÃ³n | No permitido para esto |
| Avisos | Globo de la bandeja | `NotificationCompat` | `UNUserNotificationCenter` |
| CriptografÃ­a | CNG / `X509Store` | Keystore + BouncyCastle | Keychain / Secure Enclave |
| OCR | `Windows.Media.Ocr` | ML Kit o Tesseract | Vision (`VNRecognizeTextRequest`) |
| Fuentes | Las del sistema | Las del sistema + `assets/fonts` | Las del sistema |
| Interfaz | WPF + WPF-UI | MAUI | MAUI |
| Textos (i18n) | `.resx` | `.resx` | `.resx` |

---

## 6. Estado por plataforma

| | Windows | Android | iOS |
|---|---|---|---|
| Visor | Hecho | Planificado | Planificado |
| Etiquetas 4Ã—6 | Hecho | Planificado | Planificado |
| ImpresiÃ³n local | Hecho | â€” | â€” |
| Nube | Hecho | Planificado | Planificado |
| Servidor de impresiÃ³n | En curso | â€” | â€” |
| Editor completo | Planificado (E2â€“E10) | DespuÃ©s | DespuÃ©s |

---

## 7. Lista de comprobaciÃ³n para aÃ±adir una plataforma

1. Copiar el binario de PDFium para sus arquitecturas y comprobar que `PiDF.Pdfium`
   lo carga con el mismo cÃ³digo.
2. Referenciar `shared/PiDF.Cloud`, `shared/PiDF.Labels` y `shared/PiDF.Core`.
3. Interfaz: visor con paginaciÃ³n, miniaturas, bÃºsqueda y selecciÃ³n.
4. Archivos: abrir y guardar con el selector del sistema.
5. SesiÃ³n: guardar el token de refresco en el almacÃ©n seguro del sistema.
6. Nube: entrar, enviar, historial, descargar, borrar (los seis pasos del apartado 4).
7. Etiquetas: detectar y recortar **antes** de enviar.
8. Si el sistema lo permite: servidor de impresiÃ³n (solo Windows y Linux lo permiten
   de forma razonable; Android necesitarÃ­a un servicio en primer plano y un plugin de
   impresiÃ³n del fabricante, e iOS no lo permite).




