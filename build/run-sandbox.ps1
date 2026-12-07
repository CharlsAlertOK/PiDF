<#
.SYNOPSIS
    Ejecuta PiDF dentro de Windows Sandbox.

.DESCRIPTION
    Smart App Control bloquea los binarios de PiDF (0x800711C7) en un equipo con
    la política activada, y no admite ni el host de .NET ni una firma propia. Una
    maquina virtual si: Windows Sandbox arranca un Windows limpio donde Smart App
    Control no esta soportado, asi que la aplicacion se ejecuta sin cambios.

    El ejecutable no se copia; la carpeta que lo contiene se monta en el sandbox
    como solo lectura. El resultado del arranque se escribe en
    %TEMP%\pidf-sandbox\resultado.txt, junto a una captura de pantalla.

    Requiere Windows 10/11 Pro, Enterprise o Education con la caracteristica
    "Windows Sandbox" activada y la virtualizacion habilitada en el firmware.

.PARAMETER Exe
    Ejecutable a probar. Por omision, el del repositorio
    (artifacts\piDF-exe\PiDF.exe).

.PARAMETER Document
    PDF que se abre al arrancar. Se copia al sandbox.

.PARAMETER Timeout
    Segundos que se deja la aplicacion abierta antes de cerrar el sandbox.

.PARAMETER KeepOpen
    No cierra el sandbox al terminar: el script del logon termina y la ventana
    queda disponible para usar PiDF a mano.

.PARAMETER Prepare
    Genera el .wsb y el script del logon, y termina sin abrir el sandbox.
#>
[CmdletBinding()]
param(
    [string] $Exe,
    [string] $Document,
    [int] $Timeout = 60,
    [switch] $KeepOpen,
    [switch] $Prepare
)

$ErrorActionPreference = 'Stop'

$scriptRoot = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$root = [System.IO.Path]::GetFullPath((Join-Path $scriptRoot '..'))

$sandboxExe = Join-Path $env:WINDIR 'System32\WindowsSandbox.exe'
if (-not (Test-Path $sandboxExe)) {
    throw 'Windows Sandbox no esta instalado. Activalo en Panel de control > Programas > Caracteristicas de Windows > Windows Sandbox.'
}

if ([string]::IsNullOrWhiteSpace($Exe)) {
    $Exe = Join-Path $root 'artifacts\piDF-exe\PiDF.exe'
}

if (-not (Test-Path $Exe)) {
    throw "No existe el ejecutable: $Exe"
}

$Exe = [System.IO.Path]::GetFullPath($Exe)
$exeName = Split-Path $Exe -Leaf

$work = Join-Path $env:TEMP 'pidf-sandbox'
$shared = Join-Path $work 'compartido'
if (Test-Path $shared) {
    try {
        Remove-Item $shared -Recurse -Force -ErrorAction Stop
    }
    catch {
        # Un sandbox anterior todavia abierto mantiene la carpeta mapeada.
        $shared = Join-Path $work ('compartido-' + (Get-Date -Format 'HHmmss'))
        Write-Warning "La carpeta anterior sigue en uso (sandbox abierto); se usa $shared"
    }
}

New-Item -ItemType Directory -Path $shared -Force | Out-Null
$result = Join-Path $shared 'resultado.txt'
if (Test-Path $result) {
    Remove-Item $result -Force
}

$documentName = ''
if (-not [string]::IsNullOrWhiteSpace($Document)) {
    $source = [System.IO.Path]::GetFullPath($Document)
    if (-not (Test-Path $source)) {
        throw "No existe el documento: $Document"
    }

    $documentName = Split-Path $source -Leaf
    Copy-Item $source (Join-Path $shared $documentName) -Force
}

# Script que se ejecuta dentro del sandbox. Se rellena una plantilla en lugar de
# concatenar el array: una coma de mas o un "+" dentro de un array literal deja el
# script con errores de compilacion y el logon no escribe nada (fallo mudo).
$documento = ''
if ($documentName -ne '') {
    $documento = "if (Test-Path (Join-Path `$out '$documentName')) { `$argumentos += (Join-Path `$out '$documentName') }"
}

$cierre = 'Stop-Computer -Force'
if ($KeepOpen) {
    $cierre = '"Sandbox abierto: cierralo a mano." | Out-File $log -Append -Encoding utf8'
}

$plantilla = @'
$ErrorActionPreference = "Continue"
$out = "C:\compartido"
$log = Join-Path $out "resultado.txt"
"Sistema: " + (Get-CimInstance Win32_OperatingSystem).Caption | Out-File $log -Encoding utf8
$sac = (Get-ItemProperty "HKLM:\SYSTEM\CurrentControlSet\Control\CI\Policy" -ErrorAction SilentlyContinue).VerifiedAndReputablePolicyState
"Smart App Control: " + $sac + " (0 = desactivado)" | Out-File $log -Append -Encoding utf8
$exe = "C:\app\__EXE__"
$argumentos = @()
__DOCUMENTO__
try {
    if ($argumentos.Count -gt 0) {
        $proceso = Start-Process -FilePath $exe -ArgumentList $argumentos -PassThru -ErrorAction Stop
    }
    else {
        $proceso = Start-Process -FilePath $exe -PassThru -ErrorAction Stop
    }
}
catch {
    "ARRANQUE FALLIDO: " + $_.Exception.Message | Out-File $log -Append -Encoding utf8
    exit 1
}
Start-Sleep -Seconds __TIMEOUT__
$proceso.Refresh()
if ($proceso.HasExited) {
    "RESULTADO: la aplicacion se cerro sola (codigo " + $proceso.ExitCode + ")" | Out-File $log -Append -Encoding utf8
}
else {
    "RESULTADO: OK, la aplicacion sigue abierta con " + [math]::Round($proceso.WorkingSet64 / 1MB) + " MB" | Out-File $log -Append -Encoding utf8
}
try {
    Add-Type -AssemblyName System.Windows.Forms, System.Drawing
    $pantalla = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $imagen = New-Object System.Drawing.Bitmap $pantalla.Width, $pantalla.Height
    $lienzo = [System.Drawing.Graphics]::FromImage($imagen)
    $lienzo.CopyFromScreen($pantalla.Location, [System.Drawing.Point]::Empty, $pantalla.Size)
    $imagen.Save((Join-Path $out "pantalla.png"), [System.Drawing.Imaging.ImageFormat]::Png)
    $imagen.Dispose()
}
catch {
    "Captura fallida: " + $_.Exception.Message | Out-File $log -Append -Encoding utf8
}
__CIERRE__
'@

$contenido = $plantilla.Replace('__EXE__', $exeName).Replace('__DOCUMENTO__', $documento).Replace('__TIMEOUT__', $Timeout).Replace('__CIERRE__', $cierre)

$scriptPath = Join-Path $shared 'run.ps1'
[System.IO.File]::WriteAllText($scriptPath, $contenido, (New-Object System.Text.UTF8Encoding($false)))

$errores = $null
[System.Management.Automation.Language.Parser]::ParseFile($scriptPath, [ref] $null, [ref] $errores) | Out-Null
if ($errores -and $errores.Count -gt 0) {
    throw "El script del sandbox no compila: $($errores[0].Message)"
}

$wsbPath = Join-Path $work 'pidf.wsb'
$hostFolder = Split-Path $Exe -Parent
$wsb = @"
<Configuration>
  <MappedFolders>
    <MappedFolder>
      <HostFolder>$hostFolder</HostFolder>
      <SandboxFolder>C:\app</SandboxFolder>
      <ReadOnly>true</ReadOnly>
    </MappedFolder>
    <MappedFolder>
      <HostFolder>$shared</HostFolder>
      <SandboxFolder>C:\compartido</SandboxFolder>
      <ReadOnly>false</ReadOnly>
    </MappedFolder>
  </MappedFolders>
  <LogonCommand>
    <Command>powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\compartido\run.ps1</Command>
  </LogonCommand>
</Configuration>
"@
[System.IO.File]::WriteAllText($wsbPath, $wsb, (New-Object System.Text.UTF8Encoding($false)))

Write-Host "Ejecutable: $Exe"
Write-Host "Sandbox:    $wsbPath"

if ($Prepare) {
    Write-Host "Logon:      $scriptPath"
    return
}

Write-Host "Esperando el resultado en $result ..."

Start-Process -FilePath $sandboxExe -ArgumentList $wsbPath

$limite = (Get-Date).AddSeconds($Timeout + 150)
while ((Get-Date) -lt $limite) {
    if (Test-Path $result) {
        Start-Sleep -Milliseconds 800
        Get-Content $result | ForEach-Object { Write-Host $_ }
        $captura = Join-Path $shared 'pantalla.png'
        if (Test-Path $captura) {
            Write-Host "Captura:    $captura"
        }

        return
    }

    Start-Sleep -Seconds 2
}

throw "El sandbox no respondio en el tiempo esperado. Revisa $shared"
