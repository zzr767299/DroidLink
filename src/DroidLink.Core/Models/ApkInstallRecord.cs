namespace DroidLink.Core.Models;

/// <summary>一条真实的 APK 安装历史记录。</summary>
public sealed record ApkInstallRecord
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public required string FileName { get; init; }

    public required string FilePath { get; init; }

    public string? DeviceSerial { get; init; }

    public string? DeviceName { get; init; }

    public bool Success { get; init; }

    public string Message { get; init; } = string.Empty;

    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
}
