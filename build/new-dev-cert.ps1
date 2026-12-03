<#
.SYNOPSIS
    Crea un certificado de firma de codigo para desarrollo y lo marca como de confianza.

.DESCRIPTION
    Smart App Control (y SmartScreen) permiten ejecutar un binario sin reputacion
    cuando tiene una firma Authenticode valida. Para desarrollo se usa un
    certificado autofirmado propio que se instala en los almacenes del usuario:

      - CurrentUser\My                (clave privada para firmar)
      - CurrentUser\Root              (para que la cadena sea valida)
      - CurrentUser\TrustedPublisher  (para que Windows lo considere editor de confianza)

    El .pfx resultante se guarda fuera del control de versiones (third_party/certs).

    ADVERTENCIA: este certificado sirve solo para desarrollo. Nunca debe usarse
    para distribuir PiDF: cualquiera con la clave privada podria firmar codigo en
    nombre del proyecto. Para las versiones publicas se usa un certificado de
    firma de codigo real.

.PARAMETER Name
    Nombre comun del certificado.

.PARAMETER Years
    Validez en anos.

.PARAMETER Password
    Contrasena del .pfx exportado. Si se omite se genera una aleatoria y se
    muestra por pantalla (no se guarda en ningun archivo versionado).
#>
[CmdletBinding()]
param(
    [string] $Name = 'piDF Development Code Signing',
    [int] $Years = 3,
    [string] $Password
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$scriptRoot = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$certDirectory = Join-Path $scriptRoot '..\third_party\certs'
New-Item -ItemType Directory -Force $certDirectory | Out-Null
$certDirectory = [System.IO.Path]::GetFullPath($certDirectory)

if ([string]::IsNullOrWhiteSpace($Password)) {
    $bytes = New-Object byte[] 24
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $rng.GetBytes($bytes)
    $rng.Dispose()
    $Password = [Convert]::ToBase64String($bytes)
}

$existing = Get-ChildItem Cert:\CurrentUser\My |
    Where-Object { $_.Subject -like "*CN=$Name*" -and $_.HasPrivateKey } |
    Sort-Object NotAfter -Descending |
    Select-Object -First 1

if ($existing) {
    Write-Host "Reutilizando el certificado existente ($($existing.Thumbprint))." -ForegroundColor Yellow
    $cert = $existing
}
else {
    Write-Host "Creando certificado de firma de codigo..." -ForegroundColor Cyan
    $cert = New-SelfSignedCertificate `
        -Type CodeSigningCert `
        -Subject "CN=$Name, O=piDF, C=ES" `
        -KeyUsage DigitalSignature `
        -KeyExportPolicy Exportable `
        -KeyAlgorithm RSA `
        -KeyLength 3072 `
        -HashAlgorithm SHA256 `
        -CertStoreLocation 'Cert:\CurrentUser\My' `
        -NotAfter (Get-Date).AddYears($Years) `
        -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}')
}

$cerPath = Join-Path $certDirectory 'pidf-dev.cer'
$pfxPath = Join-Path $certDirectory 'pidf-dev.pfx'
$securePassword = ConvertTo-SecureString -String $Password -AsPlainText -Force

Export-Certificate -Cert $cert -FilePath $cerPath -Type Cert | Out-Null
Export-PfxCertificate -Cert $cert -FilePath $pfxPath -Password $securePassword | Out-Null

function Add-ToStore {
    param([string] $Store, [System.Security.Cryptography.X509Certificates.X509Certificate2] $Certificate)

    $alreadyThere = Get-ChildItem $Store | Where-Object { $_.Thumbprint -eq $Certificate.Thumbprint }
    if ($alreadyThere) {
        Write-Host "  ya presente en $Store" -ForegroundColor DarkGray
        return
    }

    Import-Certificate -FilePath $cerPath -CertStoreLocation $Store | Out-Null
    Write-Host "  instalado en $Store" -ForegroundColor Green
}

Write-Host "Instalando la confianza del certificado:" -ForegroundColor Cyan
Add-ToStore -Store 'Cert:\CurrentUser\Root' -Certificate $cert
Add-ToStore -Store 'Cert:\CurrentUser\TrustedPublisher' -Certificate $cert

Write-Host ''
Write-Host 'Certificado de desarrollo listo.' -ForegroundColor Green
Write-Host "  Asunto:      $($cert.Subject)"
Write-Host "  Huella:      $($cert.Thumbprint)"
Write-Host "  Vence:       $($cert.NotAfter.ToString('yyyy-MM-dd'))"
Write-Host "  PFX:         $pfxPath"
Write-Host "  Contrasena:  $Password"
Write-Host ''
Write-Host 'Firma la compilacion con:' -ForegroundColor Cyan
Write-Host "  pwsh build/sign.ps1 -Path windows/PiDF.App/bin/Debug/net10.0-windows -Thumbprint $($cert.Thumbprint)"
