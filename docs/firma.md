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

La solución definitiva es firmar con un certificado emitido por una **CA pública**.
Para un proyecto GPL-3.0 hay dos programas gratuitos.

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

- **Para desarrollar** en un equipo con SAC activo, compila y espera: Windows va
  dando permiso a los binarios que va viendo. Si necesitas iterar rápido, la vía
  es compilar y probar en una máquina virtual, o desactivar SAC (decisión del
  usuario: desactivarlo **no se puede volver a activar** sin reinstalar Windows).
- **Para publicar**, la firma con CA pública no es opcional: es el único camino
  para que la app arranque en un Windows 11 recién instalado.

---

## Opción 1 (recomendada): SignPath Foundation

Firma **en la nube**, gratis para proyectos de código abierto. No hay que cuidar
ninguna clave privada: SignPath firma en su HSM y el certificado nunca toca tu PC.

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
| Repositorio público con remoto | **Falta (paso 0)** |
| Solicitud en SignPath o Certum | **Falta** |
| Secretos y variables en GitHub | **Falta**, cuando aprueben |

Con esto, cada release sale firmada con un certificado de CA pública y SAC deja de
bloquearla.

---

## Opción 2: Certum Open Source Code Signing

Certificado gratuito para proyectos de código abierto, emitido por Certum (Polonia).
A diferencia de SignPath, **tú custodias la clave** (tarjeta criptográfica o
SimplySign en la nube).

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

| | Autofirmado | CA pública |
|---|---|---|
| Smart App Control | Bloquea (0x800711C7) | Permite |
| Aviso de SmartScreen al instalar | Sí | No (tras algo de reputación) |
| «Editor: desconocido» en Propiedades | Sí | No, aparece el nombre del proyecto |
| Sirve para distribuir | No | Sí |

> **Solicitud enviada** a SignPath Foundation el 4 de diciembre de 2026 (formulario /apply, proyecto PiDF). Pendiente de respuesta; no hay que hacer nada más hasta que llegue el correo de aprobación.


> **Acuse de recibo** de SignPath Foundation el 4 de diciembre de 2026: revisan la solicitud en dias habiles y responden por correo. Mientras llega, las versiones se publican sin firmar.

