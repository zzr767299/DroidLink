namespace DroidLink.Core.Models;

/// <summary>ADB 可执行环境的探测结果。</summary>
public sealed record AdbAvailability(
    bool IsAvailable,
    string? AdbPath,
    string? Version,
    string Message)
{
    public static AdbAvailability Unavailable(string message) => new(false, null, null, message);

    public static AdbAvailability Available(string adbPath, string version) =>
        new(true, adbPath, version, "ADB 环境就绪");
}
