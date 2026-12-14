<#
.SYNOPSIS
    Compila el APK de πDF para Android (y opcionalmente lo instala).

.DESCRIPTION
    Deja en dist\ un APK listo para instalar:

      * Debug    -> se firma con el almacén de desarrollo y lleva los ensamblados
                    dentro del APK (sin esto la app instalada a mano aborta al
                    arrancar, porque busca los .dll fuera).
      * Release  -> se firma con el almacén de publicación y queda optimizado.
                    Si el almacén no existe, se crea aquí mismo.

    Antes de compilar descarga las librerías nativas de PDFium si faltan, y busca
    el SDK de .NET y el SDK de Android aunque no estén en el PATH.

.PARAMETER Configuration
    Debug (por defecto) o Release.

.PARAMETER Install
    Instala el APK en el dispositivo o emulador conectado.

.PARAMETER Device
    Número de serie del dispositivo (adb devices). Si se omite, el único conectado.

.PARAMETER NoSign
    No firmar en Release (solo para diagnosticar problemas de firma).

.PARAMETER KeyStore
    Ruta a tu propio almacén de firmas (.jks o .keystore). Si se indica, el APK se
    firma con él en vez de con el almacén que crea el script. Funciona en Release y
    en Debug.

.PARAMETER KeyAlias
    Alias de la clave dentro del almacén. Si se omite, se lee del almacén con keytool.

.PARAMETER StorePassword
    Contraseña del almacén. Si se omite se usa la variable de entorno
    PIDF_ANDROID_STORE_PASSWORD o se pregunta al ejecutar.

.PARAMETER KeyPassword
    Contraseña de la clave. Si se omite se usa PIDF_ANDROID_KEY_PASSWORD o la misma
    del almacén.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File build\build-android.ps1

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File build\build-android.ps1 -Configuration Release -Install

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File build\build-android.ps1 -Configuration Release -KeyStore C:\llaves\pidf.jks -KeyAlias pidf

.NOTES
    El almacén de publicación que crea el script se guarda en third_party\certs (fuera
    del control de versiones). No lo pierdas: sin él no se pueden publicar
    actualizaciones de la app en Google Play, porque Android rechaza APKs firmados con
    otra clave.
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Debug',

    [switch] $Install,

    [string] $Device,

    [switch] $NoSign,

    [string] $KeyStore,

    [string] $KeyAlias,

    [string] $StorePassword,

    [string] $KeyPassword
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$scriptRoot = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$root = [System.IO.Path]::GetFullPath((Join-Path $scriptRoot '..'))
Push-Location $root

function Test-JdkHome {
    param([string] $Path)

    if ([string]::IsNullOrWhiteSpace($Path)) { return $false }
    return (Test-Path -LiteralPath (Join-Path $Path 'bin\java.exe') -PathType Leaf) -and
        (Test-Path -LiteralPath (Join-Path $Path 'bin\jar.exe') -PathType Leaf)
}

function Get-JdkMajorVersion {
    param([string] $Path)

    $release = Join-Path $Path 'release'
    if (-not (Test-Path -LiteralPath $release -PathType Leaf)) { return $null }

    $line = Select-String -LiteralPath $release -Pattern '^JAVA_VERSION="(\d+)' -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($line -and $line.Matches.Count -gt 0) {
        return [int]$line.Matches[0].Groups[1].Value
    }

    return $null
}

function Resolve-JavaHome {
    $candidates = @()

    if (-not [string]::IsNullOrWhiteSpace($env:JAVA_HOME)) {
        $candidates += $env:JAVA_HOME
    }

    $candidates += Get-ChildItem 'C:\Program Files\Android' -Directory -Filter 'Android Studio*' -ErrorAction SilentlyContinue |
        ForEach-Object { Join-Path $_.FullName 'jbr' }

    $jdkParents = @(
        (Join-Path $env:USERPROFILE '.gradle\jdks'),
        (Join-Path $env:LOCALAPPDATA 'Microsoft'),
        'C:\Program Files\Microsoft',
        'C:\Program Files\Eclipse Adoptium',
        'C:\Program Files\Java'
    )

    foreach ($parent in $jdkParents) {
        if (Test-Path -LiteralPath $parent) {
            $candidates += Get-ChildItem -LiteralPath $parent -Directory -ErrorAction SilentlyContinue |
                ForEach-Object { $_.FullName }
        }
    }

    $fallback = $null
    foreach ($candidate in $candidates) {
        if (-not (Test-JdkHome $candidate)) { continue }

        # .NET para Android exige JDK 21; si hay otro válido se usa solo como último recurso.
        if ((Get-JdkMajorVersion $candidate) -eq 21) { return $candidate }
        if (-not $fallback) { $fallback = $candidate }
    }

    return $fallback
}

function Resolve-KeyTool {
    $candidates = @()

    if (-not [string]::IsNullOrWhiteSpace($env:JAVA_HOME)) {
        $candidates += (Join-Path $env:JAVA_HOME 'bin\keytool.exe')
    }

    $fromPath = Get-Command keytool -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($fromPath) { $candidates += $fromPath.Source }

    $candidates += @(
        'C:\Program Files\Android\Android Studio\jbr\bin\keytool.exe',
        'C:\Program Files\Android\Android Studio1\jbr\bin\keytool.exe'
    )

    foreach ($candidate in $candidates) {
        if (-not [string]::IsNullOrWhiteSpace($candidate) -and (Test-Path -LiteralPath $candidate -PathType Leaf)) {
            return $candidate
        }
    }

    return $null
}

function Read-PasswordSecret {
    param([string] $Prompt)

    $secure = Read-Host -Prompt $Prompt -AsSecureString
    $pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try {
        return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer)
    }
    finally {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer)
    }
}

function Get-KeyStoreAlias {
    param(
        [string] $KeyTool,
        [string] $KeyStorePath,
        [string] $Password
    )

    $output = & $KeyTool -list -keystore $KeyStorePath -storepass $Password 2>&1
    if ($LASTEXITCODE -ne 0) {
        throw 'No se pudo abrir el almacén de firmas. Revisa la contraseña o indica el alias con -KeyAlias.'
    }

    foreach ($line in $output) {
        $text = [string]$line
        if ($text -match '^([^,]+),\s.*(PrivateKeyEntry|trustedCertEntry)') {
            return $Matches[1].Trim()
        }
    }

    return $null
}

try {
    . (Join-Path $scriptRoot 'dotnet-path.ps1')
    $DotNet = Resolve-DotNetExecutable -PreferUserLocal

    # --- SDK de Android -----------------------------------------------------
    $androidSdk = $env:ANDROID_HOME
    if ([string]::IsNullOrWhiteSpace($androidSdk)) { $androidSdk = $env:ANDROID_SDK_ROOT }
    if ([string]::IsNullOrWhiteSpace($androidSdk)) { $androidSdk = 'D:\AndroidDIR\AndroidSDK' }
    if (-not (Test-Path $androidSdk)) {
        throw "No se encontró el SDK de Android en '$androidSdk'. Define ANDROID_HOME."
    }

    $env:ANDROID_HOME = $androidSdk
    $env:ANDROID_SDK_ROOT = $androidSdk

    # Java viene con Android Studio. Si JAVA_HOME falta o apunta a un JBR incompleto
    # (sin jar ni keytool), se busca uno valido.
    $javaHome = Resolve-JavaHome
    if ($javaHome) {
        $env:JAVA_HOME = $javaHome
    }

    $adb = Join-Path $androidSdk 'platform-tools\adb.exe'
    $keytool = if ($javaHome -and (Test-Path -LiteralPath (Join-Path $javaHome 'bin\keytool.exe') -PathType Leaf)) {
        Join-Path $javaHome 'bin\keytool.exe'
    }
    else {
        Resolve-KeyTool
    }

    # --- PDFium nativo ------------------------------------------------------
    $natives = 'third_party\pdfium-android'
    if (-not (Test-Path (Join-Path $natives 'arm64-v8a\libpdfium.so')) -or
        -not (Test-Path (Join-Path $natives 'x86_64\libpdfium.so'))) {
        Write-Host 'Descargando PDFium para Android...' -ForegroundColor Cyan
        & (Join-Path $scriptRoot 'fetch-pdfium-android.ps1')
        if ($LASTEXITCODE -ne 0) { throw 'No se pudo descargar PDFium para Android.' }
    }

    # --- Versión ------------------------------------------------------------
    $displayVersion = $null
    if (Test-Path -LiteralPath 'Directory.Build.props') {
        [xml] $props = Get-Content -LiteralPath 'Directory.Build.props'
        $versionNode = $props.SelectSingleNode('/Project/PropertyGroup/Version')
        if ($versionNode) { $displayVersion = $versionNode.InnerText }
    }

    if ([string]::IsNullOrWhiteSpace($displayVersion)) {
        [xml] $project = Get-Content -LiteralPath 'android\PiDF.Mobile\PiDF.Mobile.csproj'
        $versionNode = $project.SelectSingleNode('/Project/PropertyGroup/ApplicationDisplayVersion')
        if ($versionNode) { $displayVersion = $versionNode.InnerText }
    }

    if ([string]::IsNullOrWhiteSpace($displayVersion) -or $displayVersion -like '*$(*') {
        $displayVersion = '0.0'
    }

    # --- Firma --------------------------------------------------------------
    $buildArguments = @(
        'build', 'android/PiDF.Mobile/PiDF.Mobile.csproj',
        '-c', $Configuration,
        '-f', 'net10.0-android',
        '--nologo'
    )

    if ($javaHome) {
        $buildArguments += "-p:JavaSdkDirectory=$javaHome"
    }

    $usingOwnKeyStore = -not [string]::IsNullOrWhiteSpace($KeyStore)

    if ($usingOwnKeyStore -and $NoSign) {
        throw 'No se puede firmar con -KeyStore y a la vez pedir -NoSign.'
    }

    if ($Configuration -eq 'Debug') {
        # Fast Deployment deja los ensamblados fuera del APK y solo funciona con
        # 'dotnet run'; instalado a mano la app aborta. Se empaqueta todo.
        $buildArguments += '-p:EmbedAssembliesIntoApk=true'
    }

    $sign = -not $NoSign -and ($Configuration -eq 'Release' -or $usingOwnKeyStore)
    if ($sign) {
        if ($usingOwnKeyStore) {
            $keyStorePath = [System.IO.Path]::GetFullPath($KeyStore)
            if (-not (Test-Path -LiteralPath $keyStorePath -PathType Leaf)) {
                throw "No se encontró el almacén de firmas: $keyStorePath"
            }

            $storePass = $StorePassword
            if ([string]::IsNullOrWhiteSpace($storePass)) { $storePass = $env:PIDF_ANDROID_STORE_PASSWORD }
            if ([string]::IsNullOrWhiteSpace($storePass)) { $storePass = Read-PasswordSecret 'Contraseña del almacén de firmas' }
            if ([string]::IsNullOrWhiteSpace($storePass)) {
                throw 'Hace falta la contraseña del almacén: usa -StorePassword o define PIDF_ANDROID_STORE_PASSWORD.'
            }

            $keyPass = $KeyPassword
            if ([string]::IsNullOrWhiteSpace($keyPass)) { $keyPass = $env:PIDF_ANDROID_KEY_PASSWORD }
            if ([string]::IsNullOrWhiteSpace($keyPass)) { $keyPass = $storePass }

            $alias = $KeyAlias
            if ([string]::IsNullOrWhiteSpace($alias)) {
                if (-not $keytool) {
                    throw 'Indica el alias de la clave con -KeyAlias (no se encontró keytool para leerlo del almacén).'
                }

                $alias = Get-KeyStoreAlias -KeyTool $keytool -KeyStorePath $keyStorePath -Password $storePass
                if ([string]::IsNullOrWhiteSpace($alias)) {
                    throw 'No se pudo leer el alias del almacén. Indícalo con -KeyAlias.'
                }
            }

            Write-Host "Firmando con $keyStorePath (alias $alias)..." -ForegroundColor Cyan
        }
        else {
            $certs = 'third_party\certs'
            New-Item -ItemType Directory -Path $certs -Force | Out-Null

            $keyStorePath = Join-Path $certs 'pidf-android.keystore'
            $secretFile = Join-Path $certs 'android-signing.txt'
            $alias = 'pidf'

            if (-not (Test-Path -LiteralPath $keyStorePath)) {
                if (-not $keytool) {
                    throw 'No se encontró keytool para crear el almacén de firma. Instala un JDK o indica tu llave con -KeyStore.'
                }

                $bytes = New-Object byte[] 24
                [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
                $password = [Convert]::ToBase64String($bytes).TrimEnd('=').Replace('+', 'a').Replace('/', 'b')

                Write-Host 'Creando el almacén de firma de Android...' -ForegroundColor Cyan
                & $keytool -genkeypair -v `
                    -keystore $keyStorePath `
                    -alias $alias `
                    -keyalg RSA -keysize 4096 -validity 10000 `
                    -storepass $password -keypass $password `
                    -dname 'CN=piDF, O=piDF, C=ES' | Out-Null
                if ($LASTEXITCODE -ne 0) { throw 'No se pudo crear el almacén de firma.' }

                Set-Content -LiteralPath $secretFile -Value "alias=$alias`npassword=$password" -Encoding UTF8
                Write-Host "  guardado en $secretFile (no se sube al repositorio)" -ForegroundColor DarkGray
            }

            if (-not (Test-Path -LiteralPath $secretFile)) {
                throw "Falta $secretFile con la contraseña del almacén $keyStorePath. Indica tu llave con -KeyStore o crea el archivo con password=..."
            }

            $storePass = ((Get-Content -LiteralPath $secretFile) |
                Where-Object { $_ -like 'password=*' } |
                Select-Object -First 1) -replace '^password=', ''
            $keyPass = $storePass
        }

        $buildArguments += @(
            '-p:AndroidKeyStore=true',
            "-p:AndroidSigningKeyStore=$keyStorePath",
            "-p:AndroidSigningKeyAlias=$alias",
            "-p:AndroidSigningKeyPass=$keyPass",
            "-p:AndroidSigningStorePass=$storePass"
        )
    }

    # --- Compilar -----------------------------------------------------------
    Write-Host "Compilando Android ($Configuration)..." -ForegroundColor Cyan
    & $DotNet @buildArguments
    if ($LASTEXITCODE -ne 0) { throw 'La compilación de Android ha fallado.' }

    $apk = Get-ChildItem "android\PiDF.Mobile\bin\$Configuration\net10.0-android" -Filter '*-Signed.apk' -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1

    if (-not $apk) {
        $apk = Get-ChildItem "android\PiDF.Mobile\bin\$Configuration\net10.0-android" -Filter '*.apk' -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending |
            Select-Object -First 1
    }

    if (-not $apk) { throw 'No se generó ningún APK.' }

    $dist = Join-Path $root 'dist'
    New-Item -ItemType Directory -Path $dist -Force | Out-Null
    $finalName = "PiDF-$displayVersion-$Configuration.apk"
    $target = Join-Path $dist $finalName
    Copy-Item -LiteralPath $apk.FullName -Destination $target -Force

    $sizeMb = [math]::Round((Get-Item $target).Length / 1MB, 1)
    Write-Host ''
    Write-Host "APK: $target ($sizeMb MB)" -ForegroundColor Green

    # --- Instalar -----------------------------------------------------------
    if ($Install) {
        if (-not (Test-Path $adb)) { throw "No se encontró adb en $adb" }

        $adbArguments = @()
        if (-not [string]::IsNullOrWhiteSpace($Device)) { $adbArguments += @('-s', $Device) }

        Write-Host 'Instalando...' -ForegroundColor Cyan
        & $adb @adbArguments install -r $target
        if ($LASTEXITCODE -ne 0) { throw 'adb no pudo instalar el APK.' }
        Write-Host 'Instalado. Ábrelo como πDF en el teléfono o emulador.' -ForegroundColor Green
    }
}
finally {
    Pop-Location
}
