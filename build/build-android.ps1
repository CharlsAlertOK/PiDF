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

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File build\build-android.ps1

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File build\build-android.ps1 -Configuration Release -Install

.NOTES
    El almacén de publicación se guarda en third_party\certs (fuera del control de
    versiones). No lo pierdas: sin él no se pueden publicar actualizaciones de la
    app en Google Play, porque Android rechaza APKs firmados con otra clave.
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Debug',

    [switch] $Install,

    [string] $Device,

    [switch] $NoSign
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$scriptRoot = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$root = [System.IO.Path]::GetFullPath((Join-Path $scriptRoot '..'))
Push-Location $root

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

    # Java viene con Android Studio; si no está en el PATH hay que apuntarlo.
    if ([string]::IsNullOrWhiteSpace($env:JAVA_HOME)) {
        $jbr = 'C:\Program Files\Android\Android Studio\jbr'
        if (Test-Path $jbr) { $env:JAVA_HOME = $jbr }
    }

    $adb = Join-Path $androidSdk 'platform-tools\adb.exe'
    $keytool = if ([string]::IsNullOrWhiteSpace($env:JAVA_HOME)) { 'keytool' } else { Join-Path $env:JAVA_HOME 'bin\keytool.exe' }

    # --- PDFium nativo ------------------------------------------------------
    $natives = 'third_party\pdfium-android'
    if (-not (Test-Path (Join-Path $natives 'arm64-v8a\libpdfium.so')) -or
        -not (Test-Path (Join-Path $natives 'x86_64\libpdfium.so'))) {
        Write-Host 'Descargando PDFium para Android...' -ForegroundColor Cyan
        & (Join-Path $scriptRoot 'fetch-pdfium-android.ps1')
        if ($LASTEXITCODE -ne 0) { throw 'No se pudo descargar PDFium para Android.' }
    }

    # --- Versión ------------------------------------------------------------
    [xml] $project = Get-Content 'android\PiDF.Mobile\PiDF.Mobile.csproj'
    $displayVersion = ($project.Project.PropertyGroup |
        Where-Object { $_.ApplicationDisplayVersion } |
        Select-Object -First 1).ApplicationDisplayVersion
    if ([string]::IsNullOrWhiteSpace($displayVersion)) { $displayVersion = '0.0' }

    # --- Firma --------------------------------------------------------------
    $buildArguments = @(
        'build', 'android/PiDF.Mobile/PiDF.Mobile.csproj',
        '-c', $Configuration,
        '-f', 'net10.0-android',
        '--nologo'
    )

    if ($Configuration -eq 'Debug') {
        # Fast Deployment deja los ensamblados fuera del APK y solo funciona con
        # 'dotnet run'; instalado a mano la app aborta. Se empaqueta todo.
        $buildArguments += '-p:EmbedAssembliesIntoApk=true'
    }
    elseif (-not $NoSign) {
        $certs = 'third_party\certs'
        New-Item -ItemType Directory -Path $certs -Force | Out-Null

        $keyStore = Join-Path $certs 'pidf-android.keystore'
        $secretFile = Join-Path $certs 'android-signing.txt'
        $alias = 'pidf'

        if (-not (Test-Path $keyStore)) {
            $bytes = New-Object byte[] 24
            [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
            $password = [Convert]::ToBase64String($bytes).TrimEnd('=').Replace('+', 'a').Replace('/', 'b')

            Write-Host 'Creando el almacén de firma de Android...' -ForegroundColor Cyan
            & $keytool -genkeypair -v `
                -keystore $keyStore `
                -alias $alias `
                -keyalg RSA -keysize 4096 -validity 10000 `
                -storepass $password -keypass $password `
                -dname 'CN=piDF, O=piDF, C=ES' | Out-Null
            if ($LASTEXITCODE -ne 0) { throw 'No se pudo crear el almacén de firma.' }

            Set-Content -LiteralPath $secretFile -Value "alias=$alias`npassword=$password" -Encoding UTF8
            Write-Host "  guardado en $secretFile (no se sube al repositorio)" -ForegroundColor DarkGray
        }

        $password = ((Get-Content -LiteralPath $secretFile) |
            Where-Object { $_ -like 'password=*' } |
            Select-Object -First 1) -replace '^password=', ''

        $buildArguments += @(
            '-p:AndroidKeyStore=true',
            "-p:AndroidSigningKeyStore=$([System.IO.Path]::GetFullPath($keyStore))",
            "-p:AndroidSigningKeyAlias=$alias",
            "-p:AndroidSigningKeyPass=$password",
            "-p:AndroidSigningStorePass=$password"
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
