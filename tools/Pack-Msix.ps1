<#
.SYNOPSIS
    把应用发布目录打包成 MSIX（可上传商店，也可自签后侧载）。

.DESCRIPTION
    不走 wapproj：直接用 dotnet publish + MakeAppx，避免 Visual Studio 版本差异。
    身份参数优先取显式传值，其次取环境变量；缺失时保留清单占位身份。

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\Pack-Msix.ps1

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\Pack-Msix.ps1 -IdentityName 12345Publisher.EyeNurse -Publisher "CN=1A2B..." -PublisherDisplayName ochive -Version 1.0.0
#>
[CmdletBinding()]
param(
    [string]$Root = "",
    [string]$Configuration = "Release",
    [string]$OutputDir = "artifacts\msix",
    [string]$IdentityName = $env:STORE_IDENTITY_NAME,
    [string]$Publisher = $env:STORE_PUBLISHER,
    [string]$PublisherDisplayName = $env:STORE_PUBLISHER_DISPLAY_NAME,
    [string]$Version = $env:STORE_VERSION,
    [string]$CertificatePath = $env:MSIX_CERT_PATH,
    [string]$CertificatePassword = $env:MSIX_CERT_PASSWORD
)

$ErrorActionPreference = "Stop"

if ([string]::IsNullOrWhiteSpace($Root)) {
    $Root = Split-Path -Parent $PSScriptRoot
}

$dotnet = $env:DOTNET_EXE
if ([string]::IsNullOrWhiteSpace($dotnet)) {
    $dotnet = "dotnet"
}

$packageDir = Join-Path $Root "EyeGuard.Package"
$layoutDir = Join-Path $Root "artifacts\msix-layout"
$outputDir = Join-Path $Root $OutputDir

if ([string]::IsNullOrWhiteSpace($Version)) {
    [xml]$buildProps = Get-Content -LiteralPath (Join-Path $Root "Directory.Build.props") -Raw
    $Version = $buildProps.Project.PropertyGroup.Version
}

$segments = $Version.Split(".")
if ($segments.Count -eq 3) {
    $Version = "$Version.0"
}
elseif ($segments.Count -ne 4) {
    throw "版本号必须是三段或四段：$Version"
}

Write-Host "清理输出目录..."
Remove-Item $layoutDir -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item $outputDir -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $layoutDir, $outputDir | Out-Null

Write-Host "发布应用到 $layoutDir ..."
& $dotnet publish (Join-Path $Root "EyeGuard\EyeGuard.csproj") `
    -c $Configuration `
    -p:PublishProfile=PortableSelfContained `
    -p:PublishDir="$layoutDir\" `
    -p:CopyDeployFilesToPublish=false
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish 失败。"
}

# 绿色版专用文件不进 MSIX
Remove-Item (Join-Path $layoutDir "createdump.exe") -Force -ErrorAction SilentlyContinue
Get-ChildItem $layoutDir -Filter *.pdb -File | Remove-Item -Force -ErrorAction SilentlyContinue

Copy-Item (Join-Path $packageDir "Images") $layoutDir -Recurse -Force
Copy-Item (Join-Path $packageDir "Package.appxmanifest") (Join-Path $layoutDir "AppxManifest.xml") -Force

Write-Host "写入包身份..."
& (Join-Path $PSScriptRoot "Set-StoreIdentity.ps1") `
    -ManifestPath (Join-Path $layoutDir "AppxManifest.xml") `
    -Name $IdentityName `
    -Publisher $Publisher `
    -PublisherDisplayName $PublisherDisplayName `
    -Version $Version
if ($LASTEXITCODE -ne 0) {
    throw "写入 MSIX 身份失败。"
}

function Find-MakeAppx {
    $kitsRoot = Join-Path ${env:ProgramFiles(x86)} "Windows Kits\10\bin"
    if (Test-Path $kitsRoot) {
        $candidate = Get-ChildItem $kitsRoot -Directory |
            Sort-Object Name -Descending |
            ForEach-Object { Join-Path $_.FullName "x64\MakeAppx.exe" } |
            Where-Object { Test-Path $_ } |
            Select-Object -First 1
        if ($candidate) {
            return $candidate
        }
    }

    $command = Get-Command "MakeAppx.exe" -ErrorAction SilentlyContinue
    if ($command) {
        return $command.Source
    }

    throw "找不到 MakeAppx.exe，请安装 Windows 10/11 SDK。"
}

$makeAppx = Find-MakeAppx
$msixPath = Join-Path $outputDir "EyeNurse_$Version`_x64.msix"

Write-Host "打包 MSIX..."
# MakeAppx 会逐文件打印 Processing 提示，默认没有静音参数；成功时静默，失败时回显完整输出。
$previousErrorActionPreference = $ErrorActionPreference
$ErrorActionPreference = "Continue"
try {
    $makeAppxOutput = & $makeAppx pack /d $layoutDir /p $msixPath /o 2>&1
    $makeAppxExitCode = $LASTEXITCODE
}
finally {
    $ErrorActionPreference = $previousErrorActionPreference
}
if ($makeAppxExitCode -ne 0) {
    $makeAppxOutput | ForEach-Object { Write-Host $_ }
    throw "MakeAppx 打包失败（退出码 $makeAppxExitCode）。"
}

if (-not [string]::IsNullOrWhiteSpace($CertificatePath)) {
    Write-Host "签名 MSIX..."
    $signTool = Get-Command "signtool.exe" -ErrorAction SilentlyContinue
    if (-not $signTool) {
        $signTool = Get-ChildItem (Join-Path ${env:ProgramFiles(x86)} "Windows Kits\10\bin") -Recurse -Filter signtool.exe |
            Where-Object { $_.FullName -match "\\x64\\signtool.exe$" } |
            Sort-Object FullName -Descending |
            Select-Object -First 1
    }

    if (-not $signTool) {
        throw "找不到 signtool.exe，无法签名。"
    }

    $signToolPath = if ($signTool -is [System.Management.Automation.CommandInfo]) { $signTool.Source } else { $signTool.FullName }
    $signArgs = @("sign", "/fd", "SHA256", "/f", $CertificatePath)
    if (-not [string]::IsNullOrWhiteSpace($CertificatePassword)) {
        $signArgs += @("/p", $CertificatePassword)
    }
    $signArgs += @("/tr", "http://timestamp.digicert.com", "/td", "SHA256", $msixPath)

    & $signToolPath @signArgs
    if ($LASTEXITCODE -ne 0) {
        throw "signtool 签名失败。"
    }
}

Write-Host "完成：$msixPath"
