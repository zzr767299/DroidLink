# 发布脚本：生成可直接双击运行的自包含 DroidLink.exe
#
# 用法：
#   .\scripts\publish.ps1                 生成 dist\win-x64\DroidLink.exe
#   .\scripts\publish.ps1 -Zip            额外打出 zip 压缩包
#   .\scripts\publish.ps1 -Shortcut       在桌面创建快捷方式
#   .\scripts\publish.ps1 -Zip -Shortcut  两者都要
#
# 产物不依赖目标机器安装 .NET 运行时。

[CmdletBinding()]
param(
    [string]$Configuration = "Release",
    [switch]$Zip,
    [switch]$Shortcut
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$userSdk = Join-Path $env:USERPROFILE ".dotnet10"
$userDotnet = Join-Path $userSdk "dotnet.exe"
$dotnet = if (Test-Path $userDotnet) { $userDotnet } else { "dotnet" }

# SDK 未注册到系统时，publish 与运行都需要 DOTNET_ROOT
if (-not $env:DOTNET_ROOT -and (Test-Path $userDotnet)) {
    $env:DOTNET_ROOT = $userSdk
}

$project = Join-Path $root "src\DroidLink.App\DroidLink.App.csproj"
$distRoot = Join-Path $root "dist"
$outDir = Join-Path $distRoot "win-x64"
$exe = Join-Path $outDir "DroidLink.exe"

if (Test-Path $outDir) {
    Remove-Item -LiteralPath $outDir -Recurse -Force
}

Write-Host "==> 发布 DroidLink（$Configuration / win-x64 / 自包含单文件）" -ForegroundColor Cyan
& $dotnet publish $project -c $Configuration -p:PublishProfile=win-x64 -o $outDir
if ($LASTEXITCODE -ne 0) {
    throw "发布失败：dotnet publish 退出码 $LASTEXITCODE"
}

if (-not (Test-Path $exe)) {
    throw "发布结束但未找到产物：$exe"
}

# 单文件发布不再需要调试符号，避免把引用的 pdb 一起带进产物目录
Get-ChildItem -LiteralPath $outDir -Filter "*.pdb" -ErrorAction SilentlyContinue |
    Remove-Item -Force

$file = Get-Item $exe
$sizeMb = [math]::Round($file.Length / 1MB, 1)
$sha256 = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash

Write-Host ""
Write-Host "发布完成" -ForegroundColor Green
Write-Host "  可执行文件 : $exe"
Write-Host "  文件大小   : $sizeMb MB"
Write-Host "  SHA256     : $sha256"
Write-Host "  说明       : 双击即可运行，无需安装 .NET 运行时"

if ($Zip) {
    $version = "1.0.0"
    $propsPath = Join-Path $root "Directory.Build.props"
    if (Test-Path $propsPath) {
        $match = [regex]::Match((Get-Content -LiteralPath $propsPath -Raw), "<Version>([^<]+)</Version>")
        if ($match.Success) { $version = $match.Groups[1].Value.Trim() }
    }

    $zipPath = Join-Path $distRoot "DroidLink-$version-win-x64.zip"

    # 刚生成的 EXE 可能被杀毒软件短暂占用，压缩失败时重试
    for ($attempt = 1; $attempt -le 5; $attempt++) {
        try {
            Compress-Archive -Path (Join-Path $outDir "*") -DestinationPath $zipPath -Force
            break
        }
        catch {
            if ($attempt -eq 5) { throw }
            Write-Host "  EXE 被占用，1 秒后重试（第 $attempt 次）…" -ForegroundColor Yellow
            Start-Sleep -Seconds 1
        }
    }

    Write-Host "  压缩包     : $zipPath"
}

if ($Shortcut) {
    $desktop = [Environment]::GetFolderPath("Desktop")
    $linkPath = Join-Path $desktop "DroidLink.lnk"
    $shell = New-Object -ComObject WScript.Shell
    $link = $shell.CreateShortcut($linkPath)
    $link.TargetPath = $exe
    $link.WorkingDirectory = $outDir
    $link.IconLocation = "$exe,0"
    $link.Description = "DroidLink - Android 设备管理"
    $link.Save()
    Write-Host "  桌面快捷方式 : $linkPath"
}

Write-Host ""
