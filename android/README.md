# πDF para Android (y después iOS)

Aplicación móvil de πDF. Hoy incluye el visor con zoom, la nube y casi todas las
herramientas de edición y seguridad del escritorio; lo que falta está en la lista de
comprobación al final. Está pensada desde el principio para poder sacar la versión de
iPhone sin reescribir nada.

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
2. **Recientes**: los últimos documentos abiertos, con miniatura y fecha, para
   volver a ellos de un toque. Se guarda una copia dentro de la app, así que se
   reabren aunque el original se mueva o se borre.
3. **Abrir un PDF desde otra app**: πDF se registra como visor de PDF, así que
   aparece en «Abrir con» y en el menú de compartir de Archivos, Correo,
   WhatsApp… Con «Abrir los PDF con πDF» (en el inicio) se llega a los ajustes de
   Android para dejarlo como visor predeterminado. Si el PDF llega compartido, se
   abre en el visor y se ofrece mandarlo a imprimir.
4. **Crear un PDF** tamaño carta con fotos, en el propio teléfono.
5. **Escanear las etiquetas 4×6** de un documento: se buscan las etiquetas, se
   recortan y se deja un PDF **solo con ellas** (una página por etiqueta, derecha y
   a tamaño 4×6). El resto de las páginas se descarta.
6. **Cuenta** (opción aparte): crear la cuenta, entrar, ver el plan y los puntos,
   pagar o renovar la licencia con Stripe, gestionar la suscripción y cambiar la
   contraseña o recuperarla por código de correo.
7. **Imprimir en el PC** desde el propio documento: al imprimir se mira qué
   impresoras tiene la cuenta (las de tu PC o las que te comparta otra cuenta) y,
   si no hay ninguna, se dice en vez de fallar. Si la impresora es de etiquetas,
   antes se recortan las 4×6 en el móvil, sin perder calidad.
8. **Imprimir en las impresoras del móvil**: «Imprimir en este dispositivo» abre
   el diálogo de impresión de Android, con los servicios instalados en el teléfono
   (impresoras Wi-Fi, USB/OTG, Mopria, apps del fabricante) y «Guardar como PDF».
   No hace falta cuenta ni el PC encendido; si el PDF lleva contraseña se manda
   una copia sin cifrar, solo para imprimir.
9. **Historial**: ver qué se ha impreso, descargar los archivos y borrar.
10. **Editar el documento**: girar, mover, borrar, extraer, dividir, unir e insertar
    páginas; añadir una página en blanco; anotar (resaltar, recuadro, flecha, lápiz y
    nota); escribir texto; tapar y **redactar** zonas de verdad; **recortar** la hoja;
    rellenar y aplanar formularios (y pasar sus datos a FDF); proteger con contraseña
    AES-256; marca de agua, numeración y comprimir. El visor se dibuja nítido a la
    resolución de la pantalla y tiene **zoom con pellizco o doble toque**.

El móvil imprime de dos maneras: en las impresoras del propio teléfono (con el
diálogo de Android) o enviando el trabajo al PC que esté como servidor.

## Dependencias por plataforma

| Necesidad | En Android |
|---|---|
| PDFium | `libpdfium.so` por arquitectura (`arm64-v8a`, `x86_64` para el emulador y `armeabi-v7a` para móviles antiguos de 32 bits) |
| Archivos | Selector del sistema (`FilePicker` de MAUI) |
| Impresión | Marco de impresión de Android (`PrintManager`): impresoras Wi-Fi, USB/OTG y «Guardar como PDF» |
| Ajustes y sesión | `Preferences` de MAUI (token de renovación cifrado con el llavero de Android) |
| Notificaciones | Opcional: aviso de trabajos pendientes |

## Cómo compilar

πDF es un proyecto **.NET MAUI** (C#), no un proyecto Gradle: **Android Studio no
compila el APK**. Se compila con el SDK de .NET. Android Studio solo hace falta si
quieres su emulador; el JDK que trae o el que descarga Gradle lo usa el script.

```powershell
# Compila el APK y lo deja en dist\PiDF-<versión>-Debug.apk
powershell -ExecutionPolicy Bypass -File build\build-android.ps1

# Además lo instala en el emulador o móvil conectado
powershell -ExecutionPolicy Bypass -File build\build-android.ps1 -Install

# APK optimizado, firmado con el almacén de publicación
powershell -ExecutionPolicy Bypass -File build\build-android.ps1 -Configuration Release

# APK optimizado firmado con tu propia llave (.jks o .keystore)
powershell -ExecutionPolicy Bypass -File build\build-android.ps1 -Configuration Release `
  -KeyStore C:\llaves\pidf-release.jks -KeyAlias pidf
```

El script busca solo el SDK de .NET (incluido el instalado en el perfil del
usuario), el SDK de Android y un JDK 21, descarga PDFium para Android si falta y
crea el almacén de firma la primera vez (en `third_party/certs`, fuera del
repositorio). Antes hace falta, una sola vez:

```powershell
dotnet workload install maui-android
```

> Hace falta el SDK de Android y un emulador o un móvil con depuración USB. La
> primera compilación descarga bastante.

### Firmar con una llave propia

- `-KeyStore <ruta>`: tu `.jks` o `.keystore`. Si lo indicas, se usa en vez del
  almacén del script (también en Debug, útil para actualizar una instalación que ya
  tenía esa firma).
- `-KeyAlias <alias>`: opcional. Si no lo pones, el script lo lee del almacén con
  `keytool`. Para verlo a mano:
  `keytool -list -keystore C:\llaves\pidf-release.jks -storepass TU_CONTRASEÑA`.
- La contraseña del almacén se pide al ejecutar si no se pasa. También puedes
  definir `PIDF_ANDROID_STORE_PASSWORD` y `PIDF_ANDROID_KEY_PASSWORD` (esta última
  solo si es distinta de la del almacén), o usar `-StorePassword`/`-KeyPassword`
  (ojo: quedan en el historial de la consola).
- Android rechaza actualizar una app firmada con otra clave: usa siempre la misma
  llave para el mismo `es.pidf.mobile`.

## Estructura prevista

```
android/
  PiDF.Mobile/            Proyecto MAUI (un solo proyecto para Android e iOS)
    MauiProgram.cs
    App.xaml.cs           Abre StartPage dentro de un NavigationPage
    Views/
      StartPage.cs        Inicio: abrir, recientes con miniatura, crear desde fotos
      Recientes.cs        Historial de los últimos PDF, con copia para reabrirlos
      ViewerPage.cs       Visor y herramientas del PDF
      AccountPage.cs      Cuenta: entrar o crearla, licencia, impresoras e historial
      Nube.cs             Cliente de la nube, Stripe y recorte de etiquetas
      SignaturePadPage.cs Firma con el dedo
    Platforms/Android/    MainActivity (visor de PDF del sistema), PdfIntent e ImpresoraSistema (impresión del sistema)
  README.md               Este archivo
```

## Lista de comprobación

- [x] Proyecto MAUI con `net10.0-android` (y `net10.0-ios` preparado).
- [x] Pantalla de inicio centrada en el visor, con los últimos documentos abiertos.
- [x] Visor de PDF del sistema: abre PDF desde Archivos, Correo o WhatsApp y ofrece imprimirlos.
- [x] Escanear las etiquetas 4×6 de un documento y quedarse solo con esas páginas.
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
- [x] Visor nítido a la resolución de la pantalla y zoom con pellizco y doble toque.
- [x] Redactar zonas de verdad (borra el contenido y avisa de cuántos objetos quitó).
- [x] Formularios: rellenar, aplanar e importar/exportar FDF.
- [x] Proteger con contraseña AES-256, marca de agua, numeración y comprimir.
- [x] Restablecer la contraseña con código por correo.
- [x] Imprimir en las impresoras del teléfono con el diálogo de Android (Wi-Fi, USB/OTG, Guardar como PDF).
- [ ] OCR y compartir impresoras desde el móvil.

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




