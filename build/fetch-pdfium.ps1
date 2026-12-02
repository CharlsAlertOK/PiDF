<#
.SYNOPSIS
    Descarga los binarios nativos de PDFium desde bblanchon/pdfium-binaries.

.DESCRIPTION
    PDFium (BSD-3-Clause) se publica como binarios precompilados para Windows.
    Este script deja el resultado en third_party/pdfium/<arch>/ para que los
    proyectos lo copien a su carpeta de salida. Los binarios NO se versionan.

.PARAMETER Architecture
    Arquitecturas a descargar: x64 y/o arm64. Por defecto ambas.

.PARAMETER Destination
    Carpeta destino. Por defecto third_party/pdfium.

.PARAMETER Version
    Etiqueta de release (por ejemplo 'chromium/7800'). Por defecto la última.
#>
[CmdletBinding()]
param(
    [string[]] $Architecture = @('x64', 'arm64'),
    [string] $Destination = '',
    [string] $Version = 'latest'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if ([string]::IsNullOrWhiteSpace($Destination)) {
    $scriptRoot = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
    $Destination = Join-Path $scriptRoot '..\third_party\pdfium'
}

$Destination = [System.IO.Path]::GetFullPath($Destination)
$staging = Join-Path ([System.IO.Path]::GetTempPath()) ("pidf-pdfium-" + [System.Guid]::NewGuid().ToString('N'))

try {
    New-Item -ItemType Directory -Force -Path $staging | Out-Null

    foreach ($arch in $Architecture) {
        $asset = "pdfium-win-$arch.tgz"
        $url = if ($Version -eq 'latest') {
            "https://github.com/bblanchon/pdfium-binaries/releases/latest/download/$asset"
        } else {
            "https://github.com/bblanchon/pdfium-binaries/releases/download/$Version/$asset"
        }

        $archive = Join-Path $staging $asset
        $extract = Join-Path $staging $arch
        $target = Join-Path $Destination $arch

        Write-Host "Descargando $asset ..." -ForegroundColor Cyan
        Invoke-WebRequest -Uri $url -OutFile $archive -UseBasicParsing

        New-Item -ItemType Directory -Force -Path $extract | Out-Null
        tar -xzf $archive -C $extract
        if ($LASTEXITCODE -ne 0) { throw "No se pudo extraer $asset (tar $LASTEXITCODE)." }

        if (Test-Path $target) { Remove-Item -Recurse -Force $target }
        New-Item -ItemType Directory -Force -Path $target | Out-Null

        foreach ($part in 'bin', 'include', 'licenses') {
            $source = Join-Path $extract $part
            if (Test-Path $source) { Copy-Item -Recurse -Force $source (Join-Path $target $part) }
        }
        foreach ($file in 'LICENSE', 'VERSION', 'args.gn') {
            $source = Join-Path $extract $file
            if (Test-Path $source) { Copy-Item -Force $source (Join-Path $target $file) }
        }

        $dll = Join-Path $target 'bin\pdfium.dll'
        if (-not (Test-Path $dll)) { throw "Falta $dll tras la extracción." }

        $size = [math]::Round((Get-Item $dll).Length / 1MB, 2)
        Write-Host "  -> $target (pdfium.dll, $size MB)" -ForegroundColor Green
    }
}
finally {
    if (Test-Path $staging) { Remove-Item -Recurse -Force $staging -ErrorAction SilentlyContinue }
}

Write-Host 'PDFium listo.' -ForegroundColor Green
