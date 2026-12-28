#requires -Version 5.1
<#
    编译带版本后缀的 KDDDWJ_v<版本>.exe（软件名：看得懂的文件）
    使用 Windows 自带的 .NET Framework 编译器（csc.exe），不需要安装 Visual Studio / .NET SDK。
    用法：powershell -ExecutionPolicy Bypass -File .\build.ps1
#>
[CmdletBinding()]
param(
    [switch]$NoIcon
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcDir = Join-Path $root 'src'
$distDir = Join-Path $root 'dist'
$assetsDir = Join-Path $root 'assets'

$cscCandidates = @(
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'),
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe')
)
$csc = $cscCandidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $csc) {
    throw '找不到 .NET Framework 4.x 的 csc.exe，请确认系统已安装 .NET Framework 4.x。'
}

New-Item -ItemType Directory -Force -Path $distDir | Out-Null
New-Item -ItemType Directory -Force -Path $assetsDir | Out-Null

# 提取 Windows 自带的文件夹图标作为 exe 图标（可选，失败不影响编译）
$iconPath = Join-Path $assetsDir 'app.ico'
if (-not $NoIcon -and -not (Test-Path -LiteralPath $iconPath)) {
    try {
        Add-Type -AssemblyName System.Drawing
        Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

public static class NativeIcon
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    public static extern int ExtractIconEx(string file, int index, IntPtr[] large, IntPtr[] small, int count);

    [DllImport("user32.dll")]
    public static extern bool DestroyIcon(IntPtr handle);
}
'@
        $large = [IntPtr[]]@([IntPtr]::Zero)
        $small = [IntPtr[]]@([IntPtr]::Zero)
        $shell32 = Join-Path $env:WINDIR 'system32\shell32.dll'
        $count = [NativeIcon]::ExtractIconEx($shell32, 3, $large, $small, 1)
        if ($count -gt 0 -and $small[0] -ne [IntPtr]::Zero) {
            $icon = [System.Drawing.Icon]::FromHandle($small[0])
            $stream = [System.IO.File]::Create($iconPath)
            try { $icon.Save($stream) } finally { $stream.Close(); $icon.Dispose() }
            [void][NativeIcon]::DestroyIcon($small[0])
            Write-Host "已生成程序图标: $iconPath"
        }
    } catch {
        Write-Warning "生成程序图标失败（不影响编译）: $($_.Exception.Message)"
    }
}

$programText = [System.IO.File]::ReadAllText((Join-Path $srcDir 'Program.cs'), [System.Text.Encoding]::UTF8)
$versionMatch = [regex]::Match($programText, 'AssemblyVersion\("(\d+)\.(\d+)\.(\d+)\.\d+"\)')
if (-not $versionMatch.Success) { throw '在 src\Program.cs 中找不到 AssemblyVersion。' }
$buildVersion = "$($versionMatch.Groups[1].Value).$($versionMatch.Groups[2].Value).$($versionMatch.Groups[3].Value)"
$outFile = Join-Path $distDir ("KDDDWJ_v$buildVersion.exe")
# dist 是可重建的输出目录：清掉旧版本 exe，避免误把历史构建打进去。
Get-ChildItem -LiteralPath $distDir -Filter 'KDDDWJ*.exe' -File -ErrorAction SilentlyContinue | Remove-Item -Force
$sources = @(Get-ChildItem -LiteralPath $srcDir -Filter '*.cs' | ForEach-Object { $_.FullName })

$cscArgs = @(
    '/nologo'
    '/target:winexe'
    '/platform:anycpu'
    '/optimize+'
    '/warn:4'
    '/codepage:65001'
    "/out:$outFile"
    '/r:System.dll'
    '/r:System.Core.dll'
    '/r:System.Drawing.dll'
    '/r:System.Windows.Forms.dll'
    '/r:System.Xaml.dll'
    ('/r:' + (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\WPF\PresentationCore.dll'))
    ('/r:' + (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll'))
)
if (Test-Path -LiteralPath $iconPath) { $cscArgs += "/win32icon:$iconPath" }

# 把背景图嵌入 exe（单文件便携时不需要额外图片）
$backgroundPath = Join-Path $assetsDir 'background.jpg'
if (Test-Path -LiteralPath $backgroundPath) {
    $cscArgs += "/resource:$backgroundPath,KDDDWJ.Assets.background.jpg"
}

$cscArgs += $sources

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "编译失败（csc 退出码 $LASTEXITCODE）" }

$item = Get-Item -LiteralPath $outFile
Write-Host ("编译完成: {0} ({1:N0} 字节)" -f $item.FullName, $item.Length)

# dist 作为便携包：放一个 portable.txt，整个文件夹拷到 U 盘就是便携模式
$portableMarker = Join-Path $distDir 'portable.txt'
if (-not (Test-Path -LiteralPath $portableMarker)) {
    [System.IO.File]::WriteAllText($portableMarker, '')
    Write-Host "已生成便携标记: $portableMarker"
}
