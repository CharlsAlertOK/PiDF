#
# Busca el ejecutable de .NET y lo deja en $DotNet.
#
# En muchos equipos Windows el SDK está instalado pero dotnet.exe no está en el
# PATH (Windows no lo añade si el SDK se instaló sin marcar la casilla). Los
# scripts de compilación necesitan encontrarlo igual, así que se prueba en orden:
#   1. el PATH
#   2. DOTNET_ROOT
#   3. la instalación de máquina (Program Files)
#   4. la instalación de usuario (necesaria para las cargas de trabajo de MAUI)
#
# Se usa desde los demás scripts con:  . (Join-Path $scriptRoot 'dotnet-path.ps1')

function Resolve-DotNetExecutable {
    param(
        # Las cargas de trabajo de MAUI se instalan sin permisos de administrador en
        # el SDK del usuario, así que para Android hay que preferir ese.
        [switch] $PreferUserLocal
    )

    $userLocal = $null
    if (-not [string]::IsNullOrWhiteSpace($env:LOCALAPPDATA)) {
        $candidate = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'
        if (Test-Path -LiteralPath $candidate -PathType Leaf) {
            $userLocal = $candidate
        }
    }

    if ($PreferUserLocal -and $userLocal) {
        return $userLocal
    }

    $fromPath = Get-Command dotnet -CommandType Application -ErrorAction SilentlyContinue |
        Select-Object -First 1
    if ($fromPath) {
        return $fromPath.Source
    }

    if ($userLocal) {
        return $userLocal
    }

    $candidates = @()

    if (-not [string]::IsNullOrWhiteSpace($env:DOTNET_ROOT)) {
        $candidates += (Join-Path $env:DOTNET_ROOT 'dotnet.exe')
    }

    if (-not [string]::IsNullOrWhiteSpace($env:ProgramFiles)) {
        $candidates += (Join-Path $env:ProgramFiles 'dotnet\dotnet.exe')
    }

    if (-not [string]::IsNullOrWhiteSpace(${env:ProgramFiles(x86)})) {
        $candidates += (Join-Path ${env:ProgramFiles(x86)} 'dotnet\dotnet.exe')
    }

    foreach ($candidate in $candidates) {
        if (Test-Path -LiteralPath $candidate -PathType Leaf) {
            return $candidate
        }
    }

    throw 'No se encontró dotnet.exe. Instala el SDK de .NET (https://dot.net) o añádelo al PATH.'
}

$DotNet = Resolve-DotNetExecutable
