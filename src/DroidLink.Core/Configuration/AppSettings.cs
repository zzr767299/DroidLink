using DroidLink.Core.Networking;

namespace DroidLink.Core.Configuration;

/// <summary>
/// 应用设置。持久化到 %AppData%\DroidLink\settings.json。
/// Normalize 负责收敛非法值，保证 UI 与 ADB 层拿到的配置始终有效。
/// </summary>
public sealed class AppSettings
{
    public const string DarkTheme = "Dark";
    public const string DefaultLogLevel = "Information";

    public static readonly IReadOnlyList<string> SupportedLogLevels =
        new[] { "Debug", "Information", "Warning", "Error" };

    public string AdbPath { get; set; } = string.Empty;

    public bool AutoStartHotspot { get; set; } = true;

    public bool AutoRefreshDevices { get; set; } = true;

    public int DeviceRefreshIntervalSeconds { get; set; } = 3;

    public string DefaultDownloadDirectory { get; set; } = GetDefaultDownloadDirectory();

    /// <summary>成功连接过的无线端点，按最近连接时间倒序，最多 <see cref="WirelessEndpointBook.Capacity"/> 条。</summary>
    public List<KnownWirelessEndpoint> KnownWirelessEndpoints { get; set; } = new();

    public string LogLevel { get; set; } = DefaultLogLevel;

    public string Theme { get; set; } = DarkTheme;

    public static string GetDefaultDownloadDirectory() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Downloads",
            "DroidLink");

    public AppSettings Clone()
    {
        var clone = (AppSettings)MemberwiseClone();
        clone.KnownWirelessEndpoints = (KnownWirelessEndpoints ?? new List<KnownWirelessEndpoint>())
            .Where(item => item is not null)
            .Select(item => item.Clone())
            .ToList();
        return clone;
    }

    public AppSettings Normalize()
    {
        AdbPath = (AdbPath ?? string.Empty).Trim().Trim('"');

        DeviceRefreshIntervalSeconds = Math.Clamp(DeviceRefreshIntervalSeconds, 1, 60);

        if (string.IsNullOrWhiteSpace(DefaultDownloadDirectory))
        {
            DefaultDownloadDirectory = GetDefaultDownloadDirectory();
        }
        else
        {
            DefaultDownloadDirectory = Environment
                .ExpandEnvironmentVariables(DefaultDownloadDirectory.Trim())
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        LogLevel = SupportedLogLevels.Contains(LogLevel, StringComparer.OrdinalIgnoreCase)
            ? SupportedLogLevels.First(level => string.Equals(level, LogLevel, StringComparison.OrdinalIgnoreCase))
            : DefaultLogLevel;

        // 当前版本固定深色主题，非法值一律回退，避免界面出现未定义主题。
        Theme = DarkTheme;

        KnownWirelessEndpoints = WirelessEndpointBook
            .Normalize(KnownWirelessEndpoints)
            .ToList();

        return this;
    }
}
