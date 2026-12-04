<#
.SYNOPSIS
    Compila, firma y ejecuta las pruebas de PiDF.

.DESCRIPTION
    Con Smart App Control activo, los binarios de prueba recien compilados tambien
    necesitan firma valida para poder ejecutarse. Este script hace el ciclo
    completo: compilar, firmar y lanzar el ejecutable de pruebas (xUnit v3 se
    ejecuta como aplicacion propia, sin host intermedio).

.PARAMETER Configuration
    Debug (por defecto) o Release.

.PARAMETER Thumbprint
    Huella del certificado. Si se omite se busca "piDF Development".

.PARAMETER SkipSign
    No firmar (equipos sin Smart App Control).

.PARAMETER Filter
    Filtro de xUnit v3, por ejemplo "-class PiDF.Tests.PdfiumDocumentTests".
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Debug',

    [string] $Thumbprint,

    [switch] $SkipSign,

    [string] $Filter
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$scriptRoot = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$root = [System.IO.Path]::GetFullPath((Join-Path $scriptRoot '..'))
Push-Location $root

try {
    . (Join-Path $scriptRoot 'dotnet-path.ps1')

    & $DotNet build tests/PiDF.Tests -c $Configuration --nologo
    if ($LASTEXITCODE -ne 0) { throw 'La compilacion de las pruebas ha fallado.' }

    if (-not $SkipSign) {
        if ([string]::IsNullOrWhiteSpace($Thumbprint)) {
            $Thumbprint = (Get-ChildItem Cert:\CurrentUser\My |
                Where-Object { $_.Subject -like '*CN=piDF Development*' -and $_.HasPrivateKey } |
                Sort-Object NotAfter -Descending |
                Select-Object -First 1).Thumbprint
        }

        if ([string]::IsNullOrWhiteSpace($Thumbprint)) {
            Write-Warning 'No hay certificado de desarrollo; las pruebas pueden ser bloqueadas por Smart App Control.'
        }
        else {
            $output = "tests\PiDF.Tests\bin\$Configuration\net10.0"
            & (Join-Path $scriptRoot 'sign.ps1') -Path $output -Thumbprint $Thumbprint
            if ($LASTEXITCODE -ne 0) { throw 'La firma ha fallado.' }
        }
    }

    $arguments = @('run', '--project', 'tests/PiDF.Tests', '-c', $Configuration, '--no-build')
    if (-not [string]::IsNullOrWhiteSpace($Filter)) {
        $arguments += @('--', '-filter', $Filter)
    }

    & $DotNet @arguments
    exit $LASTEXITCODE
}
finally {
    Pop-Location
}
