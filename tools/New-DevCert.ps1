<#
.SYNOPSIS
    一键生成自签开发证书、打包并签名 MSIX、导入信任证书并安装。

.DESCRIPTION
    证书 Subject 默认取 EyeGuard.Package\Package.appxmanifest 里的 Identity/@Publisher，
    保证与清单完全一致。
    已存在 dev.pfx 时默认复用，避免重复生成导致之前导入的信任失效；需要轮换时加 -Force。
    首次导入证书到 TrustedPeople（受信任的人）需要管理员权限；如证书已信任且仅重装，可在非管理员窗口执行。

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\New-DevCert.ps1

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\New-DevCert.ps1 -Force

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\New-DevCert.ps1 -SkipInstall
#>
[CmdletBinding()]
param(
    [string]$Root = "",
    [string]$Subject = "",
    [string]$Password = "EyeNurseDev!",
    [string]$PfxPath = "dev.pfx",
    [string]$CerPath = "dev.cer",
    [switch]$Force,
    [switch]$SkipTrust,
    [switch]$SkipInstall
)

$ErrorActionPreference = "Stop"

if ([string]::IsNullOrWhiteSpace($Root)) {
    $Root = Split-Path -Parent $PSScriptRoot
}

if (-not [System.IO.Path]::IsPathRooted($PfxPath)) {
    $PfxPath = Join-Path $Root $PfxPath
}

if (-not [System.IO.Path]::IsPathRooted($CerPath)) {
    $CerPath = Join-Path $Root $CerPath
}

if ([string]::IsNullOrWhiteSpace($Subject)) {
    $manifestPath = Join-Path $Root "EyeGuard.Package\Package.appxmanifest"
    if (-not (Test-Path -LiteralPath $manifestPath)) {
        throw "找不到清单文件：$manifestPath"
    }

    [xml]$manifest = Get-Content -LiteralPath $manifestPath -Raw
    $namespaces = [System.Xml.XmlNamespaceManager]::new($manifest.NameTable)
    $namespaces.AddNamespace("appx", "http://schemas.microsoft.com/appx/manifest/foundation/windows10")
    $identity = $manifest.SelectSingleNode("/appx:Package/appx:Identity", $namespaces)
    if ($null -eq $identity -or [string]::IsNullOrWhiteSpace($identity.GetAttribute("Publisher"))) {
        throw "无法从清单读取 Publisher：$manifestPath"
    }

    $Subject = $identity.GetAttribute("Publisher")
}

Write-Host "证书 Subject：$Subject"

$securePassword = ConvertTo-SecureString $Password -Force -AsPlainText

if ($Force -or -not (Test-Path -LiteralPath $PfxPath) -or -not (Test-Path -LiteralPath $CerPath)) {
    Write-Host "生成自签证书..."
    $cert = New-SelfSignedCertificate -Type Custom -Subject $Subject `
        -KeyUsage DigitalSignature -KeyExportPolicy Exportable `
        -FriendlyName "EyeNurse Dev" `
        -CertStoreLocation "Cert:\CurrentUser\My" `
        -NotAfter (Get-Date).AddYears(3) `
        -TextExtension @("2.5.29.37={text}1.3.6.1.5.5.7.3.3", "2.5.29.19={text}")

    Export-PfxCertificate -Cert $cert -FilePath $PfxPath -Password $securePassword | Out-Null
    Export-Certificate -Cert $cert -FilePath $CerPath | Out-Null
    $thumbprint = $cert.Thumbprint
}
else {
    Write-Host "复用已有证书：$PfxPath（需要轮换请加 -Force）"
    # Windows PowerShell 5.1 的 Get-PfxCertificate 不支持 -Password，直接用 X509Certificate2 加载 PFX
    $cert = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new($PfxPath, $Password)
    $thumbprint = $cert.Thumbprint
    if ($cert.Subject -ne $Subject) {
        throw "已有证书 Subject（$($cert.Subject)）与清单 Publisher（$Subject）不一致，请加 -Force 重新生成。"
    }
}

Write-Host "证书指纹：$thumbprint"
Write-Host "PFX：$PfxPath"
Write-Host "CER：$CerPath"

if (-not $SkipTrust) {
    $trusted = @()
    foreach ($store in @("Cert:\LocalMachine\TrustedPeople", "Cert:\LocalMachine\Root")) {
        if (Test-Path $store) {
            $found = Get-ChildItem $store | Where-Object { $_.Thumbprint -eq $thumbprint }
            if ($found) {
                $trusted += $store
            }
        }
    }

    if ($trusted.Count -gt 0) {
        Write-Host "证书已被本机信任：$($trusted -join ', ')"
    }
    else {
        $isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
            [Security.Principal.WindowsBuiltInRole]::Administrator)
        if (-not $isAdmin) {
            throw "导入信任证书需要管理员权限。请用管理员身份运行 PowerShell 重新执行，或加 -SkipTrust 跳过。"
        }

        Write-Host "导入证书到 LocalMachine\TrustedPeople..."
        Import-Certificate -FilePath $CerPath -CertStoreLocation "Cert:\LocalMachine\TrustedPeople" | Out-Null
    }
}
else {
    Write-Host "已跳过证书信任导入。"
}

Write-Host "打包并签名 MSIX..."
& (Join-Path $PSScriptRoot "Pack-Msix.ps1") `
    -Root $Root `
    -CertificatePath $PfxPath `
    -CertificatePassword $Password

$msixDir = Join-Path $Root "artifacts\msix"
$msix = Get-ChildItem -LiteralPath $msixDir -Filter "EyeNurse_*_x64.msix" -File |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 1
if (-not $msix) {
    throw "在 $msixDir 下找不到打包产物。"
}

$signature = Get-AuthenticodeSignature -LiteralPath $msix.FullName
if ($null -eq $signature.SignerCertificate) {
    throw "MSIX 未签名：$($msix.FullName)"
}
if ($signature.SignerCertificate.Thumbprint -ne $thumbprint) {
    throw "MSIX 签名证书指纹（$($signature.SignerCertificate.Thumbprint)）与预期（$thumbprint）不一致。"
}
if ($signature.Status -ne "Valid") {
    Write-Warning "签名状态为 $($signature.Status)：$($signature.StatusMessage)"
}

if ($SkipInstall) {
    Write-Host "已跳过安装。产物：$($msix.FullName)"
    exit 0
}

Write-Host "安装 MSIX：$($msix.FullName)"
try {
    Add-AppxPackage -Path $msix.FullName -ForceUpdateFromAnyVersion
}
catch {
    throw "安装失败：$($_.Exception.Message)`n可用 Get-AppxPackage | Where-Object Name -like '*EyeNurse*' | Remove-AppxPackage 卸载旧包后重试。"
}

Write-Host "完成：已安装 $($msix.Name)"
Write-Host "卸载：Get-AppxPackage | Where-Object Name -like '*EyeNurse*' | Remove-AppxPackage"
Write-Host "取消信任：Remove-Item Cert:\LocalMachine\TrustedPeople\$thumbprint"
