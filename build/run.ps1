<#
.SYNOPSIS
    Compila, firma y ejecuta PiDF.

.DESCRIPTION
    Con Smart App Control activo, el ejecutable PiDF.exe puede quedar bloqueado
    (aviso 0x800711C7) aunque esté firmado, porque la política solo acepta firmas
    de una CA pública. El host oficial de .NET (dotnet.exe, firmado por Microsoft)
    sí está permitido, así que este script lanza la aplicación como
    `dotnet PiDF.dll`, que funciona igual.

    Si el ejecutable no está bloqueado, usa -UseExe.

.PARAMETER Document
    PDF que se abre al arrancar.

.PARAMETER Labels
    Abre directamente el asistente de etiquetas.

.PARAMETER UseExe
    Lanza PiDF.exe en lugar del host de .NET.

.PARAMETER NoBuild
    No recompila; usa la última compilación.
#>
[CmdletBinding()]
param(
    [string] $Document,
    [switch] $Labels,
    [switch] $UseExe,
    [switch] $NoBuild
)

$ErrorActionPreference = 'Stop'

$scriptRoot = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$root = [System.IO.Path]::GetFullPath((Join-Path $scriptRoot '..'))
$output = Join-Path $root 'windows\PiDF.App\bin\Debug\net10.0-windows10.0.19041.0'

. (Join-Path $scriptRoot 'dotnet-path.ps1')

if (-not $NoBuild) {
    & (Join-Path $scriptRoot 'build.ps1') | Out-Null
}

$arguments = @()
if (-not [string]::IsNullOrWhiteSpace($Document)) {
    $arguments += [System.IO.Path]::GetFullPath($Document)
}

if ($Labels) {
    $arguments += '--labels'
}

if ($UseExe) {
    $exe = Join-Path $output 'PiDF.exe'
    Start-Process -FilePath $exe -ArgumentList $arguments
    Write-Host "Iniciado: $exe"
}
else {
    Push-Location $output
    try {
        Start-Process -FilePath $DotNet -ArgumentList (@('PiDF.dll') + $arguments) -WorkingDirectory $output
        Write-Host 'Iniciado con el host de .NET (evita el bloqueo de Smart App Control).'
    }
    finally {
        Pop-Location
    }
}
