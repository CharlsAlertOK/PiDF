<#
.SYNOPSIS
    Compila PiDF.

.DESCRIPTION
    Por omision NO firma: con Smart App Control activo, una firma hecha con un
    certificado propio (que no es de una CA publica) hace que Windows bloquee el
    arranque con 0x800711C7, mientras que el mismo binario sin firmar se ejecuta
    sin problema. La firma se reserva para el CI, que es donde se publican las
    versiones.

.PARAMETER Configuration
    Debug (por defecto) o Release.

.PARAMETER Thumbprint
    Huella del certificado. Si se omite se busca uno con asunto "piDF Development".

.PARAMETER Sign
    Firma los binarios (solo fuera de un equipo con Smart App Control).

.PARAMETER Run
    Ejecuta la aplicacion al terminar (con el primer archivo PDF que se indique).
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Debug',

    [string] $Thumbprint,

    [switch] $Sign,

    [switch] $Run,

    [string] $Document
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$scriptRoot = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$root = [System.IO.Path]::GetFullPath((Join-Path $scriptRoot '..'))
Push-Location $root

try {
    . (Join-Path $scriptRoot 'dotnet-path.ps1')

    if (-not (Test-Path 'third_party\pdfium\x64\bin\pdfium.dll')) {
        Write-Host 'Descargando PDFium...' -ForegroundColor Cyan
        & (Join-Path $scriptRoot 'fetch-pdfium.ps1')
    }

    Write-Host "Compilando ($Configuration)..." -ForegroundColor Cyan
    & $DotNet build -c $Configuration --nologo
    if ($LASTEXITCODE -ne 0) { throw 'La compilacion ha fallado.' }

    if ($Sign) {
        if ([string]::IsNullOrWhiteSpace($Thumbprint)) {
            $Thumbprint = (Get-ChildItem Cert:\CurrentUser\My |
                Where-Object { $_.Subject -like '*CN=piDF Development*' -and $_.HasPrivateKey } |
                Sort-Object NotAfter -Descending |
                Select-Object -First 1).Thumbprint
        }

        if ([string]::IsNullOrWhiteSpace($Thumbprint)) {
            Write-Warning 'No hay certificado de desarrollo. Ejecuta build/new-dev-cert.ps1 o compila sin -Sign.'
        }
        else {
            $output = "windows\PiDF.App\bin\$Configuration\net10.0-windows10.0.19041.0"
            & (Join-Path $scriptRoot 'sign.ps1') -Path $output -Thumbprint $Thumbprint
            if ($LASTEXITCODE -ne 0) { throw 'La firma ha fallado.' }

            $cliOutput = "windows\PiDF.Cli\bin\$Configuration\net10.0-windows"
            if (Test-Path $cliOutput) {
                & (Join-Path $scriptRoot 'sign.ps1') -Path $cliOutput -Thumbprint $Thumbprint
            }
        }
    }

    Write-Host 'Listo.' -ForegroundColor Green

    if ($Run) {
        $exe = "windows\PiDF.App\bin\$Configuration\net10.0-windows10.0.19041.0\PiDF.exe"
        if ($Document) { Start-Process $exe -ArgumentList $Document } else { Start-Process $exe }
    }
}
finally {
    Pop-Location
}
