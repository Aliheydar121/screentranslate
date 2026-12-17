# Regenerates the golden OCR fixture corpus (PNG + .expected.txt) from tools/fixtures.json.
# The JSON is read explicitly as UTF-8 so non-ASCII text (Cyrillic, Greek) survives Windows PowerShell 5.1.
param(
    [string]$SpecPath = (Join-Path $PSScriptRoot 'fixtures.json'),
    [string]$OutDir = (Join-Path $PSScriptRoot '..\tests\ScreenTranslate.Tests\Fixtures')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$utf8 = New-Object System.Text.UTF8Encoding($false)
$spec = [System.IO.File]::ReadAllText((Resolve-Path $SpecPath), $utf8) | ConvertFrom-Json
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

foreach ($fixture in $spec) {
    $bmp = New-Object System.Drawing.Bitmap($fixture.width, $fixture.height, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bmp)
    $graphics.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $graphics.Clear([System.Drawing.ColorTranslator]::FromHtml($fixture.back))

    $font = New-Object System.Drawing.Font('Segoe UI', [single]$fixture.fontPx, [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
    $brush = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml($fixture.fore))

    $y = [single]$fixture.marginY
    foreach ($line in $fixture.lines) {
        $graphics.DrawString($line, $font, $brush, [single]$fixture.marginX, [single]$y)
        $y += [single]$fixture.fontPx + [single]$fixture.lineGap
    }

    $pngPath = Join-Path $OutDir ($fixture.name + '.png')
    $txtPath = Join-Path $OutDir ($fixture.name + '.expected.txt')
    $bmp.Save($pngPath, [System.Drawing.Imaging.ImageFormat]::Png)
    [System.IO.File]::WriteAllText($txtPath, ($fixture.lines -join "`n"), $utf8)

    $graphics.Dispose()
    $font.Dispose()
    $brush.Dispose()
    $bmp.Dispose()
    Write-Host ("generated {0}.png ({1}x{2})" -f $fixture.name, $fixture.width, $fixture.height)
}
