# 打包安装程序：调用 Inno Setup 把 dist\win-x64 打成 DroidLink-Setup-x.x.x-x64.exe
#
# 前置条件：安装 Inno Setup 6
#   winget install -e --id JRSoftware.InnoSetup
#
# 用法：.\scripts\build-installer.ps1 [-SkipPublish]

[CmdletBinding()]
param(
    [switch]$SkipPublish
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root "dist\win-x64\DroidLink.exe"
$iss = Join-Path $root "installer\DroidLink.iss"

$isccCandidates = @(
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
)

$iscc = $isccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) {
    throw @"
未找到 Inno Setup 编译器（ISCC.exe）。
请先安装：winget install -e --id JRSoftware.InnoSetup
安装后重新运行本脚本。
"@
}

if (-not $SkipPublish -or -not (Test-Path $exe)) {
    & (Join-Path $PSScriptRoot "publish.ps1")
}

if (-not (Test-Path $exe)) {
    throw "发布产物缺失：$exe"
}

# 只有存在简体中文语言文件时才启用中文安装向导
$langFile = Join-Path (Split-Path -Parent $iscc) "Languages\ChineseSimplified.isl"
$args = @("/Qp", $iss)
if (Test-Path $langFile) {
    $args = @("/DHAVE_ZH") + $args
} else {
    Write-Host "提示：未找到 ChineseSimplified.isl，安装向导将使用英文。" -ForegroundColor Yellow
}

Write-Host "==> 编译安装包" -ForegroundColor Cyan
& $iscc @args
if ($LASTEXITCODE -ne 0) {
    throw "安装包编译失败：ISCC 退出码 $LASTEXITCODE"
}

$outputDir = Join-Path $root "dist\installer"
Write-Host ""
Write-Host "安装包已生成：" -ForegroundColor Green
Get-ChildItem -LiteralPath $outputDir -Filter "*.exe" |
    ForEach-Object { Write-Host ("  " + $_.FullName + "  (" + [math]::Round($_.Length / 1MB, 1) + " MB)") }
Write-Host ""
