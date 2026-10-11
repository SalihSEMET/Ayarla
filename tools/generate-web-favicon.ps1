# Render the existing code-native BrandMark, not a new or AI-generated logo.
# Geometry mirrors apps/ayarla-client/src/components/ui/brand-mark.tsx (36 units).
# Only the web favicon is changed; native app/splash icons are out of scope.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$faviconRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$faviconTheme = Get-Content -LiteralPath (Join-Path $faviconRoot 'apps\ayarla-client\src\constants\theme.ts') -Raw
function Read-BrandColor([string]$Name) {
    $colorMatch = [regex]::Match($faviconTheme, "\b${Name}:\s*'(?<color>#[0-9A-Fa-f]{6})'")
    if (-not $colorMatch.Success) { throw "Missing BrandMark color: $Name" }
    return [System.Drawing.ColorTranslator]::FromHtml($colorMatch.Groups['color'].Value)
}
function New-RoundedRect([single]$X, [single]$Y, [single]$Width, [single]$Height, [single]$Radius) {
    $shapePath = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $diameter = 2 * $Radius
    $shapePath.AddArc($X, $Y, $diameter, $diameter, 180, 90)
    $shapePath.AddArc($X + $Width - $diameter, $Y, $diameter, $diameter, 270, 90)
    $shapePath.AddArc($X + $Width - $diameter, $Y + $Height - $diameter, $diameter, $diameter, 0, 90)
    $shapePath.AddArc($X, $Y + $Height - $diameter, $diameter, $diameter, 90, 90)
    $shapePath.CloseFigure()
    return $shapePath
}
$faviconOutput = Join-Path $faviconRoot 'apps\ayarla-client\assets\images\favicon.png'
$faviconCanvas = [System.Drawing.Bitmap]::new(384, 384)
$faviconGraphics = [System.Drawing.Graphics]::FromImage($faviconCanvas)
$faviconForest = [System.Drawing.SolidBrush]::new((Read-BrandColor 'forest700'))
$faviconAmber = [System.Drawing.SolidBrush]::new((Read-BrandColor 'amber500'))
$faviconWhite = [System.Drawing.SolidBrush]::new((Read-BrandColor 'white'))
$faviconBackground = New-RoundedRect 0 0 36 36 10
$faviconBar = New-RoundedRect -9.5 -2 19 4 2
$faviconResult = [System.Drawing.Bitmap]::new(48, 48)
$faviconResultGraphics = [System.Drawing.Graphics]::FromImage($faviconResult)
try {
    $faviconGraphics.Clear([System.Drawing.Color]::Transparent)
    $faviconGraphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $faviconGraphics.ScaleTransform((384.0 / 36), (384.0 / 36))
    $faviconGraphics.FillPath($faviconForest, $faviconBackground)
    $faviconGraphics.FillEllipse($faviconAmber, 23, 7, 6, 6)
    $faviconGraphics.TranslateTransform(18, 18)
    $faviconGraphics.RotateTransform(-38)
    $faviconGraphics.FillPath($faviconWhite, $faviconBar)
    $faviconResultGraphics.Clear([System.Drawing.Color]::Transparent)
    $faviconResultGraphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $faviconResultGraphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $faviconResultGraphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $faviconResultGraphics.DrawImage($faviconCanvas, 0, 0, 48, 48)
    $faviconResult.Save($faviconOutput, [System.Drawing.Imaging.ImageFormat]::Png)
    Write-Output 'Rendered the Ayarla BrandMark as a transparent 48x48 web favicon.'
} finally {
    $faviconResultGraphics.Dispose(); $faviconResult.Dispose()
    $faviconBar.Dispose(); $faviconBackground.Dispose()
    $faviconWhite.Dispose(); $faviconAmber.Dispose(); $faviconForest.Dispose()
    $faviconGraphics.Dispose(); $faviconCanvas.Dispose()
}

# A public ICO keeps development and static export on the same explicit asset.
# Expo skips its extra automatic icon link when public/favicon.ico exists.
$faviconClient = Join-Path $faviconRoot 'apps\ayarla-client'
$faviconNode = Get-Command node -ErrorAction Stop
$faviconConversion = @'
const fs = require('node:fs');
const path = require('node:path');
const { createRequire } = require('node:module');
const clientRoot = process.argv[1];
process.chdir(clientRoot);
const clientRequire = createRequire(path.join(clientRoot, 'package.json'));
const expoRequire = createRequire(clientRequire.resolve('expo/package.json'));
const cliRoot = path.dirname(expoRequire.resolve('@expo/cli/package.json'));
const { getFaviconFromExpoConfigAsync } = require(path.join(cliRoot, 'build/src/export/favicon.js'));
getFaviconFromExpoConfigAsync(clientRoot, { force: true }).then((icon) => {
  if (!icon) throw new Error('Expo did not generate the configured Ayarla favicon.');
  const publicRoot = path.join(clientRoot, 'public');
  fs.mkdirSync(publicRoot, { recursive: true });
  fs.writeFileSync(path.join(publicRoot, 'favicon.ico'), icon.source);
  console.log('Generated public/favicon.ico with Expo (16/32/48 pixels).');
}).catch((error) => { console.error(error.message); process.exitCode = 1; });
'@
& $faviconNode.Source -e $faviconConversion $faviconClient
if ($LASTEXITCODE -ne 0) { throw 'Expo favicon conversion failed.' }
