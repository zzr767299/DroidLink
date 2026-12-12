namespace DroidLink.Core.Models;

/// <summary>设备端目录中的一项（真实 adb shell ls 结果）。</summary>
public sealed record RemoteFileEntry
{
    public required string Name { get; init; }

    public required string FullPath { get; init; }

    public bool IsDirectory { get; init; }

    public bool IsSymbolicLink { get; init; }

    public long SizeBytes { get; init; }

    public DateTimeOffset? LastModified { get; init; }
}

public sealed record RemoteListingResult(
    bool Success,
    string Message,
    IReadOnlyList<RemoteFileEntry> Entries)
{
    public static RemoteListingResult Ok(string message, IReadOnlyList<RemoteFileEntry> entries) =>
        new(true, message, entries);

    public static RemoteListingResult Fail(string message) =>
        new(false, message, Array.Empty<RemoteFileEntry>());
}
