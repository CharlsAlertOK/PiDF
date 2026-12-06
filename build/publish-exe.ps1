<#
.SYNOPSIS
    Publica PiDF como un unico PiDF.exe autocontenido.

.DESCRIPTION
    Con Smart App Control activo, los binarios recien compilados se bloquean al
    arrancar (0x800711C7) aunque se firmen con un certificado propio. El
    ejecutable unico autocontenido si arranca, asi que es la forma practica de
    probar en un equipo con esa proteccion sin arriesgar el resto del sistema.

    El resultado no necesita .NET instalado: lleva el runtime dentro.

.PARAMETER Configuration
    Release (por defecto) o Debug.

.PARAMETER Architecture
    win-x64 (por defecto) o win-arm64.

.PARAMETER Output
    Carpeta de salida. Por omision, artifacts\piDF-exe.
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Release',

    [ValidateSet('win-x64', 'win-arm64')]
    [string] $Architecture = 'win-x64',

    [string] $Output
)

$ErrorActionPreference = 'Stop'

$scriptRoot = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$root = [System.IO.Path]::GetFullPath((Join-Path $scriptRoot '..'))

if ([string]::IsNullOrWhiteSpace($Output)) {
    $Output = Join-Path $root 'artifacts\piDF-exe'
}

. (Join-Path $scriptRoot 'dotnet-path.ps1')

Write-Host "Publicando un unico PiDF.exe ($Architecture, $Configuration)..." -ForegroundColor Cyan

& $DotNet publish (Join-Path $root 'windows\PiDF.App\PiDF.App.csproj') `
    -c $Configuration `
    -r $Architecture `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -o $Output

if ($LASTEXITCODE -ne 0) {
    throw 'La publicacion ha fallado.'
}

$exe = Join-Path $Output 'PiDF.exe'
Write-Host "Listo: $exe" -ForegroundColor Green
Write-Host 'Ese archivo se puede ejecutar directamente, sin instalar .NET.' -ForegroundColor Green
