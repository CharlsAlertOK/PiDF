# πDF

**Editor de PDF libre para Windows y Android.** Gratis, sin marca de agua, sin límite de páginas y sin cuenta para lo esencial.

Un proyecto de **Tech Solutions LLC**, autor y titular de la aplicación, de la web `pidf.app` y de la nube.

![La ventana de πDF con un PDF abierto](docs/img/ventana.jpg)

πDF se pronuncia *PiDF*. Está construido sobre [PDFium](https://pdfium.googlesource.com/pdfium/) (el motor de PDF de Chrome y Edge) y una capa documental propia para lo que el motor no hace: unir, dividir, insertar, comparar, generar PDF desde imágenes y escribir anotaciones reales.

## En qué punto está

El desarrollo va por **E10 de E11**. Hoy el catálogo marca **82 funciones hechas en Windows** (y una en curso) y **46 en Android**; el detalle función a función está en el [catálogo por plataforma](docs/funciones.md).

| | Windows | Android |
|---|---|---|
| Hechas | **82** | **46** |
| En curso | 1 | 3 |
| Pendientes | 0 | 23 |
| No aplican todavía | 0 | 11 |
| Pruebas automáticas | **202**, en verde en cada push | — |

### Hoja de ruta por módulos

✅ hecho · 🚧 en curso · ⬜ pendiente · ➖ no aplica en esa plataforma

| Módulo (funciones) | Windows | Android |
|---|---|---|
| Visor y lectura (8) | 8 ✅ | 4 ✅ · 3 ⬜ · 1 ➖ |
| Anotar y comentar (5) | 5 ✅ | 3 ✅ · 1 🚧 · 1 ⬜ |
| Firmar (6) | 6 ✅ | 1 ✅ · 1 🚧 · 3 ⬜ · 1 ➖ |
| Editar texto e imágenes (6) | 6 ✅ | 2 ✅ · 4 ⬜ |
| Formularios (4) | 4 ✅ | 3 ✅ · 1 ➖ |
| Organizar páginas (8) | 8 ✅ | 7 ✅ · 1 ⬜ |
| OCR (4) | 4 ✅ | 4 ⬜ |
| Seguridad (3) | 3 ✅ | 3 ✅ |
| Redacción real (2) | 2 ✅ | 2 ✅ |
| Comprimir y optimizar (2) | 1 ✅ · 1 🚧 | 1 🚧 · 1 ⬜ |
| Comparar (1) | 1 ✅ | 1 ➖ |
| Convertir (3) | 3 ✅ | 3 ✅ |
| Etiquetas 4×6 (10) | 10 ✅ | 8 ✅ · 2 ➖ |
| Nube, cuenta y dispositivos (21) | 21 ✅ | 10 ✅ · 6 ⬜ · 5 ➖ |

El detalle función a función, con la columna de iOS para cuando toque, está en el
[catálogo completo](docs/funciones.md). En Android, el certificado del almacén del sistema se
resuelve con el **Keystore** propio de la plataforma, así que esa función no aparece como pendiente.

**Lo que ya funciona en Windows:**

- **Visor** con teselas, zoom, miniaturas, ajuste de ancho, PDFs con contraseña, selección de texto, copiar, buscar en todo el documento y un **panel de propiedades** con metadatos y medidas.
- **Documento nuevo**: hoja en blanco, **añadir páginas en blanco** y meter **imágenes como páginas completas**.
- **Anotar**: resaltar, subrayar, tachar, recuadro, nota con autor y fecha, flecha, lápiz, sello de firma y **firma dibujada** con el ratón (se puede recordar para reutilizarla). Se guardan como anotaciones reales del PDF y se pueden **exportar e importar en XFDF**.
- **Organizar**: girar, mover, eliminar, extraer, unir, **dividir** (una página por archivo, partes iguales o los **tramos** que escribas), **insertar** un PDF en medio de otro, **insertar imágenes**, **marcas de agua** y **numeración** de páginas.
- **Etiquetas 4×6**: detección automática en la hoja, recorte vectorial, recorte manual y **lote**; impresión a tamaño exacto o envío a la nube.
- **Impresoras**: ventana para decir **cuál es la de etiquetas y cuál la de documentos**, con el tamaño de etiqueta. «Imprimir etiqueta» abre siempre el **diálogo de Windows** (impresora, copias y detalles) con la de etiquetas ya elegida.
- **Cuenta** con avatar redondo arriba a la derecha: entrar o crear la cuenta, plan y puntos, **comprar o renovar** desde la app, equipos con la sesión abierta, personas e impresoras compartidas con nombre propio.
- **Bandeja del sistema**: al cerrar la ventana, πDF se queda en la bandeja y el servidor de impresión sigue funcionando; el menú del icono abre la cuenta, los equipos, las impresoras y el servidor.
- **OCR propio**: Tesseract 5 viaja con la aplicación (no depende de los paquetes de idioma de Windows) y, si faltan los datos, **los descarga sola**. Reconoce un escaneo, guarda el texto y **añade una capa de texto invisible**; además convierte **varias imágenes** en un PDF de texto (o con la imagen y el texto buscable).
- **Redactar**: borra el contenido de una zona de verdad y tapa el hueco con un recuadro negro; el texto deja de poder extraerse.
- **Seguridad**: contraseña de apertura, permisos y cifrado **AES-256**.
- **Comprimir** recomprimiendo las páginas a JPEG sin cambiar el tamaño de página.
- **Formularios**: lista, rellena, **crea campos nuevos**, **aplana** los de un AcroForm e **importa y exporta FDF**.
- **Comparar** dos versiones con un informe de líneas añadidas y quitadas.
- **Imágenes a PDF** con una página por imagen.
- **Nube**: sesión, impresión remota, historial de 30 días, licencias y dispositivos.

**Lo que ya funciona en Android:** entrar con correo, continuar la sesión, enviar un PDF (con detección y recorte de etiquetas 4×6), **imprimir en las impresoras del propio móvil con el diálogo de Android** (Wi-Fi, USB/OTG, «Guardar como PDF»), historial con descarga y borrado, visor nítido a la resolución de la pantalla y **zoom con pellizco o doble toque**, buscar, girar, extraer, **dividir (una página por archivo o por tramos)**, borrar, mover e insertar páginas, **añadir una página en blanco**, unir, guardar PNG y texto, anotar (resaltar, recuadro, flecha, lápiz, nota), sello de firma, **firma dibujada con el dedo** (y recordada para reutilizarla), escribir texto, tapar zonas, **redactar una zona de verdad** (borra el contenido y avisa de cuántos objetos quitó), **recortar una zona de la hoja**, **crear una hoja en blanco**, **convertir fotos en un PDF tamaño carta**, **rellenar, aplanar y pasar a FDF los formularios**, **proteger con contraseña AES-256** (todo o solo lectura), **marca de agua y numeración** y **comprimir** limpiando objetos de sobra.

**Lo que falta** está en la [hoja de ruta](#hoja-de-ruta). En **Windows** solo queda una cosa **en curso** —reducir los subconjuntos de fuentes al limpiar el documento— y ninguna pendiente. En **Android** falta llevar la edición de imágenes y enlaces, el OCR, la firma con certificado y buena parte de la nube desde el móvil.

## Descargas

- **Web oficial:** <https://pidf.app> — descarga de Windows (x64 y ARM64) y Android, cuenta, panel y consola de administración.
- **Versiones:** <https://github.com/CharlsAlertOK/PiDF/releases>

La app de escritorio es gratis y no necesita cuenta. La **nube** (imprimir desde el móvil en la impresora de tu PC) sí pide una cuenta: hay un plan de **puntos** desde 1,99 $/mes y un plan **ilimitado** por 3,99 $/mes. Todo el código es GPL-3.0.

## Precio

Editar, anotar, firmar, pasar OCR y recortar etiquetas 4×6 en tu propio equipo es **gratis para siempre**. Solo se paga el servidor que hace de puente entre tus dispositivos. Precios en **dólares (USD)**; el impuesto que corresponda se calcula al pagar.

| Plan | Precio | Para quién |
|---|---|---|
| **Gratis** | 0 $ | Todo lo local, sin cuenta y sin límites |
| **Puntos** | **1,99 $/mes** (19,99 $/año) | 100 puntos al mes; imprimir a distancia gasta 1 por trabajo |
| **Puntos sueltos** | **4,99 $ = 300 puntos** | Compra única para quien no quiere suscripción; valen 12 meses |
| **Ilimitado** | **3,99 $/mes** (29,99 $/año) | Uso razonable hasta 2.000 páginas al mes |

- Una cuenta vale para **todos los equipos que quieras**: Windows, Android y la web a la vez.
- En el panel y en la app ves **qué dispositivos tienen la sesión abierta** y puedes cerrar los
  demás, incluido el truco de cerrar «las sesiones más recientes» desde el equipo más antiguo.
- Se puede comprar **desde la web y desde la propia aplicación**, sin buscar la página.
- Los cálculos de coste, margen y punto de equilibrio están en [docs/licencias.md](docs/licencias.md).

## Firma de código

Windows pone dos filtros distintos a los ejecutables sin reputación:

| Filtro | Qué hace | ¿Se puede continuar? |
|---|---|---|
| **SmartScreen** | Avisa de «editor desconocido» al descargar o instalar | Sí: «Más información → Ejecutar de todas formas» |
| **Smart App Control** | **Bloquea** el arranque con el código `0x800711C7` | **No**: no hay botón para continuar |

**Estado: en trámite.** Las versiones salen sin firmar. En un equipo con Smart App Control **activado**, la app no arranca, y el bloqueo no depende de cómo se lance: salta al cargar `PiDF.dll`, así que ni `PiDF.exe` ni `dotnet PiDF.dll` se libran, y firmar con un certificado propio tampoco lo evita (comprobado: `Set-AuthenticodeSignature` con el certificado de desarrollo da el mismo `0x800711C7`).

Las salidas, mientras no haya una firma de confianza:

- **Usar la app en un equipo con Smart App Control activo:** `build/run-sandbox.ps1` la abre en **Windows Sandbox**, una máquina virtual aparte. La política se hereda del equipo, así que en algunos casos sigue activa dentro; el script informa de lo que encuentra (`%TEMP%\pidf-sandbox\compartido\resultado.txt`). `build/run.ps1` lo usa solo cuando detecta la política activada.
- **Comprobar el estado:** Configuración → Seguridad de Windows → Control de aplicaciones y navegador. Si aparece **Activado**, el interruptor está deshabilitado: no se puede apagar sin reinstalar Windows.
- **Publicar:** la Microsoft Store (firma Microsoft) o un certificado de CA pública. Es la única salida que funciona en cualquier equipo.

El procedimiento técnico (qué opciones hay, qué cuesta cada una y cómo comprobar una firma) está en [docs/firma.md](docs/firma.md).

## Requisitos

**Para usar la aplicación:** Windows 10 2004 (build 19041) o posterior y Windows 11, x64 o ARM64. 4 GB de RAM y 500 MB de disco.

**Para compilar:** [.NET SDK 10](https://dotnet.microsoft.com/download) y PowerShell 7 (o Windows PowerShell 5.1).

> Windows 7 y 8.1 no están soportados: sin parches de seguridad desde 2020 y 2023, y las pilas modernas (.NET 10, WPF con Mica, TLS actual) no funcionan ahí.

## Compilar, ejecutar y probar

```powershell
# 1. Prepara el entorno (certificado de desarrollo + PDFium)
pwsh build/new-dev-cert.ps1
pwsh build/fetch-pdfium.ps1

# 2. Compila, firma y ejecuta con un documento
pwsh build/build.ps1 -Run -Document "C:\ruta\a\tu.pdf"

# 3. Si Smart App Control bloquea el arranque, prueba en un Windows limpio
pwsh build/run-sandbox.ps1 -Document "C:\ruta\a\tu.pdf"

# 4. Pruebas (202)
pwsh build/test.ps1
```

Ciclo manual:

```powershell
dotnet build windows/PiDF.App/PiDF.App.csproj
dotnet run --project windows/PiDF.Cli -- info "C:\ruta\a\tu.pdf"
dotnet run --project tests/PiDF.Tests
```

Si Windows bloquea el `.exe` recién compilado (`0x800711C7`), ejecuta con el host de .NET, que está firmado por Microsoft:

```powershell
pwsh build/run.ps1 -Document C:\ruta\documento.pdf
```

> Con Smart App Control activo, **no firmes** los binarios de desarrollo: la firma con un certificado propio hace que Windows los bloquee, mientras que sin firmar arrancan. `build/build.ps1` ya no firma salvo que se pida `-Sign`.

## Estructura del repositorio

```
shared/                  Código reutilizable en todas las plataformas (net10.0)
  PiDF.Core/             Utilidades (escritor PNG, CRC)
  PiDF.Pdfium/           Interoperabilidad con PDFium: render, texto, anotaciones, operaciones de página
  PiDF.Pdf/              Capa documental: unir, dividir, comparar, imágenes a PDF y anotaciones
  PiDF.Annotations/      Modelo de anotaciones y XFDF
  PiDF.Labels/           Detección de etiquetas 4×6 y recorte vectorial
  PiDF.Cloud/            Nube: sesión, impresión remota e historial (Supabase)
windows/
  PiDF.App/              WPF + WPF-UI (Fluent 2, Mica): visor y herramientas
  PiDF.Printing/         Impresión a tamaño exacto y selección de impresora
  PiDF.Cli/              Herramientas de línea de comandos
android/                 App móvil (MAUI) — ver android/README.md
web/                     La web de pidf.app (Worker de Cloudflare)
supabase/                Esquema, políticas, cola de impresión y consola de administración
tests/                   Pruebas (xUnit v3)
build/                   Scripts de dependencias nativas, firma y empaquetado
docs/                    Documentación técnica
third_party/             Binarios descargados (ignorados por git)
```

Documentación: [catálogo de funciones](docs/funciones.md) · [herramientas del editor](docs/herramientas.md) · [etiquetas 4×6](docs/etiquetas.md) · [nube e impresión remota](docs/nube.md) · [consola de administración](docs/admin.md) · [seguridad](docs/seguridad.md) · [firma de código](docs/firma.md).

## La interfaz de Windows

Arriba, una barra con lo de todos los días y **siete pestañas** al estilo de un editor moderno: **Ver**, **Editar**, **Comentar**, **Página**, **Proteger**, **Convertir** y **Nube**. Cada pestaña descubre debajo sus herramientas con icono grande y etiqueta, así que nada queda escondido en un menú. Abajo, una barra de estado con la página y el mensaje del momento.

| Acción | Cómo |
|---|---|
| Abrir, guardar, imprimir | Botones de la barra superior · Ctrl+O, Ctrl+S, Ctrl+P |
| Buscar | Lupa de la barra superior · Ctrl+F · Intro y Mayús+Intro para navegar |
| Cambiar de página | Ctrl+RePág / Ctrl+AvPág · Ctrl+Inicio / Ctrl+Fin · o el número en la barra de estado |
| Zoom | Ctrl + rueda · `+` / `−` · Ctrl+0 para el 100 % |
| Anotar | Pestaña **Comentar**: la herramienta se queda activa y dibujas sobre la página |
| Editar el contenido | Pestaña **Editar**: imagen, marca de agua, numeración, campos, firma |
| Recortar una zona | Pestaña **Página** → Recortar, y arrastra sobre la hoja |
| Contraseña o redacción | Pestaña **Proteger** |
| OCR, comprimir, exportar | Pestaña **Convertir** |
| Impresión remota y etiquetas | Pestaña **Nube** |

## Herramientas de línea de comandos

```powershell
pidf info documento.pdf
pidf render documento.pdf salida.png --page 2 --dpi 150
pidf text documento.pdf --out documento.txt
pidf find documento.pdf "total" --whole
pidf merge salida.pdf a.pdf b.pdf
pidf insert salida.pdf a.pdf b.pdf --after 2
pidf extract entrada.pdf salida.pdf --pages 2-4
pidf split entrada.pdf --out carpeta --every 2
pidf compare a.pdf b.pdf
pidf rotate entrada.pdf salida.pdf --degrees 90 --all
pidf labels lote.pdf --out salida --separate --png
pidf labels lote.pdf --print --printer "Zebra ZD421"
pidf diagnose factura.pdf --page 1
pidf printers
```

## Hoja de ruta

| Entrega | Contenido | Estado |
|---|---|---|
| **E0** | Fundación: solución, CI, interop PDFium, lienzo por teselas | Hecho |
| **E1** | Visor: búsqueda, miniaturas, selección de texto, propiedades | Hecho |
| **E2** | Anotar y comentar, XFDF | Hecho |
| **E3** | Organizar páginas, unir, dividir, insertar, marcas de agua y numeración | Hecho |
| **E4** | Editar texto, imágenes y enlaces | Hecho |
| **E5** | Firmas dibujada y con certificado (PAdES) | **Hecho**: dibujada, certificado del `.pfx` o del almacén de Windows, sello de tiempo y comprobación de firmas |
| **E6** | Formularios AcroForm | Hecho |
| **E7** | Seguridad y redacción real | Hecho (redacción y cifrado AES-256) |
| **E8** | OCR y compresión | Hecho, salvo recortar los subconjuntos de fuentes al limpiar (en curso) |
| **E9** | Conversión y comparación | Hecho |
| **E10** | Lanzamiento 1.0: instalador MSIX, winget, accesibilidad, i18n | En curso (cuenta de la Store en verificación) |
| **E11** | Cuenta, planes de puntos e ilimitado, compra desde la app y control de dispositivos | **Hecho** (precios en [licencias.md](docs/licencias.md)) |

## Autoría

πDF lo crea y lo mantiene **Tech Solutions LLC**, que es su autor, creador y titular: el
programa, la web `pidf.app` y el servicio de nube. La licencia GPL-3.0 garantiza que
cualquiera pueda usar, estudiar, modificar y redistribuir el código; la titularidad del
proyecto y de la marca sigue siendo de Tech Solutions LLC.

## Licencia

πDF se distribuye bajo **GNU General Public License v3.0 o posterior** (ver [LICENSE](LICENSE)).

Las dependencias de terceros usan licencias compatibles (BSD-3, MIT, Apache-2.0 y MPL-2.0) y **ninguna requiere pago ni impone límites de uso**. El detalle está en [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
