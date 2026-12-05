<#
.SYNOPSIS
    Descarga los datos de idioma de Tesseract (tessdata) que usa el OCR propio de πDF.

.DESCRIPTION
    Tesseract (Apache-2.0) necesita un archivo .traineddata por idioma. Se usan los de
    tessdata_fast, que son los ligeros: buena precisión y unos pocos megas por idioma.
    Los datos NO se versionan; este script los deja en third_party/tessdata para que los
    proyectos los copien a su carpeta de salida.

.PARAMETER Languages
    Códigos a descargar. Por defecto español e inglés.

.PARAMETER Destination
    Carpeta destino. Por defecto third_party/tessdata.

.EXAMPLE
    pwsh build/fetch-tessdata.ps1
    pwsh build/fetch-tessdata.ps1 -Languages spa,eng,fra
#>
[CmdletBinding()]
param(
    [string[]] $Languages = @('spa', 'eng'),
    [string] $Destination = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($Destination)) {
    $Destination = Join-Path $root 'third_party/tessdata'
}

New-Item -ItemType Directory -Force -Path $Destination | Out-Null
$base = 'https://github.com/tesseract-ocr/tessdata_fast/raw/main'

foreach ($language in $Languages) {
    $target = Join-Path $Destination "$language.traineddata"
    if (Test-Path $target) {
        Write-Host "$language ya está descargado."
        continue
    }

    $url = "$base/$language.traineddata"
    Write-Host "Descargando $language desde tessdata_fast…"
    Invoke-WebRequest -Uri $url -OutFile $target -UseBasicParsing
    $size = [math]::Round((Get-Item $target).Length / 1MB, 2)
    Write-Host "  $language.traineddata ($size MB)"
}

Write-Host "Datos de idioma listos en $Destination"
