<#
.SYNOPSIS
    Firma con Authenticode los binarios de PiDF.

.DESCRIPTION
    Firma todos los ejecutables y bibliotecas de PiDF (propios y nativos) con un
    certificado de firma de codigo, usando SHA-256 y, si se indica, sellado de
    tiempo RFC 3161.

    Motivo: Smart App Control bloquea los binarios sin reputacion que no tienen
    una firma valida. Una firma Authenticode correcta permite ejecutarlos y,
    ademas, es lo que necesita cualquier distribucion publica.

    Los binarios de terceros (pdfium.dll, Wpf.Ui.dll, ...) no se firman: se
    distribuyen tal cual los publica su autor, con su propia licencia.

.PARAMETER Path
    Archivo o carpeta a firmar. En una carpeta se firman solo los binarios de
    PiDF (PiDF.exe, PiDF.dll, PiDF.Cli.exe, PiDF.Cli.dll y los PiDF.*.dll).

.PARAMETER Thumbprint
    Huella del certificado en CurrentUser\My o LocalMachine\My.

.PARAMETER PfxPath
    Alternativa a -Thumbprint: ruta a un .pfx. Requiere -PfxPassword.

.PARAMETER PfxPassword
    Contrasena del .pfx.

.PARAMETER TimestampServer
    Servidor de sellado de tiempo RFC 3161. Cadena vacia para firmar sin sello
    (solo valido en pruebas locales sin conexion).

.PARAMETER Verify
    Comprueba la firma despues de aplicarla.
#>
[CmdletBinding(DefaultParameterSetName = 'Thumbprint')]
param(
    [Parameter(Mandatory = $true)]
    [string[]] $Path,

    [Parameter(Mandatory = $true, ParameterSetName = 'Thumbprint')]
    [string] $Thumbprint,

    [Parameter(Mandatory = $true, ParameterSetName = 'Pfx')]
    [string] $PfxPath,

    [Parameter(Mandatory = $true, ParameterSetName = 'Pfx')]
    [string] $PfxPassword,

    [string] $TimestampServer = 'http://timestamp.digicert.com',

    [switch] $Verify
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Get-SigningCertificate {
    if ($PSCmdlet.ParameterSetName -eq 'Pfx') {
        $secure = ConvertTo-SecureString -String $PfxPassword -AsPlainText -Force
        return [System.Security.Cryptography.X509Certificates.X509Certificate2]::new(
            [System.IO.Path]::GetFullPath($PfxPath),
            $secure,
            [System.Security.Cryptography.X509Certificates.X509KeyStorageFlags]::Exportable)
    }

    foreach ($store in 'Cert:\CurrentUser\My', 'Cert:\LocalMachine\My') {
        $found = Get-ChildItem $store -ErrorAction SilentlyContinue |
            Where-Object { $_.Thumbprint -eq $Thumbprint -and $_.HasPrivateKey } |
            Select-Object -First 1
        if ($found) { return $found }
    }

    throw "No se encontro el certificado $Thumbprint con clave privada."
}

$certificate = Get-SigningCertificate
Write-Host "Firmando con: $($certificate.Subject)" -ForegroundColor Cyan

$files = New-Object System.Collections.Generic.List[string]
foreach ($item in $Path) {
    $full = [System.IO.Path]::GetFullPath($item)
    if (Test-Path -LiteralPath $full -PathType Container) {
        Get-ChildItem -LiteralPath $full -File | Where-Object {
            $_.Extension -in '.exe', '.dll' -and $_.BaseName -like 'PiDF*'
        } | ForEach-Object { $files.Add($_.FullName) }
    }
    elseif (Test-Path -LiteralPath $full) {
        $files.Add($full)
    }
    else {
        Write-Warning "No existe: $full"
    }
}

if ($files.Count -eq 0) {
    throw 'No se encontro ningun binario que firmar.'
}

$failed = 0
foreach ($file in $files) {
    $parameters = @{
        FilePath      = $file
        Certificate   = $certificate
        HashAlgorithm = 'SHA256'
    }

    if (-not [string]::IsNullOrWhiteSpace($TimestampServer)) {
        $parameters.TimestampServer = $TimestampServer
    }

    $result = Set-AuthenticodeSignature @parameters

    if ($result.Status -eq 'Valid') {
        Write-Host ("  OK    " + (Split-Path -Leaf $file)) -ForegroundColor Green
    }
    else {
        $failed++
        Write-Warning ("  " + $result.Status + "  " + (Split-Path -Leaf $file) + " :: " + $result.StatusMessage)
    }

    if ($Verify) {
        $check = Get-AuthenticodeSignature -FilePath $file
        Write-Host ("        verificacion: " + $check.Status) -ForegroundColor DarkGray
    }
}

Write-Host ''
if ($failed -gt 0) {
    Write-Warning "$failed archivo(s) sin firma valida. Comprueba que el certificado este en el almacen de confianza."
    exit 1
}

Write-Host "Firmados $($files.Count) archivo(s)." -ForegroundColor Green
