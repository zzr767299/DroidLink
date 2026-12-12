namespace DroidLink.App.Services;

/// <summary>界面展示用的格式化规则，集中维护避免各页面各写一套。</summary>
public static class DisplayFormat
{
    public static string FileSize(long bytes)
    {
        if (bytes < 0)
        {
            return "—";
        }

        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double value = bytes;
        var unitIndex = 0;

        while (value >= 1024 && unitIndex < units.Length - 1)
        {
            value /= 1024;
            unitIndex++;
        }

        return unitIndex == 0
            ? $"{bytes} B"
            : $"{value:0.##} {units[unitIndex]}";
    }

    public static string FileSize(long? bytes) => bytes is null ? "—" : FileSize(bytes.Value);

    public static string RelativeTime(DateTimeOffset value)
    {
        var delta = DateTimeOffset.Now - value;

        if (delta.TotalSeconds < 60)
        {
            return "刚刚";
        }

        if (delta.TotalMinutes < 60)
        {
            return $"{Math.Max(1, (int)delta.TotalMinutes)} 分钟前";
        }

        if (delta.TotalHours < 24)
        {
            return $"{(int)delta.TotalHours} 小时前";
        }

        if (delta.TotalDays < 7)
        {
            return $"{(int)delta.TotalDays} 天前";
        }

        return value.ToLocalTime().ToString("MM-dd HH:mm");
    }

    public static string RelativeTime(DateTimeOffset? value) =>
        value is null ? "—" : RelativeTime(value.Value);

    public static string LogTime(DateTimeOffset value) =>
        value.ToLocalTime().ToString("MM-dd HH:mm:ss");
}
