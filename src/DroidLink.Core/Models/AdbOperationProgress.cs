namespace DroidLink.Core.Models;

/// <summary>
/// ADB 长任务的进度快照。Percent 为空表示当前阶段无法量化（例如 install 阶段）。
/// </summary>
public sealed record AdbOperationProgress(
    string Message,
    double? Percent = null,
    long? BytesTransferred = null,
    long? TotalBytes = null)
{
    public bool IsIndeterminate => Percent is null;

    public static AdbOperationProgress Stage(string message) => new(message);

    public static AdbOperationProgress FromPercent(
        string message,
        int percent,
        long? totalBytes = null)
    {
        var clamped = Math.Clamp(percent, 0, 100);
        long? transferred = totalBytes is { } total
            ? (long)(total * (clamped / 100.0))
            : null;

        return new AdbOperationProgress(message, clamped, transferred, totalBytes);
    }
}
