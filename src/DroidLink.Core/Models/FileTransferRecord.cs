namespace DroidLink.Core.Models;

public enum TransferDirection
{
    Upload,
    Download
}

/// <summary>一条真实的文件传输历史记录。</summary>
public sealed record FileTransferRecord
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public TransferDirection Direction { get; init; }

    public required string FileName { get; init; }

    public required string SourcePath { get; init; }

    public required string DestinationPath { get; init; }

    public string? DeviceSerial { get; init; }

    public string? DeviceName { get; init; }

    public bool Success { get; init; }

    public string Message { get; init; } = string.Empty;

    public long SizeBytes { get; init; }

    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
}
