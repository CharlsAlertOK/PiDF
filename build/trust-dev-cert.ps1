<#
.SYNOPSIS
    Confía el certificado de desarrollo de πDF en el equipo (requiere administrador).

.DESCRIPTION
    Smart App Control solo deja ejecutar binarios sin reputación si tienen una
    firma válida cuya cadena de confianza sea aceptada por la política del equipo.
    Un certificado autofirmado instalado solo en el almacén del usuario no basta:
    hay que instalarlo también en los almacenes de la máquina.

    Este script copia el certificado PÚBLICO (no la clave privada) a:
      - LocalMachine\Root              (para que la cadena sea válida)
      - LocalMachine\TrustedPublisher  (para que Windows lo reconozca como editor)

    Con eso puedes ejecutar tus compilaciones firmadas sin desactivar Smart App
    Control. Solo afecta a los binarios firmados con ESTE certificado.

    Es un cambio pequeño y reversible: usa -Remove para deshacerlo.

.PARAMETER CertificatePath
    Ruta al .cer. Por omisión, third_party/certs/pidf-dev.cer.

.PARAMETER Remove
    Quita el certificado de los almacenes de la máquina.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File build\trust-dev-cert.ps1
#>
[CmdletBinding()]
param(
    [string] $CertificatePath = '',
    [switch] $Remove
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$scriptRoot = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
if ([string]::IsNullOrWhiteSpace($CertificatePath)) {
    $CertificatePath = Join-Path $scriptRoot '..\third_party\certs\pidf-dev.cer'
}

$CertificatePath = [System.IO.Path]::GetFullPath($CertificatePath)

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal $identity
$isAdmin = $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

if (-not $isAdmin) {
    Write-Host 'Se necesitan permisos de administrador. Abriendo una ventana elevada…' -ForegroundColor Yellow
    $arguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"")
    if (-not [string]::IsNullOrWhiteSpace($CertificatePath)) {
        $arguments += @('-CertificatePath', "`"$CertificatePath`"")
    }

    if ($Remove) {
        $arguments += '-Remove'
    }

    $elevated = Start-Process -FilePath (Get-Process -Id $PID).Path -ArgumentList $arguments -Verb RunAs -Wait -PassThru
    exit $elevated.ExitCode
}

if ($Remove) {
    foreach ($store in 'Cert:\LocalMachine\Root', 'Cert:\LocalMachine\TrustedPublisher') {
        $items = Get-ChildItem $store | Where-Object { $_.Subject -like '*CN=piDF Development*' }
        foreach ($item in $items) {
            Remove-Item -Path (Join-Path $store $item.Thumbprint) -Force
            Write-Host "  quitado de $store ($($item.Thumbprint))" -ForegroundColor Green
        }
    }

    Write-Host 'Certificado de desarrollo retirado del equipo.' -ForegroundColor Cyan
    exit 0
}

if (-not (Test-Path $CertificatePath)) {
    throw "No existe $CertificatePath. Ejecuta primero build\new-dev-cert.ps1"
}

foreach ($store in 'Cert:\LocalMachine\Root', 'Cert:\LocalMachine\TrustedPublisher') {
    Import-Certificate -FilePath $CertificatePath -CertStoreLocation $store | Out-Null
    Write-Host "  instalado en $store" -ForegroundColor Green
}

Write-Host ''
Write-Host 'Listo: las compilaciones firmadas con el certificado de desarrollo ya se pueden ejecutar.' -ForegroundColor Cyan
Write-Host 'Para deshacerlo:  powershell -ExecutionPolicy Bypass -File build\trust-dev-cert.ps1 -Remove' -ForegroundColor DarkGray
