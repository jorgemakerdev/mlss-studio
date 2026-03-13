param(
    [string]$StylePath,
    [string]$OutputPath,
    [string]$BaseColor,
    [string]$BorderColor
)

$ErrorActionPreference = 'Stop'

$root = Resolve-Path (Join-Path $PSScriptRoot '..')
if ([string]::IsNullOrWhiteSpace($StylePath)) {
    $StylePath = Join-Path $root 'src\MlssStudio.App\Styles\StudioTheme.axaml'
}
if ([string]::IsNullOrWhiteSpace($OutputPath)) {
    if (-not [string]::IsNullOrWhiteSpace($BaseColor) -or -not [string]::IsNullOrWhiteSpace($BorderColor)) {
        $OutputPath = Join-Path $root 'dist\palette-v4-anchors-labeled.png'
    }
    else {
        $OutputPath = Join-Path $root 'dist\palette-v3-labeled.png'
    }
}

$distDir = Split-Path -Parent $OutputPath
if (-not (Test-Path $distDir)) {
    New-Item -ItemType Directory -Force -Path $distDir | Out-Null
}

Add-Type -AssemblyName System.Drawing

function Normalize-Hex([string]$hex) {
    if ([string]::IsNullOrWhiteSpace($hex)) {
        throw 'Color hex cannot be empty.'
    }

    $value = $hex.Trim().ToUpperInvariant()
    if (-not $value.StartsWith('#')) {
        $value = "#$value"
    }

    if ($value -notmatch '^#([0-9A-F]{6}|[0-9A-F]{8})$') {
        throw "Invalid color hex: $hex"
    }

    if ($value.Length -eq 9) {
        $value = "#$($value.Substring(3))"
    }

    return $value
}

function Blend-Hex([string]$fromHex, [string]$toHex, [double]$amount) {
    $from = [System.Drawing.ColorTranslator]::FromHtml((Normalize-Hex $fromHex))
    $to = [System.Drawing.ColorTranslator]::FromHtml((Normalize-Hex $toHex))

    $r = [int][Math]::Round($from.R + (($to.R - $from.R) * $amount))
    $g = [int][Math]::Round($from.G + (($to.G - $from.G) * $amount))
    $b = [int][Math]::Round($from.B + (($to.B - $from.B) * $amount))

    return ('#{0:X2}{1:X2}{2:X2}' -f $r, $g, $b)
}

$groups = [ordered]@{
    'Base' = @('BgCanvas', 'BgSurface1', 'BgSurface2', 'BgSurface3', 'MapWorkspace')
    'Borders' = @('BorderSubtle', 'BorderStrong')
    'Text' = @('TextPrimary', 'TextSecondary', 'TextMuted')
    'Accent' = @('Accent', 'AccentHover', 'AccentPressed')
    'Semantic' = @('Warning', 'Success')
}

$required = @()
foreach ($entry in $groups.GetEnumerator()) {
    $required += $entry.Value
}

$palette = @{}

if (-not [string]::IsNullOrWhiteSpace($BaseColor) -or -not [string]::IsNullOrWhiteSpace($BorderColor)) {
    $base = Normalize-Hex ($(if ([string]::IsNullOrWhiteSpace($BaseColor)) { '#1C1C1C' } else { $BaseColor }))
    $border = Normalize-Hex ($(if ([string]::IsNullOrWhiteSpace($BorderColor)) { '#363337' } else { $BorderColor }))

    $palette['BgCanvas'] = $base
    $palette['BgSurface1'] = Blend-Hex $base '#FFFFFF' 0.06
    $palette['BgSurface2'] = Blend-Hex $base '#FFFFFF' 0.11
    $palette['BgSurface3'] = Blend-Hex $base '#FFFFFF' 0.17
    $palette['MapWorkspace'] = Blend-Hex $base '#000000' 0.25

    $palette['BorderSubtle'] = $border
    $palette['BorderStrong'] = Blend-Hex $border '#FFFFFF' 0.22

    $palette['TextPrimary'] = '#F2F3F5'
    $palette['TextSecondary'] = '#C3C7CD'
    $palette['TextMuted'] = '#9399A3'

    $palette['Accent'] = '#28C7D7'
    $palette['AccentHover'] = '#46D3E0'
    $palette['AccentPressed'] = '#1FAAB8'

    $palette['Warning'] = '#FFB454'
    $palette['Success'] = '#3CCB8C'

    $palette['BaseAnchor'] = $base
    $palette['BorderAnchor'] = $border
}
else {
    if (-not (Test-Path $StylePath)) {
        throw "Style file not found: $StylePath"
    }

    $styleText = Get-Content $StylePath -Raw
    $colorRegex = '<Color\s+x:Key="([^"]+)">(#?[0-9A-Fa-f]{6,8})</Color>'
    $matches = [regex]::Matches($styleText, $colorRegex)

    foreach ($m in $matches) {
        $name = $m.Groups[1].Value
        $hex = Normalize-Hex $m.Groups[2].Value
        $palette[$name] = $hex
    }

    $missing = @($required | Where-Object { -not $palette.ContainsKey($_) })
    if ($missing.Count -gt 0) {
        throw "Missing expected color token(s): $($missing -join ', ')"
    }
}

$cols = 4
$swatchWidth = 160
$swatchHeight = 120
$swatchColorHeight = 72
$swatchGapX = 16
$swatchGapY = 16
$sectionHeaderHeight = 36
$sectionTopPad = 10
$sectionBottomPad = 22
$sectionGap = 24
$margin = 24

$canvasWidth = ($margin * 2) + ($cols * $swatchWidth) + (($cols - 1) * $swatchGapX)
$canvasHeight = $margin

foreach ($group in $groups.GetEnumerator()) {
    $count = $group.Value.Count
    $rows = [Math]::Ceiling($count / [double]$cols)
    $sectionContentHeight = ($rows * $swatchHeight) + (($rows - 1) * $swatchGapY)
    $canvasHeight += $sectionHeaderHeight + $sectionTopPad + $sectionContentHeight + $sectionBottomPad + $sectionGap
}

if ($palette.ContainsKey('BaseAnchor') -and $palette.ContainsKey('BorderAnchor')) {
    $canvasHeight += 72
}

$canvasHeight += $margin - $sectionGap

$bitmap = New-Object System.Drawing.Bitmap($canvasWidth, $canvasHeight)
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
$graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$graphics.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::ClearTypeGridFit

$bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml('#121416'))
$panelBrush = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml('#1B1E23'))
$sectionBrush = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml('#20242A'))
$textBrush = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml('#F2F3F5'))
$mutedBrush = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml('#B8BEC8'))
$borderPen = New-Object System.Drawing.Pen([System.Drawing.ColorTranslator]::FromHtml('#3A3D41'), 1)
$dividerPen = New-Object System.Drawing.Pen([System.Drawing.ColorTranslator]::FromHtml('#2F3338'), 1)
$headerFont = New-Object System.Drawing.Font('Segoe UI', 18, [System.Drawing.FontStyle]::Bold)
$anchorFont = New-Object System.Drawing.Font('Consolas', 11, [System.Drawing.FontStyle]::Bold)
$labelFont = New-Object System.Drawing.Font('Consolas', 11, [System.Drawing.FontStyle]::Bold)
$hexFont = New-Object System.Drawing.Font('Consolas', 10, [System.Drawing.FontStyle]::Regular)

$graphics.FillRectangle($bgBrush, 0, 0, $canvasWidth, $canvasHeight)
$graphics.FillRectangle($panelBrush, $margin - 8, $margin - 8, $canvasWidth - (2 * ($margin - 8)), $canvasHeight - (2 * ($margin - 8)))

$y = $margin
if ($palette.ContainsKey('BaseAnchor') -and $palette.ContainsKey('BorderAnchor')) {
    $anchorText = "Anchors  Base=$($palette['BaseAnchor'])   Border=$($palette['BorderAnchor'])"
    $graphics.DrawString($anchorText, $anchorFont, $textBrush, [float]$margin, [float]$y)
    $y += 34
    $graphics.DrawLine($dividerPen, $margin, $y, $canvasWidth - $margin, $y)
    $y += 18
}

foreach ($group in $groups.GetEnumerator()) {
    $groupName = $group.Key
    $tokens = $group.Value
    $graphics.DrawString($groupName, $headerFont, $textBrush, [float]$margin, [float]$y)
    $y += $sectionHeaderHeight

    $rows = [Math]::Ceiling($tokens.Count / [double]$cols)
    for ($i = 0; $i -lt $tokens.Count; $i++) {
        $col = $i % $cols
        $row = [Math]::Floor($i / $cols)
        $x = $margin + ($col * ($swatchWidth + $swatchGapX))
        $sy = $y + $sectionTopPad + ($row * ($swatchHeight + $swatchGapY))

        $token = $tokens[$i]
        $hex = $palette[$token]

        $graphics.FillRectangle($sectionBrush, $x, $sy, $swatchWidth, $swatchHeight)
        $graphics.DrawRectangle($borderPen, $x, $sy, $swatchWidth - 1, $swatchHeight - 1)

        $fillBrush = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml($hex))
        $graphics.FillRectangle($fillBrush, $x + 1, $sy + 1, $swatchWidth - 2, $swatchColorHeight)
        $fillBrush.Dispose()

        $graphics.DrawLine($dividerPen, $x + 1, $sy + $swatchColorHeight, $x + $swatchWidth - 2, $sy + $swatchColorHeight)
        $graphics.DrawString($token, $labelFont, $textBrush, [float]($x + 8), [float]($sy + $swatchColorHeight + 8))
        $graphics.DrawString($hex, $hexFont, $mutedBrush, [float]($x + 8), [float]($sy + $swatchColorHeight + 30))
    }

    $sectionContentHeight = ($rows * $swatchHeight) + (($rows - 1) * $swatchGapY)
    $y += $sectionTopPad + $sectionContentHeight + $sectionBottomPad + $sectionGap
}

$bitmap.Save($OutputPath, [System.Drawing.Imaging.ImageFormat]::Png)

$graphics.Dispose()
$bitmap.Dispose()
$headerFont.Dispose()
$anchorFont.Dispose()
$labelFont.Dispose()
$hexFont.Dispose()
$bgBrush.Dispose()
$panelBrush.Dispose()
$sectionBrush.Dispose()
$textBrush.Dispose()
$mutedBrush.Dispose()
$borderPen.Dispose()
$dividerPen.Dispose()

Write-Host "Palette exported to: $OutputPath"
Write-Host "Verified tokens: $($required.Count)"
foreach ($entry in $groups.GetEnumerator()) {
    foreach ($name in $entry.Value) {
        Write-Host ("{0}={1}" -f $name, $palette[$name])
    }
}
