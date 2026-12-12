namespace DroidLink.Infrastructure.Configuration;

/// <summary>应用数据目录约定，所有持久化文件集中在这里。</summary>
public static class AppPaths
{
    public const string AppFolderName = "DroidLink";

    public static string RootDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        AppFolderName);

    public static string SettingsFile => Path.Combine(RootDirectory, "settings.json");

    public static string ActivityFile => Path.Combine(RootDirectory, "activity.json");

    public static string LogDirectory => Path.Combine(RootDirectory, "logs");

    public static string EnsureDirectory(string path)
    {
        Directory.CreateDirectory(path);
        return path;
    }
}
