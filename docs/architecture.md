# Arquitectura de πDF

## Principio rector

**PDFium manda en «ver» y en «objetos de página»; `PiDF.Pdf` manda en «estructura».**
Nunca se duplican responsabilidades.

PDFium es el mejor renderizador libre que existe (es el motor de Chrome y Edge) y
expone edición a nivel de objeto: crear, mover y eliminar texto, imágenes y trazos.
Pero, por diseño, no puede cifrar al guardar, no crea campos de formulario y no
firma. Esas tres cosas —y el control del árbol de páginas— son responsabilidad de
la capa documental propia.

```
┌──────────────────────────────────────────────────────────────┐
│ PiDF.App (WPF · Fluent 2 · MVVM)                             │
│ Shell · barra de herramientas · paneles · lienzo por teselas │
└───────────────┬──────────────────────────────────────────────┘
                │ comandos (deshacer/rehacer) · estado
┌───────────────▼──────────────────────────────────────────────┐
│ PiDF.Core: modelo de documento, preferencias, i18n           │
├───────────────┬───────────────────┬──────────────────────────┤
│ PiDF.Pdfium   │ PiDF.Pdf          │ PiDF.Signing (E5)        │
│ render, texto │ incremental,      │ CMS/PAdES, ByteRange,    │
│ objetos,      │ AES-256, AcroForm,│ DSS, TSA RFC 3161,       │
│ formularios   │ reescritura limpia│ validación por revisión  │
└───────────────┴───────────────────┴──────────────────────────┘
```

## Modelo de hilos

PDFium **no es seguro entre hilos**. La aplicación lo respeta así:

- El hilo de interfaz mantiene la geometría de las páginas y la caché de teselas.
- Un hilo de renderizado (`PdfRenderWorker`) abre **su propia instancia** del
  documento desde los mismos bytes y atiende las peticiones de teselas.
- Las imágenes se crean congeladas (`BitmapSource.Freeze`) y se publican al hilo de
  interfaz a través del `Dispatcher`.
- La cola de peticiones se vacía cuando crece demasiado: si el usuario cambió de
  vista, lo pendiente ya no sirve.

## Renderizado por teselas

Cada página se divide en teselas de 512×512 píxeles de dispositivo. Para pintar una
tesela se usa `FPDF_RenderPageBitmapWithMatrix`, que es la API que usa Chromium:

- La matriz escala la página al tamaño de dispositivo de la vista completa
  (`pageDeviceWidth/Height`) y desplaza el origen por el offset de la tesela.
- El recorte se limita al tamaño del búfer.
- **PDFium entrega el espacio de página con el eje Y hacia abajo**: la matriz no
  invierte el eje (hacerlo produce documentos boca abajo; hay una prueba que lo
  cubre).

Ventajas: a 800 % de zoom solo se rasteriza lo visible, la memoria se mantiene
acotada por una caché LRU (320 MB) y el desplazamiento no vuelve a rasterizar lo ya
pintado.

## Capa documental propia (`PiDF.Pdf`)

Responsabilidades previstas:

1. Escritura incremental con revisiones (obligatoria para firmar sin invalidar
   firmas previas).
2. Cifrado AES-256 (Standard Security Handler, revisión 6) con contraseña de
   apertura y de permisos.
3. Creación de campos AcroForm con apariencias correctas.
4. Reescritura limpia para redacción y saneado: los bytes eliminados no sobreviven.
5. Árbol de páginas: insertar, borrar, reordenar, extraer, combinar, N-up.
6. ByteRange y hueco de `/Contents` para firmas.
7. Reparación de archivos dañados (con `qpdf` como auxiliar si hace falta).

## Decisiones y su porqué

| Decisión | Motivo |
|---|---|
| WPF en lugar de WinUI 3 | WinUI 3 no permite publicar un único ejecutable y su interop de lienzo es frágil dentro de un `ScrollViewer`. WPF con WPF-UI da el mismo aspecto Fluent 2 con `WriteableBitmap` probado y MVVM maduro. |
| PDFium en lugar de MuPDF | MuPDF es AGPL y su enlace .NET oficial es de licencia no comercial. PDFium es BSD-3 y más rápido. |
| Capa documental propia en lugar de PDFBox | PDFBox es excelente y Apache-2.0, pero exige una JVM: 80-120 MB extra y arranque más lento. Su lógica de firma sirve de referencia (y es Apache-2.0, así que se puede adaptar). |
| Tesseract en lugar de OCR en la nube | Gratis, offline, ~110 idiomas y sin enviar documentos a terceros. |
| GPL-3.0 | Garantiza que las mejoras sigan siendo libres. |
