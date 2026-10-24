#requires -Version 5.1
<#
    把 dist 里的程序打包成便携 zip：解压后直接双击使用。
    用法：powershell -ExecutionPolicy Bypass -File .\tools\pack.ps1
          powershell -ExecutionPolicy Bypass -File .\tools\pack.ps1 -Output "$env:USERPROFILE\Desktop\看得懂的文件.zip"
#>
[CmdletBinding()]
param(
    [string]$Output
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist'
$exe = Join-Path $dist 'KDDDWJ.exe'

if (-not (Test-Path -LiteralPath $exe)) {
    throw "找不到 $exe，请先运行 build.ps1。"
}
if (-not $Output) {
    $Output = Join-Path $dist '看得懂的文件.zip'
}

$packageName = '看得懂的文件'
$stage = Join-Path $env:TEMP ('kdddwj-pack-' + [guid]::NewGuid().ToString('N'))
$dir = Join-Path $stage $packageName
New-Item -ItemType Directory -Force -Path $dir | Out-Null

Copy-Item -LiteralPath $exe -Destination (Join-Path $dir 'KDDDWJ.exe')
[System.IO.File]::WriteAllText((Join-Path $dir 'portable.txt'), '')

$readmeSource = Join-Path $root 'tools\说明模板.txt'
Copy-Item -LiteralPath $readmeSource -Destination (Join-Path $dir '使用说明.txt') -Force

if (Test-Path -LiteralPath $Output) { Remove-Item -LiteralPath $Output -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory(
    $dir, $Output,
    [System.IO.Compression.CompressionLevel]::Optimal,
    $true)   # 以“看得懂的文件”作为顶层文件夹，解压后是一个干净的目录

Remove-Item -LiteralPath $stage -Recurse -Force
Write-Host ("打包完成: {0} ({1:N0} 字节)" -f $Output, (Get-Item -LiteralPath $Output).Length)
