# Avisos de terceros

πDF se distribuye bajo GPL-3.0-or-later. Las siguientes dependencias se usan y/o
se redistribuyen con la aplicación. Ninguna requiere pago, registro ni impone
límites de ingresos, usuarios o volumen.

## Componentes nativos redistribuidos

| Componente | Versión | Licencia | Uso |
|---|---|---|---|
| [PDFium](https://pdfium.googlesource.com/pdfium/) | 160.0.8193 | BSD-3-Clause (con texto Apache-2.0 en el mismo archivo) | Render, texto, objetos y formularios |
| Binarios de [pdfium-binaries](https://github.com/bblanchon/pdfium-binaries) | compilación semanal | MIT (empaquetado) | Compilaciones Windows x64/ARM64 |
| [Tesseract 5](https://github.com/tesseract-ocr/tesseract) | 5.2.0 | Apache-2.0 | OCR propio de πDF |
| [Leptonica](http://www.leptonica.org/) | 1.82.0 | BSD-2-Clause | Procesamiento de imágenes de Tesseract |
| [tessdata_fast](https://github.com/tesseract-ocr/tessdata_fast) | última | Apache-2.0 | Datos de idioma del OCR (español e inglés) |

El texto completo de las licencias de PDFium y de sus componentes de terceros se
copia en `third_party/pdfium/<arch>/LICENSE` y `third_party/pdfium/<arch>/licenses/`
al ejecutar `build/fetch-pdfium.ps1`.

Los datos de idioma del OCR se descargan con `build/fetch-tessdata.ps1` en
`third_party/tessdata/` y se copian junto al ejecutable.

## Paquetes .NET

| Paquete | Licencia | Uso |
|---|---|---|
| .NET 10 / WPF | MIT | Runtime e interfaz |
| [WPF-UI](https://github.com/lepoco/wpfui) | MIT | Tema Fluent 2 |
| [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) | MIT | MVVM |
| System.Security.Cryptography.Pkcs | MIT | CMS/PKCS#7 (firmas) |
| BouncyCastle.Cryptography | Licencia estilo MIT | ASN.1, CAdES, sellado de tiempo |
| DocumentFormat.OpenXml | MIT | Exportación a DOCX/XLSX/PPTX |
| SkiaSharp | MIT | Procesamiento de imágenes |
| [PDFsharp](https://github.com/empira/PDFsharp) | 6.2.0 · MIT | Insertar imágenes y cifrado AES-256 |
| [Tesseract](https://github.com/charlesw/tesseract) (enlace .NET) | Apache-2.0 | OCR propio |
| xUnit v3 | Apache-2.0 | Pruebas |

## Herramientas opcionales (no redistribuidas)

| Componente | Licencia | Uso |
|---|---|---|
| [qpdf](https://qpdf.sourceforge.io/) | Apache-2.0 | Reparación y linealización |
| [LibreOffice](https://www.libreoffice.org/) | MPL-2.0 | Conversión Office → PDF (instalación aparte) |
| WebView2 Runtime | Gratuito (Microsoft) | Impresión HTML → PDF |

## Librerías descartadas

Se evaluaron y descartaron por su licencia: PDFsharp 6.5 (AGPL y requiere
inicializar licencia), MuPDF/PyMuPDF (AGPL), MuPDF.NET (licencia Artifex
"Community": uso no comercial y prohibición de distribuir fuente modificada),
iText (AGPL), QuestPDF (gratuito solo bajo 1 M USD de ingresos y nunca para el
sector público), Syncfusion/Aspose/IronPDF (de pago o con topes) e ImageSharp 3.x
(licencia dividida).

## PDFium para Android

Se usa la misma compilaci�n de PDFium (Chromium 8193, licencia BSD-3-Clause) con binarios por arquitectura (libpdfium.so para x86_64 y rm64-v8a), descargados de bblanchon/pdfium-binaries con `build/fetch-pdfium-android.ps1`. Los binarios no se versionan.
