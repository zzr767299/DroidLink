namespace DroidLink.Core.Models;

/// <summary>设备端的一张图片文件（本阶段仅元数据，不含缩略图）。</summary>
public sealed record PhotoItem
{
    public required string RemotePath { get; init; }

    public required string FileName { get; init; }

    public long SizeBytes { get; init; }

    public DateTimeOffset? LastModified { get; init; }

    public string Extension => Path.GetExtension(FileName).ToLowerInvariant();
}
