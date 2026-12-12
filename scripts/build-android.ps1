# 构建安卓端 APK：使用本机已有的 JDK 21 + Gradle 8.13 + Unity 自带的 Android SDK
#
# 用法：
#   .\scripts\build-android.ps1                   生成 Debug APK
#   .\scripts\build-android.ps1 -Configuration Release
#   .\scripts\build-android.ps1 -JdkPath "D:\jdk21"
#
# 产物会复制到 dist\DroidLink-Android-<版本>.apk

[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug",
    [string]$JdkPath = "",
    [string]$GradlePath = "",
    [switch]$TestOnly,
    [string]$TestSdkDirectory = ""
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$androidRoot = Join-Path $root "android"
$distRoot = Join-Path $root "dist"

# 1. JDK：默认找本机的 JDK 21
$jdk = $JdkPath
if ([string]::IsNullOrWhiteSpace($jdk)) {
    $candidates = @(
        "$env:USERPROFILE\.jdks\ms-jdk-21\jdk-21.0.12.1+1",
        "$env:ProgramFiles\Eclipse Adoptium\jdk-21",
        "$env:ProgramFiles\Java\jdk-21"
    )
    $jdk = $candidates | Where-Object { Test-Path (Join-Path $_ "bin\java.exe") } | Select-Object -First 1
}

if ([string]::IsNullOrWhiteSpace($jdk) -or -not (Test-Path (Join-Path $jdk "bin\java.exe"))) {
    throw "未找到 JDK 21，请用 -JdkPath 指定。AGP 8.x 需要 JDK 17 或更高版本。"
}

# 2. Gradle：优先用本机已缓存的 8.13 发行版
$gradle = $GradlePath
if ([string]::IsNullOrWhiteSpace($gradle)) {
    $found = Get-ChildItem "$env:USERPROFILE\.gradle\wrapper\dists\gradle-8.13-bin\*\gradle-8.13\bin\gradle.bat" `
        -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($found) { $gradle = $found.FullName }
}

if ([string]::IsNullOrWhiteSpace($gradle) -or -not (Test-Path $gradle)) {
    throw "未找到 Gradle 8.13，请用 -GradlePath 指定 gradle.bat。"
}

# 3. SDK：未配置时自动写入 local.properties，优先 Unity 自带的 Android SDK
$localProperties = Join-Path $androidRoot "local.properties"
if (-not (Test-Path $localProperties)) {
    $sdk = $null
    foreach ($base in @("C:\Program Files\Unity\Hub\Editor", "$env:USERPROFILE\AppData\Local\Android\Sdk")) {
        if (-not (Test-Path $base)) { continue }
        $candidate = Get-ChildItem $base -Recurse -Depth 5 -Filter "platform-tools" -Directory -ErrorAction SilentlyContinue |
            Where-Object { Test-Path (Join-Path $_.FullName "..\platforms") } |
            Select-Object -First 1
        if ($candidate) { $sdk = (Resolve-Path (Join-Path $candidate.FullName "..")).Path; break }
    }

    if (-not $sdk) {
        throw "未找到 Android SDK，请手动创建 android\local.properties 并写入 sdk.dir=..."
    }

    $escaped = $sdk.Replace('\', '\\').Replace(':', '\:')
    Set-Content -LiteralPath $localProperties -Value "sdk.dir=$escaped" -Encoding ASCII
    Write-Host "已写入 SDK 路径：$sdk"
}

$env:JAVA_HOME = $jdk
if ($TestOnly) {
    # Gradle 的 Windows 测试进程在部分中文路径下找不到已编译的测试类。
    # 在独立的临时目录中测试相同源码，避免改动源项目或覆盖 APK。
    $testRoot = Join-Path ([IO.Path]::GetTempPath()) ("DroidLink-tests-" + [guid]::NewGuid().ToString("N"))
    $appDir = Join-Path $testRoot 'app'
    New-Item -ItemType Directory -Path $appDir -Force | Out-Null
    foreach ($file in @('build.gradle','settings.gradle','gradle.properties','local.properties')) {
        Copy-Item -LiteralPath (Join-Path $androidRoot $file) -Destination $testRoot
    }
    Copy-Item -LiteralPath (Join-Path $androidRoot 'app\build.gradle') -Destination $appDir
    Copy-Item -LiteralPath (Join-Path $androidRoot 'app\src') -Destination $appDir -Recurse
    $testArgs = @('testDebugUnitTest', '--no-daemon')
    if ($TestSdkDirectory) {
        $testArgs += "-ProbolectricSdkDir=$((Resolve-Path -LiteralPath $TestSdkDirectory).Path)"
    }
    Write-Host "测试项目及报告目录 $testRoot"
    Push-Location $testRoot
    try {
        & $gradle @testArgs
        if ($LASTEXITCODE -ne 0) { throw "Android 测试失败" }
    } finally {
        Pop-Location
    }
    return
}
Write-Host "==> 构建 $Configuration APK" -ForegroundColor Cyan
Write-Host "    JDK    : $jdk"
Write-Host "    Gradle : $gradle"

Push-Location $androidRoot
try {
    & $gradle "assemble$Configuration" --no-daemon
    if ($LASTEXITCODE -ne 0) {
        throw "Gradle 构建失败：退出码 $LASTEXITCODE"
    }
}
finally {
    Pop-Location
}

$apk = Get-ChildItem (Join-Path $androidRoot "app\build\outputs\apk\$Configuration") -Recurse -Filter "*.apk" |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1

if (-not $apk) {
    throw "构建结束但未找到 APK"
}

New-Item -ItemType Directory -Force -Path $distRoot | Out-Null
$version = [regex]::Match((Get-Content (Join-Path $androidRoot 'app\build.gradle') -Raw), "versionName '([^']+)'").Groups[1].Value
$target = Join-Path $distRoot "DroidLink-Android-$version.apk"
Copy-Item -LiteralPath $apk.FullName -Destination $target -Force

Write-Host ""
Write-Host "APK 已生成：" -ForegroundColor Green
Write-Host "  $($apk.FullName)"
Write-Host "  $target  ($([math]::Round($apk.Length / 1KB, 1)) KB)"
Write-Host ""
