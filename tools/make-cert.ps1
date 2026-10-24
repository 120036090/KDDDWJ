#requires -Version 5.1
<#
    生成一个“代码签名”自签名证书（放在当前用户的个人证书库），并可选地信任它。
    - 不传 -Trust：只生成证书，签名会显示“不受信任的根”，其它电脑仍然提示未知发布者。
    - 传 -Trust  ：把证书加入“当前用户 → 受信任的根证书颁发机构”和“受信任的发布者”，
                   这样在这台电脑上，签名会被判定为有效，发布者显示为证书里的名字。

    用法：
        powershell -ExecutionPolicy Bypass -File .\tools\make-cert.ps1
        powershell -ExecutionPolicy Bypass -File .\tools\make-cert.ps1 -Trust
#>
[CmdletBinding()]
param(
    [string]$Subject = "CN=KDDDWJ",
    [switch]$Trust,
    [int]$Years = 10
)

$ErrorActionPreference = 'Stop'
$cerPath = Join-Path $PSScriptRoot '..\assets\KDDDWJ-selfsigned.cer'

$cert = New-SelfSignedCertificate `
    -Type CodeSigningCert `
    -Subject $Subject `
    -CertStoreLocation 'Cert:\CurrentUser\My' `
    -KeyExportPolicy Exportable `
    -KeyLength 2048 `
    -HashAlgorithm SHA256 `
    -NotAfter (Get-Date).AddYears($Years)

Export-Certificate -Cert $cert -FilePath $cerPath -Force | Out-Null

if ($Trust) {
    Import-Certificate -FilePath $cerPath -CertStoreLocation 'Cert:\CurrentUser\Root' | Out-Null
    Import-Certificate -FilePath $cerPath -CertStoreLocation 'Cert:\CurrentUser\TrustedPublisher' | Out-Null
}

[pscustomobject]@{
    Subject    = $cert.Subject
    Thumbprint = $cert.Thumbprint
    NotAfter   = $cert.NotAfter
    PublicCer  = (Resolve-Path $cerPath).Path
    Trusted    = [bool]$Trust
} | Format-List

if (-not $Trust) {
    Write-Host "证书已生成但未信任。要让它在本机生效，请再运行： .\tools\make-cert.ps1 -Trust"
}
