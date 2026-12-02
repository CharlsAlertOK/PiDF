# πDF

**Editor de PDF libre para Windows.** Gratis, sin límites, sin marca de agua, sin cuenta y sin conexión obligatoria.

πDF se pronuncia *PiDF*. Está construido sobre [PDFium](https://pdfium.googlesource.com/pdfium/) (el motor de PDF de Chrome y Edge) y una capa documental propia que aporta lo que PDFium no hace: cifrado AES-256 al guardar, creación de formularios, firmas digitales PAdES y reescritura limpia del archivo.

> **Estado: E0 — fundación.** El visor con renderizado por teselas ya funciona. Los módulos de anotación, páginas, edición, firma, formularios, seguridad, OCR y conversión están planificados y se implementan en las siguientes entregas (ver [Hoja de ruta](#hoja-de-ruta)).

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
| Visor: abrir, teselas, zoom, ajuste de ancho, navegación, PDFs con contraseña | **Hecho (E0)** |
| Visor: búsqueda, miniaturas, selección de texto, diseños de página | En curso (E1) |
| Anotar y comentar + XFDF | Planificado (E2) |
| Organizar páginas, unir, dividir, marcas de agua | Planificado (E3) |
| Editar texto e imágenes | Planificado (E4) |
| Firmar (dibujada y con certificado) | Planificado (E5) |
| Formularios (rellenar y crear) | Planificado (E6) |
| Cifrado, permisos y redacción real | Planificado (E7) |
| OCR offline y compresión | Planificado (E8) |
| Conversión y comparación | Planificado (E9) |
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
pwsh build/sign.ps1 -Path src/PiDF.App/bin/Debug/net10.0-windows
dotnet run --project src/PiDF.App -- "C:\ruta\a\tu.pdf"
```

### Smart App Control y firma Authenticode

Windows 11 con **Smart App Control** activo bloquea los ejecutables y DLL que no
tienen reputación **ni firma válida**: es el comportamiento documentado por
Microsoft (si no hay reputación, comprueba la firma; si no hay firma, bloquea).

Por eso πDF se firma siempre:

- **Desarrollo:** `build/new-dev-cert.ps1` crea un certificado autofirmado de firma
  de código y lo instala en `CurrentUser\Root` y `CurrentUser\TrustedPublisher`.
  `build/build.ps1` firma la compilación con él automáticamente. El `.pfx` queda en
  `third_party/certs/` y **nunca se versiona**.
- **Versiones públicas:** CI firma los binarios de x64 y ARM64 con un certificado
  real (secretos `PIDF_SIGNING_PFX_BASE64` y `PIDF_SIGNING_PFX_PASSWORD`) y sellado
  de tiempo RFC 3161.

El certificado de desarrollo sirve **solo para tu equipo**. No lo uses para
distribuir πDF: cualquiera con su clave privada podría firmar código en nombre del
proyecto.

## Estructura del repositorio

```
src/
  PiDF.App/      Aplicación WPF (Fluent 2), lienzo por teselas, MVVM
  PiDF.Core/     Modelo de documento, comandos, utilidades (PNG, etc.)
  PiDF.Pdf/      Capa documental propia: lector/escritor, cifrado, AcroForm, firmas
  PiDF.Pdfium/   Interoperabilidad con PDFium: render, texto, objetos
  PiDF.Cli/      Herramientas de línea de comandos (lotes y automatización)
tests/
  PiDF.Tests/    Pruebas (xUnit v3)
build/           Scripts de dependencias nativas y empaquetado
docs/            Documentación técnica
third_party/     Binarios descargados (ignorados por git)
```

## Herramientas de línea de comandos

```powershell
dotnet run --project src/PiDF.Cli -- info documento.pdf
dotnet run --project src/PiDF.Cli -- render documento.pdf salida.png --page 2 --dpi 150
```

## Hoja de ruta

| Entrega | Contenido |
|---|---|
| **E0** | Fundación: solución, CI, interop PDFium, lienzo por teselas |
| **E1** | Visor 1.0: búsqueda, paneles, selección de texto, diseños de página |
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
