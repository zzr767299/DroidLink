namespace DroidLink.Core.Models;

/// <summary>APK 安装参数，对应 adb install 的常用开关。</summary>
public sealed record ApkInstallOptions
{
    /// <summary>覆盖安装，adb install -r。</summary>
    public bool ReplaceExisting { get; init; } = true;

    /// <summary>允许降级安装，adb install -d。</summary>
    public bool AllowDowngrade { get; init; }

    /// <summary>安装时授予全部运行时权限，adb install -g。</summary>
    public bool GrantRuntimePermissions { get; init; }

    public static ApkInstallOptions Default { get; } = new();
}

public sealed record ApkInstallResult(
    bool Success,
    string Message,
    string? DeviceSerial = null,
    string? Detail = null);
