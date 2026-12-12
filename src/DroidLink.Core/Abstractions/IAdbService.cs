using DroidLink.Core.Models;
using DroidLink.Core.Networking;

namespace DroidLink.Core.Abstractions;

/// <summary>
/// ADB 能力抽象。应用层只依赖此接口，Infrastructure 通过外部进程调用 Google ADB。
/// </summary>
public interface IAdbService
{
    Task<AdbAvailability> GetAvailabilityAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DeviceInfo>> GetDevicesAsync(CancellationToken cancellationToken = default);

    Task<OperationResult> RestartServerAsync(CancellationToken cancellationToken = default);

    Task<OperationResult> ConnectAsync(string endpoint, CancellationToken cancellationToken = default);

    Task<OperationResult> PairAsync(string endpoint, string pairingCode, CancellationToken cancellationToken = default);

    Task<OperationResult> DisconnectAsync(string serial, CancellationToken cancellationToken = default);

    /// <summary>
    /// 读取 ADB 通过 mDNS 发现的服务，返回手机“无线调试”广播的连接端口与配对端口。
    /// ADB 不可用或 mDNS 未开启时返回空列表，不抛出异常。
    /// </summary>
    Task<IReadOnlyList<DiscoveredWirelessEndpoint>> DiscoverMdnsServicesAsync(
        CancellationToken cancellationToken = default);

    Task<ApkInstallResult> InstallApkAsync(
        string serial,
        string apkPath,
        ApkInstallOptions options,
        IProgress<AdbOperationProgress>? progress = null,
        CancellationToken cancellationToken = default);

    Task<OperationResult> PushFileAsync(
        string serial,
        string localPath,
        string remoteDirectory,
        IProgress<AdbOperationProgress>? progress = null,
        CancellationToken cancellationToken = default);

    Task<OperationResult> PullFileAsync(
        string serial,
        string remotePath,
        string localDirectory,
        IProgress<AdbOperationProgress>? progress = null,
        CancellationToken cancellationToken = default);

    Task<RemoteListingResult> ListDirectoryAsync(
        string serial,
        string remotePath,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PhotoItem>> ListPhotosAsync(
        string serial,
        string remoteDirectory,
        CancellationToken cancellationToken = default);

    /// <summary>ADB 路径设置变更后调用，清除环境探测缓存。</summary>
    void InvalidateEnvironment();
}
