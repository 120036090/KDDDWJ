#requires -Version 5.1
<#
    给 KDDDWJ.exe 做 Authenticode 数字签名，并校验结果。
    需要一张代码签名证书（自己生成的、或购买的都行）。

    用法：
        # 用证书库里的第一张代码签名证书
        powershell -ExecutionPolicy Bypass -File .\tools\sign.ps1

        # 指定指纹（make-cert.ps1 会打印指纹）
        powershell -ExecutionPolicy Bypass -File .\tools\sign.ps1 -Thumbprint XXXX...

        # 用 .pfx 文件
        powershell -ExecutionPolicy Bypass -File .\tools\sign.ps1 -PfxPath D:\cert.pfx -PfxPassword 密码
#>
[CmdletBinding()]
param(
    [string]$FilePath,
    [string]$Thumbprint,
    [string]$PfxPath,
    [string]$PfxPassword,
    [string]$TimestampServer = 'http://timestamp.digicert.com'
)

$ErrorActionPreference = 'Stop'

if (-not $FilePath) {
    $FilePath = Join-Path $PSScriptRoot '..\dist\KDDDWJ.exe'
}
$FilePath = (Resolve-Path -LiteralPath $FilePath).Path

# 1) 找证书
$cert = $null
if ($PfxPath) {
    $cert = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($PfxPath, $PfxPassword)
}
elseif ($Thumbprint) {
    $cert = Get-ChildItem Cert:\CurrentUser\My, Cert:\LocalMachine\My |
        Where-Object { $_.Thumbprint -eq $Thumbprint } |
        Select-Object -First 1
}
else {
    $cert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert | Select-Object -First 1
}

if (-not $cert) {
    throw "没有找到代码签名证书。先运行 tools\make-cert.ps1，或用 -PfxPath 指定证书文件。"
}

Write-Host ("使用证书: {0} ({1})" -f $cert.Subject, $cert.Thumbprint)

# 2) 签名（时间戳服务器不可用时退化为不带时间戳）
try {
    $sig = Set-AuthenticodeSignature -FilePath $FilePath -Certificate $cert -HashAlgorithm SHA256 -TimestampServer $TimestampServer
}
catch {
    Write-Warning "带时间戳签名失败，改为不带时间戳：$($_.Exception.Message)"
    $sig = Set-AuthenticodeSignature -FilePath $FilePath -Certificate $cert -HashAlgorithm SHA256
}

# 3) 校验
$check = Get-AuthenticodeSignature -FilePath $FilePath
[pscustomobject]@{
    File          = $FilePath
    Status        = $check.Status
    StatusMessage = $check.StatusMessage
    Signer        = if ($check.SignerCertificate) { $check.SignerCertificate.Subject } else { '(无)' }
    Timestamped   = [bool]$check.TimeStamperCertificate
} | Format-List

if ($check.Status -ne 'Valid') {
    Write-Host "提示：Status 不是 Valid，通常是证书没有被本机信任。运行 .\tools\make-cert.ps1 -Trust 后重新签名即可。"
}
