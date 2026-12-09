<#
.SYNOPSIS
    把 Partner Center 分配的身份信息写入 MSIX 清单。

.DESCRIPTION
    参数优先取显式传入值，其次取环境变量。任一值缺失时保留清单里的占位值，
    因此本地/CI 在没有商店身份时仍能构建侧载测试包。

.EXAMPLE
    pwsh tools/Set-StoreIdentity.ps1 -Name 1234567Publisher.EyeGuard -Publisher "CN=1A2B3C4D-..." -PublisherDisplayName "ochive"
#>
[CmdletBinding()]
param(
    [string]$ManifestPath = "EyeGuard.Package\Package.appxmanifest",
    [string]$Name = $env:STORE_IDENTITY_NAME,
    [string]$Publisher = $env:STORE_PUBLISHER,
    [string]$PublisherDisplayName = $env:STORE_PUBLISHER_DISPLAY_NAME,
    [string]$Version = $env:STORE_VERSION
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path -LiteralPath $ManifestPath)) {
    throw "找不到清单文件：$ManifestPath"
}

if ([string]::IsNullOrWhiteSpace($Name) -and
    [string]::IsNullOrWhiteSpace($Publisher) -and
    [string]::IsNullOrWhiteSpace($PublisherDisplayName) -and
    [string]::IsNullOrWhiteSpace($Version)) {
    Write-Host "未提供商店身份，保留清单中的占位值。"
    exit 0
}

[xml]$document = Get-Content -LiteralPath $ManifestPath -Raw

$namespaces = [System.Xml.XmlNamespaceManager]::new($document.NameTable)
$namespaces.AddNamespace("appx", "http://schemas.microsoft.com/appx/manifest/foundation/windows10")

$identity = $document.SelectSingleNode("/appx:Package/appx:Identity", $namespaces)
$properties = $document.SelectSingleNode("/appx:Package/appx:Properties", $namespaces)

if ($null -eq $identity -or $null -eq $properties) {
    throw "清单结构不符合预期：$ManifestPath"
}

if (-not [string]::IsNullOrWhiteSpace($Name)) {
    $identity.SetAttribute("Name", $Name)
}

if (-not [string]::IsNullOrWhiteSpace($Publisher)) {
    $identity.SetAttribute("Publisher", $Publisher)
}

if (-not [string]::IsNullOrWhiteSpace($PublisherDisplayName)) {
    $properties.SelectSingleNode("appx:PublisherDisplayName", $namespaces).InnerText = $PublisherDisplayName
}

if (-not [string]::IsNullOrWhiteSpace($Version)) {
    $segments = $Version.Split(".")
    if ($segments.Count -eq 3) {
        $Version = "$Version.0"
    }
    elseif ($segments.Count -ne 4) {
        throw "版本号必须是三段或四段：$Version"
    }
    $identity.SetAttribute("Version", $Version)
}

$settings = [System.Xml.XmlWriterSettings]::new()
$settings.Indent = $true
$settings.Encoding = [System.Text.UTF8Encoding]::new($false)

$writer = [System.Xml.XmlWriter]::Create((Resolve-Path -LiteralPath $ManifestPath), $settings)
try {
    $document.Save($writer)
}
finally {
    $writer.Dispose()
}

Write-Host "已更新 MSIX 身份：Name=$($identity.GetAttribute('Name')) Publisher=$($identity.GetAttribute('Publisher')) Version=$($identity.GetAttribute('Version'))"
