[CmdletBinding()]
param(
    [string]$OutputPath = (Join-Path (Split-Path $PSScriptRoot -Parent) 'Assets\autclis.ico')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$directory = Split-Path $OutputPath -Parent
New-Item -ItemType Directory -Force -Path $directory | Out-Null

$bitmap = [System.Drawing.Bitmap]::new(256, 256)
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
try {
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.Clear([System.Drawing.ColorTranslator]::FromHtml('#F7F1E8'))

    $accent = [System.Drawing.ColorTranslator]::FromHtml('#C9694B')
    $clay = [System.Drawing.ColorTranslator]::FromHtml('#E4A17E')
    $halo = [System.Drawing.ColorTranslator]::FromHtml('#F4DDD2')
    $ink = [System.Drawing.ColorTranslator]::FromHtml('#2C2B29')
    # A bold cursor and action point, designed to stay recognizable at 16px.
    $graphics.FillEllipse([System.Drawing.SolidBrush]::new($halo), 29, 29, 198, 198)
    $graphics.DrawEllipse([System.Drawing.Pen]::new($accent, 6), 31, 31, 194, 194)
    $cursor = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $cursor.AddPolygon([System.Drawing.Point[]]@([System.Drawing.Point]::new(71,49), [System.Drawing.Point]::new(71,195), [System.Drawing.Point]::new(108,158), [System.Drawing.Point]::new(137,211), [System.Drawing.Point]::new(170,193), [System.Drawing.Point]::new(139,139), [System.Drawing.Point]::new(192,135)))
    $graphics.FillPath([System.Drawing.SolidBrush]::new($accent), $cursor)
    $graphics.DrawPath([System.Drawing.Pen]::new($ink, 9), $cursor)
    $graphics.FillEllipse([System.Drawing.SolidBrush]::new($clay), 168, 58, 37, 37)
    $graphics.DrawEllipse([System.Drawing.Pen]::new($ink, 6), 168, 58, 37, 37)
    $graphics.FillEllipse([System.Drawing.SolidBrush]::new($accent), 178, 68, 17, 17)
}
finally {
    $graphics.Dispose()
}

try {
    $icon = [System.Drawing.Icon]::FromHandle($bitmap.GetHicon())
    $stream = [System.IO.File]::Open($OutputPath, [System.IO.FileMode]::Create)
    try { $icon.Save($stream) } finally { $stream.Dispose(); $icon.Dispose() }
}
finally {
    $bitmap.Dispose()
}

Write-Output "Icono creado: $OutputPath"
