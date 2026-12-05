# πDF

**Editor de PDF libre para Windows.** Gratis, sin límites, sin marca de agua, sin cuenta y sin conexión obligatoria.

πDF se pronuncia *PiDF*. Está construido sobre [PDFium](https://pdfium.googlesource.com/pdfium/) (el motor de PDF de Chrome y Edge) y una capa documental propia que aporta lo que PDFium no hace: cifrado AES-256 al guardar, creación de formularios, firmas digitales PAdES y reescritura limpia del archivo.

> **Estado: E1 — visor.** El visor ya permite abrir, navegar con miniaturas,
> seleccionar y copiar texto y buscar en todo el documento. La detección e impresión
> de etiquetas 4×6 está completa y probada con hardware real. Los módulos de
> anotación, edición, firma, formularios, seguridad, OCR y conversión están
> planificados y se implementan en las siguientes entregas (ver [Hoja de ruta](#hoja-de-ruta)).

---

## Lo que πDF será (y por qué)

Los editores de PDF gratuitos suelen limitar lo importante: 3 páginas al convertir, marca de agua en la salida, funciones de formularios y firma detrás de un pago. πDF parte de la premisa contraria:

- **Sin límites** de páginas, tamaño de archivo, lotes ni marca de agua.
- **Sin telemetría** ni cuentas: funciona completamente offline.
- **Firma digital de verdad**: PAdES B-B/B-T/B-LT, certificados PKCS#12 y del almacén de Windows, sellado de tiempo RFC 3161 y validación que dice la verdad (incluido *"válida, firmante no verificado"* cuando el certificado es autofirmado).
- **Redacción real**: el contenido marcado se elimina del archivo, no se tapa.
- **Licencia GPL-3.0**: el código y las mejoras siguen siendo libres.

## Estado actual

| Módulo | Estado |
|---|---|
| Visor: abrir, teselas, zoom, ajuste de ancho, navegación, PDFs con contraseña | **Hecho** |
| **Visor: selección de texto, copiar, buscar, miniaturas** | **Hecho** |
| Edición de páginas: girar, mover, eliminar, extraer, guardar con copia `.bak` | **Hecho** |
| **Etiquetas 4×6**: detección automática, recorte vectorial, impresión directa | **Hecho** |
| **Recorte manual**: arrastrar una zona sobre la hoja para imprimir o guardar | **Hecho** |
| **Impresión**: selección de impresora, tamaño exacto, rotación automática | **Hecho** |
| **Anotar**: resaltar, subrayar, tachar, recuadro, nota, fecha, lápiz y flecha | **Hecho** |
| **OCR**: reconocer el texto de un escaneo con el motor de Windows y guardarlo | **Hecho** |
| **Comprimir**: recomprimir las páginas a JPEG conservando el tamaño | **Hecho** |
| **Formularios**: listar y rellenar los campos de un AcroForm | **Hecho** |
| **Insertar**, **comparar** versiones e **imágenes a PDF** | **Hecho** |
| CLI: `info`, `render`, `text`, `find`, `labels`, `diagnose`, `crop`, `print`, `printers` | **Hecho** |
| **Nube**: sesión, cola de impresión remota, historial con retención de 30 días | **Núcleo hecho**, interfaz en curso (E-nube) |
| Visor: diseños de página y panel de propiedades | En curso (E1) |
| App Android (MAUI): nube + visor básico | En curso |
| Anotar y comentar + XFDF | Anotar **hecho**; XFDF pendiente (E2) |
| Organizar páginas, unir, dividir, marcas de agua | Organizar **hecho**; marcas de agua pendientes (E3) |
| Editar texto e imágenes | Planificado (E4) |
| Firmar (dibujada y con certificado) | Planificado (E5) |
| Formularios (rellenar y crear) | Rellenar **hecho** (E6); crear, pendiente |
| Cifrado, permisos y redacción real | Planificado (E7) |
| Conversión y comparación | **Hecho** (E9) |
| Lanzamiento 1.0 | Planificado (E10) |

## Requisitos

**Para usar la aplicación:** Windows 10 22H2 o Windows 11 (x64 o ARM64), 4 GB de RAM, 500 MB de disco.

**Para compilar:** [.NET SDK 10](https://dotnet.microsoft.com/download) y PowerShell 7 (o Windows PowerShell 5.1).

> Windows 7 y 8.1 no están soportados: llevan sin recibir parches de seguridad desde 2020 y 2023, y las pilas modernas (.NET 10, WPF moderno, TLS actual) no funcionan ahí.

## Compilar y ejecutar

```powershell
# 1. Prepara el entorno (certificado de desarrollo + PDFium)
pwsh build/new-dev-cert.ps1
pwsh build/fetch-pdfium.ps1

# 2. Compila, firma y ejecuta
pwsh build/build.ps1 -Run -Document "C:\ruta\a\tu.pdf"
```

Si prefieres el ciclo manual:

```powershell
dotnet build
pwsh build/sign.ps1 -Path windows/PiDF.App/bin/Debug/net10.0-windows
dotnet run --project windows/PiDF.App -- "C:\ruta\a\tu.pdf"
```

### Smart App Control y firma Authenticode

Windows 11 con **Smart App Control** activo bloquea los ejecutables y DLL que no
tienen reputación **ni firma válida**. Además, la política solo acepta cadenas de
confianza que conoce: **un certificado autofirmado instalado únicamente en el
almacén del usuario no basta**, y el binario sigue bloqueado.

Por eso hay dos pasos:

```powershell
# 1. Crear el certificado de desarrollo (una sola vez)
pwsh build/new-dev-cert.ps1

# 2. Confiarlo en el equipo (pide permiso de administrador, una sola vez)
pwsh build/trust-dev-cert.ps1
```

`trust-dev-cert.ps1` instala **solo la clave pública** en `LocalMachine\Root` y
`LocalMachine\TrustedPublisher`. No desactiva Smart App Control: únicamente hace que
Windows acepte los binarios firmados con ese certificado. Se puede deshacer con
`-Remove`.

Sin ese paso, `dotnet build` funciona pero Windows puede no dejar ejecutar el
resultado (código `0x800711C7`, «una directiva de Control de aplicaciones bloqueó
este archivo»).

**Importante, comprobado en un equipo real:** confiar el certificado autofirmado en
el equipo **no basta**. Smart App Control exige firmas emitidas por una CA pública
(«Enterprise signing level»), así que un certificado propio, aunque esté en
`LocalMachine\Root` y `TrustedPublisher` y la firma valide como `Valid`, se sigue
bloqueando. Además, el bloqueo aparece sobre todo en los binarios recién
compilados: el mismo archivo puede ejecutarse y, tras una recompilación, quedar
bloqueado otra vez.

**Decisión del proyecto: firmar con un certificado de CA pública gratuito para
código abierto.** Los pasos, requisitos y cómo comprobarlo están en
[docs/firma.md](docs/firma.md) (SignPath Foundation o Certum Open Source). Mientras
llega el certificado, el desarrollo diario se hace así:

- **Desarrollo diario:** lanzar la aplicación con el host de .NET, que está firmado
  por Microsoft y sí está permitido:

  ```powershell
  pwsh build/run.ps1 -Document C:\ruta\documento.pdf
  # equivale a: dotnet PiDF.dll documento.pdf
  ```

- Las pruebas cargan las bibliotecas propias desde memoria (`PIDF_LOAD_FROM_MEMORY`,
  activado por omisión en el proyecto de pruebas) para esquivar la comprobación del
  cargador de archivos.

- **Publicación:** en cuanto existan los secretos del certificado, CI firma x64 y
  ARM64 y verifica la firma. No hay que tocar nada más.

El certificado de desarrollo sirve **solo para tu equipo**. No lo uses para
distribuir πDF: cualquiera con su clave privada podría firmar código en nombre del
proyecto.

## Estructura del repositorio

```
shared/                  Código reutilizable en todas las plataformas (net10.0)
  PiDF.Core/             Utilidades (escritor PNG, CRC)
  PiDF.Pdfium/           Interoperabilidad con PDFium: render, texto, objetos
  PiDF.Pdf/              Capa documental propia: lector/escritor, cifrado, firmas
  PiDF.Labels/           Detección de etiquetas y recorte vectorial
  PiDF.Cloud/            Nube: sesión, impresión remota e historial (Supabase)
windows/                 Aplicación de escritorio
  PiDF.App/              WPF (Fluent 2): visor, asistente de etiquetas
  PiDF.Printing/         Impresión a tamaño exacto y selección de impresora
  PiDF.Cli/              Herramientas de línea de comandos
android/                 App móvil (MAUI) — ver android/README.md
supabase/                Esquema, políticas y cola de la nube (SQL)
tests/                   Pruebas (xUnit v3)
build/                   Scripts de dependencias nativas, firma y empaquetado
docs/                    Documentación técnica
third_party/             Binarios descargados (ignorados por git)
```

Documentación: [etiquetas 4×6](docs/etiquetas.md) ·
[nube e impresión remota](docs/nube.md) · [firma de código](docs/firma.md) ·
[catálogo de funciones por plataforma](docs/funciones.md).

## Herramientas de línea de comandos

```powershell
pidf info documento.pdf
pidf render documento.pdf salida.png --page 2 --dpi 150

# Etiquetas 4×6: detectar, guardar o imprimir directamente
pidf labels factura.pdf
pidf labels lote.pdf --out salida --separate --png
pidf labels lote.pdf --print --printer "Zebra ZD421"

# Diagnóstico: por qué una página no se detecta como etiqueta
pidf diagnose factura.pdf --page 1

# Texto: extraer y buscar
pidf text factura.pdf --page 1
pidf text factura.pdf --out factura.txt
pidf find factura.pdf "total" --whole

pidf printers
```

Detalles en [docs/etiquetas.md](docs/etiquetas.md).

## El visor

| Acción | Cómo |
|---|---|
| Seleccionar texto | Arrastra con el ratón sobre la página |
| Seleccionar una palabra | Doble clic sobre ella |
| Seleccionar todo el texto de la página | Ctrl+A |
| Copiar la selección | Ctrl+C (fuera de un cuadro de texto) |
| Buscar | Ctrl+F, escribe y pulsa Intro |
| Siguiente / anterior coincidencia | F3 / Mayús+F3 |
| Quitar la selección o cerrar la búsqueda | Esc |
| Ir a una página | Clic en su miniatura, o el número de página de la barra |
| Mostrar u ocultar miniaturas | Botón **Miniaturas** |
| Zoom | Ctrl + rueda, `+` y `−`, o **Ajustar ancho** |

La búsqueda recorre **todas las páginas**, resalta cada coincidencia en ámbar (la
activa en un tono más fuerte) y salta a la página correspondiente. La extracción de
texto y la búsqueda las hace PDFium, así que el texto sigue siendo seleccionable
aunque el PDF venga de un escaneo con capa OCR.

## Hoja de ruta

| Entrega | Contenido |
|---|---|
| **E0** | Fundación: solución, CI, interop PDFium, lienzo por teselas |
| **E1** | Visor 1.0: búsqueda, paneles, selección de texto, diseños de página — **hecho**: selección, copia, búsqueda y miniaturas |
| **E2** | Anotación y comentarios, import/export XFDF |
| **E3** | Núcleo documental propio + organizar páginas |
| **E4** | Editar texto, imágenes y enlaces existentes |
| **E5** | Firmas: dibujada y con certificado (PAdES) |
| **E6** | Formularios AcroForm |
| **E7** | Seguridad y redacción real |
| **E8** | OCR offline y compresión |
| **E9** | Conversión y comparación de documentos |
| **E10** | Lanzamiento 1.0: instalador, winget, accesibilidad, i18n |

## Licencia

πDF se distribuye bajo **GNU General Public License v3.0 o posterior** (ver [LICENSE](LICENSE)).

Las dependencias de terceros usan licencias compatibles (BSD-3, MIT, Apache-2.0 y MPL-2.0) y **ninguna requiere pago ni impone límites de uso**. El detalle está en [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

---

## Descargas

Las versiones publicadas están en <https://github.com/CharlsAlertOK/PiDF/releases>:
comprimidos de Windows (x64 y ARM64) y el APK de Android, generados por el flujo de
publicación del repositorio.

## Firma de código

Los binarios de Windows se firman con **SignPath Foundation**, que ofrece firma
gratuita a proyectos de código abierto, para que Windows no los bloquee como
software desconocido. Mientras la solicitud está en trámite, las versiones salen sin
firmar y Windows Smart App Control puede bloquearlas.
