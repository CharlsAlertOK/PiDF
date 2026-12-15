<#
.SYNOPSIS
    Descarga PDFium para Android (misma compilación que la de Windows).

.DESCRIPTION
    Los binarios NO se versionan: se bajan a third_party/pdfium-android y el proyecto
    android/PiDF.Mobile los empaqueta por arquitectura. Hacen falta tres:
      * x86_64      para el emulador
      * arm64-v8a   para los móviles reales
      * armeabi-v7a para los móviles antiguos de 32 bits

.PARAMETER Version
    Etiqueta del release de bblanchon/pdfium-binaries, por ejemplo 'chromium/8193'.

.EXAMPLE
    ./build/fetch-pdfium-android.ps1 -Version chromium/8193
#>
[CmdletBinding()]
param(
    [string] $Version = 'chromium/8193',
    [string] $Root = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($Root)) {
    $Root = Join-Path $PSScriptRoot '..\third_party\pdfium-android'
}

$arquitecturas = @{
    'x64'   = 'x86_64'
    'arm64' = 'arm64-v8a'
    'arm'   = 'armeabi-v7a'
}

$etiqueta = [uri]::EscapeDataString($Version)
New-Item -ItemType Directory -Force -Path $Root | Out-Null

foreach ($abi in $arquitecturas.Keys) {
    $destino = Join-Path $Root $arquitecturas[$abi]
    $so = Join-Path $destino 'libpdfium.so'

    if (Test-Path $so) {
        Write-Host "Ya está: $so"
        continue
    }

    $url = "https://github.com/bblanchon/pdfium-binaries/releases/download/$etiqueta/pdfium-android-$abi.tgz"
    $paquete = Join-Path $env:TEMP "pdfium-android-$abi.tgz"
    $carpeta = Join-Path $env:TEMP "pdfium-android-$abi"

    Write-Host "Descargando $url"
    Invoke-WebRequest -Uri $url -OutFile $paquete -UseBasicParsing

    if (Test-Path $carpeta) { Remove-Item $carpeta -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $carpeta | Out-Null
    tar -xzf $paquete -C $carpeta

    $encontrado = Get-ChildItem $carpeta -Recurse -Filter 'libpdfium.so' | Select-Object -First 1
    if (-not $encontrado) {
        throw "El paquete $abi no trae libpdfium.so"
    }

    New-Item -ItemType Directory -Force -Path $destino | Out-Null
    Copy-Item $encontrado.FullName $so -Force

    Remove-Item $paquete -Force
    Remove-Item $carpeta -Recurse -Force

    $tamano = [math]::Round((Get-Item $so).Length / 1MB, 1)
    Write-Host "Listo: $so ($tamano MB)"
}
