<#
.SYNOPSIS
    Genera el icono de πDF (assets/pidf.ico) a partir de una sola definición vectorial.

.DESCRIPTION
    Dibuja un cuadrado redondeado azul con la letra π en blanco y guarda un .ico
    que contiene un PNG de 256x256. No requiere herramientas externas.
#>
[CmdletBinding()]
param(
    [string] $Output = ''
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

if ([string]::IsNullOrWhiteSpace($Output)) {
    $scriptRoot = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
    $Output = Join-Path $scriptRoot '..\windows\PiDF.App\Assets\pidf.ico'
}

$Output = [System.IO.Path]::GetFullPath($Output)
$size = 256
$bitmap = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
$graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$graphics.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
$graphics.Clear([System.Drawing.Color]::Transparent)

# Cuadrado redondeado con el azul de la marca.
$rect = New-Object System.Drawing.Rectangle 8, 8, ($size - 16), ($size - 16)
$path = New-Object System.Drawing.Drawing2D.GraphicsPath
$radius = 56
$path.AddArc($rect.X, $rect.Y, $radius, $radius, 180, 90)
$path.AddArc(($rect.Right - $radius), $rect.Y, $radius, $radius, 270, 90)
$path.AddArc(($rect.Right - $radius), ($rect.Bottom - $radius), $radius, $radius, 0, 90)
$path.AddArc($rect.X, ($rect.Bottom - $radius), $radius, $radius, 90, 90)
$path.CloseFigure()

$brush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 47, 107, 255))
$graphics.FillPath($brush, $path)

# Letra pi centrada. Se usa el punto de código para que el script funcione igual
# con cualquier codificación de archivo (Windows PowerShell 5.1 lee ANSI sin BOM).
$pi = [string][char]0x03C0
$font = New-Object System.Drawing.Font 'Segoe UI', 150, ([System.Drawing.FontStyle]::Bold), ([System.Drawing.GraphicsUnit]::Pixel)
$format = New-Object System.Drawing.StringFormat
$format.Alignment = [System.Drawing.StringAlignment]::Center
$format.LineAlignment = [System.Drawing.StringAlignment]::Center
$white = [System.Drawing.Brushes]::White
$graphics.DrawString($pi, $font, $white, (New-Object System.Drawing.RectangleF 0, -6, $size, $size), $format)

$graphics.Dispose()

$pngStream = New-Object System.IO.MemoryStream
$bitmap.Save($pngStream, [System.Drawing.Imaging.ImageFormat]::Png)
$bitmap.Dispose()
$png = $pngStream.ToArray()
$pngStream.Dispose()

# Contenedor ICO con un único PNG de 256x256.
$directory = New-Object System.IO.MemoryStream
$writer = New-Object System.IO.BinaryWriter $directory
$writer.Write([uint16]0)      # reservado
$writer.Write([uint16]1)      # tipo: icono
$writer.Write([uint16]1)      # número de imágenes
$writer.Write([byte]0)        # ancho 256
$writer.Write([byte]0)        # alto 256
$writer.Write([byte]0)        # colores de paleta
$writer.Write([byte]0)        # reservado
$writer.Write([uint16]1)      # planos
$writer.Write([uint16]32)     # bits por píxel
$writer.Write([uint32]$png.Length)
$writer.Write([uint32]22)     # desplazamiento de los datos
$writer.Write($png)
$writer.Flush()

New-Item -ItemType Directory -Force (Split-Path -Parent $Output) | Out-Null
[System.IO.File]::WriteAllBytes($Output, $directory.ToArray())
$writer.Dispose()
$directory.Dispose()

Write-Host "Icono generado: $Output ($($png.Length) bytes de PNG)" -ForegroundColor Green
