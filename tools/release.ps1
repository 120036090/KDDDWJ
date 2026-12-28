#requires -Version 5.1
<#
    一键发布：升版本号 → 更新 CHANGELOG → 编译带版本后缀的 exe → 自检 → 打包带版本后缀的 zip → 提交 → 打标签 → 推送。

    用法（在仓库根目录，版本号从 src\Program.cs 读取并自动递增）：
      powershell -ExecutionPolicy Bypass -File .\tools\release.ps1 -Kind patch -Notes "修复 xxx"
      powershell -ExecutionPolicy Bypass -File .\tools\release.ps1 -Kind minor -Notes "新增 xxx"
      powershell -ExecutionPolicy Bypass -File .\tools\release.ps1 -Kind major -Notes "大改 xxx"

    版本号规则：
      patch  修 bug、小改动           1.1.0 -> 1.1.1
      minor  新增功能（兼容旧用法）    1.1.1 -> 1.2.0
      major  大改 / 不兼容            1.2.0 -> 2.0.0
    不传 -Kind 时默认 patch。

    兼容旧用法：仍可传 -Kind patch/minor/major 并提供 -Version，
    但它必须与自动计算出的下一版本一致；要指定任意版本请用 -Kind custom -Version x.y.z。

    -DryRun   只做编译和打包，不提交、不打标签（会还原改动的文件）
    -NoPush   提交并打标签，但不推送
#>
[CmdletBinding()]
param(
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version = '',

    [ValidateSet('patch', 'minor', 'major', 'custom')]
    [string]$Kind,

    [string]$Notes = '',

    [switch]$DryRun,
    [switch]$NoPush
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$programFile = Join-Path $root 'src\Program.cs'
$changelogFile = Join-Path $root 'docs\CHANGELOG.md'

function Write-Step($text) { Write-Host ("==> " + $text) -ForegroundColor Cyan }

# ---------- 0. 检查 ----------
if (-not (Test-Path -LiteralPath $programFile)) { throw "找不到 $programFile，请在仓库根目录运行。" }
if (-not (Test-Path -LiteralPath (Join-Path $root '.git'))) { throw "当前目录不是 git 仓库。" }

# ---------- 0.5 按更新幅度计算下一版本 ----------
# Program.cs 是当前版本的唯一来源。旧用法 -Version x.y.z（不传 -Kind）仍按 custom 处理。
$program = [System.IO.File]::ReadAllText($programFile, [System.Text.Encoding]::UTF8)
$versionMatch = [regex]::Match($program, 'AssemblyVersion\("(\d+)\.(\d+)\.(\d+)\.(\d+)"\)')
if (-not $versionMatch.Success) { throw '在 src\Program.cs 中找不到 AssemblyVersion("主.次.修订.构建")。' }
$curMajor = [int]$versionMatch.Groups[1].Value
$curMinor = [int]$versionMatch.Groups[2].Value
$curPatch = [int]$versionMatch.Groups[3].Value
$currentVersion = "$curMajor.$curMinor.$curPatch"
if (-not $PSBoundParameters.ContainsKey('Kind')) {
    $Kind = if ($PSBoundParameters.ContainsKey('Version')) { 'custom' } else { 'patch' }
}
if ($Kind -eq 'custom') {
    if ([string]::IsNullOrWhiteSpace($Version)) { throw '-Kind custom 必须同时指定 -Version x.y.z。' }
    $nextVersion = $Version
} else {
    switch ($Kind) {
        'major' { $nextVersion = "$($curMajor + 1).0.0" }
        'minor' { $nextVersion = "$curMajor.$($curMinor + 1).0" }
        default { $nextVersion = "$curMajor.$curMinor.$($curPatch + 1)" }
    }
    if ($PSBoundParameters.ContainsKey('Version') -and $Version -ne $nextVersion) {
        throw "指定的 -Version $Version 与按 $Kind 自动计算的下一版本 $nextVersion 不一致。请省略 -Version，或使用 -Kind custom。"
    }
    $Version = $nextVersion
}

$releaseDir = Join-Path $root ('releases\v' + $Version)
$zipPath = Join-Path $releaseDir ("看得懂的文件_v$Version.zip")
$tag = 'v' + $Version
$existing = git -C $root tag -l $tag
if ($existing -and -not $DryRun) { throw "标签 $tag 已存在，换一个版本号。" }
if ((git -C $root status --porcelain) -and -not $DryRun) {
    throw "工作区有未提交的改动，请先提交或还原后再发布。"
}

# ---------- 1. 升版本号 ----------
Write-Step "版本号 $currentVersion -> $Version（$Kind；AssemblyVersion $Version.0）"
$program = [regex]::Replace($program, 'AssemblyVersion\("\d+\.\d+\.\d+\.\d+"\)', ('AssemblyVersion("' + $Version + '.0")'))
$program = [regex]::Replace($program, 'AssemblyFileVersion\("\d+\.\d+\.\d+\.\d+"\)', ('AssemblyFileVersion("' + $Version + '.0")'))
[System.IO.File]::WriteAllText($programFile, $program, (New-Object System.Text.UTF8Encoding($true)))

# ---------- 2. 更新 CHANGELOG ----------
Write-Step "更新 CHANGELOG"
$changelog = [System.IO.File]::ReadAllText($changelogFile, [System.Text.Encoding]::UTF8)
if (-not $changelog.Contains("## v$Version")) {
    $today = Get-Date -Format 'yyyy-MM-dd'
    $body = if ($Notes) { $Notes } else { '（未填写说明）' }
    $entry = "## v$Version（$today）`r`n`r`n$body`r`n`r`n---`r`n`r`n"
    $marker = '## v'
    $index = $changelog.IndexOf($marker)
    if ($index -ge 0) {
        $changelog = $changelog.Substring(0, $index) + $entry + $changelog.Substring($index)
    } else {
        $changelog = $changelog.TrimEnd() + "`r`n`r`n" + $entry
    }
    [System.IO.File]::WriteAllText($changelogFile, $changelog, (New-Object System.Text.UTF8Encoding($true)))
}

# ---------- 3. 编译 ----------
Write-Step "编译"
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'build.ps1')
if ($LASTEXITCODE -ne 0) { throw "编译失败" }

# ---------- 4. 自检 ----------
Write-Step "自检"
$exe = Join-Path $root ("dist\KDDDWJ_v$Version.exe")
$logPath = Join-Path $env:TEMP 'kdddwj-selftest\result.log'
Remove-Item -LiteralPath (Split-Path -Parent $logPath) -Recurse -Force -ErrorAction SilentlyContinue
$env:FIS_SELFTEST_OUT = $logPath
$proc = Start-Process -FilePath $exe -ArgumentList '--selftest' -Wait -PassThru
if ($proc.ExitCode -ne 0) { throw "自检失败，退出码 $($proc.ExitCode)" }
$failed = 0
if (Test-Path $logPath) { $failed = (Select-String -LiteralPath $logPath -Pattern '\[失败\]').Count }
if ($failed -gt 0) { throw "自检有 $failed 项失败，详见 $logPath" }
Write-Host '    自检通过' -ForegroundColor Green

# ---------- 5. 打包 ----------
Write-Step "打包到 releases\v$Version（看得懂的文件_v$Version.zip）"
New-Item -ItemType Directory -Force -Path $releaseDir | Out-Null
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'tools\pack.ps1') -Output $zipPath
if ($LASTEXITCODE -ne 0) { throw "打包失败" }

# ---------- 6. 提交、标签、推送 ----------
if ($DryRun) {
    Write-Step "DryRun：还原改动，不提交"
    git -C $root checkout -- src/Program.cs docs/CHANGELOG.md 2>$null
    Remove-Item -LiteralPath $zipPath -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $releaseDir -Force -ErrorAction SilentlyContinue
    Write-Host '完成（未提交）' -ForegroundColor Yellow
    return
}

Write-Step "提交并打标签 $tag"
$message = if ($Notes) { "v$Version：$Notes" } else { "v$Version" }
git -C $root add -A
git -C $root commit -m $message
if ($LASTEXITCODE -ne 0) { throw "提交失败" }
git -C $root tag -a $tag -m $message

if ($NoPush) {
    Write-Host "已提交并打标签，未推送（-NoPush）" -ForegroundColor Yellow
    return
}

Write-Step "推送到远端 origin"
git -C $root push origin master
git -C $root push origin $tag
Write-Host ("发布完成：v" + $Version + "  包大小 " + (Get-Item $zipPath).Length + " 字节") -ForegroundColor Green
