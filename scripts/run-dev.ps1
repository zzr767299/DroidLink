# 开发启动脚本：优先使用用户目录下的 .NET 10 SDK，避免系统仅安装 .NET 8 时找不到桌面运行时。
$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$userSdk = Join-Path $env:USERPROFILE ".dotnet10"
$dotnet = Join-Path $userSdk "dotnet.exe"

if (-not (Test-Path $dotnet)) {
    $dotnet = "dotnet"
}

if (-not $env:DOTNET_ROOT -and (Test-Path (Join-Path $userSdk "dotnet.exe"))) {
    $env:DOTNET_ROOT = $userSdk
}

$exe = Join-Path $root "src\DroidLink.App\bin\Debug\net10.0-windows10.0.19041.0\DroidLink.exe"

if (-not (Test-Path $exe)) {
    & $dotnet build (Join-Path $root "DroidLink.sln")
}

if (-not (Test-Path $exe)) {
    throw "未找到构建产物：$exe"
}

Start-Process -FilePath $exe
Write-Host "DroidLink 已启动。"
