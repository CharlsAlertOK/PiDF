<#
.SYNOPSIS
    Compila y ejecuta PiDF.

.DESCRIPTION
    Con Smart App Control activo (VerifiedAndReputablePolicyState = 1) el
    ejecutable y sus ensamblados quedan bloqueados con 0x800711C7 aunque esten
    firmados con un certificado propio. Da igual como se arranque: el bloqueo
    salta al cargar PiDF.dll, asi que ni `dotnet PiDF.dll` ni el .exe se libran.

    Por eso, si la politica esta activada, este script lanza la aplicacion dentro
    de Windows Sandbox (build/run-sandbox.ps1), que es un Windows limpio donde
    Smart App Control no esta soportado. Usa -Force para intentarlo en el equipo
    de todas formas.

.PARAMETER Document
    PDF que se abre al arrancar.

.PARAMETER Labels
    Abre directamente el asistente de etiquetas.

.PARAMETER UseExe
    Lanza PiDF.exe en lugar del host de .NET.

.PARAMETER NoBuild
    No recompila; usa la ultima compilacion.

.PARAMETER Force
    Ejecuta en el equipo aunque Smart App Control este activo.

.PARAMETER KeepOpen
    Con el sandbox, deja la ventana abierta en vez de cerrarla al terminar.
#>
[CmdletBinding()]
param(
    [string] $Document,
    [switch] $Labels,
    [switch] $UseExe,
    [switch] $NoBuild,
    [switch] $Force,
    [switch] $KeepOpen
)

$ErrorActionPreference = 'Stop'

$scriptRoot = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$root = [System.IO.Path]::GetFullPath((Join-Path $scriptRoot '..'))
$output = Join-Path $root 'windows\PiDF.App\bin\Debug\net10.0-windows10.0.19041.0'

. (Join-Path $scriptRoot 'dotnet-path.ps1')

$estadoSac = (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\CI\Policy' -ErrorAction SilentlyContinue).VerifiedAndReputablePolicyState
if ($estadoSac -eq 1 -and -not $Force) {
    Write-Warning 'Smart App Control esta activado: bloquea PiDF (0x800711C7). Se abre en Windows Sandbox.'
    $sandbox = Join-Path $scriptRoot 'run-sandbox.ps1'
    $parametros = @{}
    if (-not [string]::IsNullOrWhiteSpace($Document)) { $parametros['Document'] = $Document }
    if ($KeepOpen) { $parametros['KeepOpen'] = $true }
    & $sandbox @parametros
    return
}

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
        Write-Host 'Iniciado con el host de .NET.'
    }
    finally {
        Pop-Location
    }
}
