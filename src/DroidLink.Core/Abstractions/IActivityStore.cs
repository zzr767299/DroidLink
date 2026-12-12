using DroidLink.Core.Models;

namespace DroidLink.Core.Abstractions;

/// <summary>安装与传输历史（JSON 持久化）的抽象。</summary>
public interface IActivityStore
{
    string StorageFilePath { get; }

    Task<IReadOnlyList<ApkInstallRecord>> GetApkInstallsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FileTransferRecord>> GetTransfersAsync(CancellationToken cancellationToken = default);

    Task AddApkInstallAsync(ApkInstallRecord record, CancellationToken cancellationToken = default);

    Task AddTransferAsync(FileTransferRecord record, CancellationToken cancellationToken = default);

    Task ClearAsync(CancellationToken cancellationToken = default);
}
