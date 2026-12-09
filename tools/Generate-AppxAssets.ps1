<#
.SYNOPSIS
    从品牌主图派生 MSIX 包内图标、多尺寸 favicon 和商店 listing 图标。

.DESCRIPTION
    仅补齐缺失的派生尺寸，需求方提供的原始尺寸不会被覆盖。
    若存在 favicon_v2.ico 则直接作为 exe 图标使用，否则从主图生成多尺寸 ICO。
    依赖 .NET 的 System.Drawing，需要在 Windows 上运行。

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\Generate-AppxAssets.ps1
#>
[CmdletBinding()]
param(
    [string]$Root = "",
    [string]$MasterPath = "EyeGuard\assets\branding\EyeNurse.png",
    [string]$BrandingDir = "EyeGuard\assets\branding",
    [string]$ImagesDir = "EyeGuard.Package\Images",
    [string]$StoreDir = "docs\store"
)

$ErrorActionPreference = "Stop"

if ([string]::IsNullOrWhiteSpace($Root)) {
    $Root = Split-Path -Parent $PSScriptRoot
}
Add-Type -AssemblyName System.Drawing

function Resize-Image {
    param(
        [Parameter(Mandatory)] [System.Drawing.Image]$Image,
        [Parameter(Mandatory)] [int]$Width,
        [Parameter(Mandatory)] [int]$Height
    )

    $bitmap = [System.Drawing.Bitmap]::new($Width, $Height, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
        $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
        $graphics.Clear([System.Drawing.Color]::Transparent)
        $graphics.DrawImage($Image, [System.Drawing.Rectangle]::new(0, 0, $Width, $Height))
    }
    finally {
        $graphics.Dispose()
    }

    return $bitmap
}

function Save-Png {
    param(
        [Parameter(Mandatory)] [System.Drawing.Image]$Image,
        [Parameter(Mandatory)] [string]$Path
    )

    $Image.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
}

function New-MultiSizeIcon {
    param(
        [Parameter(Mandatory)] [System.Drawing.Image]$Image,
        [Parameter(Mandatory)] [int[]]$Sizes,
        [Parameter(Mandatory)] [string]$Path
    )

    $frames = [System.Collections.Generic.List[byte[]]]::new()
    foreach ($size in $Sizes) {
        $bitmap = Resize-Image -Image $Image -Width $size -Height $size
        $stream = [System.IO.MemoryStream]::new()
        try {
            $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
            $frames.Add($stream.ToArray())
        }
        finally {
            $stream.Dispose()
            $bitmap.Dispose()
        }
    }

    $file = [System.IO.File]::Open($Path, [System.IO.FileMode]::Create)
    $writer = [System.IO.BinaryWriter]::new($file)
    try {
        $writer.Write([UInt16]0)          # reserved
        $writer.Write([UInt16]1)          # type: icon
        $writer.Write([UInt16]$Sizes.Count)

        $offset = 6 + (16 * $Sizes.Count)
        for ($i = 0; $i -lt $Sizes.Count; $i++) {
            $size = $Sizes[$i]
            $dimension = if ($size -ge 256) { 0 } else { $size }
            $writer.Write([byte]$dimension)
            $writer.Write([byte]$dimension)
            $writer.Write([byte]0)        # color count
            $writer.Write([byte]0)        # reserved
            $writer.Write([UInt16]1)      # color planes
            $writer.Write([UInt16]32)     # bits per pixel
            $writer.Write([UInt32]$frames[$i].Length)
            $writer.Write([UInt32]$offset)
            $offset += $frames[$i].Length
        }

        foreach ($frame in $frames) {
            $writer.Write([byte[]]$frame)
        }
    }
    finally {
        $writer.Dispose()
        $file.Dispose()
    }
}

$masterFile = Join-Path $Root $MasterPath
if (-not (Test-Path $masterFile)) {
    throw "找不到品牌主图：$masterFile"
}

$brandingPath = Join-Path $Root $BrandingDir
$imagesPath = Join-Path $Root $ImagesDir
$storePath = Join-Path $Root $StoreDir
New-Item -ItemType Directory -Force -Path $brandingPath, $imagesPath, $storePath | Out-Null

# 需求方提供的包内图标：若 Images 目录缺失则从品牌目录同步
$providedIcons = @(
    "StoreLogo.png",
    "Square44x44Logo.png",
    "Square150x150Logo.png",
    "Square310x310Logo.png",
    "Square71x71Logo.png",
    "Wide310x150Logo.png",
    "SplashScreen.png",
    "Square44x44Logo.targetsize-16.png",
    "Square44x44Logo.targetsize-24.png",
    "Square44x44Logo.targetsize-32.png",
    "Square44x44Logo.targetsize-48.png",
    "Square44x44Logo.targetsize-256.png"
)

foreach ($name in $providedIcons) {
    $source = Join-Path $brandingPath $name
    $destination = Join-Path $imagesPath $name
    if ((Test-Path $source) -and -not (Test-Path $destination)) {
        Copy-Item $source $destination
    }
}

$master = [System.Drawing.Image]::FromFile($masterFile)
try {
    # 高分屏缩放变体（Windows 会按 DPI 自动选择）
    $scaled = @(
        @{ Name = "Square150x150Logo.scale-125.png"; Width = 188;  Height = 188 },
        @{ Name = "Square150x150Logo.scale-150.png"; Width = 225;  Height = 225 },
        @{ Name = "Square150x150Logo.scale-200.png"; Width = 300;  Height = 300 },
        @{ Name = "Square150x150Logo.scale-400.png"; Width = 600;  Height = 600 },
        @{ Name = "Wide310x150Logo.scale-200.png";   Width = 620;  Height = 300 },
        @{ Name = "SplashScreen.scale-200.png";      Width = 1240; Height = 600 }
    )

    foreach ($item in $scaled) {
        $target = Join-Path $imagesPath $item.Name
        if (Test-Path $target) { continue }
        $bitmap = Resize-Image -Image $master -Width $item.Width -Height $item.Height
        try {
            Save-Png -Image $bitmap -Path $target
            Write-Host "生成 $($item.Name) ($($item.Width)x$($item.Height))"
        }
        finally {
            $bitmap.Dispose()
        }
    }

    # 多尺寸 favicon：优先使用需求方提供的 favicon_v2.ico，缺失时再从主图生成
    $iconPath = Join-Path $Root "EyeGuard\assets\favicon.ico"
    $providedIcon = Join-Path $brandingPath "favicon_v2.ico"
    if (Test-Path $providedIcon) {
        Copy-Item $providedIcon $iconPath -Force
        Write-Host "使用已提供的 favicon_v2.ico 作为 EyeGuard\assets\favicon.ico"
    }
    else {
        New-MultiSizeIcon -Image $master -Sizes @(16, 24, 32, 48, 64, 128, 256) -Path $iconPath
        Write-Host "生成 EyeGuard\assets\favicon.ico (16/24/32/48/64/128/256)"
    }

    # 商店 listing 图标
    $storeLogo = Resize-Image -Image $master -Width 300 -Height 300
    try {
        $storeLogoPath = Join-Path $storePath "store-logo-300x300.png"
        Save-Png -Image $storeLogo -Path $storeLogoPath
        Write-Host "生成 docs\store\store-logo-300x300.png"
    }
    finally {
        $storeLogo.Dispose()
    }
}
finally {
    $master.Dispose()
}

Write-Host "完成。"
