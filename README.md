# Ï€DF

**Editor de PDF libre para Windows.** Gratis, sin lÃ­mites, sin marca de agua, sin cuenta y sin conexiÃ³n obligatoria.

Ï€DF se pronuncia *PiDF*. EstÃ¡ construido sobre [PDFium](https://pdfium.googlesource.com/pdfium/) (el motor de PDF de Chrome y Edge) y una capa documental propia que aporta lo que PDFium no hace: cifrado AES-256 al guardar, creaciÃ³n de formularios, firmas digitales PAdES y reescritura limpia del archivo.

> **Estado: E1 â€” visor.** El visor ya permite abrir, navegar con miniaturas,
> seleccionar y copiar texto y buscar en todo el documento. La detecciÃ³n e impresiÃ³n
> de etiquetas 4Ã—6 estÃ¡ completa y probada con hardware real. Los mÃ³dulos de
> anotaciÃ³n, ediciÃ³n, firma, formularios, seguridad, OCR y conversiÃ³n estÃ¡n
> planificados y se implementan en las siguientes entregas (ver [Hoja de ruta](#hoja-de-ruta)).

---

## Lo que Ï€DF serÃ¡ (y por quÃ©)

Los editores de PDF gratuitos suelen limitar lo importante: 3 pÃ¡ginas al convertir, marca de agua en la salida, funciones de formularios y firma detrÃ¡s de un pago. Ï€DF parte de la premisa contraria:

- **Sin lÃ­mites** de pÃ¡ginas, tamaÃ±o de archivo, lotes ni marca de agua.
- **Sin telemetrÃ­a** ni cuentas: funciona completamente offline.
- **Firma digital de verdad**: PAdES B-B/B-T/B-LT, certificados PKCS#12 y del almacÃ©n de Windows, sellado de tiempo RFC 3161 y validaciÃ³n que dice la verdad (incluido *"vÃ¡lida, firmante no verificado"* cuando el certificado es autofirmado).
- **RedacciÃ³n real**: el contenido marcado se elimina del archivo, no se tapa.
- **Licencia GPL-3.0**: el cÃ³digo y las mejoras siguen siendo libres.

## Estado actual

| MÃ³dulo | Estado |
|---|---|
| Visor: abrir, teselas, zoom, ajuste de ancho, navegaciÃ³n, PDFs con contraseÃ±a | **Hecho** |
| **Visor: selecciÃ³n de texto, copiar, buscar, miniaturas** | **Hecho** |
| EdiciÃ³n de pÃ¡ginas: girar, mover, eliminar, extraer, guardar con copia `.bak` | **Hecho** |
| **Etiquetas 4Ã—6**: detecciÃ³n automÃ¡tica, recorte vectorial, impresiÃ³n directa | **Hecho** |
| **Recorte manual**: arrastrar una zona sobre la hoja para imprimir o guardar | **Hecho** |
| **ImpresiÃ³n**: selecciÃ³n de impresora, tamaÃ±o exacto, rotaciÃ³n automÃ¡tica | **Hecho** |
| CLI: `info`, `render`, `text`, `find`, `labels`, `diagnose`, `crop`, `print`, `printers` | **Hecho** |
| **Nube**: sesiÃ³n, cola de impresiÃ³n remota, historial con retenciÃ³n de 30 dÃ­as | **NÃºcleo hecho**, interfaz en curso (E-nube) |
| Visor: diseÃ±os de pÃ¡gina y panel de propiedades | En curso (E1) |
| App Android (MAUI): nube + visor bÃ¡sico | Planificado |
| Anotar y comentar + XFDF | Planificado (E2) |
| Organizar pÃ¡ginas, unir, dividir, marcas de agua | Planificado (E3) |
| Editar texto e imÃ¡genes | Planificado (E4) |
| Firmar (dibujada y con certificado) | Planificado (E5) |
| Formularios (rellenar y crear) | Planificado (E6) |
| Cifrado, permisos y redacciÃ³n real | Planificado (E7) |
| OCR offline y compresiÃ³n | Planificado (E8) |
| ConversiÃ³n y comparaciÃ³n | Planificado (E9) |
| Lanzamiento 1.0 | Planificado (E10) |

## Requisitos

**Para usar la aplicaciÃ³n:** Windows 10 22H2 o Windows 11 (x64 o ARM64), 4 GB de RAM, 500 MB de disco.

**Para compilar:** [.NET SDK 10](https://dotnet.microsoft.com/download) y PowerShell 7 (o Windows PowerShell 5.1).

> Windows 7 y 8.1 no estÃ¡n soportados: llevan sin recibir parches de seguridad desde 2020 y 2023, y las pilas modernas (.NET 10, WPF moderno, TLS actual) no funcionan ahÃ­.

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
tienen reputaciÃ³n **ni firma vÃ¡lida**. AdemÃ¡s, la polÃ­tica solo acepta cadenas de
confianza que conoce: **un certificado autofirmado instalado Ãºnicamente en el
almacÃ©n del usuario no basta**, y el binario sigue bloqueado.

Por eso hay dos pasos:

```powershell
# 1. Crear el certificado de desarrollo (una sola vez)
pwsh build/new-dev-cert.ps1

# 2. Confiarlo en el equipo (pide permiso de administrador, una sola vez)
pwsh build/trust-dev-cert.ps1
```

`trust-dev-cert.ps1` instala **solo la clave pÃºblica** en `LocalMachine\Root` y
`LocalMachine\TrustedPublisher`. No desactiva Smart App Control: Ãºnicamente hace que
Windows acepte los binarios firmados con ese certificado. Se puede deshacer con
`-Remove`.

Sin ese paso, `dotnet build` funciona pero Windows puede no dejar ejecutar el
resultado (cÃ³digo `0x800711C7`, Â«una directiva de Control de aplicaciones bloqueÃ³
este archivoÂ»).

**Importante, comprobado en un equipo real:** confiar el certificado autofirmado en
el equipo **no basta**. Smart App Control exige firmas emitidas por una CA pÃºblica
(Â«Enterprise signing levelÂ»), asÃ­ que un certificado propio, aunque estÃ© en
`LocalMachine\Root` y `TrustedPublisher` y la firma valide como `Valid`, se sigue
bloqueando. AdemÃ¡s, el bloqueo aparece sobre todo en los binarios reciÃ©n
compilados: el mismo archivo puede ejecutarse y, tras una recompilaciÃ³n, quedar
bloqueado otra vez.

**DecisiÃ³n del proyecto: firmar con un certificado de CA pÃºblica gratuito para
cÃ³digo abierto.** Los pasos, requisitos y cÃ³mo comprobarlo estÃ¡n en
[docs/firma.md](docs/firma.md) (SignPath Foundation o Certum Open Source). Mientras
llega el certificado, el desarrollo diario se hace asÃ­:

- **Desarrollo diario:** lanzar la aplicaciÃ³n con el host de .NET, que estÃ¡ firmado
  por Microsoft y sÃ­ estÃ¡ permitido:

  ```powershell
  pwsh build/run.ps1 -Document C:\ruta\documento.pdf
  # equivale a: dotnet PiDF.dll documento.pdf
  ```

- Las pruebas cargan las bibliotecas propias desde memoria (`PIDF_LOAD_FROM_MEMORY`,
  activado por omisiÃ³n en el proyecto de pruebas) para esquivar la comprobaciÃ³n del
  cargador de archivos.

- **PublicaciÃ³n:** en cuanto existan los secretos del certificado, CI firma x64 y
  ARM64 y verifica la firma. No hay que tocar nada mÃ¡s.

El certificado de desarrollo sirve **solo para tu equipo**. No lo uses para
distribuir Ï€DF: cualquiera con su clave privada podrÃ­a firmar cÃ³digo en nombre del
proyecto.

## Estructura del repositorio

```
shared/                  CÃ³digo reutilizable en todas las plataformas (net10.0)
  PiDF.Core/             Utilidades (escritor PNG, CRC)
  PiDF.Pdfium/           Interoperabilidad con PDFium: render, texto, objetos
  PiDF.Pdf/              Capa documental propia: lector/escritor, cifrado, firmas
  PiDF.Labels/           DetecciÃ³n de etiquetas y recorte vectorial
  PiDF.Cloud/            Nube: sesiÃ³n, impresiÃ³n remota e historial (Supabase)
windows/                 AplicaciÃ³n de escritorio
  PiDF.App/              WPF (Fluent 2): visor, asistente de etiquetas
  PiDF.Printing/         ImpresiÃ³n a tamaÃ±o exacto y selecciÃ³n de impresora
  PiDF.Cli/              Herramientas de lÃ­nea de comandos
android/                 App mÃ³vil (MAUI) â€” ver android/README.md
supabase/                Esquema, polÃ­ticas y cola de la nube (SQL)
tests/                   Pruebas (xUnit v3)
build/                   Scripts de dependencias nativas, firma y empaquetado
docs/                    DocumentaciÃ³n tÃ©cnica
third_party/             Binarios descargados (ignorados por git)
```

DocumentaciÃ³n: [etiquetas 4Ã—6](docs/etiquetas.md) Â·
[nube e impresiÃ³n remota](docs/nube.md) Â· [firma de cÃ³digo](docs/firma.md).

## Herramientas de lÃ­nea de comandos

```powershell
pidf info documento.pdf
pidf render documento.pdf salida.png --page 2 --dpi 150

# Etiquetas 4Ã—6: detectar, guardar o imprimir directamente
pidf labels factura.pdf
pidf labels lote.pdf --out salida --separate --png
pidf labels lote.pdf --print --printer "Zebra ZD421"

# DiagnÃ³stico: por quÃ© una pÃ¡gina no se detecta como etiqueta
pidf diagnose factura.pdf --page 1

# Texto: extraer y buscar
pidf text factura.pdf --page 1
pidf text factura.pdf --out factura.txt
pidf find factura.pdf "total" --whole

pidf printers
```

Detalles en [docs/etiquetas.md](docs/etiquetas.md).

## El visor

| AcciÃ³n | CÃ³mo |
|---|---|
| Seleccionar texto | Arrastra con el ratÃ³n sobre la pÃ¡gina |
| Seleccionar una palabra | Doble clic sobre ella |
| Seleccionar todo el texto de la pÃ¡gina | Ctrl+A |
| Copiar la selecciÃ³n | Ctrl+C (fuera de un cuadro de texto) |
| Buscar | Ctrl+F, escribe y pulsa Intro |
| Siguiente / anterior coincidencia | F3 / MayÃºs+F3 |
| Quitar la selecciÃ³n o cerrar la bÃºsqueda | Esc |
| Ir a una pÃ¡gina | Clic en su miniatura, o el nÃºmero de pÃ¡gina de la barra |
| Mostrar u ocultar miniaturas | BotÃ³n **Miniaturas** |
| Zoom | Ctrl + rueda, `+` y `âˆ’`, o **Ajustar ancho** |

La bÃºsqueda recorre **todas las pÃ¡ginas**, resalta cada coincidencia en Ã¡mbar (la
activa en un tono mÃ¡s fuerte) y salta a la pÃ¡gina correspondiente. La extracciÃ³n de
texto y la bÃºsqueda las hace PDFium, asÃ­ que el texto sigue siendo seleccionable
aunque el PDF venga de un escaneo con capa OCR.

## Hoja de ruta

| Entrega | Contenido |
|---|---|
| **E0** | FundaciÃ³n: soluciÃ³n, CI, interop PDFium, lienzo por teselas |
| **E1** | Visor 1.0: bÃºsqueda, paneles, selecciÃ³n de texto, diseÃ±os de pÃ¡gina â€” **hecho**: selecciÃ³n, copia, bÃºsqueda y miniaturas |
| **E2** | AnotaciÃ³n y comentarios, import/export XFDF |
| **E3** | NÃºcleo documental propio + organizar pÃ¡ginas |
| **E4** | Editar texto, imÃ¡genes y enlaces existentes |
| **E5** | Firmas: dibujada y con certificado (PAdES) |
| **E6** | Formularios AcroForm |
| **E7** | Seguridad y redacciÃ³n real |
| **E8** | OCR offline y compresiÃ³n |
| **E9** | ConversiÃ³n y comparaciÃ³n de documentos |
| **E10** | Lanzamiento 1.0: instalador, winget, accesibilidad, i18n |

## Licencia

Ï€DF se distribuye bajo **GNU General Public License v3.0 o posterior** (ver [LICENSE](LICENSE)).

Las dependencias de terceros usan licencias compatibles (BSD-3, MIT, Apache-2.0 y MPL-2.0) y **ninguna requiere pago ni impone lÃ­mites de uso**. El detalle estÃ¡ en [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
