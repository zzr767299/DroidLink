using System.Reflection;

namespace DroidLink.App.Services;

public static class AppInfo
{
    public const string Name = "DroidLink";
    public const string Tagline = "Android 无线管理工具";
    public const string Description = "通过 Google ADB 在 Windows 上管理 Android 设备";

    public static string Version { get; } = BuildVersion();

    private static string BuildVersion()
    {
        var version = typeof(AppInfo).Assembly.GetName().Version;
        return version is null ? "v1.0.0" : $"v{version.Major}.{version.Minor}.{version.Build}";
    }
}
