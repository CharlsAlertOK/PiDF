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

# Tamaños que usa Windows: barra de tareas (16/24/32), explorador (48/64),
# vista grande y ficha de propiedades (128/256).
$sizes = @(16, 24, 32, 48, 64, 128, 256)

function New-PiBitmap([int] $size) {
    $bitmap = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $graphics.Clear([System.Drawing.Color]::Transparent)

    # Cuadrado redondeado con el azul de la marca.
    $margin = [math]::Max(1, [int]($size * 0.03))
    $rect = New-Object System.Drawing.Rectangle $margin, $margin, ($size - ($margin * 2)), ($size - ($margin * 2))
    $radius = [math]::Max(2, [int]($size * 0.22))
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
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
    $fontSize = [math]::Max(8, $size * 0.586)
    $font = New-Object System.Drawing.Font 'Segoe UI', $fontSize, ([System.Drawing.FontStyle]::Bold), ([System.Drawing.GraphicsUnit]::Pixel)
    $format = New-Object System.Drawing.StringFormat
    $format.Alignment = [System.Drawing.StringAlignment]::Center
    $format.LineAlignment = [System.Drawing.StringAlignment]::Center
    $offsetY = -($size * 0.023)
    $graphics.DrawString($pi, $font, [System.Drawing.Brushes]::White, (New-Object System.Drawing.RectangleF 0, $offsetY, $size, $size), $format)

    $graphics.Dispose()

    return $bitmap
}

# Cada tamaño se dibuja por separado (no se reescala el de 256) para que los
# píxeles de la barra de tareas queden nítidos.
$images = @()
foreach ($size in $sizes) {
    $bitmap = New-PiBitmap $size
    $stream = New-Object System.IO.MemoryStream
    $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
    $images += [pscustomobject]@{ Size = $size; Png = $stream.ToArray() }
    $stream.Dispose()
}

# Contenedor ICO: cabecera, una entrada de directorio por imagen y los datos.
$directory = New-Object System.IO.MemoryStream
$writer = New-Object System.IO.BinaryWriter $directory
$writer.Write([uint16]0)              # reservado
$writer.Write([uint16]1)              # tipo: icono
$writer.Write([uint16]$images.Count)  # número de imágenes

$offset = 6 + (16 * $images.Count)
foreach ($image in $images) {
    $dimension = if ($image.Size -ge 256) { 0 } else { $image.Size }
    $writer.Write([byte]$dimension)   # ancho (0 significa 256)
    $writer.Write([byte]$dimension)   # alto
    $writer.Write([byte]0)            # colores de paleta
    $writer.Write([byte]0)            # reservado
    $writer.Write([uint16]1)          # planos
    $writer.Write([uint16]32)         # bits por píxel
    $writer.Write([uint32]$image.Png.Length)
    $writer.Write([uint32]$offset)
    $offset += $image.Png.Length
}

foreach ($image in $images) {
    $writer.Write($image.Png)
}

$writer.Flush()
New-Item -ItemType Directory -Force (Split-Path -Parent $Output) | Out-Null
[System.IO.File]::WriteAllBytes($Output, $directory.ToArray())
$writer.Dispose()
$directory.Dispose()

Write-Host "Icono generado: $Output ($($images.Count) tamaños)" -ForegroundColor Green
