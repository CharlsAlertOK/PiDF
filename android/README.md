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

1. **Iniciar sesión** con correo y contraseña (Supabase Auth).
2. **Restablecer la contraseña** con un código enviado al correo.
3. **Abrir un PDF** y verlo (visor básico con PDFium).
4. **Detectar etiquetas 4×6** y recortarlas en el propio móvil, para que lo que se
   envíe ya esté listo para imprimir.
5. **Elegir impresora** de la cuenta y enviar el trabajo a la nube.
6. **Historial**: ver qué se ha impreso, descargar los archivos, reenviar y borrar.

El móvil **envía**, no imprime: la impresión la hace el PC que esté como servidor.

## Dependencias por plataforma

| Necesidad | En Android |
|---|---|
| PDFium | `libpdfium.so` por arquitectura (`arm64-v8a`, `x86_64` para el emulador) |
| Archivos | Selector del sistema (`FilePicker` de MAUI) |
| Ajustes y sesión | `Preferences` de MAUI (token de renovación cifrado con el llavero de Android) |
| Notificaciones | Opcional: aviso de trabajos pendientes |

## Cómo compilar (cuando esté la carga de trabajo)

```powershell
# 1. Instalar la carga de trabajo de MAUI (una sola vez, descarga grande)
dotnet workload install maui-android

# 2. Compilar
dotnet build android/PiDF.Mobile -f net10.0-android -c Release

# 3. Instalar en un dispositivo conectado
dotnet build android/PiDF.Mobile -f net10.0-android -t:Run
```

> Hace falta el SDK de Android y un emulador o un móvil con depuración USB. La
> primera compilación descarga bastante.

## Estructura prevista

```
android/
  PiDF.Mobile/            Proyecto MAUI
    MauiProgram.cs
    AppShell.xaml
    Views/                Login, Visor, Enviar, Historial
    Services/             Sesión, preferencias, PDFium nativo
  README.md               Este archivo
```

## Lista de comprobación de la primera entrega

- [ ] Proyecto MAUI con `net10.0-android` (y `net10.0-ios` preparado).
- [ ] Referencias a `shared/PiDF.Cloud` y `shared/PiDF.Labels`.
- [ ] Pantalla de sesión: entrar, salir, restablecer con código.
- [ ] Registro del dispositivo con `register_device`.
- [x] Selector de PDF y subida a la nube.
- [ ] Detección y recorte de etiquetas antes de enviar.
- [ ] Historial con descarga, reenvío y borrado.
- [ ] Guardar el token de renovación de forma segura (`SecureStorage`).

Las notas de todas las funciones y el diseño de la nube están en
[../docs/nube.md](../docs/nube.md).

## Instalar el APK a mano

El APK de Debug usa *Fast Deployment* por omision: las DLL viajan aparte y, si se instala con `adb install`, la app aborta con `No assemblies found in .__override__`. Para instalarlo a mano hay que empaquetarlas:

```powershell
dotnet build -c Debug -p:EmbedAssembliesIntoApk=true
adb install -r bin/Debug/net10.0-android/es.pidf.mobile-Signed.apk
```n



