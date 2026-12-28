#requires -Version 5.1
<#
    把 dist 里带版本号的程序打包成便携 zip：解压后直接双击使用。
    产物名自动带版本后缀：看得懂的文件_v<版本>.zip → 看得懂的文件_v<版本>\KDDDWJ_v<版本>.exe
    用法：powershell -ExecutionPolicy Bypass -File .\tools\pack.ps1
          powershell -ExecutionPolicy Bypass -File .\tools\pack.ps1 -Output "$env:USERPROFILE\Desktop\看得懂的文件_v1.2.0.zip"
#>
[CmdletBinding()]
param(
    [string]$Output
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist'
$programText = [System.IO.File]::ReadAllText((Join-Path $root 'src\Program.cs'), [System.Text.Encoding]::UTF8)
$versionMatch = [regex]::Match($programText, 'AssemblyVersion\("(\d+)\.(\d+)\.(\d+)\.\d+"\)')
if (-not $versionMatch.Success) { throw '在 src\Program.cs 中找不到 AssemblyVersion。' }
$packageVersion = "$($versionMatch.Groups[1].Value).$($versionMatch.Groups[2].Value).$($versionMatch.Groups[3].Value)"
$exeName = "KDDDWJ_v$packageVersion.exe"
$exe = Join-Path $dist $exeName

if (-not (Test-Path -LiteralPath $exe)) {
    throw "找不到 $exe，请先运行 build.ps1。"
}
if (-not $Output) {
    $Output = Join-Path $dist ("看得懂的文件_v$packageVersion.zip")
}

$packageName = "看得懂的文件_v$packageVersion"
$stage = Join-Path $env:TEMP ('kdddwj-pack-' + [guid]::NewGuid().ToString('N'))
$dir = Join-Path $stage $packageName
New-Item -ItemType Directory -Force -Path $dir | Out-Null

Copy-Item -LiteralPath $exe -Destination (Join-Path $dir $exeName)
[System.IO.File]::WriteAllText((Join-Path $dir 'portable.txt'), '')

$readmeSource = Join-Path $root 'tools\说明模板.txt'
Copy-Item -LiteralPath $readmeSource -Destination (Join-Path $dir '使用说明.txt') -Force

if (Test-Path -LiteralPath $Output) { Remove-Item -LiteralPath $Output -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory(
    $dir, $Output,
    [System.IO.Compression.CompressionLevel]::Optimal,
    $true)   # 以“看得懂的文件_v<版本>”作为顶层文件夹，解压后是一个干净的版本目录

Remove-Item -LiteralPath $stage -Recurse -Force
Write-Host ("打包完成: {0} ({1:N0} 字节)" -f $Output, (Get-Item -LiteralPath $Output).Length)
