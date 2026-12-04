# Ï€DF para Android (y despuÃ©s iOS)

AplicaciÃ³n mÃ³vil de Ï€DF. La primera entrega es **la nube y el visor bÃ¡sico**; el
editor completo llega despuÃ©s. EstÃ¡ pensada desde el principio para poder sacar la
versiÃ³n de iPhone sin reescribir nada.

## Por quÃ© MAUI y no Flutter o Kotlin

- Comparte con la app de Windows **todo el C#**: el motor PDFium, la detecciÃ³n y el
  recorte de etiquetas 4Ã—6 (`PiDF.Labels`), la nube (`PiDF.Cloud`) y las reglas de
  impresiÃ³n remota.
- Un solo proyecto genera Android, iOS y Mac Catalyst.
- Con Flutter habrÃ­a que reescribir el motor PDF en Dart o exponerlo por FFI; con
  Kotlin, la versiÃ³n de iPhone serÃ­a un proyecto nuevo.

## QuÃ© hace la app

1. **Iniciar sesiÃ³n** con correo y contraseÃ±a (Supabase Auth).
2. **Restablecer la contraseÃ±a** con un cÃ³digo enviado al correo.
3. **Abrir un PDF** y verlo (visor bÃ¡sico con PDFium).
4. **Detectar etiquetas 4Ã—6** y recortarlas en el propio mÃ³vil, para que lo que se
   envÃ­e ya estÃ© listo para imprimir.
5. **Elegir impresora** de la cuenta y enviar el trabajo a la nube.
6. **Historial**: ver quÃ© se ha impreso, descargar los archivos, reenviar y borrar.

El mÃ³vil **envÃ­a**, no imprime: la impresiÃ³n la hace el PC que estÃ© como servidor.

## Dependencias por plataforma

| Necesidad | En Android |
|---|---|
| PDFium | `libpdfium.so` por arquitectura (`arm64-v8a`, `x86_64` para el emulador) |
| Archivos | Selector del sistema (`FilePicker` de MAUI) |
| Ajustes y sesiÃ³n | `Preferences` de MAUI (token de renovaciÃ³n cifrado con el llavero de Android) |
| Notificaciones | Opcional: aviso de trabajos pendientes |

## CÃ³mo compilar (cuando estÃ© la carga de trabajo)

```powershell
# 1. Instalar la carga de trabajo de MAUI (una sola vez, descarga grande)
dotnet workload install maui-android

# 2. Compilar
dotnet build android/PiDF.Mobile -f net10.0-android -c Release

# 3. Instalar en un dispositivo conectado
dotnet build android/PiDF.Mobile -f net10.0-android -t:Run
```

> Hace falta el SDK de Android y un emulador o un mÃ³vil con depuraciÃ³n USB. La
> primera compilaciÃ³n descarga bastante.

## Estructura prevista

```
android/
  PiDF.Mobile/            Proyecto MAUI
    MauiProgram.cs
    AppShell.xaml
    Views/                Login, Visor, Enviar, Historial
    Services/             SesiÃ³n, preferencias, PDFium nativo
  README.md               Este archivo
```

## Lista de comprobaciÃ³n de la primera entrega

- [ ] Proyecto MAUI con `net10.0-android` (y `net10.0-ios` preparado).
- [ ] Referencias a `shared/PiDF.Cloud` y `shared/PiDF.Labels`.
- [ ] Pantalla de sesiÃ³n: entrar, salir, restablecer con cÃ³digo.
- [ ] Registro del dispositivo con `register_device`.
- [x] Selector de PDF y subida a la nube.
- [ ] DetecciÃ³n y recorte de etiquetas antes de enviar.
- [ ] Historial con descarga, reenvÃ­o y borrado.
- [ ] Guardar el token de renovaciÃ³n de forma segura (`SecureStorage`).

Las notas de todas las funciones y el diseÃ±o de la nube estÃ¡n en
[../docs/nube.md](../docs/nube.md).

## Instalar el APK a mano

El APK de Debug usa *Fast Deployment* por omision: las DLL viajan aparte y, si se instala con `adb install`, la app aborta con `No assemblies found in .__override__`. Para instalarlo a mano hay que empaquetarlas:

```powershell
dotnet build -c Debug -p:EmbedAssembliesIntoApk=true
adb install -r bin/Debug/net10.0-android/es.pidf.mobile-Signed.apk
```n



