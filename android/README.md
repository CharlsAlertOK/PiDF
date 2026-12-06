# πDF para Android (y después iOS)

Aplicación móvil de πDF. La primera entrega es **la nube y el visor básico**; el
editor completo llega después. Está pensada desde el principio para poder sacar la
versión de iPhone sin reescribir nada.

## Por qué MAUI y no Flutter o Kotlin

- Comparte con la app de Windows **todo el C#**: el motor PDFium, la detección y el
  recorte de etiquetas 4×6 (`PiDF.Labels`), la nube (`PiDF.Cloud`) y las reglas de
  impresión remota.
- Un solo proyecto genera Android, iOS y Mac Catalyst.
- Con Flutter habría que reescribir el motor PDF en Dart o exponerlo por FFI; con
  Kotlin, la versión de iPhone sería un proyecto nuevo.

## Qué hace la app

πDF es, ante todo, **un visor de PDF**. Nada más abrirlo se puede elegir un PDF y
verlo, sin cuenta y sin conexión; lo demás son opciones al lado.

1. **Abrir un PDF** del teléfono y verlo (visor con PDFium, sin conexión).
2. **Abrir un PDF desde otra app**: πDF se registra como visor de PDF, así que
   aparece en «Abrir con» de Archivos, Correo, WhatsApp… y puede quedar como
   visor predeterminado.
3. **Crear un PDF** tamaño carta con fotos, en el propio teléfono.
4. **Imprimir a distancia** (opción aparte): iniciar sesión con correo y
   contraseña (Supabase Auth), elegir la impresora del PC y enviar el trabajo.
5. **Detectar etiquetas 4×6** y recortarlas en el propio móvil, para que lo que se
   envíe ya esté listo para imprimir.
6. **Historial**: ver qué se ha impreso, descargar los archivos, reenviar y borrar.

El móvil **envía**, no imprime: la impresión la hace el PC que esté como servidor.

## Dependencias por plataforma

| Necesidad | En Android |
|---|---|
| PDFium | `libpdfium.so` por arquitectura (`arm64-v8a`, `x86_64` para el emulador) |
| Archivos | Selector del sistema (`FilePicker` de MAUI) |
| Ajustes y sesión | `Preferences` de MAUI (token de renovación cifrado con el llavero de Android) |
| Notificaciones | Opcional: aviso de trabajos pendientes |

## Cómo compilar

```powershell
# Compila el APK y lo deja en dist\PiDF-0.1-Debug.apk
powershell -ExecutionPolicy Bypass -File build\build-android.ps1

# Además lo instala en el emulador o móvil conectado
powershell -ExecutionPolicy Bypass -File build\build-android.ps1 -Install

# APK optimizado, firmado con el almacén de publicación
powershell -ExecutionPolicy Bypass -File build\build-android.ps1 -Configuration Release
```

El script busca solo el SDK de .NET (incluido el instalado en el perfil del
usuario), el SDK de Android y Java, descarga PDFium para Android si falta y crea
el almacén de firma la primera vez (en `third_party/certs`, fuera del
repositorio). Antes hace falta, una sola vez:

```powershell
dotnet workload install maui-android
```

> Hace falta el SDK de Android y un emulador o un móvil con depuración USB. La
> primera compilación descarga bastante.

## Estructura prevista

```
android/
  PiDF.Mobile/            Proyecto MAUI (un solo proyecto para Android e iOS)
    MauiProgram.cs
    App.xaml.cs           Abre StartPage dentro de un NavigationPage
    Views/
      StartPage.cs        Inicio: abrir, crear desde fotos, imprimir a distancia
      ViewerPage.cs       Visor y herramientas del PDF
      RemotePrintPage.cs  Cuenta, impresora del PC, envío e historial
      SignaturePadPage.cs Firma con el dedo
    Platforms/Android/    MainActivity (visor de PDF del sistema) y PdfIntent
  README.md               Este archivo
```

## Lista de comprobación

- [x] Proyecto MAUI con `net10.0-android` (y `net10.0-ios` preparado).
- [x] Pantalla de inicio centrada en el visor; la cuenta solo hace falta para imprimir a distancia.
- [x] Visor de PDF del sistema: abre PDF desde Archivos, Correo o WhatsApp.
- [x] Referencias a `shared/PiDF.Cloud`, `shared/PiDF.Labels` y `shared/PiDF.Pdf`.
- [x] Pantalla de sesión: entrar, salir, restaurar la sesión al abrir.
- [x] Selector de PDF y subida a la nube.
- [x] Detección y recorte de etiquetas antes de enviar.
- [x] Historial con vista previa y borrado.
- [x] Visor propio con PDFium, sin conexión.
- [x] Herramientas de página en el visor: girar, extraer, borrar, mover, insertar, unir y compartir.
- [x] Buscar texto, anotar (resaltar, recuadro, flecha, lápiz y nota), escribir texto y tapar zonas.
- [x] Firmar: sello con usuario y fecha, y **firma dibujada con el dedo** (se recuerda para reutilizarla).
- [x] Recortar una zona de la hoja con dos toques (recorte vectorial, sin rasterizar).
- [x] Crear un PDF tamaño carta a partir de fotos, sin cuenta.
- [x] Guardar el token de renovación de forma segura (`SecureStorage`).
- [ ] Restablecer la contraseña con código por correo (pendiente de la clave SMTP).
- [ ] OCR, formularios y compartir impresoras desde el móvil.

Las notas de todas las funciones y el diseño de la nube están en
[../docs/funciones.md](../docs/funciones.md) y [../docs/nube.md](../docs/nube.md).

## Credenciales de prueba

La cuenta `pidf.prueba@example.com` existe en el proyecto real de Supabase. En las
compilaciones de Debug el correo viene relleno, pero **la contraseña no está en el
repositorio** (este proyecto es público): se escribe una vez y la sesión queda
guardada con `SecureStorage`.

## Instalar el APK a mano

`build/build-android.ps1` ya empaqueta los ensamblados dentro del APK. Si lo
compilas a mano, no olvides `-p:EmbedAssembliesIntoApk=true`: con el
*Fast Deployment* (el valor por omisión en Debug) las DLL viajan aparte y, al
instalarlo con `adb install`, la app aborta con
`No assemblies found in .__override__`.




