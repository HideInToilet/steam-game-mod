param()
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$repoRoot = Split-Path $PSScriptRoot -Parent
$artRoot = Join-Path $repoRoot 'art/SmartSortStorage'
$modRoot = Join-Path $repoRoot 'SmartSortStorage'

function Export-InventorySprite([string]$Source, [string]$Destination) {
    $sourceBitmap = [System.Drawing.Bitmap]::new($Source)
    try {
        $left = $sourceBitmap.Width; $top = $sourceBitmap.Height; $right = -1; $bottom = -1
        for ($y = 0; $y -lt $sourceBitmap.Height; $y++) {
            for ($x = 0; $x -lt $sourceBitmap.Width; $x++) {
                if ($sourceBitmap.GetPixel($x, $y).A -ge 128) {
                    $left = [Math]::Min($left, $x); $top = [Math]::Min($top, $y)
                    $right = [Math]::Max($right, $x); $bottom = [Math]::Max($bottom, $y)
                }
            }
        }
        if ($right -lt $left) { throw 'The source sprite is empty.' }
        $sprite = [System.Drawing.Bitmap]::new(32, 28)
        try {
            # Sample at pixel centers with nearest-neighbor; retain the generated alpha.
            for ($y = 0; $y -lt 28; $y++) {
                for ($x = 0; $x -lt 32; $x++) {
                    $sx = $left + [int][Math]::Floor(($x + 0.5) * ($right - $left + 1) / 32)
                    $sy = $top + [int][Math]::Floor(($y + 0.5) * ($bottom - $top + 1) / 28)
                    $sprite.SetPixel($x, $y, $sourceBitmap.GetPixel($sx, $sy))
                }
            }
            $sprite.Save($Destination, [System.Drawing.Imaging.ImageFormat]::Png)
        }
        finally { $sprite.Dispose() }
    }
    finally { $sourceBitmap.Dispose() }
}

Export-InventorySprite (Join-Path $artRoot 'SortingChest-source.png') (Join-Path $modRoot 'Content/SortingChestItem.png')
Export-InventorySprite (Join-Path $artRoot 'TransferChest-source.png') (Join-Path $modRoot 'Content/TransferChestItem.png')

$chest = [System.Drawing.Bitmap]::new((Join-Path $modRoot 'Content/SortingChestItem.png'))
$atlas = [System.Drawing.Bitmap]::new(36, 38)
$icon = [System.Drawing.Bitmap]::new(80, 80)
try {
    # Style2x2 uses 16-pixel columns, rows of 16/18 pixels, and two-pixel frame padding.
    # Position the 28-pixel chest at the bottom of its 32x34 tile footprint.
    for ($y = 0; $y -lt 28; $y++) {
        for ($x = 0; $x -lt 32; $x++) {
            $tileY = $y + 6
            $atlasX = $x + $(if ($x -ge 16) { 2 } else { 0 })
            $atlasY = $tileY + $(if ($tileY -ge 16) { 2 } else { 0 })
            $atlas.SetPixel($atlasX, $atlasY, $chest.GetPixel($x, $y))
            for ($dy = 0; $dy -lt 2; $dy++) {
                for ($dx = 0; $dx -lt 2; $dx++) {
                    $icon.SetPixel(8 + $x * 2 + $dx, 12 + $y * 2 + $dy, $chest.GetPixel($x, $y))
                }
            }
        }
    }
    $atlas.Save((Join-Path $modRoot 'Content/SortingChestTile.png'), [System.Drawing.Imaging.ImageFormat]::Png)
    $icon.Save((Join-Path $modRoot 'icon.png'), [System.Drawing.Imaging.ImageFormat]::Png)
}
finally { $chest.Dispose(); $atlas.Dispose(); $icon.Dispose() }
