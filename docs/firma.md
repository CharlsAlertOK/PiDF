# Firma de código: cómo quitar los avisos de Windows para siempre

## Por qué hace falta

Windows tiene tres filtros distintos y conviene no confundirlos:

| Filtro | Qué hace | Cómo se satisface |
|---|---|---|
| **SmartScreen** | Avisa de «editor desconocido» al descargar o instalar | Firma con una CA pública + reputación acumulada |
| **Smart App Control (SAC)** | **Bloquea** binarios que no reconoce (código `0x800711C7`) | Firma con una CA pública reconocida |
| **Defender** | Analiza el contenido | Comportamiento limpio |

Un certificado **autofirmado** (el que usa `build/new-dev-cert.ps1`) sirve para
probar la cadena de firma, pero **no** satisface a SAC: Windows solo se fía de
firmantes que conoce. Por eso el mismo binario a veces arranca y a veces sale
bloqueado — es lo que provoca los avisos que has visto.

La solución definitiva es que **Microsoft firme el paquete**: publicándolo en la Microsoft
Store (gratis) o, si se distribuye por cuenta propia, firmando con un certificado de una
**CA pública**. Para un proyecto GPL-3.0 hay dos programas gratuitos, pero SignPath ya ha
dicho que no (ver más abajo).

### Qué se ha comprobado en este equipo

Medido con el registro `Microsoft-Windows-CodeIntegrity/Operational` (evento 3077,
política `{0283ac0f-fff1-49ae-ada1-8a933130cad6}` = Smart App Control):

| Binario | Resultado |
|---|---|
| Compilado nuevo y **sin firmar** | Bloqueado (`0x800711C7`) |
| Compilado nuevo y firmado con el certificado de desarrollo | **También bloqueado** |
| Compilado hace días (ya verificado por Windows) | Arranca |

Es decir: SAC no bloquea «porque no tenga firma», bloquea **porque no tiene
reputación**. Y peor: un binario recién compilado se bloquea *aunque lo firmes*
con tu certificado, porque ese firmante no tiene historial. Instalar el
certificado en `LocalMachine\Root` y `LocalMachine\TrustedPublisher` (lo que hace
`build/trust-dev-cert.ps1`) solo arregla la cadena de confianza, no la reputación.

Consecuencias prácticas:

- **Para desarrollar** en un equipo con SAC activo no basta con compilar y
  esperar: Windows solo dio permiso a los binarios que vio mientras la política
  estaba en *evaluación*, y ese permiso se pierde con cada recompilación. Ni
  `PiDF.exe` ni el host de .NET (`dotnet PiDF.dll`) se libran, porque el bloqueo
  salta al cargar `PiDF.dll` con `0x800711C7` («Una directiva de Control de
  aplicaciones bloqueó este archivo»).
- **La salida práctica** es `build/run-sandbox.ps1`, que ejecuta la aplicación en
  Windows Sandbox (una máquina virtual aparte) y deja el resultado y una captura
  en `%TEMP%\pidf-sandbox\compartido`. Ojo: la política se hereda del equipo, y el
  sandbox de este equipo informa de `Smart App Control: 1` en su interior, así que
  no está confirmado que libre del bloqueo en todos los casos. Windows Sandbox
  solo admite una sesión a la vez: si se cierra a mano, la máquina puede quedar
  viva y entonces el `.wsb` nuevo se ignora hasta reiniciar.
- **Desactivar SAC** no suele ser una opción: con la política en *Activado* el
  interruptor de Configuración está deshabilitado y solo reinstalar Windows la
  quita. Se puede apagar cuando está en *Evaluación*.
- **Medido el 5 de diciembre de 2026, con la app ya instalada y usada**: tras
  recompilar, el binario **firmado** con el certificado de desarrollo fue
  bloqueado (`PiDF.Cloud.dll`, `0x800711C7`), mientras que el mismo código
  **sin firmar** arrancó a la primera. Por eso `build/build.ps1` ya **no firma
  por omisión**: la firma local con un certificado propio solo añade bloqueos.
  Para firmar hay que pedirlo con `-Sign`, y solo tiene sentido con una CA
  pública o en un equipo sin SAC.
- **Para publicar**, hay dos caminos: la Microsoft Store (gratis, firma Microsoft) o un
  certificado de CA pública. Con un `.exe` sin firma, la app no arranca en un Windows 11
  recién instalado que tenga SAC activo.

---

## Opción 1 (recomendada ahora): Microsoft Store con MSIX

Es la única vía **gratuita** que deja la app firmada por una autoridad de confianza: la
propia Microsoft. Se sube el paquete, ellos lo firman y lo distribuyen.

| | |
|---|---|
| **Coste** | 0 $ — la cuenta de desarrollador individual es gratuita (<https://storedeveloper.microsoft.com>) |
| **Quién firma** | Microsoft, con su certificado, después de certificar el paquete |
| **SmartScreen** | Sin avisos: el paquete está firmado por Microsoft |
| **Smart App Control** | Lo acepta (es lo que hoy bloquea `0x800711C7` en este equipo) |
| **Actualizaciones** | Las puede servir la Store, o el propio `pidf.app` con el `.msix` firmado |

### Lo que hay que hacer

1. Crear la cuenta gratuita en <https://storedeveloper.microsoft.com> y entrar en
   [Partner Center](https://partner.microsoft.com/dashboard).
2. Reservar el nombre **πDF** (y `PiDF` como alias) en la sección de la app.
3. Empaquetar la app como **MSIX full-trust**. Una app WPF entra sin cambiar el código:
   el manifiesto declara `runFullTrust` y `Windows.FullTrustApplication`. Lo que hay que
   tocar es el empaquetado, no la aplicación.
4. Subir el paquete, rellenar la ficha (descripción, capturas, precios — puede ser gratis)
   y enviarlo a certificación. La revisión mira seguridad y políticas, no la calidad.
5. Cuando lo aprueban, Microsoft firma el paquete. A partir de ahí:
   - los usuarios lo instalan desde la Store sin avisos,
   - y el **mismo `.msix` firmado** se puede ofrecer como descarga directa en `pidf.app`.

### Qué cambia en el proyecto

| Pieza | Hoy (instalador propio) | Con MSIX |
|---|---|---|
| Instalación | `.exe` suelto, sin firma | `.msix` firmado por Microsoft |
| Arranque con Windows | `HKCU\...\Run` (`StartupRegistration`) | tarea `windows.startupTask` en el manifiesto |
| Datos del usuario | `%LOCALAPPDATA%\PiDF` | la misma ruta, virtualizada por el sistema |
| Actualizaciones | descarga desde `pidf.app` | Store, o `.appinstaller` desde `pidf.app` |
| Servidor de impresión en bandeja | igual | igual (full trust) |

### Mientras se decide

La Store no impide seguir publicando el `.exe` en `pidf.app`: son dos canales. Lo que no
se puede es evitar los avisos de Windows con un `.exe` sin firma de CA.

Mientras tanto, dos cosas que sí ayudan y son gratis:

- **winget** (`winget install PiDF`): distribuye el instalador con hash verificado y da
  visibilidad, aunque el aviso de SmartScreen siga saliendo.
- **Publicar el SHA-256** de cada versión en la página de descargas, para que se pueda
  comprobar que el archivo no se ha tocado.

### Pedir reputación a Microsoft (gratis)

Smart App Control no tiene lista de excepciones, pero sí se puede pedir que Microsoft
reconozca el binario. El formulario oficial de envío de archivos
(<https://www.microsoft.com/en-us/wdsi/filesubmission>) permite elegir **Smart App
Control** como producto y describir el caso como «software legítimo bloqueado por falta
de reputación»; el binario sale sin detecciones de Defender (`DefenderThreatName` vacío
en el evento 3118), así que la revisión debería ser rápida.

- Se envía **un binario concreto**, identificado por su hash: hay que repetirlo con cada
  versión que se publique.
- No cuesta nada y no hace falta cuenta de desarrollador.
- Si el formulario rechaza el archivo por tamaño, sirve el `PiDF.exe` del build sin
  empaquetar en un solo archivo (el de la carpeta `win-x64`), que pesa unos pocos KB y
  arrastra las mismas DLLs que el bloqueado.

---

## SignPath Foundation: solicitada y rechazada (por ahora)

**Solicitud enviada** el 4 de diciembre de 2026 y **rechazada** el 5 de diciembre. El motivo
no es la calidad del proyecto: el programa pide señales externas de adopción (estrellas,
bifurcaciones, colaboradores, artículos, menciones en Reddit/Stack Overflow/YouTube, respaldo
institucional) y πDF todavía no las tiene.

Volver a aplicar tiene sentido cuando haya tracción. Lo que ellos miran:

- Estrellas y bifurcaciones en GitHub, y más de un colaborador real.
- Que alguien hable del proyecto sin que seamos nosotros (un artículo, un vídeo, un hilo).
- Versiones publicadas con continuidad y un historial de actividad sostenido.

Los pasos técnicos de abajo siguen siendo válidos para cuando se vuelva a solicitar (o si se
opta por Certum), porque el flujo de firma ya está escrito en `.github/workflows/release.yml`.

### Requisitos

- Repositorio público con licencia **OSI aprobada** (πDF usa GPL-3.0 ✓).
- Proyecto real y con actividad (commits, README, releases).
- Una cuenta de GitHub con el proyecto.
- Un dominio o correo del proyecto para verificar identidad.

### Pasos

0. **Publicar el repositorio** (hoy es solo local, sin remoto). Hace falta que sea
   público, porque los programas de firma OSS lo comprueban:

   ```powershell
   git remote add origin https://github.com/TU_USUARIO/PiDF.git
   git push -u origin main --tags
   ```

1. Entra en <https://signpath.org/> y pulsa **Apply for free signing**.
2. Rellena el formulario con:
   - Nombre del proyecto: `πDF`
   - Repositorio: `https://github.com/TU_USUARIO/PiDF`
   - Licencia: `GPL-3.0-or-later`
   - Descripción: editor de PDF libre para Windows con impresión remota.
   - Plataformas: Windows x64 y ARM64.
3. Espera la aprobación (suele tardar entre unos días y dos semanas).
4. Cuando te acepten, en el panel de SignPath crea:
   - **Organization ID** (un GUID)
   - **Project slug** (por ejemplo `pidf`)
   - **Signing policy slug** (por ejemplo `release-signing`)
   - Un **token de firma** con permiso de `submitter`.
5. Guarda en GitHub los secretos y variables:

   | Nombre | Tipo | Valor |
   |---|---|---|
   | `SIGNPATH_API_TOKEN` | secreto | el token del paso 4 |
   | `SIGNPATH_ORGANIZATION_ID` | variable | el GUID |
   | `SIGNPATH_PROJECT_SLUG` | variable | `pidf` |
   | `SIGNPATH_SIGNING_POLICY_SLUG` | variable | `release-signing` |

6. El flujo de publicación ya está escrito: `.github/workflows/release.yml` firma con
   SignPath al empujar una etiqueta (`git push origin v0.1.0`) y crea la versión con
   los binarios. Solo hay que rellenar los secretos de arriba; mientras
   `SIGNPATH_PROJECT_SLUG` esté vacío, la firma se salta y se publica sin firmar.

   Para el APK de Android hacen falta dos secretos más, con el almacén que genera
   `build/build-android.ps1 -Configuration Release`:

   | Nombre | Tipo | Valor |
   |---|---|---|
   | `PIDF_ANDROID_KEYSTORE_BASE64` | secreto | el `.keystore` en base64 |
   | `PIDF_ANDROID_KEYSTORE_PASSWORD` | secreto | la contraseña del almacén |

   ```powershell
   [Convert]::ToBase64String([IO.File]::ReadAllBytes('third_party\certs\pidf-android.keystore'))
   ```

### Qué queda por tu parte

| Paso | Estado |
|---|---|
| Licencia OSI aprobada (GPL-3.0) | Hecho |
| README, CONTRIBUTING, SECURITY, avisos de terceros | Hecho |
| Compilación y pruebas en CI (Windows y Android) | Hecho |
| Flujo de publicación con firma (`release.yml`) | Hecho |
| Versiones etiquetadas (`v0.1.0`) | Hecho |
| Repositorio público con remoto | Hecho |
| Solicitud en SignPath Foundation | **Rechazada** (5 dic 2026) — volver con más tracción |
| Secretos y variables en GitHub | Falta, cuando haya certificado o se cambie a SignPath |

Con esto, cada release sale firmada con un certificado de CA pública y SAC deja de
bloquearla.

---

## Opción 2: Azure Artifact Signing (antes Trusted Signing)

Firma en la nube de Microsoft con certificado de CA, sin USB ni tarjeta.

- **Precio:** ~9,99 $/mes.
- **Dónde está disponible:** organizaciones de EE. UU., Canadá, Unión Europea y Reino Unido;
  **particulares solo de EE. UU. y Canadá**.
- **SmartScreen:** sigue avisando al principio; la reputación se gana release a release con
  la misma identidad de firma.
- **No vale para la Store** (es para distribuir por tu cuenta).

Como `Main Tech Solutions LLC` es una empresa estadounidense, la vía de organización podría
encajar; hay que pasar la validación de identidad (unos días) y pagar la suscripción.

## Opción 3: certificado OV o EV de una CA

- **OV:** 150–300 $/año, con la clave en un token USB o HSM en la nube (obligatorio desde 2023).
  Es lo mismo que Azure Artifact Signing a efectos de SmartScreen, pero más caro.
- **EV:** 400 $+/año. **Ya no evita SmartScreen** desde 2024, así que no compensa solo por eso.

## Opción 4: Certum Open Source Code Signing

Certificado para proyectos de código abierto emitido por Certum (Polonia). A diferencia de
SignPath, **tú custodias la clave** (tarjeta criptográfica o SimplySign en la nube).

> **Comprobar antes de pedirlo:** el precio y las condiciones para OSS han cambiado varias
> veces; la página de Certum ya no está en la dirección que figuraba aquí. Confirmar en
> <https://certum.store> que sigue siendo gratuito (o cuánto cuesta) antes de empezar la
> verificación de identidad.

### Pasos

1. Entra en <https://certum.store/en/code-signing/code-signing-open-source> y pulsa
   **Buy now** (el precio para OSS es 0).
2. Rellena la solicitud con los datos del proyecto y **adjunta**:
   - Copia del DNI o pasaporte (verificación de identidad).
   - Enlace al repositorio público y a la licencia.
   - Descripción de para qué se usa el certificado.
3. Certum verifica la identidad (por videollamada o documento) y emite el
   certificado. Suele tardar varios días.
4. Instálalo en Windows (con SimplySign o el lector de tarjetas) y comprueba que
   aparece en `Cert:\CurrentUser\My`.
5. Firma en local:

   ```powershell
   # Busca la huella del certificado
   Get-ChildItem Cert:\CurrentUser\My |
       Where-Object { $_.Subject -like '*Open Source*' } |
       Select-Object Subject, Thumbprint, NotAfter

   # Firma los binarios del build y verifica
   pwsh build/sign.ps1 -Path windows/PiDF.App/bin/Release/net10.0-windows `
       -Thumbprint <HUELLA> -Verify
   ```

6. Para que CI firme con él, exporta a `.pfx` y guárdalo como dos secretos:

   ```powershell
   $cert = Get-ChildItem Cert:\CurrentUser\My\<HUELLA>
   Export-PfxCertificate -Cert $cert -FilePath pidf.pfx -Password (Read-Host -AsSecureString)
   [Convert]::ToBase64String([IO.File]::ReadAllBytes('pidf.pfx')) | Set-Clipboard
   ```

   | Secreto | Valor |
   |---|---|
   | `PIDF_SIGNING_PFX_BASE64` | el portapapeles del paso anterior |
   | `PIDF_SIGNING_PFX_PASSWORD` | la contraseña del `.pfx` |

   El flujo **ya está escrito** en `.github/workflows/ci.yml`: en cuanto existan esos
   secretos, CI firma x64 y ARM64 y verifica la firma.

> **Nunca** subas el `.pfx` al repositorio. Está en `.gitignore` junto con `*.pfx`
> y `*.snk`, pero conviene tenerlo presente.

---

## Cómo comprobar que un binario está bien firmado

```powershell
Get-AuthenticodeSignature windows/PiDF.App/bin/Release/net10.0-windows/PiDF.exe |
    Format-List Status, StatusMessage, SignerCertificate
```

- `Status = Valid` y un firmante con CA pública → listo.
- `Status = Valid` con «CN=piDF Development» → es el certificado de desarrollo: sirve
  para probar, **no** para distribuir.

## Qué cambia para los usuarios

| | Autofirmado | CA pública | Microsoft Store (MSIX) |
|---|---|---|---|
| Smart App Control | Bloquea (0x800711C7) | Permite | Permite |
| Aviso de SmartScreen al instalar | Sí | No (tras algo de reputación) | No |
| «Editor: desconocido» en Propiedades | Sí | No, aparece el nombre del proyecto | No, aparece Microsoft |
| Sirve para distribuir | No | Sí | Sí |
| Coste | 0 $ | 150–300 $/año | 0 $ |

**Sobre este equipo de desarrollo:** el certificado de desarrollo no sirve para Smart App
Control, y se comprobó: firmar con él y con sello de tiempo no evita el bloqueo. La política
pasó de *evaluación* a *activado* (`PreviousEnablementState = 2`) y desde entonces el
interruptor de Configuración → Seguridad de Windows → Control de aplicaciones y navegador está
deshabilitado: solo reinstalar Windows la quita. Para iterar con pruebas automáticas la salida
es Windows Sandbox (`build/run-sandbox.ps1`) o una máquina virtual sin SAC.

> **Estado de la solicitud:** enviada el 4 de diciembre de 2026 y **rechazada** el 5 de
> diciembre por falta de visibilidad pública (estrellas, colaboradores, menciones externas).
> Se puede volver a presentar cuando el proyecto tenga tracción. Mientras tanto, la vía
> gratuita es la Microsoft Store con MSIX (opción 1).

